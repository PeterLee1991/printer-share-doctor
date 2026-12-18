using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PrinterShareDoctor
{
    public partial class MainForm : Form
    {
        private readonly RepairEngine engine;
        private readonly bool isAdmin;
        private readonly ToolTip tips = new ToolTip();
        private bool busy;
        private string busyKind = "";
        private Timer optionTimer;
        private List<DiagnosticResult> currentResults = new List<DiagnosticResult>();
        private List<PrinterInfo> currentPrinters = new List<PrinterInfo>();
        private readonly Font boldCellFont = UiTheme.Font(9F, FontStyle.Bold);

        // Shell
        private Panel pageHost;
        private readonly Panel[] pages = new Panel[5];
        private readonly Button[] navButtons = new Button[5];
        private Label lblTitle;
        private Label lblSubtitle;
        private Label lblAdminBadge;
        private Label lblSidebarMode;
        private Button btnElevate;
        private int activePage;

        // Dashboard
        private CheckBox chkRpc;
        private CheckBox chkPrivate;
        private CheckBox chkGuest;
        private CheckBox chkQueue;
        private CheckBox chkDriver;
        private CheckBox chkRpcPorts;
        private CheckBox chkDefaultPrinter;
        private CheckBox chkLegacy;
        private Label lblStatTotal;
        private Label lblStatProblems;
        private Label lblStatFixable;
        private Label lblStatus;
        private ProgressBar progress;
        private Button btnFixAll;
        private Button btnFixSelected;
        private Button btnReDiagnose;
        private Button btnExport;
        private DataGridView dgvDiag;
        private TextBox txtLog;

        public MainForm(RepairEngine engine)
        {
            this.engine = engine;
            this.isAdmin = Admin.IsAdmin();
            this.Font = UiTheme.Font(9.25F, FontStyle.Regular);
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.BackColor = UiTheme.Bg;
            this.ForeColor = UiTheme.Text;
            this.Text = AppInfo.DisplayName + " " + AppInfo.Version;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.MinimumSize = new Size(1080, 720);
            this.ClientSize = new Size(1200, 790);
            this.DoubleBuffered = true;
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();
            BindEngineEvents();
            PopulateCodes();

            optionTimer = new Timer();
            optionTimer.Interval = 380;
            optionTimer.Tick += async delegate { optionTimer.Stop(); if (!busy) await RunDiagnosisAsync(); };

            ReloadHistoryList();
            SwitchPage(0);
            AppendLogLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] [INFO] " + AppInfo.DisplayName + " " + AppInfo.Version + " 已启动（" + (isAdmin ? "管理员模式" : "只读模式") + "）");

            Log.LineAdded += OnLogLine;
            Shown += OnFormShown;
            FormClosed += OnFormClosed;
        }

        private void BindEngineEvents()
        {
            engine.Progress += delegate(CheckProgress p)
            {
                PostUi(delegate
                {
                    if (!busy || busyKind != "diagnose") return;
                    if (p.Index >= p.Total) lblStatus.Text = "正在汇总诊断结果...";
                    else lblStatus.Text = "正在检查 (" + (p.Index + 1) + "/" + p.Total + ")：" + p.Title;
                });
            };
            engine.FixStarted += delegate(DiagnosticResult d)
            {
                PostUi(delegate
                {
                    if (!busy) return;
                    lblStatus.Text = "正在修复：" + d.Title;
                });
            };
            engine.FixFinished += delegate(FixItemResult item)
            {
                PostUi(delegate
                {
                    if (!busy) return;
                    lblStatus.Text = "已处理：" + item.Title + " → " + TextUtil.StateLabel(item.After);
                });
            };
        }

        private void PostUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); } catch { }
        }

        private async void OnFormShown(object sender, EventArgs e)
        {
            if (Environment.GetEnvironmentVariable("PRINTER_SHARE_DOCTOR_NO_AUTO_DIAG") == "1") return;
            await RunDiagnosisAsync();
        }

        private void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            Log.LineAdded -= OnLogLine;
            if (optionTimer != null) optionTimer.Dispose();
        }

        private void OnLogLine(string line)
        {
            if (IsDisposed) return;
            PostUi(delegate { AppendLogLine(line); });
        }

        private void AppendLogLine(string line)
        {
            if (txtLog == null || txtLog.IsDisposed) return;
            if (txtLog.TextLength > 100000)
            {
                txtLog.Text = txtLog.Text.Substring(txtLog.TextLength - 50000);
            }
            txtLog.AppendText(line + Environment.NewLine);
            txtLog.SelectionStart = txtLog.TextLength;
            txtLog.ScrollToCaret();
        }

        private FixOptions GetOptions()
        {
            FixOptions options = new FixOptions();
            if (chkRpc != null) options.CompatRpc = chkRpc.Checked;
            if (chkPrivate != null) options.SwitchToPrivate = chkPrivate.Checked;
            if (chkGuest != null) options.AllowGuest = chkGuest.Checked;
            if (chkQueue != null) options.ClearQueue = chkQueue.Checked;
            if (chkDriver != null) options.AllowDriverInstall = chkDriver.Checked;
            if (chkRpcPorts != null) options.AllowRpcPorts = chkRpcPorts.Checked;
            if (chkDefaultPrinter != null) options.FixDefaultPrinter = chkDefaultPrinter.Checked;
            if (chkLegacy != null) options.LegacyCompat = chkLegacy.Checked;
            return options;
        }

        private void BuildUi()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = UiTheme.Bg;
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);
            root.ColumnCount = 2;
            root.RowCount = 1;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 226F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            root.Controls.Add(BuildSidebar(), 0, 0);
            root.Controls.Add(BuildContent(), 1, 0);
            Controls.Add(root);
        }

        private Panel BuildSidebar()
        {
            Panel sidebar = new Panel();
            sidebar.Dock = DockStyle.Fill;
            sidebar.BackColor = UiTheme.Sidebar;
            sidebar.Margin = new Padding(0);
            sidebar.Padding = new Padding(0);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.BackColor = UiTheme.Sidebar;
            layout.Margin = new Padding(0);
            layout.Padding = new Padding(0);
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100F));

            Panel brand = new Panel();
            brand.Dock = DockStyle.Fill;
            brand.Margin = new Padding(0);
            brand.BackColor = UiTheme.Sidebar;
            Label logo = new Label();
            logo.Text = "P";
            logo.Font = UiTheme.Font(15F, FontStyle.Bold);
            logo.ForeColor = Color.White;
            logo.BackColor = UiTheme.Accent;
            logo.TextAlign = ContentAlignment.MiddleCenter;
            logo.Size = new Size(38, 38);
            logo.Location = new Point(20, 26);
            brand.Controls.Add(logo);
            Label name = new Label();
            name.Text = "打印共享医生";
            name.Font = UiTheme.Font(14.5F, FontStyle.Bold);
            name.ForeColor = Color.White;
            name.AutoSize = true;
            name.Location = new Point(68, 22);
            brand.Controls.Add(name);
            Label tagline = new Label();
            tagline.Text = "PRINTER SHARE DOCTOR";
            tagline.Font = UiTheme.Font(6.8F, FontStyle.Regular);
            tagline.ForeColor = UiTheme.SidebarMuted;
            tagline.AutoSize = true;
            tagline.Location = new Point(70, 53);
            brand.Controls.Add(tagline);
            layout.Controls.Add(brand, 0, 0);

            FlowLayoutPanel nav = new FlowLayoutPanel();
            nav.Dock = DockStyle.Fill;
            nav.BackColor = UiTheme.Sidebar;
            nav.FlowDirection = FlowDirection.TopDown;
            nav.WrapContents = false;
            nav.Padding = new Padding(14, 10, 14, 6);
            nav.Margin = new Padding(0);
            string[] labels = new string[] { "01   诊断修复", "02   打印机与共享", "03   故障代码", "04   修复记录", "05   使用说明" };
            for (int i = 0; i < labels.Length; i++)
            {
                Button b = new Button();
                b.Text = labels[i];
                b.Width = 198;
                b.Height = 44;
                b.Margin = new Padding(0, 3, 0, 3);
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = new Padding(14, 0, 0, 0);
                b.Font = UiTheme.Font(10F, FontStyle.Regular);
                b.Cursor = Cursors.Hand;
                b.TabStop = false;
                int idx = i;
                b.Click += delegate { SwitchPage(idx); };
                navButtons[i] = b;
                nav.Controls.Add(b);
            }
            layout.Controls.Add(nav, 0, 1);

            Panel footer = new Panel();
            footer.Dock = DockStyle.Fill;
            footer.Margin = new Padding(0);
            footer.BackColor = Color.FromArgb(15, 23, 42);
            lblSidebarMode = new Label();
            lblSidebarMode.Text = isAdmin ? "管理员模式 · 修复功能已启用" : "只读模式 · 诊断功能可用";
            lblSidebarMode.Font = UiTheme.Font(8.25F, FontStyle.Regular);
            lblSidebarMode.ForeColor = isAdmin ? Color.FromArgb(134, 239, 172) : Color.FromArgb(253, 230, 138);
            lblSidebarMode.AutoSize = true;
            lblSidebarMode.Location = new Point(20, 12);
            footer.Controls.Add(lblSidebarMode);
            if (!isAdmin)
            {
                btnElevate = UiTheme.Button("以管理员身份重启", false);
                btnElevate.Size = new Size(170, 32);
                btnElevate.Location = new Point(20, 36);
                btnElevate.BackColor = Color.FromArgb(30, 41, 59);
                btnElevate.ForeColor = Color.White;
                btnElevate.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
                btnElevate.FlatAppearance.MouseOverBackColor = Color.FromArgb(51, 65, 85);
                btnElevate.Click += BtnElevateClick;
                footer.Controls.Add(btnElevate);
            }
            Label ver = new Label();
            ver.Text = "v" + AppInfo.Version + " · 数据保存在本机";
            ver.Font = UiTheme.Font(7.75F, FontStyle.Regular);
            ver.ForeColor = UiTheme.SidebarMuted;
            ver.AutoSize = true;
            ver.Location = new Point(20, 75);
            footer.Controls.Add(ver);
            layout.Controls.Add(footer, 0, 2);

            sidebar.Controls.Add(layout);
            return sidebar;
        }

        private void BtnElevateClick(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Application.ExecutablePath;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "未能启动管理员实例：" + ex.Message, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private Panel BuildContent()
        {
            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = UiTheme.Bg;
            content.Margin = new Padding(0);
            content.Padding = new Padding(0);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.BackColor = UiTheme.Bg;
            layout.Margin = new Padding(0);
            layout.Padding = new Padding(0);
            layout.ColumnCount = 1;
            layout.RowCount = 2;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.Controls.Add(BuildHeader(), 0, 0);

            pageHost = new Panel();
            pageHost.Dock = DockStyle.Fill;
            pageHost.BackColor = UiTheme.Bg;
            pageHost.Margin = new Padding(0);
            pageHost.Padding = new Padding(0);
            layout.Controls.Add(pageHost, 0, 1);
            content.Controls.Add(layout);

            pages[0] = BuildDashboardPage();
            pages[1] = BuildPrintersPage();
            pages[2] = BuildCodesPage();
            pages[3] = BuildHistoryPage();
            pages[4] = BuildGuidePage();
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = false;
                pageHost.Controls.Add(pages[i]);
            }
            return content;
        }

        private Panel BuildHeader()
        {
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.BackColor = UiTheme.Bg;
            header.Margin = new Padding(0);
            header.Padding = new Padding(0);
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 172F));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            Panel left = new Panel();
            left.Dock = DockStyle.Fill;
            left.Margin = new Padding(0);
            left.BackColor = UiTheme.Bg;
            lblTitle = new Label();
            lblTitle.AutoSize = true;
            lblTitle.Font = UiTheme.Font(16F, FontStyle.Bold);
            lblTitle.ForeColor = UiTheme.Text;
            lblTitle.Location = new Point(28, 13);
            lblTitle.BackColor = UiTheme.Bg;
            left.Controls.Add(lblTitle);
            lblSubtitle = new Label();
            lblSubtitle.AutoSize = true;
            lblSubtitle.Font = UiTheme.Font(9F, FontStyle.Regular);
            lblSubtitle.ForeColor = UiTheme.Muted;
            lblSubtitle.Location = new Point(30, 45);
            lblSubtitle.BackColor = UiTheme.Bg;
            left.Controls.Add(lblSubtitle);
            header.Controls.Add(left, 0, 0);

            lblAdminBadge = new Label();
            lblAdminBadge.AutoSize = false;
            lblAdminBadge.Size = new Size(136, 30);
            lblAdminBadge.Anchor = AnchorStyles.None;
            lblAdminBadge.TextAlign = ContentAlignment.MiddleCenter;
            lblAdminBadge.Font = UiTheme.Font(8.5F, FontStyle.Bold);
            lblAdminBadge.Text = isAdmin ? "管理员模式" : "只读模式";
            lblAdminBadge.BackColor = isAdmin ? Color.FromArgb(219, 234, 254) : Color.FromArgb(254, 243, 199);
            lblAdminBadge.ForeColor = isAdmin ? UiTheme.AccentDark : UiTheme.Warning;
            header.Controls.Add(lblAdminBadge, 1, 0);

            header.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen pen = new Pen(UiTheme.Border)) pe.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            return header;
        }

        private async void SwitchPage(int index)
        {
            if (index < 0 || index >= pages.Length) return;
            activePage = index;
            string[] titles = new string[] { "诊断修复", "打印机与共享", "故障代码速查", "修复记录与回滚", "使用说明" };
            string[] subs = new string[]
            {
                "一次检查 18 项服务、网络、共享、兼容性与队列配置，并按选项自动处理",
                "管理本机共享打印机、默认打印机、打印队列与网络打印机连接",
                "选择常见错误代码，查看原因与处理步骤，并可修复关联项目",
                "每次自动修复前后都会生成快照，可在本页撤销对应修改",
                "修复选项、快照范围、命令行与数据位置说明"
            };
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i] != null) pages[i].Visible = (i == index);
                Button b = navButtons[i];
                if (b == null) continue;
                bool active = i == index;
                b.BackColor = active ? UiTheme.Accent : UiTheme.Sidebar;
                b.ForeColor = active ? Color.White : UiTheme.SidebarText;
                b.FlatAppearance.MouseOverBackColor = active ? UiTheme.AccentDark : Color.FromArgb(30, 41, 59);
            }
            lblTitle.Text = titles[index];
            lblSubtitle.Text = subs[index];

            if (index == 1 && !busy) await LoadPrintersAsync(false);
            if (index == 2 && dgvCodes != null && dgvCodes.Rows.Count > 0 && dgvCodes.SelectedRows.Count == 0)
            {
                dgvCodes.ClearSelection();
                dgvCodes.Rows[0].Selected = true;
                dgvCodes.CurrentCell = dgvCodes.Rows[0].Cells[0];
            }
            if (index == 3) ReloadHistoryList();
            if (index == 0 && diagnosisStale && !busy)
            {
                diagnosisStale = false;
                await RunDiagnosisAsync();
            }
        }

        private Panel BuildDashboardPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = UiTheme.Bg;
            page.Margin = new Padding(0);
            page.Padding = new Padding(0);

            TableLayoutPanel outer = new TableLayoutPanel();
            outer.Dock = DockStyle.Fill;
            outer.BackColor = UiTheme.Bg;
            outer.Margin = new Padding(0);
            outer.Padding = new Padding(24, 14, 24, 16);
            outer.ColumnCount = 1;
            outer.RowCount = 5;
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 94F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 150F));

            // Summary cards.
            TableLayoutPanel cards = new TableLayoutPanel();
            cards.Dock = DockStyle.Fill;
            cards.BackColor = UiTheme.Bg;
            cards.Margin = new Padding(0, 0, 0, 6);
            cards.Padding = new Padding(0);
            cards.ColumnCount = 3;
            cards.RowCount = 1;
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            cards.Controls.Add(BuildStatCard("检查项目", "覆盖服务、网络、共享、队列与兼容性", out lblStatTotal), 0, 0);
            cards.Controls.Add(BuildStatCard("发现的问题", "异常与故障合计；提示项仅作参考", out lblStatProblems), 1, 0);
            cards.Controls.Add(BuildStatCard("当前可自动修复", "按下方修复选项实时计算", out lblStatFixable), 2, 0);
            outer.Controls.Add(cards, 0, 0);

            // Fix options.
            CardPanel optionsCard = new CardPanel();
            optionsCard.Dock = DockStyle.Fill;
            optionsCard.Margin = new Padding(0, 6, 0, 0);
            optionsCard.Padding = new Padding(12, 5, 8, 3);
            FlowLayoutPanel optionsFlow = new FlowLayoutPanel();
            optionsFlow.Dock = DockStyle.Fill;
            optionsFlow.BackColor = Color.Transparent;
            optionsFlow.FlowDirection = FlowDirection.LeftToRight;
            optionsFlow.WrapContents = true;
            optionsFlow.Padding = new Padding(0);
            optionsFlow.Margin = new Padding(0);

            Label optionsLabel = new Label();
            optionsLabel.Text = "修复选项";
            optionsLabel.Font = UiTheme.Font(8.75F, FontStyle.Bold);
            optionsLabel.ForeColor = UiTheme.Text;
            optionsLabel.AutoSize = true;
            optionsLabel.BackColor = Color.Transparent;
            optionsLabel.Margin = new Padding(0, 7, 8, 0);
            optionsFlow.Controls.Add(optionsLabel);

            chkRpc = MakeOptionCheck("RPC 兼容（0x11B）", true);
            chkPrivate = MakeOptionCheck("网络切为专用", true);
            chkGuest = MakeOptionCheck("允许来宾访问", false);
            chkQueue = MakeOptionCheck("清空打印队列", false);
            chkDriver = MakeOptionCheck("允许安装打印驱动", false);
            chkRpcPorts = MakeOptionCheck("添加专用网络 RPC 端口", true);
            chkDefaultPrinter = MakeOptionCheck("自动选择默认打印机", true);
            chkLegacy = MakeOptionCheck("旧版兼容（降低限制）", false);
            tips.SetToolTip(chkRpc, "将打印 RPC 认证隐私级别设为 0，并重启打印服务。修复 0x0000011B / 0x00000709 的常见原因；共享端与客户端都需设置。");
            tips.SetToolTip(chkPrivate, "把活动的公用网络切换为专用网络，再为专用网络启用共享与网络发现入站规则。不会对公用网络开放共享端口。");
            tips.SetToolTip(chkGuest, "允许不安全的来宾登录，并重启 Workstation 服务。仅在无密码共享且处于受控局域网时使用。");
            tips.SetToolTip(chkQueue, "停止 Print Spooler，先把队列文件备份进修复快照，再清空 spool\\PRINTERS 并重启服务。");
            tips.SetToolTip(chkDriver, "将 RestrictDriverInstallationToAdministrators 设为 0，让普通用户可以安装共享打印机驱动。");
            tips.SetToolTip(chkRpcPorts, "仅为活动的专用网络添加 TCP 135 与 TCP 49152–65535 入站规则：来源限本地子网，动态端口仅允许 spoolsv.exe。不会在公用网络开放端口。");
            tips.SetToolTip(chkDefaultPrinter, "仅当默认打印机缺失或状态异常时，才从状态正常的本地物理打印机中选择空闲优先的一台，并备份原设置。");
            tips.SetToolTip(chkLegacy, "仅在旧服务器或旧驱动明确要求时启用：允许 RPC over Named Pipes、旧驱动安装提示。会降低安全限制并重启打印服务；不关闭防火墙，不启用 SMB1。");
            optionsFlow.Controls.Add(chkRpc);
            optionsFlow.Controls.Add(chkPrivate);
            optionsFlow.Controls.Add(chkGuest);
            optionsFlow.Controls.Add(chkQueue);
            optionsFlow.Controls.Add(chkDriver);
            optionsFlow.Controls.Add(chkRpcPorts);
            optionsFlow.Controls.Add(chkDefaultPrinter);
            optionsFlow.Controls.Add(chkLegacy);
            optionsCard.Controls.Add(optionsFlow);
            outer.Controls.Add(optionsCard, 0, 1);

            // Status and action buttons.
            TableLayoutPanel actionRow = new TableLayoutPanel();
            actionRow.Dock = DockStyle.Fill;
            actionRow.BackColor = Color.Transparent;
            actionRow.Margin = new Padding(0, 5, 0, 4);
            actionRow.Padding = new Padding(0);
            actionRow.ColumnCount = 2;
            actionRow.RowCount = 1;
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            TableLayoutPanel statusArea = new TableLayoutPanel();
            statusArea.Dock = DockStyle.Fill;
            statusArea.BackColor = Color.Transparent;
            statusArea.Margin = new Padding(2, 0, 12, 0);
            statusArea.Padding = new Padding(0);
            statusArea.ColumnCount = 1;
            statusArea.RowCount = 2;
            statusArea.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            statusArea.RowStyles.Add(new RowStyle(SizeType.Absolute, 8F));
            lblStatus = new Label();
            lblStatus.Dock = DockStyle.Fill;
            lblStatus.AutoEllipsis = true;
            lblStatus.Text = "准备就绪，正在等待首次诊断。";
            lblStatus.Font = UiTheme.Font(9.25F, FontStyle.Regular);
            lblStatus.ForeColor = UiTheme.Muted;
            lblStatus.BackColor = Color.Transparent;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            statusArea.Controls.Add(lblStatus, 0, 0);
            progress = new ProgressBar();
            progress.Dock = DockStyle.Fill;
            progress.Margin = new Padding(0, 0, 0, 2);
            progress.Style = ProgressBarStyle.Marquee;
            progress.Visible = false;
            statusArea.Controls.Add(progress, 0, 1);
            actionRow.Controls.Add(statusArea, 0, 0);

            FlowLayoutPanel buttonFlow = new FlowLayoutPanel();
            buttonFlow.AutoSize = true;
            buttonFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttonFlow.FlowDirection = FlowDirection.RightToLeft;
            buttonFlow.WrapContents = false;
            buttonFlow.BackColor = Color.Transparent;
            buttonFlow.Margin = new Padding(0);
            buttonFlow.Padding = new Padding(0);
            buttonFlow.Anchor = AnchorStyles.Right;

            btnFixAll = UiTheme.Button("一键修复", true);
            btnFixAll.Width = 122;
            btnFixAll.Click += async delegate { await RunFixAsync(null); };
            buttonFlow.Controls.Add(btnFixAll);

            btnFixSelected = UiTheme.Button("修复选中", false);
            btnFixSelected.Width = 100;
            btnFixSelected.Click += async delegate { await HandleFixSelectedAsync(); };
            buttonFlow.Controls.Add(btnFixSelected);

            btnReDiagnose = UiTheme.Button("重新诊断", false);
            btnReDiagnose.Width = 98;
            btnReDiagnose.Click += async delegate { await RunDiagnosisAsync(); };
            buttonFlow.Controls.Add(btnReDiagnose);

            btnExport = UiTheme.Button("导出报告", false);
            btnExport.Width = 96;
            btnExport.Click += BtnExportClick;
            buttonFlow.Controls.Add(btnExport);
            actionRow.Controls.Add(buttonFlow, 1, 0);
            outer.Controls.Add(actionRow, 0, 2);

            // Diagnosis grid.
            CardPanel gridCard = new CardPanel();
            gridCard.Dock = DockStyle.Fill;
            gridCard.Margin = new Padding(0);
            gridCard.Padding = new Padding(8, 6, 8, 8);
            dgvDiag = new DataGridView();
            dgvDiag.Dock = DockStyle.Fill;
            UiTheme.StyleGrid(dgvDiag);
            DataGridViewTextBoxColumn colState = new DataGridViewTextBoxColumn();
            colState.Name = "state";
            colState.HeaderText = "状态";
            colState.Width = 72;
            colState.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            colState.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            colState.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            dgvDiag.Columns.Add(colState);
            DataGridViewTextBoxColumn colCat = new DataGridViewTextBoxColumn();
            colCat.Name = "category";
            colCat.HeaderText = "分类";
            colCat.Width = 104;
            colCat.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            colCat.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            dgvDiag.Columns.Add(colCat);
            DataGridViewTextBoxColumn colTitle = new DataGridViewTextBoxColumn();
            colTitle.Name = "title";
            colTitle.HeaderText = "检查项";
            colTitle.Width = 205;
            colTitle.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            dgvDiag.Columns.Add(colTitle);
            DataGridViewTextBoxColumn colDetail = new DataGridViewTextBoxColumn();
            colDetail.Name = "detail";
            colDetail.HeaderText = "诊断结果与建议";
            colDetail.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            colDetail.MinimumWidth = 260;
            dgvDiag.Columns.Add(colDetail);
            dgvDiag.SelectionChanged += delegate { UpdateActionButtons(); };
            dgvDiag.CellDoubleClick += DgvDiagCellDoubleClick;
            gridCard.Controls.Add(dgvDiag);
            outer.Controls.Add(gridCard, 0, 3);

            // Log panel.
            CardPanel logCard = new CardPanel();
            logCard.Dock = DockStyle.Fill;
            logCard.Margin = new Padding(0, 10, 0, 0);
            logCard.Padding = new Padding(14, 7, 12, 9);
            TableLayoutPanel logLayout = new TableLayoutPanel();
            logLayout.Dock = DockStyle.Fill;
            logLayout.BackColor = Color.Transparent;
            logLayout.Margin = new Padding(0);
            logLayout.Padding = new Padding(0);
            logLayout.ColumnCount = 1;
            logLayout.RowCount = 2;
            logLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            logLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Label logTitle = new Label();
            logTitle.Text = "运行日志";
            logTitle.Font = UiTheme.Font(8.5F, FontStyle.Bold);
            logTitle.ForeColor = UiTheme.Muted;
            logTitle.BackColor = Color.Transparent;
            logTitle.Dock = DockStyle.Fill;
            logTitle.TextAlign = ContentAlignment.MiddleLeft;
            logLayout.Controls.Add(logTitle, 0, 0);
            txtLog = new TextBox();
            txtLog.Dock = DockStyle.Fill;
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.BackColor = Color.White;
            txtLog.ForeColor = Color.FromArgb(71, 85, 105);
            txtLog.Font = new Font("Consolas", 8.25F);
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.WordWrap = true;
            txtLog.TabStop = false;
            logLayout.Controls.Add(txtLog, 0, 1);
            logCard.Controls.Add(logLayout);
            outer.Controls.Add(logCard, 0, 4);

            page.Controls.Add(outer);

            // Wire option changes after initial states have been applied.
            chkRpc.CheckedChanged += OptionChanged;
            chkPrivate.CheckedChanged += OptionChanged;
            chkGuest.CheckedChanged += OptionChanged;
            chkQueue.CheckedChanged += OptionChanged;
            chkDriver.CheckedChanged += OptionChanged;
            chkRpcPorts.CheckedChanged += OptionChanged;
            chkDefaultPrinter.CheckedChanged += OptionChanged;
            chkLegacy.CheckedChanged += OptionChanged;
            return page;
        }

        private CardPanel BuildStatCard(string caption, string hint, out Label valueLabel)
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 10, 0);
            card.Padding = new Padding(0);
            Label value = new Label();
            value.Text = "–";
            value.Font = UiTheme.Font(22F, FontStyle.Bold);
            value.ForeColor = UiTheme.Text;
            value.AutoSize = true;
            value.BackColor = Color.Transparent;
            value.Location = new Point(18, 8);
            card.Controls.Add(value);
            Label cap = new Label();
            cap.Text = caption;
            cap.Font = UiTheme.Font(9.25F, FontStyle.Bold);
            cap.ForeColor = Color.FromArgb(51, 65, 85);
            cap.AutoSize = true;
            cap.BackColor = Color.Transparent;
            cap.Location = new Point(20, 49);
            card.Controls.Add(cap);
            Label h = new Label();
            h.Text = hint;
            h.Font = UiTheme.Font(7.75F, FontStyle.Regular);
            h.ForeColor = UiTheme.Muted;
            h.AutoSize = true;
            h.BackColor = Color.Transparent;
            h.Location = new Point(20, 68);
            card.Controls.Add(h);
            valueLabel = value;
            return card;
        }

        private CheckBox MakeOptionCheck(string text, bool isChecked)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Checked = isChecked;
            cb.AutoSize = true;
            cb.Font = UiTheme.Font(9F, FontStyle.Regular);
            cb.ForeColor = UiTheme.Text;
            cb.BackColor = Color.Transparent;
            cb.Margin = new Padding(2, 7, 8, 0);
            cb.Cursor = Cursors.Hand;
            return cb;
        }

        private void OptionChanged(object sender, EventArgs e)
        {
            UpdateStats();
            if (busy) return;
            if (optionTimer != null)
            {
                optionTimer.Stop();
                optionTimer.Start();
            }
            lblStatus.Text = "修复选项已变更，正在重新诊断...";
        }

        private void UpdateStats()
        {
            if (lblStatTotal == null) return;
            FixOptions options = GetOptions();
            int problems = 0, fixable = 0;
            foreach (DiagnosticResult d in currentResults)
            {
                if (d.IsProblem) problems++;
                if (engine.IsFixableNow(d, options)) fixable++;
            }
            lblStatTotal.Text = currentResults.Count.ToString();
            lblStatProblems.Text = problems.ToString();
            lblStatFixable.Text = fixable.ToString();
            lblStatProblems.ForeColor = problems > 0 ? UiTheme.Warning : UiTheme.Success;
            lblStatFixable.ForeColor = fixable > 0 ? UiTheme.Accent : UiTheme.Text;
        }

        private int CountProblems(List<DiagnosticResult> results)
        {
            int n = 0;
            foreach (DiagnosticResult d in results) if (d.IsProblem) n++;
            return n;
        }

        private int CountFixable(List<DiagnosticResult> results, FixOptions options)
        {
            int n = 0;
            foreach (DiagnosticResult d in results) if (engine.IsFixableNow(d, options)) n++;
            return n;
        }

        private string BuildDetailText(DiagnosticResult d, FixOptions options)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(d.Summary);
            if (!string.IsNullOrEmpty(d.Advice)) sb.Append(Environment.NewLine).Append("建议：").Append(d.Advice);
            if (d.IsProblem && d.AutoFixable && d.Option != FixOption.None && !options.IsEnabled(d.Option))
                sb.Append(Environment.NewLine).Append("需启用选项：").Append(FixOptions.OptionLabel(d.Option)).Append("（修复后生效）");
            return sb.ToString();
        }

        private void RenderResults(List<DiagnosticResult> results)
        {
            FixOptions options = GetOptions();
            dgvDiag.SuspendLayout();
            dgvDiag.Rows.Clear();
            foreach (DiagnosticResult d in results)
            {
                string detail = BuildDetailText(d, options);
                int index = dgvDiag.Rows.Add(TextUtil.StateLabel(d.State), d.Category, d.Title, detail);
                DataGridViewRow row = dgvDiag.Rows[index];
                row.Tag = d;
                DataGridViewCell stateCell = row.Cells[0];
                stateCell.Style.BackColor = UiTheme.StateBack(d.State);
                stateCell.Style.ForeColor = UiTheme.StateFore(d.State);
                stateCell.Style.SelectionBackColor = UiTheme.StateBack(d.State);
                stateCell.Style.SelectionForeColor = UiTheme.StateFore(d.State);
                stateCell.Style.Font = boldCellFont;
                row.Cells[3].ToolTipText = d.Summary + (string.IsNullOrEmpty(d.Advice) ? "" : Environment.NewLine + Environment.NewLine + "建议：" + d.Advice);
                row.Cells[2].ToolTipText = d.Title;
            }
            dgvDiag.ResumeLayout();
            dgvDiag.ClearSelection();
            UpdateStats();
            UpdateActionButtons();
        }

        private void DgvDiagCellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DiagnosticResult d = dgvDiag.Rows[e.RowIndex].Tag as DiagnosticResult;
            if (d == null) return;
            string message = "【" + TextUtil.StateLabel(d.State) + "】" + d.Title + Environment.NewLine + Environment.NewLine + d.Summary;
            if (!string.IsNullOrEmpty(d.Advice)) message += Environment.NewLine + Environment.NewLine + "建议：" + d.Advice;
            MessageBox.Show(this, message, d.Category + " · " + d.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void UpdateActionButtons()
        {
            bool idle = !busy;
            bool ready = isAdmin && idle;
            UiTheme.SetButtonEnabled(btnReDiagnose, idle, false);
            UiTheme.SetButtonEnabled(btnFixAll, ready, true);
            UiTheme.SetButtonEnabled(btnExport, idle && currentResults.Count > 0, false);
            UiTheme.SetButtonEnabled(btnFixSelected, ready && dgvDiag != null && dgvDiag.SelectedRows.Count > 0, false);
            if (chkRpc != null) chkRpc.Enabled = idle;
            if (chkPrivate != null) chkPrivate.Enabled = idle;
            if (chkGuest != null) chkGuest.Enabled = idle;
            if (chkQueue != null) chkQueue.Enabled = idle;
            if (chkDriver != null) chkDriver.Enabled = idle;
            if (chkRpcPorts != null) chkRpcPorts.Enabled = idle;
            if (chkDefaultPrinter != null) chkDefaultPrinter.Enabled = idle;
            if (chkLegacy != null) chkLegacy.Enabled = idle;
            UpdatePageButtons(idle, ready);
        }

        private void SetBusy(bool value)
        {
            busy = value;
            if (progress != null)
            {
                if (value)
                {
                    progress.Visible = true;
                    progress.Style = ProgressBarStyle.Marquee;
                }
                else
                {
                    progress.Style = ProgressBarStyle.Continuous;
                    progress.Value = 0;
                    progress.Visible = false;
                }
            }
            UpdateActionButtons();
        }

        private FormWindowState preSafeWindowState = FormWindowState.Normal;
        private bool shellSafeMinimized;

        private bool OverlayDetected()
        {
            try
            {
                foreach (ProcessModule module in Process.GetCurrentProcess().Modules)
                {
                    string n = module.ModuleName ?? "";
                    if (n.IndexOf("GPP64", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("GamePP", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("GamePPSDK", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            catch
            {
            }
            try
            {
                // The overlay may be injected asynchronously after the first paint;
                // its SDK directory is a stable early signal.
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (local.Length > 0 && (Directory.Exists(Path.Combine(local, "GamePPSDK")) || Directory.Exists(Path.Combine(local, "GamePP"))))
                    return true;
            }
            catch
            {
            }
            return false;
        }

        private async Task<bool> ShellSafeEnabledAsync()
        {
            string raw = Environment.GetEnvironmentVariable("PRINTER_SHARE_DOCTOR_GUI_SAFE");
            if (raw == "1") return true;
            if (raw == "0") return false;
            // Auto mode: give late-injected overlay modules a moment to appear.
            for (int i = 0; i < 4; i++)
            {
                if (OverlayDetected()) return true;
                await Task.Delay(150);
            }
            return OverlayDetected();
        }

        private async Task EnterShellSafeModeAsync()
        {
            if (!(await ShellSafeEnabledAsync())) return;
            if (WindowState != FormWindowState.Minimized)
            {
                preSafeWindowState = WindowState;
                WindowState = FormWindowState.Minimized;
                shellSafeMinimized = true;
            }
            // Let the window manager finish minimizing before child processes run.
            await Task.Delay(300);
        }

        private void LeaveShellSafeMode()
        {
            if (!shellSafeMinimized) return;
            shellSafeMinimized = false;
            if (IsDisposed) return;
            try
            {
                Show();
                WindowState = preSafeWindowState;
                Activate();
            }
            catch
            {
            }
        }

        private async Task RunDiagnosisAsync()
        {
            if (busy) return;
            FixOptions options = GetOptions();
            busyKind = "diagnose";
            SetBusy(true);
            lblStatus.Text = "正在检查系统配置，请稍候...";
            try
            {
                await EnterShellSafeModeAsync();
                List<DiagnosticResult> results = await Task.Run(delegate { return engine.Diagnose(options); });
                LeaveShellSafeMode();
                if (IsDisposed) return;
                currentResults = results;
                RenderResults(results);
                int problems = CountProblems(results);
                int fixable = CountFixable(results, options);
                if (results.Count == 0) lblStatus.Text = "诊断未返回结果，请点击“重新诊断”重试。";
                else if (problems == 0) lblStatus.Text = "诊断完成：未发现需要修复的问题。";
                else if (fixable == 0) lblStatus.Text = "诊断完成：发现 " + problems + " 个问题，当前选项下没有可自动处理的项目。";
                else lblStatus.Text = "诊断完成：发现 " + problems + " 个问题，其中 " + fixable + " 项可按当前选项自动修复。";
                AppendLogLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] [INFO] 诊断完成：问题 " + problems + " 项，可自动修复 " + fixable + " 项");
            }
            catch (Exception ex)
            {
                LeaveShellSafeMode();
                Log.Error("诊断失败: " + ex);
                if (!IsDisposed)
                {
                    lblStatus.Text = "诊断过程出错：" + TextUtil.Truncate(ex.Message, 100);
                    MessageBox.Show(this, "诊断过程出错：" + ex.Message + "\n详情已写入运行日志。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                busyKind = "";
                LeaveShellSafeMode();
                if (!IsDisposed) SetBusy(false);
            }
        }

        private DiagnosticResult SelectedDiagnostic()
        {
            if (dgvDiag == null || dgvDiag.SelectedRows.Count == 0) return null;
            return dgvDiag.SelectedRows[0].Tag as DiagnosticResult;
        }

        private async Task HandleFixSelectedAsync()
        {
            if (busy) return;
            if (!isAdmin) { ShowNeedAdmin(); return; }
            DiagnosticResult d = SelectedDiagnostic();
            if (d == null)
            {
                MessageBox.Show(this, "请先在诊断列表中选中一条检查结果。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            FixOptions options = GetOptions();
            if (!d.IsProblem)
            {
                MessageBox.Show(this, "“" + d.Title + "”当前状态为“" + TextUtil.StateLabel(d.State) + "”，无需修复。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!d.AutoFixable)
            {
                MessageBox.Show(this, "“" + d.Title + "”不属于自动修复项目，请按以下建议处理：" + Environment.NewLine + Environment.NewLine + d.Advice, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!options.IsEnabled(d.Option))
            {
                MessageBox.Show(this, "“" + d.Title + "”需要先启用修复选项“" + FixOptions.OptionLabel(d.Option) + "”。" + Environment.NewLine + Environment.NewLine + d.Advice, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            await RunFixAsync(new string[] { d.Id });
        }

        private void ShowNeedAdmin()
        {
            MessageBox.Show(this, "该操作需要管理员权限。请关闭本窗口后，右键程序选择“以管理员身份运行”，或使用左侧的“以管理员身份重启”按钮。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private async Task RunFixAsync(string[] ids)
        {
            if (busy) return;
            if (!isAdmin) { ShowNeedAdmin(); return; }
            FixOptions options = GetOptions();
            busyKind = "fix";
            SetBusy(true);
            lblStatus.Text = ids == null ? "正在诊断并执行一键修复..." : "正在诊断并修复所选项目...";
            try
            {
                await EnterShellSafeModeAsync();
                FixReport report;
                if (ids == null)
                {
                    report = await Task.Run(delegate { return engine.FixAll(options); });
                }
                else
                {
                    string[] copy = ids;
                    report = await Task.Run(delegate { return engine.FixSelected(copy, options); });
                }
                LeaveShellSafeMode();
                if (IsDisposed || report == null) return;
                currentResults = report.After;
                RenderResults(report.After);
                ReloadHistoryList();

                if (!report.Admin) lblStatus.Text = "当前进程不是管理员，未执行修复。";
                else if (report.Items.Count == 0) lblStatus.Text = "没有符合当前选项、可自动处理的异常项目。";
                else lblStatus.Text = "修复完成：处理 " + report.Items.Count + " 项，改动 " + report.ChangedCount + " 项，剩余问题 " + report.RemainingProblems + " 项。";
                if (report.ChangedCount > 0)
                    AppendLogLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] [FIX ] 本轮实际改动 " + report.ChangedCount + " 项，快照：" + (report.SnapshotDir ?? "无"));
                ShowFixSummary(report);
            }
            catch (Exception ex)
            {
                LeaveShellSafeMode();
                Log.Error("修复过程异常: " + ex);
                if (!IsDisposed)
                {
                    lblStatus.Text = "修复过程出错：" + TextUtil.Truncate(ex.Message, 100);
                    MessageBox.Show(this, "修复过程出错：" + ex.Message + "\n已完成的修改可能已有快照，可在“修复记录”中查看。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                busyKind = "";
                LeaveShellSafeMode();
                if (!IsDisposed) SetBusy(false);
            }
        }

        private void ShowFixSummary(FixReport report)
        {
            if (busyKind != "fix") return;
            if (!report.Admin)
            {
                MessageBox.Show(this, "当前进程没有管理员权限，未执行任何修复。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (report.Items.Count == 0)
            {
                MessageBox.Show(this, "当前没有符合修复选项、可自动处理的异常项目。" + Environment.NewLine + Environment.NewLine + "若列表仍有异常，请勾选对应选项后重试，或按诊断建议手动处理。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("处理 " + report.Items.Count + " 项，实际改动 " + report.ChangedCount + " 项，剩余问题 " + report.RemainingProblems + " 项。");
            sb.AppendLine();
            int shown = 0;
            foreach (FixItemResult item in report.Items)
            {
                if (!item.Changed && item.Success) continue;
                string label = !item.Success ? "未解决" : (item.Changed ? "已修复" : "无需改动");
                sb.AppendLine("[" + label + "] " + item.Title);
                if (shown < 6) sb.AppendLine("    " + TextUtil.Truncate(item.Message, 180));
                shown++;
                if (shown >= 8)
                {
                    sb.AppendLine("    …其余项目请查看运行日志。");
                    break;
                }
            }
            if (report.RemainingProblems > 0)
            {
                sb.AppendLine();
                sb.AppendLine("仍需处理：");
                int left = 0;
                foreach (DiagnosticResult d in report.After)
                {
                    if (!d.IsProblem) continue;
                    sb.AppendLine("  · " + d.Title + "：" + (string.IsNullOrEmpty(d.Advice) ? d.Summary : d.Advice));
                    left++;
                    if (left >= 5) break;
                }
            }
            if (!string.IsNullOrEmpty(report.SnapshotDir))
            {
                sb.AppendLine();
                sb.AppendLine("修复快照：" + report.SnapshotDir);
                sb.AppendLine("可在“修复记录”页撤销其中的注册表、服务、网络、打印机共享和队列文件改动。");
            }
            MessageBox.Show(this, sb.ToString(), "修复结果", MessageBoxButtons.OK, report.RemainingProblems == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        private void BtnExportClick(object sender, EventArgs e)
        {
            if (busy) return;
            if (currentResults.Count == 0)
            {
                MessageBox.Show(this, "请先完成一次诊断，再导出报告。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "导出诊断报告";
                dialog.Filter = "HTML 报告 (*.html)|*.html|JSON 报告 (*.json)|*.json";
                dialog.FileName = "打印机共享诊断报告_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".html";
                dialog.OverwritePrompt = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    FixOptions options = GetOptions();
                    string path = dialog.FileName;
                    if (dialog.FilterIndex == 2 || path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        ReportBuilder.SaveJson(path, currentResults, options);
                    }
                    else
                    {
                        ReportBuilder.SaveHtml(path, currentResults, options);
                    }
                    Log.Info("已导出诊断报告: " + path);
                    lblStatus.Text = "诊断报告已导出：" + path;
                    DialogResult open = MessageBox.Show(this, "报告已导出：" + path + Environment.NewLine + Environment.NewLine + "现在打开报告吗？", AppInfo.DisplayName, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (open == DialogResult.Yes)
                    {
                        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出报告失败：" + ex.Message, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
