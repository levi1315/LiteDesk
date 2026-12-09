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
        readonly Panel inputBox;

        public TodoPanel(TodoStore store, PanelBounds saved, Rectangle fallback, bool startCollapsed)
            : base("待办", saved, fallback, startCollapsed)
        {
            this.store = store;

            list = new TodoListView { Dock = DockStyle.Fill };
            list.ToggleRequested += id => store.Toggle(id);
            list.RemoveRequested += id => store.Remove(id);

            input = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
            };
            input.KeyDown += OnInputKeyDown;
            input.HandleCreated += (s, e) => Native.SendMessage(input.Handle, Native.EM_SETCUEBANNER, new IntPtr(1), "添加待办，回车保存");

            inputBox = new Panel { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8, 7, 8, 5) };
            inputBox.Controls.Add(input);

            Controls.Add(list);
            Controls.Add(inputBox);
            ApplyTheme();

            store.Changed += Reload;
            Reload();
        }

        protected override void ApplyTheme()
        {
            list.BackColor = Theme.Back;
            inputBox.BackColor = Theme.InputBack;
            inputBox.Height = 30 + Theme.ExtraHeight;
            input.BackColor = Theme.InputBack;
            input.ForeColor = Theme.Fore;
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

    // 待办列表：勾选框 + 文本；悬停行右侧显示 ×
    class TodoListView : ScrollList
    {
        const int CloseWidth = 24;
        const int TextLeft = 26;
        List<TodoItem> items = new List<TodoItem>();
        Font regularFont, doneFont;

        public event Action<string> ToggleRequested;
        public event Action<string> RemoveRequested;

        public TodoListView() : base(28)
        {
            // 快速连续点击（勾选、删除多条）不能被合并成双击
            SetStyle(ControlStyles.StandardDoubleClick, false);
        }

        protected override int Count { get { return items.Count; } }

        public void SetItems(List<TodoItem> newItems)
        {
            items = newItems;
            RefreshRows();
        }

        Font FontFor(TodoItem item)
        {
            if (regularFont == null) regularFont = new Font(Font, FontStyle.Regular);
            if (doneFont == null) doneFont = new Font(Font, FontStyle.Strikeout);
            return item.Done ? doneFont : regularFont;
        }

        static Rectangle TextRect(Rectangle row)
        {
            return new Rectangle(row.X + TextLeft, row.Y, row.Width - TextLeft - CloseWidth, row.Height);
        }

        protected override void PaintRow(Graphics g, int index, Rectangle row, bool hovered)
        {
            var item = items[index];
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var box = new Rectangle(row.X + 6, row.Y + (row.Height - 14) / 2, 14, 14);
            using (var pen = new Pen(Theme.Muted, 1.4f)) g.DrawEllipse(pen, box);
            if (item.Done)
            {
                using (var pen = new Pen(Color.FromArgb(120, 200, 140), 2f))
                    g.DrawLines(pen, new[] { new Point(box.X + 3, box.Y + 7), new Point(box.X + 6, box.Y + 10), new Point(box.X + 11, box.Y + 4) });
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;

            TextRenderer.DrawText(g, item.Text, FontFor(item), TextRect(row), item.Done ? Theme.Muted : Theme.Fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (hovered)
            {
                TextRenderer.DrawText(g, "×", Font, new Rectangle(row.Right - CloseWidth, row.Y, CloseWidth, row.Height), Color.FromArgb(230, 120, 120),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
        }

        protected override string FullTextIfTruncated(int index, Rectangle row)
        {
            var item = items[index];
            return IsTruncated(item.Text, FontFor(item), TextRect(row).Width) ? item.Text : null;
        }

        protected override void OnRowClick(int index, MouseEventArgs e)
        {
            if (index < 0 || e.Button != MouseButtons.Left) return;
            var h = e.X >= ContentWidth - CloseWidth ? RemoveRequested : ToggleRequested;
            if (h != null) h(items[index].Id);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            DisposeFonts();
        }

        void DisposeFonts()
        {
            if (regularFont != null) regularFont.Dispose();
            if (doneFont != null) doneFont.Dispose();
            regularFont = doneFont = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeFonts();
            base.Dispose(disposing);
        }
    }
}
