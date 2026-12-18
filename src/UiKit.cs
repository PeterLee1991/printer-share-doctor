using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PrinterShareDoctor
{
    public static class UiTheme
    {
        public static readonly Color Bg = Color.FromArgb(241, 245, 249);
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 232, 240);
        public static readonly Color Sidebar = Color.FromArgb(11, 18, 32);
        public static readonly Color SidebarMuted = Color.FromArgb(148, 163, 184);
        public static readonly Color SidebarText = Color.FromArgb(203, 213, 225);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentDark = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentSoft = Color.FromArgb(239, 246, 255);
        public static readonly Color Text = Color.FromArgb(15, 23, 42);
        public static readonly Color Muted = Color.FromArgb(100, 116, 139);
        public static readonly Color Success = Color.FromArgb(21, 128, 61);
        public static readonly Color Warning = Color.FromArgb(180, 83, 9);
        public static readonly Color Danger = Color.FromArgb(185, 28, 28);
        public static readonly Color Info = Color.FromArgb(3, 105, 161);
        public static readonly Color Unknown = Color.FromArgb(109, 40, 217);

        public static Font Font(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        public static Button Button(string text, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = false;
            b.Height = 34;
            b.MinimumSize = new Size(92, 34);
            b.FlatStyle = FlatStyle.Flat;
            b.Cursor = Cursors.Hand;
            b.Font = Font(9.25F, FontStyle.Regular);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.UseVisualStyleBackColor = false;
            if (primary)
            {
                b.BackColor = Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = AccentDark;
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 64, 175);
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Text;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(248, 250, 252);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(241, 245, 249);
            }
            return b;
        }

        public static void SetButtonEnabled(Button b, bool enabled, bool primary)
        {
            if (b == null) return;
            b.Enabled = enabled;
            if (primary)
            {
                b.BackColor = enabled ? Accent : Color.FromArgb(203, 213, 225);
                b.ForeColor = enabled ? Color.White : Color.FromArgb(100, 116, 139);
                b.FlatAppearance.MouseOverBackColor = enabled ? AccentDark : Color.FromArgb(203, 213, 225);
                b.FlatAppearance.MouseDownBackColor = enabled ? Color.FromArgb(30, 64, 175) : Color.FromArgb(203, 213, 225);
            }
            else
            {
                b.BackColor = enabled ? Color.White : Color.FromArgb(241, 245, 249);
                b.ForeColor = enabled ? Text : Color.FromArgb(148, 163, 184);
                b.FlatAppearance.BorderColor = enabled ? Color.FromArgb(203, 213, 225) : Color.FromArgb(226, 232, 240);
                b.FlatAppearance.MouseOverBackColor = enabled ? Color.FromArgb(248, 250, 252) : Color.FromArgb(241, 245, 249);
            }
        }

        public static void StyleGrid(DataGridView g)
        {
            g.BackgroundColor = Color.White;
            g.BorderStyle = BorderStyle.None;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.GridColor = Color.FromArgb(241, 245, 249);
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
            g.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(71, 85, 105);
            g.ColumnHeadersDefaultCellStyle.Font = Font(9F, FontStyle.Bold);
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            g.ColumnHeadersHeight = 38;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.DefaultCellStyle.BackColor = Color.White;
            g.DefaultCellStyle.ForeColor = Text;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 234, 254);
            g.DefaultCellStyle.SelectionForeColor = Text;
            g.DefaultCellStyle.Font = Font(9F, FontStyle.Regular);
            g.DefaultCellStyle.Padding = new Padding(6, 4, 6, 4);
            g.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.ReadOnly = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = false;
            g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
            g.RowTemplate.Height = 36;
            g.ShowCellToolTips = true;
            g.StandardTab = true;
        }

        public static Color StateFore(CheckState state)
        {
            switch (state)
            {
                case CheckState.Ok: return Success;
                case CheckState.Info: return Info;
                case CheckState.Warning: return Warning;
                case CheckState.Error: return Danger;
                case CheckState.Unknown: return Unknown;
                default: return Muted;
            }
        }

        public static Color StateBack(CheckState state)
        {
            switch (state)
            {
                case CheckState.Ok: return Color.FromArgb(220, 252, 231);
                case CheckState.Info: return Color.FromArgb(224, 242, 254);
                case CheckState.Warning: return Color.FromArgb(254, 243, 199);
                case CheckState.Error: return Color.FromArgb(254, 226, 226);
                case CheckState.Unknown: return Color.FromArgb(237, 233, 254);
                default: return Color.FromArgb(226, 232, 240);
            }
        }
    }

    public class CardPanel : Panel
    {
        public int Radius = 14;
        public Color Fill = Color.White;
        public Color BorderColor = Color.FromArgb(226, 232, 240);
        public bool DrawBorder = true;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public static GraphicsPath Rounded(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(1, radius * 2);
            if (bounds.Width <= d || bounds.Height <= d)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            if (rect.Width > 0 && rect.Height > 0)
            {
                using (GraphicsPath path = Rounded(rect, Radius))
                using (SolidBrush brush = new SolidBrush(Fill))
                {
                    e.Graphics.FillPath(brush, path);
                    if (DrawBorder)
                    {
                        using (Pen pen = new Pen(BorderColor, 1F)) e.Graphics.DrawPath(pen, path);
                    }
                }
            }
            base.OnPaint(e);
        }
    }
}
