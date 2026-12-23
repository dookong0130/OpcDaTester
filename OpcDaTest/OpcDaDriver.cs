using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using OPC;
using OPCDA;
using OPCDA.NET;

namespace OpcDaTest
{
    // 서버와 연결되는 드라이버 단. OPC 호출은 Form의 STA 스레드에서만 실행한다.
    // SDK 콜백은 다른 스레드에서도 호출될 수 있어서 UI/COM을 직접 접근하지 않는다.
    public sealed class OpcDaDriver : IDisposable
    {
        private OpcServer _server;
        private SyncIOGroup _rwGroup;
        private WatchSession _watch;
        private readonly Action<string> _log;

        // 이전 그룹의 늦게 도착한 callback이 새 그룹에 섞이지 않도록
        // 그룹마다 독립적인 수신 큐를 가진다.
        private sealed class WatchSession
        {
            public RefreshGroup Group;
            public readonly ConcurrentQueue<RawChange> Queue =
                new ConcurrentQueue<RawChange>();
            public int Pending;
            public int Dropped;
            public int CallbackCount;
            public int Ignored;
        }

        private sealed class RawChange
        {
            public int Handle;
            public object Value;
            public int Error;
            public int Quality;
            public DateTime Time;
        }

        public event Action<TagData[]> DataChanged;
        public bool Connected { get { return _server != null; } }
        public bool Watching { get { return _watch != null; } }

        public OpcDaDriver(Action<string> log)
        {
            _log = log;
        }

        private static void Check(int hr, string operation)
        {
            if (hr < 0)
            {
                throw new COMException(operation + " 실패 (" + TagData.Hex(hr) + ")", hr);
            }
        }

        private void RequireConnection()
        {
            if (!Connected)
            {
                throw new InvalidOperationException("OPC 서버에 먼저 접속하세요.");
            }
        }

        public void Connect(string progId)
        {
            if (Connected)
            {
                throw new InvalidOperationException("이미 접속되어 있습니다.");
            }

            OpcServer server = new OpcServer();
            _log("new OpcServer(): SUCCESS");
            try
            {
                int hr = server.Connect(progId);
                _log("Connect HRESULT = " + TagData.Hex(hr));
                Check(hr, "Connect");
                // 순수 Connect 성공 여부를 먼저 확인한다. RW 그룹은 첫 Read/Write 때 생성.
                _server = server;
            }
            catch
            {
                try { server.Disconnect(); }
                catch (Exception ex) { _log("Connect cleanup: " + ex.Message); }
                throw;
            }
        }

        public string[] Browse()
        {
            RequireConnection();
            string[] nodes;

            // DA 2.x 방식 전체 Browse. 실제 서버가 지원하지 않으면 실패할 수 있다.
            // Browse가 회신한 후보 ID가 항상 실제 등록 가능한 ID인 것은 아니다.
            int hr = _server.BrowseOPCItemIDs(
                OPCBROWSETYPE.OPC_FLAT, "", VarEnum.VT_EMPTY,
                (OPCACCESSRIGHTS)0, out nodes);
            _log("Browse HRESULT = " + TagData.Hex(hr));
            Check(hr, "BrowseOPCItemIDs");

            return (nodes ?? new string[0])
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToArray();
        }

        private SyncIOGroup GetRwGroup()
        {
            RequireConnection();
            if (_rwGroup == null)
            {
                _rwGroup = new SyncIOGroup(_server);
                _log("SyncIOGroup created.");
            }
            return _rwGroup;
        }

        public TagData Read(string itemId, bool isCache)
        {
            RequireConnection();
            OPCItemState result;
            // CACHE는 OPC 서버의 캐시이고, Business의 Dictionary와 다르다.
            OPCDATASOURCE source = isCache ?
                OPCDATASOURCE.OPC_DS_CACHE : OPCDATASOURCE.OPC_DS_DEVICE;
            Stopwatch sw = Stopwatch.StartNew();
            int hr = GetRwGroup().Read(source, itemId, out result);
            _log("Read " + source + " " + itemId + " HRESULT=" +
                TagData.Hex(hr) + " / " + sw.ElapsedMilliseconds + "ms");
            Check(hr, "Read");
            if (result == null)
            {
                throw new InvalidOperationException("Read 결과가 없습니다.");
            }

            // 요청 전체 결과와 개별 Item 오류를 별도로 확인한다.
            return new TagData
            {
                Name = itemId,
                Value = result.DataValue,
                Error = result.Error,
                Quality = (int)result.Quality,
                ReceivedAt = DateTime.Now,
                Source = isCache ? "CACHE" : "DEVICE"
            };
        }

        public void Write(string itemId, object value)
        {
            RequireConnection();
            Stopwatch sw = Stopwatch.StartNew();
            int hr = GetRwGroup().Write(itemId, value);
            _log("Write " + itemId + " = " + TagData.FormatValue(value) +
                " HRESULT=" + TagData.Hex(hr) + " / " + sw.ElapsedMilliseconds + "ms");
            Check(hr, "Write");
            if (hr != 0)
            {
                _log("Write 반환값이 S_OK(0)가 아닙니다. 실제 값을 Read로 확인하세요.");
            }
            // 성공한 Write도 최종 설비 반영 여부는 별도 Read 또는 DataChanged로 확인한다.
        }

