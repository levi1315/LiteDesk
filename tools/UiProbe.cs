// 非侵入式 UI 测试工具：给 DeskOrganizer 的窗口直接发鼠标消息、用 PrintWindow 截图，不移动真实鼠标
// 用法：UiProbe <面板标题> <命令>...
//   click X Y | rclick X Y | move X Y | wheel X Y DELTA | sleep MS | shot FILE | popups PREFIX | esc | children
//   坐标相对于面板窗口左上角
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class UiProbe
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    static uint pid;

    static string Text(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }
    static string Cls(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    static Rectangle Rect(IntPtr h) { RECT r; GetWindowRect(h, out r); return Rectangle.FromLTRB(r.L, r.T, r.R, r.B); }

    static List<IntPtr> TopLevels()
    {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    // 找屏幕点所在的最深可见子窗口（不受其他程序窗口遮挡影响）
    static IntPtr Deepest(IntPtr root, Point screen)
    {
        IntPtr best = root;
        int bestArea = int.MaxValue;
        EnumChildWindows(root, (h, l) =>
        {
            if (!IsWindowVisible(h)) return true;
            var r = Rect(h);
            int area = r.Width * r.Height;
            if (r.Contains(screen) && area < bestArea) { best = h; bestArea = area; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    static IntPtr MakeLParam(int x, int y) { return new IntPtr((y << 16) | (x & 0xFFFF)); }

    static void Mouse(IntPtr panel, int x, int y, params int[] msgs)
    {
        var pr = Rect(panel);
        var screen = new Point(pr.X + x, pr.Y + y);
        var target = Deepest(panel, screen);
        var p = new POINT { X = screen.X, Y = screen.Y };
        ScreenToClient(target, ref p);
        foreach (var m in msgs)
        {
            IntPtr w = IntPtr.Zero;
            if (m == 0x0201) w = new IntPtr(1);   // MK_LBUTTON
            if (m == 0x0204) w = new IntPtr(2);   // MK_RBUTTON
            PostMessage(target, m, w, MakeLParam(p.X, p.Y));
            Thread.Sleep(60);
        }
        Console.WriteLine("  -> " + Cls(target) + " at client (" + p.X + "," + p.Y + ")");
    }

    static void Shot(IntPtr h, string file)
    {
        var r = Rect(h);
        using (var bmp = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height)))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                var hdc = g.GetHdc();
                PrintWindow(h, hdc, 2); // PW_RENDERFULLCONTENT
                g.ReleaseHdc(hdc);
            }
            bmp.Save(file, ImageFormat.Png);
        }
        Console.WriteLine("  shot " + file + " " + r);
    }

    static int Main(string[] args)
    {
        var procs = Process.GetProcessesByName("DeskOrganizer");
        if (procs.Length == 0) { Console.WriteLine("DeskOrganizer not running"); return 1; }
        pid = (uint)procs[0].Id;
        IntPtr panel = IntPtr.Zero;
        foreach (var h in TopLevels()) if (Text(h) == args[0]) panel = h;
        if (panel == IntPtr.Zero) { Console.WriteLine("panel not found: " + args[0]); return 1; }
        Console.WriteLine("panel " + args[0] + " " + Rect(panel));

        for (int i = 1; i < args.Length; i++)
        {
            var c = args[i];
            Console.WriteLine(c);
            if (c == "click") { Mouse(panel, int.Parse(args[++i]), int.Parse(args[++i]), 0x0200, 0x0201, 0x0202); }
            else if (c == "rclick") { Mouse(panel, int.Parse(args[++i]), int.Parse(args[++i]), 0x0200, 0x0204, 0x0205); }
            else if (c == "move") { Mouse(panel, int.Parse(args[++i]), int.Parse(args[++i]), 0x0200); }
            else if (c == "wheel")
            {
                int x = int.Parse(args[++i]), y = int.Parse(args[++i]), delta = int.Parse(args[++i]);
                var pr = Rect(panel);
                var screen = new Point(pr.X + x, pr.Y + y);
                var target = Deepest(panel, screen);
                PostMessage(target, 0x020A, new IntPtr(delta << 16), MakeLParam(screen.X, screen.Y));
                Console.WriteLine("  -> " + Cls(target));
            }
            else if (c == "sleep") { Thread.Sleep(int.Parse(args[++i])); }
            else if (c == "shot") { Shot(panel, args[++i]); }
            else if (c == "popups")
            {
                var prefix = args[++i];
                int n = 0;
                foreach (var h in TopLevels())
                {
                    var t = Text(h);
                    if (t == "待办" || t == "桌面" || Rect(h).Width < 4) continue;
                    Shot(h, prefix + (n++) + ".png");
                    Console.WriteLine("    popup class=" + Cls(h) + " title='" + t + "'");
                }
            }
            else if (c == "drag")
            {
                int x1 = int.Parse(args[++i]), y1 = int.Parse(args[++i]), x2 = int.Parse(args[++i]), y2 = int.Parse(args[++i]);
                var pr = Rect(panel);
                var target = Deepest(panel, new Point(pr.X + x1, pr.Y + y1));
                var tr = Rect(target);
                Func<int, int, IntPtr> lp = (x, y) => MakeLParam(pr.X + x - tr.X, pr.Y + y - tr.Y);
                PostMessage(target, 0x0200, IntPtr.Zero, lp(x1, y1)); Thread.Sleep(50);
                PostMessage(target, 0x0201, new IntPtr(1), lp(x1, y1)); Thread.Sleep(50);
                for (int k = 1; k <= 8; k++) { PostMessage(target, 0x0200, new IntPtr(1), lp(x1 + (x2 - x1) * k / 8, y1 + (y2 - y1) * k / 8)); Thread.Sleep(40); }
                PostMessage(target, 0x0202, IntPtr.Zero, lp(x2, y2)); Thread.Sleep(80);
                Console.WriteLine("  -> " + Cls(target));
            }
            else if (c == "key")
            {
                int x = int.Parse(args[++i]), y = int.Parse(args[++i]), vk = Convert.ToInt32(args[++i], 16);
                var pr = Rect(panel);
                var target = Deepest(panel, new Point(pr.X + x, pr.Y + y));
                PostMessage(target, 0x0100, new IntPtr(vk), IntPtr.Zero);
                Thread.Sleep(50);
                PostMessage(target, 0x0101, new IntPtr(vk), new IntPtr(unchecked((int)0xC0000001)));
                Console.WriteLine("  -> " + Cls(target) + " vk=" + vk);
            }
            else if (c == "type")
            {
                int x = int.Parse(args[++i]), y = int.Parse(args[++i]);
                var text = args[++i];
                var pr = Rect(panel);
                var target = Deepest(panel, new Point(pr.X + x, pr.Y + y));
                foreach (var ch in text) { PostMessage(target, 0x0102, new IntPtr(ch), new IntPtr(1)); Thread.Sleep(20); }
                Console.WriteLine("  -> " + Cls(target) + " typed " + text.Length);
            }
            else if (c == "cancelmenu")
            {
                PostMessage(panel, 0x001F, IntPtr.Zero, IntPtr.Zero); // WM_CANCELMODE 结束原生菜单
            }
            else if (c == "windows")
            {
                EnumWindows((h, l) =>
                {
                    if (!IsWindowVisible(h)) return true;
                    uint p; GetWindowThreadProcessId(h, out p);
                    var cls = Cls(h);
                    if (p == pid || cls == "#32768") Console.WriteLine("  " + cls + " '" + Text(h) + "' pid=" + p + " " + Rect(h));
                    return true;
                }, IntPtr.Zero);
            }
            else if (c == "esc")
            {
                foreach (var h in TopLevels())
                {
                    var t = Text(h);
                    if (t == "待办" || t == "桌面") continue;
                    PostMessage(h, 0x0100, new IntPtr(0x1B), IntPtr.Zero); // WM_KEYDOWN VK_ESCAPE
                }
            }
            else if (c == "children")
            {
                EnumChildWindows(panel, (h, l) => { Console.WriteLine("  " + Cls(h) + " vis=" + IsWindowVisible(h) + " " + Rect(h)); return true; }, IntPtr.Zero);
            }
        }
        return 0;
    }
}
