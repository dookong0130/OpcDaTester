using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace OpcDaCompare
{
    public partial class MainForm : Form
    {
        private bool _connected;

        public MainForm()
        {
            InitializeComponent();
            Text = "OPC-DA 연결 비교 테스트 - " + BackendName;
            lblBackend.Text = BackendName;
            txtAddress.Text = DefaultAddress;
            SetConnected(false);

            // Form이 화면에 표시된 뒤 실행 환경을 기록한다.
            Shown += MainForm_Shown;
            FormClosing += MainForm_FormClosing;
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            LogEnvironment();
        }

        private void Log(string message)
        {
            // 로그를 시간과 함께 화면에 기록한다.
            txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss.fff")
                + "  " + message + Environment.NewLine);
        }

        private static string Hex(int value)
        {
            // 음수 HRESULT도 8자리 16진수로 표시한다.
            return "0x" + unchecked((uint)value).ToString("X8");
        }

        private void LogException(Exception ex)
        {
            // 외부 예외와 내부 예외 모두 출력한다.
            // COMException / DLL 로딩 오류 등 상세 원인 비교용.
            for (Exception current = ex; current != null;
                current = current.InnerException)
            {
                Log(current.GetType().FullName + " / "
                    + Hex(current.HResult) + " / " + current.Message);
            }
            Log(ex.ToString());
        }

        private void LogAssembly(Assembly assembly)
        {
            Log("Assembly: " + assembly.FullName);
            Log("Path: " + assembly.Location);
            if (!string.IsNullOrEmpty(assembly.Location))
            {
                Log("FileVersion: "
                    + FileVersionInfo.GetVersionInfo(assembly.Location).FileVersion);
            }
        }

        private void LogEnvironment()
        {
            Log("========== 실행 환경 ==========");
            Log("Process: " + (Environment.Is64BitProcess ? "x64 (64bit)" : "x86 (32bit)"));
            Log("OS: " + (Environment.Is64BitOperatingSystem ? "64bit" : "32bit"));
            Log("CLR: " + Environment.Version);
            Log("Apartment: " + Thread.CurrentThread.GetApartmentState());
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
                // 실제 로딩된 OPC 라이브러리 이름/버전/경로를 확인한다.
                LogBackendAssemblies();
            }
            catch (Exception ex)
            {
                LogException(ex);
            }
            Log("================================");
        }

        private void SetConnected(bool connected)
        {
            _connected = connected;
            lblStatus.Text = connected ? "CONNECTED" : "DISCONNECTED";
            lblStatus.ForeColor = connected
                ? System.Drawing.Color.DarkGreen : System.Drawing.Color.DimGray;
            btnConnect.Enabled = !connected;
            btnDisconnect.Enabled = connected;
            txtAddress.Enabled = !connected;
        }

        private void btnConnect_Click(object sender, EventArgs e)
        {
            if (_connected)
            {
                return;
            }

            string address = txtAddress.Text.Trim();
            if (string.IsNullOrWhiteSpace(address))
            {
                MessageBox.Show("접속 주소를 입력해 주세요.");
                return;
            }

            btnConnect.Enabled = false;
            btnComTest.Enabled = false;
            UseWaitCursor = true;
            Stopwatch timer = Stopwatch.StartNew();
            bool success = false;

            Log("========== CONNECT ==========");
            Log("Address: " + address);
            try
            {
                // 각 프로젝트의 Backend.cs에서 실제 라이브러리 API를 호출한다.
                // UI 버튼 이벤트 안에서 호출하므로 두 프로젝트 모두 STA이다.
                success = ConnectBackend(address);
                Log("Result: " + (success ? "SUCCESS" : "FAIL"));
            }
            catch (Exception ex)
            {
                Log("Result: EXCEPTION");
                LogException(ex);
            }
            finally
            {
                timer.Stop();
                Log("Connect elapsed: " + timer.ElapsedMilliseconds + " ms");
                if (!success)
                {
                    // 실패한 객체도 가능한 범위에서 정리한다.
                    CleanupBackend();
                }
                SetConnected(success);
                btnComTest.Enabled = true;
                UseWaitCursor = false;
            }
        }

        private void CleanupBackend()
        {
            try
            {
                DisconnectBackend();
            }
            catch (Exception ex)
            {
                Log("Disconnect/cleanup exception:");
                LogException(ex);
            }
        }

        private void btnDisconnect_Click(object sender, EventArgs e)
        {
            Log("========== DISCONNECT ==========");
            CleanupBackend();
            SetConnected(false);
        }

        private void btnComTest_Click(object sender, EventArgs e)
        {
            // 이 테스트는 라이브러리를 통하지 않고 COM 객체 생성만 확인한다.
            // 생성 성공은 OPC 인터페이스 Read/Write 또는 연결 성공을 보장하지 않는다.
            // 로컬 PC의 ProgID만 대상으로 한다.
            string progId = txtProgId.Text.Trim();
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
            catch (Exception ex)
            {
                LogException(ex);
            }
            finally
            {
                if (server != null && Marshal.IsComObject(server))
                {
                    try
                    {
                        Marshal.ReleaseComObject(server);
                    }
                    catch (Exception ex)
                    {
                        LogException(ex);
                    }
                }
            }
        }

        private void btnEnvironment_Click(object sender, EventArgs e)
        {
            LogEnvironment();
        }

        private void btnCopy_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(txtLog.Text))
            {
                try
                {
                    Clipboard.SetText(txtLog.Text);
                }
                catch (Exception ex)
                {
                    LogException(ex);
                }
            }
        }

        private void btnClear_Click(object sender, EventArgs e)
        {
            txtLog.Clear();
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            // 정상 종료 시 연결을 해제해 COM 서버 참조를 정리한다.
            CleanupBackend();
        }
    }
}
