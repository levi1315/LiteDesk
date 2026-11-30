# DeskOrganizer 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal：** 做一个轻量的 Windows 桌面整理工具。功能包括：隐藏系统桌面图标、文件按类型分 Tab 展示、悬浮图标、待办清单、开机自启。

**Architecture：** 单个 WinForms exe，常驻托盘。

- 纯逻辑层不依赖 WinForms，可以单独测试：`Classifier`、`DesktopScanner`、`JsonFile`、`TodoStore`、`ConfigStore`。
- 界面层由三类窗口组成：面板基类 `PanelForm`，以及从它派生的 `FilePanel`、`TodoPanel`；悬浮图标 `FloatingIcon`。
- 窗口通过"把 owner 设为 Progman 并固定在 HWND_BOTTOM"的方式挂在桌面层。
- 系统桌面图标用 `SHELLDLL_DefView` 的 `WM_COMMAND 0x7402` 来切换显示和隐藏。

**Tech Stack：** C# 5、.NET Framework 4.8、WinForms、`System.Web.Extensions`（JavaScriptSerializer）。不依赖任何第三方库。

## Global Constraints

- 编译器：`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，**只支持 C# 5**。以下写法一律不能用：字符串插值 `$""`、`?.`、`out var`、表达式体成员 `=>`（lambda 除外）、自动属性初始化器、`nameof`。
- 数据目录：`%AppData%\DeskOrganizer\`，文件有 `config.json`、`todos.json`。
- 分类 Tab 的固定顺序：应用 / 文件夹 / 文档 / 图片 / 压缩 / 其他。
- 开机自启注册表：`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，值名 `DeskOrganizer`，值为带引号的 exe 路径。
- 界面字体：`Microsoft YaHei UI` 9pt。面板背景 `#343840`，不透明度 0.88。
- 项目目录目前不是 git 仓库，计划中不包含 commit 步骤。
- 手动验证前必须先退出其他桌面整理工具，否则两者会互相干扰。

## 文件结构

```
build.bat                 编译；参数 test 表示只编译并运行测试
src/Classifier.cs         Category 常量 + 扩展名分类
src/DesktopScanner.cs     扫描桌面目录 → DesktopEntry 列表
src/JsonFile.cs           JSON 原子写入、容错读取
src/TodoStore.cs          待办模型与存储
src/ConfigStore.cs        配置模型与存储
src/Native.cs             Win32 P/Invoke 声明
src/DesktopIcons.cs       系统桌面图标的显示和隐藏
src/DesktopPin.cs         把窗口挂到桌面层
src/Shell.cs              打开文件、在资源管理器中定位、获取系统图标
src/AutoStart.cs          开机自启
src/PanelForm.cs          面板基类
src/TodoPanel.cs          待办面板（含自绘列表 TodoListView）
src/FilePanel.cs          文件面板（含自绘 Tab 条 TabStrip）
src/FloatingIcon.cs       悬浮图标窗口
src/FloatingManager.cs    悬浮图标管理
src/TrayApp.cs            托盘、生命周期、资源管理器重启后恢复
src/Program.cs            程序入口、单实例
tests/Tests.cs            纯逻辑测试（控制台程序）
```

---

### Task 1：纯逻辑层 + 构建脚本 + 测试

**Files：**
- Create：`build.bat`、`tests/Tests.cs`、`src/Classifier.cs`、`src/DesktopScanner.cs`、`src/JsonFile.cs`、`src/TodoStore.cs`、`src/ConfigStore.cs`

**Interfaces：**
- Produces：
  - `Category.{Apps,Folders,Docs,Images,Archives,Other,Order}`
  - `new Classifier(Dictionary<string,List<string>>)`、`.Classify(string path, bool isDir) : string`、`Classifier.DefaultRules()`
  - `DesktopEntry{Path,Name,IsDirectory}`、`DesktopScanner.Scan(IEnumerable<string>) : List<DesktopEntry>`、`DesktopScanner.DisplayName(string,bool)`
  - `JsonFile.Load<T>(string, Func<T>)`、`JsonFile.Save(string, object)`
  - `TodoItem`、`new TodoStore(string path, Func<long> clock)`、`.Items`、`.Add(string)`、`.Toggle(string id)`、`.Remove(string id)`、`event Action Changed`、`TodoStore.Now()`
  - `PanelBounds{X,Y,W,H}`、`FloatingEntry{Path,X,Y}`、`AppConfig`、`new ConfigStore(string)`、`.Config`、`.Save()`、`ConfigStore.DataDir`

- [ ] **Step 1：写 build.bat**

```bat
@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
cd /d "%~dp0"
if not exist bin mkdir bin
set LOGIC=src\Classifier.cs src\DesktopScanner.cs src\JsonFile.cs src\TodoStore.cs src\ConfigStore.cs
"%CSC%" /nologo /target:exe /out:bin\Tests.exe /r:System.Web.Extensions.dll %LOGIC% tests\Tests.cs
if errorlevel 1 exit /b 1
if "%1"=="test" goto test
"%CSC%" /nologo /target:winexe /optimize+ /out:bin\DeskOrganizer.exe /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 exit /b 1
echo Build OK
exit /b 0
:test
bin\Tests.exe
exit /b %errorlevel%
```

- [ ] **Step 2：写测试 `tests/Tests.cs`**

