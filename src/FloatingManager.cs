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
            if (windows.ContainsKey(f.Path)) return;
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

        // 多个文件一起拖出时，从松手位置开始按每行 4 个排成网格
        public void TryDetach(IList<string> paths, Point screen)
        {
            if (!IsDesktopAt(screen)) return;
            const int perRow = 4, cellW = 90, cellH = 100;
            int n = 0;
            foreach (var path in paths)
            {
                if (IsFloating(path)) continue;
                var f = new FloatingEntry
                {
                    Path = path,
                    X = screen.X - 42 + (n % perRow) * cellW,
                    Y = screen.Y - 24 + (n / perRow) * cellH,
                };
                Entries.Add(f);
                Show(f);
                n++;
            }
            if (n > 0) Commit();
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
            if (w.IsDisposed) return;
            if (w.IsHandleCreated) w.BeginInvoke(new Action(w.Close));
            else w.Dispose();
        }

        // 文件已不在桌面上的悬浮图标，直接移除
        public void Prune(List<DesktopEntry> existing)
        {
            if (existing.Count == 0) return; // 桌面暂时读不到（如刚登录）时不清空布局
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
