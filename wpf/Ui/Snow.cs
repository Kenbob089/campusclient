using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    // Falling snow over the whole window. Snow settles on the top edge of cards as a pile that is stored on the card itself
    // (so it moves with it when you scroll or when it animates), slumps sideways, spills off the ends, and falls when the card moves fast or leaves the screen.
    sealed class SnowLayer : FrameworkElement
    {
        class Flake { public double X, Y, Vx, Vy, V, R, Phase, Sway; public int Shade; public bool Chunk; }
        class Ledge
        {
            public Border E;
            public ScrollViewer SV;
            public double[] H;            // snow height in px for each slice of the top edge
            public double[] Bias;         // gentle unevenness of this card's snow (0..1), so no two cards look alike
            public double L, R, T;        // top edge in this layer's coordinates (corners excluded)
            public double PrevL, PrevT, Speed, Vx, Vy;
            public bool Fresh = true, Seen;
        }

        readonly List<Flake> flakes = new List<Flake>();   // the snow in the air
        readonly List<Flake> bits = new List<Flake>();     // clumps that fell off a card: real gravity
        readonly Dictionary<Border, Ledge> ledges = new Dictionary<Border, Ledge>();
        readonly List<Ledge> order = new List<Ledge>();
        readonly Random rnd = new Random();
        readonly FrameworkElement scanRoot;
        readonly Brush[] shades;
        readonly Brush[] shadesLight;
        readonly Brush pileDark, pileLight;
        readonly Pen penLight;
        DateTime last = DateTime.Now, lastScan = DateTime.MinValue;
        bool on, pile = true;
        const double Slice = 6;

        public SnowLayer(FrameworkElement scanRoot)
        {
            this.scanRoot = scanRoot;
            IsHitTestVisible = false;
            byte[] al = new byte[] { 120, 160, 200, 235 };
            shades = new Brush[4]; shadesLight = new Brush[4];
            for (int i = 0; i < 4; i++)
            {
                SolidColorBrush b = new SolidColorBrush(Color.FromArgb(al[i], 255, 255, 255)); b.Freeze(); shades[i] = b;
                SolidColorBrush c = new SolidColorBrush(Color.FromArgb((byte)(al[i] + 15 > 255 ? 255 : al[i] + 15), 232, 240, 250)); c.Freeze(); shadesLight[i] = c;
            }
            SolidColorBrush pb = new SolidColorBrush(Color.FromArgb(245, 250, 252, 255)); pb.Freeze(); pileDark = pb;
            SolidColorBrush pl = new SolidColorBrush(Color.FromArgb(255, 244, 248, 253)); pl.Freeze(); pileLight = pl;
            Pen pn = new Pen(new SolidColorBrush(Color.FromArgb(130, 128, 150, 178)), 0.9); pn.Freeze(); penLight = pn;
        }

        public void SetOn(bool v, bool piling)
        {
            if (piling != pile)
            {
                pile = piling;
                if (!pile) foreach (Ledge l in order) Release(l, 1.0);
            }
            if (v == on) return;
            on = v;
            if (on) { last = DateTime.Now; CompositionTarget.Rendering += Tick; }
            else { CompositionTarget.Rendering -= Tick; flakes.Clear(); bits.Clear(); ledges.Clear(); order.Clear(); InvalidateVisual(); }
        }

        Flake NewFlake(bool anywhere)
        {
            Flake f = new Flake();
            f.X = rnd.NextDouble() * Math.Max(100, ActualWidth);
            f.Y = anywhere ? rnd.NextDouble() * Math.Max(100, ActualHeight) : -8 - rnd.NextDouble() * 40;
            f.R = 1.3 + rnd.NextDouble() * 2.6;
            f.V = 28 + f.R * 12 + rnd.NextDouble() * 22;
            f.Vy = f.V;
            f.Phase = rnd.NextDouble() * 6.28;
            f.Sway = 0.6 + rnd.NextDouble() * 1.2;
            f.Shade = f.R > 3.2 ? 3 : f.R > 2.4 ? 2 : f.R > 1.8 ? 1 : 0;
            return f;
        }

        int Bin(Ledge l, double x)
        {
            int b = (int)((x - l.L) / Math.Max(1, l.R - l.L) * l.H.Length);
            return b < 0 ? 0 : (b >= l.H.Length ? l.H.Length - 1 : b);
        }

        double Surface(Ledge l, double x) { return l.T - l.H[Bin(l, x)]; }

        // a landing flake dusts a wide, soft patch: the first snow is a thin even layer that slowly thickens, thinner at the ends and a little uneven
        void Add(Ledge l, double x, double amount)
        {
            int n = l.H.Length, b = Bin(l, x);
            const int reach = 5;
            for (int d = -reach; d <= reach; d++)
            {
                int i = b + d;
                if (i < 0 || i >= n) continue;
                double w = 0.5 * (1 + Math.Cos(Math.PI * d / (reach + 1)));
                double end = Math.Min(1.0, (Math.Min(i, n - 1 - i) + 1) / 5.0);   // the ends stay thin, like a rounded edge
                double cap = 12 * end * (0.55 + 0.45 * l.Bias[i]);
                double room = cap - l.H[i];
                if (room <= 0) continue;
                l.H[i] += Math.Min(room, amount * 0.32 * w * (0.65 + 0.7 * l.Bias[i]));
            }
        }

        static double[] MakeBias(Random r, int n)
        {
            double a = r.NextDouble() * 6.28, b = r.NextDouble() * 6.28, f1 = 1.2 + r.NextDouble() * 1.6, f2 = 3.1 + r.NextDouble() * 2.4;
            double[] v = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Math.Max(1, n - 1);
                v[i] = Math.Max(0, Math.Min(1, 0.5 + 0.34 * Math.Sin(a + t * f1 * 6.28) + 0.16 * Math.Sin(b + t * f2 * 6.28)));
            }
            return v;
        }

        // the snow on a card comes off as clumps; part is how much of it, 1 = all
        void Release(Ledge l, double part)
        {
            for (int i = 0; i < l.H.Length; i++)
            {
                double take = l.H[i] * part;
                if (take < 0.15) { if (part >= 1) l.H[i] = 0; continue; }
                l.H[i] -= take;
                int n = Math.Min(4, 1 + (int)(take * 0.9));
                for (int k = 0; k < n && bits.Count < 420; k++)
                {
                    Flake f = new Flake();
                    f.Chunk = true;
                    f.X = l.L + (i + rnd.NextDouble()) * (l.R - l.L) / l.H.Length;
                    f.Y = l.T - take * rnd.NextDouble();
                    f.R = 1.2 + Math.Min(2.4, take * 0.35) * (0.6 + rnd.NextDouble() * 0.6);
                    f.Vx = (rnd.NextDouble() - 0.5) * 60 + l.Vx * 0.5;
                    f.Vy = l.Vy * 0.5 + (rnd.NextDouble() - 0.3) * 30;
                    f.Shade = f.R > 2.6 ? 3 : 2;
                    bits.Add(f);
                }
            }
        }

        void Tick(object sender, EventArgs e)
        {
            if (!IsVisible || ActualWidth < 80 || ActualHeight < 80) return;
            Window w = Window.GetWindow(this);
            if (w != null && w.WindowState == WindowState.Minimized) return;
            DateTime now = DateTime.Now;
            double dt = Math.Min(0.05, (now - last).TotalSeconds);
            last = now;
            if (dt <= 0) return;
            int want = (int)Math.Max(45, Math.Min(150, ActualWidth * ActualHeight / 13000));
            while (flakes.Count < want) flakes.Add(NewFlake(true));
            while (flakes.Count > want) flakes.RemoveAt(flakes.Count - 1);
            if (pile)
            {
                if ((now - lastScan).TotalMilliseconds > 450) { lastScan = now; Scan(); }
                UpdateLedges(dt);
            }

            for (int i = 0; i < flakes.Count; i++)
            {
                Flake f = flakes[i];
                double py = f.Y;
                f.Vy += (f.V - f.Vy) * Math.Min(1, 3 * dt);
                f.Y += f.Vy * dt;
                f.Phase += dt * f.Sway;
                f.X += Math.Sin(f.Phase) * 16 * dt + f.Vx * dt;
                f.Vx *= Math.Max(0, 1 - 2 * dt);
                bool landed = false;
                if (pile)
                    for (int k = 0; k < order.Count && !landed; k++)
                    {
                        Ledge l = order[k];
                        if (f.X < l.L || f.X > l.R) continue;
                        double sy = Surface(l, f.X);
                        if (py < sy && f.Y >= sy && rnd.NextDouble() < 0.26) { Add(l, f.X, 0.5 + f.R * 0.12); landed = true; }
                    }
                if (landed || f.Y > ActualHeight + 8 || f.X < -12 || f.X > ActualWidth + 12) flakes[i] = NewFlake(false);
            }

            // clumps: gravity pulls them down faster and faster
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                Flake f = bits[i];
                double py = f.Y;
                f.Vy = Math.Min(950, f.Vy + 1500 * dt);
                f.Vx *= Math.Max(0, 1 - 0.6 * dt);
                f.Y += f.Vy * dt;
                f.X += f.Vx * dt;
                bool gone = f.Y > ActualHeight + 10 || f.X < -20 || f.X > ActualWidth + 20;
                if (!gone && pile)
                    for (int k = 0; k < order.Count; k++)
                    {
                        Ledge l = order[k];
                        if (f.X < l.L || f.X > l.R) continue;
                        double sy = Surface(l, f.X);
                        if (py < sy && f.Y >= sy && f.Vy > 0 && rnd.NextDouble() < 0.7) { Add(l, f.X, 0.3 + f.R * 0.25); gone = true; break; }
                    }
                if (gone) bits.RemoveAt(i);
            }
            InvalidateVisual();
        }

        void UpdateLedges(double dt)
        {
            for (int idx = order.Count - 1; idx >= 0; idx--)
            {
                Ledge l = order[idx];
                bool ok = Measure(l);
                if (!ok) { Release(l, 1.0); ledges.Remove(l.E); order.RemoveAt(idx); continue; }
                if (l.Fresh) { l.Fresh = false; l.PrevL = l.L; l.PrevT = l.T; l.Vx = l.Vy = 0; }
                else
                {
                    double vx = (l.L - l.PrevL) / dt, vy = (l.T - l.PrevT) / dt;
                    l.Vx = l.Vx * 0.6 + vx * 0.4;
                    l.Vy = l.Vy * 0.6 + vy * 0.4;
                    l.PrevL = l.L; l.PrevT = l.T;
                }
                l.Speed = Math.Sqrt(l.Vx * l.Vx + l.Vy * l.Vy);
                // moving fast (scrolling, sliding): part of the snow is shaken off and carries on with the motion
                if (l.Speed > 260) Release(l, Math.Min(0.35, (l.Speed - 260) / 3200));

                double[] h = l.H, nx = new double[h.Length];
                Array.Copy(h, nx, h.Length);
                double k = Math.Min(0.5, dt * 14);
                for (int i = 0; i < h.Length; i++)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int j = i + s;
                        if (j < 0 || j >= h.Length) continue;
                        double d = h[i] - h[j];
                        if (d > 2.6) { double m = (d - 2.6) * 0.5 * k; nx[i] -= m; nx[j] += m; }   // too steep: it slumps
                    }
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : h.Length - 1;
                    if (nx[i] > 3.2)
                    {
                        double shed = (nx[i] - 3.2) * Math.Min(1, dt * 2.5);
                        nx[i] -= shed;
                        if (rnd.NextDouble() < shed * 3 && bits.Count < 420)
                        {
                            Flake f = new Flake();
                            f.Chunk = true;
                            f.X = e == 0 ? l.L - 1 : l.R + 1; f.Y = l.T - nx[i];
                            f.R = 1.2 + rnd.NextDouble() * 1.4;
                            f.Vx = (e == 0 ? -1 : 1) * (14 + rnd.NextDouble() * 30);
                            f.Vy = 10; f.Shade = 2;
                            bits.Add(f);
                        }
                    }
                }
                for (int i = 0; i < nx.Length; i++) h[i] = Math.Max(0, nx[i] - 0.03 * dt);
            }
        }

        // where the card's top edge is now; false when the card is gone, hidden or scrolled out of view
        bool Measure(Ledge l)
        {
            try
            {
                Border b = l.E;
                if (!b.IsVisible || b.Opacity < 0.1 || PresentationSource.FromVisual(b) == null) return false;
                GeneralTransform gt = b.TransformToVisual(this);
                Point p0 = gt.Transform(new Point(0, 0));
                Point p1 = gt.Transform(new Point(b.ActualWidth, 0));
                double r = b.CornerRadius.TopLeft * Math.Abs((p1.X - p0.X) / Math.Max(1, b.ActualWidth));
                double L = p0.X + r, R = p1.X - r, T = p0.Y;
                if (R - L < 60 || T < 10 || T > ActualHeight - 24 || L > ActualWidth || R < 0) return false;
                if (l.SV != null)
                {
                    Rect vr = l.SV.TransformToVisual(this).TransformBounds(new Rect(0, 0, l.SV.ActualWidth, l.SV.ActualHeight));
                    if (T < vr.Top + 1 || T > vr.Bottom - 4 || R < vr.Left || L > vr.Right) return false;
                }
                if (Math.Abs((R - L) - (l.R - l.L)) > 1.5 && l.H.Length > 0 && !l.Fresh)
                {
                    // the card was resized: spread the snow over the new width
                    int n = Math.Max(8, Math.Min(90, (int)((R - L) / Slice)));
                    double[] nh = new double[n];
                    for (int i = 0; i < n; i++) nh[i] = l.H[Math.Min(l.H.Length - 1, (int)((double)i / n * l.H.Length))];
                    l.H = nh;
                    l.Bias = MakeBias(new Random(l.E.GetHashCode()), n);
                }
                l.L = L; l.R = R; l.T = T;
                return true;
            }
            catch (Exception) { return false; }
        }

        // finds the cards on screen: rounded boxes with a fill, wide enough to hold snow on their top edge
        void Scan()
        {
            foreach (Ledge l in order) l.Seen = false;
            try { Walk(scanRoot, null, 0); } catch (Exception) { }
            for (int i = order.Count - 1; i >= 0; i--)
                if (!order[i].Seen) { Release(order[i], 1.0); ledges.Remove(order[i].E); order.RemoveAt(i); }
        }

        void Walk(DependencyObject d, ScrollViewer sv, int depth)
        {
            if (order.Count >= 90 || depth > 60) return;
            UIElement ue = d as UIElement;
            if (ue != null && (!ue.IsVisible || ue.Opacity < 0.1)) return;
            ScrollViewer s2 = d as ScrollViewer;
            if (s2 != null) sv = s2;
            Border b = d as Border;
            if (b != null && b.ActualWidth >= 90 && b.ActualHeight >= 34 && b.CornerRadius.TopLeft >= 5 && b.Background != null)
            {
                SolidColorBrush sb = b.Background as SolidColorBrush;
                if (sb == null || sb.Color.A > 30)
                {
                    Ledge l;
                    if (ledges.TryGetValue(b, out l)) l.Seen = true;
                    else
                    {
                        l = new Ledge();
                        l.E = b; l.SV = sv;
                        if (Measure0(l)) { l.Seen = true; ledges[b] = l; order.Add(l); }
                    }
                }
            }
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), sv, depth + 1);
        }

        bool Measure0(Ledge l)
        {
            l.H = new double[0];
            l.R = l.L = 0;
            // first measurement decides the number of slices
            try
            {
                Border b = l.E;
                GeneralTransform gt = b.TransformToVisual(this);
                Point p0 = gt.Transform(new Point(0, 0)), p1 = gt.Transform(new Point(b.ActualWidth, 0));
                double r = b.CornerRadius.TopLeft * Math.Abs((p1.X - p0.X) / Math.Max(1, b.ActualWidth));
                double w = (p1.X - p0.X) - 2 * r;
                if (w < 60 || w > ActualWidth * 0.97) return false;
                l.H = new double[Math.Max(8, Math.Min(90, (int)(w / Slice)))];
                l.Bias = MakeBias(rnd, l.H.Length);
                l.L = p0.X + r; l.R = p1.X - r;
            }
            catch (Exception) { return false; }
            return Measure(l);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!on) return;
            bool dark = Theme.Dark;
            Brush pb = dark ? pileDark : pileLight;
            Pen pen = dark ? null : penLight;
            foreach (Ledge l in order)
            {
                double[] h = l.H;
                double mx = 0;
                for (int i = 0; i < h.Length; i++) if (h[i] > mx) mx = h[i];
                if (mx < 0.25) continue;
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(l.L, l.T + 1.5), true, true);
                    List<Point> pts = new List<Point>();
                    double step = (l.R - l.L) / h.Length;
                    for (int i = 0; i < h.Length; i++)
                    {
                        double a = h[i], b = i > 0 ? h[i - 1] : h[i], c = i < h.Length - 1 ? h[i + 1] : h[i];
                        double b2 = i > 1 ? h[i - 2] : b, c2 = i < h.Length - 2 ? h[i + 2] : c;
                        double hh = (a * 3 + (b + c) * 2 + b2 + c2) / 9;
                        pts.Add(new Point(l.L + step * (i + 0.5), l.T + 0.5 - hh));
                    }
                    pts.Add(new Point(l.R, l.T + 1.5));
                    ctx.PolyLineTo(pts, true, true);
                }
                g.Freeze();
                dc.DrawGeometry(pb, pen, g);
            }
            Brush[] sh = dark ? shades : shadesLight;
            foreach (Flake f in flakes) dc.DrawEllipse(sh[f.Shade], null, new Point(f.X, f.Y), f.R, f.R);
            foreach (Flake f in bits) dc.DrawEllipse(sh[f.Shade], null, new Point(f.X, f.Y), f.R, f.R);
        }
    }
}
