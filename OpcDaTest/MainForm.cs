using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using OPCDA.NET;

namespace OpcDaTest
{
    public partial class MainForm : Form
    {
        private readonly OpcDaDriver _driver;
        private readonly BusinessMonitor _business = new BusinessMonitor();
        private readonly HashSet<string> _tags = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _displayNames =
            new Dictionary<string, string>(StringComparer.Ordinal);
        // 현재 연결에서 JSON의 readOnly=true로 확인된 ItemID에 대한 쓰기 보호.
        // Browse나 단순 JSON 가져오기로 목록이 바뀌어도 연결 중에는 보호를 유지한다.
        private readonly HashSet<string> _readOnlyTags = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, DataGridViewRow> _rows =
            new Dictionary<string, DataGridViewRow>(StringComparer.Ordinal);
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        // 상세 수신 로그는 UI 표시 전용이다. 수신 큐/비즈니스 처리와는 별도로 제한한다.
        private const int MaxDataLogLinesPerSecond = 200;
        private readonly Stopwatch _dataLogWindow = Stopwatch.StartNew();
        private int _dataLogCount;
        private long _dataLogSkipped;
        private long _received;
        private bool _lossSeen;
        private bool _busy;

        public MainForm()
        {
            InitializeComponent();
            _driver = new OpcDaDriver(Log);
            _driver.DataChanged += OnDataChanged;
            cmbSource.Items.AddRange(new object[] { "DEVICE", "CACHE" });
            cmbSource.SelectedIndex = 0;
            cmbType.Items.AddRange(new object[] { "Boolean", "Int16", "UInt16", "WORD", "Int32",
                "UInt32", "DWORD", "Int64", "UInt64", "Single", "Double", "String", "Byte", "SByte" });
            cmbType.SelectedIndex = 0;

            // 초기값은 연결만 테스트할 수 있도록 제공한다. 자동 Write는 없다.
            Shown += (sender, e) => LogEnvironment();
            _timer.Interval = 50;  // UI 표시 주기이며 OPC UpdateRate와 별개다.
            _timer.Tick += Timer_Tick;
            _timer.Start();
            SetButtons();
        }

        private void Log(string message)
        {
            AppendLogText(DateTime.Now.ToString("HH:mm:ss.fff") +
                "  " + message + Environment.NewLine);
        }

        // 태그마다 TextBox를 갱신하지 않고 한 번에 추가한다.
        // 긴 시간 감시해도 화면 로그가 무한정 커지지 않도록 오래된 내용을 삭제한다.
        private void AppendLogText(string text)
        {
            const int maxLogChars = 160000;
            if (text.Length > maxLogChars)
            {
                text = text.Substring(text.Length - maxLogChars);
            }
            int excess = txtLog.TextLength + text.Length - maxLogChars;
            if (excess > 0)
            {
                int trim = Math.Min(txtLog.TextLength, Math.Max(excess, 80000));
                txtLog.Select(0, trim);
                txtLog.SelectedText = "";
            }
            txtLog.AppendText(text);
        }

        // 1초 단위로 상세 출력 제한을 갱신한다. 생략된 줄은 요약만 남긴다.
        // 실제 OPC 데이터 수신 누락을 의미하지 않는다.
        private void FlushDataLogWindow()
        {
            if (_dataLogWindow.ElapsedMilliseconds < 1000)
            {
                return;
            }
            if (_dataLogSkipped > 0)
            {
                Log("[DataChanged 로그] 출력 제한으로 " + _dataLogSkipped +
                    "건 생략 (상세 로그만 해당)");
            }
            _dataLogCount = 0;
            _dataLogSkipped = 0;
            _dataLogWindow.Restart();
        }

        // 동기 COM 호출은 같은 STA 스레드에서 순차 실행한다.
        // 테스트 프로그램은 호출이 완료될 때까지 잠시 UI가 멈출 수 있다.
        private void Run(Action action)
        {
            if (_busy)
            {
                return;
            }
            _busy = true;
            UseWaitCursor = true;
            SetButtons();
            try
            {
                action();
            }
            catch (Exception ex)
            {
                LogException(ex);
            }
            finally
            {
                _busy = false;
                UseWaitCursor = false;
                SetButtons();
            }
        }

