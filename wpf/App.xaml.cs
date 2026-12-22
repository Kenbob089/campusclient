using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace CampusMidnight
{
    public partial class App : Application
    {
        Mutex mutex;
        EventWaitHandle showEvt;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int pid);

        // a second launch asks the running copy to show itself, then quits
        static void SignalRunning()
        {
            try
            {
                AllowSetForegroundWindow(-1);
                EventWaitHandle.OpenExisting("CampusMidnight.Show").Set();
            }
            catch (Exception) { }
        }

        void ListenForSecondLaunch(MainWindow w)
        {
            try
            {
                showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, "CampusMidnight.Show");
                Thread t = new Thread(delegate()
                {
                    while (true)
                    {
                        try { showEvt.WaitOne(); } catch (Exception) { return; }
                        try { w.Dispatcher.BeginInvoke(new Action(delegate { w.BringToFront(); })); } catch (Exception) { return; }
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
            catch (Exception) { }
        }

        // shows the error and saves it to %APPDATA%\Noctua\crash.txt so a failure is never silent
        static void Report(Exception ex)
        {
            string where = "";
            try
            {
                where = Disk.At("crash.txt");
                File.WriteAllText(where, DateTime.Now.ToString("F") + "\r\n\r\n" + ex.ToString());
            }
            catch (Exception) { }
            try
            {
                MessageBox.Show("Noctua hit a problem:\n\n" + ex.Message + (where.Length > 0 ? "\n\nDetails were saved to:\n" + where : ""),
                    "Noctua", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception) { }
        }

        // the hint is moved to exactly where the first typed letter lands (measured from the real caret position)
        static void AlignHint(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Windows.Controls.TextBox tb = sender as System.Windows.Controls.TextBox;
                if (tb == null || tb.Template == null) return;
                tb.Dispatcher.BeginInvoke(new Action(delegate { DoAlign(tb); }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception) { }
        }

        static void DoAlign(System.Windows.Controls.TextBox tb)
        {
            try
            {
                if (!tb.IsLoaded) return;
                System.Windows.Controls.TextBlock ph = tb.Template.FindName("ph", tb) as System.Windows.Controls.TextBlock;
                if (ph == null) return;
                ph.Margin = new Thickness(0);
                ph.Visibility = Visibility.Visible;          // must be laid out to be measured
                tb.UpdateLayout();
                Rect r = tb.GetRectFromCharacterIndex(0);
                Point origin = ph.TranslatePoint(new Point(0, 0), tb);
                ph.ClearValue(UIElement.VisibilityProperty);  // the template decides again
                if (r.IsEmpty || double.IsInfinity(r.Left) || double.IsNaN(r.Left) || double.IsNaN(origin.X)) return;
                double dx = r.Left - origin.X;
                if (Math.Abs(dx) > 40 || dx < 0) dx = 0;
                ph.Margin = new Thickness(dx, 0, 0, 0);   // sideways only: the hint is already centred up and down
            }
            catch (Exception) { }
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        protected override void OnStartup(StartupEventArgs e)
        {
            // started by an update: wait for the old copy to finish closing
            int waitPid = 0;
            string[] av = e.Args ?? new string[0];
            for (int i = 0; i < av.Length; i++)
            {
                if (av[i] == "--updated") Updater.JustUpdated = true;
                else if (av[i] == "--hidden") Updater.StartHidden = true;
                else if (av[i] == "--min") Updater.StartMin = true;
                else if (av[i] == "--wait" && i + 1 < av.Length) int.TryParse(av[i + 1], out waitPid);
            }
            if (waitPid > 0)
            {
                try { System.Diagnostics.Process.GetProcessById(waitPid).WaitForExit(20000); } catch (Exception) { }
            }
            bool created;
            mutex = new Mutex(true, "CampusMidnight.SingleInstance", out created);
            if (!created && Updater.JustUpdated)
            {
                for (int i = 0; i < 20 && !created; i++)
                {
                    Thread.Sleep(250);
                    mutex.Dispose();
                    mutex = new Mutex(true, "CampusMidnight.SingleInstance", out created);
                }
            }
            if (!created) { SignalRunning(); Shutdown(); return; }
            // a fixed id keeps the taskbar button, its icon and the pinned shortcut together, even after an update swaps the exe
            try { SetCurrentProcessExplicitAppUserModelID("Noctua.App"); } catch (Exception) { }
            base.OnStartup(e);
            SmoothScroll.Install();
            DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs a)
            {
                Log.Error("ui", a.Exception);
                a.Handled = true;
                Report(a.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs a)
            {
                Report(a.ExceptionObject as Exception ?? new Exception("Unknown error"));
            };
            // touch screens: every scrolling area can be dragged with a finger, and a long press does not turn into a right-click
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ScrollViewer), FrameworkElement.LoadedEvent, new RoutedEventHandler(delegate(object s0, RoutedEventArgs a0)
            {
                System.Windows.Controls.ScrollViewer sv0 = s0 as System.Windows.Controls.ScrollViewer;
                if (sv0 != null && sv0.PanningMode == System.Windows.Controls.PanningMode.None) sv0.PanningMode = System.Windows.Controls.PanningMode.VerticalFirst;
            }));
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(delegate(object s0, RoutedEventArgs a0)
            {
                try { System.Windows.Input.Stylus.SetIsPressAndHoldEnabled((Window)s0, false); } catch (Exception) { }
            }));
            // line the hint text up with where typing starts, measured from the real text position
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.TextBox), FrameworkElement.LoadedEvent, new RoutedEventHandler(AlignHint));
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.TextBox), FrameworkElement.SizeChangedEvent, new RoutedEventHandler(AlignHint));
            Settings cfg = Settings.Load();
            Theme.NumbersOnly = cfg.NumbersOnly;
            Theme.AdaptiveAcc = cfg.AdaptiveAcc;
            Api.Legacy = cfg.Legacy;
            if (!cfg.Unlocked && cfg.Theme.Equals("Custom", StringComparison.OrdinalIgnoreCase)) cfg.Theme = "Midnight";
            Theme.FestiveAuto = cfg.Festive; Theme.SetXmas(cfg.XmasBg, cfg.XmasAcc);
            Logo.Choice = cfg.LogoStyle;
            Theme.Apply(cfg.Theme, cfg.Mode);
            MainWindow w = new MainWindow(cfg);
            MainWindow = w;
            ListenForSecondLaunch(w);
            if (Updater.StartHidden && cfg.TrayOnClose && !cfg.NoTray)
            {
                // the app was sitting in the tray before it updated: go back there
                w.Opacity = 0;
                w.ShowActivated = false;
                w.Show();
                w.Dispatcher.BeginInvoke(new Action(delegate { w.Hide(); w.Opacity = 1; }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            else if (Updater.StartMin)
            {
                // the app was open but not being used: come back out of the way
                w.WindowState = WindowState.Minimized;
                w.ShowActivated = false;
                w.Show();
            }
            else w.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { if (showEvt != null) showEvt.Dispose(); } catch (Exception) { }
            try { if (mutex != null) { mutex.ReleaseMutex(); mutex.Dispose(); } } catch (Exception) { }
            base.OnExit(e);
        }
    }
}
