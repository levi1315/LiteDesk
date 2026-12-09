using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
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
        FilePanel filePanel;
        FloatingManager floating;
        TodoPanel todoPanel;
        bool shutDown;
        readonly EventWaitHandle exitEvent;
        readonly RegisteredWaitHandle exitWait;
        readonly SynchronizationContext syncContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        bool userShowsIcons;
        System.Windows.Forms.Timer restartTimer;
        // 资源管理器随时可能切到 WorkerW 分离模式，定期检查以免桌面变黑
        readonly System.Windows.Forms.Timer hostTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly DesktopRightClick rightClick = new DesktopRightClick();

        public TrayApp()
        {
            store = new ConfigStore(Path.Combine(ConfigStore.DataDir, "config.json"));
            todos = new TodoStore(Path.Combine(ConfigStore.DataDir, "todos.json"), TodoStore.Now);

            Theme.Set(Theme.FromHex(store.Config.BackColor, Theme.DefaultBack),
                store.Config.Opacity > 0 ? store.Config.Opacity : Theme.DefaultOpacity);
            if (store.Config.FontSize > 0) Theme.SetFontSize((float)store.Config.FontSize);
            HideDesktopIcons();
            BuildUi();

            iconsItem = new ToolStripMenuItem("显示桌面图标", null, (s, e) =>
            {
                userShowsIcons = !DesktopIcons.AreVisible();
                DesktopIcons.SetVisible(userShowsIcons);
            });
            autoItem = new ToolStripMenuItem("开机自启", null, (s, e) => AutoStart.Set(!AutoStart.IsEnabled()));
            var menu = MenuStyle.NewMenu();
            menu.Items.Add(iconsItem);
            menu.Items.Add(BuildAppearanceMenu());
            menu.Items.Add(autoItem);
            menu.Items.Add(new ToolStripSeparator());
            // ExitThread 不一定会触发 ApplicationExit，所以先显式调用 Shutdown
            menu.Items.Add("退出", null, (s, e) => { Shutdown(); ExitThread(); });
            MenuStyle.Polish(menu);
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

            // 收到 --exit 通知时，回到界面线程正常退出
            exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEventName);
            exitWait = ThreadPool.RegisterWaitForSingleObject(exitEvent, (state, timedOut) =>
            {
                try { syncContext.Post(_ => { Shutdown(); ExitThread(); }, null); } catch (Exception) { }
            }, null, Timeout.Infinite, true);
            Application.ApplicationExit += (s, e) => Shutdown();

            hostTimer.Tick += (s, e) => DesktopIcons.SyncHost();
            hostTimer.Start();
        }

        static Rectangle DefaultBounds(int indexFromRight, int width, int height)
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            int right = wa.Right - 12 - indexFromRight * (380 + 12);
            return new Rectangle(right - width, wa.Top + 12, width, height);
        }

        void BuildUi()
        {
            floating = new FloatingManager(store, () => filePanel.Bounds);
            filePanel = new FilePanel(store, floating, DefaultBounds(0, 380, 520));
            filePanel.BoundsCommitted += () => { store.Config.FilePanel = filePanel.ToBounds(); store.Save(); };
            filePanel.TitleMenu = BuildAppearanceContextMenu();
            filePanel.CollapsedChanged += () => { store.Config.FilePanelCollapsed = filePanel.Collapsed; store.Save(); };
            todoPanel = new TodoPanel(todos, store.Config.TodoPanel, DefaultBounds(1, 300, 360), store.Config.TodoPanelCollapsed);
            todoPanel.BoundsCommitted += () => { store.Config.TodoPanel = todoPanel.ToBounds(); store.Save(); };
            todoPanel.CollapsedChanged += () => { store.Config.TodoPanelCollapsed = todoPanel.Collapsed; store.Save(); };
            floating.ShowAll();
            filePanel.Show();
            todoPanel.Show();
        }

        // 外观：背景色（系统颜色对话框）+ 透明度档位 + 字体大小 + 恢复默认
        ToolStripMenuItem BuildAppearanceMenu()
        {
            var root = new ToolStripMenuItem("外观");
            var colorRoot = new ToolStripMenuItem("背景色");
            foreach (var preset in Theme.Presets)
            {
                var color = preset.Value;
                colorRoot.DropDownItems.Add(new ToolStripMenuItem(preset.Key, Swatch(color), (s, e) => ApplyAppearance(color, Theme.Opacity)) { Tag = color });
            }
            colorRoot.DropDownItems.Add(new ToolStripSeparator());
            colorRoot.DropDownItems.Add("自定义…", null, (s, e) =>
            {
                using (var dlg = new ColorDialog { Color = Theme.Back, FullOpen = true })
                    if (dlg.ShowDialog() == DialogResult.OK) ApplyAppearance(dlg.Color, Theme.Opacity);
            });
            colorRoot.DropDownOpening += (s, e) =>
            {
                foreach (var item in colorRoot.DropDownItems.OfType<ToolStripMenuItem>())
                    item.Checked = item.Tag is Color && ((Color)item.Tag).ToArgb() == Theme.Back.ToArgb();
            };
            root.DropDownItems.Add(colorRoot);
            var opacityRoot = new ToolStripMenuItem("透明度");
            foreach (var percent in new[] { 100, 90, 80, 70, 60, 50, 40 })
            {
                double value = percent / 100.0;
                var item = new ToolStripMenuItem(percent == 100 ? "不透明" : percent + "%", null, (s, e) => ApplyAppearance(Theme.Back, value)) { Tag = value };
                opacityRoot.DropDownItems.Add(item);
            }
            opacityRoot.DropDownOpening += (s, e) =>
            {
                foreach (ToolStripMenuItem item in opacityRoot.DropDownItems)
                    item.Checked = Math.Abs((double)item.Tag - Theme.Opacity) < 0.05;
            };
            root.DropDownItems.Add(opacityRoot);
            var fontRoot = new ToolStripMenuItem("字体大小");
            foreach (var preset in Theme.FontSizes)
            {
                float size = preset.Value;
                fontRoot.DropDownItems.Add(new ToolStripMenuItem(preset.Key, null, (s, e) => ApplyFontSize(size)) { Tag = size });
            }
            fontRoot.DropDownOpening += (s, e) =>
            {
                foreach (ToolStripMenuItem item in fontRoot.DropDownItems)
                    item.Checked = Math.Abs((float)item.Tag - Theme.FontSize) < 0.01f;
            };
            root.DropDownItems.Add(fontRoot);
            root.DropDownItems.Add(new ToolStripSeparator());
            root.DropDownItems.Add("恢复默认", null, (s, e) =>
            {
                ApplyAppearance(Theme.DefaultBack, Theme.DefaultOpacity);
                ApplyFontSize(Theme.DefaultFontSize);
            });
            return root;
        }

        static Bitmap Swatch(Color c)
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                using (var b = new SolidBrush(c)) g.FillRectangle(b, 1, 1, 14, 14);
                using (var pen = new Pen(Color.FromArgb(120, 120, 120))) g.DrawRectangle(pen, 1, 1, 13, 13);
            }
            return bmp;
        }

        // 面板标题栏"调节"按钮弹出的菜单：直接展开外观的各项
        ContextMenuStrip BuildAppearanceContextMenu()
        {
            var root = BuildAppearanceMenu();
            var menu = MenuStyle.NewMenu();
            var items = new ToolStripItem[root.DropDownItems.Count];
            root.DropDownItems.CopyTo(items, 0);
            menu.Items.AddRange(items);
            root.Dispose();

            // 排序只对桌面面板有意义，所以只放在面板的"调节"菜单里
            var sortRoot = new ToolStripMenuItem("排序");
            var byNewest = new ToolStripMenuItem("最新修改在前", null, (s, e) => filePanel.SetSortMode(SortMode.Newest));
            var byName = new ToolStripMenuItem("按名称", null, (s, e) => filePanel.SetSortMode(SortMode.Name));
            sortRoot.DropDownItems.Add(byNewest);
            sortRoot.DropDownItems.Add(byName);
            sortRoot.DropDownOpening += (s, e) =>
            {
                byNewest.Checked = filePanel.SortMode == SortMode.Newest;
                byName.Checked = filePanel.SortMode == SortMode.Name;
            };
            menu.Items.Insert(0, new ToolStripSeparator());
            menu.Items.Insert(0, sortRoot);
            MenuStyle.Polish(menu);
            return menu;
        }

        void ApplyAppearance(Color back, double opacity)
        {
            Theme.Set(back, opacity);
            store.Config.BackColor = Theme.ToHex(Theme.Back);
            store.Config.Opacity = Theme.Opacity;
            store.Save();
        }

        void ApplyFontSize(float size)
        {
            Theme.SetFontSize(size);
            store.Config.FontSize = Theme.FontSize;
            store.Save();
        }

        void TeardownUi()
        {
            if (floating != null) { floating.CloseAll(); floating = null; }
            if (filePanel != null) { filePanel.Dispose(); filePanel = null; }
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
            // 延后重建，等新的 DefView 创建出来
            if (shutDown) return;
            if (restartTimer != null) { restartTimer.Stop(); restartTimer.Dispose(); }
            restartTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            restartTimer.Tick += (s, e) =>
            {
                restartTimer.Stop();
                restartTimer.Dispose();
                restartTimer = null;
                if (shutDown) return;
                TeardownUi();
                DesktopIcons.SetVisible(userShowsIcons);
                BuildUi();
            };
            restartTimer.Start();
        }

        void Shutdown()
        {
            if (shutDown) return;
            shutDown = true;
            if (restartTimer != null) { restartTimer.Stop(); restartTimer.Dispose(); restartTimer = null; }
            hostTimer.Dispose();
            rightClick.Dispose();
            TeardownUi();
            RestoreDesktopIcons();
            DesktopIcons.ReleaseHost();
            tray.Visible = false;
            tray.Dispose();
            exitWait.Unregister(null);
            exitEvent.Dispose();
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
