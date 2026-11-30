using System.Collections.Generic;
using Microsoft.Win32;

namespace DeskOrganizer
{
    // 读取"桌面图标设置"，返回用户勾选显示的系统图标（此电脑、回收站等）
    static class ShellDesktopItems
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";

        // 注册表里没有值时 Windows 的默认行为：只显示回收站
        static readonly string[] Order = { DesktopScanner.ThisPC, DesktopScanner.UserFiles, DesktopScanner.Network, DesktopScanner.ControlPanel, DesktopScanner.RecycleBin };

        public static List<DesktopEntry> Visible()
        {
            var list = new List<DesktopEntry>();
            RegistryKey k = null;
            try { k = Registry.CurrentUser.OpenSubKey(Key); }
            catch (System.Exception) { }
            using (k)
            {
                foreach (var path in Order)
                {
                    var name = path.Substring(2); // 去掉 "::"
                    object v = k != null ? k.GetValue(name) : null;
                    bool shown = v is int ? (int)v == 0 : path == DesktopScanner.RecycleBin;
                    if (shown) list.Add(DesktopScanner.Virtual(path));
                }
            }
            return list;
        }
    }
}