        private void SetButtons()
        {
            bool online = _driver.Connected && !_busy;
            btnConnect.Enabled = !_driver.Connected && !_busy;
            txtServer.Enabled = btnConnect.Enabled;
            btnDisconnect.Enabled = online;
            btnBrowse.Enabled = online;
            btnAdd.Enabled = online;
            btnImport.Enabled = online;
            btnExport.Enabled = online;
            btnRead.Enabled = online;
            btnWrite.Enabled = online && chkEnableWrite.Checked;
            btnWatchSelected.Enabled = online;
            btnWatchVisible.Enabled = online;
            btnStop.Enabled = online && _driver.Watching;
            chkEnableWrite.Enabled = online;
            btnEnvironment.Enabled = !_busy;
            btnComTest.Enabled = !_busy;
            btnCopyLog.Enabled = !_busy;
            btnUseEdge.Enabled = online;
            lblConnection.Text = _driver.Connected ? "CONNECTED" : "DISCONNECTED";
            lblConnection.ForeColor = _driver.Connected ? Color.DarkGreen : Color.DimGray;
        }

        /// <summary>가져올 때 지정한 장치 경로만 숨긴다.</summary>
        /// <param name="id">전체 OPC 주소</param>
        /// <returns>화면에 표시할 이름 또는 원래 주소</returns>
        private string DisplayName(string id)
        {
            string name;
            return _displayNames.TryGetValue(id, out name) ? name : id;
        }

        /// <summary>목록에는 이름만 표시하고 선택값은 전체 주소로 유지한다.</summary>
        /// <param name="sender">태그 목록</param>
        /// <param name="e">목록 항목과 표시값</param>
        private void FormatTag(object sender, ListControlConvertEventArgs e)
        {
            e.Value = DisplayName((string)e.ListItem);
        }

        /// <summary>감시 표의 태그 열에만 표시 이름을 적용한다.</summary>
        /// <param name="sender">감시 표</param>
        /// <param name="e">셀 위치와 표시값</param>
        private void FormatTagCell(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.ColumnIndex == colTag.Index && e.Value is string)
            {
                e.Value = DisplayName((string)e.Value);
                e.FormattingApplied = true;
            }
        }

        /// <summary>같은 이름의 다른 장치를 구별하도록 선택한 전체 주소를 따로 보관한다.</summary>
        /// <param name="input">ItemID 또는 Edge 입력란</param>
        /// <param name="id">선택한 전체 주소</param>
        private void ShowTag(TextBox input, string id)
        {
            input.Text = DisplayName(id);
            input.Tag = id;
        }

        /// <summary>직접 입력하면 이전 선택 주소로 통신하지 않도록 연결을 해제한다.</summary>
        /// <param name="sender">변경된 입력란</param>
        /// <param name="e">텍스트 변경 이벤트 정보</param>
        private void TagTextChanged(object sender, EventArgs e)
        {
            ((TextBox)sender).Tag = null;
        }

        private string ItemId()
        {
            string id = txtItem.Tag as string ?? txtItem.Text.Trim();
            if (id.Length == 0)
            {
                throw new ArgumentException("ItemID를 입력하거나 목록에서 선택하세요.");
            }
            return id;
        }

