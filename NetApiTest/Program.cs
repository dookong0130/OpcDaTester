using System;
using System.Windows.Forms;

namespace OpcDaCompare
{
    internal static class Program
    {
        // WinForms UI 스레드를 STA로 시작한다.
        // 두 테스트 프로그램이 동일한 스레드 조건에서 연결하도록 설정한다.
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
