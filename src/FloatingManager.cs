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
            // 旧版本保存的位置没有对齐网格，这里统一吸附一次
            var cell = FreeCell(DesktopMetrics.NearestCell(new Point(f.X, f.Y)), f.Path);
            if (cell.X != f.X || cell.Y != f.Y) { f.X = cell.X; f.Y = cell.Y; store.Save(); }
            var w = new FloatingIcon(f.Path, new Point(f.X, f.Y));
            w.Moved += OnMoved;
            w.RetractRequested += win => Retract(win.FilePath);
            windows[f.Path] = w;
            w.Show();
        }

        // 只有松手位置是桌面本身（Progman / WorkerW）时才生成悬浮图标
        public static bool IsDesktopAt(Point screen)
        {
            var hwnd = Native.WindowFromPoint(new Native.POINT { X = screen.X, Y = screen.Y });
            var cls = Native.ClassOf(Native.GetAncestor(hwnd, Native.GA_ROOT));
            return cls == "Progman" || cls == "WorkerW";
        }

        // 找一个没被其他悬浮图标占用的网格：先往下找，到底了换到右边一列的顶部（和系统桌面排列方式一致）
        Point FreeCell(Point cell, string self)
        {
            var s = DesktopMetrics.Spacing;
            var area = Screen.FromPoint(cell).WorkingArea;
            var c = cell;
            for (int guard = 0; guard < 2000; guard++)
            {
                var at = c;
                bool taken = Entries.Any(f => !string.Equals(f.Path, self, StringComparison.OrdinalIgnoreCase) && f.X == at.X && f.Y == at.Y);
                if (!taken) return c;
                c.Y += s.Height;
                if (c.Y + s.Height > area.Bottom) { c.Y = DesktopMetrics.CellAt(area.Location).Y; c.X += s.Width; }
            }
            return cell;
        }

        // 松手位置所在的网格开始放；多个文件依次往下排
        public void TryDetach(IList<string> paths, Point screen)
        {
            if (!IsDesktopAt(screen)) return;
            var start = DesktopMetrics.CellAt(screen);
            int n = 0;
            foreach (var path in paths)
            {
                if (IsFloating(path)) continue;
                var cell = FreeCell(start, path);
                var f = new FloatingEntry { Path = path, X = cell.X, Y = cell.Y };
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
            var cell = FreeCell(DesktopMetrics.NearestCell(w.Location), f.Path);
            f.X = cell.X;
            f.Y = cell.Y;
            w.Location = cell;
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
