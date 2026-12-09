using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeskOrganizer
{
    // 图标宿主 WorkerW 被隐藏后，右键落在壁纸层（Progman / 壁纸 WorkerW）上不会弹出桌面菜单；
    // 用低级鼠标钩子把这类右键转发给隐藏的 DefView，由它弹出系统桌面菜单
    sealed class DesktopRightClick : IDisposable
    {
        const int WH_MOUSE_LL = 14, WM_RBUTTONUP = 0x0205, WM_CONTEXTMENU = 0x007B;

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT { public Native.POINT pt; public int mouseData, flags, time; public IntPtr extra; }

        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        readonly HookProc proc; // 保持引用，防止委托被回收
        IntPtr hook;

        public DesktopRightClick()
        {
            proc = OnMouse;
            using (var m = Process.GetCurrentProcess().MainModule)
                hook = SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(m.ModuleName), 0);
        }

        IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && wParam.ToInt32() == WM_RBUTTONUP)
            {
                var info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                var dv = DesktopIcons.HiddenDefView();
                if (dv != IntPtr.Zero && OnWallpaper(info.pt))
                {
                    int lp = (info.pt.Y << 16) | (info.pt.X & 0xFFFF);
                    PostMessage(dv, WM_CONTEXTMENU, dv, new IntPtr(lp));
                }
            }
            return CallNextHookEx(hook, code, wParam, lParam);
        }

        static bool OnWallpaper(Native.POINT p)
        {
            var root = Native.GetAncestor(Native.WindowFromPoint(p), Native.GA_ROOT);
            var cls = Native.ClassOf(root);
            return cls == "Progman" || cls == "WorkerW";
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        }
    }
}
