using System;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CampusMidnight
{
    // In the tray only reminders and update checks are needed, so the page on screen is put away and memory is handed back to
    // Windows. The data stays loaded, so opening the window again draws the page at once.
    sealed partial class MainWindow
    {
        bool light;                 // the page is put away
        double lightScroll;
        string lightView = "";
        DispatcherTimer lightTimer;

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        void InitTrim()
        {
            lightTimer = new DispatcherTimer();
            lightTimer.Interval = TimeSpan.FromSeconds(4);     // not for a window that comes straight back
            lightTimer.Tick += delegate
            {
                if (IsVisible) { lightTimer.Stop(); return; }
                Lighten();
                lightTimer.Interval = TimeSpan.FromMinutes(5);  // again now and then, after refreshes and update checks
            };
            IsVisibleChanged += delegate
            {
                if (IsVisible) Wake();
                else { lightTimer.Interval = TimeSpan.FromSeconds(4); lightTimer.Start(); }
            };
        }

        void Lighten()
        {
            try
            {
                // full screen, a half-finished schedule and an update in progress are left exactly as they are
                if (!light && pageHost != null && api != null && !fsOn && !updApplying && view != "setup")
                {
                    ScrollViewer sv = pageHost.Content as ScrollViewer;
                    lightScroll = sv != null ? sv.VerticalOffset : 0;
                    lightView = view;
                    light = true;
                    heroRing = null; heroLeft = null; heroEnd = null; heroBar = null; stripHost = null; livePlan = null; stripRight = null; stripMeter = null; heroMeter = null;
                    pageHost.Content = null;
                }
                if (snow != null) snow.SetOn(false, false);
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect();
                SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
            }
            catch (Exception ex) { Log.Write("memory trim: " + ex.Message); }
        }

        void Wake()
        {
            if (lightTimer != null) lightTimer.Stop();
            ApplySnow();
            if (!light) return;
            light = false;
            ShowView(false);
            ScrollViewer sv = pageHost != null ? pageHost.Content as ScrollViewer : null;
            if (sv != null && lightScroll > 0 && view == lightView) { pageHost.UpdateLayout(); sv.ScrollToVerticalOffset(lightScroll); }
        }
    }
}
