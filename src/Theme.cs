using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeskOrganizer
{
    // 面板配色：背景色和透明度可调，其余颜色由背景色推导（浅色背景自动换深色文字）
    static class Theme
    {
        public static readonly Color DefaultBack = Color.FromArgb(52, 56, 64);
        public const double DefaultOpacity = 0.88;

        // 推荐背景色：前 5 个深色，后 3 个浅色（浅色会自动配深色文字）
        public static readonly KeyValuePair<string, Color>[] Presets =
        {
            new KeyValuePair<string, Color>("石墨灰（默认）", DefaultBack),
            new KeyValuePair<string, Color>("午夜蓝", Color.FromArgb(0x1F, 0x2A, 0x44)),
            new KeyValuePair<string, Color>("墨绿", Color.FromArgb(0x24, 0x3D, 0x38)),
            new KeyValuePair<string, Color>("酒红", Color.FromArgb(0x4A, 0x26, 0x33)),
            new KeyValuePair<string, Color>("暮紫", Color.FromArgb(0x3A, 0x33, 0x50)),
            new KeyValuePair<string, Color>("樱花粉", Color.FromArgb(0xF6, 0xE1, 0xE8)),
            new KeyValuePair<string, Color>("雾蓝", Color.FromArgb(0xDD, 0xE7, 0xF1)),
            new KeyValuePair<string, Color>("奶白", Color.FromArgb(0xF5, 0xF2, 0xEC)),
        };

        public static Color Back { get; private set; }
        public static double Opacity { get; private set; }
        public static event Action Changed;

        static Theme()
        {
            Back = DefaultBack;
            Opacity = DefaultOpacity;
        }

        public static bool IsLight { get { return Back.GetBrightness() > 0.6f; } }
        public static Color Fore { get { return IsLight ? Color.FromArgb(30, 30, 30) : Color.FromArgb(235, 235, 235); } }
        public static Color Strong { get { return IsLight ? Color.Black : Color.White; } }
        public static Color Muted { get { return Blend(Fore, Back, 0.45); } }
        public static Color Line { get { return Blend(Fore, Back, 0.2); } }
        public static Color InputBack { get { return Blend(Fore, Back, 0.08); } }

        public static void Set(Color back, double opacity)
        {
            Back = Color.FromArgb(255, back);
            Opacity = Math.Max(0.2, Math.Min(1.0, opacity));
            var h = Changed;
            if (h != null) h();
        }

        // amount 为 a 的占比
        static Color Blend(Color a, Color b, double amount)
        {
            return Color.FromArgb(
                (int)(a.R * amount + b.R * (1 - amount)),
                (int)(a.G * amount + b.G * (1 - amount)),
                (int)(a.B * amount + b.B * (1 - amount)));
        }

        public static string ToHex(Color c)
        {
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        public static Color FromHex(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 7 || hex[0] != '#') return fallback;
            int v;
            if (!int.TryParse(hex.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out v)) return fallback;
            return Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
        }
    }
}
