using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskOrganizer
{
    // 右键菜单统一样式：颜色跟随主题，菜单项加高
    static class MenuStyle
    {
        public static void Install()
        {
            ToolStripManager.Renderer = new ThemedMenuRenderer();
        }

        public static ContextMenuStrip NewMenu()
        {
            return new ContextMenuStrip { Font = PanelForm.UiFont, ShowImageMargin = true };
        }

        // 递归给菜单项加内边距；子菜单也统一字体
        public static void Polish(ToolStrip strip)
        {
            strip.Font = PanelForm.UiFont;
            foreach (ToolStripItem item in strip.Items)
            {
                if (item is ToolStripSeparator) continue;
                item.Padding = new Padding(2, 4, 8, 4);
                var menuItem = item as ToolStripMenuItem;
                if (menuItem != null && menuItem.HasDropDownItems) Polish(menuItem.DropDown);
            }
        }
    }

    class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        public ThemedMenuRenderer() : base(new ThemedColors())
        {
            RoundedEdges = false;
        }

        static Color Hover { get { return Color.FromArgb(Theme.IsLight ? 30 : 40, Theme.Fore); } }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Theme.InputBack)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // 不画左侧图标栏的分隔色块，保持整块同色
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawRectangle(pen, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var r = new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = ScrollList.Rounded(r, 4))
            using (var b = new SolidBrush(Hover))
                e.Graphics.FillPath(b, path);
            e.Graphics.SmoothingMode = SmoothingMode.None;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Fore : Theme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Theme.Line)) e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }

        // 勾选：画一个跟随主题颜色的对勾，不画系统的方框底色
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Fore, 1.8f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                e.Graphics.DrawLines(pen, new[]
                {
                    new PointF(r.X + r.Width * 0.2f, r.Y + r.Height * 0.55f),
                    new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.75f),
                    new PointF(r.X + r.Width * 0.8f, r.Y + r.Height * 0.3f),
                });
            }
            e.Graphics.SmoothingMode = SmoothingMode.None;
        }
    }

    class ThemedColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.InputBack; } }
        public override Color ImageMarginGradientBegin { get { return Theme.InputBack; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.InputBack; } }
        public override Color ImageMarginGradientEnd { get { return Theme.InputBack; } }
        public override Color MenuBorder { get { return Theme.Line; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return Color.Transparent; } }
        public override Color SeparatorDark { get { return Theme.Line; } }
        public override Color SeparatorLight { get { return Theme.Line; } }
        public override Color CheckBackground { get { return Color.Transparent; } }
        public override Color CheckSelectedBackground { get { return Color.Transparent; } }
        public override Color CheckPressedBackground { get { return Color.Transparent; } }
    }
}
