using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace DeskOrganizer
{
    // 读取 .lnk 快捷方式的目标路径；解析不了（文件损坏、应用商店应用等没有文件路径的目标）返回 null
    public static class LinkResolver
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr findData, uint flags);
            // 其余方法用不到，不需要声明（COM 按虚表顺序调用，只用第一个方法是安全的）
        }

        public static string GetTarget(string lnkPath)
        {
            object link = null;
            try
            {
                link = new ShellLink();
                ((IPersistFile)link).Load(lnkPath, 0);
                var sb = new StringBuilder(1024);
                ((IShellLinkW)link).GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                var target = sb.ToString();
                return target.Length > 0 ? target : null;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
            }
        }
    }
}
