using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskOrganizer
{
    static class DesktopPin
    {
        // 图标所在 DefView 的顶层宿主：Progman，或 WorkerW 分离模式下的某个 WorkerW
        public static IntPtr Host()
        {
            var dv = DesktopIcons.FindDefView();
            var host = dv != IntPtr.Zero ? Native.GetAncestor(dv, Native.GA_ROOT) : IntPtr.Zero;
            if (host == IntPtr.Zero) host = Native.FindWindow("Progman", null);
            return host;
        }

        // 在 CreateParams 中调用：WinForms 对 ShowInTaskbar=false 的窗体会塞一个隐藏的 owner，这里改成桌面宿主
        public static void ApplyOwner(CreateParams cp)
        {
            var host = Host();
            if (host != IntPtr.Zero) cp.Parent = host;
        }

        // 窗口由桌面宿主拥有：Win+D 不会隐藏它，并且始终保持在最底层
        public static void Pin(Form form)
        {
            var host = Host();
            if (host != IntPtr.Zero) Native.SetOwner(form.Handle, host);
            Native.SetWindowPos(form.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // 在 WndProc 中调用：任何 Z 序变化都强制改为 HWND_BOTTOM
        public static void KeepAtBottom(ref Message m)
        {
            if (m.Msg != Native.WM_WINDOWPOSCHANGING) return;
            var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
            if ((wp.flags & Native.SWP_NOZORDER) != 0) return;
            wp.hwndInsertAfter = Native.HWND_BOTTOM;
            Marshal.StructureToPtr(wp, m.LParam, false);
        }
    }
}
