using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    // Falling snow over the whole window. Some flakes settle on the top edge of cards and pile up a little, then slowly melt.
    sealed class SnowLayer : FrameworkElement
    {
        class Flake { public double X, Y, V, R, Phase, Sway; public int Shade; }
        class Ledge { public FrameworkElement E; public double L, R, T, Pile, Seed; }

        readonly List<Flake> flakes = new List<Flake>();
        List<Ledge> ledges = new List<Ledge>();
        readonly Random rnd = new Random();
        readonly FrameworkElement scanRoot;
        readonly Brush[] shades;
        readonly Brush pileBrush;
        DateTime last = DateTime.Now, lastScan = DateTime.MinValue;
        bool on;

        public SnowLayer(FrameworkElement scanRoot)
        {
            this.scanRoot = scanRoot;
            IsHitTestVisible = false;
            shades = new Brush[4];
            byte[] al = new byte[] { 120, 160, 200, 235 };
            for (int i = 0; i < 4; i++) { SolidColorBrush b = new SolidColorBrush(Color.FromArgb(al[i], 255, 255, 255)); b.Freeze(); shades[i] = b; }
            SolidColorBrush pb = new SolidColorBrush(Color.FromArgb(240, 250, 252, 255)); pb.Freeze(); pileBrush = pb;
        }

        public void SetOn(bool v)
        {
            if (v == on) return;
            on = v;
            if (on) { last = DateTime.Now; CompositionTarget.Rendering += Tick; }
            else { CompositionTarget.Rendering -= Tick; flakes.Clear(); ledges.Clear(); InvalidateVisual(); }
        }

        Flake NewFlake(bool anywhere)
        {
            Flake f = new Flake();
            f.X = rnd.NextDouble() * Math.Max(100, ActualWidth);
            f.Y = anywhere ? rnd.NextDouble() * Math.Max(100, ActualHeight) : -8 - rnd.NextDouble() * 40;
            f.R = 1.3 + rnd.NextDouble() * 2.6;
            f.V = 28 + f.R * 12 + rnd.NextDouble() * 22;
            f.Phase = rnd.NextDouble() * 6.28;
            f.Sway = 0.6 + rnd.NextDouble() * 1.2;
            f.Shade = f.R > 3.2 ? 3 : f.R > 2.4 ? 2 : f.R > 1.8 ? 1 : 0;
            return f;
        }

        void Tick(object sender, EventArgs e)
        {
            if (!IsVisible || ActualWidth < 80 || ActualHeight < 80) return;
            Window w = Window.GetWindow(this);
            if (w != null && w.WindowState == WindowState.Minimized) return;
            DateTime now = DateTime.Now;
            double dt = Math.Min(0.1, (now - last).TotalSeconds);
            last = now;
            if (dt <= 0) return;
            int want = (int)Math.Max(45, Math.Min(150, ActualWidth * ActualHeight / 13000));
            while (flakes.Count < want) flakes.Add(NewFlake(true));
            while (flakes.Count > want) flakes.RemoveAt(flakes.Count - 1);
            if ((now - lastScan).TotalMilliseconds > 700) { lastScan = now; Scan(); }

            for (int i = 0; i < flakes.Count; i++)
            {
                Flake f = flakes[i];
                double py = f.Y;
                f.Y += f.V * dt;
                f.Phase += dt * f.Sway;
                f.X += Math.Sin(f.Phase) * 16 * dt;
                bool landed = false;
                for (int k = 0; k < ledges.Count; k++)
                {
                    Ledge l = ledges[k];
                    if (f.X >= l.L && f.X <= l.R && py < l.T && f.Y >= l.T && rnd.NextDouble() < 0.3)
                    {
                        l.Pile = Math.Min(9, l.Pile + 0.6);
                        landed = true;
                        break;
                    }
                }
                if (landed || f.Y > ActualHeight + 8 || f.X < -12 || f.X > ActualWidth + 12) flakes[i] = NewFlake(false);
            }
            foreach (Ledge l in ledges) if (l.Pile > 0) l.Pile = Math.Max(0, l.Pile - 0.08 * dt);
            InvalidateVisual();
        }

        // finds the cards on screen: rounded boxes with a fill, wide enough to hold some snow on their top edge
        void Scan()
        {
            List<Ledge> res = new List<Ledge>();
            try { Walk(scanRoot, res); } catch (Exception) { }
            foreach (Ledge n in res)
                foreach (Ledge o in ledges) if (ReferenceEquals(o.E, n.E)) { n.Pile = o.Pile; n.Seed = o.Seed; break; }
            ledges = res;
        }

        void Walk(DependencyObject d, List<Ledge> res)
        {
            if (res.Count >= 140) return;
            UIElement ue = d as UIElement;
            if (ue != null && (!ue.IsVisible || ue.Opacity < 0.1)) return;
            Border b = d as Border;
            if (b != null && b.ActualWidth >= 90 && b.ActualHeight >= 34 && b.CornerRadius.TopLeft >= 5 && b.Background != null)
            {
                SolidColorBrush sb = b.Background as SolidColorBrush;
                if (sb == null || sb.Color.A > 30)
                {
                    Ledge l = MakeLedge(b);
                    if (l != null) res.Add(l);
                }
            }
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), res);
        }

        Ledge MakeLedge(Border b)
        {
            try
            {
                GeneralTransform gt = b.TransformToVisual(this);
                Point p0 = gt.Transform(new Point(0, 0));
                Point p1 = gt.Transform(new Point(b.ActualWidth, 0));
                double r = b.CornerRadius.TopLeft * Math.Abs((p1.X - p0.X) / Math.Max(1, b.ActualWidth));
                double L = p0.X + r, R = p1.X - r, T = p0.Y;
                if (R - L < 60 || T < 12 || T > ActualHeight - 30 || L > ActualWidth || R < 0) return null;
                if (R - L > ActualWidth * 0.97) return null;
                // not when the card is scrolled out of its scroll area
                for (DependencyObject a = VisualTreeHelper.GetParent(b); a != null; a = VisualTreeHelper.GetParent(a))
                {
                    ScrollViewer sv = a as ScrollViewer;
                    if (sv == null) continue;
                    Rect vr = sv.TransformToVisual(this).TransformBounds(new Rect(0, 0, sv.ActualWidth, sv.ActualHeight));
                    if (T < vr.Top + 1 || T > vr.Bottom - 4) return null;
                }
                Ledge l = new Ledge();
                l.E = b; l.L = L; l.R = R; l.T = T; l.Seed = rnd.NextDouble() * 6;
                return l;
            }
            catch (Exception) { return null; }
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!on) return;
            foreach (Ledge l in ledges)
            {
                if (l.Pile < 0.4) continue;
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(l.L, l.T + 1.5), true, true);
                    List<Point> pts = new List<Point>();
                    int steps = Math.Max(6, (int)((l.R - l.L) / 8));
                    for (int s = 0; s <= steps; s++)
                    {
                        double t = (double)s / steps;
                        double taper = Math.Pow(Math.Sin(Math.PI * t), 0.55);
                        double h = l.Pile * (0.6 + 0.4 * Math.Sin(t * 14 + l.Seed)) * taper;
                        pts.Add(new Point(l.L + (l.R - l.L) * t, l.T - h));
                    }
                    pts.Add(new Point(l.R, l.T + 1.5));
                    ctx.PolyLineTo(pts, true, true);
                }
                g.Freeze();
                dc.DrawGeometry(pileBrush, null, g);
            }
            foreach (Flake f in flakes) dc.DrawEllipse(shades[f.Shade], null, new Point(f.X, f.Y), f.R, f.R);
        }
    }
}
