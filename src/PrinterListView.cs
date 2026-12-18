using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PrinterShareDoctor
{
    /// <summary>
    /// 轻量自绘打印机列表：不依赖原生列表控件的主题绘制，
    /// 在远程桌面、覆盖层或受限桌面环境中更稳定。
    /// </summary>
    public class PrinterListView : Panel
    {
        private readonly List<PrinterInfo> items = new List<PrinterInfo>();
        private readonly VScrollBar scroll = new VScrollBar();
        private readonly Font headerFont = UiTheme.Font(9F, FontStyle.Bold);
        private readonly Font cellFont = UiTheme.Font(9F, FontStyle.Regular);
        private readonly Font cellBoldFont = UiTheme.Font(9F, FontStyle.Bold);
        private int selectedIndex = -1;
        private const int HeaderHeight = 38;
        private const int RowHeight = 36;

        public event Action SelectionChanged;

        public PrinterListView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White;
            TabStop = true;
            scroll.Dock = DockStyle.Right;
            scroll.Width = 18;
            scroll.Visible = false;
            scroll.ValueChanged += delegate { Invalidate(); };
            Controls.Add(scroll);
        }

        public PrinterInfo SelectedPrinter
        {
            get
            {
                if (selectedIndex < 0 || selectedIndex >= items.Count) return null;
                return items[selectedIndex];
            }
        }

        public int PrinterCount { get { return items.Count; } }

        public void SetPrinters(List<PrinterInfo> printers)
        {
            items.Clear();
            if (printers != null) items.AddRange(printers);
            selectedIndex = -1;
            scroll.Value = 0;
            UpdateScrollbar();
            Invalidate();
            RaiseSelectionChanged();
        }

        private int ContentWidth
        {
            get { return Math.Max(100, ClientSize.Width - (scroll.Visible ? scroll.Width : 0)); }
        }

        private int ViewportHeight
        {
            get { return Math.Max(0, ClientSize.Height - HeaderHeight); }
        }

        private void UpdateScrollbar()
        {
            int total = items.Count * RowHeight;
            int viewport = ViewportHeight;
            bool needed = total > viewport;
            scroll.Visible = needed;
            if (!needed)
            {
                scroll.Value = 0;
                return;
            }
            scroll.Minimum = 0;
            scroll.LargeChange = Math.Max(1, viewport);
            scroll.SmallChange = RowHeight;
            scroll.Maximum = Math.Max(0, total - 1);
            int maxValue = Math.Max(0, total - viewport);
            if (scroll.Value > maxValue) scroll.Value = maxValue;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateScrollbar();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!scroll.Visible) return;
            int maxValue = Math.Max(0, items.Count * RowHeight - ViewportHeight);
            int next = scroll.Value - (e.Delta > 0 ? RowHeight : -RowHeight);
            if (next < 0) next = 0;
            if (next > maxValue) next = maxValue;
            scroll.Value = next;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            if (e.Y < HeaderHeight) return;
            int index = (e.Y + scroll.Value - HeaderHeight) / RowHeight;
            if (index >= 0 && index < items.Count)
            {
                if (selectedIndex != index)
                {
                    selectedIndex = index;
                    Invalidate();
                    RaiseSelectionChanged();
                }
            }
            else if (selectedIndex >= 0)
            {
                selectedIndex = -1;
                Invalidate();
                RaiseSelectionChanged();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (items.Count == 0) return;
            if (e.KeyCode == Keys.Down)
            {
                SelectIndex(Math.Min(items.Count - 1, selectedIndex + 1));
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                SelectIndex(Math.Max(0, selectedIndex < 0 ? 0 : selectedIndex - 1));
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Home)
            {
                SelectIndex(0);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.End)
            {
                SelectIndex(items.Count - 1);
                e.Handled = true;
            }
        }

        private void SelectIndex(int index)
        {
            if (index < 0 || index >= items.Count) return;
            if (selectedIndex == index) return;
            selectedIndex = index;
            EnsureVisible(index);
            Invalidate();
            RaiseSelectionChanged();
        }

        private void EnsureVisible(int index)
        {
            if (!scroll.Visible) return;
            int top = index * RowHeight;
            int bottom = top + RowHeight;
            int viewTop = scroll.Value;
            int viewBottom = viewTop + ViewportHeight;
            if (top < viewTop)
            {
                scroll.Value = top;
            }
            else if (bottom > viewBottom)
            {
                int maxValue = Math.Max(0, items.Count * RowHeight - ViewportHeight);
                scroll.Value = Math.Min(maxValue, bottom - ViewportHeight);
            }
        }

        private void RaiseSelectionChanged()
        {
            Action handler = SelectionChanged;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int width = ContentWidth;
            g.Clear(Color.White);

            using (SolidBrush headerBg = new SolidBrush(Color.FromArgb(248, 250, 252)))
                g.FillRectangle(headerBg, 0, 0, width, HeaderHeight);
            using (Pen line = new Pen(Color.FromArgb(226, 232, 240)))
                g.DrawLine(line, 0, HeaderHeight - 1, width, HeaderHeight - 1);

            if (items.Count == 0)
            {
                string empty = "尚未读取到打印机，或本机未安装打印机。";
                TextRenderer.DrawText(g, empty, cellFont, new Rectangle(16, HeaderHeight, width - 32, 60), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }

            int extra = width - 54 - 110 - 100 - 52 - 88 - 48;
            if (extra < 280) extra = 280;
            int nameWidth = (int)(extra * 0.56);
            int driverWidth = extra - nameWidth;
            int[] widths = new int[] { nameWidth, 54, 110, 100, driverWidth, 52, 88, 48 };
            string[] headers = new string[] { "打印机名称", "共享", "共享名", "端口", "驱动", "队列", "状态", "默认" };

            int x = 0;
            for (int c = 0; c < headers.Length; c++)
            {
                Rectangle headRect = new Rectangle(x + 8, 0, widths[c] - 16, HeaderHeight);
                TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
                if (c == 1 || c == 5 || c == 7) flags |= TextFormatFlags.HorizontalCenter;
                TextRenderer.DrawText(g, headers[c], headerFont, headRect, Color.FromArgb(71, 85, 105), flags);
                x += widths[c];
            }

            int offset = scroll.Value;
            int first = Math.Max(0, offset / RowHeight);
            int last = Math.Min(items.Count - 1, (offset + ViewportHeight) / RowHeight + 1);
            using (Pen rowLine = new Pen(Color.FromArgb(241, 245, 249)))
            using (SolidBrush selectedBg = new SolidBrush(Color.FromArgb(219, 234, 254)))
            {
                for (int i = first; i <= last; i++)
                {
                    int y = HeaderHeight + i * RowHeight - offset;
                    if (y + RowHeight < HeaderHeight || y > ClientSize.Height) continue;
                    Rectangle rowRect = new Rectangle(0, y, width, RowHeight);
                    if (i == selectedIndex) g.FillRectangle(selectedBg, rowRect);
                    g.DrawLine(rowLine, 0, y + RowHeight - 1, width, y + RowHeight - 1);

                    PrinterInfo p = items[i];
                    string status = PrinterStatusText(p.Status);
                    string normalized = (p.Status ?? "").Trim().ToLowerInvariant();
                    bool badStatus = normalized.Length > 0 && normalized != "normal" && normalized != "unknown";
                    string[] values = new string[]
                    {
                        p.Name ?? "",
                        p.Shared ? "是" : "否",
                        p.ShareName ?? "",
                        p.PortName ?? "",
                        p.DriverName ?? "",
                        p.JobCount.ToString(),
                        status,
                        p.IsDefault ? "●" : ""
                    };
                    int cellX = 0;
                    for (int c = 0; c < values.Length; c++)
                    {
                        Color color = UiTheme.Text;
                        Font font = cellFont;
                        if (c == 0) font = cellBoldFont;
                        else if (c == 1 && p.Shared) color = UiTheme.Success;
                        else if (c == 2 || c == 3 || c == 4) color = Color.FromArgb(71, 85, 105);
                        else if (c == 5 && p.JobCount > 0) { color = UiTheme.AccentDark; font = cellBoldFont; }
                        else if (c == 6 && badStatus) { color = UiTheme.Warning; font = cellBoldFont; }
                        else if (c == 7 && p.IsDefault) color = UiTheme.Accent;
                        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
                        if (c == 1 || c == 5 || c == 7) flags |= TextFormatFlags.HorizontalCenter;
                        Rectangle cellRect = new Rectangle(cellX + (c == 0 ? 8 : 8), y, widths[c] - 16, RowHeight);
                        TextRenderer.DrawText(g, values[c], font, cellRect, color, flags);
                        cellX += widths[c];
                    }
                }
            }
        }

        private static string PrinterStatusText(string status)
        {
            if (string.IsNullOrEmpty(status)) return "";
            switch (status.Trim().ToLowerInvariant())
            {
                case "normal": return "正常";
                case "unknown": return "未知";
                case "offline": return "脱机";
                case "paused": return "已暂停";
                case "error": return "错误";
                case "paperout": return "缺纸";
                case "paperjam": return "卡纸";
                case "notavailable": return "不可用";
                case "manualfeed": return "手动进纸";
                case "no toner": return "缺墨粉";
                case "userintervention": return "需人工处理";
                default: return status;
            }
        }
    }
}