```csharp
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

        s.Config.FilePanel = new PanelBounds { X = 1, Y = 2, W = 300, H = 400 };
        s.Config.Floating.Add(new FloatingEntry { Path = @"C:\a.txt", X = 5, Y = 6 });
        s.Config.SelectedTab = Category.Images;
        s.Save();

        var r = new ConfigStore(p).Config;
        Check(r.FilePanel != null && r.FilePanel.W == 300, "面板位置持久化");
        Check(r.Floating.Count == 1 && r.Floating[0].Y == 6, "悬浮图标持久化");
        Check(r.SelectedTab == Category.Images, "Tab 持久化");
    }
}
```

- [ ] **Step 3：运行测试，确认失败**

Run：`cmd /c build.bat test`
Expected：编译失败，报找不到 `src\Classifier.cs` 等源文件。

- [ ] **Step 4：写 `src/Classifier.cs`**

```csharp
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
            if (isDirectory) return Category.Folders;
            string cat;
            return byExt.TryGetValue(Path.GetExtension(path), out cat) ? cat : Category.Other;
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
```

- [ ] **Step 5：写 `src/DesktopScanner.cs`**

```csharp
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
    }

    public static class DesktopScanner
    {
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
                    list.Add(new DesktopEntry { Path = p, IsDirectory = isDir, Name = DisplayName(p, isDir) });
                }
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        public static string DisplayName(string path, bool isDirectory)
        {
            var name = System.IO.Path.GetFileName(path);
            if (!isDirectory && name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            return name;
        }
    }
}
```

- [ ] **Step 6：写 `src/JsonFile.cs`**

```csharp
using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DeskOrganizer
{
    public static class JsonFile
    {
        public static T Load<T>(string path, Func<T> fallback) where T : class
        {
            if (!File.Exists(path)) return fallback();
            try
            {
                var value = new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
                if (value != null) return value;
            }
            catch (Exception) { }
            try { File.Copy(path, path + ".bak", true); } catch (Exception) { }
            return fallback();
        }

        public static void Save(string path, object value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(value), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
```

- [ ] **Step 7：写 `src/TodoStore.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskOrganizer
{
    public class TodoItem
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public bool Done { get; set; }
        public long CreatedAt { get; set; }
        public long DoneAt { get; set; }
    }

    public class TodoStore
    {
        readonly string path;
        readonly Func<long> clock;
        readonly List<TodoItem> items;

        public event Action Changed;

        public TodoStore(string path, Func<long> clock)
        {
            this.path = path;
            this.clock = clock;
            items = JsonFile.Load(path, () => new List<TodoItem>());
            items.RemoveAll(i => i == null || string.IsNullOrEmpty(i.Id));
        }

        public static long Now() { return DateTime.UtcNow.Ticks; }

        public List<TodoItem> Items
        {
            get
            {
                return items.Where(i => !i.Done).OrderBy(i => i.CreatedAt)
                    .Concat(items.Where(i => i.Done).OrderBy(i => i.DoneAt))
                    .ToList();
            }
        }

        public TodoItem Add(string text)
        {
            if (text == null || text.Trim().Length == 0) return null;
            var item = new TodoItem { Id = Guid.NewGuid().ToString("N"), Text = text.Trim(), CreatedAt = clock() };
            items.Add(item);
            Commit();
            return item;
        }

        public void Toggle(string id)
        {
            var item = items.FirstOrDefault(i => i.Id == id);
            if (item == null) return;
            item.Done = !item.Done;
            item.DoneAt = item.Done ? clock() : 0;
            Commit();
        }

        public void Remove(string id)
        {
            if (items.RemoveAll(i => i.Id == id) > 0) Commit();
        }

        void Commit()
        {
            JsonFile.Save(path, items);
            var h = Changed;
            if (h != null) h();
        }
    }
}
```

- [ ] **Step 8：写 `src/ConfigStore.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.IO;

namespace DeskOrganizer
{
    public class PanelBounds
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
    }

    public class FloatingEntry
    {
        public string Path { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
    }

    public class AppConfig
    {
        public PanelBounds FilePanel { get; set; }
        public PanelBounds TodoPanel { get; set; }
        public Dictionary<string, List<string>> Rules { get; set; }
        public string SelectedTab { get; set; }
        public List<FloatingEntry> Floating { get; set; }
        public bool IconsHiddenByApp { get; set; }
        public bool IconsVisibleBefore { get; set; }
    }

    public class ConfigStore
    {
        readonly string path;

        public AppConfig Config { get; private set; }

        public static string DataDir
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskOrganizer"); }
        }

        public ConfigStore(string path)
        {
            this.path = path;
            Config = JsonFile.Load(path, () => new AppConfig());
            if (Config.Rules == null || Config.Rules.Count == 0) Config.Rules = Classifier.DefaultRules();
            if (Config.Floating == null) Config.Floating = new List<FloatingEntry>();
            if (Array.IndexOf(Category.Order, Config.SelectedTab) < 0) Config.SelectedTab = Category.Docs;
        }

        public void Save()
        {
            JsonFile.Save(path, Config);
        }
    }
}
```

- [ ] **Step 9：运行测试，确认全部通过**

Run：`cmd /c build.bat test`
Expected：`NN passed, 0 failed`，退出码 0。

---

### Task 2：Win32 / Shell 辅助类

**Files：**
- Create：`src/Native.cs`、`src/DesktopIcons.cs`、`src/DesktopPin.cs`、`src/Shell.cs`、`src/AutoStart.cs`

**Interfaces：**
- Produces：
  - `DesktopIcons.AreVisible() : bool`、`DesktopIcons.SetVisible(bool)`
  - `DesktopPin.Pin(Form)`、`DesktopPin.KeepAtBottom(ref Message)`
  - `Shell.Open(string)`、`Shell.Reveal(string)`、`Shell.GetIcon(string path, bool large) : Bitmap`（失败时返回 null）
  - `AutoStart.IsEnabled() : bool`、`AutoStart.Set(bool)`
  - `Native.*`：其他类用到的 P/Invoke 声明

