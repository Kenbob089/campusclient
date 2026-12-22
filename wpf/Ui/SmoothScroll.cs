using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CampusMidnight
{
    // WPF moves a list a fixed 48 px for every wheel message, however small, so a trackpad races along in jerks. This moves by the
    // amount the wheel or fingers actually report, a little slower than before, and glides to the new position like a web browser.
    static class SmoothScroll
    {
        const double PerUnit = 0.6;        // pixels for one wheel unit on a trackpad
        const double PerNotch = 84;        // pixels for one click of a mouse wheel

        sealed class Glide { public double Target, Pos, Last, Rate, Pixel; }

        static int movedAt = -100000;
        // true while a list is moving or has just stopped: hover effects stay still so things don't bob as they pass the pointer
        public static bool Scrolling { get { return moving.Count > 0 || unchecked(Environment.TickCount - movedAt) < 200; } }

        // how many screen pixels one scroll unit covers (display scaling and Noctua's zoom)
        static double PixelsPerUnit(ScrollViewer sv)
        {
            try
            {
                PresentationSource src = PresentationSource.FromVisual(sv);
                Visual root = src.RootVisual;
                Rect r = sv.TransformToAncestor(root).TransformBounds(new Rect(0, 0, 100, 100));
                double px = src.CompositionTarget.TransformToDevice.M22 * r.Height / 100;
                return px > 0.1 ? px : 1;
            }
            catch (Exception) { return 1; }
        }

        static readonly Dictionary<ScrollViewer, Glide> moving = new Dictionary<ScrollViewer, Glide>();
        static TimeSpan lastFrame;
        static bool hooked;

        public static void Install()
        {
            EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(Wheel));
        }

        static void Wheel(object sender, MouseWheelEventArgs e)
        {
            ScrollViewer sv = sender as ScrollViewer;
            // lists that scroll by whole items keep their own behaviour
            if (sv == null || e.Handled || e.Delta == 0 || sv.CanContentScroll || sv.ScrollableHeight <= 0.5) return;
            Glide g;
            bool had = moving.TryGetValue(sv, out g);
            double from = had ? g.Target : sv.VerticalOffset;
            bool notch = e.Delta % 120 == 0;
            double step = notch ? e.Delta / 120.0 * PerNotch : e.Delta * PerUnit;
            double to = Math.Max(0, Math.Min(sv.ScrollableHeight, from - step));
            if (Math.Abs(to - from) < 0.01) return;      // at the end: an outer list may take it
            e.Handled = true;
            if (!had) { g = new Glide(); g.Last = g.Pos = sv.VerticalOffset; g.Pixel = PixelsPerUnit(sv); moving[sv] = g; }
            movedAt = Environment.TickCount;
            g.Target = to;
            g.Rate = notch ? 16 : 30;                    // fingers are followed closely, wheel clicks are eased more
            if (!hooked) { hooked = true; lastFrame = TimeSpan.Zero; CompositionTarget.Rendering += Frame; }
        }

        static void Frame(object sender, EventArgs e)
        {
            TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
            if (now == lastFrame) return;
            double dt = lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Min(0.05, (now - lastFrame).TotalSeconds);
            lastFrame = now;
            List<ScrollViewer> done = new List<ScrollViewer>();
            foreach (KeyValuePair<ScrollViewer, Glide> kv in moving)
            {
                ScrollViewer sv = kv.Key; Glide g = kv.Value;
                // moved by something else (the scroll bar, a page jumping to the top): let go
                if (!sv.IsVisible || Math.Abs(sv.VerticalOffset - g.Last) > 2) { done.Add(sv); continue; }
                double target = Math.Min(g.Target, sv.ScrollableHeight);
                g.Pos += (target - g.Pos) * (1 - Math.Exp(-g.Rate * dt));
                if (Math.Abs(target - g.Pos) < 0.6) { g.Pos = target; done.Add(sv); }
                // text and cards are snapped to screen pixels one by one, so a part-pixel position makes them jitter against each other
                double next = Math.Min(sv.ScrollableHeight, Math.Round(g.Pos * g.Pixel) / g.Pixel);
                movedAt = Environment.TickCount;
                if (Math.Abs(next - g.Last) < 0.001) continue;
                g.Last = next;
                sv.ScrollToVerticalOffset(next);
                sv.UpdateLayout();
            }
            foreach (ScrollViewer sv in done) moving.Remove(sv);
            if (moving.Count == 0) { CompositionTarget.Rendering -= Frame; hooked = false; }
        }
    }
}
