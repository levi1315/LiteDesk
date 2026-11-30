// 生成 assets\app.ico（16/24/32/48/64/256 多尺寸，PNG 压缩）和预览图 assets\app-preview.png
// 用法：build.bat icon
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static readonly Color PinkLight = Color.FromArgb(244, 143, 177);
    static readonly Color PinkDeep = Color.FromArgb(214, 79, 122);
    static readonly Color Slate = Color.FromArgb(52, 56, 64);
    static readonly Color LineGray = Color.FromArgb(190, 194, 202);

    static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static Bitmap Draw(int s)
    {
        var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float u = s / 32f;

            // 背景：粉色渐变圆角方块
            using (var bg = RoundRect(0, 0, s, s, 7 * u))
            using (var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(s, s), PinkLight, PinkDeep))
                g.FillPath(brush, bg);

            // 白色面板 + 深色 Tab 条
            float px = 6 * u, py = 7 * u, pw = 20 * u, ph = 18 * u;
            using (var panel = RoundRect(px, py, pw, ph, 3 * u))
            {
                g.FillPath(Brushes.White, panel);
                g.SetClip(panel);
                using (var dark = new SolidBrush(Slate)) g.FillRectangle(dark, px, py, pw, 5 * u);
                g.ResetClip();
            }

            using (var line = new SolidBrush(LineGray))
            {
                if (s >= 24)
                {
                    // 选中 Tab 的粉色下划线
                    using (var pink = new SolidBrush(PinkLight)) g.FillRectangle(pink, px + 3 * u, py + 3.4f * u, 5 * u, 1.4f * u);

                    float lw = Math.Max(1.5f, 2.2f * u);
                    // 第一行：粉色勾 + 横线
                    float cx = px + 3 * u, cy = py + 9.5f * u;
                    using (var pen = new Pen(PinkDeep, Math.Max(1.5f, 1.9f * u)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new[] { new PointF(cx, cy), new PointF(cx + 1.6f * u, cy + 1.6f * u), new PointF(cx + 4.4f * u, cy - 1.6f * u) });
                    }
                    using (var r = RoundRect(px + 9 * u, cy - lw / 2, 8 * u, lw, lw / 2)) g.FillPath(line, r);

                    // 第二、三行：圆点 + 横线
                    for (int row = 0; row < 2; row++)
                    {
                        float ry = py + (13.5f + 3.5f * row) * u;
                        g.FillEllipse(line, px + 3 * u, ry - 1.2f * u, 2.4f * u, 2.4f * u);
                        using (var r = RoundRect(px + 9 * u, ry - lw / 2, (8 - 3 * row) * u, lw, lw / 2)) g.FillPath(line, r);
                    }
                }
                else
                {
                    // 16px：只画两条横线，保持清晰
                    g.SmoothingMode = SmoothingMode.None;
                    using (var accent = new SolidBrush(PinkDeep)) g.FillRectangle(accent, 5, 9, 2, 2);
                    g.FillRectangle(line, 8, 9, 5, 2);
                    g.FillRectangle(line, 5, 12, 6, 1);
                }
            }
        }
        return bmp;
    }

    static byte[] Png(Bitmap bmp)
    {
        using (var ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    static int Main(string[] args)
    {
        string assets = args.Length > 0 ? args[0] : "assets";
        Directory.CreateDirectory(assets);
        int[] sizes = { 16, 24, 32, 48, 64, 256 };
        var pngs = new List<byte[]>();
        foreach (var s in sizes) using (var b = Draw(s)) pngs.Add(Png(b));

        using (var fs = File.Create(Path.Combine(assets, "app.ico")))
        using (var w = new BinaryWriter(fs))
        {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte dim = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                w.Write(dim); w.Write(dim); w.Write((byte)0); w.Write((byte)0);
                w.Write((ushort)1); w.Write((ushort)32);
                w.Write((uint)pngs[i].Length); w.Write((uint)offset);
                offset += pngs[i].Length;
            }
            foreach (var p in pngs) w.Write(p);
        }

        // 预览：浅色、深色背景各一排，最右边是放大版
        using (var prev = new Bitmap(560, 340))
        using (var g = Graphics.FromImage(prev))
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            using (var light = new SolidBrush(Color.FromArgb(245, 245, 247))) g.FillRectangle(light, 0, 0, 560, 170);
            using (var dark = new SolidBrush(Color.FromArgb(32, 33, 36))) g.FillRectangle(dark, 0, 170, 560, 170);
            for (int band = 0; band < 2; band++)
            {
                int x = 20;
                foreach (var s in new[] { 16, 24, 32, 48, 64 })
                {
                    using (var b = Draw(s)) g.DrawImage(b, x, band * 170 + 140 - s, s, s);
                    x += s + 24;
                }
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (var big = Draw(256)) g.DrawImage(big, 400, band * 170 + 15, 140, 140);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
            }
            prev.Save(Path.Combine(assets, "app-preview.png"), ImageFormat.Png);
        }
        Console.WriteLine("wrote " + Path.Combine(assets, "app.ico"));
        return 0;
    }
}
