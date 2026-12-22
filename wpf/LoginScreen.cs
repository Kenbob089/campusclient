using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CampusMidnight
{
    // The sign-in screen: the form on the left in a see-through card, help and the school's own announcements on the right.
    partial class MainWindow
    {
        StackPanel loginRight;
        string noticeKey = "", noticeText = "";

        static Color WithA(Color c, byte a) { c.A = a; return c; }

        void ShowLogin(string message)
        {
            if (fsOn) ExitFs(false);
            root.Children.Clear();
            root.ColumnDefinitions.Clear();
            root.RowDefinitions.Clear();
            sidebar = null; pageHost = null; topAvatar = null; whoBlock = null; stampBlock = null; studentSeg = null; termButton = null;

            Grid stage = new Grid();
            stage.SetResourceReference(Grid.BackgroundProperty, "Bg0");
            stage.ClipToBounds = true;
            // soft light pools behind the cards give the glass something to show
            UIElement pool1 = Pool(Theme.Acc, 90, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(-260, -240, 0, 0), 980);
            UIElement pool2 = Pool(Theme.Gradient ? Theme.Acc2 : Theme.Acc, 70, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -280, -300), 1000);
            stage.Children.Add(pool1);
            stage.Children.Add(pool2);
            Action<bool> pulse = Pulser(pool1, pool2);

            Grid split = new Grid();
            split.Margin = new Thickness(0, CaptionH - 4, 0, 0);   // the top strip drags the window
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            bool dark = Theme.Dark;
            Brush fieldBg = new SolidColorBrush(dark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255));
            Brush fieldLine = new SolidColorBrush(dark ? Color.FromArgb(64, 255, 255, 255) : Color.FromArgb(70, 0, 0, 0));
            Brush glass = new SolidColorBrush(dark ? WithA(Theme.Bg2, 120) : Color.FromArgb(140, 255, 255, 255));
            Brush glassLine = new SolidColorBrush(dark ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(60, 255, 255, 255));

            // ---------------- left: sign in
            StackPanel col = new StackPanel();
            Border card = UI.Card(col, 34);
            card.Background = glass;
            card.BorderBrush = glassLine;
            card.Width = 452;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.CornerRadius = new CornerRadius(22);
            card.Resources["FieldBg"] = fieldBg;
            card.Resources["FieldLine"] = fieldLine;

            Grid brand = UI.Cols(0, 1);
            UIElement mark = AppMark(58);
            ((FrameworkElement)mark).VerticalAlignment = VerticalAlignment.Center;
            UI.At(brand, mark, 0);
            StackPanel bt = new StackPanel();
            bt.VerticalAlignment = VerticalAlignment.Center;
            bt.Margin = new Thickness(16, 0, 0, 0);
            if (OwnIcon) bt.Children.Add(UI.Text("Noctua", 28, "T1", true));
            else
            {
                UIElement wmk = Logo.Wordmark(30, Logo.Current().Xmas);
                ((FrameworkElement)wmk).HorizontalAlignment = HorizontalAlignment.Left;
                bt.Children.Add(wmk);
            }
            bt.Children.Add(UI.Margin(UI.Text("Sign in with your Campus username and password.", 12.5, "T2", false), 0, 7, 0, 0));
            UI.At(brand, bt, 1);
            brand.Margin = new Thickness(0, 0, 0, 26);
            col.Children.Add(brand);

            urlBox = UI.Input("https://yourdistrict.infinitecampus.org/campus/portal/students/yourdistrict.jsp", cfg.Url);
            userBox = UI.Input("", cfg.User);
            passBox = new PasswordBox();
            cookieBox = UI.Input("In your browser, signed in to Campus: press F12, open Network, click any request to your Campus address, and copy the \"cookie\" request header.", "");
            cookieBox.AcceptsReturn = false;
            cookieBox.TextWrapping = TextWrapping.Wrap;
            cookieBox.Height = 100;
            cookieBox.VerticalContentAlignment = VerticalAlignment.Top;
            cookieBox.Padding = new Thickness(12, 10, 12, 10);
            userBox.Tag = "Your Campus username";
            urlBox.Height = 44; userBox.Height = 44; passBox.Height = 44;
            col.Children.Add(LinkField(urlBox));
            System.Windows.Controls.TextChangedEventHandler typing = delegate { pulse(true); };
            urlBox.TextChanged += typing; userBox.TextChanged += typing; cookieBox.TextChanged += typing;
            passBox.PasswordChanged += delegate { pulse(true); };
            if (!cookieMode)
            {
                col.Children.Add(Field("USERNAME", userBox));
                col.Children.Add(Field("PASSWORD", Revealable(passBox, pulse)));
            }
            else col.Children.Add(Field("PASTE YOUR SESSION COOKIE", cookieBox));

            stayBox = new CheckBox();
            stayBox.Content = "Stay signed in on this PC";
            stayBox.IsChecked = cfg.Stay;
            stayBox.Margin = new Thickness(0, 4, 0, 14);
            if (!cookieMode) col.Children.Add(stayBox);

            loginMsg = UI.Wrap(message ?? "", 12.5, "Bad");
            loginMsg.Margin = new Thickness(0, 0, 0, 10);
            col.Children.Add(loginMsg);

            signInBtn = UI.Btn("Sign in", "Pill", delegate { DoSignIn(); });
            signInBtn.Height = 46;
            signInBtn.FontSize = 14.5;
            signInBtn.Opacity = 0.92;
            col.Children.Add(signInBtn);
            AddQuickSignIn(col);

            Button alt = UI.Btn(cookieMode ? "Back to username and password" : "My school uses Google or Microsoft sign-in", "Flat", delegate
            {
                cfg.Url = urlBox.Text;
                cookieMode = !cookieMode;
                ShowLogin(null);
            });
            alt.Padding = new Thickness(10, 8, 10, 8);
            alt.HorizontalAlignment = HorizontalAlignment.Center;
            alt.Margin = new Thickness(0, 10, 0, 0);
            alt.Foreground = (Brush)Application.Current.Resources["AccText"];
            col.Children.Add(alt);

            TextBlock fine = UI.Wrap("Your password goes only to your school's Campus server. It is saved only if you choose Stay signed in or Windows Hello, and then it is encrypted.", 11.5, "T3");
            fine.Margin = new Thickness(0, 12, 0, 0);
            fine.TextAlignment = TextAlignment.Center;
            col.Children.Add(fine);

            ScrollViewer leftScroll = UI.Scroll(card);
            leftScroll.VerticalContentAlignment = VerticalAlignment.Center;
            Grid.SetColumn(leftScroll, 0);
            split.Children.Add(leftScroll);

            // ---------------- right: help and the school's announcements
            loginRight = new StackPanel();
            Border rcard = new Border();
            rcard.Background = glass;
            rcard.BorderBrush = glassLine;
            rcard.BorderThickness = new Thickness(1);
            rcard.CornerRadius = new CornerRadius(22);
            rcard.Padding = new Thickness(34);
            rcard.Width = 452;
            rcard.VerticalAlignment = VerticalAlignment.Center;
            rcard.HorizontalAlignment = HorizontalAlignment.Center;
            rcard.Child = loginRight;
            ScrollViewer rightScroll = UI.Scroll(rcard);
            rightScroll.VerticalContentAlignment = VerticalAlignment.Center;
            Grid.SetColumn(rightScroll, 1);
            split.Children.Add(rightScroll);
            BuildHelpPanel();

            // narrow window: one column, with the help under the form
            StackPanel leftStack = new StackPanel();
            stage.SizeChanged += delegate
            {
                bool narrow = stage.ActualWidth < 1000;
                Grid.SetColumnSpan(leftScroll, narrow ? 2 : 1);
                if (narrow && rightScroll.Content == rcard)
                {
                    rightScroll.Content = null; leftScroll.Content = null;
                    leftStack.Children.Clear(); leftStack.Children.Add(card); leftStack.Children.Add(rcard);
                    leftScroll.Content = leftStack;
                }
                else if (!narrow && rightScroll.Content != rcard)
                {
                    leftScroll.Content = null; leftStack.Children.Clear();
                    leftScroll.Content = card; rightScroll.Content = rcard;
                }
                rcard.Margin = new Thickness(0, narrow ? 16 : 0, 0, 0);
                rightScroll.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            };

            stage.Children.Add(split);
            stage.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && !busy && !(e.OriginalSource is Button)) { e.Handled = true; DoSignIn(); } };

            // the help links and announcements follow the sign-in link as it is typed or pasted
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(700);
            t.Tick += delegate { t.Stop(); BuildHelpPanel(); LoadSchoolNotice(); };
            urlBox.TextChanged += delegate { t.Stop(); t.Start(); };
            urlBox.LostFocus += delegate { BuildHelpPanel(); LoadSchoolNotice(); };

            root.Children.Add(stage);
            UI.FadeIn(card);
            if (cfg.Url != null && cfg.Url.Length > 0) LoadSchoolNotice();
        }

        // the sign-in link field, with a small (i) beside its title that explains what the link is
        UIElement LinkField(Control box)
        {
            StackPanel p = new StackPanel();
            p.Margin = new Thickness(0, 0, 0, 16);
            StackPanel head = new StackPanel();
            head.Orientation = Orientation.Horizontal;
            head.Margin = new Thickness(2, 0, 0, 6);
            head.Children.Add(UI.Text("CAMPUS SIGN-IN LINK", 11.5, "T3", true));
            Grid info = new Grid();
            info.Width = 15; info.Height = 15;
            info.Margin = new Thickness(7, 0, 0, 0);
            info.VerticalAlignment = VerticalAlignment.Center;
            info.Background = Brushes.Transparent;
            info.Cursor = System.Windows.Input.Cursors.Help;
            Ellipse ring = new Ellipse();
            ring.StrokeThickness = 1.2;
            ring.SetResourceReference(Shape.StrokeProperty, "T3");
            info.Children.Add(ring);
            TextBlock i = UI.Text("i", 10, "T3", true);
            i.HorizontalAlignment = HorizontalAlignment.Center;
            i.VerticalAlignment = VerticalAlignment.Center;
            i.Margin = new Thickness(0, -1, 0, 0);
            info.Children.Add(i);
            info.ToolTip = "The web address of your school's Campus sign-in page. Copy it from your browser when you are on that page.";
            ToolTipService.SetInitialShowDelay(info, 80);
            ToolTipService.SetShowDuration(info, 12000);
            head.Children.Add(info);
            p.Children.Add(head);
            p.Children.Add(box);
            return p;
        }

        // the glowing colour pools breathe while something is being typed
        Action<bool> Pulser(UIElement a, UIElement b)
        {
            ScaleTransform sa = new ScaleTransform(1, 1), sb = new ScaleTransform(1, 1);
            a.RenderTransform = sa; b.RenderTransform = sb;
            a.RenderTransformOrigin = new Point(0.5, 0.5); b.RenderTransformOrigin = new Point(0.5, 0.5);
            System.Windows.Threading.DispatcherTimer idle = new System.Windows.Threading.DispatcherTimer();
            idle.Interval = TimeSpan.FromMilliseconds(900);
            bool running = false;
            Action settle = delegate
            {
                running = false;
                foreach (ScaleTransform s in new ScaleTransform[] { sa, sb })
                {
                    DoubleAnimation to = new DoubleAnimation(1, TimeSpan.FromMilliseconds(500)) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase() };
                    s.BeginAnimation(ScaleTransform.ScaleXProperty, to); s.BeginAnimation(ScaleTransform.ScaleYProperty, to);
                }
                a.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(500)));
                b.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(500)));
            };
            idle.Tick += delegate { idle.Stop(); settle(); };
            return delegate(bool typing)
            {
                idle.Stop(); idle.Start();
                if (running) return;
                running = true;
                int k = 0;
                foreach (ScaleTransform s in new ScaleTransform[] { sa, sb })
                {
                    DoubleAnimation up = new DoubleAnimation(1.0, 1.14, TimeSpan.FromMilliseconds(760 + k * 140)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = EasingMode.EaseInOut } };
                    s.BeginAnimation(ScaleTransform.ScaleXProperty, up); s.BeginAnimation(ScaleTransform.ScaleYProperty, up);
                    k++;
                }
                DoubleAnimation glow = new DoubleAnimation(0.7, 1.0, TimeSpan.FromMilliseconds(760)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = EasingMode.EaseInOut } };
                a.BeginAnimation(UIElement.OpacityProperty, glow);
                b.BeginAnimation(UIElement.OpacityProperty, (DoubleAnimation)glow.Clone());
            };
        }

        static UIElement Pool(Color c, byte alpha, HorizontalAlignment ha, VerticalAlignment va, Thickness m, double size)
        {
            Ellipse e = new Ellipse();
            e.Width = size; e.Height = size;
            e.HorizontalAlignment = ha; e.VerticalAlignment = va; e.Margin = m;
            e.IsHitTestVisible = false;
            RadialGradientBrush rb = new RadialGradientBrush();
            const int N = 10;
            for (int i = 0; i <= N; i++)
            {
                double x = (double)i / N;
                double k = (1 - x) * (1 - x);      // eased falloff: no visible ring
                rb.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(alpha * k), c.R, c.G, c.B), x));
            }
            e.Fill = rb;
            return e;
        }

        string ForgotUrl(bool password)
        {
            string origin, app, portal, err;
            if (urlBox == null || !Api.ParseLoginUrl(urlBox.Text, out origin, out app, out portal, out err)) return "";
            return origin + "/campus/apps/portal/authentication/" + (password ? "resetPassword" : "forgotUsername") + "/" + app + "/" + (portal == "parents" ? "parents" : "students");
        }

        void BuildHelpPanel()
        {
            if (loginRight == null) return;
            loginRight.Children.Clear();
            loginRight.Children.Add(UI.Text("Need a hand signing in?", 22, "T1", true));
            string fu = ForgotUrl(false), fp = ForgotUrl(true);
            TextBlock how = UI.Wrap(fu.Length > 0 ? "These open your school's own Campus page in your browser." : "Enter your school's sign-in link on the left and the reset links for your school show up here.", 13, "T2");
            how.Margin = new Thickness(0, 6, 0, 16);
            loginRight.Children.Add(how);
            StackPanel links = new StackPanel();
            links.Orientation = Orientation.Horizontal;
            Button b1 = UI.Btn("Forgot username", "Ghost", delegate { OpenLoginHelp(ForgotUrl(false)); });
            Button b2 = UI.Btn("Forgot password", "Ghost", delegate { OpenLoginHelp(ForgotUrl(true)); });
            b2.Margin = new Thickness(8, 0, 0, 0);
            b1.IsEnabled = fu.Length > 0; b2.IsEnabled = fp.Length > 0;
            links.Children.Add(b1);
            links.Children.Add(b2);
            loginRight.Children.Add(links);
            if (noticeText.Length > 0)
            {
                loginRight.Children.Add(UI.Margin(UI.Text("FROM YOUR SCHOOL", 11.5, "T3", true), 2, 26, 0, 8));
                Border n = new Border();
                n.CornerRadius = new CornerRadius(12);
                n.Padding = new Thickness(16);
                n.SetResourceReference(Border.BackgroundProperty, "AccDeep");
                n.Child = UI.Wrap(noticeText, 13.5, "T1");
                loginRight.Children.Add(n);
            }
        }

        void OpenLoginHelp(string url)
        {
            if (url.Length == 0) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        // the school's sign-in page is opened in a hidden window to read the announcements it shows
        const string NoticeScript = "(function(){function n(s){return (s||'').replace(/\\u00a0/g,' ').trim();}var els=document.querySelectorAll('h1,h2,h3,h4,h5,div,span,p');"
            + "for(var i=0;i<els.length;i++){var e=els[i];var t=n(e.innerText);if(!/^announcements?$/i.test(t))continue;var c=e.parentElement;"
            + "for(var u=0;u<5&&c;u++,c=c.parentElement){var full=n(c.innerText);if(full.length>t.length+15){if(/password/i.test(full)&&/username/i.test(full)&&full.length>600)return '';return full.replace(/^announcements?\\s*/i,'').trim().substring(0,2500);}}}return '';})()";

        // the password box with an eye button that shows what was typed
        Control Revealable(PasswordBox box, Action<bool> pulse)
        {
            Grid g = new Grid();
            TextBox shown = UI.Input("", "");
            shown.Height = box.Height;
            shown.Visibility = Visibility.Collapsed;
            box.Padding = shown.Padding = new Thickness(12, 0, 44, 0);
            bool open = false;
            Button eye = UI.IconBtn("\uE7B3", 15, null);
            eye.Width = 36; eye.Height = 36;
            eye.HorizontalAlignment = HorizontalAlignment.Right;
            eye.VerticalAlignment = VerticalAlignment.Center;
            eye.Margin = new Thickness(0, 0, 4, 0);
            eye.ToolTip = "Show password";
            eye.IsTabStop = false;
            shown.TextChanged += delegate { if (open && box.Password != shown.Text) box.Password = shown.Text; };
            eye.Click += delegate
            {
                open = !open;
                if (open) shown.Text = box.Password;
                shown.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                box.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                eye.Content = UI.Icon(open ? "\uED1A" : "\uE7B3", 15, "T2");
                eye.ToolTip = open ? "Hide password" : "Show password";
                if (open) { shown.Focus(); shown.CaretIndex = shown.Text.Length; }
                else { shown.Text = ""; box.Focus(); }
            };
            g.Children.Add(box); g.Children.Add(shown); g.Children.Add(eye);
            ContentControl host = new ContentControl();
            host.Content = g;
            host.Focusable = false;
            host.IsTabStop = false;
            host.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return host;
        }

        static string SavedNotice(string url)
        {
            try
            {
                string[] parts = System.IO.File.ReadAllText(Disk.At("notice.txt")).Split(new char[] { '\n' }, 2);
                return parts.Length == 2 && parts[0] == url ? parts[1] : "";
            }
            catch (Exception) { return ""; }
        }

        static void SaveNotice(string url, string text)
        {
            try { System.IO.File.WriteAllText(Disk.At("notice.txt"), url + "\n" + text); } catch (Exception) { }
        }

        async void LoadSchoolNotice()
        {
            string origin, app, portal, err;
            if (urlBox == null || !Api.ParseLoginUrl(urlBox.Text, out origin, out app, out portal, out err)) return;
            string key = urlBox.Text.Trim();     // announcements belong to exactly the link that was given
            if (key == noticeKey) return;
            noticeKey = key;
            noticeText = SavedNotice(key);       // shown at once; replaced by what the page says now
            BuildHelpPanel();
            Window w = null;
            try
            {
                w = new Window();
                w.Width = 1100; w.Height = 800;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -12000; w.Top = -12000;
                w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStyle = WindowStyle.None;
                WebView2 wv = new WebView2();
                w.Closed += delegate { KillWeb(wv); };
                w.Content = wv;
                w.Show();
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, System.IO.Path.Combine(Disk.Dir(), "webview-login"));
                await wv.EnsureCoreWebView2Async(env);
                TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
                wv.CoreWebView2.NavigationCompleted += delegate { done.TrySetResult(true); };
                // a leftover session would skip the sign-in page and its announcements
                wv.CoreWebView2.CookieManager.DeleteAllCookies();
                wv.CoreWebView2.Navigate(key);
                await Task.WhenAny(done.Task, Task.Delay(30000));
                string found = "";
                for (int i = 0; i < 25 && found.Length == 0 && key == noticeKey; i++)   // slow computers need longer
                {
                    await Task.Delay(900);
                    string raw = await wv.CoreWebView2.ExecuteScriptAsync(NoticeScript);
                    found = System.Text.Json.JsonSerializer.Deserialize<string>(raw) ?? "";
                }
                // only what the page at this link's own server says (not a single sign-on page it may forward to)
                Uri at;
                if (!Uri.TryCreate(wv.Source != null ? wv.Source.ToString() : "", UriKind.Absolute, out at) || !string.Equals(at.Host, new Uri(origin).Host, StringComparison.OrdinalIgnoreCase)) found = "";
                if (key == noticeKey) { noticeText = found; SaveNotice(key, found); BuildHelpPanel(); }
            }
            catch (Exception ex) { noticeKey = ""; Log.Error("school notice", ex); }   // try again next time (it may only have been offline)
            finally { try { if (w != null) w.Close(); } catch (Exception) { } }
        }
    }
}
