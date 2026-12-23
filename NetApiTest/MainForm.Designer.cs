using System.Drawing;
using System.Windows.Forms;

namespace OpcDaCompare
{
    partial class MainForm
    {
        private Label lblBackend;
        private Label lblStatus;
        private TextBox txtAddress;
        private TextBox txtProgId;
        private TextBox txtLog;
        private Button btnConnect;
        private Button btnDisconnect;
        private Button btnComTest;
        private Button btnEnvironment;
        private Button btnCopy;
        private Button btnClear;

        // Visual Studio WinForms 디자이너에서 편집할 수 있도록 UI 코드를 분리했다.
        private void InitializeComponent()
        {
            this.lblBackend = new Label();
            this.lblStatus = new Label();
            this.txtAddress = new TextBox();
            this.txtProgId = new TextBox();
            this.txtLog = new TextBox();
            this.btnConnect = new Button();
            this.btnDisconnect = new Button();
            this.btnComTest = new Button();
            this.btnEnvironment = new Button();
            this.btnCopy = new Button();
            this.btnClear = new Button();
            Label lblAddress = new Label();
            Label lblCom = new Label();
            Label lblLog = new Label();
            this.SuspendLayout();

            this.lblBackend.AutoSize = true;
            this.lblBackend.Font = new Font("맑은 고딕", 15F, FontStyle.Bold);
            this.lblBackend.Location = new Point(18, 16);
            this.lblBackend.Text = "OPC-DA Connection Test";

            this.lblStatus.AutoSize = false;
            this.lblStatus.TextAlign = ContentAlignment.MiddleRight;
            this.lblStatus.Location = new Point(700, 20);
            this.lblStatus.Size = new Size(236, 30);
            this.lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            lblAddress.Location = new Point(20, 70);
            lblAddress.Size = new Size(112, 28);
            lblAddress.Text = "Server address";

            this.txtAddress.Location = new Point(138, 67);
            this.txtAddress.Size = new Size(530, 27);
            this.txtAddress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.btnConnect.Location = new Point(679, 64);
            this.btnConnect.Size = new Size(125, 34);
            this.btnConnect.Text = "Connect";
            this.btnConnect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.btnConnect.Click += new System.EventHandler(this.btnConnect_Click);

            this.btnDisconnect.Location = new Point(811, 64);
            this.btnDisconnect.Size = new Size(125, 34);
            this.btnDisconnect.Text = "Disconnect";
            this.btnDisconnect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.btnDisconnect.Click += new System.EventHandler(this.btnDisconnect_Click);

            lblCom.Location = new Point(20, 116);
            lblCom.Size = new Size(112, 28);
            lblCom.Text = "Local ProgID";

            this.txtProgId.Location = new Point(138, 112);
            this.txtProgId.Size = new Size(530, 27);
            this.txtProgId.Text = "Kepware.KEPServerEX.V6";
            this.txtProgId.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            this.btnComTest.Location = new Point(679, 109);
            this.btnComTest.Size = new Size(125, 34);
            this.btnComTest.Text = "COM Test";
            this.btnComTest.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.btnComTest.Click += new System.EventHandler(this.btnComTest_Click);

            this.btnEnvironment.Location = new Point(811, 109);
            this.btnEnvironment.Size = new Size(125, 34);
            this.btnEnvironment.Text = "환경 확인";
            this.btnEnvironment.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.btnEnvironment.Click += new System.EventHandler(this.btnEnvironment_Click);

            lblLog.Location = new Point(20, 166);
            lblLog.Size = new Size(236, 26);
            lblLog.Text = "연결 및 환경 진단 로그";

            this.btnCopy.Location = new Point(679, 157);
            this.btnCopy.Size = new Size(125, 34);
            this.btnCopy.Text = "로그 복사";
            this.btnCopy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.btnCopy.Click += new System.EventHandler(this.btnCopy_Click);

            this.btnClear.Location = new Point(811, 157);
            this.btnClear.Size = new Size(125, 34);
            this.btnClear.Text = "로그 지우기";
            this.btnClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.btnClear.Click += new System.EventHandler(this.btnClear_Click);

            this.txtLog.Location = new Point(20, 202);
            this.txtLog.Size = new Size(916, 424);
            this.txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            this.txtLog.Multiline = true;
            this.txtLog.ReadOnly = true;
            this.txtLog.WordWrap = false;
            this.txtLog.ScrollBars = ScrollBars.Both;
            this.txtLog.Font = new Font("Consolas", 10F);
            this.txtLog.BackColor = Color.White;

            this.AutoScaleMode = AutoScaleMode.Font;
            this.Font = new Font("맑은 고딕", 10F);
            this.ClientSize = new Size(956, 646);
            this.MinimumSize = new Size(800, 500);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Controls.AddRange(new Control[] { this.lblBackend, this.lblStatus,
                lblAddress, this.txtAddress, this.btnConnect, this.btnDisconnect,
                lblCom, this.txtProgId, this.btnComTest, this.btnEnvironment,
                lblLog, this.btnCopy, this.btnClear, this.txtLog });
            this.ResumeLayout(false);
            this.PerformLayout();
        }
    }
}
