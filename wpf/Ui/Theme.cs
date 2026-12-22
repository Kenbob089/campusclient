using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace CampusMidnight
{
    class ThemeDef
    {
        public string Name, LightName = ""; public Color Base, Accent, Base2, Accent2, LightAccent; public double Lift; public bool Gradient, SolidAccent, HasLight, Adaptive;   // Adaptive: grades, statuses and tags keep their own meaning colours
        public string Shown(bool dark) { return Name == "Custom" ? "Custom (beta)" : (dark || LightName.Length == 0 ? Name : LightName); }
        public ThemeDef Semantic() { Adaptive = true; return this; }
        public ThemeDef Solid() { SolidAccent = true; return this; }   // the page fades, but buttons keep one flat accent (the second accent colour is used in other places)
        public ThemeDef Light(string lightName, byte r, byte g, byte b) { LightName = lightName; LightAccent = Color.FromRgb(r, g, b); HasLight = true; return this; }
        public ThemeDef(string n, byte br, byte bg, byte bb, byte ar, byte ag, byte ab, double lift)
        {
            Name = n; Base = Color.FromRgb(br, bg, bb); Accent = Color.FromRgb(ar, ag, ab); Lift = lift;
            Base2 = Base; Accent2 = Accent;
        }

        // a gradient theme: the page fades from Base to Base2 and filled buttons from Accent to Accent2
        public ThemeDef(string n, byte br, byte bg, byte bb, byte b2r, byte b2g, byte b2b, byte ar, byte ag, byte ab, byte a2r, byte a2g, byte a2b, double lift)
            : this(n, br, bg, bb, ar, ag, ab, lift)
        {
            Base2 = Color.FromRgb(b2r, b2g, b2b); Accent2 = Color.FromRgb(a2r, a2g, a2b); Gradient = true;
        }
    }

    // Same palette maths as the WinForms build: every colour comes from a base and an accent.
    // Colours are pushed into Application.Resources so every element using DynamicResource follows live.
    static class Theme
    {
        public static Color Bg0, Bg1, Bg2, Bg3, Bg4, Bg5, T1, T2, T3, Line, Line2, Acc, AccHover, AccDown, AccText, AccSoft, AccDeep, AccOn, Div;
        public static Color Good, Ok, Warn, WarnSoft, Bad, BadSoft;
        public static bool Dark = true;
        public static string Current = "Midnight", Mode = "system";
        public static bool NumbersOnly, AdaptiveAcc;   // AdaptiveAcc: Midnight/Daylight colour grades and statuses by meaning
        public static Color BgEnd, Acc2;
        public static bool Gradient, SolidAcc;

        // (declared before All: static fields start in order and All builds the Christmas entry from this)
        static readonly byte[][] XmasBgs = new byte[][] { new byte[] { 8, 12, 28, 22, 36, 68 }, new byte[] { 22, 8, 12, 50, 14, 24 }, new byte[] { 6, 20, 14, 14, 44, 32 } };
        public static readonly List<ThemeDef> All = new List<ThemeDef>(new ThemeDef[]
        {
            new ThemeDef("Midnight", 0,0,0, 245,246,250, 1.0).Light("Daylight", 22,24,30),
            XmasDef(0, 0),
            new ThemeDef("Campus", 7,17,9, 96,142,40, 1.1).Light("", 146,200,65), new ThemeDef("Custom", 20,22,28, 122,162,255, 1.0), new ThemeDef("Nebula", 13,9,26, 160,110,255, 1.15),
            new ThemeDef("Ember", 22,10,6, 255,106,40, 1.1), new ThemeDef("Glacier", 8,16,24, 110,205,250, 1.1),
            new ThemeDef("Jade", 6,16,13, 40,200,140, 1.1), new ThemeDef("Orchid", 22,9,22, 220,100,220, 1.1),
            new ThemeDef("Cherry", 22,7,12, 235,60,90, 1.1),
            new ThemeDef("Lagoon", 5,17,20, 30,200,210, 1.1), new ThemeDef("Dusk", 17,13,24, 255,150,120, 1.1),
            new ThemeDef("Cobalt", 7,10,26, 60,100,255, 1.15),
            new ThemeDef("Bronze", 18,14,10, 205,150,90, 1.05),
            new ThemeDef("Verdant", 5,24,16, 10,44,30, 44,168,100, 28,132,108, 1.1),
            new ThemeDef("Ocean", 4,20,34, 6,66,74, 60,200,230, 90,130,255, 1.1),
        });

        public static Color? CustomText, CustomSide;

        public static bool TryHex(string s, out Color c)
        {
            c = Colors.Black;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim().TrimStart('#');
            if (s.Length != 6) return false;
            int v;
            if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        // the Custom theme's colours come from the settings: background, accent and text
        public static void SetCustom(string baseHex, string accentHex, string textHex, string sideHex)
        {
            ThemeDef d = Find("Custom");
            Color c;
            if (TryHex(baseHex, out c)) d.Base = c;
            if (TryHex(accentHex, out c)) { d.Accent = c; d.Accent2 = c; }
            d.Base2 = d.Base;
            CustomText = TryHex(textHex, out c) ? (Color?)c : null;
            CustomSide = TryHex(sideHex, out c) ? (Color?)c : null;
        }

        public static Color Mix(Color a, Color b, double t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromRgb(
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static ThemeDef Find(string name)
        {
            if (string.Equals(name, "Neon", StringComparison.OrdinalIgnoreCase)) name = "Campus";   // the old Neon theme became Campus
            if (string.Equals(name, "Adaptive", StringComparison.OrdinalIgnoreCase)) name = "Midnight";   // the Adaptive theme became a switch on Midnight
            if (string.Equals(name, "Aurora", StringComparison.OrdinalIgnoreCase)) name = "Verdant";   // Aurora became the green Verdant
            foreach (ThemeDef d in All) if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase) || (d.LightName.Length > 0 && string.Equals(d.LightName, name, StringComparison.OrdinalIgnoreCase))) return d;
            return All[0];
        }

        public static bool SystemIsDark()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                if (v is int) return (int)v == 0;
            }
            catch (Exception) { }
            return true;
        }

        public static bool ResolveDark(string mode)
        {
            if (mode == "light") return false;
            if (mode == "dark") return true;
            return SystemIsDark();
        }

        public static string GradeStr(string letter, double? pct)
        {
            if (NumbersOnly) return pct.HasValue ? Math.Round(pct.Value).ToString() : "–";
            return string.IsNullOrEmpty(letter) ? "–" : letter;
        }

        public static Color GradeColor(double? p)
        {
            if (!p.HasValue) return T3;
            if (p.Value >= 90) return Good;
            if (p.Value >= 80) return Ok;
            if (p.Value >= 70) return Warn;
            return Bad;
        }

        static readonly Color[] Tags = new Color[]
        {
            Color.FromRgb(90,150,240), Color.FromRgb(52,176,168), Color.FromRgb(150,120,235), Color.FromRgb(228,108,150),
            Color.FromRgb(88,186,118), Color.FromRgb(232,160,70), Color.FromRgb(78,178,220), Color.FromRgb(198,118,198)
        };

        public static Color Tag(string s)
        {
            if (string.IsNullOrEmpty(s)) return Tags[0];
            int h = 17;
            foreach (char c in s.ToLowerInvariant()) h = unchecked(h * 31 + c);
            if (h < 0) h = -(h + 1);
            return Tags[h % Tags.Length];
        }

        // the Christmas theme exists only in December; in December Midnight and Daylight turn into it by themselves
        // Christmas: three backgrounds and two accents (the other accent colour shows up in a few other places)
        public static int XmasBg, XmasAcc;
        public static readonly string[] XmasBgNames = new string[] { "Night blue", "Wine", "Pine" };
        public static Color XmasBgColor(int i) { byte[] b = XmasBgs[Math.Max(0, Math.Min(2, i))]; return Color.FromRgb(b[3], b[4], b[5]); }
        public static Color XmasBgDeep(int i) { byte[] b = XmasBgs[Math.Max(0, Math.Min(2, i))]; return Color.FromRgb(b[0], b[1], b[2]); }
        public static Color XmasAccColor(int a) { return a == 1 ? Color.FromRgb(56, 172, 108) : Color.FromRgb(222, 54, 68); }

        static ThemeDef XmasDef(int bg, int acc)
        {
            byte[] b = XmasBgs[Math.Max(0, Math.Min(2, bg))];
            Color a = XmasAccColor(acc), a2 = XmasAccColor(acc == 1 ? 0 : 1);
            ThemeDef d = new ThemeDef("Christmas", b[0], b[1], b[2], b[3], b[4], b[5], a.R, a.G, a.B, a2.R, a2.G, a2.B, 1.15).Solid();
            return acc == 1 ? d.Light("", 28, 128, 76) : d.Light("", 196, 36, 52);
        }

        public static void SetXmas(int bg, int acc)
        {
            XmasBg = Math.Max(0, Math.Min(2, bg)); XmasAcc = acc == 1 ? 1 : 0;
            for (int i = 0; i < All.Count; i++) if (All[i].Name == "Christmas") All[i] = XmasDef(XmasBg, XmasAcc);
        }

        public static bool Festive { get { return Holiday != null; } }
        public static bool FestiveAuto = true;
        // the holiday theme for today's date, or null (more holidays can be added here later)
        public static string Holiday { get { return DateTime.Now.Month == 12 ? "Christmas" : null; } }
        public static bool IsHoliday(string name) { return name == "Christmas"; }

        // a holiday theme only exists on its holiday; with the automatic switch on, whatever theme is chosen becomes the holiday theme then
        public static string Resolve(string name)
        {
            ThemeDef d = Find(name);
            string hol = Holiday;
            if (IsHoliday(d.Name) && d.Name != hol) return "Midnight";
            if (FestiveAuto && hol != null) return hol;
            return d.Name;
        }

        public static void Apply(string name, string mode)
        {
            Mode = mode == "light" || mode == "dark" ? mode : "system";
            Compute(Resolve(name), ResolveDark(Mode));
            Push();
        }

        static Color[] SaveAll()
        {
            return new Color[] { Bg0, Bg1, Bg2, Bg3, Bg4, Bg5, T1, T2, T3, Line, Line2, Acc, AccHover, AccDown, AccText, AccSoft, AccDeep, Good, Ok, Warn, WarnSoft, Bad, BadSoft, AccOn, Div };
        }

        static void RestoreAll(Color[] c)
        {
            Bg0 = c[0]; Bg1 = c[1]; Bg2 = c[2]; Bg3 = c[3]; Bg4 = c[4]; Bg5 = c[5]; T1 = c[6]; T2 = c[7]; T3 = c[8]; Line = c[9]; Line2 = c[10];
            Acc = c[11]; AccHover = c[12]; AccDown = c[13]; AccText = c[14]; AccSoft = c[15]; AccDeep = c[16]; Good = c[17]; Ok = c[18];
            Warn = c[19]; WarnSoft = c[20]; Bad = c[21]; BadSoft = c[22]; AccOn = c[23]; Div = c[24];
        }

        // the four colours that make up a theme's little preview picture (current theme is left untouched)
        public static void Preview(ThemeDef d, out Color bg, out Color surface, out Color accent, out Color text)
        {
            Color[] keep = SaveAll();
            string keepName = Current;
            bool keepDark = Dark;
            bool keepGrad = Gradient;
            Color keepEnd = BgEnd, keepAcc2 = Acc2;
            bool keepSolid = SolidAcc;
            Compute(d.Name, Dark);
            bg = Bg0; surface = Bg2; accent = Acc; text = T1;
            RestoreAll(keep);
            Current = keepName;
            Dark = keepDark;
            Gradient = keepGrad; BgEnd = keepEnd; Acc2 = keepAcc2; SolidAcc = keepSolid;
        }

        static void Compute(string name, bool dark)
        {
            ThemeDef d = Find(name);
            Current = d.Name;
            Dark = dark;
            Color white = Colors.White, black = Colors.Black;
            Acc = d.Accent;
            Gradient = d.Gradient;
            SolidAcc = d.SolidAccent;
            Acc2 = d.Accent2;
            if (Dark)
            {
                Color tint = Mix(Acc, white, 0.5);
                double k = d.Lift;
                Bg0 = d.Base;
                Bg1 = Mix(Bg0, tint, 0.030 * k); Bg2 = Mix(Bg0, tint, 0.055 * k); Bg3 = Mix(Bg0, tint, 0.090 * k);
                Bg4 = Mix(Bg0, tint, 0.135 * k); Bg5 = Mix(Bg0, tint, 0.190 * k);
                Line = Mix(Bg0, tint, 0.115 * Math.Min(k, 1.6)); Line2 = Mix(Bg0, tint, 0.200 * Math.Min(k, 1.6));
                T1 = Mix(Color.FromRgb(236, 238, 243), tint, 0.05); T2 = Mix(T1, Bg0, 0.28); T3 = Mix(T1, Bg0, 0.50);
                AccHover = Mix(Acc, white, 0.18); AccDown = Mix(Acc, black, 0.20); AccText = Mix(Acc, white, 0.50);
                AccSoft = Mix(Bg0, Acc, 0.20); AccDeep = Mix(Bg0, Acc, 0.11);
                Good = AccText; Ok = Mix(AccText, T2, 0.45);
                Warn = Color.FromRgb(232, 180, 95); WarnSoft = Mix(Bg0, Warn, 0.17);
                Bad = Color.FromRgb(240, 141, 134); BadSoft = Mix(Bg0, Bad, 0.18);
                BgEnd = d.Base2;
            }
            else
            {
                Acc = d.HasLight ? d.LightAccent : Mix(d.Accent, black, 0.12);
                Bg0 = Mix(Color.FromRgb(231, 234, 241), Acc, d.HasLight ? 0.02 : 0.035);   // a little deeper than white, so cards stand out
                Bg1 = white; Bg2 = white; Bg3 = Mix(Bg0, white, 0.55); Bg4 = Mix(Bg0, black, 0.05); Bg5 = Mix(Bg0, black, 0.10);
                Line = Mix(Bg0, black, 0.09); Line2 = Mix(Bg0, black, 0.17);
                T1 = Color.FromRgb(20, 24, 32); T2 = Mix(T1, white, 0.35); T3 = Mix(T1, white, 0.55);
                AccHover = Mix(Acc, black, 0.12); AccDown = Mix(Acc, black, 0.25); AccText = Mix(Acc, black, 0.05);
                AccSoft = Mix(white, Acc, 0.13); AccDeep = Mix(white, Acc, 0.07);
                Good = AccText; Ok = Mix(AccText, T2, 0.30);
                Warn = Color.FromRgb(176, 104, 6); WarnSoft = Color.FromRgb(252, 239, 214);
                Bad = Color.FromRgb(196, 48, 43); BadSoft = Color.FromRgb(252, 230, 228);
                BgEnd = Mix(Color.FromRgb(231, 234, 241), d.Accent2, 0.07);
                Acc2 = d.HasLight ? Acc : Mix(d.Accent2, black, 0.12);
            }
            Div = Dark ? Mix(Bg2, Colors.Black, 0.55) : Mix(white, Acc, 0.09);
            if (d.Name == "Custom" && Dark && CustomText.HasValue)
            {
                T1 = CustomText.Value; T2 = Mix(T1, Bg0, 0.28); T3 = Mix(T1, Bg0, 0.50);
            }
            if (d.Name == "Custom" && Dark && CustomSide.HasValue) Bg1 = CustomSide.Value;
            if (d.Adaptive || (AdaptiveAcc && d.Name == "Midnight"))
            {
                // the accent stays quiet; what the data means picks its colour: high grades green, low ones red
                if (Dark) { Good = Color.FromRgb(98, 214, 138); Ok = Color.FromRgb(176, 216, 96); Warn = Color.FromRgb(240, 176, 64); Bad = Color.FromRgb(244, 112, 108); }
                else { Good = Color.FromRgb(20, 132, 66); Ok = Color.FromRgb(96, 136, 12); Warn = Color.FromRgb(176, 104, 6); Bad = Color.FromRgb(196, 48, 43); }
                WarnSoft = Mix(Bg0, Warn, Dark ? 0.17 : 0.14); BadSoft = Mix(Bg0, Bad, Dark ? 0.18 : 0.14);
            }
            AccOn = (d.Name == "Midnight" && Dark) ? Color.FromRgb(12, 13, 17) : white;   // only Midnight has a light accent in dark mode
        }

        // many eased stops instead of two: fewer visible bands and no hard edge where the gradient starts
        public static LinearGradientBrush SmoothGrad(Color a, Color b, Point s, Point e)
        {
            LinearGradientBrush g = new LinearGradientBrush();
            g.StartPoint = s; g.EndPoint = e;
            const int N = 14;
            for (int i = 0; i <= N; i++)
            {
                double t = (double)i / N;
                double k = t * t * (3 - 2 * t);
                g.GradientStops.Add(new GradientStop(MixA(a, b, k), t));
            }
            g.Freeze();
            return g;
        }

        static Color MixA(Color a, Color b, double t)
        {
            return Color.FromArgb((byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        // a full-page gradient drawn as a picture with a touch of noise (dithering), which hides the banding a plain gradient shows on dark colours
        static Color ditherA, ditherB;
        static Brush ditherBrush;
        public static Brush PageGradient(Color a, Color b)
        {
            try
            {
                if (ditherBrush != null && ditherA == a && ditherB == b) return ditherBrush;
                const int W = 768, H = 768;
                byte[] px = new byte[W * H * 4];
                Random rnd = new Random(7);
                double den = (W - 1) + (H - 1);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        double t = (x + y) / den;
                        int o = (y * W + x) * 4;
                        px[o] = Dith(a.B, b.B, t, rnd); px[o + 1] = Dith(a.G, b.G, t, rnd); px[o + 2] = Dith(a.R, b.R, t, rnd); px[o + 3] = 255;
                    }
                BitmapSource bs = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, px, W * 4);
                bs.Freeze();
                ImageBrush ib = new ImageBrush(bs);
                ib.Stretch = Stretch.Fill;
                RenderOptions.SetBitmapScalingMode(ib, BitmapScalingMode.Fant);
                ib.Freeze();
                ditherA = a; ditherB = b; ditherBrush = ib;
                return ib;
            }
            catch (Exception) { return SmoothGrad(a, b, new Point(0, 0), new Point(1, 1)); }
        }

        // a left-to-right wash (a card's background) drawn with the same noise, so a soft two-colour fade has no visible bands
        static Color wA, wB; static Brush wBrush;
        public static Brush WashGradient(Color a, Color b)
        {
            try
            {
                if (wBrush != null && wA == a && wB == b) return wBrush;
                const int W = 1024, H = 96;
                byte[] px = new byte[W * H * 4];
                Random rnd = new Random(11);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        double t = (double)x / (W - 1);
                        int o = (y * W + x) * 4;
                        px[o] = Dith(a.B, b.B, t, rnd); px[o + 1] = Dith(a.G, b.G, t, rnd); px[o + 2] = Dith(a.R, b.R, t, rnd); px[o + 3] = 255;
                    }
                BitmapSource bs = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, px, W * 4);
                bs.Freeze();
                ImageBrush ib = new ImageBrush(bs);
                ib.Stretch = Stretch.Fill;
                RenderOptions.SetBitmapScalingMode(ib, BitmapScalingMode.Fant);
                ib.Freeze();
                wA = a; wB = b; wBrush = ib;
                return ib;
            }
            catch (Exception) { return SmoothGrad(a, b, new Point(0, 0), new Point(1, 0)); }
        }

        static byte Dith(byte a, byte b, double t, Random rnd)
        {
            double v = a + (b - a) * t + (rnd.NextDouble() - 0.5);
            return (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
        }

        static void Set(string key, Color c)
        {
            ResourceDictionary r = Application.Current.Resources;
            r[key] = new SolidColorBrush(c);
            r[key + "C"] = c;
        }

        public static double ShadowOp { get { return Dark ? 0.4 : 0.14; } }

        static void Push()
        {
            Application.Current.Resources["ShadowOp"] = ShadowOp;
            Application.Current.Resources["ShadowC"] = Dark ? Colors.Black : Color.FromRgb(40, 50, 75);
            Set("Bg0", Bg0); Set("Bg1", Bg1); Set("Bg2", Bg2); Set("Bg3", Bg3); Set("Bg4", Bg4); Set("Bg5", Bg5);
            Set("T1", T1); Set("T2", T2); Set("T3", T3); Set("Line", Line); Set("Line2", Line2);
            Set("Acc", Acc); Set("AccHover", AccHover); Set("AccDown", AccDown); Set("AccText", AccText);
            Set("AccSoft", AccSoft); Set("AccDeep", AccDeep); Set("Good", Good); Set("Ok", Ok); Set("Acc2", Acc2);
            Set("AccOn", AccOn); Set("Div", Div); Set("Warn", Warn); Set("WarnSoft", WarnSoft); Set("Bad", Bad); Set("BadSoft", BadSoft);
            ResourceDictionary r = Application.Current.Resources;
            Set("FieldBg", Bg3); Set("FieldLine", Line);
            if (Gradient)
            {
                r["Bg0"] = PageGradient(Bg0, BgEnd);
                r["AccGrad"] = SolidAcc ? (Brush)new SolidColorBrush(Acc) : SmoothGrad(Acc, Acc2, new Point(0, 0), new Point(1, 0));
                // sidebar and cards let the gradient show through
                r["Bg1"] = new SolidColorBrush(Color.FromArgb(150, Bg1.R, Bg1.G, Bg1.B));
                r["CardBg"] = new SolidColorBrush(Color.FromArgb(165, Bg2.R, Bg2.G, Bg2.B));
            }
            else
            {
                r["AccGrad"] = new SolidColorBrush(Acc);
                r["CardBg"] = new SolidColorBrush(Bg2);
            }
        }

        // the end colours of a gradient theme's preview
        public static void PreviewEnds(ThemeDef d, out Color bgEnd, out Color acc2)
        {
            Color[] keep = SaveAll();
            string keepName = Current;
            bool keepDark = Dark, keepGrad = Gradient, keepSolid = SolidAcc;
            Color keepEnd = BgEnd, keepAcc2 = Acc2;
            Compute(d.Name, Dark);
            bgEnd = BgEnd; acc2 = Acc2;
            RestoreAll(keep);
            Current = keepName; Dark = keepDark; Gradient = keepGrad; BgEnd = keepEnd; Acc2 = keepAcc2; SolidAcc = keepSolid;
        }
    }
}
