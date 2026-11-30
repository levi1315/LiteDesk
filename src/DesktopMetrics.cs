using System;
using System.Drawing;
using Microsoft.Win32;

namespace DeskOrganizer
{
    // 系统桌面图标的显示参数：图标大小、网格间距、标题字体。悬浮图标照此绘制，和系统图标保持一致
    static class DesktopMetrics
    {
        const int LVM_GETITEMSPACING = 0x1033;

        // 「查看」里的 小/中/大 图标：32 / 48 / 96
        public static int IconSize
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Bags\1\Desktop"))
                    {
                        var v = k != null ? k.GetValue("IconSize") : null;
                        if (v is int && (int)v >= 16 && (int)v <= 256) return (int)v;
                    }
                }
                catch (Exception) { }
                return 48;
            }
        }

        // 桌面网格的单元格大小（系统桌面列表的图标间距）
        public static Size Spacing
        {
            get
            {
                var lv = Native.FindWindowEx(DesktopIcons.FindDefView(), IntPtr.Zero, "SysListView32", null);
                if (lv != IntPtr.Zero)
                {
                    long v = Native.SendMessage(lv, LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero).ToInt64();
                    int cx = (int)(v & 0xFFFF), cy = (int)((v >> 16) & 0xFFFF);
                    if (cx > 20 && cy > 20) return new Size(cx, cy);
                }
                return new Size(76, 101);
            }
        }

        public static Font TitleFont { get { return SystemFonts.IconTitleFont; } }

        // 对齐到网格：取点所在的单元格左上角
        public static Point CellAt(Point p)
        {
            var s = Spacing;
            return new Point(FloorDiv(p.X, s.Width) * s.Width, FloorDiv(p.Y, s.Height) * s.Height);
        }

        // 对齐到网格：取离窗口左上角最近的单元格
        public static Point NearestCell(Point topLeft)
        {
            var s = Spacing;
            return CellAt(new Point(topLeft.X + s.Width / 2, topLeft.Y + s.Height / 2));
        }

        static int FloorDiv(int a, int b)
        {
            return (int)Math.Floor((double)a / b);
        }
    }
}