这些类直接调用 Win32，没有自动测试；Task 3 跑起来以后手动验证。

- [ ] **Step 1：写 `src/Native.cs`**

```csharp
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DeskOrganizer
{
    static class Native
    {
        public const int WM_COMMAND = 0x0111;
        public const int WM_NCHITTEST = 0x0084;
        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int EM_SETCUEBANNER = 0x1501;
        public const int GWL_HWNDPARENT = -8;
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        public const uint GA_ROOT = 2;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd, hwndInsertAfter;
            public int x, y, cx, cy;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, string lParam);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] static extern int SetWindowLong32(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

        public static void SetOwner(IntPtr hwnd, IntPtr owner)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hwnd, GWL_HWNDPARENT, owner);
            else SetWindowLong32(hwnd, GWL_HWNDPARENT, owner.ToInt32());
        }

        public static string ClassOf(IntPtr hwnd)
        {
            var sb = new StringBuilder(256);
            GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
    }
}
```

- [ ] **Step 2：写 `src/DesktopIcons.cs`**

```csharp
using System;

namespace DeskOrganizer
{
    static class DesktopIcons
    {
        const int ToggleDesktopIcons = 0x7402;

        static IntPtr FindDefView()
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
```

- [ ] **Step 3：写 `src/DesktopPin.cs`**

```csharp
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskOrganizer
{
    static class DesktopPin
    {
        // 窗口由 Progman 拥有：Win+D 不会隐藏它，并且始终保持在最底层
        public static void Pin(Form form)
        {
            Native.SetOwner(form.Handle, Native.FindWindow("Progman", null));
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
```

- [ ] **Step 4：写 `src/Shell.cs`**

```csharp
using System;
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

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        public static Bitmap GetIcon(string path, bool large)
        {
            var info = new SHFILEINFO();
            uint flags = SHGFI_ICON | SHGFI_LINKOVERLAY | (large ? 0u : SHGFI_SMALLICON);
            if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), flags) == IntPtr.Zero || info.hIcon == IntPtr.Zero)
                return null;
            try
            {
                using (var icon = Icon.FromHandle(info.hIcon)) return icon.ToBitmap();
            }
            finally { DestroyIcon(info.hIcon); }
        }

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("无法打开：" + path + "\n" + ex.Message, "桌面整理"); }
        }

        public static void Reveal(string path)
        {
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch (Exception ex) { MessageBox.Show("无法定位：" + path + "\n" + ex.Message, "桌面整理"); }
        }
    }
}
```

- [ ] **Step 5：写 `src/AutoStart.cs`**

```csharp
using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskOrganizer
{
    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "DeskOrganizer";

        static string Command { get { return "\"" + Application.ExecutablePath + "\""; } }

        public static bool IsEnabled()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                return k != null && string.Equals(k.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static void Set(bool enabled)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) k.SetValue(ValueName, Command);
                else k.DeleteValue(ValueName, false);
            }
        }
    }
}
```

- [ ] **Step 6：确认测试仍然通过**

Run：`cmd /c build.bat test`
Expected：`0 failed`。主程序要到 Task 3 加入 `Program.cs` 后才能完整编译。

---

### Task 3：面板基类 + 待办面板 + 托盘入口（第一个可运行版本）

**Files：**
- Create：`src/PanelForm.cs`、`src/TodoPanel.cs`、`src/TrayApp.cs`、`src/Program.cs`

**Interfaces：**
- Consumes：`TodoStore`、`ConfigStore`、`DesktopPin`、`DesktopIcons`、`AutoStart`、`Native`
- Produces：
  - `PanelForm(string title, PanelBounds saved, Rectangle fallback)`、`event Action BoundsCommitted`、`ToBounds() : PanelBounds`、静态 `Back`、`Fore`、`UiFont`
  - `TodoPanel(TodoStore, PanelBounds, Rectangle)`
  - `TrayApp` 中的 `BuildUi()` 和 `TeardownUi()`，Task 4、Task 5 会往里面加内容

- [ ] **Step 1：写 `src/PanelForm.cs`**

```csharp
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class PanelForm : Form
    {
        public const int TitleHeight = 28;
        public const int Grip = 6;
        public static readonly Color Back = Color.FromArgb(52, 56, 64);
        public static readonly Color Fore = Color.FromArgb(235, 235, 235);
        public static readonly Color Line = Color.FromArgb(80, 84, 92);
        public static readonly Font UiFont = new Font("Microsoft YaHei UI", 9f);

        public event Action BoundsCommitted;

        public PanelForm(string title, PanelBounds saved, Rectangle fallback)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Back;
            ForeColor = Fore;
            Font = UiFont;
            Opacity = 0.88;
            DoubleBuffered = true;
            ResizeRedraw = true;
            MinimumSize = new Size(180, 120);
            Padding = new Padding(Grip, TitleHeight, Grip, Grip);

            var r = saved != null ? new Rectangle(saved.X, saved.Y, saved.W, saved.H) : fallback;
            if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(r))) r = fallback;
            Bounds = r;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW：不出现在 Alt+Tab 中
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DesktopPin.Pin(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(10, 0, Width - 20, TitleHeight), Fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            using (var pen = new Pen(Line)) e.Graphics.DrawLine(pen, 0, TitleHeight - 1, Width, TitleHeight - 1);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            var h = BoundsCommitted;
            if (h != null) h();
        }

        public PanelBounds ToBounds()
        {
            return new PanelBounds { X = Left, Y = Top, W = Width, H = Height };
        }

        protected override void WndProc(ref Message m)
        {
            DesktopPin.KeepAtBottom(ref m);
            base.WndProc(ref m);
            if (m.Msg == Native.WM_NCHITTEST && m.Result.ToInt64() == 1)
            {
                long lp = m.LParam.ToInt64();
                var p = PointToClient(new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF))));
                m.Result = new IntPtr(HitTest(p));
            }
        }

        int HitTest(Point p)
        {
            bool l = p.X < Grip, r = p.X >= Width - Grip, t = p.Y < Grip, b = p.Y >= Height - Grip;
            if (t && l) return 13; // HTTOPLEFT
            if (t && r) return 14; // HTTOPRIGHT
            if (b && l) return 16; // HTBOTTOMLEFT
            if (b && r) return 17; // HTBOTTOMRIGHT
            if (l) return 10;      // HTLEFT
            if (r) return 11;      // HTRIGHT
            if (t) return 12;      // HTTOP
            if (b) return 15;      // HTBOTTOM
            if (p.Y < TitleHeight) return 2; // HTCAPTION
            return 1;              // HTCLIENT
        }
    }
}
```

