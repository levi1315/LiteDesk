using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskOrganizer
{
    // 自绘列表基类：固定行高、滚轮滚动、细滚动条（悬停变宽、可拖动）、文字被截断时悬停显示全文
    abstract class ScrollList : Control
    {
        const int BarThin = 4;
        const int BarWide = 8;
        const int Gutter = 10;
        const int MinThumb = 24;

        readonly int baseRowHeight;
        // 默认字号下的行高，字号调大时随之增加
        protected int RowHeight { get { return baseRowHeight + Theme.ExtraHeight; } }
        int scrollY;
        int hover = -1;
        bool barHover, barDragging;
        int dragStartY, dragStartScroll;
        bool pressed;
        int pressIndex = -1;
        Point pressPoint;
        readonly Timer tipTimer = new Timer { Interval = 500 };
        readonly ThemedTip tip = new ThemedTip();

        protected ScrollList(int rowHeight)
        {
            baseRowHeight = rowHeight;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Back;
            tipTimer.Tick += (s, e) => ShowTip();
        }

        protected abstract int Count { get; }
        protected abstract void PaintRow(Graphics g, int index, Rectangle row, bool hovered);

        // 返回该行被截断的完整文字；没有截断返回 null（不显示提示）
        protected virtual string FullTextIfTruncated(int index, Rectangle row) { return null; }
        protected virtual void OnRowClick(int index, MouseEventArgs e) { }
        protected virtual void OnRowDoubleClick(int index) { }
        protected virtual void OnRowDrag(int index) { }
        protected virtual void OnScrolled() { }

        protected void EnsureVisible(int index)
        {
            var r = RowRect(index);
            if (r.Top < 0) ScrollBy(r.Top);
            else if (r.Bottom > ClientSize.Height) ScrollBy(r.Bottom - ClientSize.Height);
        }

        protected int ContentWidth { get { return ClientSize.Width - Gutter; } }
        int ContentHeight { get { return Count * RowHeight; } }
        int MaxScroll { get { return Math.Max(0, ContentHeight - ClientSize.Height); } }

        protected Rectangle RowRect(int index)
        {
            return new Rectangle(0, index * RowHeight - scrollY, ContentWidth, RowHeight);
        }

        protected int IndexAt(Point p)
        {
            if (p.X >= ContentWidth) return -1;
            int i = (p.Y + scrollY) / RowHeight;
            return p.Y >= 0 && i >= 0 && i < Count ? i : -1;
        }

        protected bool InBar(Point p)
        {
            return MaxScroll > 0 && p.X >= ContentWidth;
        }

        // 数据变化后调用
        protected void RefreshRows()
        {
            scrollY = Math.Max(0, Math.Min(scrollY, MaxScroll));
            HideTip();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            scrollY = Math.Max(0, Math.Min(scrollY, MaxScroll));
        }

        // 字号改变会改变行高
        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            scrollY = Math.Max(0, Math.Min(scrollY, MaxScroll));
            Invalidate();
        }

        Rectangle ThumbRect()
        {
            int track = ClientSize.Height - 4;
            int thumbH = Math.Max(MinThumb, (int)((long)track * ClientSize.Height / Math.Max(1, ContentHeight)));
            int thumbY = 2 + (MaxScroll == 0 ? 0 : (int)((long)(track - thumbH) * scrollY / MaxScroll));
            int w = barHover || barDragging ? BarWide : BarThin;
            return new Rectangle(ClientSize.Width - w - 2, thumbY, w, thumbH);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int first = scrollY / RowHeight;
            for (int i = first; i < Count; i++)
            {
                var row = RowRect(i);
                if (row.Y > ClientSize.Height) break;
                PaintRow(g, i, row, i == hover);
            }

            if (MaxScroll > 0)
            {
                var t = ThumbRect();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Rounded(t, t.Width / 2f))
                using (var b = new SolidBrush(Color.FromArgb(barHover || barDragging ? 150 : 80, Theme.Fore)))
                    g.FillPath(b, path);
                g.SmoothingMode = SmoothingMode.None;
            }
        }

        public static GraphicsPath Rounded(Rectangle r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1f, radius * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 按住鼠标的位置（拖动开始时子类用来判断按在了行的哪个部分）
        protected Point PressPoint { get { return pressPoint; } }

        protected void ScrollBy(int dy)
        {
            ScrollTo(scrollY + dy);
        }

        // 不限制在行范围内的行号，框选拖出列表上下边界时用
        protected int RowAtY(int y)
        {
            return Math.Max(0, Math.Min(Count - 1, (y + scrollY) / RowHeight));
        }

        void ScrollTo(int y)
        {
            int clamped = Math.Max(0, Math.Min(y, MaxScroll));
            if (clamped == scrollY) return;
            scrollY = clamped;
            OnScrolled();
            HideTip();
            SetHover(IndexAt(PointToClient(Cursor.Position)));
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(scrollY - e.Delta / 120 * RowHeight * 3);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            HideTip();
            if (InBar(e.Location))
            {
                if (e.Button != MouseButtons.Left) return;
                var t = ThumbRect();
                // 点在轨道空白处：先让滑块中心跳到点击位置
                if (e.Y < t.Y || e.Y >= t.Bottom)
                    ScrollTo((int)((long)(e.Y - t.Height / 2) * MaxScroll / Math.Max(1, ClientSize.Height - t.Height)));
                barDragging = true;
                dragStartY = e.Y;
                dragStartScroll = scrollY;
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            pressPoint = e.Location;
            pressIndex = IndexAt(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (barDragging)
            {
                int track = ClientSize.Height - 4 - ThumbRect().Height;
                ScrollTo(dragStartScroll + (int)((long)(e.Y - dragStartY) * MaxScroll / Math.Max(1, track)));
                return;
            }
            bool overBar = InBar(e.Location);
            if (overBar != barHover) { barHover = overBar; Invalidate(); }
            SetHover(IndexAt(e.Location));

            if (pressed && pressIndex >= 0)
            {
                var drag = SystemInformation.DragSize;
                if (Math.Abs(e.X - pressPoint.X) >= drag.Width || Math.Abs(e.Y - pressPoint.Y) >= drag.Height)
                {
                    pressed = false;
                    OnRowDrag(pressIndex);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressed = false;
            if (barDragging) { barDragging = false; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (barHover && !barDragging) { barHover = false; Invalidate(); }
            SetHover(-1);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (InBar(e.Location)) return;
            OnRowClick(IndexAt(e.Location), e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || InBar(e.Location)) return;
            int i = IndexAt(e.Location);
            if (i >= 0) OnRowDoubleClick(i);
        }

        void SetHover(int index)
        {
            if (index == hover) return;
            hover = index;
            HideTip();
            if (hover >= 0) tipTimer.Start();
            Invalidate();
        }

        void ShowTip()
        {
            tipTimer.Stop();
            if (hover < 0 || hover >= Count) return;
            var row = RowRect(hover);
            var text = FullTextIfTruncated(hover, row);
            if (text == null) return;
            var p = PointToClient(Cursor.Position);
            tip.ShowText(text, this, new Point(p.X + 12, row.Bottom + 2));
        }

        protected void HideTip()
        {
            tipTimer.Stop();
            tip.Hide(this);
        }

        protected static bool IsTruncated(string text, Font font, int width)
        {
            return TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix).Width > width;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tipTimer.Dispose();
                tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // 跟随主题配色的提示框，长文本自动换行
    class ThemedTip : ToolTip
    {
        const int MaxWidth = 320;
        const int Pad = 6;
        const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
        string current = "";

        public ThemedTip()
        {
            OwnerDraw = true;
            // 桌面面板平时不是激活窗口，默认情况下 ToolTip 不会显示
            ShowAlways = true;
            Popup += (s, e) => e.ToolTipSize = Measure(current);
            Draw += OnDraw;
        }

        public void ShowText(string text, IWin32Window owner, Point at)
        {
            current = text;
            Show(text, owner, at);
        }

        static Size Measure(string text)
        {
            var s = TextRenderer.MeasureText(text, Theme.Font, new Size(MaxWidth, int.MaxValue), Flags);
            return new Size(Math.Min(s.Width, MaxWidth) + Pad * 2, s.Height + Pad * 2);
        }

        void OnDraw(object sender, DrawToolTipEventArgs e)
        {
            var r = e.Bounds;
            using (var b = new SolidBrush(Theme.InputBack)) e.Graphics.FillRectangle(b, r);
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
            var textRect = new Rectangle(r.X + Pad, r.Y + Pad, r.Width - Pad * 2, r.Height - Pad * 2);
            TextRenderer.DrawText(e.Graphics, current, Theme.Font, textRect, Theme.Fore, Flags);
        }
    }
}
