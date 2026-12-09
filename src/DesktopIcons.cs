using System;

namespace DeskOrganizer
{
    static class DesktopIcons
    {
        const int ToggleDesktopIcons = 0x7402;
        const int WS_VISIBLE = 0x10000000;
        const int SW_HIDE = 0, SW_SHOWNA = 8;

        internal static IntPtr FindDefView()
        {
            var dv = Native.FindWindowEx(Native.FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv != IntPtr.Zero) return dv;
            Native.EnumWindows((h, l) =>
            {
                if (Native.ClassOf(h) != "WorkerW") return true;
                var d = Native.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (d == IntPtr.Zero) return true;
                dv = d;
                return false;
            }, IntPtr.Zero);
            return dv;
        }

        // 看图标列表自身的 WS_VISIBLE：宿主 WorkerW 被隐藏时 IsWindowVisible 总是 false
        public static bool AreVisible()
        {
            var lv = Native.FindWindowEx(FindDefView(), IntPtr.Zero, "SysListView32", null);
            return lv != IntPtr.Zero && (Native.GetWindowLong(lv, Native.GWL_STYLE) & WS_VISIBLE) != 0;
        }

        public static void SetVisible(bool visible)
        {
            var dv = FindDefView();
            if (dv != IntPtr.Zero && AreVisible() != visible)
                Native.SendMessage(dv, Native.WM_COMMAND, new IntPtr(ToggleDesktopIcons), IntPtr.Zero);
            SyncHost();
        }

        // 资源管理器进入 WorkerW 分离模式（Win+Tab、壁纸幻灯片、动态壁纸软件等会触发）后，
        // 图标所在的 WorkerW 盖在壁纸层之上，而壁纸原本由图标列表画出来；
        // 图标列表隐藏时这个 WorkerW 只剩一片黑色，所以把它一起隐藏，露出下面的 Progman 壁纸
        public static void SyncHost()
        {
            var host = WorkerWHost();
            if (host == IntPtr.Zero) return;
            bool want = AreVisible();
            if (Native.IsWindowVisible(host) != want) Native.ShowWindow(host, want ? SW_SHOWNA : SW_HIDE);
        }

        // 退出时把 WorkerW 还给资源管理器，否则用户无法再右键桌面
        public static void ReleaseHost()
        {
            var host = WorkerWHost();
            if (host != IntPtr.Zero && !Native.IsWindowVisible(host)) Native.ShowWindow(host, SW_SHOWNA);
        }

        // 宿主 WorkerW 被隐藏时返回其中的 DefView，否则返回 IntPtr.Zero
        public static IntPtr HiddenDefView()
        {
            var host = WorkerWHost();
            return host != IntPtr.Zero && !Native.IsWindowVisible(host) ? FindDefView() : IntPtr.Zero;
        }

        static IntPtr WorkerWHost()
        {
            var dv = FindDefView();
            var host = dv != IntPtr.Zero ? Native.GetAncestor(dv, Native.GA_ROOT) : IntPtr.Zero;
            return host != IntPtr.Zero && Native.ClassOf(host) == "WorkerW" ? host : IntPtr.Zero;
        }
    }
}