- [ ] **Step 2：写 `src/TodoPanel.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class TodoPanel : PanelForm
    {
        readonly TodoStore store;
        readonly TodoListView list;
        readonly TextBox input;

        public TodoPanel(TodoStore store, PanelBounds saved, Rectangle fallback)
            : base("待办", saved, fallback)
        {
            this.store = store;

            list = new TodoListView { Dock = DockStyle.Fill };
            list.ToggleRequested += id => store.Toggle(id);
            list.RemoveRequested += id => store.Remove(id);

            input = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(64, 68, 76),
                ForeColor = Fore,
            };
            input.KeyDown += OnInputKeyDown;
            input.HandleCreated += (s, e) => Native.SendMessage(input.Handle, Native.EM_SETCUEBANNER, new IntPtr(1), "添加待办，回车保存");

            var inputBox = new Panel { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8, 7, 8, 5), BackColor = Color.FromArgb(64, 68, 76) };
            inputBox.Controls.Add(input);

            Controls.Add(list);
            Controls.Add(inputBox);

            store.Changed += Reload;
            Reload();
        }

        void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (store.Add(input.Text) != null) input.Clear();
        }

        void Reload()
        {
            list.SetItems(store.Items);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) store.Changed -= Reload;
            base.Dispose(disposing);
        }
    }

    // 自绘列表：勾选框 + 文本；鼠标悬停的那一行在右侧显示 ×
    class TodoListView : Panel
    {
        const int RowHeight = 28;
        const int CloseWidth = 24;
        List<TodoItem> items = new List<TodoItem>();
        int hover = -1;

        public event Action<string> ToggleRequested;
        public event Action<string> RemoveRequested;

        public TodoListView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoScroll = true;
            BackColor = PanelForm.Back;
        }

        public void SetItems(List<TodoItem> newItems)
        {
            items = newItems;
            AutoScrollMinSize = new Size(0, items.Count * RowHeight);
            Invalidate();
        }

        int IndexAt(Point p)
        {
            int i = (p.Y - AutoScrollPosition.Y) / RowHeight;
            return i >= 0 && i < items.Count ? i : -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int w = ClientSize.Width;
            for (int i = 0; i < items.Count; i++)
            {
                int y = i * RowHeight + AutoScrollPosition.Y;
                if (y + RowHeight < 0 || y > ClientSize.Height) continue;
                var item = items[i];

                var box = new Rectangle(6, y + (RowHeight - 14) / 2, 14, 14);
                using (var pen = new Pen(Color.FromArgb(200, 200, 200), 1.4f)) g.DrawEllipse(pen, box);
                if (item.Done)
                {
                    using (var pen = new Pen(Color.FromArgb(120, 200, 140), 2f))
                        g.DrawLines(pen, new[] { new Point(box.X + 3, box.Y + 7), new Point(box.X + 6, box.Y + 10), new Point(box.X + 11, box.Y + 4) });
                }

                var textRect = new Rectangle(26, y, w - 26 - CloseWidth, RowHeight);
                using (var font = item.Done ? new Font(Font, FontStyle.Strikeout) : new Font(Font, FontStyle.Regular))
                {
                    TextRenderer.DrawText(g, item.Text, font, textRect, item.Done ? Color.FromArgb(140, 140, 140) : PanelForm.Fore,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }

                if (i == hover)
                {
                    TextRenderer.DrawText(g, "×", Font, new Rectangle(w - CloseWidth, y, CloseWidth, RowHeight), Color.FromArgb(230, 120, 120),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Location);
            if (i != hover) { hover = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int i = IndexAt(e.Location);
            if (i < 0) return;
            var h = e.X >= ClientSize.Width - CloseWidth ? RemoveRequested : ToggleRequested;
            if (h != null) h(items[i].Id);
        }
    }
}
```

- [ ] **Step 3：写 `src/TrayApp.cs`（第一版，只包含待办面板）**

