using System;
using System.Collections.Generic;
using System.IO;

namespace DeskOrganizer
{
    public class DesktopEntry
    {
        public string Path;
        public string Name;
        public bool IsDirectory;
        public DateTime Modified;
        // 快捷方式（.lnk）解析出的目标路径；不是快捷方式或解析不了时为 null
        public string LinkTarget;
        public bool LinkTargetIsDirectory;
    }

    public static class SortMode
    {
        public const string Newest = "newest";
        public const string Name = "name";
    }

    public static class DesktopScanner
    {
        // 系统虚拟桌面项（不在桌面目录里，用 shell 解析名表示）
        public const string ThisPC = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        public const string RecycleBin = "::{645FF040-5081-101B-9F08-00AA002F954E}";
        public const string Network = "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}";
        public const string ControlPanel = "::{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}";
        public const string UserFiles = "::{59031a47-3f72-44a7-89c5-5595fe6b30ee}";

        static readonly Dictionary<string, string> VirtualNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ThisPC, "此电脑" },
            { RecycleBin, "回收站" },
            { Network, "网络" },
            { ControlPanel, "控制面板" },
            { UserFiles, Environment.UserName },
        };

        public static bool IsVirtual(string path)
        {
            return path != null && path.StartsWith("::", StringComparison.Ordinal);
        }

        public static DesktopEntry Virtual(string path)
        {
            return new DesktopEntry { Path = path, IsDirectory = false, Name = DisplayName(path, false) };
        }

        public static List<DesktopEntry> Scan(IEnumerable<string> dirs)
        {
            var list = new List<DesktopEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in dirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                string[] paths;
                try { paths = Directory.GetFileSystemEntries(dir); }
                catch (Exception) { continue; }
                foreach (var p in paths)
                {
                    FileAttributes attr;
                    try { attr = File.GetAttributes(p); }
                    catch (Exception) { continue; }
                    if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    if (!seen.Add(p)) continue;
                    bool isDir = (attr & FileAttributes.Directory) != 0;
                    DateTime modified;
                    try { modified = File.GetLastWriteTime(p); }
                    catch (Exception) { modified = DateTime.MinValue; }
                    var entry = new DesktopEntry { Path = p, IsDirectory = isDir, Name = DisplayName(p, isDir), Modified = modified };
                    if (!isDir && p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        entry.LinkTarget = LinkResolver.GetTarget(p);
                        entry.LinkTargetIsDirectory = entry.LinkTarget != null && Directory.Exists(entry.LinkTarget);
                    }
                    list.Add(entry);
                }
            }
            Sort(list, SortMode.Name);
            return list;
        }

        // Newest：修改时间新的在前，时间相同按名称；其他值按名称
        public static void Sort(List<DesktopEntry> list, string mode)
        {
            if (mode == SortMode.Newest)
            {
                list.Sort((a, b) =>
                {
                    int c = b.Modified.CompareTo(a.Modified);
                    return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            else
            {
                list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            }
        }

        public static string DisplayName(string path, bool isDirectory)
        {
            string known;
            if (IsVirtual(path)) return VirtualNames.TryGetValue(path, out known) ? known : path;
            var name = System.IO.Path.GetFileName(path);
            if (!isDirectory && name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            return name;
        }
    }
}
