using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class FloatingIcon : Form
    {
        // 接近黑色的透明色键：文字抗锯齿产生的边缘会偏暗，看起来像阴影
        static readonly Color Key = Color.FromArgb(1, 1, 1);

        public readonly string FilePath;
        readonly Bitmap icon;
        readonly string label;
        bool pressed, dragging;
        Point downCursor, downLocation;

        public event Action<FloatingIcon> Moved;
        public event Action<FloatingIcon> RetractRequested;

        public FloatingIcon(string path, Point location)
        {
            FilePath = path;
            label = DesktopScanner.DisplayName(path, Directory.Exists(path));
            icon = Shell.GetIcon(path, true);

            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Key;
            TransparencyKey = Key;
            DoubleBuffered = true;
            Font = PanelForm.UiFont;
            Size = new Size(84, 92);
            Location = location;

        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int iconBottom = 6;
            if (icon != null)
            {
                e.Graphics.DrawImage(icon, (Width - icon.Width) / 2, 6, icon.Width, icon.Height);
                iconBottom = 6 + icon.Height;
            }
            var textRect = new Rectangle(2, iconBottom + 4, Width - 4, Height - iconBottom - 6);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            var shadow = textRect;
            shadow.Offset(1, 1);
            TextRenderer.DrawText(e.Graphics, label, Font, shadow, Color.Black, flags);
            TextRenderer.DrawText(e.Graphics, label, Font, textRect, Color.White, flags);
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
            if (disposing)
            {
                if (icon != null) icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
