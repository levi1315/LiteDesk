using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class PanelForm : Form
    {
        public const int TitleHeight = 28;
        public const int Grip = 6;
        const int ButtonWidth = 28;
        static readonly Size ExpandedMinimum = new Size(180, 120);
        public static readonly Font UiFont = new Font("Microsoft YaHei UI", 9f);

        bool collapsed;
        bool startCollapsed;
        bool titlePressed;
        Point titleDown;
        int expandedHeight;

        public event Action BoundsCommitted;
        public event Action CollapsedChanged;

        public PanelForm(string title, PanelBounds saved, Rectangle fallback, bool startCollapsed)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            Font = Theme.Font;
            Opacity = Theme.Opacity;
            DoubleBuffered = true;
            ResizeRedraw = true;
            MinimumSize = ExpandedMinimum;
            Padding = new Padding(Grip, TitleHeight, Grip, Grip);

            var r = saved != null ? new Rectangle(saved.X, saved.Y, saved.W, saved.H) : fallback;
            if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r))) r = fallback;
            Bounds = r;
            this.startCollapsed = startCollapsed;

            Theme.Changed += OnThemeChanged;
        }

        public bool Collapsed { get { return collapsed; } }

        // 子类的控件在构造函数之后才加进来，所以初始收起状态在首次加载时再应用
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (startCollapsed) ApplyCollapsed(true);
        }

        public void ToggleCollapsed()
        {
            ApplyCollapsed(!collapsed);
            var h = CollapsedChanged;
            if (h != null) h();
        }

        void ApplyCollapsed(bool value)
        {
            if (collapsed == value) return;
            collapsed = value;
            // 收起时隐藏内容控件，否则底部停靠的控件会压在标题栏上
            foreach (Control c in Controls) c.Visible = !collapsed;
            if (collapsed)
            {
                expandedHeight = Height;
                MinimumSize = new Size(ExpandedMinimum.Width, TitleHeight);
                Height = TitleHeight;
            }
            else
            {
                Height = Math.Max(expandedHeight, ExpandedMinimum.Height);
                MinimumSize = ExpandedMinimum;
            }
            Invalidate();
        }

        void OnThemeChanged()
        {
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            Opacity = Theme.Opacity;
            Font = Theme.Font;
            ApplyTheme();
            Invalidate(true);
        }

        // 子类在这里给自己的子控件重新上色
        protected virtual void ApplyTheme() { }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW：不出现在 Alt+Tab 中
                DesktopPin.ApplyOwner(cp);
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DesktopPin.Pin(this);
        }

        // WinForms 在窗体显示时会重新设置 owner，所以显示后再挂一次
        protected override void SetVisibleCore(bool value)
        {
            base.SetVisibleCore(value);
            if (value && IsHandleCreated) DesktopPin.Pin(this);
        }

        Rectangle ButtonRect { get { return new Rectangle(Width - Grip - ButtonWidth, 0, ButtonWidth, TitleHeight); } }

        // 标题栏"调节"按钮弹出的菜单；为 null 时不显示按钮
        public ContextMenuStrip TitleMenu { get; set; }

        Rectangle MenuButtonRect { get { return new Rectangle(Width - Grip - ButtonWidth * 2, 0, ButtonWidth, TitleHeight); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            TextRenderer.DrawText(g, Text, UiFont, new Rectangle(10, 0, Width - 20 - ButtonWidth * 2, TitleHeight), Theme.Fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            // 收起/展开按钮：展开时画 ︿，收起时画 ﹀
            var b = ButtonRect;
            int cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
            int dy = collapsed ? 2 : -2;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Muted, 1.6f))
                g.DrawLines(pen, new[] { new Point(cx - 5, cy - dy), new Point(cx, cy + dy), new Point(cx + 5, cy - dy) });
            if (TitleMenu != null) DrawSlidersIcon(g, MenuButtonRect);
            g.SmoothingMode = SmoothingMode.None;

            if (!collapsed)
                using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 0, TitleHeight - 1, Width, TitleHeight - 1);
        }

        // 标题栏：单击收起/展开，按住拖动超过阈值则交给系统移动窗口
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || e.Y >= TitleHeight) return;
            if (TitleMenu != null && MenuButtonRect.Contains(e.Location))
            {
                var r = MenuButtonRect;
                TitleMenu.Show(this, new Point(r.Left, r.Bottom));
                return;
            }
            titlePressed = true;
            titleDown = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!titlePressed) return;
            var drag = SystemInformation.DragSize;
            if (Math.Abs(e.X - titleDown.X) < drag.Width && Math.Abs(e.Y - titleDown.Y) < drag.Height) return;
            titlePressed = false;
            Native.ReleaseCapture();
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, new IntPtr(2), IntPtr.Zero); // HTCAPTION
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!titlePressed) return;
            titlePressed = false;
            if (e.Button == MouseButtons.Left && e.Y < TitleHeight) ToggleCollapsed();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            var h = BoundsCommitted;
            if (h != null) h();
        }

        // 收起时保存展开状态下的高度
        public PanelBounds ToBounds()
        {
            return new PanelBounds { X = Left, Y = Top, W = Width, H = collapsed ? expandedHeight : Height };
        }

        protected override void WndProc(ref Message m)
        {
            DesktopPin.KeepAtBottom(ref m);
            if (Native.IsCloseCommand(ref m)) return;
            base.WndProc(ref m);
            if (m.Msg == Native.WM_NCHITTEST && m.Result.ToInt64() == 1)
            {
                long lp = m.LParam.ToInt64();
                var p = PointToClient(new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF))));
                m.Result = new IntPtr(HitTest(p));
            }
        }

        int HitTest(Point p)
        {
            if (collapsed)
            {
                // 收起时只能左右调宽度，不能调高度
                if (p.X < Grip) return 10;
                if (p.X >= Width - Grip) return 11;
                return 1;
            }
            bool l = p.X < Grip, r = p.X >= Width - Grip, t = p.Y < Grip, b = p.Y >= Height - Grip;
            if (t && l) return 13; // HTTOPLEFT
            if (t && r) return 14; // HTTOPRIGHT
            if (b && l) return 16; // HTBOTTOMLEFT
            if (b && r) return 17; // HTBOTTOMRIGHT
            if (l) return 10;      // HTLEFT
            if (r) return 11;      // HTRIGHT
            if (t) return 12;      // HTTOP
            if (b) return 15;      // HTBOTTOM
            return 1;              // HTCLIENT（标题栏的点击和拖动由 OnMouseDown/Move/Up 处理）
        }

        // "调节"图标：两条横线，上下各一个圆形滑块
        static void DrawSlidersIcon(Graphics g, Rectangle b)
        {
            int cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
            using (var pen = new Pen(Theme.Muted, 1.4f))
            using (var fill = new SolidBrush(Theme.Back))
            {
                g.DrawLine(pen, cx - 6, cy - 3, cx + 6, cy - 3);
                g.DrawLine(pen, cx - 6, cy + 3, cx + 6, cy + 3);
                foreach (var knob in new[] { new Point(cx + 2, cy - 3), new Point(cx - 2, cy + 3) })
                {
                    var k = new Rectangle(knob.X - 2, knob.Y - 2, 5, 5);
                    g.FillEllipse(fill, k);
                    g.DrawEllipse(pen, k);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Theme.Changed -= OnThemeChanged;
                if (TitleMenu != null) TitleMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