```csharp
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class TrayApp : ApplicationContext
    {
        readonly ConfigStore store;
        readonly TodoStore todos;
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem iconsItem;
        readonly ToolStripMenuItem autoItem;
        readonly ExplorerRestartWatcher explorerWatcher;
        TodoPanel todoPanel;
        bool shutDown;

        public TrayApp()
        {
            store = new ConfigStore(Path.Combine(ConfigStore.DataDir, "config.json"));
            todos = new TodoStore(Path.Combine(ConfigStore.DataDir, "todos.json"), TodoStore.Now);

            HideDesktopIcons();
            BuildUi();

            iconsItem = new ToolStripMenuItem("显示桌面图标", null, (s, e) => DesktopIcons.SetVisible(!DesktopIcons.AreVisible()));
            autoItem = new ToolStripMenuItem("开机自启", null, (s, e) => AutoStart.Set(!AutoStart.IsEnabled()));
            var menu = new ContextMenuStrip();
            menu.Items.Add(iconsItem);
            menu.Items.Add(autoItem);
            menu.Items.Add(new ToolStripSeparator());
            // ExitThread 不一定会触发 ApplicationExit，所以先显式调用 Shutdown
            menu.Items.Add("退出", null, (s, e) => { Shutdown(); ExitThread(); });
            menu.Opening += (s, e) =>
            {
                iconsItem.Checked = DesktopIcons.AreVisible();
                autoItem.Checked = AutoStart.IsEnabled();
            };

            tray = new NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                Text = "桌面整理",
                ContextMenuStrip = menu,
                Visible = true,
            };

            explorerWatcher = new ExplorerRestartWatcher(OnExplorerRestarted);
            Application.ApplicationExit += (s, e) => Shutdown();
        }

        static Rectangle DefaultBounds(int indexFromRight, int width, int height)
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            int right = wa.Right - 12 - indexFromRight * (380 + 12);
            return new Rectangle(right - width, wa.Top + 12, width, height);
        }

        void BuildUi()
        {
            todoPanel = new TodoPanel(todos, store.Config.TodoPanel, DefaultBounds(1, 300, 360));
            todoPanel.BoundsCommitted += () => { store.Config.TodoPanel = todoPanel.ToBounds(); store.Save(); };
            todoPanel.Show();
        }

        void TeardownUi()
        {
            if (todoPanel != null) { todoPanel.Dispose(); todoPanel = null; }
        }

        void HideDesktopIcons()
        {
            var c = store.Config;
            if (!c.IconsHiddenByApp)
            {
                // 上次异常退出时 IconsHiddenByApp 仍为 true，这时保留当时记录的原始状态
                c.IconsVisibleBefore = DesktopIcons.AreVisible();
                c.IconsHiddenByApp = true;
                store.Save();
            }
            DesktopIcons.SetVisible(false);
        }

        void RestoreDesktopIcons()
        {
            var c = store.Config;
            if (!c.IconsHiddenByApp) return;
            DesktopIcons.SetVisible(c.IconsVisibleBefore);
            c.IconsHiddenByApp = false;
            store.Save();
        }

        void OnExplorerRestarted()
        {
            // 资源管理器重启后 Progman 换了新句柄，重建所有窗口，重新挂到桌面层
            TeardownUi();
            DesktopIcons.SetVisible(false);
            BuildUi();
        }

        void Shutdown()
        {
            if (shutDown) return;
            shutDown = true;
            TeardownUi();
            RestoreDesktopIcons();
            tray.Visible = false;
            tray.Dispose();
            explorerWatcher.DestroyHandle();
        }

        // 隐藏的顶层窗口，用来接收资源管理器重启时广播的 TaskbarCreated 消息
        class ExplorerRestartWatcher : NativeWindow
        {
            readonly int taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
            readonly Action onRestart;

            public ExplorerRestartWatcher(Action onRestart)
            {
                this.onRestart = onRestart;
                CreateHandle(new CreateParams());
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == taskbarCreated) onRestart();
                base.WndProc(ref m);
            }
        }
    }
}
```

- [ ] **Step 4：写 `src/Program.cs`**

```csharp
using System;
using System.Threading;
using System.Windows.Forms;

namespace DeskOrganizer
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "DeskOrganizer.SingleInstance", out created))
            {
                if (!created) return;
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }
}
```

- [ ] **Step 5：编译**

Run：`cmd /c build.bat`
Expected：`Build OK`，生成 `bin\DeskOrganizer.exe`。

- [ ] **Step 6：手动验证（先退出其他桌面整理工具）**

1. 运行 `bin\DeskOrganizer.exe`：系统桌面图标被隐藏，右上方出现「待办」面板，托盘出现图标。
2. 输入文字后回车，新增一条；点击勾选，显示删除线并移到底部；悬停显示 ×，点击即删除。
3. 拖动标题栏移动面板，拖动边缘调整大小。
4. 按 Win+D，面板仍然可见。
5. 托盘 →「退出」：系统桌面图标恢复显示。重新启动后，待办内容和面板位置都还在。
6. 已经运行时再启动一次：不会出现第二个实例。

如果第 4 步 Win+D 后面板消失：这说明 owner 方案在这台机器上无效。改成在 `DesktopPin.Pin` 里额外调用 `SetParent(handle, FindDefView 所在的 WorkerW)`，然后再验证。

---

### Task 4：文件面板

**Files：**
- Create：`src/FilePanel.cs`
- Modify：`src/TrayApp.cs`（`BuildUi`、`TeardownUi` 加入文件面板）

**Interfaces：**
- Consumes：`Classifier`、`DesktopScanner`、`ConfigStore`、`Shell`、`PanelForm`
- Produces：
  - `FilePanel(ConfigStore store, FloatingManager floating, Rectangle fallback)`、`Rescan()`、`Refill()`
  - 本 Task 先用 `FloatingManager` 的最小骨架，只实现 `IsFloating(string)` 返回 false、`Prune(List<DesktopEntry>)` 为空实现，保证能编译；Task 5 再补全。

- [ ] **Step 1：写 `src/FloatingManager.cs` 的最小骨架**

