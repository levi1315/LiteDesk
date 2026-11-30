using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskOrganizer
{
    // 悬浮图标：逐像素透明的分层窗口（和系统桌面图标一样边缘平滑），整块区域都可点击
    public class FloatingIcon : Form
    {
        // 和系统桌面图标的布局一致：图标顶部留 2px，图标和文字之间 4px
        const int IconTop = 2;
        const int TextGap = 4;
        readonly int iconSize;

        public readonly string FilePath;
        readonly Bitmap icon;
        readonly string label;
        bool pressed, dragging, hovered;
        Point downCursor, downLocation;

        public event Action<FloatingIcon> Moved;
        public event Action<FloatingIcon> RetractRequested;

        public FloatingIcon(string path, Point location)
        {
            FilePath = path;
            label = DesktopScanner.DisplayName(path, Directory.Exists(path));
            iconSize = DesktopMetrics.IconSize;
            icon = Shell.GetIcon(path, iconSize);

            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Font = DesktopMetrics.TitleFont;
            Size = DesktopMetrics.Spacing;
            Location = location;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x80000; // WS_EX_TOOLWINDOW | WS_EX_LAYERED
                DesktopPin.ApplyOwner(cp);
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DesktopPin.Pin(this);
            Render();
        }

        // WinForms 在窗体显示时会重新设置 owner，所以显示后再挂一次
        protected override void SetVisibleCore(bool value)
        {
            base.SetVisibleCore(value);
            if (value && IsHandleCreated) DesktopPin.Pin(this);
        }

        protected override void WndProc(ref Message m)
        {
            DesktopPin.KeepAtBottom(ref m);
            if (Native.IsCloseCommand(ref m)) return;
            base.WndProc(ref m);
        }

        void Raise(Action<FloatingIcon> h)
        {
            if (h != null) h(this);
        }

        // 画到 32 位带透明通道的位图上，再整体交给系统合成
        void Render()
        {
            if (!IsHandleCreated) return;
            using (var bmp = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    int textTop = IconTop + iconSize + TextGap;
                    // 最多两行，超出用省略号
                    var rect = new RectangleF(3, textTop, Width - 6, Font.Height * 2 + 2);
                    using (var fmt = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                    {
                        // 高亮范围和系统一样只包住图标和文字；平时 alpha=1 肉眼不可见，但整块都能接收鼠标
                        float textH = Math.Min(rect.Height, g.MeasureString(label, Font, (int)rect.Width, fmt).Height);
                        var bg = new Rectangle(1, 0, Width - 2, (int)Math.Ceiling(textTop + textH + 3));
                        using (var path = ScrollList.Rounded(bg, 3))
                        using (var b = new SolidBrush(hovered ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(1, 0, 0, 0)))
                            g.FillPath(b, path);
                        if (hovered)
                            using (var path = ScrollList.Rounded(bg, 3))
                            using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255)))
                                g.DrawPath(pen, path);

                        if (icon != null) g.DrawImage(icon, (Width - iconSize) / 2, IconTop, iconSize, iconSize);

                        // 柔和阴影：四周淡一圈，右下再深一点
                        using (var soft = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                            foreach (var o in new[] { new PointF(-1, 0), new PointF(1, 0), new PointF(0, -1), new PointF(0, 1) })
                                g.DrawString(label, Font, soft, Offset(rect, o), fmt);
                        using (var deep = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                            g.DrawString(label, Font, deep, Offset(rect, new PointF(1, 1)), fmt);
                        g.DrawString(label, Font, Brushes.White, rect, fmt);
                    }
                }
                LayeredWindow.Update(this, bmp);
            }
        }

        static RectangleF Offset(RectangleF r, PointF o)
        {
            return new RectangleF(r.X + o.X, r.Y + o.Y, r.Width, r.Height);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Render();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Render();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            downCursor = Cursor.Position;
            downLocation = Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed) return;
            var p = Cursor.Position;
            int dx = p.X - downCursor.X, dy = p.Y - downCursor.Y;
            if (!dragging && Math.Abs(dx) < SystemInformation.DragSize.Width && Math.Abs(dy) < SystemInformation.DragSize.Height) return;
            dragging = true;
            Location = new Point(downLocation.X + dx, downLocation.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                ShellMenu.Show(this, new[] { FilePath }, PointToScreen(e.Location),
                    new ShellMenu.Extra("打开所在位置", () => Shell.Reveal(FilePath)) { Enabled = !DesktopScanner.IsVirtual(FilePath) },
                    new ShellMenu.Extra("收回面板", () => Raise(RetractRequested)));
                return;
            }
            bool wasDragging = dragging;
            pressed = dragging = false;
            if (wasDragging) Raise(Moved);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left) Shell.Open(FilePath);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && icon != null) icon.Dispose();
            base.Dispose(disposing);
        }
    }

    // UpdateLayeredWindow 封装：把带透明通道的位图作为窗口内容
    static class LayeredWindow
    {
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int CX, CY; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        public static void Update(Form form, Bitmap bmp)
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr mem = CreateCompatibleDC(screen);
            IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0)); // 生成预乘透明度的 DIB
            IntPtr old = SelectObject(mem, hbmp);
            try
            {
                var size = new SIZE { CX = bmp.Width, CY = bmp.Height };
                var src = new POINT();
                var dst = new POINT { X = form.Left, Y = form.Top };
                var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 }; // AC_SRC_ALPHA
                UpdateLayeredWindow(form.Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2); // ULW_ALPHA
            }
            finally
            {
                SelectObject(mem, old);
                DeleteObject(hbmp);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }
}
