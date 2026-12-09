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
        readonly FileListView list;
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        readonly Timer debounce;
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        List<DesktopEntry> entries = new List<DesktopEntry>();
        DateTime expectNewUntil = DateTime.MinValue;
        string pendingRename;    // 新建出来、等下次刷新后进入改名的路径
        string pendingSelect;    // 改名后等下次刷新后选中的新路径

        public static string[] DesktopDirs()
        {
            return new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            };
        }

        public FilePanel(ConfigStore store, FloatingManager floating, Rectangle fallback)
            : base("桌面", store.Config.FilePanel, fallback, store.Config.FilePanelCollapsed)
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

            list = new FileListView(IconOf) { Dock = DockStyle.Fill };
            list.Activated += sel => { foreach (var en in sel) Shell.Open(en.Path); };
            list.DragStarted += OnItemDrag;
            list.DeleteRequested += sel => Shell.Recycle(this, sel.ConvertAll(en => en.Path));
            list.MenuRequested += (sel, at) =>
            {
                var first = sel[0];
                var reveal = new ShellMenu.Extra("打开所在位置", () => Shell.Reveal(first.Path)) { Enabled = !DesktopScanner.IsVirtual(first.Path) };
                ShellMenu.Show(list, sel.ConvertAll(en => en.Path), at, list.BeginRename, reveal);
            };
            list.BackgroundMenuRequested += at =>
            {
                // 用户桌面空白处的原生菜单；之后短时间内新出现的文件自动进入改名
                if (ShellMenu.ShowBackground(list, DesktopDirs()[0], at)) expectNewUntil = DateTime.Now.AddSeconds(10);
            };
            list.RenameCommitted += RenameEntry;

            Controls.Add(list);
            Controls.Add(tabs);
            ApplyTheme();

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
                w.Created += (s, e) => { if (IsFreshNew(e.FullPath)) pendingRename = e.FullPath; kick(s, e); };
                w.Deleted += kick;
                w.Changed += kick;
                w.Renamed += (s, e) => { debounce.Stop(); debounce.Start(); };
                w.Error += (s, e) => { debounce.Stop(); debounce.Start(); };
                watchers.Add(w);
            }

            floating.Changed += Refill;
            Rescan();
        }

        // 句柄创建后再开始监听，避免事件早于 SynchronizingObject 的句柄到达
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            foreach (var w in watchers) w.EnableRaisingEvents = true;
        }

        protected override void ApplyTheme()
        {
            list.BackColor = Theme.Back;
            tabs.BackColor = Theme.Back;
            tabs.Height = 28 + Theme.ExtraHeight;
            tabs.Invalidate();
        }

        Image IconOf(DesktopEntry en)
        {
            Bitmap icon;
            if (!icons.TryGetValue(en.Path, out icon))
            {
                icon = Shell.GetIcon(en.Path, false);
                icons[en.Path] = icon;
            }
            return icon;
        }

        public void Rescan()
        {
            entries = DesktopScanner.Scan(DesktopDirs());
            DesktopScanner.Sort(entries, store.Config.SortMode);
            entries.InsertRange(0, ShellDesktopItems.Visible());
            floating.Prune(entries);
            Refill();
            FocusPending();
        }

        // Windows 新建出来的文件默认叫"新建 XXX"；或者刚在面板空白处菜单里执行过命令
        bool IsFreshNew(string path)
        {
            var name = Path.GetFileName(path);
            return name.StartsWith("新建", StringComparison.Ordinal) || DateTime.Now < expectNewUntil;
        }

        // 刷新后：新建的文件切到对应 Tab、选中并进入改名；改名后的文件重新选中
        void FocusPending()
        {
            var path = pendingRename ?? pendingSelect;
            if (path == null) return;
            bool rename = pendingRename != null;
            var en = entries.Find(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
            if (en == null) return;
            pendingRename = pendingSelect = null;
            if (floating.IsFloating(en.Path)) return;
            if (Collapsed) ToggleCollapsed();
            var cat = classifier.Classify(en);
            if (tabs.Selected != cat) tabs.Select(cat);
            if (rename) Native.ForceForeground(Handle);
            list.SelectPath(en.Path, rename);
        }

        void RenameEntry(string oldPath, string newName)
        {
            if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show("文件名不能包含下列字符：\\ / : * ? \" < > |", "重命名");
                return;
            }
            var target = Path.Combine(Path.GetDirectoryName(oldPath), newName);
            try
            {
                if (Directory.Exists(oldPath)) Directory.Move(oldPath, target);
                else File.Move(oldPath, target);
                pendingSelect = target;
            }
            catch (Exception ex) { MessageBox.Show("重命名失败：" + ex.Message, "重命名"); }
        }

        public string SortMode { get { return store.Config.SortMode; } }

        public void SetSortMode(string mode)
        {
            store.Config.SortMode = mode;
            store.Save();
            Rescan();
        }

        public void Refill()
        {
            var shown = new List<DesktopEntry>();
            foreach (var en in entries)
            {
                if (floating.IsFloating(en.Path)) continue;
                if (classifier.Classify(en) != tabs.Selected) continue;
                shown.Add(en);
            }
            list.SetItems(shown);
        }

        void OnItemDrag(List<DesktopEntry> sel)
        {
            bool detach = false;
            // 松手在桌面上：取消系统的放下（否则资源管理器会在桌面复制出一个副本），改为生成悬浮图标
            QueryContinueDragEventHandler onQuery = (s, a) =>
            {
                if (a.EscapePressed) { a.Action = DragAction.Cancel; return; }
                if ((a.KeyState & 1) == 0 && FloatingManager.IsDesktopAt(Cursor.Position))
                {
                    detach = true;
                    a.Action = DragAction.Cancel;
                }
            };
            GiveFeedbackEventHandler onFeedback = (s, a) =>
            {
                if (!FloatingManager.IsDesktopAt(Cursor.Position)) return;
                a.UseDefaultCursors = false;
                Cursor.Current = Cursors.Hand;
            };
            list.QueryContinueDrag += onQuery;
            list.GiveFeedback += onFeedback;
            // 带上 FileDrop，可以拖进聊天窗口、资源管理器等其他程序；只允许复制/链接，不会把桌面上的文件移走
            var data = new DataObject(DragFormat, sel[0].Path);
            var files = new System.Collections.Specialized.StringCollection();
            foreach (var en in sel) if (!DesktopScanner.IsVirtual(en.Path)) files.Add(en.Path);
            if (files.Count > 0) data.SetFileDropList(files);
            list.DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Link);
            list.QueryContinueDrag -= onQuery;
            list.GiveFeedback -= onFeedback;
            if (detach) floating.TryDetach(sel.ConvertAll(en => en.Path), Cursor.Position);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                floating.Changed -= Refill;
                foreach (var w in watchers) w.Dispose();
                watchers.Clear();
                debounce.Dispose();
                foreach (var icon in icons.Values) if (icon != null) icon.Dispose();
                icons.Clear();
            }
            base.Dispose(disposing);
        }
    }

    // 文件列表：图标 + 名称。支持 Ctrl/Shift 多选、从文件名右侧空白处拖动框选、
    // 按住文件名拖出、Delete 删除、Ctrl+A 全选、Enter 打开
    class FileListView : ScrollList
    {
        const int IconLeft = 6;
        const int TextLeft = 28;
        readonly Func<DesktopEntry, Image> iconOf;
        List<DesktopEntry> items = new List<DesktopEntry>();
        readonly HashSet<string> selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int anchor = -1;
        int pendingSingle = -1;        // 在已选中的多项上按下：松开且没拖动时才改为单选
        bool banding;
        HashSet<string> bandBase;      // 框选开始时已有的选择（按住 Ctrl 时保留）
        int bandAnchor;

        public event Action<List<DesktopEntry>> Activated;
        public event Action<List<DesktopEntry>> DragStarted;
        public event Action<List<DesktopEntry>> DeleteRequested;
        public event Action<List<DesktopEntry>, Point> MenuRequested;
        public event Action<Point> BackgroundMenuRequested;
        public event Action<string, string> RenameCommitted;   // 原路径, 新文件名

        TextBox editor;
        string editingPath;

        public FileListView(Func<DesktopEntry, Image> iconOf) : base(24)
        {
            this.iconOf = iconOf;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
        }

        protected override int Count { get { return items.Count; } }

        public List<DesktopEntry> SelectedEntries
        {
            get { return items.FindAll(en => selected.Contains(en.Path)); }
        }

        // 刷新数据时保留仍然存在的选中项
        public void SetItems(List<DesktopEntry> newItems)
        {
            items = newItems;
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var en in items) if (selected.Contains(en.Path)) keep.Add(en.Path);
            selected.Clear();
            selected.UnionWith(keep);
            if (anchor >= items.Count) anchor = -1;
            RefreshRows();
            if (editor != null)
            {
                int i = items.FindIndex(en => string.Equals(en.Path, editingPath, StringComparison.OrdinalIgnoreCase));
                if (i < 0) EndRename(false);
                else PlaceEditor(i);
            }
        }

        // 选中指定路径（可选地进入改名），找不到返回 false
        public bool SelectPath(string path, bool rename)
        {
            int i = items.FindIndex(en => string.Equals(en.Path, path, StringComparison.OrdinalIgnoreCase));
            if (i < 0) return false;
            SelectOnly(i);
            EnsureVisible(i);
            if (rename) BeginRename(i);
            return true;
        }

        public void BeginRename(string path)
        {
            SelectPath(path, true);
        }

        // 行内改名：快捷方式只编辑显示名（不含 .lnk），普通文件默认只选中扩展名之前的部分
        void BeginRename(int index)
        {
            var en = items[index];
            if (DesktopScanner.IsVirtual(en.Path)) return;
            EndRename(false);
            editingPath = en.Path;
            bool isLnk = !en.IsDirectory && en.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
            var text = isLnk ? en.Name : System.IO.Path.GetFileName(en.Path);
            editor = new TextBox
            {
                Text = text,
                Font = Font,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.InputBack,
                ForeColor = Theme.Fore,
            };
            editor.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; EndRename(true); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndRename(false); }
            };
            editor.LostFocus += (s, e) => EndRename(true);
            PlaceEditor(index);
            Controls.Add(editor);
            editor.Focus();
            int dot = en.IsDirectory || isLnk ? -1 : text.LastIndexOf('.');
            editor.Select(0, dot > 0 ? dot : text.Length);
        }

        void PlaceEditor(int index)
        {
            var r = TextRect(RowRect(index));
            editor.SetBounds(r.X - 3, r.Y + 1, Math.Max(60, r.Width), r.Height - 2);
        }

        void EndRename(bool commit)
        {
            if (editor == null) return;
            var ed = editor;
            var path = editingPath;
            editor = null;
            editingPath = null;
            var text = ed.Text.Trim();
            Controls.Remove(ed);
            ed.Dispose();
            if (!commit || text.Length == 0) return;
            bool isLnk = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && !System.IO.Directory.Exists(path);
            if (isLnk) text += ".lnk";
            if (text == System.IO.Path.GetFileName(path)) return;
            var h = RenameCommitted;
            if (h != null) h(path, text);
        }

        protected override void OnScrolled()
        {
            EndRename(true);
        }

        bool IsSelected(int index) { return index >= 0 && index < items.Count && selected.Contains(items[index].Path); }

        void SelectOnly(int index)
        {
            selected.Clear();
            if (index >= 0) selected.Add(items[index].Path);
            anchor = index;
            Invalidate();
        }

        void SelectRange(int from, int to, bool keepExisting)
        {
            if (!keepExisting) selected.Clear();
            for (int k = Math.Min(from, to); k <= Math.Max(from, to); k++) selected.Add(items[k].Path);
            Invalidate();
        }

        static Rectangle TextRect(Rectangle row)
        {
            return new Rectangle(row.X + TextLeft, row.Y, row.Width - TextLeft - 4, row.Height);
        }

        // 按在图标或文件名文字上（而不是右侧空白处）
        bool OnNameArea(int index, Point p)
        {
            var row = RowRect(index);
            int textWidth = TextRenderer.MeasureText(items[index].Name, Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
            return p.X < row.X + TextLeft + Math.Min(textWidth, TextRect(row).Width) + 4;
        }

        protected override void PaintRow(Graphics g, int index, Rectangle row, bool hovered)
        {
            bool sel = IsSelected(index);
            if (sel || hovered)
            {
                var r = new Rectangle(row.X + 2, row.Y + 1, row.Width - 4, row.Height - 2);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var path = Rounded(r, 4))
                using (var b = new SolidBrush(Color.FromArgb(sel ? 50 : 22, Theme.Fore)))
                    g.FillPath(b, path);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            }
            var en = items[index];
            var icon = iconOf(en);
            if (icon != null)
            {
                var size = SystemInformation.SmallIconSize;
                g.DrawImage(icon, row.X + IconLeft, row.Y + (row.Height - size.Height) / 2, size.Width, size.Height);
            }
            TextRenderer.DrawText(g, en.Name, Font, TextRect(row), Theme.Fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override string FullTextIfTruncated(int index, Rectangle row)
        {
            var name = items[index].Name;
            return IsTruncated(name, Font, TextRect(row).Width) ? name : null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            pendingSingle = -1;
            if (!InBar(e.Location))
            {
                int i = IndexAt(e.Location);
                bool ctrl = (ModifierKeys & Keys.Control) != 0;
                bool shift = (ModifierKeys & Keys.Shift) != 0;
                if (e.Button == MouseButtons.Right)
                {
                    // 右键在未选中项上：改为只选它；在已选中项上：保持多选
                    if (i >= 0 && !IsSelected(i)) SelectOnly(i);
                }
                else if (e.Button == MouseButtons.Left)
                {
                    if (i < 0) { if (!ctrl) SelectOnly(-1); }
                    else if (shift && anchor >= 0) SelectRange(anchor, i, ctrl);
                    else if (ctrl)
                    {
                        if (!selected.Remove(items[i].Path)) selected.Add(items[i].Path);
                        anchor = i;
                        Invalidate();
                    }
                    else if (IsSelected(i) && selected.Count > 1) pendingSingle = i;
                    else SelectOnly(i);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (banding)
            {
                if (e.Y < 0) ScrollBy(-RowHeight);
                else if (e.Y > ClientSize.Height) ScrollBy(RowHeight);
                selected.Clear();
                selected.UnionWith(bandBase);
                SelectRange(bandAnchor, RowAtY(e.Y), true);
                return;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (pendingSingle >= 0 && e.Button == MouseButtons.Left) SelectOnly(pendingSingle);
            pendingSingle = -1;
            banding = false;
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && !InBar(e.Location))
            {
                if (IndexAt(e.Location) < 0)
                {
                    SelectOnly(-1);
                    var bg = BackgroundMenuRequested;
                    if (bg != null) bg(PointToScreen(e.Location));
                }
                else if (selected.Count > 0)
                {
                    var h = MenuRequested;
                    if (h != null) h(SelectedEntries, PointToScreen(e.Location));
                }
            }
        }

        protected override void OnRowDoubleClick(int index)
        {
            SelectOnly(index);
            Raise(Activated);
        }

        protected override void OnRowDrag(int index)
        {
            pendingSingle = -1;
            if (OnNameArea(index, PressPoint))
            {
                if (!IsSelected(index)) SelectOnly(index);
                Raise(DragStarted);
            }
            else
            {
                // 从空白处拖动：框选
                banding = true;
                bool ctrl = (ModifierKeys & Keys.Control) != 0;
                bandBase = ctrl ? new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bandAnchor = index;
                anchor = index;
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Delete || keyData == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Delete && selected.Count > 0) { Raise(DeleteRequested); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && selected.Count > 0) { Raise(Activated); e.Handled = true; }
            else if (e.KeyCode == Keys.F2 && selected.Count > 0)
            {
                int i = items.FindIndex(en => selected.Contains(en.Path));
                if (i >= 0) { EnsureVisible(i); BeginRename(i); }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.A && e.Control && items.Count > 0) { SelectRange(0, items.Count - 1, false); anchor = 0; e.Handled = true; }
        }

        void Raise(Action<List<DesktopEntry>> h)
        {
            var list = SelectedEntries;
            if (h != null && list.Count > 0) h(list);
        }
    }

    // 自绘 Tab 条：选中项文字加强显示，下方画一条下划线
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
            BackColor = Theme.Back;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int w = Width / items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                var r = new Rectangle(i * w, 0, w, Height);
                bool on = items[i] == Selected;
                TextRenderer.DrawText(e.Graphics, items[i], Font, r, on ? Theme.Strong : Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (on) using (var b = new SolidBrush(Theme.Strong)) e.Graphics.FillRectangle(b, r.X + w / 4, Height - 2, w / 2, 2);
            }
        }

        // 按下即切换（常见 Tab 控件的做法），不依赖 WinForms 的单击判定
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int i = e.X * items.Length / Math.Max(1, Width);
            if (i >= 0 && i < items.Length) Select(items[i]);
        }

        public void Select(string item)
        {
            if (item == Selected || Array.IndexOf(items, item) < 0) return;
            Selected = item;
            Invalidate();
            var h = SelectedChanged;
            if (h != null) h();
        }
    }
}