```csharp
using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeskOrganizer
{
    public class FloatingManager
    {
        public event Action Changed;
        public FloatingManager(ConfigStore store, Func<Rectangle> panelBounds) { }
        public bool IsFloating(string path) { return false; }
        public void Prune(List<DesktopEntry> existing) { }
        public void TryDetach(string path, Point screen) { }
        public void ShowAll() { }
        public void CloseAll() { }
    }
}
```

- [ ] **Step 2：写 `src/FilePanel.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class FilePanel : PanelForm
    {
        const string DragFormat = "DeskOrganizer.Path";

        readonly ConfigStore store;
        readonly FloatingManager floating;
        readonly Classifier classifier;
        readonly TabStrip tabs;
        readonly ListView list;
        readonly ImageList images;
        readonly Timer debounce;
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        List<DesktopEntry> entries = new List<DesktopEntry>();

        public static string[] DesktopDirs()
        {
            return new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            };
        }

        public FilePanel(ConfigStore store, FloatingManager floating, Rectangle fallback)
            : base("桌面", store.Config.FilePanel, fallback)
        {
            this.store = store;
            this.floating = floating;
            classifier = new Classifier(store.Config.Rules);

            tabs = new TabStrip(Category.Order, store.Config.SelectedTab) { Dock = DockStyle.Top };
            tabs.SelectedChanged += () =>
            {
                store.Config.SelectedTab = tabs.Selected;
                store.Save();
                Refill();
            };

            var iconSize = SystemInformation.SmallIconSize;
            images = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = iconSize };

            list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                HeaderStyle = ColumnHeaderStyle.None,
                FullRowSelect = true,
                MultiSelect = false,
                BorderStyle = BorderStyle.None,
                BackColor = Back,
                ForeColor = Fore,
                SmallImageList = images,
                ShowItemToolTips = true,
            };
            list.Columns.Add("名称");
            list.Resize += (s, e) => list.Columns[0].Width = list.ClientSize.Width;
            list.ItemActivate += (s, e) => { var en = SelectedEntry(); if (en != null) Shell.Open(en.Path); };
            list.ItemDrag += OnItemDrag;

            var menu = new ContextMenuStrip();
            menu.Items.Add("打开", null, (s, e) => { var en = SelectedEntry(); if (en != null) Shell.Open(en.Path); });
            menu.Items.Add("打开所在位置", null, (s, e) => { var en = SelectedEntry(); if (en != null) Shell.Reveal(en.Path); });
            menu.Opening += (s, e) => e.Cancel = SelectedEntry() == null;
            list.ContextMenuStrip = menu;

            Controls.Add(list);
            Controls.Add(tabs);

            debounce = new Timer { Interval = 300 };
            debounce.Tick += (s, e) => { debounce.Stop(); Rescan(); };

            foreach (var dir in DesktopDirs())
            {
                if (!Directory.Exists(dir)) continue;
                var w = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes,
                    SynchronizingObject = this,
                };
                FileSystemEventHandler kick = (s, e) => { debounce.Stop(); debounce.Start(); };
                w.Created += kick;
                w.Deleted += kick;
                w.Changed += kick;
                w.Renamed += (s, e) => { debounce.Stop(); debounce.Start(); };
                w.Error += (s, e) => { debounce.Stop(); debounce.Start(); };
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }

            floating.Changed += Refill;
            Rescan();
        }

        DesktopEntry SelectedEntry()
        {
            return list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as DesktopEntry : null;
        }

        public void Rescan()
        {
            entries = DesktopScanner.Scan(DesktopDirs());
            floating.Prune(entries);
            Refill();
        }

        public void Refill()
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var en in entries)
            {
                if (floating.IsFloating(en.Path)) continue;
                if (classifier.Classify(en.Path, en.IsDirectory) != tabs.Selected) continue;
                if (!images.Images.ContainsKey(en.Path))
                {
                    var icon = Shell.GetIcon(en.Path, false);
                    if (icon != null) images.Images.Add(en.Path, icon);
                }
                list.Items.Add(new ListViewItem(en.Name, en.Path) { Tag = en, ToolTipText = en.Path });
            }
            list.EndUpdate();
        }

        void OnItemDrag(object sender, ItemDragEventArgs e)
        {
            var en = ((ListViewItem)e.Item).Tag as DesktopEntry;
            if (en == null) return;
            bool cancelled = false;
            QueryContinueDragEventHandler onQuery = (s, a) => { if (a.EscapePressed) cancelled = true; };
            GiveFeedbackEventHandler onFeedback = (s, a) => { a.UseDefaultCursors = false; Cursor.Current = Cursors.Hand; };
            list.QueryContinueDrag += onQuery;
            list.GiveFeedback += onFeedback;
            // 只放自定义格式的数据，不带 FileDrop，避免拖进资源管理器时把文件移走
            list.DoDragDrop(new DataObject(DragFormat, en.Path), DragDropEffects.Move);
            list.QueryContinueDrag -= onQuery;
            list.GiveFeedback -= onFeedback;
            if (!cancelled) floating.TryDetach(en.Path, Cursor.Position);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                floating.Changed -= Refill;
                foreach (var w in watchers) w.Dispose();
                watchers.Clear();
                debounce.Dispose();
                images.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // 自绘 Tab 条：选中项文字为白色，下方画一条白色下划线
    class TabStrip : Control
    {
        readonly string[] items;
        public string Selected { get; private set; }
        public event Action SelectedChanged;

        public TabStrip(string[] items, string selected)
        {
            this.items = items;
            Selected = selected;
            Height = 28;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = PanelForm.Back;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int w = Width / items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                var r = new Rectangle(i * w, 0, w, Height);
                bool on = items[i] == Selected;
                TextRenderer.DrawText(e.Graphics, items[i], Font, r, on ? Color.White : Color.FromArgb(160, 160, 160),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (on) e.Graphics.FillRectangle(Brushes.White, r.X + w / 4, Height - 2, w / 2, 2);
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = e.X * items.Length / Math.Max(1, Width);
            if (i < 0 || i >= items.Length || items[i] == Selected) return;
            Selected = items[i];
            Invalidate();
            var h = SelectedChanged;
            if (h != null) h();
        }
    }
}
```

