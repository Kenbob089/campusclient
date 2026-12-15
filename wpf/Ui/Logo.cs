using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace CampusMidnight
{
    // The Noctua logo (a sharp-edged N and a moon dot on a rounded tile) and the logotype, drawn in code so they can follow the theme.
    static class Logo
    {
        public static string Choice = "auto";      // "auto" follows the theme, otherwise a theme name (or Daylight)

        public class Style
        {
            public Color Bg0, Bg1, Bg2, N, Dot;
            public bool Xmas;
        }

        public static Style StyleFor(string name, bool light)
        {
            ThemeDef d = Theme.Find(name);
            Style s = new Style();
            if (d.Name == "Christmas")
            {
                s.Xmas = true;
                s.Bg0 = Color.FromRgb(31, 78, 58); s.Bg1 = Color.FromRgb(14, 42, 31); s.Bg2 = Color.FromRgb(6, 20, 14);
                s.N = Colors.White; s.Dot = Color.FromRgb(255, 210, 122);
            }
            else if (d.Name == "Midnight" && light)
            {
                s.Bg0 = Color.FromRgb(236, 238, 244); s.Bg1 = Color.FromRgb(222, 225, 234); s.Bg2 = Color.FromRgb(205, 209, 221);
                s.N = Color.FromRgb(22, 24, 31); s.Dot = s.N;
            }
            else if (d.Name == "Midnight")
            {
                s.Bg0 = Color.FromRgb(35, 39, 51); s.Bg1 = Color.FromRgb(18, 20, 27); s.Bg2 = Color.FromRgb(9, 10, 14);
                s.N = Color.FromRgb(244, 246, 250); s.Dot = s.N;
            }
            else
            {
                Color black = Colors.Black, white = Colors.White;
                s.Bg0 = Theme.Mix(d.Base, d.Accent, 0.16); s.Bg1 = Theme.Mix(d.Base, black, 0.05); s.Bg2 = Theme.Mix(d.Base, black, 0.45);
                s.N = Theme.Mix(d.Accent, white, 0.8); s.Dot = Theme.Mix(d.Accent, white, 0.15);
            }
            return s;
        }

        // the logo the settings ask for ("auto": whatever the current theme is)
        public static Style Current() { return For(Choice); }

        public static Style For(string c)
        {
            c = c ?? "auto";
            if (c == "Christmas" && !Theme.Festive) c = "auto";
            if (c == "auto" || c.Length == 0) return StyleFor(Theme.Current, !Theme.Dark);
            if (string.Equals(c, "Daylight", StringComparison.OrdinalIgnoreCase)) return StyleFor("Midnight", true);
            return StyleFor(c, false);
        }

        static Color A(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }

        static Geometry Poly(params double[] xy)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(new Point(xy[0], xy[1]), true, true);
                List<Point> pts = new List<Point>();
                for (int i = 2; i < xy.Length; i += 2) pts.Add(new Point(xy[i], xy[i + 1]));
                ctx.PolyLineTo(pts, true, false);
            }
            g.Freeze();
            return g;
        }

        // the drawing is 1024 x 1024
        public static DrawingGroup Mark(Style s)
        {
            DrawingGroup g = new DrawingGroup();
            RadialGradientBrush bg = new RadialGradientBrush();
            bg.Center = new Point(0.3, 0.22); bg.GradientOrigin = new Point(0.3, 0.22); bg.RadiusX = 0.95; bg.RadiusY = 0.95;
            bg.GradientStops.Add(new GradientStop(s.Bg0, 0)); bg.GradientStops.Add(new GradientStop(s.Bg1, 0.55)); bg.GradientStops.Add(new GradientStop(s.Bg2, 1));
            Pen edge = new Pen(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), 6);
            g.Children.Add(new GeometryDrawing(bg, null, new RectangleGeometry(new Rect(0, 0, 1024, 1024), 228, 228)));
            g.Children.Add(new GeometryDrawing(null, edge, new RectangleGeometry(new Rect(3, 3, 1018, 1018), 225, 225)));
            if (s.Xmas)
            {
                Random r = new Random(4);
                for (int i = 0; i < 26; i++)
                {
                    double x = 90 + r.NextDouble() * 844, y = 90 + r.NextDouble() * 844, rad = new double[] { 4, 5, 6, 8 }[r.Next(4)];
                    g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb((byte)(60 + r.Next(120)), 255, 255, 255)), null, new EllipseGeometry(new Point(x, y), rad, rad)));
                }
            }
            // a sharp-edged N, a little taller than wide
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(s.N), null,
                Poly(270, 748, 270, 276, 362, 276, 662, 632, 662, 276, 754, 276, 754, 748, 662, 748, 362, 392, 362, 748)));
            if (s.Xmas)
            {
                g.Children.Add(new GeometryDrawing(new SolidColorBrush(s.Dot), null, Geometry.Parse("M822,150 L833,178 L863,181 L840,201 L848,231 L822,215 L796,231 L804,201 L781,181 L811,178 Z")));
                DrawingGroup hat = new DrawingGroup();
                Brush outline = new SolidColorBrush(Color.FromRgb(14, 42, 31));
                Pen op = new Pen(outline, 7); op.LineJoin = PenLineJoin.Round;
                Brush cream = new SolidColorBrush(Color.FromRgb(244, 239, 230));
                hat.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(216, 40, 58)), op, Geometry.Parse("M262,296 C268,224 322,176 392,182 C420,185 440,198 452,220 C418,206 384,228 378,296 Z")));
                hat.Children.Add(new GeometryDrawing(cream, op, new RectangleGeometry(new Rect(246, 280, 148, 40), 20, 20)));
                hat.Children.Add(new GeometryDrawing(cream, null, new EllipseGeometry(new Point(458, 222), 27, 27)));
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(new RotateTransform(-8, 320, 290));
                tg.Children.Add(new TranslateTransform(0, -20));
                hat.Transform = tg;
                g.Children.Add(hat);
            }
            else g.Children.Add(new GeometryDrawing(new SolidColorBrush(s.Dot), null, new EllipseGeometry(new Point(822, 198), 38, 38)));
            g.Freeze();
            return g;
        }

        public static ImageSource Image(Style s)
        {
            DrawingImage di = new DrawingImage(Mark(s));
            di.Freeze();
            return di;
        }

        public static UIElement Element(double size, Style s)
        {
            Image im = new Image();
            im.Source = Image(s);
            im.Width = size; im.Height = size;
            im.Stretch = Stretch.Uniform;
            return im;
        }

        public static BitmapSource Bitmap(int px, Style s)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(px / 1024.0, px / 1024.0));
                dc.DrawDrawing(Mark(s));
                dc.Pop();
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static byte[] Png(int px, Style s)
        {
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(Bitmap(px, s)));
            using (MemoryStream ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        public static System.Drawing.Icon TrayIcon(Style s)
        {
            using (MemoryStream ms = new MemoryStream(Png(64, s)))
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(ms))
                return System.Drawing.Icon.FromHandle(bmp.GetHicon());
        }

        // the logotype "noctua": the o is a full moon (or a bauble in the Christmas logo). It takes the text colour of the theme.
        public static UIElement Wordmark(double height, bool xmas)
        {
            Canvas c = new Canvas();
            c.Width = 570; c.Height = 124;
            Action<string> stroke = delegate(string data)
            {
                Path p = new Path();
                p.Data = Geometry.Parse(data);
                p.StrokeThickness = 13;
                p.StrokeStartLineCap = PenLineCap.Round; p.StrokeEndLineCap = PenLineCap.Round; p.StrokeLineJoin = PenLineJoin.Round;
                p.SetResourceReference(Shape.StrokeProperty, "T1");
                Canvas.SetLeft(p, 12); Canvas.SetTop(p, 6);
                c.Children.Add(p);
            };
            stroke("M0,30 L0,100 M0,65 A35,35 0 0 1 70,65 L70,100");                       // n
            if (xmas)
            {
                Path b = new Path(); b.Data = new EllipseGeometry(new Point(139, 68), 34, 34); b.Fill = new SolidColorBrush(Color.FromRgb(216, 40, 58));
                Canvas.SetLeft(b, 12); Canvas.SetTop(b, 6); c.Children.Add(b);
                Path hl = new Path(); hl.Data = Geometry.Parse("M118,52 A28,28 0 0 1 136,40"); hl.Stroke = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)); hl.StrokeThickness = 5; hl.StrokeStartLineCap = PenLineCap.Round; hl.StrokeEndLineCap = PenLineCap.Round;
                Canvas.SetLeft(hl, 12); Canvas.SetTop(hl, 6); c.Children.Add(hl);
                Path cap = new Path(); cap.Data = new RectangleGeometry(new Rect(128, 24, 22, 12), 3, 3); cap.Fill = new SolidColorBrush(Color.FromRgb(255, 210, 122));
                Canvas.SetLeft(cap, 12); Canvas.SetTop(cap, 6); c.Children.Add(cap);
                Path loop = new Path(); loop.Data = Geometry.Parse("M139,24 L139,16"); loop.Stroke = new SolidColorBrush(Color.FromRgb(255, 210, 122)); loop.StrokeThickness = 4; loop.StrokeStartLineCap = PenLineCap.Round; loop.StrokeEndLineCap = PenLineCap.Round;
                Canvas.SetLeft(loop, 12); Canvas.SetTop(loop, 6); c.Children.Add(loop);
            }
            else
            {
                Path o = new Path(); o.Data = new EllipseGeometry(new Point(139, 65), 36, 36);
                o.SetResourceReference(Shape.FillProperty, "T1");
                Canvas.SetLeft(o, 12); Canvas.SetTop(o, 6); c.Children.Add(o);
            }
            stroke("M270,44 A35,35 0 1 0 270,86");                                          // c
            stroke("M322,10 L322,84 A16,16 0 0 0 338,100 L346,100 M302,36 L342,36");        // t
            stroke("M376,30 L376,65 A35,35 0 0 0 446,65 M446,30 L446,100");                 // u
            stroke("M546,30 L546,100 M546,65 A35,35 0 1 0 476,65 A35,35 0 1 0 546,65");     // a
            Viewbox vb = new Viewbox();
            vb.Stretch = Stretch.Uniform;
            vb.Height = height;
            vb.Child = c;
            return vb;
        }
    }
}
