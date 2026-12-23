using System.Net;

namespace OpcDaCompare
{
    partial class MainForm
    {
        // OpcNetApi를 이용한 독립 연결 테스트.
        private Opc.Da.Server _server;
        private const string BackendName = "OpcNetApi";
        private const string DefaultAddress = "opcda://localhost/Kepware.KEPServerEX.V6";

        private void LogBackendAssemblies()
        {
            LogAssembly(typeof(Opc.Da.Server).Assembly);
            LogAssembly(typeof(OpcCom.Factory).Assembly);
        }

        private bool ConnectBackend(string address)
        {
            // 1. OPC COM/DCOM 통신을 담당하는 Factory 생성
            OpcCom.Factory fact = new OpcCom.Factory();

            // 2. OPC-DA 서버 연결 주소 객체 생성
            Opc.URL url = new Opc.URL(address);

            // 3. OPC-DA 서버 객체 생성 (아직 연결된 상태는 아님)
            _server = new Opc.Da.Server(fact, null);
            Log("new Opc.Da.Server(fact, null): SUCCESS");

            // 4. Factory와 URL 및 ConnectData를 이용하여 연결.
            // NetworkCredential()에는 사용자명/비밀번호를 명시하지 않는다.
            // 실제 Windows COM/DCOM 인증 동작은 실행 환경과 서버 정책에 따른다.
            _server.Connect(url, new Opc.ConnectData(new NetworkCredential()));

            // 이 API는 Connect 성공 여부를 HRESULT로 반환하지 않는다.
            // 예외가 있는 경우 공통 UI에서 HResult와 상세 내용을 기록한다.
            bool connected = _server.IsConnected;
            Log("IsConnected: " + connected);
            return connected;
        }

        private void DisconnectBackend()
        {
            if (_server != null)
            {
                Opc.Da.Server server = _server;
                _server = null;
                try
                {
                    if (server.IsConnected)
                    {
                        server.Disconnect();
                        Log("Opc.Da.Server.Disconnect() completed.");
                    }
                }
                finally
                {
                    // 구버전 API 호환성을 위해 IDisposable 구현 여부를 확인한다.
                    System.IDisposable disposable = (object)server as System.IDisposable;
                    if (disposable != null)
                    {
                        disposable.Dispose();
                    }
                }
            }
        }
    }
}
