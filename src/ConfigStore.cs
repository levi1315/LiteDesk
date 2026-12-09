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
        public bool FilePanelCollapsed { get; set; }
        public bool TodoPanelCollapsed { get; set; }
        // 面板背景色 "#RRGGBB"，为空表示默认
        public string BackColor { get; set; }
        // 面板不透明度 0.2~1.0，0 表示默认
        public double Opacity { get; set; }
        // 面板内容字号（磅），0 表示默认
        public double FontSize { get; set; }
        // 文件排序：SortMode.Newest / SortMode.Name
        public string SortMode { get; set; }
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
            if (Config.SortMode != DeskOrganizer.SortMode.Name) Config.SortMode = DeskOrganizer.SortMode.Newest;
        }

        public void Save()
        {
            try { JsonFile.Save(path, Config); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
