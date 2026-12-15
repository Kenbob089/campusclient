using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    // Falling snow over the whole window. Snow settles on the top of cards and on the countdown ring, and on the bottom of the window once the page has been still for a while.
    // A pile is stored on the thing it sits on, so it moves with it when you scroll or when it animates. It slumps sideways, spills off the ends,
    // and falls with gravity when the thing moves fast or leaves the screen. Nothing piles up until a card has been in view for about 5 seconds, and then only slowly.
    sealed class SnowLayer : FrameworkElement
    {
        class Flake { public double X, Y, Vx, Vy, V, R, Phase, Sway; public int Shade; }
        class Ledge
        {
            public FrameworkElement E;    // null for the bottom of the window
            public ScrollViewer SV;
            public bool Circle, Floor;
            public double[] H;            // snow height in px for each slice of the top edge
            public double[] Bias;         // gentle unevenness (0..1), so no two ledges look alike
            public double L, R, T;        // the part of the top edge that holds snow, in this layer's coordinates
            public double Cx, Cy, Rad;    // circles
            public double PrevL, PrevT, Speed, Vx, Vy;
            public DateTime VAt, DiedAt;  // when the speed was last measured / when the thing went missing
            public bool Fresh = true, Seen, Clipped;
            public DateTime Born = DateTime.Now;
        }

        readonly List<Flake> flakes = new List<Flake>();   // the snow in the air
        readonly List<Flake> bits = new List<Flake>();     // clumps that fell off: real gravity
        readonly Dictionary<FrameworkElement, Ledge> ledges = new Dictionary<FrameworkElement, Ledge>();
        readonly List<Ledge> order = new List<Ledge>();
        readonly List<Ledge> dead = new List<Ledge>();     // ledges whose element vanished a moment ago: a page that rebuilds its cards must not wipe the snow
        readonly Random rnd = new Random();
        readonly FrameworkElement scanRoot;
        readonly Brush[] shades, shadesLight;
        readonly Brush pileDark, pileLight;
        readonly Pen penLight;
        DateTime last = DateTime.Now, lastScan = DateTime.MinValue, lastMove = DateTime.Now;
        bool on, pile = true;
        Ledge floor;
        const double Slice = 6, PileDelay = 5, FloorDelay = 20;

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
                if (!pile) { foreach (Ledge l in order) Release(l, 1.0); }
            }
            if (v == on) return;
            on = v;
            if (on)
            {
                last = DateTime.Now; lastMove = DateTime.Now;
                CompositionTarget.Rendering += Tick;
                Loaded += delegate { InvalidateVisual(); };
            }
            else { CompositionTarget.Rendering -= Tick; flakes.Clear(); bits.Clear(); ledges.Clear(); order.Clear(); floor = null; InvalidateVisual(); }
        }

        // a new page or full screen: whatever lay on the old things falls off, and the new ones start bare
        public void Shake()
        {
            if (!on) return;
            for (int i = order.Count - 1; i >= 0; i--)
            {
                Ledge l = order[i];
                if (l.Floor) { Array.Clear(l.H, 0, l.H.Length); continue; }
                Release(l, 1.0);
                order.RemoveAt(i);
            }
            ledges.Clear();
            foreach (Ledge d in dead) Release(d, 1.0);
            dead.Clear();
            lastMove = DateTime.Now;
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

        // the bare surface at x (a circle curves away on both sides)
        double Top(Ledge l, double x)
        {
            if (!l.Circle) return l.T;
            double dx = x - l.Cx;
            return l.Cy - Math.Sqrt(Math.Max(0, l.Rad * l.Rad - dx * dx));
        }

        double Surface(Ledge l, double x) { return Top(l, x) - l.H[Bin(l, x)]; }

        // how long this ledge has been allowed to collect snow (negative = not yet)
        double Age(Ledge l, DateTime now)
        {
            if (l.Floor) return (now - lastMove).TotalSeconds - FloorDelay;
            return (now - l.Born).TotalSeconds - PileDelay;
        }

        // a landing flake leaves a small dab. Snow starts as scattered specks that slowly grow and join up; the ends and the sides of a circle stay thin
        void Add(Ledge l, double x, double amount, double age)
        {
            int n = l.H.Length, b = Bin(l, x);
            const int reach = 3;
            double maxH = l.Floor ? 26 : 12;
            double grow = Math.Min(maxH, 1.3 + age * (l.Floor ? 0.12 : 0.2));
            for (int d = -reach; d <= reach; d++)
            {
                int i = b + d;
                if (i < 0 || i >= n) continue;
                double w = 0.5 * (1 + Math.Cos(Math.PI * d / (reach + 1)));
                double shape;
                if (l.Floor) shape = 1;
                else if (l.Circle)
                {
                    double xi = l.L + (i + 0.5) * (l.R - l.L) / n;
                    double q = (xi - l.Cx) / (0.7 * l.Rad);
                    shape = Math.Max(0.1, 1 - q * q);
                }
                else shape = Math.Min(1.0, (Math.Min(i, n - 1 - i) + 1) / 5.0);
                double cap = grow * shape * (0.55 + 0.45 * l.Bias[i]);
                double room = cap - l.H[i];
                if (room <= 0) continue;
                l.H[i] += Math.Min(room, amount * 0.22 * w * (0.6 + 0.8 * l.Bias[i]));
            }
        }

        static double[] MakeBias(Random r, int n)
        {
            double a = r.NextDouble() * 6.28, b = r.NextDouble() * 6.28, f1 = 1.2 + r.NextDouble() * 1.6, f2 = 3.1 + r.NextDouble() * 2.4;
            double[] v = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Math.Max(1, n - 1);
                v[i] = Math.Max(0, Math.Min(1, 0.5 + 0.34 * Math.Sin(a + t * f1 * 6.28) + 0.16 * Math.Sin(b + t * f2 * 6.28) + (r.NextDouble() - 0.5) * 0.3));
            }
            return v;
        }

        // the snow on a ledge comes off as clumps; part is how much of it, 1 = all
        void Release(Ledge l, double part)
        {
            if (l.Floor) { for (int i = 0; i < l.H.Length; i++) l.H[i] *= 1 - part; return; }
            for (int i = 0; i < l.H.Length; i++)
            {
                double take = l.H[i] * part;
                if (take < 0.15) { if (part >= 1) l.H[i] = 0; continue; }
                l.H[i] -= take;
                int n = Math.Min(4, 1 + (int)(take * 0.9));
                for (int k = 0; k < n && bits.Count < 420; k++)
                {
                    Flake f = new Flake();
                    f.X = l.L + (i + rnd.NextDouble()) * (l.R - l.L) / l.H.Length;
                    f.Y = Top(l, f.X) - take * rnd.NextDouble();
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
                UpdateLedges(dt, now);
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
                        if (l.H == null || l.H.Length == 0 || f.X < l.L || f.X > l.R) continue;
                        double age = Age(l, now);
                        if (age < 0) continue;
                        double sy = Surface(l, f.X);
                        if (py < sy && f.Y >= sy && rnd.NextDouble() < (l.Floor ? 0.5 : 0.14)) { Add(l, f.X, 0.5 + f.R * 0.12, age); landed = true; }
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
                        if (l.H == null || l.H.Length == 0 || f.X < l.L || f.X > l.R) continue;
                        double age = Age(l, now);
                        if (age < 0) continue;
                        double sy = Surface(l, f.X);
                        if (py < sy && f.Y >= sy && f.Vy > 0 && rnd.NextDouble() < 0.7) { Add(l, f.X, 0.3 + f.R * 0.25, age); gone = true; break; }
                    }
                if (gone) bits.RemoveAt(i);
            }
            InvalidateVisual();
        }

        void UpdateLedges(double dt, DateTime now)
        {
            EnsureFloor();
            for (int idx = order.Count - 1; idx >= 0; idx--)
            {
                Ledge l = order[idx];
                if (!l.Floor)
                {
                    bool ok = Measure(l);
                    if (!ok)
                    {
                        ledges.Remove(l.E); order.RemoveAt(idx);
                        if (l.Clipped) Release(l, 1.0);            // scrolled out of view: the snow falls
                        else { l.DiedAt = now; dead.Add(l); }      // hidden or replaced: wait a moment in case the page just rebuilt it
                        continue;
                    }
                    if (l.Fresh) { l.Fresh = false; l.PrevL = l.L; l.PrevT = l.T; l.VAt = now; l.Vx = l.Vy = 0; }
                    else
                    {
                        // speed is measured over at least 70 ms, so a tiny frame gap and a rounding wobble can not look like a fast scroll
                        double span = (now - l.VAt).TotalSeconds;
                        if (span >= 0.07)
                        {
                            l.Vx = l.Vx * 0.5 + ((l.L - l.PrevL) / span) * 0.5;
                            l.Vy = l.Vy * 0.5 + ((l.T - l.PrevT) / span) * 0.5;
                            l.PrevL = l.L; l.PrevT = l.T; l.VAt = now;
                        }
                    }
                    l.Speed = Math.Sqrt(l.Vx * l.Vx + l.Vy * l.Vy);
                    if (l.Speed > 90) lastMove = now;   // the page is moving: the snow on the floor of the window does not pile up
                    // moving fast (scrolling, sliding): part of the snow is shaken off and carries on with the motion
                    if (l.Speed > 420) Release(l, Math.Min(0.3, (l.Speed - 420) / 3500 * Math.Min(1, dt * 40)));
                }
                else
                {
                    if (!MeasureFloor(l)) continue;
                    if ((now - lastMove).TotalSeconds < 1.5)
                        for (int i = 0; i < l.H.Length; i++) l.H[i] *= Math.Max(0, 1 - 0.6 * dt);   // the page is moving: the floor drift melts away
                }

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
                if (!l.Floor && !l.Circle)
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
                                f.X = e == 0 ? l.L - 1 : l.R + 1; f.Y = l.T - nx[i];
                                f.R = 1.2 + rnd.NextDouble() * 1.4;
                                f.Vx = (e == 0 ? -1 : 1) * (14 + rnd.NextDouble() * 30);
                                f.Vy = 10; f.Shade = 2;
                                bits.Add(f);
                            }
                        }
                    }
                for (int i = 0; i < nx.Length; i++) h[i] = Math.Max(0, nx[i] - (l.Floor ? 0.01 : 0.03) * dt);
            }
        }

        void EnsureFloor()
        {
            if (floor != null) return;
            floor = new Ledge();
            floor.Floor = true;
            floor.H = new double[0];
            order.Insert(0, floor);
        }

        bool MeasureFloor(Ledge l)
        {
            double w = ActualWidth;
            if (w < 100) return false;
            int n = Math.Max(20, Math.Min(240, (int)(w / 8)));
            if (l.H.Length != n)
            {
                double[] nh = new double[n];
                for (int i = 0; i < n && l.H.Length > 0; i++) nh[i] = l.H[Math.Min(l.H.Length - 1, (int)((double)i / n * l.H.Length))];
                l.H = nh;
                l.Bias = MakeBias(rnd, n);
            }
            l.L = 0; l.R = w; l.T = ActualHeight;
            return true;
        }

        // where the ledge's top edge is now; false when it is gone, hidden or scrolled out of view
        bool Measure(Ledge l)
        {
            try
            {
                FrameworkElement b = l.E;
                l.Clipped = false;
                if (!b.IsVisible || b.Opacity < 0.1 || PresentationSource.FromVisual(b) == null) return false;
                GeneralTransform gt = b.TransformToVisual(this);
                Point p0 = gt.Transform(new Point(0, 0));
                Point p1 = gt.Transform(new Point(b.ActualWidth, 0));
                double scale = Math.Abs((p1.X - p0.X) / Math.Max(1, b.ActualWidth));
                double L, R, T;
                if (l.Circle)
                {
                    Point c = gt.Transform(new Point(b.ActualWidth / 2, b.ActualHeight / 2));
                    double rad = Math.Min(b.ActualWidth, b.ActualHeight) / 2 * scale;
                    if (rad < 30) return false;
                    l.Cx = c.X; l.Cy = c.Y; l.Rad = rad;
                    L = c.X - 0.7 * rad; R = c.X + 0.7 * rad; T = c.Y - rad;
                }
                else
                {
                    Border bd = (Border)b;
                    double r = bd.CornerRadius.TopLeft * scale;
                    L = p0.X + r; R = p1.X - r; T = p0.Y;
                }
                l.Clipped = true;   // from here on a failure means "moved out of view": its snow falls off at once
                if (R - L < 40 || T < 10 || T > ActualHeight - 24 || L > ActualWidth || R < 0) return false;
                if (l.SV != null)
                {
                    Rect vr = l.SV.TransformToVisual(this).TransformBounds(new Rect(0, 0, l.SV.ActualWidth, l.SV.ActualHeight));
                    if (T < vr.Top + 1 || T > vr.Bottom - 4 || R < vr.Left || L > vr.Right) return false;
                }
                l.Clipped = false;
                if (Math.Abs((R - L) - (l.R - l.L)) > 1.5 && l.H != null && l.H.Length > 0 && !l.Fresh)
                {
                    // resized: spread the snow over the new width
                    int n = Math.Max(8, Math.Min(90, (int)((R - L) / Slice)));
                    double[] nh = new double[n];
                    for (int i = 0; i < n; i++) nh[i] = l.H[Math.Min(l.H.Length - 1, (int)((double)i / n * l.H.Length))];
                    l.H = nh;
                    l.Bias = MakeBias(new Random(b.GetHashCode()), n);
                }
                l.L = L; l.R = R; l.T = T;
                return true;
            }
            catch (Exception) { return false; }
        }

        bool Init(Ledge l)
        {
            l.H = new double[0];
            l.L = l.R = 0;
            if (!Measure(l)) return false;
            double w = l.R - l.L;
            if (!l.Circle && w > ActualWidth * 0.97) return false;
            l.H = new double[Math.Max(8, Math.Min(90, (int)(w / Slice)))];
            l.Bias = MakeBias(rnd, l.H.Length);
            return true;
        }

        // finds what snow can lie on: rounded boxes with a fill, and the countdown ring
        void Scan()
        {
            foreach (Ledge l in order) l.Seen = l.Floor;
            try { Walk(scanRoot, null, 0); } catch (Exception) { }
            DateTime now = DateTime.Now;
            for (int i = order.Count - 1; i >= 0; i--)
                if (!order[i].Seen) { Ledge l = order[i]; l.DiedAt = now; dead.Add(l); ledges.Remove(l.E); order.RemoveAt(i); }
            for (int i = dead.Count - 1; i >= 0; i--)
                if ((now - dead[i].DiedAt).TotalSeconds > 1.5) { Release(dead[i], 1.0); dead.RemoveAt(i); }
        }

        void Walk(DependencyObject d, ScrollViewer sv, int depth)
        {
            if (depth > 60) return;   // (no cap on the walk itself: ledges that already exist must be marked as seen every time)
            UIElement ue = d as UIElement;
            if (ue != null && (!ue.IsVisible || ue.Opacity < 0.1)) return;
            ScrollViewer s2 = d as ScrollViewer;
            if (s2 != null) sv = s2;
            FrameworkElement fe = d as FrameworkElement;
            bool card = false, ring = false;
            Border b = d as Border;
            if (b != null && b.ActualWidth >= 90 && b.ActualHeight >= 34 && b.CornerRadius.TopLeft >= 5 && b.Background != null)
            {
                SolidColorBrush sb = b.Background as SolidColorBrush;
                card = sb == null || sb.Color.A > 30;
            }
            else if (d is RingMeter && fe.ActualWidth >= 80) ring = true;
            if (card || ring)
            {
                Ledge l;
                if (ledges.TryGetValue(fe, out l)) l.Seen = true;
                else if (order.Count < 160)
                {
                    l = new Ledge();
                    l.E = fe; l.SV = sv; l.Circle = ring;
                    if (Init(l))
                    {
                        // a card that was just rebuilt in the same place keeps the snow (and the age) of the one it replaced
                        for (int i = dead.Count - 1; i >= 0; i--)
                        {
                            Ledge o = dead[i];
                            if (o.Circle == l.Circle && Math.Abs(o.L - l.L) < 8 && Math.Abs(o.R - l.R) < 8 && Math.Abs(o.T - l.T) < 8 && o.H.Length == l.H.Length)
                            { l.H = o.H; l.Bias = o.Bias; l.Born = o.Born; dead.RemoveAt(i); break; }
                        }
                        l.Seen = true; ledges[fe] = l; order.Add(l);
                    }
                }
            }
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), sv, depth + 1);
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
                if (h == null || h.Length == 0) continue;
                double mx = 0;
                for (int i = 0; i < h.Length; i++) if (h[i] > mx) mx = h[i];
                if (mx < 0.2) continue;
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    double step = (l.R - l.L) / h.Length;
                    List<Point> up = new List<Point>(), down = new List<Point>();
                    for (int i = 0; i < h.Length; i++)
                    {
                        double x = l.L + step * (i + 0.5);
                        double a = h[i], bb = i > 0 ? h[i - 1] : h[i], c = i < h.Length - 1 ? h[i + 1] : h[i];
                        double hh = (a * 2 + bb + c) / 4;
                        double top = Top(l, x);
                        up.Add(new Point(x, top + 0.5 - hh));
                        down.Add(new Point(x, top + (l.Floor ? 4 : 1.5)));
                    }
                    ctx.BeginFigure(down[0], true, true);
                    ctx.PolyLineTo(up, true, true);
                    down.Reverse();
                    ctx.PolyLineTo(down, true, true);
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