- [ ] **Step 3：修改 `src/TrayApp.cs`，加入文件面板和 FloatingManager**

新增字段：

```csharp
        FilePanel filePanel;
        FloatingManager floating;
```

把 `BuildUi` 和 `TeardownUi` 替换为：

```csharp
        void BuildUi()
        {
            floating = new FloatingManager(store, () => filePanel.Bounds);
            filePanel = new FilePanel(store, floating, DefaultBounds(0, 380, 520));
            filePanel.BoundsCommitted += () => { store.Config.FilePanel = filePanel.ToBounds(); store.Save(); };
            todoPanel = new TodoPanel(todos, store.Config.TodoPanel, DefaultBounds(1, 300, 360));
            todoPanel.BoundsCommitted += () => { store.Config.TodoPanel = todoPanel.ToBounds(); store.Save(); };
            floating.ShowAll();
            filePanel.Show();
            todoPanel.Show();
        }

        void TeardownUi()
        {
            if (floating != null) { floating.CloseAll(); floating = null; }
            if (filePanel != null) { filePanel.Dispose(); filePanel = null; }
            if (todoPanel != null) { todoPanel.Dispose(); todoPanel = null; }
        }
```

- [ ] **Step 4：编译**

Run：`cmd /c build.bat`
Expected：`Build OK`。

- [ ] **Step 5：手动验证**

1. 「桌面」面板默认显示「文档」Tab，列出桌面上的 xlsx、docx 等文件，带系统图标。
2. 切换各个 Tab，内容正确；快捷方式出现在「应用」里，名字不带 `.lnk`。
3. 双击能打开文件；右键 →「打开所在位置」能在资源管理器中选中该文件。
4. 在桌面目录新建一个 `test.txt`，约 0.3 秒后出现在「文档」里；删除后消失。
5. 重启程序后，选中的 Tab 被记住。

---

### Task 5：悬浮图标

**Files：**
- Create：`src/FloatingIcon.cs`
- Modify：`src/FloatingManager.cs`（用完整实现替换骨架）

**Interfaces：**
- Consumes：`ConfigStore.Config.Floating`（`List<FloatingEntry>`）、`Shell`、`DesktopPin`、`DesktopScanner.DisplayName`
- Produces：`FloatingManager`，对外的方法签名和 Task 4 的骨架完全一致。

- [ ] **Step 1：写 `src/FloatingIcon.cs`**

```csharp
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class FloatingIcon : Form
    {
        // 接近黑色的透明色键：文字抗锯齿产生的边缘会偏暗，看起来像阴影
        static readonly Color Key = Color.FromArgb(1, 1, 1);

        public readonly string FilePath;
        readonly Bitmap icon;
        readonly string label;
        bool pressed, dragging;
        Point downCursor, downLocation;

        public event Action<FloatingIcon> Moved;
        public event Action<FloatingIcon> RetractRequested;

        public FloatingIcon(string path, Point location)
        {
            FilePath = path;
            label = DesktopScanner.DisplayName(path, Directory.Exists(path));
            icon = Shell.GetIcon(path, true);

            FormBorderStyle = FormBorderStyle.None;
            ControlBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Key;
            TransparencyKey = Key;
            DoubleBuffered = true;
            Font = PanelForm.UiFont;
            Size = new Size(84, 92);
            Location = location;

            var menu = new ContextMenuStrip();
            menu.Items.Add("打开", null, (s, e) => Shell.Open(FilePath));
            menu.Items.Add("打开所在位置", null, (s, e) => Shell.Reveal(FilePath));
            menu.Items.Add("收回面板", null, (s, e) => Raise(RetractRequested));
            ContextMenuStrip = menu;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DesktopPin.Pin(this);
        }

        protected override void WndProc(ref Message m)
        {
            DesktopPin.KeepAtBottom(ref m);
            base.WndProc(ref m);
        }

        void Raise(Action<FloatingIcon> h)
        {
            if (h != null) h(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int iconBottom = 6;
            if (icon != null)
            {
                e.Graphics.DrawImage(icon, (Width - icon.Width) / 2, 6, icon.Width, icon.Height);
                iconBottom = 6 + icon.Height;
            }
            var textRect = new Rectangle(2, iconBottom + 4, Width - 4, Height - iconBottom - 6);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            var shadow = textRect;
            shadow.Offset(1, 1);
            TextRenderer.DrawText(e.Graphics, label, Font, shadow, Color.Black, flags);
            TextRenderer.DrawText(e.Graphics, label, Font, textRect, Color.White, flags);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            downCursor = Cursor.Position;
            downLocation = Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed) return;
            var p = Cursor.Position;
            int dx = p.X - downCursor.X, dy = p.Y - downCursor.Y;
            if (!dragging && Math.Abs(dx) < SystemInformation.DragSize.Width && Math.Abs(dy) < SystemInformation.DragSize.Height) return;
            dragging = true;
            Location = new Point(downLocation.X + dx, downLocation.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasDragging = dragging;
            pressed = dragging = false;
            if (wasDragging) Raise(Moved);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left) Shell.Open(FilePath);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && icon != null) icon.Dispose();
            base.Dispose(disposing);
        }
    }
}
```