        private void btnConnect_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                if (string.IsNullOrWhiteSpace(txtServer.Text))
                {
                    throw new ArgumentException("ProgID를 입력하세요.");
                }
                Stopwatch sw = Stopwatch.StartNew();
                try { _driver.Connect(txtServer.Text.Trim()); }
                finally { Log("Connect elapsed: " + sw.ElapsedMilliseconds + " ms"); }
                ClearMonitor();
                _tags.Clear();
                _displayNames.Clear();
                _readOnlyTags.Clear();
                RefreshList();
                Log("Connected. Browse, JSON 가져오기 또는 직접 ItemID를 입력하세요.");
            });
        }

        private void btnDisconnect_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                try
                {
                    _driver.Disconnect();
                }
                finally
                {
                    ClearMonitor();
                    _tags.Clear();
                    _displayNames.Clear();
                    _readOnlyTags.Clear();
                    RefreshList();
                    chkEnableWrite.Checked = false;
                }
                Log("Disconnected.");
            });
        }

        private void btnBrowse_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                string[] tags = _driver.Browse();
                _tags.Clear();
                _tags.UnionWith(tags);
                RefreshList();
                Log("Browse 완료: " + _tags.Count + "개. 감시 등록은 별도 버튼으로 실행.");
            });
        }

        private void RefreshList()
        {
            // 필터는 클라이언트 화면에서만 적용한다. OPC 서버에는 다시 Browse하지 않는다.
            string filter = txtFilter.Text.Trim();
            string[] visible = _tags.Where(tag =>
                tag.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(tag => tag, StringComparer.Ordinal).ToArray();
            lstTags.BeginUpdate();
            try
            {
                lstTags.Items.Clear();
                lstTags.Items.AddRange(visible);
            }
            finally
            {
                lstTags.EndUpdate();
            }
            lblCount.Text = "표시 " + visible.Length + " / 전체 " + _tags.Count;
        }

        private void txtFilter_TextChanged(object sender, EventArgs e)
        {
            RefreshList();
        }

        private void lstTags_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (lstTags.SelectedItem != null)
            {
                ShowTag(txtItem, lstTags.SelectedItem.ToString());
            }
        }

        private void btnAdd_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                string id = ItemId();
                _tags.Add(id);
                txtFilter.Clear();
                RefreshList();
                lstTags.SelectedItem = id;
            });
        }

        private void btnImport_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Filter = "JSON 태그 목록 또는 IO 설정 (*.json)|*.json";
                    if (dlg.ShowDialog(this) != DialogResult.OK)
                    {
                        return;
                    }
                    // JSON 포맷을 자동 판별하고, 파싱에 성공한 후에만 목록을 갱신한다.
                    // Browse 미지원 서버에서도 실제 OPC ItemID를 수동 등록할 수 있다.
                    TagImportResult imported = TagListImporter.Parse(File.ReadAllText(dlg.FileName), txtDeviceName.Text);
                    int before = _tags.Count;
                    _tags.UnionWith(imported.ItemIds);
                    foreach (var entry in imported.DisplayNames)
                    {
                        _displayNames[entry.Key] = entry.Value;
                    }
                    _readOnlyTags.UnionWith(imported.ReadOnlyIds);
                    RefreshList();

                    Log("JSON 가져오기: " + imported.Format +
                        " | 그룹 " + imported.GroupCount +
                        " | 유효 IO " + imported.ValidEntries +
                        " | 고유 ItemID " + imported.ItemIds.Count +
                        " | 새 태그 " + (_tags.Count - before) +
                        " | 읽기 전용 " + imported.ReadOnlyIds.Count +
                        " | 생략 IO " + imported.SkippedEntries +
                        " | 생략 그룹 " + imported.SkippedGroups);
                    if (imported.DriverNames.Count > 0)
                    {
                        Log("설정 드라이버: " + string.Join(", ", imported.DriverNames.OrderBy(name => name)));
                    }
                    if (imported.DriverNames.Count > 1)
                    {
                        Log("WARNING: 여러 드라이버 이름이 포함됨. 현재 접속 서버의 태그만 선택하여 시험하세요.");
                    }
                    // 가져오기는 후보 목록만 변경한다. 실제 OPC 등록은 감시 버튼에서 수행한다.
                }
            });
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Filter = "JSON tag list (*.json)|*.json";
                    dlg.FileName = "tags.local.json";
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        File.WriteAllText(dlg.FileName,
                            new JavaScriptSerializer().Serialize(_tags.OrderBy(id => id).ToArray()));
                        Log("JSON 저장 완료.");
                    }
                }
            });
        }

        private void btnRead_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                lblReadResult.Text = "Read 실패 또는 대기 중 (로그 확인)";
                TagData data = _driver.Read(ItemId(), cmbSource.SelectedIndex == 1);
                lblReadResult.Text = data.Source + " : " + TagData.FormatValue(data.Value) +
                    "  |  " + data.QualityText + "  |  " + TagData.Hex(data.Error);
                Log("Read 결과: " + lblReadResult.Text);
                // Read 결과는 별도로 표시하고 구독 값/이전 이벤트를 덮어쓰지 않는다.
            });
        }

        private object ParseWriteValue()
        {
            string text = txtWrite.Text;
            var culture = CultureInfo.InvariantCulture;
            switch (cmbType.Text)
            {
                case "Boolean":
                    if (text.Trim() == "1") { return true; }
                    if (text.Trim() == "0") { return false; }
                    return bool.Parse(text.Trim());
                case "Int16": return short.Parse(text, culture);
                case "WORD":
                case "UInt16": return ushort.Parse(text, culture);
                case "Int32": return int.Parse(text, culture);
                case "DWORD":
                case "UInt32": return uint.Parse(text, culture);
                case "Int64": return long.Parse(text, culture);
                case "UInt64": return ulong.Parse(text, culture);
                case "Single": return float.Parse(text, culture);
                case "Double": return double.Parse(text, culture);
                case "Byte": return byte.Parse(text, culture);
                case "SByte": return sbyte.Parse(text, culture);
                default: return text;
            }
        }

        private void chkEnableWrite_CheckedChanged(object sender, EventArgs e)
        {
            SetButtons();
        }

        private void btnWrite_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                if (!chkEnableWrite.Checked)
                {
                    return;
                }
                string id = ItemId();
                if (_readOnlyTags.Contains(id))
                {
                    // IO 설정에서 읽기 전용으로 지정된 태그는 Write 허용을 체크해도 차단한다.
                    Log("Write 차단 (JSON readOnly=true): " + DisplayName(id));
                    MessageBox.Show(this, "IO 설정에서 읽기 전용으로 지정된 태그입니다.",
                        "Write 차단", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                object value = ParseWriteValue();
                if (MessageBox.Show(this, "테스트 설비인지 확인하세요.\n\n" + id +
                    "\n" + cmbType.Text + " = " + TagData.FormatValue(value) +
                    "\n\n실제 OPC 서버에 Write 하시겠습니까?", "Write 확인",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                    != DialogResult.Yes)
                {
                    return;
                }
                _driver.Write(id, value);
                Log("Write 요청 완료. 실제 반영은 DEVICE Read로 확인하세요.");
            });
        }

        private void StartWatch(string[] ids)
        {
            if (ids.Length == 0)
            {
                Log("감시할 태그를 선택하세요.");
                return;
            }
            if (ids.Length >= 1000 && MessageBox.Show(this,
                ids.Length + "개 태그를 " + numRate.Value +
                "ms로 등록합니다. 등록 중 대기 시간이 길 수 있습니다. 계속할까요?",
                "대량 감시 확인", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            Run(() =>
            {
                try { _driver.StopWatch(); }
                finally { ClearMonitor(); }
                _business.EdgeTag = txtEdgeTag.Tag as string ?? txtEdgeTag.Text.Trim();
                string[] registered = _driver.StartWatch(ids, (int)numRate.Value);
                grid.SuspendLayout();
                try
                {
                    foreach (string id in registered)
                    {
                        int index = grid.Rows.Add(id, "", "Waiting", "", "", "");
                        _rows.Add(id, grid.Rows[index]);
                    }
                }
                finally
                {
                    grid.ResumeLayout();
                }
                Log("감시 시작. 첫 수신은 초기값이며 Rising Edge로 처리하지 않음.");
            });
        }

        private void btnWatchSelected_Click(object sender, EventArgs e)
        {
            StartWatch(lstTags.SelectedItems.Cast<string>().ToArray());
        }

        private void btnWatchVisible_Click(object sender, EventArgs e)
        {
            StartWatch(lstTags.Items.Cast<string>().ToArray());
        }

        private void btnStop_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                try { _driver.StopWatch(); }
                finally { ClearMonitor(); }
                Log("감시 중지. Read/Write 그룹은 연결 상태 유지.");
            });
        }

        private void ClearMonitor()
        {
            grid.Rows.Clear();
            _rows.Clear();
            _business.Reset();
            _received = 0;
            _lossSeen = false;
            lblWatch.Text = "감시 중지";
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (_busy)
            {
                return;
            }
            // 감시를 중지해도 이전 출력 제한 요약은 다음 UI 타이머에서 표시한다.
            FlushDataLogWindow();
            if (!_driver.Watching)
            {
                return;
            }
            try
            {
                // 수신 큐에서 일정량만 처리하여 화면 로드와 콜백을 분리한다.
                _driver.DrainChanges(1000);
                lblWatch.Text = "수신 " + _received + " | " + _driver.WatchStatus() +
                    " | Rising " + _business.RisingEdges;
                if (_driver.HasWatchLoss && !_lossSeen)
                {
                    _lossSeen = true;
                    Log("WARNING: 수신 누락/미매핑 발생. 업무 이벤트는 신뢰할 수 없음. 감시 재시작 필요.");
                }
            }
            catch (Exception ex)
            {
                Log("Callback 처리 오류: " + ex.Message);
                btnStop_Click(sender, e);
            }
        }

        private void OnDataChanged(TagData[] datas)
        {
            // 드라이버 → 비즈니스 → 화면. 여러 태그가 한 배열로 올라올 수 있다.
            // Dictionary는 최신값을 관리하고, UI는 초기값/변경값을 구분한다.
            // DrainChanges에서 UI 스레드로 전달하므로 여기서 컨트롤을 읽어도 안전하다.
            // 로그 필터는 실제 수신 처리에는 적용하지 않는다.
            StringBuilder logBatch = chkDataChangedLog.Checked ? new StringBuilder() : null;
            string logFilter = txtDataChangedLogFilter.Text.Trim();

            foreach (TagData data in datas)
            {
                DataGridViewRow row;
                if (!_rows.TryGetValue(data.Name, out row))
                {
                    continue;
                }

                _received++;
                TagData previous;
                bool initial = !_business.TryGetLatest(data.Name, out previous);
                bool edge = _business.Apply(data, !_driver.HasWatchLoss);
                row.Cells[1].Value = TagData.FormatValue(data.Value);
                row.Cells[2].Value = data.QualityText;
                row.Cells[3].Value = TagData.Hex(data.Error);
                row.Cells[4].Value = data.ReceivedAt.ToString("HH:mm:ss.fff");
                row.Cells[5].Value = initial ? "Initial" : "Update";
                row.DefaultCellStyle.ForeColor = data.IsGood ? Color.Black : Color.DarkRed;
                if (edge && !_driver.HasWatchLoss)
                {
                    row.Cells[5].Value = "Rising Edge";
                    Log("RISING EDGE: " + DisplayName(data.Name) + " false -> true");
                }

                // 최초 수신값과 후속 콜백 데이터 모두 상세 로그로 확인할 수 있다.
                // 필터가 비어 있으면 모든 감시 태그, 입력하면 일치하는 ItemID만 출력한다.
                if (logBatch != null &&
                    data.Name.IndexOf(logFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (_dataLogCount < MaxDataLogLinesPerSecond)
                    {
                        _dataLogCount++;
                        // 화면에 표시한 값은 그대로 재사용한다. 긴 값은 로그에서만 축약한다.
                        string value = Convert.ToString(row.Cells[1].Value);
                        if (value.Length > 512)
                        {
                            value = value.Substring(0, 512) + "...";
                        }
                        value = value.Replace("\r", "\\r").Replace("\n", "\\n");
                        logBatch.Append(data.ReceivedAt.ToString("HH:mm:ss.fff"))
                            .Append("  [DataChanged] ").Append(DisplayName(data.Name))
                            .Append(" = ").Append(value)
                            .Append(" | ").Append(data.QualityText)
                            .Append(" | ").Append(TagData.Hex(data.Error))
                            .Append(" | ").Append(row.Cells[5].Value)
                            .AppendLine();
                    }
                    else
                    {
                        _dataLogSkipped++;
                    }
                }
            }

            if (logBatch != null && logBatch.Length > 0)
            {
                AppendLogText(logBatch.ToString());
            }
        }

        private void grid_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0)
            {
                ShowTag(txtItem, Convert.ToString(grid.Rows[e.RowIndex].Cells[0].Value));
            }
        }

        private void btnUseEdge_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                ShowTag(txtEdgeTag, ItemId());
                Log("Edge 태그 지정. 다음 감시 시작 때 적용: " + txtEdgeTag.Text);
            });
        }


        // 기존 연결 비교 툴의 진단 기능. 동일한 계정/프로세스에서 결과를 비교한다.
        private void LogException(Exception ex)
        {
            for (Exception current = ex; current != null; current = current.InnerException)
            {
                Log(current.GetType().FullName + " / " +
                    TagData.Hex(current.HResult) + " / " + current.Message);
            }
            Log(ex.ToString());
        }

        private void LogAssembly(Assembly assembly)
        {
            Log("Assembly: " + assembly.FullName);
            Log("Path: " + assembly.Location);
            if (!string.IsNullOrEmpty(assembly.Location))
            {
                Log("FileVersion: " +
                    FileVersionInfo.GetVersionInfo(assembly.Location).FileVersion);
            }
        }

        private void LogEnvironment()
        {
            Log("========== 실행 환경 ==========");
            Log("Process: " + (Environment.Is64BitProcess ? "x64" : "x86") +
                " | OS: " + (Environment.Is64BitOperatingSystem ? "64bit" : "32bit"));
            Log("CLR: " + Environment.Version +
                " | Apartment: " + Thread.CurrentThread.GetApartmentState());
            Log("BaseDirectory: " + AppDomain.CurrentDomain.BaseDirectory);
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    Log("Windows user: " + identity.Name);
                    Log("Administrator: " +
                        principal.IsInRole(WindowsBuiltInRole.Administrator));
                }
                LogAssembly(typeof(OpcServer).Assembly);
            }
            catch (Exception ex)
            {
                LogException(ex);
            }
            Log("================================");
        }

        private void btnEnvironment_Click(object sender, EventArgs e)
        {
            Run(LogEnvironment);
        }

        private void btnComTest_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                // 로컬 COM 객체 생성만 검사. 실제 OPC 인터페이스 접속을 보장하지 않는다.
                string progId = txtComProgId.Text.Trim();
                if (progId.Length == 0)
                {
                    throw new ArgumentException("COM 테스트 ProgID를 입력하세요.");
                }
                object server = null;
                try
                {
                    Log("========== LOCAL COM TEST ==========");
                    Log("ProgID: " + progId);
                    Type type = Type.GetTypeFromProgID(progId, false);
                    if (type == null)
                    {
                        Log("GetTypeFromProgID: null");
                        return;
                    }
                    Log("CLSID: " + type.GUID.ToString("B"));
                    server = Activator.CreateInstance(type);
                    Log("Activator.CreateInstance: " + (server != null ? "SUCCESS" : "null"));
                }
                finally
                {
                    if (server != null && Marshal.IsComObject(server))
                    {
                        Marshal.ReleaseComObject(server);
                    }
                }
            });
        }

        private void btnCopyLog_Click(object sender, EventArgs e)
        {
            Run(() =>
            {
                if (txtLog.TextLength > 0)
                {
                    Clipboard.SetText(txtLog.Text);
                }
            });
        }

        private void btnClearLog_Click(object sender, EventArgs e)
        {
            txtLog.Clear();
            _dataLogSkipped = 0;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _timer.Stop();
            _driver.DataChanged -= OnDataChanged;
            try { _driver.Dispose(); }
            catch (Exception ex) { Log("종료: " + ex.Message); }
            _timer.Dispose();
            base.OnFormClosing(e);
        }
    }
}
