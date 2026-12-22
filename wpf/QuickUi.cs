using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    sealed partial class MainWindow
    {
        string sessionSecret = "", sessionUser = "";   // of this sign-in, so quick sign-in can be turned on from Settings
        bool sessionCookie;
        bool quickAsked;          // the box on the sign-in screen was ticked
        bool quickSigning;        // this sign-in came from "Continue as"
        bool quickBusy;
        CheckBox quickBox;

        // under the Sign in button, the way other sign-in screens offer a second button
        void AddQuickSignIn(StackPanel col)
        {
            quickBox = null;
            QuickSignIn.Saved s = QuickSignIn.Load();
            if (s != null)
            {
                string who = s.Name.Length > 0 ? s.Name : (s.User.Length > 0 ? s.User : "last account");
                StackPanel face = new StackPanel();
                face.Orientation = Orientation.Horizontal;
                TextBlock ic = new TextBlock();
                ic.Text = "\uE928";
                ic.FontFamily = new FontFamily("Segoe MDL2 Assets");
                ic.FontSize = 16;
                ic.VerticalAlignment = VerticalAlignment.Center;
                ic.Margin = new Thickness(0, 0, 10, 0);
                face.Children.Add(ic);
                TextBlock tx = new TextBlock();
                tx.Text = "Continue as " + who;
                tx.MaxWidth = 300;
                tx.TextTrimming = TextTrimming.CharacterEllipsis;
                tx.VerticalAlignment = VerticalAlignment.Center;
                face.Children.Add(tx);
                Button go = UI.Btn("", "Ghost", delegate { ContinueAs(); });
                go.Content = face;
                go.Height = 46;
                go.Margin = new Thickness(0, 10, 0, 0);
                go.ToolTip = "Uses Windows Hello (your Windows PIN, face or fingerprint).";
                col.Children.Add(go);

                Button forget = UI.Btn("Remove this saved sign-in", "Flat", async delegate { await QuickSignIn.Forget(); ShowLogin(null); });
                forget.Padding = new Thickness(10, 4, 10, 4);
                forget.FontSize = 11.5;
                forget.HorizontalAlignment = HorizontalAlignment.Center;
                forget.Margin = new Thickness(0, 4, 0, 0);
                col.Children.Add(forget);
                return;
            }
            CheckBox box = new CheckBox();
            box.Content = "Use Windows Hello to sign in next time";
            box.Margin = new Thickness(0, 12, 0, 0);
            box.HorizontalAlignment = HorizontalAlignment.Center;
            box.Visibility = Visibility.Collapsed;
            box.IsChecked = quickAsked;
            box.Click += delegate { quickAsked = box.IsChecked == true; };
            col.Children.Add(box);
            quickBox = box;
            ShowWhenHello(box);
        }

        static async void ShowWhenHello(UIElement e)
        {
            if (await QuickSignIn.Supported()) e.Visibility = Visibility.Visible;
        }

        async void ContinueAs()
        {
            if (busy || quickBusy) return;
            QuickSignIn.Saved s = QuickSignIn.Load();
            if (s == null) { ShowLogin(null); return; }
            quickBusy = true;
            try
            {
                SetLoginError("");
                string secret = await QuickSignIn.Open(s);
                if (api != null) return;      // signed in another way while the prompt was open
                if (secret == null)
                {
                    SetLoginError("Windows Hello did not finish. Sign in with your password instead.");
                    return;
                }
                quickSigning = true;
                StartSignIn(s.Url, s.User, s.Cookie ? "" : secret, s.Cookie ? secret : "", cfg.Stay);
            }
            finally { quickBusy = false; }
        }

        // a saved password or session that no longer works is remembered as such, and replaced after the next normal sign-in
        string QuickFailed(string error)
        {
            if (!quickSigning) return error;
            quickSigning = false;
            QuickSignIn.Saved s = QuickSignIn.Load();
            if (s == null) return error;
            if (error != null && error.StartsWith("Could not reach", StringComparison.Ordinal)) return error;
            s.Stale = true;
            QuickSignIn.Write(s);
            return s.Cookie ? "Your saved school sign-in has expired. Sign in with Google or Microsoft again and it will be saved for next time."
                : "The saved password did not work. Sign in with your password and it will be saved for next time.";
        }

        async void QuickAfterSignIn(string url, string user, bool cookie)
        {
            quickSigning = false;
            QuickSignIn.Saved s = QuickSignIn.Load();
            bool replace = s != null && s.Stale && s.Cookie == cookie && s.Url == url && (cookie || s.User == user);
            if (!quickAsked && !replace) return;
            quickAsked = false;
            if (!await QuickSignIn.Save(url, cookie ? "" : user, replace ? s.Name : (cookie ? "" : user), sessionSecret, cookie))
                Notify("Quick sign-in not set up", "Windows Hello did not finish. You can turn it on in Settings.", "settings");
        }

        // once the student's name is known, the button greets them by it
        void QuickName(string name)
        {
            QuickSignIn.Saved s = QuickSignIn.Load();
            if (s == null || string.IsNullOrEmpty(name) || s.Name == name || api == null) return;
            if (s.Url != cfg.Url || (!s.Cookie && s.User != sessionUser) || s.Cookie != sessionCookie) return;
            s.Name = name;
            QuickSignIn.Write(s);
        }

        FrameworkElement QuickSignInSetting()
        {
            StackPanel p = new StackPanel();
            CheckBox box = null;
            TextBlock note = UI.Wrap("Sign back in with your Windows PIN, face or fingerprint after signing out.", 12, "T3");
            box = Toggle("Quick sign-in with Windows Hello", QuickSignIn.Load() != null, async delegate(bool v)
            {
                if (quickBusy) return;
                quickBusy = true;
                box.IsEnabled = false;
                try
                {
                    if (!v) { await QuickSignIn.Forget(); note.Text = "The saved sign-in was removed."; }
                    else
                    {
                        string name = current != null ? current.Name : sessionUser;
                        bool ok = await QuickSignIn.Save(cfg.Url, sessionUser, name, sessionSecret, sessionCookie);
                        box.IsChecked = ok;
                        note.Text = ok ? "Saved. Next time, choose Continue as on the sign-in screen." : "Windows Hello did not finish, so nothing was saved.";
                    }
                }
                finally { quickBusy = false; box.IsEnabled = true; }
            });
            box.IsEnabled = false;
            p.Children.Add(box);
            p.Children.Add(UI.Margin(note, 0, 4, 0, 0));
            EnableWhenHello(box, note);
            return p;
        }

        static async void EnableWhenHello(CheckBox box, TextBlock note)
        {
            if (await QuickSignIn.Supported()) box.IsEnabled = true;
            else if (box.IsChecked != true) note.Text = "Set up Windows Hello in Windows Settings (Accounts, then Sign-in options) to use this.";
            else box.IsEnabled = true;
        }
    }
}