- [ ] **Step 2：用完整实现替换 `src/FloatingManager.cs`**

```csharp
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeskOrganizer
{
    public class FloatingManager
    {
        readonly ConfigStore store;
        readonly Func<Rectangle> panelBounds;
        readonly Dictionary<string, FloatingIcon> windows = new Dictionary<string, FloatingIcon>(StringComparer.OrdinalIgnoreCase);

        public event Action Changed;

        public FloatingManager(ConfigStore store, Func<Rectangle> panelBounds)
        {
            this.store = store;
            this.panelBounds = panelBounds;
        }

        List<FloatingEntry> Entries { get { return store.Config.Floating; } }

        public bool IsFloating(string path)
        {
            return Entries.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        public void ShowAll()
        {
            foreach (var f in Entries.ToList()) Show(f);
        }

        void Show(FloatingEntry f)
        {
            var w = new FloatingIcon(f.Path, new Point(f.X, f.Y));
            w.Moved += OnMoved;
            w.RetractRequested += win => Retract(win.FilePath);
            windows[f.Path] = w;
            w.Show();
        }

        // 只有松手位置是桌面本身（Progman / WorkerW）时才生成悬浮图标
        static bool IsDesktopAt(Point screen)
        {
            var hwnd = Native.WindowFromPoint(new Native.POINT { X = screen.X, Y = screen.Y });
            var cls = Native.ClassOf(Native.GetAncestor(hwnd, Native.GA_ROOT));
            return cls == "Progman" || cls == "WorkerW";
        }

        public void TryDetach(string path, Point screen)
        {
            if (IsFloating(path) || !IsDesktopAt(screen)) return;
            var f = new FloatingEntry { Path = path, X = screen.X - 42, Y = screen.Y - 24 };
            Entries.Add(f);
            Show(f);
            Commit();
        }

        void OnMoved(FloatingIcon w)
        {
            if (panelBounds().Contains(Cursor.Position)) { Retract(w.FilePath); return; }
            var f = Entries.FirstOrDefault(x => string.Equals(x.Path, w.FilePath, StringComparison.OrdinalIgnoreCase));
            if (f == null) return;
            f.X = w.Left;
            f.Y = w.Top;
            store.Save();
        }

        void Retract(string path)
        {
            RemovePath(path);
            Commit();
        }

        void RemovePath(string path)
        {
            Entries.RemoveAll(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
            FloatingIcon w;
            if (!windows.TryGetValue(path, out w)) return;
            windows.Remove(path);
            // 这里可能正处于该窗口自己的鼠标或菜单事件中，所以延后关闭
            w.BeginInvoke(new Action(w.Close));
        }

        // 文件已不在桌面上的悬浮图标，直接移除
        public void Prune(List<DesktopEntry> existing)
        {
            var set = new HashSet<string>(existing.Select(e => e.Path), StringComparer.OrdinalIgnoreCase);
            var gone = Entries.Where(f => !set.Contains(f.Path)).Select(f => f.Path).ToList();
            if (gone.Count == 0) return;
            foreach (var p in gone) RemovePath(p);
            store.Save();
        }

        public void CloseAll()
        {
            foreach (var w in windows.Values.ToList()) w.Close();
            windows.Clear();
        }

        void Commit()
        {
            store.Save();
            var h = Changed;
            if (h != null) h();
        }
    }
}
```

- [ ] **Step 3：编译**

Run：`cmd /c build.bat`
Expected：`Build OK`。

- [ ] **Step 4：手动验证**

1. 从「桌面」面板拖一个文件到桌面空白处松开：该位置出现悬浮图标（大图标 + 白字），面板里不再显示这个文件。
2. 拖到其他应用窗口上松开：不生成悬浮图标。拖动过程中按 Esc：取消。
3. 双击悬浮图标能打开文件；按住可以拖动位置。
4. 把悬浮图标拖回「桌面」面板上松开：图标消失，文件回到面板列表。右键 →「收回面板」效果相同。
5. 重启程序后，悬浮图标还在原来的位置。
6. 在资源管理器里删除该文件：悬浮图标自动消失。

---

### Task 6：整体验收

**Files：** 没有新增文件。只在发现问题时修改对应文件。

- [ ] **Step 1：跑全部测试并编译**

Run：`cmd /c build.bat test && cmd /c build.bat`
Expected：`0 failed`，`Build OK`。

- [ ] **Step 2：开机自启**

托盘 → 勾选「开机自启」。然后检查注册表：

```powershell
Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run | Select-Object DeskOrganizer
```

Expected：值是带引号的 `bin\DeskOrganizer.exe` 完整路径。取消勾选后该值消失。

- [ ] **Step 3：资源管理器重启**

```powershell
Stop-Process -Name explorer -Force; Start-Process explorer
```

Expected：几秒内两个面板和悬浮图标重新出现，系统桌面图标保持隐藏，程序没有崩溃。

- [ ] **Step 4：资源占用**

```powershell
Get-Process DeskOrganizer | Select-Object WorkingSet64, CPU
```

Expected：WorkingSet 小于约 40 MB；空闲时 CPU 时间不增长。

- [ ] **Step 5：异常退出的恢复**

用 `Stop-Process -Name DeskOrganizer -Force` 强制结束程序，桌面图标会保持隐藏，这是预期行为。再次启动然后正常退出：桌面图标恢复为第一次启动前的状态。
