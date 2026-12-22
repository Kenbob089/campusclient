using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CampusMidnight
{
    // The page shown while Noctua updates itself: no sidebar, the new version and its change list on the left, the download at the bottom,
    // and a background that slowly pulses.
    sealed partial class MainWindow
    {
        Grid updScreen;
        DispatcherTimer updPoll;

        void ShowUpdateScreen()
        {
            if (updScreen != null) return;
            if (fsOn) { try { ExitFs(); } catch (Exception) { } }
            string latest = Updater.Latest.Length > 0 ? Updater.Latest : "the new version";

            Grid g = new Grid();
            updScreen = g;
            Panel.SetZIndex(g, 500);
            Grid.SetColumnSpan(g, 2);
            Grid.SetRowSpan(g, 2);
            // the background breathes between the page colour and a touch of the accent
            SolidColorBrush bg = new SolidColorBrush(Theme.Bg0);
            Color mix = Color.FromRgb(
                (byte)(Theme.Bg0.R + (Theme.Acc.R - Theme.Bg0.R) * 0.16),
                (byte)(Theme.Bg0.G + (Theme.Acc.G - Theme.Bg0.G) * 0.16),
                (byte)(Theme.Bg0.B + (Theme.Acc.B - Theme.Bg0.B) * 0.16));
            ColorAnimation pulse = new ColorAnimation(Theme.Bg0, mix, TimeSpan.FromSeconds(2.4));
            pulse.AutoReverse = true;
            pulse.RepeatBehavior = RepeatBehavior.Forever;
            pulse.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            bg.BeginAnimation(SolidColorBrush.ColorProperty, pulse);
            g.Background = bg;

            RowDefinition r0 = new RowDefinition(); r0.Height = new GridLength(1, GridUnitType.Star);
            RowDefinition r1 = new RowDefinition(); r1.Height = GridLength.Auto;
            g.RowDefinitions.Add(r0); g.RowDefinitions.Add(r1);
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = new GridLength(1.3, GridUnitType.Star); c0.MaxWidth = 700;
            ColumnDefinition c1 = new ColumnDefinition(); c1.Width = new GridLength(1, GridUnitType.Star);
            g.ColumnDefinitions.Add(c0); g.ColumnDefinitions.Add(c1);

            // left: the version at the top, then what changed
            Grid left = new Grid();
            left.Margin = new Thickness(56, 48, 24, 16);
            RowDefinition l0 = new RowDefinition(); l0.Height = GridLength.Auto;
            RowDefinition l1 = new RowDefinition(); l1.Height = new GridLength(1, GridUnitType.Star);
            left.RowDefinitions.Add(l0); left.RowDefinitions.Add(l1);
            StackPanel top = new StackPanel();
            top.Children.Add(UI.Text("UPDATING NOCTUA", 12, "T3", true));
            top.Children.Add(UI.Margin(UI.Text("Version " + latest, 36, "T1", true), 0, 4, 0, 0));
            top.Children.Add(UI.Margin(UI.Text("You have " + Updater.CurrentText, 13.5, "T3", false), 0, 2, 0, 0));
            top.Children.Add(UI.Margin(UI.Text("What's new", 13, "AccText", true), 0, 26, 0, 8));
            Grid.SetRow(top, 0);
            left.Children.Add(top);
            StackPanel log = new StackPanel();
            bool first = true;
            foreach (string raw in Updater.ChangelogText().Replace("\r", "").Split('\n'))
            {
                string l = raw.TrimEnd();
                if (l.Length == 0) continue;
                if (l.StartsWith("- ")) log.Children.Add(UI.Margin(UI.Wrap("•  " + l.Substring(2), 13.5, "T2"), 6, 3, 0, 0));
                else { log.Children.Add(UI.Margin(UI.Text(l, 15, "T1", true), 0, first ? 0 : 18, 0, 2)); first = false; }
            }
            ScrollViewer sv = UI.Scroll(log);
            Grid.SetRow(sv, 1);
            left.Children.Add(sv);
            Grid.SetRow(left, 0); Grid.SetColumn(left, 0);
            g.Children.Add(left);

            // right: the logo, gently growing and shrinking
            UIElement mark = MoonBadge(150);
            FrameworkElement markEl = (FrameworkElement)mark;
            markEl.HorizontalAlignment = HorizontalAlignment.Center;
            markEl.VerticalAlignment = VerticalAlignment.Center;
            markEl.RenderTransformOrigin = new Point(0.5, 0.5);
            ScaleTransform st = new ScaleTransform(1, 1);
            markEl.RenderTransform = st;
            DoubleAnimation sa = new DoubleAnimation(0.94, 1.06, TimeSpan.FromSeconds(2.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, sa);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, sa);
            Grid.SetRow(markEl, 0); Grid.SetColumn(markEl, 1);
            g.Children.Add(markEl);

            // bottom: what is happening and how far along it is
            StackPanel bottom = new StackPanel();
            bottom.Margin = new Thickness(56, 0, 56, 44);
            Grid line = UI.Cols(1, 0);
            TextBlock status = UI.Text("Starting the download…", 14, "T1", true);
            TextBlock pct = UI.Text("", 14, "T2", true);
            UI.At(line, status, 0);
            UI.At(line, pct, 1);
            bottom.Children.Add(line);
            Grid track = new Grid();
            track.Height = 8;
            track.Margin = new Thickness(0, 12, 0, 0);
            Border trackBg = new Border();
            trackBg.CornerRadius = new CornerRadius(4);
            trackBg.SetResourceReference(Border.BackgroundProperty, "Bg4");
            track.Children.Add(trackBg);
            Border fill = new Border();
            fill.CornerRadius = new CornerRadius(4);
            fill.HorizontalAlignment = HorizontalAlignment.Left;
            fill.Width = 0;
            fill.SetResourceReference(Border.BackgroundProperty, "Acc");
            track.Children.Add(fill);
            bottom.Children.Add(track);
            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.Margin = new Thickness(0, 14, 0, 0);
            actions.Visibility = Visibility.Collapsed;
            Button retry = UI.Btn("Try again", "Pill", null);
            Button back = UI.Btn("Back to Noctua", "Ghost", null);
            back.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(retry); actions.Children.Add(back);
            bottom.Children.Add(actions);
            Grid.SetRow(bottom, 1); Grid.SetColumnSpan(bottom, 2);
            g.Children.Add(bottom);
            root.Children.Add(g);

            bool applying = false;
            Action close = delegate
            {
                if (updPoll != null) { updPoll.Stop(); updPoll = null; }
                root.Children.Remove(g);
                updScreen = null;
            };
            Action start = null;
            start = delegate
            {
                actions.Visibility = Visibility.Collapsed;
                applying = false;
                Updater.Error = "";
                if (!Updater.Ready && !Updater.Downloading) { _ = Updater.Download(); }
                if (updPoll == null)
                {
                    updPoll = new DispatcherTimer();
                    updPoll.Interval = TimeSpan.FromMilliseconds(100);
                    updPoll.Tick += delegate
                    {
                        double w = track.ActualWidth;
                        if (Updater.Error.Length > 0 && !Updater.Downloading && !Updater.Ready)
                        {
                            status.Text = Updater.Error;
                            pct.Text = "";
                            actions.Visibility = Visibility.Visible;
                            updPoll.Stop();
                            return;
                        }
                        if (Updater.Ready)
                        {
                            fill.Width = w;
                            pct.Text = "100%";
                            status.Text = "Installing…";
                            if (!applying)
                            {
                                applying = true;
                                DispatcherTimer d = new DispatcherTimer();
                                d.Interval = TimeSpan.FromMilliseconds(900);
                                d.Tick += delegate
                                {
                                    d.Stop();
                                    status.Text = "Installing…";
                                    ApplyUpdateNow(delegate
                                    {
                                        if (updPoll != null) updPoll.Stop();   // or it would paint over the message below
                                        status.Text = Updater.Error.Length > 0 ? Updater.Error : "The update could not be installed.";
                                        actions.Visibility = Visibility.Visible;
                                    });
                                };
                                d.Start();
                            }
                            return;
                        }
                        double p = Math.Max(0, Math.Min(1, Updater.Progress));
                        fill.Width = w * p;
                        pct.Text = Math.Round(p * 100) + "%";
                        status.Text = Updater.Downloading ? "Downloading Noctua " + latest + "…" : "Starting the download…";
                    };
                }
                updPoll.Start();
            };
            retry.Click += delegate { start(); };
            back.Click += delegate { close(); };
            start();
        }
    }
}
