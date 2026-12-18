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
    public partial class MainForm
    {
        private PrinterListView printerList;
        private Label lblPrinterCount;
        private Label lblPrinterStatus;
        private TextBox txtShareName;
        private TextBox txtConnection;
        private Button btnRefreshPrinters;
        private Button btnShare;
        private Button btnDefault;
        private Button btnClearQueue;
        private Button btnRestartSpooler;
        private Button btnSettings;
        private Button btnAddConnection;
        private string selectedPrinterName = "";
        private bool loadingPrinters;

        private DataGridView dgvCodes;
        private Label lblCodeTitle;
        private TextBox txtCodeMeaning;
        private TextBox txtCodeCauses;
        private TextBox txtCodeSteps;
        private Label lblCodeStatus;
        private Button btnFixCode;
        private ErrorCodeInfo currentCodeInfo;

        private DataGridView dgvHistory;
        private Label lblHistoryInfo;
        private Button btnRefreshHistory;
        private Button btnRollback;
        private Button btnOpenData;

        private RichTextBox txtGuide;
        private bool diagnosisStale;

        private Panel NewPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = UiTheme.Bg;
            page.Margin = new Padding(0);
            page.Padding = new Padding(0);
            return page;
        }

        private TextBox MakeReadonlyBox()
        {
            TextBox box = new TextBox();
            box.Dock = DockStyle.Fill;
            box.Multiline = true;
            box.ReadOnly = true;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.ForeColor = UiTheme.Text;
            box.Font = UiTheme.Font(9.25F, FontStyle.Regular);
            box.TabStop = false;
            return box;
        }

        private Panel BuildPrintersPage()
        {
            Panel page = NewPage();
            TableLayoutPanel outer = new TableLayoutPanel();
            outer.Dock = DockStyle.Fill;
            outer.BackColor = UiTheme.Bg;
            outer.Padding = new Padding(24, 14, 24, 16);
            outer.Margin = new Padding(0);
            outer.ColumnCount = 1;
            outer.RowCount = 3;
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 148F));

            TableLayoutPanel top = new TableLayoutPanel();
            top.Dock = DockStyle.Fill;
            top.BackColor = Color.Transparent;
            top.Margin = new Padding(0);
            top.ColumnCount = 3;
            top.RowCount = 1;
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 186F));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96F));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            lblPrinterCount = new Label();
            lblPrinterCount.Dock = DockStyle.Fill;
            lblPrinterCount.Text = "本机打印机：读取中...";
            lblPrinterCount.Font = UiTheme.Font(9.25F, FontStyle.Bold);
            lblPrinterCount.ForeColor = UiTheme.Text;
            lblPrinterCount.TextAlign = ContentAlignment.MiddleLeft;
            top.Controls.Add(lblPrinterCount, 0, 0);
            lblPrinterStatus = new Label();
            lblPrinterStatus.Dock = DockStyle.Fill;
            lblPrinterStatus.Text = "选择打印机后可设置共享、默认打印机或清空队列。";
            lblPrinterStatus.Font = UiTheme.Font(9F, FontStyle.Regular);
            lblPrinterStatus.ForeColor = UiTheme.Muted;
            lblPrinterStatus.AutoEllipsis = true;
            lblPrinterStatus.TextAlign = ContentAlignment.MiddleLeft;
            top.Controls.Add(lblPrinterStatus, 1, 0);
            btnRefreshPrinters = UiTheme.Button("刷新列表", false);
            btnRefreshPrinters.Width = 92;
            btnRefreshPrinters.Height = 32;
            btnRefreshPrinters.Anchor = AnchorStyles.Right;
            btnRefreshPrinters.Click += async delegate { await LoadPrintersAsync(true); };
            top.Controls.Add(btnRefreshPrinters, 2, 0);
            outer.Controls.Add(top, 0, 0);

            CardPanel gridCard = new CardPanel();
            gridCard.Dock = DockStyle.Fill;
            gridCard.Margin = new Padding(0, 6, 0, 0);
            gridCard.Padding = new Padding(8, 6, 8, 8);
            printerList = new PrinterListView();
            printerList.Dock = DockStyle.Fill;
            printerList.SelectionChanged += OnPrinterSelectionChanged;
            gridCard.Controls.Add(printerList);
            outer.Controls.Add(gridCard, 0, 1);

            CardPanel actionCard = new CardPanel();
            actionCard.Dock = DockStyle.Fill;
            actionCard.Margin = new Padding(0, 10, 0, 0);
            actionCard.Padding = new Padding(12, 7, 12, 7);
            TableLayoutPanel actionLayout = new TableLayoutPanel();
            actionLayout.Dock = DockStyle.Fill;
            actionLayout.BackColor = Color.Transparent;
            actionLayout.Margin = new Padding(0);
            actionLayout.ColumnCount = 1;
            actionLayout.RowCount = 3;
            actionLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.34F));
            actionLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));
            actionLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33F));

            FlowLayoutPanel row1 = MakeActionRow();
            Label lShare = MakeActionLabel("共享名");
            txtShareName = new TextBox();
            txtShareName.Width = 230;
            txtShareName.Font = UiTheme.Font(9.25F, FontStyle.Regular);
            txtShareName.Margin = new Padding(0, 5, 8, 0);
            btnShare = UiTheme.Button("启用/修改共享", false);
            btnShare.Width = 132;
            btnShare.Height = 32;
            btnShare.Margin = new Padding(0, 0, 8, 0);
            btnShare.Click += BtnShareClick;
            btnDefault = UiTheme.Button("设为默认", false);
            btnDefault.Width = 96;
            btnDefault.Height = 32;
            btnDefault.Margin = new Padding(0);
            btnDefault.Click += BtnDefaultClick;
            tips.SetToolTip(txtShareName, "共享名可使用中文、字母、数字与空格，不能包含 \\ / : * ? \" < > | 等字符。");
            row1.Controls.Add(lShare);
            row1.Controls.Add(txtShareName);
            row1.Controls.Add(btnShare);
            row1.Controls.Add(btnDefault);
            actionLayout.Controls.Add(row1, 0, 0);

            FlowLayoutPanel row2 = MakeActionRow();
            btnClearQueue = UiTheme.Button("清空此打印机队列", false);
            btnClearQueue.Width = 146;
            btnClearQueue.Height = 32;
            btnClearQueue.Margin = new Padding(0, 0, 8, 0);
            btnClearQueue.Click += BtnClearQueueClick;
            btnRestartSpooler = UiTheme.Button("重启打印服务", false);
            btnRestartSpooler.Width = 124;
            btnRestartSpooler.Height = 32;
            btnRestartSpooler.Margin = new Padding(0, 0, 8, 0);
            btnRestartSpooler.Click += BtnRestartSpoolerClick;
            btnSettings = UiTheme.Button("打开系统打印机设置", false);
            btnSettings.Width = 156;
            btnSettings.Height = 32;
            btnSettings.Margin = new Padding(0);
            btnSettings.Click += BtnSettingsClick;
            row2.Controls.Add(btnClearQueue);
            row2.Controls.Add(btnRestartSpooler);
            row2.Controls.Add(btnSettings);
            actionLayout.Controls.Add(row2, 0, 1);

            FlowLayoutPanel row3 = MakeActionRow();
            Label lAdd = MakeActionLabel("添加网络打印机");
            txtConnection = new TextBox();
            txtConnection.Width = 330;
            txtConnection.Font = UiTheme.Font(9.25F, FontStyle.Regular);
            txtConnection.Margin = new Padding(0, 5, 8, 0);
            txtConnection.Text = @"\\服务器\打印机共享名";
            txtConnection.ForeColor = Color.FromArgb(71, 85, 105);
            txtConnection.Enter += delegate { if (txtConnection.Text == @"\\服务器\打印机共享名") { txtConnection.Text = ""; txtConnection.ForeColor = UiTheme.Text; } };
            txtConnection.Leave += delegate { if (txtConnection.Text.Trim().Length == 0) { txtConnection.Text = @"\\服务器\打印机共享名"; txtConnection.ForeColor = Color.FromArgb(71, 85, 105); } };
            btnAddConnection = UiTheme.Button("添加连接", false);
            btnAddConnection.Width = 106;
            btnAddConnection.Height = 32;
            btnAddConnection.Margin = new Padding(0, 0, 10, 0);
            btnAddConnection.Click += BtnAddConnectionClick;
            Label lAddHint = new Label();
            lAddHint.Text = "例：\\\\192.168.1.10\\HP LaserJet";
            lAddHint.Font = UiTheme.Font(8.25F, FontStyle.Regular);
            lAddHint.ForeColor = UiTheme.Muted;
            lAddHint.AutoSize = true;
            lAddHint.BackColor = Color.Transparent;
            lAddHint.Margin = new Padding(0, 9, 0, 0);
            row3.Controls.Add(lAdd);
            row3.Controls.Add(txtConnection);
            row3.Controls.Add(btnAddConnection);
            row3.Controls.Add(lAddHint);
            actionLayout.Controls.Add(row3, 0, 2);

            actionCard.Controls.Add(actionLayout);
            outer.Controls.Add(actionCard, 0, 2);
            page.Controls.Add(outer);
            return page;
        }

        private FlowLayoutPanel MakeActionRow()
        {
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.Dock = DockStyle.Fill;
            row.BackColor = Color.Transparent;
            row.FlowDirection = FlowDirection.LeftToRight;
            row.WrapContents = false;
            row.Margin = new Padding(0);
            row.Padding = new Padding(0);
            return row;
        }

        private Label MakeActionLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = UiTheme.Font(9F, FontStyle.Regular);
            l.ForeColor = UiTheme.Muted;
            l.BackColor = Color.Transparent;
            l.Margin = new Padding(0, 9, 7, 0);
            return l;
        }

        private void UpdatePageButtons(bool idle, bool ready)
        {
            UiTheme.SetButtonEnabled(btnRefreshPrinters, idle && !loadingPrinters, false);
            UiTheme.SetButtonEnabled(btnShare, ready, false);
            UiTheme.SetButtonEnabled(btnDefault, ready, false);
            UiTheme.SetButtonEnabled(btnClearQueue, ready, false);
            UiTheme.SetButtonEnabled(btnRestartSpooler, ready, false);
            UiTheme.SetButtonEnabled(btnAddConnection, ready, false);
            UiTheme.SetButtonEnabled(btnSettings, idle, false);
            if (txtShareName != null) txtShareName.Enabled = ready;
            if (txtConnection != null) txtConnection.Enabled = ready;
            UiTheme.SetButtonEnabled(btnFixCode, ready && currentCodeInfo != null, true);
            UiTheme.SetButtonEnabled(btnRefreshHistory, idle, false);
            UiTheme.SetButtonEnabled(btnRollback, ready && dgvHistory != null && dgvHistory.SelectedRows.Count > 0, false);
            UiTheme.SetButtonEnabled(btnOpenData, true, false);
        }

        private async Task LoadPrintersAsync(bool showErrors)
        {
            if (busy || loadingPrinters) return;
            loadingPrinters = true;
            Log.Info("开始读取本机打印机列表。");
            if (lblPrinterCount != null) lblPrinterCount.Text = "本机打印机：读取中...";
            UpdateActionButtons();
            try
            {
                await EnterShellSafeModeAsync();
                List<PrinterInfo> list = await Task.Run(delegate { return PrinterService.GetPrinters(); });
                LeaveShellSafeMode();
                if (IsDisposed) return;
                Log.Info("已读取本机打印机 " + list.Count + " 台。");
                currentPrinters = list;
                RenderPrinters();
                lblPrinterCount.Text = "本机打印机：" + list.Count + " 台";
                if (list.Count == 0) lblPrinterStatus.Text = "未发现本机打印机；可在下方添加网络打印机连接。";
            }
            catch (Exception ex)
            {
                LeaveShellSafeMode();
                if (IsDisposed) return;
                currentPrinters = new List<PrinterInfo>();
                if (printerList != null) printerList.SetPrinters(currentPrinters);
                selectedPrinterName = "";
                lblPrinterCount.Text = "读取失败";
                lblPrinterStatus.Text = "未能读取打印机列表：" + TextUtil.Truncate(ex.Message, 100);
                Log.Warn("读取打印机列表失败: " + ex.Message);
                if (showErrors)
                    MessageBox.Show(this, "未能读取打印机列表：" + ex.Message + "\n\n请先到“诊断修复”页检查 Print Spooler 服务。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                LeaveShellSafeMode();
                loadingPrinters = false;
                if (!IsDisposed) UpdateActionButtons();
            }
        }

        private void RenderPrinters()
        {
            if (printerList == null) return;
            printerList.SetPrinters(currentPrinters);
            UpdateActionButtons();
        }

        private void OnPrinterSelectionChanged()
        {
            PrinterInfo p = printerList == null ? null : printerList.SelectedPrinter;
            if (p == null)
            {
                selectedPrinterName = "";
                UpdateActionButtons();
                return;
            }
            selectedPrinterName = p.Name;
            txtShareName.Text = string.IsNullOrEmpty(p.ShareName) ? p.Name : p.ShareName;
            lblPrinterStatus.Text = "已选择：" + p.Name + "，可直接在下方修改共享名、设为默认或清空队列。";
            UpdateActionButtons();
        }

        private bool RequireSelectedPrinter()
        {
            if (!string.IsNullOrEmpty(selectedPrinterName)) return true;
            MessageBox.Show(this, "请先在打印机列表中选择一台打印机。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        private async Task ExecutePrinterActionAsync(string startStatus, string title, Func<BackupManager, string> action, bool refreshPrinters)
        {
            if (busy) return;
            if (!isAdmin) { ShowNeedAdmin(); return; }
            busyKind = "printer";
            SetBusy(true);
            lblPrinterStatus.Text = startStatus;
            string result = null;
            string error = null;
            string snapshot = null;
            try
            {
                await EnterShellSafeModeAsync();
                BackupManager bm = new BackupManager();
                result = await Task.Run(delegate { return action(bm); });
                LeaveShellSafeMode();
                snapshot = bm.SnapshotDir;
            }
            catch (Exception ex)
            {
                LeaveShellSafeMode();
                error = ex.Message;
                Log.Error(title + "失败: " + ex.Message);
            }
            finally
            {
                busyKind = "";
                LeaveShellSafeMode();
                if (!IsDisposed) SetBusy(false);
            }
            if (IsDisposed) return;
            if (error != null)
            {
                lblPrinterStatus.Text = title + "失败：" + TextUtil.Truncate(error, 100);
                MessageBox.Show(this, title + "失败：" + error, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            diagnosisStale = true;
            if (snapshot != null) ReloadHistoryList();
            if (refreshPrinters) await LoadPrintersAsync(false);
            if (IsDisposed) return;
            lblPrinterStatus.Text = result;
            string message = result;
            if (snapshot != null)
            {
                message += Environment.NewLine + Environment.NewLine + "修复快照：" + snapshot;
                message += Environment.NewLine + "可在“修复记录”页撤销已记录的注册表、服务、网络、打印机共享和队列文件改动。";
            }
            MessageBox.Show(this, message, title + "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private async void BtnShareClick(object sender, EventArgs e)
        {
            if (busy || !isAdmin) { if (!isAdmin) ShowNeedAdmin(); return; }
            if (!RequireSelectedPrinter()) return;
            string share = txtShareName.Text.Trim();
            string error = PrinterService.ValidateShareName(share);
            if (error != null)
            {
                MessageBox.Show(this, error + "。共享名可使用中文、字母、数字和空格，不能包含 \\ / : * ? \" < > | 等字符。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string name = selectedPrinterName;
            await ExecutePrinterActionAsync("正在启用或修改打印机共享...", "启用共享", delegate(BackupManager bm)
            {
                return PrinterService.SetPrinterShare(name, share, bm);
            }, true);
        }

        private async void BtnDefaultClick(object sender, EventArgs e)
        {
            if (busy || !isAdmin) { if (!isAdmin) ShowNeedAdmin(); return; }
            if (!RequireSelectedPrinter()) return;
            string name = selectedPrinterName;
            await ExecutePrinterActionAsync("正在设置默认打印机...", "设置默认打印机", delegate(BackupManager bm)
            {
                return PrinterService.SetDefault(name, bm);
            }, true);
        }

        private async void BtnClearQueueClick(object sender, EventArgs e)
        {
            if (busy || !isAdmin) { if (!isAdmin) ShowNeedAdmin(); return; }
            if (!RequireSelectedPrinter()) return;
            string name = selectedPrinterName;
            DialogResult confirm = MessageBox.Show(this, "将删除打印机“" + name + "”的全部打印作业。\n操作前工具会把后台队列文件复制到修复快照。继续吗？", "清空打印队列", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;
            await ExecutePrinterActionAsync("正在清空打印机队列...", "清空打印队列", delegate(BackupManager bm)
            {
                return PrinterService.ClearQueue(name, bm);
            }, true);
        }

        private async void BtnRestartSpoolerClick(object sender, EventArgs e)
        {
            if (busy || !isAdmin) { if (!isAdmin) ShowNeedAdmin(); return; }
            DialogResult confirm = MessageBox.Show(this, "将重启 Print Spooler 服务，正在进行的打印作业会短暂暂停。继续吗？", "重启打印服务", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;
            await ExecutePrinterActionAsync("正在重启 Print Spooler...", "重启打印服务", delegate(BackupManager bm)
            {
                if (!ServiceTools.IsInstalled("Spooler")) throw new InvalidOperationException("未安装 Print Spooler 服务");
                ServiceTools.Restart("Spooler", 20, true, bm);
                return "Print Spooler 已重启。";
            }, false);
        }

        private async void BtnAddConnectionClick(object sender, EventArgs e)
        {
            if (busy || !isAdmin) { if (!isAdmin) ShowNeedAdmin(); return; }
            string unc = txtConnection.Text.Trim();
            if (!PrinterService.IsValidUnc(unc))
            {
                MessageBox.Show(this, "请输入完整的网络打印机路径，例如：\\\\服务器\\打印机共享名", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string host = PrinterService.GetUncHost(unc);
            await ExecutePrinterActionAsync("正在检查服务器端口并添加连接...", "添加网络打印机", delegate(BackupManager bm)
            {
                if (!PrinterService.TestTcpPort(host, 445, 2500))
                    throw new InvalidOperationException("无法连接 " + host + ":445。请检查网络、服务器 Server 服务与防火墙规则。");
                return PrinterService.AddConnection(unc);
            }, true);
        }

        private void BtnSettingsClick(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "ms-settings:printers";
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
                try { Process.Start("control.exe", "printers"); } catch (Exception ex) { MessageBox.Show(this, "未能打开系统打印机设置：" + ex.Message, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        private Panel BuildCodesPage()
        {
            Panel page = NewPage();
            TableLayoutPanel outer = new TableLayoutPanel();
            outer.Dock = DockStyle.Fill;
            outer.BackColor = UiTheme.Bg;
            outer.Padding = new Padding(24, 14, 24, 16);
            outer.Margin = new Padding(0);
            outer.ColumnCount = 2;
            outer.RowCount = 1;
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 344F));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            CardPanel listCard = new CardPanel();
            listCard.Dock = DockStyle.Fill;
            listCard.Margin = new Padding(0, 0, 10, 0);
            listCard.Padding = new Padding(6, 6, 6, 6);
            dgvCodes = new DataGridView();
            dgvCodes.Dock = DockStyle.Fill;
            UiTheme.StyleGrid(dgvCodes);
            DataGridViewTextBoxColumn cCode = new DataGridViewTextBoxColumn();
            cCode.HeaderText = "错误代码";
            cCode.Width = 108;
            cCode.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            cCode.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            dgvCodes.Columns.Add(cCode);
            DataGridViewTextBoxColumn cTitle = new DataGridViewTextBoxColumn();
            cTitle.HeaderText = "常见故障";
            cTitle.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            dgvCodes.Columns.Add(cTitle);
            dgvCodes.SelectionChanged += OnCodeSelectionChanged;
            listCard.Controls.Add(dgvCodes);
            outer.Controls.Add(listCard, 0, 0);

            CardPanel detailCard = new CardPanel();
            detailCard.Dock = DockStyle.Fill;
            detailCard.Margin = new Padding(0);
            detailCard.Padding = new Padding(20, 14, 20, 14);
            TableLayoutPanel detail = new TableLayoutPanel();
            detail.Dock = DockStyle.Fill;
            detail.BackColor = Color.Transparent;
            detail.Margin = new Padding(0);
            detail.ColumnCount = 1;
            detail.RowCount = 7;
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            detail.RowStyles.Add(new RowStyle(SizeType.Percent, 34F));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            detail.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));
            detail.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));

            lblCodeTitle = new Label();
            lblCodeTitle.Dock = DockStyle.Fill;
            lblCodeTitle.Font = UiTheme.Font(14F, FontStyle.Bold);
            lblCodeTitle.ForeColor = UiTheme.Text;
            lblCodeTitle.BackColor = Color.Transparent;
            lblCodeTitle.AutoEllipsis = true;
            lblCodeTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblCodeTitle.Text = "请选择左侧错误代码";
            detail.Controls.Add(lblCodeTitle, 0, 0);

            txtCodeMeaning = MakeReadonlyBox();
            txtCodeMeaning.ScrollBars = ScrollBars.None;
            txtCodeMeaning.Margin = new Padding(0, 0, 0, 6);
            detail.Controls.Add(txtCodeMeaning, 0, 1);

            Label lCauses = MakeSectionLabel("常见原因");
            detail.Controls.Add(lCauses, 0, 2);
            txtCodeCauses = MakeReadonlyBox();
            txtCodeCauses.ScrollBars = ScrollBars.Vertical;
            txtCodeCauses.Margin = new Padding(0, 0, 0, 4);
            detail.Controls.Add(txtCodeCauses, 0, 3);

            Label lSteps = MakeSectionLabel("处理步骤");
            detail.Controls.Add(lSteps, 0, 4);
            txtCodeSteps = MakeReadonlyBox();
            txtCodeSteps.ScrollBars = ScrollBars.Vertical;
            txtCodeSteps.Margin = new Padding(0, 0, 0, 4);
            detail.Controls.Add(txtCodeSteps, 0, 5);

            TableLayoutPanel codeActions = new TableLayoutPanel();
            codeActions.Dock = DockStyle.Fill;
            codeActions.BackColor = Color.Transparent;
            codeActions.Margin = new Padding(0);
            codeActions.ColumnCount = 2;
            codeActions.RowCount = 1;
            codeActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            codeActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            codeActions.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            btnFixCode = UiTheme.Button("修复相关项", true);
            btnFixCode.Width = 136;
            btnFixCode.Height = 34;
            btnFixCode.Anchor = AnchorStyles.Left;
            btnFixCode.Click += BtnFixCodeClick;
            codeActions.Controls.Add(btnFixCode, 0, 0);
            lblCodeStatus = new Label();
            lblCodeStatus.Dock = DockStyle.Fill;
            lblCodeStatus.AutoEllipsis = true;
            lblCodeStatus.Font = UiTheme.Font(8.75F, FontStyle.Regular);
            lblCodeStatus.ForeColor = UiTheme.Muted;
            lblCodeStatus.BackColor = Color.Transparent;
            lblCodeStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblCodeStatus.Margin = new Padding(10, 0, 0, 0);
            lblCodeStatus.Text = "按关联项目修复可自动处理的部分；凭据、硬件与驱动包问题按步骤处理。";
            codeActions.Controls.Add(lblCodeStatus, 1, 0);
            detail.Controls.Add(codeActions, 0, 6);

            detailCard.Controls.Add(detail);
            outer.Controls.Add(detailCard, 1, 0);
            page.Controls.Add(outer);
            return page;
        }

        private Label MakeSectionLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Dock = DockStyle.Fill;
            l.Font = UiTheme.Font(9F, FontStyle.Bold);
            l.ForeColor = Color.FromArgb(71, 85, 105);
            l.BackColor = Color.Transparent;
            l.TextAlign = ContentAlignment.BottomLeft;
            return l;
        }

        private void PopulateCodes()
        {
            dgvCodes.Rows.Clear();
            foreach (ErrorCodeInfo info in Catalog.Codes)
            {
                int rowIndex = dgvCodes.Rows.Add(info.Code, info.Title);
                DataGridViewRow row = dgvCodes.Rows[rowIndex];
                row.Tag = info;
                row.Cells[0].Style.Font = boldCellFont;
                row.Cells[0].Style.ForeColor = UiTheme.AccentDark;
            }
            if (dgvCodes.Rows.Count > 0)
            {
                dgvCodes.ClearSelection();
                dgvCodes.CurrentCell = dgvCodes.Rows[0].Cells[0];
                dgvCodes.Rows[0].Selected = true;
            }
        }

        private void OnCodeSelectionChanged(object sender, EventArgs e)
        {
            if (dgvCodes.SelectedRows.Count == 0) return;
            ErrorCodeInfo info = dgvCodes.SelectedRows[0].Tag as ErrorCodeInfo;
            if (info == null) return;
            currentCodeInfo = info;
            lblCodeTitle.Text = info.Code + "  " + info.Title;
            txtCodeMeaning.Text = info.Meaning;
            txtCodeCauses.Text = FormatBullets(info.Causes);
            txtCodeSteps.Text = FormatNumbered(info.Steps);
            List<string> relatedTitles = new List<string>();
            foreach (string id in info.RelatedChecks)
            {
                CheckBase check = engine.GetCheck(id);
                if (check != null) relatedTitles.Add(check.Title);
            }
            lblCodeStatus.Text = "关联检查：" + (relatedTitles.Count == 0 ? "无" : string.Join("；", relatedTitles.ToArray()));
            UpdateActionButtons();
        }

        private static string FormatBullets(string[] items)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string item in items) sb.AppendLine("· " + item);
            return sb.ToString().TrimEnd();
        }

        private static string FormatNumbered(string[] items)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < items.Length; i++) sb.AppendLine((i + 1) + ". " + items[i]);
            return sb.ToString().TrimEnd();
        }

        private async void BtnFixCodeClick(object sender, EventArgs e)
        {
            if (busy) return;
            if (!isAdmin) { ShowNeedAdmin(); return; }
            if (currentCodeInfo == null) return;
            string code = currentCodeInfo.Code;
            string[] ids = currentCodeInfo.RelatedChecks;
            lblCodeStatus.Text = "正在按错误代码 " + code + " 处理关联项目...";
            await RunFixAsync(ids);
            if (IsDisposed) return;
            lblCodeStatus.Text = "已对 " + code + " 执行关联修复，详情见结果窗口；如需对比状态，请到“修复记录”或“诊断修复”查看。";
        }

        private Panel BuildHistoryPage()
        {
            Panel page = NewPage();
            TableLayoutPanel outer = new TableLayoutPanel();
            outer.Dock = DockStyle.Fill;
            outer.BackColor = UiTheme.Bg;
            outer.Padding = new Padding(24, 14, 24, 16);
            outer.Margin = new Padding(0);
            outer.ColumnCount = 1;
            outer.RowCount = 3;
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));

            TableLayoutPanel top = new TableLayoutPanel();
            top.Dock = DockStyle.Fill;
            top.BackColor = Color.Transparent;
            top.Margin = new Padding(0);
            top.ColumnCount = 2;
            top.RowCount = 1;
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96F));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            lblHistoryInfo = new Label();
            lblHistoryInfo.Dock = DockStyle.Fill;
            lblHistoryInfo.Text = "正在读取修复记录...";
            lblHistoryInfo.Font = UiTheme.Font(9.25F, FontStyle.Bold);
            lblHistoryInfo.ForeColor = UiTheme.Text;
            lblHistoryInfo.AutoEllipsis = true;
            lblHistoryInfo.TextAlign = ContentAlignment.MiddleLeft;
            top.Controls.Add(lblHistoryInfo, 0, 0);
            btnRefreshHistory = UiTheme.Button("刷新记录", false);
            btnRefreshHistory.Width = 92;
            btnRefreshHistory.Height = 32;
            btnRefreshHistory.Anchor = AnchorStyles.Right;
            btnRefreshHistory.Click += delegate { ReloadHistoryList(); };
            top.Controls.Add(btnRefreshHistory, 1, 0);
            outer.Controls.Add(top, 0, 0);

            CardPanel gridCard = new CardPanel();
            gridCard.Dock = DockStyle.Fill;
            gridCard.Margin = new Padding(0, 6, 0, 0);
            gridCard.Padding = new Padding(8, 6, 8, 8);
            dgvHistory = new DataGridView();
            dgvHistory.Dock = DockStyle.Fill;
            UiTheme.StyleGrid(dgvHistory);
            DataGridViewTextBoxColumn cTime = new DataGridViewTextBoxColumn();
            cTime.HeaderText = "快照时间";
            cTime.Width = 160;
            cTime.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            cTime.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            dgvHistory.Columns.Add(cTime);
            DataGridViewTextBoxColumn cCount = new DataGridViewTextBoxColumn();
            cCount.HeaderText = "修改项";
            cCount.Width = 72;
            cCount.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            cCount.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            cCount.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            dgvHistory.Columns.Add(cCount);
            DataGridViewTextBoxColumn cSummary = new DataGridViewTextBoxColumn();
            cSummary.HeaderText = "内容摘要";
            cSummary.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            dgvHistory.Columns.Add(cSummary);
            dgvHistory.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            dgvHistory.RowTemplate.Height = 34;
            dgvHistory.SelectionChanged += delegate { UpdateActionButtons(); };
            gridCard.Controls.Add(dgvHistory);
            outer.Controls.Add(gridCard, 0, 1);

            FlowLayoutPanel bottom = new FlowLayoutPanel();
            bottom.Dock = DockStyle.Fill;
            bottom.BackColor = Color.Transparent;
            bottom.FlowDirection = FlowDirection.LeftToRight;
            bottom.WrapContents = false;
            bottom.Margin = new Padding(0);
            bottom.Padding = new Padding(0, 8, 0, 0);
            btnRollback = UiTheme.Button("撤销所选快照", false);
            btnRollback.Width = 128;
            btnRollback.Height = 34;
            btnRollback.Margin = new Padding(0, 0, 8, 0);
            btnRollback.Click += BtnRollbackClick;
            bottom.Controls.Add(btnRollback);
            btnOpenData = UiTheme.Button("打开数据目录", false);
            btnOpenData.Width = 120;
            btnOpenData.Height = 34;
            btnOpenData.Margin = new Padding(0, 0, 12, 0);
            btnOpenData.Click += BtnOpenDataClick;
            bottom.Controls.Add(btnOpenData);
            Label note = new Label();
            note.Text = "自动回滚覆盖注册表值、服务、网络位置、打印机共享与队列文件；print$ 共享创建与防火墙规则启用保留。";
            note.Font = UiTheme.Font(8.25F, FontStyle.Regular);
            note.ForeColor = UiTheme.Muted;
            note.AutoSize = true;
            note.BackColor = Color.Transparent;
            note.Margin = new Padding(0, 10, 0, 0);
            bottom.Controls.Add(note);
            outer.Controls.Add(bottom, 0, 2);

            page.Controls.Add(outer);
            return page;
        }

        private void ReloadHistoryList()
        {
            if (dgvHistory == null) return;
            List<BackupSnapshotInfo> list = BackupManager.ListSnapshots();
            dgvHistory.Rows.Clear();
            foreach (BackupSnapshotInfo info in list)
            {
                int idx = dgvHistory.Rows.Add(info.Time.ToString("yyyy-MM-dd HH:mm:ss"), info.TotalCount, info.Summary);
                DataGridViewRow row = dgvHistory.Rows[idx];
                row.Tag = info;
                row.Cells[2].ToolTipText = info.Path;
            }
            dgvHistory.ClearSelection();
            if (lblHistoryInfo != null)
            {
                lblHistoryInfo.Text = list.Count == 0
                    ? "暂无修复快照。执行自动修复或打印机修改后，会自动生成可撤销的快照。"
                    : "共 " + list.Count + " 个修复快照（按时间倒序）。选中一条记录可回滚到该快照记录的状态。";
            }
            UpdateActionButtons();
        }

        private async void BtnRollbackClick(object sender, EventArgs e)
        {
            if (busy) return;
            if (!isAdmin) { ShowNeedAdmin(); return; }
            if (dgvHistory.SelectedRows.Count == 0)
            {
                MessageBox.Show(this, "请先选择一条快照记录。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            BackupSnapshotInfo info = dgvHistory.SelectedRows[0].Tag as BackupSnapshotInfo;
            if (info == null) return;
            DialogResult confirm = MessageBox.Show(this,
                "确认将系统恢复到该快照记录的状态吗？\n\n快照：" + info.Name + "\n时间：" + info.Time.ToString("yyyy-MM-dd HH:mm:ss") + "\n内容：" + info.Summary
                + "\n\n回滚期间打印服务可能短暂停止；之后新增的作业和手动修改可能被覆盖。",
                "撤销修复", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;

            busyKind = "rollback";
            SetBusy(true);
            lblHistoryInfo.Text = "正在回滚快照 " + info.Name + " ...";
            string result = null;
            string error = null;
            try
            {
                await EnterShellSafeModeAsync();
                string path = info.Path;
                result = await Task.Run(delegate { return BackupManager.RollbackSnapshot(path); });
                LeaveShellSafeMode();
            }
            catch (Exception ex)
            {
                LeaveShellSafeMode();
                error = ex.Message;
                Log.Error("回滚失败: " + ex.Message);
            }
            finally
            {
                busyKind = "";
                LeaveShellSafeMode();
                if (!IsDisposed) SetBusy(false);
            }
            if (IsDisposed) return;
            ReloadHistoryList();
            diagnosisStale = true;
            if (error != null)
            {
                lblHistoryInfo.Text = "回滚失败：" + TextUtil.Truncate(error, 100);
                MessageBox.Show(this, "回滚失败：" + error, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            lblHistoryInfo.Text = "回滚已完成：" + result;
            MessageBox.Show(this, result + "\n\n已标记诊断结果需要刷新；返回“诊断修复”页会自动重新检查。", "回滚结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void BtnOpenDataClick(object sender, EventArgs e)
        {
            try
            {
                Process.Start("explorer.exe", AppPaths.Root);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "未能打开数据目录：" + ex.Message + "\n路径：" + AppPaths.Root, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private Panel BuildGuidePage()
        {
            Panel page = NewPage();
            TableLayoutPanel outer = new TableLayoutPanel();
            outer.Dock = DockStyle.Fill;
            outer.BackColor = UiTheme.Bg;
            outer.Padding = new Padding(24, 14, 24, 16);
            outer.Margin = new Padding(0);
            outer.ColumnCount = 1;
            outer.RowCount = 1;
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0);
            card.Padding = new Padding(20, 14, 20, 14);
            txtGuide = new RichTextBox();
            txtGuide.Dock = DockStyle.Fill;
            txtGuide.ReadOnly = true;
            txtGuide.BorderStyle = BorderStyle.None;
            txtGuide.BackColor = Color.White;
            txtGuide.ForeColor = UiTheme.Text;
            txtGuide.Font = UiTheme.Font(9.25F, FontStyle.Regular);
            txtGuide.DetectUrls = false;
            txtGuide.ScrollBars = RichTextBoxScrollBars.Vertical;
            txtGuide.TabStop = false;
            card.Controls.Add(txtGuide);
            outer.Controls.Add(card, 0, 0);
            page.Controls.Add(outer);

            GuideHeading("一、检查与自动修复范围");
            GuideBody("工具执行 18 项检查，分为核心服务、网络与防火墙、共享配置、兼容性、打印队列、设备状态与事件日志七类。其中 15 项带有自动修复逻辑，覆盖 Print Spooler、RPCSS、Server/Workstation、网络发现、防火墙基础服务、后台打印目录、专用网络位置、文件和打印机共享入站规则、print$ 驱动共享及读取权限、RPC 认证兼容（0x0000011B/0x00000709）、Point and Print 驱动安装策略、来宾登录兼容与卡住的打印队列。其余项目提供设备状态和近期崩溃记录，便于定位硬件、驱动包与凭据问题。");
            GuideHeading("二、建议流程：服务器端与客户端分别执行");
            GuideBody("1. 在直接连接打印机并启用共享的电脑（服务器端）运行本工具，点击“一键修复”，再在“打印机与共享”页选择打印机并设置共享名。\n2. 在报错的客户端电脑运行本工具并执行同样修复，然后在“打印机与共享”页添加 \\\\服务器\\共享名。\n3. 错误代码 0x0000011B 与 0x00000709 通常需要服务器端和客户端都开启 RPC 兼容模式，之后重启打印服务或电脑，再重新连接打印机。\n4. 在“故障代码速查”页选择具体代码，可按原因与步骤逐项核对，并修复其中的关联项目。");
            GuideHeading("三、修复选项说明");
            GuideBody("· RPC 兼容：把打印 RPC 认证隐私级别设为 0，并重启 Print Spooler；默认开启，修复后需在两端都执行。\n· 网络切为专用：仅切换活动的公用网络为专用网络，并为专用配置启用内置共享与发现规则；不会对公用配置开放共享端口。默认开启。\n· 允许来宾访问：设置 AllowInsecureGuestAuth=1 并重启 Workstation 服务，仅用于无密码共享的受控局域网。默认关闭。\n· 清空打印队列：先停止 Print Spooler，将队列文件复制进快照，再清空 spool\\PRINTERS 并重启服务。默认关闭。\n· 允许安装打印驱动：把 RestrictDriverInstallationToAdministrators 设为 0，让普通用户可安装共享打印机驱动。默认关闭。\nRPC 兼容、来宾访问与放宽驱动安装限制都会降低默认防护强度，只在确有对应故障或受控网络中启用。");
            GuideHeading("四、快照与回滚");
            GuideBody("自动修复、打印机共享修改、队列清理和打印服务重启在改动系统前会自动生成快照，默认保存在程序数据目录的 backups 子目录。在“修复记录”页可撤销所选快照，回滚注册表值、服务启动类型与状态、网络位置、打印机共享和队列文件。防火墙规则的启用、print$ 共享的创建、凭据修改与自行安装的驱动不在自动回滚范围内；界面会在生成快照时注明。");
            GuideHeading("五、需要人工处理的项目");
            GuideBody("打印机离线、缺纸、卡纸、耗材不足、账号凭据不匹配、驱动包缺失或 CPU 架构不匹配、打印硬件故障、路由器客户端隔离与第三方防火墙策略，需要按诊断建议人工处理。工具会把这些项目标为“不可自动修复”或仅作提示，避免误改系统或掩盖硬件故障。");
            GuideHeading("六、命令行用法");
            GuideBody("PrinterShareDoctor.exe --diagnose --html report.html\nPrinterShareDoctor.exe --fix --clear-queue\nPrinterShareDoctor.exe --repair-code 0x0000011B\nPrinterShareDoctor.exe --self-test\n诊断发现问题时退出码为 2；修复后若仍有问题也为 2；参数或运行错误为 1。使用 --no-rpc-compat、--no-private-network、--guest、--allow-driver-install 可控制修复选项。");
            GuideHeading("七、数据位置");
            GuideBody("数据目录：" + AppPaths.Root + "\n日志位于 logs，修复快照位于 backups。诊断报告可导出为 HTML 或 JSON，便于留档和交付。");
            return page;
        }

        private void GuideHeading(string text)
        {
            txtGuide.SelectionFont = UiTheme.Font(11F, FontStyle.Bold);
            txtGuide.SelectionColor = UiTheme.Text;
            txtGuide.AppendText(text + Environment.NewLine);
            txtGuide.SelectionFont = UiTheme.Font(9.25F, FontStyle.Regular);
        }

        private void GuideBody(string text)
        {
            txtGuide.SelectionFont = UiTheme.Font(9.25F, FontStyle.Regular);
            txtGuide.SelectionColor = Color.FromArgb(51, 65, 85);
            txtGuide.AppendText(text + Environment.NewLine + Environment.NewLine);
        }
    }
}
