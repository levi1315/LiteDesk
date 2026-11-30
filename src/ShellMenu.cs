using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeskOrganizer
{
    // Windows 原生右键菜单（和资源管理器一致），末尾可追加自定义项
    static class ShellMenu
    {
        public class Extra
        {
            public string Text;
            public Action Run;
            public bool Enabled = true;
            public Extra(string text, Action run) { Text = text; Run = run; }
        }

        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            void ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr pchEaten, out IntPtr ppidl, IntPtr pdwAttributes);
            void EnumObjects(IntPtr hwnd, int flags, out IntPtr ppenum);
            void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            void BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
            void CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
            void GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);
            void GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
        }

        [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu
        {
            [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
            [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uFlags, IntPtr reserved, StringBuilder name, int cchMax);
        }

        [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu2
        {
            [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
            [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uFlags, IntPtr reserved, StringBuilder name, int cchMax);
            [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
        }

        [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu3
        {
            [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX pici);
            [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uFlags, IntPtr reserved, StringBuilder name, int cchMax);
            [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
            [PreserveSig] int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr result);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CMINVOKECOMMANDINFOEX
        {
            public int cbSize;
            public int fMask;
            public IntPtr hwnd;
            public IntPtr lpVerb;
            public IntPtr lpParameters;
            public IntPtr lpDirectory;
            public int nShow;
            public int dwHotKey;
            public IntPtr hIcon;
            public IntPtr lpTitle;
            public IntPtr lpVerbW;
            public IntPtr lpParametersW;
            public IntPtr lpDirectoryW;
            public IntPtr lpTitleW;
            public int ptX, ptY;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr bindCtx, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32.dll")]
        static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr ppidlLast);
        [DllImport("shell32.dll")] static extern int SHGetDesktopFolder(out IntPtr ppshf);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr pv);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr hmenu);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenu(IntPtr hmenu, uint flags, UIntPtr id, string text);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr hmenu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);

        static Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");
        static Guid IID_IContextMenu = new Guid("000214E4-0000-0000-C000-000000000046");

        const uint CmdFirst = 1, CmdLast = 0x7FFF, ExtraFirst = 0x8000;
        const uint CMF_NORMAL = 0, CMF_EXPLORE = 0x4, CMF_CANRENAME = 0x10, CMF_EXTENDEDVERBS = 0x100;
        const uint MF_STRING = 0, MF_GRAYED = 0x1, MF_SEPARATOR = 0x800;
        const uint TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2;
        const uint GCS_VERBW = 4;
        const int CMIC_MASK_UNICODE = 0x4000, CMIC_MASK_PTINVOKE = 0x20000000;

        // 文件所在目录作为分组键；虚拟项（此电脑等）的父级是桌面
        static string ParentKey(string path)
        {
            return DesktopScanner.IsVirtual(path) ? "::" : (Path.GetDirectoryName(path) ?? "");
        }

        public static void Show(Control owner, IList<string> paths, Point screen, params Extra[] extras)
        {
            Show(owner, paths, screen, null, extras);
        }

        // rename：原生菜单里点"重命名"时的处理（需要资源管理器视图才能生效，所以交给调用方）；为 null 时弹重命名窗口
        public static void Show(Control owner, IList<string> paths, Point screen, Action<string> rename, params Extra[] extras)
        {
            if (paths.Count == 0) return;
            // 一个原生菜单只能针对同一个文件夹里的项目：用户桌面和公共桌面混选时，只取和第一项同目录的
            var key = ParentKey(paths[0]);
            var group = paths.Where(p => string.Equals(ParentKey(p), key, StringComparison.OrdinalIgnoreCase)).ToList();

            var absolute = new List<IntPtr>();
            var children = new List<IntPtr>();
            IntPtr folderPtr = IntPtr.Zero, menuPtr = IntPtr.Zero;
            object folderObj = null, menuObj = null;
            try
            {
                foreach (var p in group)
                {
                    IntPtr pidl;
                    uint attrs;
                    if (SHParseDisplayName(p, IntPtr.Zero, out pidl, 0, out attrs) != 0 || pidl == IntPtr.Zero) continue;
                    absolute.Add(pidl);
                }
                if (absolute.Count == 0) { FallbackMenu(owner, screen, extras); return; }

                // 父文件夹由第一项绑定；同目录的其他项取各自的最后一级 PIDL
                foreach (var pidl in absolute)
                {
                    IntPtr parent, last;
                    if (SHBindToParent(pidl, ref IID_IShellFolder, out parent, out last) != 0) continue;
                    if (folderPtr == IntPtr.Zero) folderPtr = parent;
                    else Marshal.Release(parent);
                    children.Add(last);
                }
                if (folderPtr == IntPtr.Zero) { FallbackMenu(owner, screen, extras); return; }

                folderObj = Marshal.GetObjectForIUnknown(folderPtr);
                var folder = (IShellFolder)folderObj;
                folder.GetUIObjectOf(owner.Handle, (uint)children.Count, children.ToArray(), ref IID_IContextMenu, IntPtr.Zero, out menuPtr);
                menuObj = Marshal.GetObjectForIUnknown(menuPtr);

                uint flags = CMF_NORMAL | CMF_EXPLORE | CMF_CANRENAME;
                if ((Control.ModifierKeys & Keys.Shift) != 0) flags |= CMF_EXTENDEDVERBS;
                Track(owner, menuObj, screen, flags, extras, verb =>
                {
                    if (!string.Equals(verb, "rename", StringComparison.OrdinalIgnoreCase)) return false;
                    if (rename != null) rename(group[0]);
                    else RenameDialog.Run(owner, group[0]);
                    return true;
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("右键菜单出错：" + ex.Message, "桌面整理");
            }
            finally
            {
                if (menuObj != null) Marshal.ReleaseComObject(menuObj);
                if (menuPtr != IntPtr.Zero) Marshal.Release(menuPtr);
                if (folderObj != null) Marshal.ReleaseComObject(folderObj);
                if (folderPtr != IntPtr.Zero) Marshal.Release(folderPtr);
                foreach (var pidl in absolute) CoTaskMemFree(pidl);
            }
        }

        // 文件夹空白处的原生菜单（新建、粘贴等）；执行了菜单命令时返回 true
        public static bool ShowBackground(Control owner, string folderPath, Point screen)
        {
            IntPtr pidl = IntPtr.Zero, desktopPtr = IntPtr.Zero, folderPtr = IntPtr.Zero, menuPtr = IntPtr.Zero;
            object desktopObj = null, folderObj = null, menuObj = null;
            try
            {
                uint attrs;
                if (SHParseDisplayName(folderPath, IntPtr.Zero, out pidl, 0, out attrs) != 0) return false;
                if (SHGetDesktopFolder(out desktopPtr) != 0) return false;
                desktopObj = Marshal.GetObjectForIUnknown(desktopPtr);
                ((IShellFolder)desktopObj).BindToObject(pidl, IntPtr.Zero, ref IID_IShellFolder, out folderPtr);
                folderObj = Marshal.GetObjectForIUnknown(folderPtr);
                ((IShellFolder)folderObj).CreateViewObject(owner.Handle, ref IID_IContextMenu, out menuPtr);
                menuObj = Marshal.GetObjectForIUnknown(menuPtr);
                return Track(owner, menuObj, screen, CMF_NORMAL, new Extra[0], null);
            }
            catch (Exception ex)
            {
                MessageBox.Show("右键菜单出错：" + ex.Message, "桌面整理");
                return false;
            }
            finally
            {
                if (menuObj != null) Marshal.ReleaseComObject(menuObj);
                if (menuPtr != IntPtr.Zero) Marshal.Release(menuPtr);
                if (folderObj != null) Marshal.ReleaseComObject(folderObj);
                if (folderPtr != IntPtr.Zero) Marshal.Release(folderPtr);
                if (desktopObj != null) Marshal.ReleaseComObject(desktopObj);
                if (desktopPtr != IntPtr.Zero) Marshal.Release(desktopPtr);
                if (pidl != IntPtr.Zero) CoTaskMemFree(pidl);
            }
        }

        // 弹出菜单并执行选中的命令。handleVerb 返回 true 表示该命令已由调用方处理
        static bool Track(Control owner, object menuObj, Point screen, uint flags, Extra[] extras, Func<string, bool> handleVerb)
        {
            var cm = (IContextMenu)menuObj;
            var hmenu = CreatePopupMenu();
            try
            {
                cm.QueryContextMenu(hmenu, 0, CmdFirst, CmdLast, flags);
                if (extras.Length > 0)
                {
                    AppendMenu(hmenu, MF_SEPARATOR, UIntPtr.Zero, null);
                    for (int i = 0; i < extras.Length; i++)
                        AppendMenu(hmenu, MF_STRING | (extras[i].Enabled ? 0 : MF_GRAYED), new UIntPtr(ExtraFirst + (uint)i), extras[i].Text);
                }

                // 新建、发送到、打开方式等子菜单需要把菜单消息转给 IContextMenu2/3
                var hook = new MenuHook(menuObj as IContextMenu2, menuObj as IContextMenu3);
                var top = owner.FindForm() ?? owner;
                hook.AssignHandle(top.Handle);
                int cmd;
                try
                {
                    SetForegroundWindow(top.Handle);
                    cmd = TrackPopupMenuEx(hmenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, screen.X, screen.Y, top.Handle, IntPtr.Zero);
                }
                finally { hook.ReleaseHandle(); }
                if (cmd == 0) return false;

                if (cmd >= ExtraFirst)
                {
                    int i = cmd - (int)ExtraFirst;
                    if (i < extras.Length) extras[i].Run();
                    return true;
                }

                if (handleVerb != null)
                {
                    var verb = new StringBuilder(256);
                    cm.GetCommandString(new UIntPtr((uint)(cmd - CmdFirst)), GCS_VERBW, IntPtr.Zero, verb, verb.Capacity);
                    if (handleVerb(verb.ToString())) return true;
                }

                var info = new CMINVOKECOMMANDINFOEX
                {
                    cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFOEX)),
                    fMask = CMIC_MASK_UNICODE | CMIC_MASK_PTINVOKE,
                    hwnd = top.Handle,
                    lpVerb = new IntPtr(cmd - CmdFirst),
                    lpVerbW = new IntPtr(cmd - CmdFirst),
                    nShow = 1,
                    ptX = screen.X,
                    ptY = screen.Y,
                };
                cm.InvokeCommand(ref info);
                return true;
            }
            finally { DestroyMenu(hmenu); }
        }

        // 解析失败（比如文件刚被删掉）时，只显示自定义项
        static void FallbackMenu(Control owner, Point screen, Extra[] extras)
        {
            if (extras.Length == 0) return;
            var menu = MenuStyle.NewMenu();
            foreach (var x in extras)
            {
                var run = x.Run;
                menu.Items.Add(new ToolStripMenuItem(x.Text, null, (s, e) => run()) { Enabled = x.Enabled });
            }
            MenuStyle.Polish(menu);
            menu.Closed += (s, e) => owner.BeginInvoke(new Action(menu.Dispose));
            menu.Show(screen);
        }

        class MenuHook : NativeWindow
        {
            readonly IContextMenu2 cm2;
            readonly IContextMenu3 cm3;

            public MenuHook(IContextMenu2 cm2, IContextMenu3 cm3)
            {
                this.cm2 = cm2;
                this.cm3 = cm3;
            }

            protected override void WndProc(ref Message m)
            {
                const int WM_INITMENUPOPUP = 0x117, WM_DRAWITEM = 0x2B, WM_MEASUREITEM = 0x2C, WM_MENUCHAR = 0x120;
                if (m.Msg == WM_INITMENUPOPUP || m.Msg == WM_DRAWITEM || m.Msg == WM_MEASUREITEM || m.Msg == WM_MENUCHAR)
                {
                    IntPtr result;
                    if (cm3 != null && cm3.HandleMenuMsg2((uint)m.Msg, m.WParam, m.LParam, out result) == 0) { m.Result = result; return; }
                    if (cm2 != null && cm2.HandleMenuMsg((uint)m.Msg, m.WParam, m.LParam) == 0) { m.Result = IntPtr.Zero; return; }
                }
                base.WndProc(ref m);
            }
        }
    }

    // 重命名小窗口：默认只选中文件名（不含扩展名），和资源管理器一致
    class RenameDialog : Form
    {
        readonly TextBox box;

        RenameDialog(string name, bool isDirectory)
        {
            Text = "重命名";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = PanelForm.UiFont;
            ClientSize = new Size(360, 88);
            box = new TextBox { Text = name, Left = 12, Top = 14, Width = 336 };
            var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, Left = 186, Top = 50, Width = 78 };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Left = 270, Top = 50, Width = 78 };
            Controls.AddRange(new Control[] { box, ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
            int dot = isDirectory ? -1 : name.LastIndexOf('.');
            Shown += (s, e) => { box.Focus(); box.Select(0, dot > 0 ? dot : name.Length); };
        }

        public static void Run(IWin32Window owner, string path)
        {
            if (DesktopScanner.IsVirtual(path)) return;
            bool isDir = Directory.Exists(path);
            var oldName = Path.GetFileName(path);
            using (var dlg = new RenameDialog(oldName, isDir))
            {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                var newName = dlg.box.Text.Trim();
                if (newName.Length == 0 || newName == oldName) return;
                if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    MessageBox.Show("文件名不能包含下列字符：\\ / : * ? \" < > |", "重命名");
                    return;
                }
                var target = Path.Combine(Path.GetDirectoryName(path), newName);
                try
                {
                    if (isDir) Directory.Move(path, target);
                    else File.Move(path, target);
                }
                catch (Exception ex) { MessageBox.Show("重命名失败：" + ex.Message, "重命名"); }
            }
        }
    }
}
