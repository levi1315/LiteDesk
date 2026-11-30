using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskOrganizer
{
    static class Shell
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1, SHGFI_LINKOVERLAY = 0x8000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);

        [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW")]
        static extern IntPtr SHGetFileInfoPidl(IntPtr pidl, uint attr, ref SHFILEINFO info, uint size, uint flags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr bindCtx, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

        [DllImport("ole32.dll")]
        static extern void CoTaskMemFree(IntPtr pv);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        const uint SHGFI_PIDL = 0x8;

        public static Bitmap GetIcon(string path, bool large)
        {
            var info = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_LINKOVERLAY | (large ? 0u : SHGFI_SMALLICON);
            if (DesktopScanner.IsVirtual(path))
            {
                // 此电脑、回收站等虚拟项：先解析成 PIDL 再取图标
                IntPtr pidl;
                uint attrs;
                if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attrs) != 0 || pidl == IntPtr.Zero) return null;
                try { SHGetFileInfoPidl(pidl, 0, ref info, (uint)Marshal.SizeOf(info), flags | SHGFI_PIDL); }
                finally { CoTaskMemFree(pidl); }
            }
            else if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), flags) == IntPtr.Zero)
            {
                return null;
            }
            if (info.hIcon == IntPtr.Zero) return null;
            try
            {
                using (var icon = Icon.FromHandle(info.hIcon)) return icon.ToBitmap();
            }
            finally { DestroyIcon(info.hIcon); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        // 移到回收站（可还原），Windows 会按系统设置弹出确认框；多个文件只确认一次
        public static void Recycle(IWin32Window owner, IEnumerable<string> paths)
        {
            var real = new List<string>();
            foreach (var p in paths) if (!DesktopScanner.IsVirtual(p)) real.Add(p);
            if (real.Count == 0) return;
            var op = new SHFILEOPSTRUCT
            {
                hwnd = owner != null ? owner.Handle : IntPtr.Zero,
                wFunc = 3,                         // FO_DELETE
                pFrom = string.Join("\0", real) + "\0\0",
                fFlags = 0x40 | 0x4000,            // FOF_ALLOWUNDO | FOF_WANTNUKEWARNING
            };
            SHFileOperation(ref op);
        }

        public static void Open(string path)
        {
            try
            {
                if (DesktopScanner.IsVirtual(path)) Process.Start("explorer.exe", "shell:" + path);
                else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show("无法打开：" + path + "\n" + ex.Message, "桌面整理"); }
        }

        public static void Reveal(string path)
        {
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch (Exception ex) { MessageBox.Show("无法定位：" + path + "\n" + ex.Message, "桌面整理"); }
        }
    }
}
