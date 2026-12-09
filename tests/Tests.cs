using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeskOrganizer;

static class Tests
{
    static int passed, failed;

    static void Check(bool cond, string name)
    {
        if (cond) passed++;
        else { failed++; Console.WriteLine("FAIL: " + name); }
    }

    static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "DeskOrgTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    static int Main()
    {
        ClassifierTests();
        ScannerTests();
        VirtualItemTests();
        SortTests();
        LinkTests();
        JsonFileTests();
        TodoTests();
        ConfigTests();
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    static void ClassifierTests()
    {
        var c = new Classifier(Classifier.DefaultRules());
        Check(c.Classify(@"C:\d\周报.XLSX", false) == Category.Docs, "大写扩展名归文档");
        Check(c.Classify(@"C:\d\项目", true) == Category.Folders, "目录归文件夹");
        Check(c.Classify(@"C:\d\微信.lnk", false) == Category.Apps, "lnk 归应用");
        Check(c.Classify(@"C:\d\a.png", false) == Category.Images, "png 归图片");
        Check(c.Classify(@"C:\d\a.7z", false) == Category.Archives, "7z 归压缩");
        Check(c.Classify(@"C:\d\noext", false) == Category.Other, "无扩展名归其他");
        Check(c.Classify(@"C:\d\a.unknown", false) == Category.Other, "未知扩展名归其他");
        var custom = new Classifier(new Dictionary<string, List<string>> { { Category.Docs, new List<string> { "foo" } } });
        Check(custom.Classify(@"C:\d\a.foo", false) == Category.Docs, "规则里不带点的扩展名也能匹配");
    }

    static void VirtualItemTests()
    {
        var c = new Classifier(Classifier.DefaultRules());
        Check(c.Classify(DesktopScanner.ThisPC, false) == Category.Apps, "此电脑归应用");
        Check(DesktopScanner.IsVirtual(DesktopScanner.RecycleBin), "回收站是虚拟项");
        Check(!DesktopScanner.IsVirtual(@"C:\d\a.txt"), "普通路径不是虚拟项");
        Check(DesktopScanner.DisplayName(DesktopScanner.ThisPC, false) == "此电脑", "此电脑显示名");
        Check(DesktopScanner.DisplayName(DesktopScanner.RecycleBin, false) == "回收站", "回收站显示名");
        var e = DesktopScanner.Virtual(DesktopScanner.RecycleBin);
        Check(e.Name == "回收站" && !e.IsDirectory && e.Path == DesktopScanner.RecycleBin, "虚拟条目字段");
    }

    static void ScannerTests()
    {
        var d = TempDir();
        File.WriteAllText(Path.Combine(d, "a.txt"), "x");
        File.WriteAllText(Path.Combine(d, "微信.lnk"), "x");
        Directory.CreateDirectory(Path.Combine(d, "sub"));
        var hidden = Path.Combine(d, "desktop.ini");
        File.WriteAllText(hidden, "x");
        File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.System);

        var list = DesktopScanner.Scan(new[] { d, d, Path.Combine(d, "missing") });
        var names = list.Select(e => e.Name).ToList();
        Check(list.Count == 3, "扫描到 3 项（隐藏文件被排除、重复目录去重、不存在的目录忽略），实际 " + list.Count);
        Check(names.Contains("a.txt"), "包含 a.txt");
        Check(names.Contains("微信"), "lnk 显示名去掉扩展名");
        Check(list.Any(e => e.Name == "sub" && e.IsDirectory), "目录标记 IsDirectory");
        Check(!names.Contains("desktop.ini"), "排除隐藏/系统文件");
    }

