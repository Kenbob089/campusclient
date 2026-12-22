using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CampusMidnight
{
    sealed partial class MainWindow
    {
        DispatcherTimer updTimer, updIdle, updRetry;
        LiveHost updHost;
        string fsUpdTold = "";

        // called once from the constructor
        void InitUpdates()
        {
            Updater.Cleanup();
            Updater.Changed += OnUpdChanged;

            Loaded += delegate
            {
                if (Updater.JustUpdated)
                {
                    DispatcherTimer d = new DispatcherTimer();
                    d.Interval = TimeSpan.FromSeconds(2);
                    d.Tick += delegate
                    {
                        d.Stop();
                        Notify("Update complete", "Noctua is now version " + Updater.CurrentText + ".", "settings");
                    };
                    d.Start();
                }
                DispatcherTimer first = new DispatcherTimer();
                first.Interval = TimeSpan.FromSeconds(8);
                first.Tick += delegate { first.Stop(); CheckUpdates(false); };
                first.Start();
            };

            updTimer = new DispatcherTimer();
            updTimer.Interval = TimeSpan.FromMinutes(10);
            updTimer.Tick += delegate { CheckUpdates(false); };
            updTimer.Start();

            // the connection came back after a failed check: look again
            System.Net.NetworkInformation.NetworkAvailabilityChangedEventHandler netUp = delegate(object s, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e)
            {
                if (e.IsAvailable) Dispatcher.BeginInvoke(new Action(delegate { if (Updater.Offline) updRetry.Start(); }));
            };
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += netUp;
            Closed += delegate { System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= netUp; };

            updRetry = new DispatcherTimer();
            updRetry.Interval = TimeSpan.FromMinutes(1);
            updRetry.Tick += delegate { updRetry.Stop(); if (Updater.Offline) CheckUpdates(false); };

            updIdle = new DispatcherTimer();
            updIdle.Interval = TimeSpan.FromSeconds(20);
            updIdle.Tick += delegate { TryAutoApply(); };
            updIdle.Start();
        }

        void OnUpdChanged()
        {
            if (updHost == null) return;
            try { updHost.Refresh(); } catch (Exception) { }
        }

        // every 10 minutes, and when "Check now" is pressed (pressing it only looks: nothing is downloaded until Update now)
        async void CheckUpdates(bool manual)
        {
            try
            {
                Updater.BetaChannel = cfg.Unlocked && cfg.Beta;
                await Updater.Check();
                if (Updater.Offline) { updRetry.Stop(); updRetry.Start(); }   // try again in a minute
                if (!Updater.Available) return;
                if (cfg.UpdNotified != Updater.Latest)
                {
                    cfg.UpdNotified = Updater.Latest;
                    cfg.Save();
                    Notify("Update available", "Noctua " + Updater.Latest + " is available. " +
                        (cfg.AutoUpdate ? "It will update automatically once you're not using it, then open again." : "Open Settings to update."), "settings");
                }
                if (!manual && cfg.AutoUpdate && !Updater.Ready && !Updater.Downloading) await Updater.Download();   // automatic updates download quietly
            }
            catch (Exception ex) { Log.Error("updates", ex); }
        }

        // the person is away (or Noctua is hidden in the tray): swap in the new version and re-open
        void TryAutoApply()
        {
            try
            {
                if (!cfg.AutoUpdate || !Updater.Ready || !Updater.Available || Updater.Downloading) { Updater.Waiting = ""; return; }
                if (updScreen != null) return;
                // "not using Noctua": no mouse or keys inside it for 3 minutes, or it has been in the background, minimized or in the tray for 1 minute
                bool inUse = IsVisible && WindowState != WindowState.Minimized && IsActive;
                double away = inUse ? (DateTime.Now - lastOwnInput).TotalSeconds : (DateTime.Now - (lastOwnInput > deactivatedAt ? lastOwnInput : deactivatedAt)).TotalSeconds;
                double need = inUse ? 180 : 60;
                if (away < need)
                {
                    Updater.Waiting = "Waiting until you step away from Noctua (" + (int)Math.Max(1, need - away) + " s of quiet to go).";
                    return;
                }
                Updater.Waiting = "";
                if (fsOn)
                {
                    // full screen Now mode is left running on purpose: tell the person instead of restarting it
                    if (fsUpdTold != Updater.Latest)
                    {
                        fsUpdTold = Updater.Latest;
                        Notify("Update ready", "Noctua " + Updater.Latest + " is ready, but you're in full screen so it wasn't installed. Leave full screen and it will update once you're inactive, or use Settings > Updates.", "settings");
                    }
                    return;
                }
                ApplyUpdateNow(null);
            }
            catch (Exception ex) { Log.Error("auto update", ex); }
        }

        bool updApplying;

        // Swapping the files and starting the new copy can take a while on a slow disk or with a virus scanner busy on a 70 MB file,
        // so it runs on its own thread and the window stays alive. When it worked, the window disappears at once and then closes.
        void ApplyUpdateNow(Action<bool> done)
        {
            if (updApplying) return;
            updApplying = true;
            bool hidden = !IsVisible && cfg.TrayOnClose && !cfg.NoTray;
            bool minimized = !hidden && (WindowState == WindowState.Minimized || !IsActive);
            try { cfg.Save(); } catch (Exception) { }
            System.Threading.Tasks.Task.Run(delegate
            {
                bool ok = false;
                try { ok = Updater.Apply(hidden, minimized); }
                catch (Exception ex) { Updater.Error = "The update could not be installed: " + ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    updApplying = false;
                    if (ok)
                    {
                        quitting = true;
                        try { Hide(); } catch (Exception) { }
                        Close();
                    }
                    else if (done != null) done(false);
                }));
            });
        }

        void UpdateNowClicked()
        {
            try { ShowUpdateScreen(); }
            catch (Exception ex) { Log.Error("update now", ex); }
        }

        void OpenChangelog()
        {
            StackPanel p = new StackPanel();
            foreach (string raw in Updater.ChangelogText().Replace("\r", "").Split('\n'))
            {
                string l = raw.TrimEnd();
                if (l.Length == 0) continue;
                if (l.StartsWith("- ")) p.Children.Add(UI.Margin(UI.Wrap("\u2022  " + l.Substring(2), 13, "T2"), 8, 3, 0, 0));
                else p.Children.Add(UI.Margin(UI.Text(l, 15, "T1", true), 0, 16, 0, 2));
            }
            NewWindow("What's new in Noctua", p, 620, 640).Show();
        }

        UIElement UpdatesSection()
        {
            updHost = Live(delegate
            {
                StackPanel p = new StackPanel();
                TextBlock mine = UI.Text("Noctua " + Updater.CurrentText + (Disk.Installed ? "  ·  installed" : "  ·  portable"), 14, "T1", true);
                if (Updater.CurrentBeta > 0)
                {
                    mine.VerticalAlignment = VerticalAlignment.Center;
                    Border tag = UI.Chip("BETA", "AccSoft", "Acc");
                    tag.Margin = new Thickness(8, 0, 0, 0);
                    p.Children.Add(UI.Row(mine, tag));
                }
                else p.Children.Add(mine);

                string status;
                if (Updater.Downloading) status = "Downloading version " + Updater.Latest + "…  " + Math.Round(Updater.Progress * 100) + "%";
                else if (Updater.Checking) status = "Checking for updates…";
                else if (Updater.Ready) status = "Version " + Updater.Latest + " is ready. Noctua restarts to finish." + (cfg.AutoUpdate && Updater.Waiting.Length > 0 ? " " + Updater.Waiting : "");
                else if (Updater.Available) status = "Version " + Updater.Latest + " is available.";
                else if (Updater.Offline) status = "Couldn't check just now.";
                else if (Updater.LastCheck != DateTime.MinValue) status = "You're up to date.";
                else status = "Not checked yet.";
                p.Children.Add(UI.Margin(UI.Text(status, 13.5, Updater.Available ? "AccText" : "T2", false), 0, 4, 0, 0));
                if (Updater.Error.Length > 0) p.Children.Add(UI.Margin(UI.Wrap(Updater.Error, 12.5, Updater.Offline ? "T2" : "Bad"), 0, 4, 0, 0));
                if (Updater.LastCheck != DateTime.MinValue)
                    p.Children.Add(UI.Margin(UI.Text("Last checked " + Updater.LastCheck.ToString("h:mm tt") + ". Noctua checks every 10 minutes.", 12, "T3", false), 0, 4, 0, 0));
                else
                    p.Children.Add(UI.Margin(UI.Text("Noctua checks every 10 minutes.", 12, "T3", false), 0, 4, 0, 0));

                Button check = UI.Btn("Check now", "Ghost", delegate { CheckUpdates(true); });
                check.IsEnabled = !Updater.Checking && !Updater.Downloading;
                check.Margin = new Thickness(0, 0, 8, 0);
                StackPanel row = UI.Row(check);
                if (Updater.Available)
                {
                    Button now = UI.Btn("Update now", "Pill", delegate { UpdateNowClicked(); });
                    now.IsEnabled = !Updater.Downloading;
                    row.Children.Add(now);
                }
                Button wn = UI.Btn("What's new", "Ghost", delegate { OpenChangelog(); });
                wn.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(wn);
                p.Children.Add(UI.Margin(row, 0, 12, 0, 6));
                if (cfg.Unlocked)
                {
                    p.Children.Add(Toggle("Get beta updates (early versions that may have problems)", cfg.Beta, delegate(bool v)
                    {
                        cfg.Beta = v;
                        CheckUpdates(true);
                    }));
                }
                p.Children.Add(Toggle("Update automatically when I'm not using Noctua", cfg.AutoUpdate, delegate(bool v)
                {
                    cfg.AutoUpdate = v;
                    if (v && Updater.Available && !Updater.Ready && !Updater.Downloading) _ = Updater.Download();
                }));
                return p;
            });
            return updHost;
        }
    }
}
