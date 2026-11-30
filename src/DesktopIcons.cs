using System;

namespace DeskOrganizer
{
    static class DesktopIcons
    {
        const int ToggleDesktopIcons = 0x7402;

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

        public static bool AreVisible()
        {
            var lv = Native.FindWindowEx(FindDefView(), IntPtr.Zero, "SysListView32", null);
            return lv != IntPtr.Zero && Native.IsWindowVisible(lv);
        }

        public static void SetVisible(bool visible)
        {
            var dv = FindDefView();
            if (dv == IntPtr.Zero || AreVisible() == visible) return;
            Native.SendMessage(dv, Native.WM_COMMAND, new IntPtr(ToggleDesktopIcons), IntPtr.Zero);
        }
    }
}