    // 用 WScript.Shell 创建快捷方式（测试专用）
    static void MakeLink(string lnk, string target)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        var shell = Activator.CreateInstance(shellType);
        var link = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
        link.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, link, new object[] { target });
        link.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, link, null);
    }

    static void LinkTests()
    {
        var d = TempDir();
        var folder = Path.Combine(d, "资料");
        Directory.CreateDirectory(folder);
        var doc = Path.Combine(d, "报表.xlsx");
        File.WriteAllText(doc, "x");
        var exe = Path.Combine(d, "tool.exe");
        File.WriteAllText(exe, "x");

        var scan = Path.Combine(d, "desk");
        Directory.CreateDirectory(scan);
        MakeLink(Path.Combine(scan, "资料 - 快捷方式.lnk"), folder);
        MakeLink(Path.Combine(scan, "报表.lnk"), doc);
        MakeLink(Path.Combine(scan, "tool.lnk"), exe);
        File.WriteAllText(Path.Combine(scan, "坏的.lnk"), "not a link");

        var list = DesktopScanner.Scan(new[] { scan });
        var c = new Classifier(Classifier.DefaultRules());
        Func<string, string> cat = name => c.Classify(list.First(e => e.Name == name));
        Check(list.First(e => e.Name == "资料 - 快捷方式").LinkTarget == folder, "解析出快捷方式目标");
        Check(cat("资料 - 快捷方式") == Category.Folders, "指向文件夹的快捷方式归文件夹");
        Check(cat("报表") == Category.Docs, "指向文档的快捷方式归文档");
        Check(cat("tool") == Category.Apps, "指向程序的快捷方式归应用");
        Check(cat("坏的") == Category.Apps, "解析不了的快捷方式归应用");

        // 目标是未知类型（比如 .msc）也算应用
        var unknown = new DesktopEntry { Path = @"C:\d\服务.lnk", Name = "服务", LinkTarget = @"C:\Windows\system32\services.msc" };
        Check(c.Classify(unknown) == Category.Apps, "目标为未知类型的快捷方式归应用");
        var plain = new DesktopEntry { Path = @"C:\d\a.png", Name = "a.png" };
        Check(c.Classify(plain) == Category.Images, "普通文件按扩展名");
    }

    static void SortTests()
    {
        var d = TempDir();
        var older = Path.Combine(d, "a-old.txt");
        var newer = Path.Combine(d, "z-new.txt");
        File.WriteAllText(older, "x");
        File.WriteAllText(newer, "x");
        File.SetLastWriteTime(older, new DateTime(2026, 1, 1));
        File.SetLastWriteTime(newer, new DateTime(2026, 6, 1));

        var list = DesktopScanner.Scan(new[] { d });
        Check(list[0].Name == "a-old.txt", "Scan 默认按名称排序");
        Check(list[1].Modified == new DateTime(2026, 6, 1), "记录修改时间");

        DesktopScanner.Sort(list, SortMode.Newest);
        Check(list[0].Name == "z-new.txt", "按时间排序：最新在前");
        DesktopScanner.Sort(list, SortMode.Name);
        Check(list[0].Name == "a-old.txt", "按名称排序");

        var cfg = new ConfigStore(Path.Combine(d, "c.json"));
        Check(cfg.Config.SortMode == SortMode.Newest, "默认排序为最新在前");
    }

    static void JsonFileTests()
    {
        var d = TempDir();
        var p = Path.Combine(d, "x.json");
        JsonFile.Save(p, new List<string> { "a", "b" });
        var back = JsonFile.Load(p, () => new List<string>());
        Check(back.Count == 2 && back[1] == "b", "JSON 往返");
        Check(!File.Exists(p + ".tmp"), "不残留 tmp 文件");

        File.WriteAllText(p, "{ not json");
        var fb = JsonFile.Load(p, () => new List<string> { "fallback" });
        Check(fb.Count == 1 && fb[0] == "fallback", "损坏文件回退默认值");
        Check(File.Exists(p + ".bak"), "损坏文件备份为 .bak");

        var missing = JsonFile.Load(Path.Combine(d, "none.json"), () => new List<string> { "m" });
        Check(missing[0] == "m", "文件不存在时用默认值");
    }

    static void TodoTests()
    {
        var d = TempDir();
        var p = Path.Combine(d, "todos.json");
        long t = 0;
        Func<long> clock = () => ++t;
        var s = new TodoStore(p, clock);
        int changes = 0;
        s.Changed += () => changes++;

        Check(s.Add("   ") == null, "空白内容不添加");
        var a = s.Add(" a ");
        var b = s.Add("b");
        var c = s.Add("c");
        Check(a.Text == "a", "文本去除首尾空格");
        Check(string.Join(",", s.Items.Select(i => i.Text)) == "a,b,c", "按创建时间排序");

        s.Toggle(a.Id);
        Check(string.Join(",", s.Items.Select(i => i.Text)) == "b,c,a", "已完成的移到底部");
        s.Toggle(c.Id);
        Check(string.Join(",", s.Items.Select(i => i.Text)) == "b,a,c", "已完成的按完成时间排序");
        s.Toggle(a.Id);
        Check(string.Join(",", s.Items.Select(i => i.Text)) == "a,b,c", "取消完成后回到未完成区");

        var reloaded = new TodoStore(p, clock);
        Check(string.Join(",", reloaded.Items.Select(i => i.Text + (i.Done ? "*" : ""))) == "a,b,c*", "持久化往返");

        s.Remove(b.Id);
        Check(s.Items.Count == 2, "删除");
        Check(changes == 7, "每次修改都触发 Changed，实际 " + changes);
    }

    static void ConfigTests()
    {
        var d = TempDir();
        var p = Path.Combine(d, "config.json");
        var s = new ConfigStore(p);
        Check(s.Config.Rules.ContainsKey(Category.Apps), "默认规则");
        Check(s.Config.SelectedTab == Category.Docs, "默认 Tab 为文档");
        Check(s.Config.Floating.Count == 0, "默认无悬浮图标");
        Check(s.Config.FilePanel == null, "默认无面板位置");
        Check(s.Config.FontSize == 0, "默认字号为 0（使用默认）");

        s.Config.FilePanel = new PanelBounds { X = 1, Y = 2, W = 300, H = 400 };
        s.Config.Floating.Add(new FloatingEntry { Path = @"C:\a.txt", X = 5, Y = 6 });
        s.Config.SelectedTab = Category.Images;
        s.Config.FontSize = 12;
        s.Save();

        var r = new ConfigStore(p).Config;
        Check(r.FilePanel != null && r.FilePanel.W == 300, "面板位置持久化");
        Check(r.Floating.Count == 1 && r.Floating[0].Y == 6, "悬浮图标持久化");
        Check(r.SelectedTab == Category.Images, "Tab 持久化");
        Check(r.FontSize == 12, "字号持久化");
    }
}
