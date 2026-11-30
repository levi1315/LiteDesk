using System;
using System.Collections.Generic;
using System.IO;

namespace DeskOrganizer
{
    public static class Category
    {
        public const string Apps = "应用";
        public const string Folders = "文件夹";
        public const string Docs = "文档";
        public const string Images = "图片";
        public const string Archives = "压缩";
        public const string Other = "其他";
        public static readonly string[] Order = { Apps, Folders, Docs, Images, Archives, Other };
    }

    public class Classifier
    {
        readonly Dictionary<string, string> byExt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Classifier(Dictionary<string, List<string>> rules)
        {
            foreach (var kv in rules)
            {
                foreach (var ext in kv.Value)
                {
                    var e = ext.StartsWith(".") ? ext : "." + ext;
                    if (!byExt.ContainsKey(e)) byExt[e] = kv.Key;
                }
            }
        }

        public string Classify(string path, bool isDirectory)
        {
            if (DesktopScanner.IsVirtual(path)) return Category.Apps;
            if (isDirectory) return Category.Folders;
            string cat;
            return byExt.TryGetValue(Path.GetExtension(path), out cat) ? cat : Category.Other;
        }

        // 快捷方式按目标分类：指向文件夹归文件夹，指向文档/图片等归对应类别，
        // 指向程序、未知类型或解析不了的仍归应用
        public string Classify(DesktopEntry entry)
        {
            if (entry.LinkTarget == null) return Classify(entry.Path, entry.IsDirectory);
            if (entry.LinkTargetIsDirectory) return Category.Folders;
            var cat = Classify(entry.LinkTarget, false);
            return cat == Category.Other ? Category.Apps : cat;
        }

        public static Dictionary<string, List<string>> DefaultRules()
        {
            return new Dictionary<string, List<string>>
            {
                { Category.Apps, new List<string> { ".lnk", ".url", ".exe" } },
                { Category.Docs, new List<string> { ".xlsx", ".xls", ".csv", ".docx", ".doc", ".pdf", ".txt", ".html", ".htm", ".pptx", ".ppt", ".md" } },
                { Category.Images, new List<string> { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".svg" } },
                { Category.Archives, new List<string> { ".zip", ".rar", ".7z", ".tar", ".gz" } },
            };
        }
    }
}
