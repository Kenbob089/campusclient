using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    // Falling snow over the whole window. Snow settles on the top of cards, on the countdown ring, and along the bottom of the window
    // once the page has been still for a while. Each pile is a row of heights stored on the thing it lies on: a landing flake leaves a small
    // heap, heaps that are too steep slide (so they merge into smooth mounds with tapered ends), snow drapes over rounded corners and drops off
    // the ends, and it falls with gravity when the thing moves fast or leaves the screen. Only cards you can actually see collect snow.
    sealed class SnowLayer : FrameworkElement
    {
        class Flake { public double X, Y, Vx, Vy, V, R, Phase, Sway; public int Shade; }
        class Ledge
        {
            public FrameworkElement E;         // null for the bottom of the window
            public ScrollViewer SV;
            public bool Circle, Floor;
            public double[] H;                 // snow height in px for each slice
            public double[] Bias;              // how deep this spot can get (0..1), so no two piles look alike
            public double L, R, T;             // the stretch that holds snow, in this layer's coordinates
            public double CardL, CardR, Round; // cards: outer edges and corner radius
            public double Cx, Cy, Rad;         // the ring
            public double PrevL, PrevT, Vx, Vy;
            public DateTime VAt, GoneAt;
            public bool Fresh = true, Seen, LeftView, Hidden;   // Hidden: something lies over it
        }

        readonly List<Flake> flakes = new List<Flake>();   // the snow in the air
        readonly List<Flake> bits = new List<Flake>();     // clumps that fell off: real gravity
        readonly Dictionary<FrameworkElement, Ledge> ledges = new Dictionary<FrameworkElement, Ledge>();
        readonly List<Ledge> order = new List<Ledge>();
        readonly List<Ledge> gone = new List<Ledge>();     // vanished a moment ago: a page that rebuilds its cards keeps its snow
        readonly Random rnd = new Random();
        readonly FrameworkElement scanRoot;
        readonly Brush[] shades, shadesLight;
        readonly Brush pileDark, pileLight;
        readonly Pen edgeLight;
        DateTime last = DateTime.Now, lastScan = DateTime.MinValue, lastMove = DateTime.Now;
        bool on, pile = true;
        Ledge floor;
        const double Slice = 3, FloorSlice = 5, MaxCard = 13, MaxFloor = 26, FloorWait = 15, Repose = 0.5;

        public SnowLayer(FrameworkElement scanRoot)
        {
            this.scanRoot = scanRoot;
            IsHitTestVisible = false;
            byte[] al = new byte[] { 120, 160, 200, 235 };
            shades = new Brush[4]; shadesLight = new Brush[4];
            for (int i = 0; i < 4; i++)
            {
                SolidColorBrush b = new SolidColorBrush(Color.FromArgb(al[i], 255, 255, 255)); b.Freeze(); shades[i] = b;
                SolidColorBrush c = new SolidColorBrush(Color.FromArgb((byte)(al[i] + 15 > 255 ? 255 : al[i] + 15), 225, 236, 250)); c.Freeze(); shadesLight[i] = c;
            }
            LinearGradientBrush pd = new LinearGradientBrush(Color.FromRgb(255, 255, 255), Color.FromRgb(214, 226, 246), 90); pd.Freeze(); pileDark = pd;
            LinearGradientBrush pl = new LinearGradientBrush(Color.FromRgb(255, 255, 255), Color.FromRgb(232, 240, 252), 90); pl.Freeze(); pileLight = pl;
            Pen pn = new Pen(new SolidColorBrush(Color.FromArgb(150, 140, 165, 196)), 1); pn.LineJoin = PenLineJoin.Round; pn.Freeze(); edgeLight = pn;
        }

        public void SetOn(bool v, bool piling)
        {
            if (piling != pile)
            {
                pile = piling;
                if (!pile) Shake();
            }
            if (v == on) return;
            on = v;
            if (on) { last = DateTime.Now; lastMove = DateTime.Now; lastScan = DateTime.MinValue; CompositionTarget.Rendering += Tick; }
            else { CompositionTarget.Rendering -= Tick; flakes.Clear(); bits.Clear(); ledges.Clear(); order.Clear(); gone.Clear(); floor = null; InvalidateVisual(); }
        }

        // a new page or full screen: the snow that lay on the old things falls off and the new ones start bare
        public void Shake()
        {
            foreach (Ledge l in order) if (!l.Floor && !l.Hidden) Release(l, 1.0);
            foreach (Ledge l in gone) Release(l, 1.0);
            ledges.Clear();
            order.Clear();
            gone.Clear();
            floor = null;
            lastMove = DateTime.Now;
            lastScan = DateTime.MinValue;
            InvalidateVisual();     // the old piles must not stay painted for even a frame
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

        static int Bin(Ledge l, double x)
        {
            int b = (int)((x - l.L) / Math.Max(1, l.R - l.L) * l.H.Length);
            return b < 0 ? 0 : (b >= l.H.Length ? l.H.Length - 1 : b);
        }

        // the bare surface under the snow at x: flat on a card, curving down at rounded corners and on the ring
        static double Top(Ledge l, double x)
        {
            if (l.Circle)
            {
                double dx = x - l.Cx;
                return l.Cy - Math.Sqrt(Math.Max(0, l.Rad * l.Rad - dx * dx));
            }
            if (l.Floor || l.Round <= 0) return l.T;
            double d = Math.Min(x - l.CardL, l.CardR - x);
            if (d >= l.Round) return l.T;
            double k = l.Round - Math.Max(0, d);
            return l.T + l.Round - Math.Sqrt(Math.Max(0, l.Round * l.Round - k * k));
        }

        static double[] MakeBias(Random r, int n)
        {
            double a = r.NextDouble() * 6.28, b = r.NextDouble() * 6.28, f1 = 2 + r.NextDouble() * 2, f2 = 5 + r.NextDouble() * 5;
            double[] v = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Math.Max(1, n - 1);
                v[i] = Math.Max(0, Math.Min(1, 0.5 + 0.32 * Math.Sin(a + t * f1 * 6.28) + 0.22 * Math.Sin(b + t * f2 * 6.28)));
            }
            return v;
        }

        // how deep slice i may get
        static double Cap(Ledge l, int i)
        {
            double cap = (l.Floor ? MaxFloor : MaxCard) * (0.6 + 0.4 * l.Bias[i]);
            if (l.Circle)
            {
                double x = l.L + (i + 0.5) * (l.R - l.L) / l.H.Length;
                double q = (x - l.Cx) / (0.66 * l.Rad);
                cap *= Math.Max(0, 1 - q * q);   // thick on top of the ring, nothing down the steep sides
            }
            return cap;
        }

        // a flake that lands becomes a small soft heap
        void Add(Ledge l, double x, double area)
        {
            int n = l.H.Length, b = Bin(l, x);
            double step = (l.R - l.L) / n;
            int reach = l.Floor ? 3 : 4;
            double total = (reach + 1) * step;   // the sum of the heap's weights, in pixels
            for (int d = -reach; d <= reach; d++)
            {
                int i = b + d;
                if (i < 0 || i >= n) continue;
                double w = 0.5 * (1 + Math.Cos(Math.PI * d / (reach + 1)));
                double room = Cap(l, i) - l.H[i];
                if (room > 0) l.H[i] += Math.Min(room, area * w / total);
            }
        }

        // the snow on a ledge comes off as clumps; part is how much of it, 1 = all
        void Release(Ledge l, double part)
        {
            if (l.H == null || l.H.Length == 0) return;
            double step = (l.R - l.L) / l.H.Length, carry = 0;
            for (int i = 0; i < l.H.Length; i++)
            {
                double take = l.H[i] * Math.Min(1, part);
                l.H[i] -= take;
                carry += take * step;             // snow in px², turned into clumps of about 26 px²
                while (carry >= 14 && bits.Count < 420)
                {
                    carry -= 14;
                    Flake f = new Flake();
                    f.X = l.L + (i + rnd.NextDouble()) * step;
                    f.Y = Top(l, f.X) - take * rnd.NextDouble();
                    f.R = 1.2 + rnd.NextDouble() * 2.2;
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
            if (dt < 0.012) return;   // never work more than about 80 times a second
            last = now;
            int want = (int)Math.Max(45, Math.Min(150, ActualWidth * ActualHeight / 13000));
            while (flakes.Count < want) flakes.Add(NewFlake(true));
            while (flakes.Count > want) flakes.RemoveAt(flakes.Count - 1);
            if (pile)
            {
                // look again quickly while something is being rebuilt or covered, so its snow never blinks
                bool waiting = gone.Count > 0;
                if (!waiting) foreach (Ledge l in order) if (l.Hidden) { waiting = true; break; }
                if ((now - lastScan).TotalMilliseconds > (waiting ? 90 : 600)) { lastScan = now; Scan(now); }
                UpdateLedges(dt, now);
                // something went away: hand its snow to the thing that replaced it in this same frame, or let it fall right now
                if (gone.Count > 0)
                {
                    lastScan = now; Scan(now);
                    foreach (Ledge l in gone) if (!l.Hidden) Release(l, 1.0);
                    gone.Clear();
                }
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
                bool landed = pile && Land(f, py, now, 10 + f.R * 6);
                if (landed || f.Y > ActualHeight + 8 || f.X < -12 || f.X > ActualWidth + 12) flakes[i] = NewFlake(false);
            }

            // clumps: gravity pulls them down faster and faster, and they can settle on whatever is below
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                Flake f = bits[i];
                double py = f.Y;
                f.Vy = Math.Min(950, f.Vy + 1500 * dt);
                f.Vx *= Math.Max(0, 1 - 0.6 * dt);
                f.Y += f.Vy * dt;
                f.X += f.Vx * dt;
                bool done = f.Y > ActualHeight + 10 || f.X < -20 || f.X > ActualWidth + 20;
                if (!done && pile && f.Vy > 0) done = Land(f, py, now, 8 + f.R * 6);
                if (done) bits.RemoveAt(i);
            }
            InvalidateVisual();
        }

        // did this flake cross the top of a pile since the last step? Then it becomes part of it
        bool Land(Flake f, double py, DateTime now, double area)
        {
            for (int k = 0; k < order.Count; k++)
            {
                Ledge l = order[k];
                if (l.Hidden || l.H.Length == 0 || f.X < l.L || f.X > l.R) continue;
                if (l.Floor && (now - lastMove).TotalSeconds < FloorWait) continue;
                double sy = Top(l, f.X) - l.H[Bin(l, f.X)];
                if (py < sy && f.Y >= sy)
                {
                    int i = Bin(l, f.X);
                    if (l.H[i] >= Cap(l, i) - 0.3) continue;   // full here: the flake drifts on past
                    Add(l, f.X, area);
                    return true;
                }
            }
            return false;
        }

        void UpdateLedges(double dt, DateTime now)
        {
            for (int idx = order.Count - 1; idx >= 0; idx--)
            {
                Ledge l = order[idx];
                if (l.Floor)
                {
                    if ((now - lastMove).TotalSeconds < 1.5)
                        for (int i = 0; i < l.H.Length; i++) l.H[i] *= Math.Max(0, 1 - 1.5 * dt);   // things are moving: the drift blows away
                }
                else
                {
                    if (!IsSurface(l))
                    {
                        // still there but no longer a solid thing (the pointer left a row): the snow drops at once
                        ledges.Remove(l.E); order.RemoveAt(idx);
                        if (!l.Hidden) Release(l, 1.0);
                        continue;
                    }
                    if (!Measure(l))
                    {
                        ledges.Remove(l.E); order.RemoveAt(idx);
                        if (l.LeftView) { if (!l.Hidden) Release(l, 1.0); }   // scrolled out of view: the snow falls
                        else { l.GoneAt = now; gone.Add(l); lastScan = DateTime.MinValue; }   // hidden or replaced: it may only have been rebuilt
                        continue;
                    }
                    if (l.Fresh) { l.Fresh = false; l.PrevL = l.L; l.PrevT = l.T; l.VAt = now; }
                    else
                    {
                        // speed is taken over at least 70 ms, so a rounding wobble between two frames can't look like a fast scroll
                        double span = (now - l.VAt).TotalSeconds;
                        if (span >= 0.07)
                        {
                            l.Vx = (l.L - l.PrevL) / span;
                            l.Vy = (l.T - l.PrevT) / span;
                            l.PrevL = l.L; l.PrevT = l.T; l.VAt = now;
                        }
                    }
                    double speed = Math.Sqrt(l.Vx * l.Vx + l.Vy * l.Vy);
                    if (speed > 90) lastMove = now;
                    if (speed > 380 && !l.Hidden) Release(l, Math.Min(0.12, (speed - 380) / 6000));   // shaken: some of it flies off
                }
                Settle(l, dt);
            }
        }

        // loose snow slides until no slope is steeper than it can hold; at the ends of a card there is nothing to hold it, so it drops off
        void Settle(Ledge l, double dt)
        {
            double[] h = l.H;
            if (h.Length < 2) return;
            double step = (l.R - l.L) / h.Length, hold = Repose * step, move = Math.Min(0.4, dt * 22);
            bool any = false;
            for (int i = 0; i < h.Length; i++) if (h[i] > 0) { any = true; break; }
            if (!any) return;
            for (int i = 0; i < h.Length - 1; i++)
            {
                double d = h[i] - h[i + 1];
                if (d > hold) { double m = (d - hold) * move; h[i] -= m; h[i + 1] += m; }
                else if (-d > hold) { double m = (-d - hold) * move; h[i] += m; h[i + 1] -= m; }
            }
            if (!l.Floor)
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : h.Length - 1;
                    if (h[i] <= hold * 2) continue;
                    double shed = (h[i] - hold * 2) * Math.Min(1, dt * 3);
                    h[i] -= shed;
                    if (rnd.NextDouble() < shed * step * 0.08 && bits.Count < 420)
                    {
                        Flake f = new Flake();
                        f.X = e == 0 ? l.L - 1 : l.R + 1;
                        f.Y = Top(l, e == 0 ? l.L : l.R) - h[i];
                        f.R = 1.2 + rnd.NextDouble() * 1.3;
                        f.Vx = (e == 0 ? -1 : 1) * (10 + rnd.NextDouble() * 24);
                        f.Vy = 8; f.Shade = 2;
                        bits.Add(f);
                    }
                }
            for (int i = 0; i < h.Length; i++) if (h[i] > 0) h[i] = Math.Max(0, h[i] - 0.015 * dt);   // a very slow melt
        }

        // false only for a thing that is on screen but has stopped being solid (hover highlights)
        static bool IsSurface(Ledge l)
        {
            if (l.Circle) return true;
            Border b = (Border)l.E;
            if (!b.IsVisible || PresentationSource.FromVisual(b) == null) return true;   // gone altogether: handled as a rebuild
            if (b.Opacity < 0.1 || b.Background == null) return false;
            SolidColorBrush sb = b.Background as SolidColorBrush;
            return sb == null || sb.Color.A > 30;
        }

        static double[] Stretch(double[] old, int n)
        {
            double[] v = new double[n];
            for (int i = 0; i < n && old.Length > 0; i++) v[i] = old[Math.Min(old.Length - 1, (int)((double)i / n * old.Length))];
            return v;
        }

        // where the ledge is now; false when it is gone, hidden or out of view
        bool Measure(Ledge l)
        {
            l.LeftView = false;
            try
            {
                FrameworkElement b = l.E;
                if (!b.IsVisible || b.Opacity < 0.1 || PresentationSource.FromVisual(b) == null) return false;
                GeneralTransform gt = b.TransformToVisual(this);
                Point p0 = gt.Transform(new Point(0, 0));
                Point p1 = gt.Transform(new Point(b.ActualWidth, 0));
                double scale = Math.Abs((p1.X - p0.X) / Math.Max(1, b.ActualWidth));
                double left, right, top;
                if (l.Circle)
                {
                    Point c = gt.Transform(new Point(b.ActualWidth / 2, b.ActualHeight / 2));
                    l.Cx = c.X; l.Cy = c.Y; l.Rad = Math.Min(b.ActualWidth, b.ActualHeight) / 2 * scale;
                    if (l.Rad < 30) return false;
                    left = c.X - 0.66 * l.Rad; right = c.X + 0.66 * l.Rad; top = c.Y - l.Rad;
                }
                else
                {
                    l.CardL = p0.X; l.CardR = p1.X;
                    l.Round = Math.Min(((Border)b).CornerRadius.TopLeft, b.ActualHeight / 2) * scale;
                    left = p0.X + l.Round * 0.3; right = p1.X - l.Round * 0.3; top = p0.Y;   // snow drapes a little way over round corners
                }
                if (right - left < 40) return false;
                bool away = top < 10 || top > ActualHeight - 24 || left > ActualWidth || right < 0;
                if (!away && l.SV != null)
                {
                    Rect vr = l.SV.TransformToVisual(this).TransformBounds(new Rect(0, 0, l.SV.ActualWidth, l.SV.ActualHeight));
                    away = top < vr.Top + 1 || top > vr.Bottom - 4 || right < vr.Left || left > vr.Right;
                }
                if (away) { l.LeftView = true; return false; }
                if (l.H.Length > 0 && Math.Abs((right - left) - (l.R - l.L)) > 2)
                {
                    int n = Slices(right - left);
                    if (n != l.H.Length) { l.H = Stretch(l.H, n); l.Bias = Stretch(l.Bias, n); }   // resized: spread the snow over the new width
                }
                l.L = left; l.R = right; l.T = top;
                return true;
            }
            catch (Exception) { return false; }
        }

        // a list has just scrolled: move the piles with it before this frame is drawn
        public void Follow()
        {
            if (!on) return;
            foreach (Ledge l in order) if (!l.Floor) Measure(l);
            InvalidateVisual();
        }

        static int Slices(double width) { return Math.Max(8, Math.Min(420, (int)(width / Slice))); }

        // can this be seen? A card behind full screen, a panel or another page must not collect snow (it would float over whatever covers it)
        bool Uncovered(Ledge l)
        {
            try
            {
                FrameworkElement b = l.E;
                Point[] at;
                if (l.Circle)
                {
                    double cx = b.ActualWidth / 2, cy = b.ActualHeight / 2, r = Math.Min(cx, cy) - 4;
                    at = new Point[] { new Point(cx, cy - r), new Point(cx - r * 0.5, cy - r * 0.866), new Point(cx + r * 0.5, cy - r * 0.866) };
                }
                else at = new Point[] { new Point(b.ActualWidth * 0.2, 3), new Point(b.ActualWidth * 0.5, 3), new Point(b.ActualWidth * 0.8, 3) };
                int seen = 0;
                foreach (Point p in at)
                {
                    DependencyObject hit = scanRoot.InputHitTest(b.TranslatePoint(p, scanRoot)) as DependencyObject;
                    while (hit != null && hit != b)
                        hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
                    if (hit == b) seen++;
                }
                return seen >= 2;
            }
            catch (Exception) { return false; }
        }

        // finds what snow can lie on: rounded boxes with a fill that are really on screen, the countdown ring, and the bottom of the window
        void Scan(DateTime now)
        {
            foreach (Ledge l in order) l.Seen = l.Floor;
            try { Walk(scanRoot, null, 0, now); } catch (Exception) { }
            for (int i = order.Count - 1; i >= 0; i--)
                if (!order[i].Seen) { Ledge l = order[i]; l.GoneAt = now; gone.Add(l); ledges.Remove(l.E); order.RemoveAt(i); }
            double w = ActualWidth;
            if (floor == null) { floor = new Ledge(); floor.Floor = true; floor.H = new double[0]; floor.Bias = new double[0]; order.Add(floor); }
            int n = Math.Max(20, Math.Min(480, (int)(w / FloorSlice)));
            if (floor.H.Length != n) { floor.H = Stretch(floor.H, n); floor.Bias = MakeBias(rnd, n); }
            floor.L = 0; floor.R = w; floor.T = ActualHeight;
            // the floor is checked last, so a card right at the bottom wins
            order.Remove(floor); order.Add(floor);
        }

        void Walk(DependencyObject d, ScrollViewer sv, int depth, DateTime now)
        {
            if (depth > 60) return;
            UIElement ue = d as UIElement;
            if (ue != null && (!ue.IsVisible || ue.Opacity < 0.1)) return;
            ScrollViewer s2 = d as ScrollViewer;
            if (s2 != null) sv = s2;
            FrameworkElement target = null;
            bool ring = false;
            Border b = d as Border;
            if (b != null)
            {
                if (b.ActualWidth >= 90 && b.ActualHeight >= 34 && b.CornerRadius.TopLeft >= 5 && b.Background != null && b.ActualWidth < ActualWidth * 0.97)
                {
                    SolidColorBrush sb = b.Background as SolidColorBrush;
                    if (sb == null || sb.Color.A > 30) target = b;
                }
            }
            else if (d is RingMeter && ((RingMeter)d).ActualWidth >= 80) { target = (RingMeter)d; ring = true; }
            if (target != null)
            {
                Ledge l;
                if (ledges.TryGetValue(target, out l))
                {
                    l.Seen = true; l.Hidden = !Uncovered(l);   // covered snow is kept, just not shown
                }
                else if (ledges.Count < 120)
                {
                    l = new Ledge();
                    l.E = target; l.SV = sv; l.Circle = ring; l.H = new double[0]; l.Bias = new double[0];
                    if (Measure(l) && Uncovered(l))
                    {
                        int n = Slices(l.R - l.L);
                        l.H = new double[n]; l.Bias = MakeBias(rnd, n); l.Seen = true;
                        // a card that was just rebuilt in about the same place keeps the snow of the one it replaced
                        int best = -1; double near = 40;
                        for (int i = 0; i < gone.Count; i++)
                        {
                            Ledge o = gone[i];
                            if (o.Circle != l.Circle || Math.Abs((o.R - o.L) - (l.R - l.L)) > 16) continue;
                            double off = Math.Abs(o.L - l.L) + Math.Abs(o.T - l.T);
                            if (off < near) { near = off; best = i; }
                        }
                        if (best >= 0) { l.H = Stretch(gone[best].H, n); l.Bias = Stretch(gone[best].Bias, n); gone.RemoveAt(best); }
                        ledges[target] = l; order.Add(l);
                    }
                }
            }
            int count = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < count; i++) Walk(VisualTreeHelper.GetChild(d, i), sv, depth + 1, now);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!on) return;
            bool dark = Theme.Dark;
            foreach (Ledge l in order) if (!l.Hidden) DrawPile(dc, l, dark);
            Brush[] sh = dark ? shades : shadesLight;
            foreach (Flake f in flakes) dc.DrawEllipse(sh[f.Shade], null, new Point(f.X, f.Y), f.R, f.R);
            foreach (Flake f in bits) dc.DrawEllipse(sh[f.Shade], null, new Point(f.X, f.Y), f.R, f.R);
        }

        // only the places that have snow are drawn, each as its own mound: a bare stretch shows nothing at all
        void DrawPile(DrawingContext dc, Ledge l, bool dark)
        {
            double[] h = l.H;
            int n = h.Length;
            if (n < 2) return;
            double step = (l.R - l.L) / n;
            double[] s = new double[n];
            for (int i = 0; i < n; i++) s[i] = (h[Math.Max(0, i - 1)] + 2 * h[i] + h[Math.Min(n - 1, i + 1)]) / 4;
            int a = 0;
            while (a < n)
            {
                if (s[a] < 0.35) { a++; continue; }
                int z = a;
                while (z < n && s[z] >= 0.35) z++;
                double x0 = l.L + a * step, x1 = l.L + z * step;
                List<Point> up = new List<Point>();
                up.Add(new Point(x0, Top(l, x0)));
                for (int i = a; i < z; i++)
                {
                    double x = l.L + (i + 0.5) * step;
                    up.Add(new Point(x, Top(l, x) - s[i]));
                }
                up.Add(new Point(x1, Top(l, x1)));

                StreamGeometry fill = new StreamGeometry(), edge = new StreamGeometry();
                using (StreamGeometryContext c = fill.Open())
                {
                    c.BeginFigure(up[0], true, true);
                    Curve(c, up);
                    // back along the surface underneath, following rounded corners and the ring
                    for (int i = z - 1; i >= a; i--)
                    {
                        double x = l.L + (i + 0.5) * step;
                        c.LineTo(new Point(x, Top(l, x) + 1), false, false);
                    }
                }
                fill.Freeze();
                dc.DrawGeometry(dark ? pileDark : pileLight, null, fill);
                if (!dark)
                {
                    using (StreamGeometryContext c = edge.Open()) { c.BeginFigure(up[0], false, false); Curve(c, up); }
                    edge.Freeze();
                    dc.DrawGeometry(null, edgeLight, edge);   // on a light page the top gets a soft outline (never the bottom)
                }
                a = z;
            }
        }

        static void Curve(StreamGeometryContext c, List<Point> p)
        {
            for (int i = 1; i < p.Count - 1; i++)
                c.QuadraticBezierTo(p[i], new Point((p[i].X + p[i + 1].X) / 2, (p[i].Y + p[i + 1].Y) / 2), true, true);
            c.LineTo(p[p.Count - 1], true, true);
        }
    }
}
