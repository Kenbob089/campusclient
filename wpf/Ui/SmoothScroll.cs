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

        sealed class Glide { public double Target, Last, Rate; }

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
            if (!had) { g = new Glide(); g.Last = sv.VerticalOffset; moving[sv] = g; }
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
                double next = g.Last + (target - g.Last) * (1 - Math.Exp(-g.Rate * dt));
                if (Math.Abs(target - next) < 0.6) { next = target; done.Add(sv); }
                g.Last = next;
                sv.ScrollToVerticalOffset(next);
            }
            foreach (ScrollViewer sv in done) moving.Remove(sv);
            if (moving.Count == 0) { CompositionTarget.Rendering -= Frame; hooked = false; }
        }
    }
}