        public string[] StartWatch(IEnumerable<string> itemIds, int updateRate)
        {
            RequireConnection();
            StopWatch();

            // 태그 등록 및 그룹 생성은 새로운 세션에서 수행한다.
            string[] ids = itemIds.Distinct(StringComparer.Ordinal).ToArray();
            if (ids.Length == 0 || updateRate < 1)
            {
                throw new ArgumentException("태그와 UpdateRate를 지정하세요.");
            }

            WatchSession session = new WatchSession();
            List<string> accepted = new List<string>();
            try
            {
                // 동일한 SDK overload를 사용한다. 직접 콜백을 받는 방식이므로
                // RefreshGroup 자체 캐시 갱신에 의존하지 않고 Business에서 관리한다.
                session.Group = new RefreshGroup(_server,
                    new DataChangeEventHandler((sender, e) => Enqueue(session, e)),
                    updateRate);

                foreach (string id in ids)
                {
                    int hr = session.Group.Add(id);
                    if (hr < 0)
                    {
                        _log("Add 실패: " + id + " " + TagData.Hex(hr));
                    }
                    else
                    {
                        accepted.Add(id);
                    }
                }

                _log("RefreshGroup: 요청=" + updateRate + "ms, SDK 적용값=" +
                    session.Group.UpdateRate + "ms, 등록=" + accepted.Count + "/" + ids.Length);
                if (accepted.Count == 0)
                {
                    throw new InvalidOperationException("등록에 성공한 태그가 없습니다.");
                }
                _watch = session;
                return accepted.ToArray();
            }
            catch
            {
                if (session.Group != null)
                {
                    try { session.Group.Dispose(); }
                    catch (Exception ex) { _log("Group cleanup: " + ex.Message); }
                }
                throw;
            }
        }

        // OPC SDK 콜백에서 받은 데이터를 빠르게 복사/큐잉한다.
        // 이곳에서 Read, Write, UI 갱신, MES 메시지 전송을 하지 않는다.
        private static void Enqueue(WatchSession session, DataChangeEventArgs e)
        {
            Interlocked.Increment(ref session.CallbackCount);
            if (e == null || e.sts == null)
            {
                return;
            }
            DateTime now = DateTime.Now;
            foreach (OPCItemState state in e.sts)
            {
                if (state == null)
                {
                    continue;
                }
                // 폭주 시 UI 테스트 도구가 무한히 메모리를 소비하지 않게 제한한다.
                if (Interlocked.Increment(ref session.Pending) > 50000)
                {
                    Interlocked.Decrement(ref session.Pending);
                    Interlocked.Increment(ref session.Dropped);
                    continue;
                }
                object value = state.DataValue;
                Array array = value as Array;
                if (array != null)
                {
                    value = array.Clone();
                }
                session.Queue.Enqueue(new RawChange
                {
                    Handle = state.HandleClient,
                    Value = value,
                    Error = state.Error,
                    Quality = (int)state.Quality,
                    Time = now
                });
            }
        }

        // Form Timer에서 실행. Group.Add 및 Dispose와 동일한 STA 스레드에서
        // ClientHandle -> 실제 ItemID를 찾고 Data[] 형태의 이벤트를 올린다.
        // 배열은 UI 처리용 묶음이며 원래 COM callback 단위와 일치하지 않을 수 있다.
        public void DrainChanges(int maxItems)
        {
            WatchSession session = _watch;
            if (session == null)
            {
                return;
            }
            List<TagData> items = new List<TagData>();
            RawChange change;
            for (int i = 0; i < maxItems && session.Queue.TryDequeue(out change); i++)
            {
                Interlocked.Decrement(ref session.Pending);
                ItemDef item = session.Group.FindClientHandle(change.Handle);
                if (item == null)
                {
                    session.Ignored++;
                    continue;
                }
                items.Add(new TagData
                {
                    Name = item.OpcIDef.ItemID,
                    Value = change.Value,
                    Error = change.Error,
                    Quality = change.Quality,
                    ReceivedAt = change.Time,
                    Source = "DataChanged"
                });
            }
            if (items.Count > 0)
            {
                DataChanged?.Invoke(items.ToArray());
            }
        }

        public string WatchStatus()
        {
            WatchSession session = _watch;
            if (session == null)
            {
                return "감시 중지";
            }
            return "콜백 " + Volatile.Read(ref session.CallbackCount) +
                " | 대기 " + Volatile.Read(ref session.Pending) +
                " | 누락 " + Volatile.Read(ref session.Dropped) +
                " | 미매핑 " + session.Ignored;
        }

        public bool HasWatchLoss
        {
            get
            {
                return _watch != null &&
                    (Volatile.Read(ref _watch.Dropped) > 0 || _watch.Ignored > 0);
            }
        }

        public void StopWatch()
        {
            WatchSession old = _watch;
            _watch = null;
            if (old != null && old.Group != null)
            {
                old.Group.Dispose();
            }
        }

        public void Disconnect()
        {
            // 감시 → RW Group → 서버 순으로 리소스를 정리한다.
            try { StopWatch(); }
            catch (Exception ex) { _log("RefreshGroup Dispose: " + ex.Message); }
            SyncIOGroup rw = _rwGroup;
            _rwGroup = null;
            try
            {
                if (rw != null) { rw.Dispose(); }
            }
            catch (Exception ex) { _log("SyncIOGroup Dispose: " + ex.Message); }
            OpcServer server = _server;
            _server = null;
            if (server != null)
            {
                server.Disconnect();
            }
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}
