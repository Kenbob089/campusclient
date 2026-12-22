using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    // Settings and Diagnostics, laid out like the WinForms app
    sealed partial class MainWindow
    {
        // a region of a page that rebuilds itself without touching the rest of the page
        sealed class LiveHost : ContentControl
        {
            public Func<UIElement> Build;
            public void Refresh() { Content = Build(); }
        }

        static LiveHost Live(Func<UIElement> build)
        {
            LiveHost h = new LiveHost();
            h.Build = build;
            h.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            h.Refresh();
            return h;
        }

        LiveHost themeHost, navHost, picHost, logoHost;

        CheckBox Toggle(string text, bool on, Action<bool> set)
        {
            CheckBox c = new CheckBox();
            c.Content = text;
            c.IsChecked = on;
            c.Margin = new Thickness(0, 6, 0, 6);
            c.Click += delegate { set(c.IsChecked == true); cfg.Save(); };
            return c;
        }

        UIElement Section(string title, params UIElement[] kids)
        {
            StackPanel p = new StackPanel();
            p.Children.Add(Heading(title));
            foreach (UIElement k in kids) p.Children.Add(k);
            return UI.Card(p, 20);
        }

        static UIElement Gap(double h)
        {
            Border b = new Border();
            b.Height = h;
            return b;
        }

        // Christmas colours: three backgrounds and two accents, shown as plain colour chips in one row
        // the switches that belong to the current theme, shown in Settings and in the full screen settings panel
        void ThemeToggles(Panel tp, Action refresh)
        {
            if (Theme.Current == "Midnight")
            {
                CheckBox ad = Toggle("Adaptive accent: grades and statuses use colours that match what they mean", cfg.AdaptiveAcc, delegate(bool v) { cfg.AdaptiveAcc = v; Theme.AdaptiveAcc = v; cfg.Save(); RestyleInPlace(); });
                ad.Margin = new Thickness(0, 12, 0, 6);
                tp.Children.Add(ad);
            }
            CheckBox fe = Toggle("Automatically switch theme on holidays", cfg.Festive, delegate(bool v) { cfg.Festive = v; Theme.FestiveAuto = v; cfg.Save(); RestyleInPlace(); LogoChanged(); refresh(); });
            fe.Margin = new Thickness(0, 6, 0, 6);
            tp.Children.Add(fe);
            if (Theme.Current != "Christmas") return;
            tp.Children.Add(XmasColours());
            CheckBox pileBox = null;
            CheckBox sn = Toggle("Falling snow", cfg.Snow, delegate(bool v) { cfg.Snow = v; cfg.Save(); ApplySnow(); pileBox.IsEnabled = v; });
            sn.Margin = new Thickness(0, 6, 0, 6);
            tp.Children.Add(sn);
            pileBox = Toggle("Snow piles up on things", cfg.SnowPile, delegate(bool v) { cfg.SnowPile = v; cfg.Save(); ApplySnow(); });
            pileBox.Margin = new Thickness(0, 6, 0, 6);
            pileBox.IsEnabled = cfg.Snow;
            tp.Children.Add(pileBox);
        }

        UIElement XmasColours()
        {
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Margin = new Thickness(0, 12, 0, 6);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                Border sw = new Border();
                sw.Width = 78; sw.Height = 40; sw.CornerRadius = new CornerRadius(10);
                sw.Margin = new Thickness(0, 0, 10, 0);
                sw.Cursor = System.Windows.Input.Cursors.Hand;
                sw.Background = new LinearGradientBrush(Theme.XmasBgDeep(k), Theme.XmasBgColor(k), 35);
                sw.BorderThickness = new Thickness(2);
                if (cfg.XmasBg == k) sw.SetResourceReference(Border.BorderBrushProperty, "T1"); else sw.BorderBrush = Brushes.Transparent;
                sw.ToolTip = Theme.XmasBgNames[k];
                sw.MouseLeftButtonUp += delegate { cfg.XmasBg = k; cfg.Save(); RestyleInPlace(); };
                row.Children.Add(sw);
            }
            Border gap = new Border(); gap.Width = 14; row.Children.Add(gap);
            for (int i = 0; i < 2; i++)
            {
                int k = i;
                Border c = new Border();
                c.Width = 40; c.Height = 40; c.CornerRadius = new CornerRadius(20);
                c.Margin = new Thickness(0, 0, 10, 0);
                c.Cursor = System.Windows.Input.Cursors.Hand;
                c.Background = new SolidColorBrush(Theme.XmasAccColor(k));
                c.BorderThickness = new Thickness(2);
                if (cfg.XmasAcc == k) c.SetResourceReference(Border.BorderBrushProperty, "T1"); else c.BorderBrush = Brushes.Transparent;
                c.ToolTip = k == 0 ? "Red accent" : "Green accent";
                c.MouseLeftButtonUp += delegate { cfg.XmasAcc = k; cfg.Save(); RestyleInPlace(); };
                row.Children.Add(c);
            }
            return row;
        }

        UIElement SwatchCard(ThemeDef d)
        {
            Color bg, surface, accent, text;
            Theme.Preview(d, out bg, out surface, out accent, out text);
            bool sel = string.Equals(d.Name, Theme.Current, StringComparison.OrdinalIgnoreCase);

            Grid prev = new Grid();
            prev.Height = 78;
            Border pb = new Border();
            if (d.Gradient)
            {
                Color bgEnd, acc2;
                Theme.PreviewEnds(d, out bgEnd, out acc2);
                pb.Background = Theme.SmoothGrad(bg, bgEnd, new Point(0, 0), new Point(1, 1));
            }
            else pb.Background = new SolidColorBrush(bg);
            pb.CornerRadius = new CornerRadius(10);
            Grid inner = UI.Cols(0, 1);
            inner.Margin = new Thickness(10);
            Border sf = new Border();
            sf.Width = 46;
            sf.Background = new SolidColorBrush(surface);
            sf.CornerRadius = new CornerRadius(6);
            sf.BorderBrush = new SolidColorBrush(Theme.Mix(bg, text, 0.14));
            sf.BorderThickness = new Thickness(1);
            UI.At(inner, sf, 0);
            StackPanel lines = new StackPanel();
            lines.Margin = new Thickness(10, 4, 0, 0);
            Border l1 = new Border(); l1.Height = 8; l1.MaxWidth = 70; l1.CornerRadius = new CornerRadius(4); l1.HorizontalAlignment = HorizontalAlignment.Stretch; l1.Margin = new Thickness(0, 0, 4, 0);
            if (d.Gradient)
            {
                Color bgEnd2, acc22;
                Theme.PreviewEnds(d, out bgEnd2, out acc22);
                l1.Background = Theme.SmoothGrad(accent, acc22, new Point(0, 0), new Point(1, 0));
            }
            else l1.Background = new SolidColorBrush(accent);
            Border l2 = new Border(); l2.Height = 6; l2.MaxWidth = 52; l2.CornerRadius = new CornerRadius(3); l2.HorizontalAlignment = HorizontalAlignment.Stretch;
            l2.Background = new SolidColorBrush(Theme.Mix(bg, text, 0.45));
            l2.Margin = new Thickness(0, 8, 18, 0);
            lines.Children.Add(l1); lines.Children.Add(l2);
            UI.At(inner, lines, 1);
            pb.Child = inner;
            prev.Children.Add(pb);

            StackPanel p = new StackPanel();
            p.Children.Add(prev);
            TextBlock nm = UI.Text(d.Shown(Theme.Dark), 13.5, sel ? "AccText" : "T1", true);
            nm.Margin = new Thickness(2, 10, 0, 0);
            p.Children.Add(nm);

            Border card = UI.Card(p, 10);
            card.Width = 168;
            card.Margin = new Thickness(0, 0, 14, 14);
            if (sel) { card.SetResourceReference(Border.BorderBrushProperty, "Acc"); card.BorderThickness = new Thickness(2); }
            string name = d.Name;
            Hover(card, "Bg2", "Bg3", delegate { ChangeTheme(name); });
            UI.Lift(card);
            return card;
        }

        // the palette of the Custom (beta) theme: type a hex colour such as #7aa2ff
        UIElement LogoPicker()
        {
            List<string[]> opts = new List<string[]>();
            opts.Add(new string[] { "auto", "Auto" });
            if (Theme.Festive) opts.Add(new string[] { "Christmas", "Christmas" });
            opts.Add(new string[] { "Midnight", "Midnight" });
            opts.Add(new string[] { "Daylight", "Daylight" });
            foreach (ThemeDef d in Theme.All)
            {
                if (d.Name == "Midnight" || d.Name == "Christmas") continue;
                if (d.Name == "Custom" && !cfg.Unlocked) continue;
                opts.Add(new string[] { d.Name, d.Name });
            }
            WrapPanel wp = new WrapPanel();
            foreach (string[] o in opts)
            {
                string key = o[0];
                bool sel = string.Equals(cfg.LogoStyle, key, StringComparison.OrdinalIgnoreCase) || (key == "auto" && (cfg.LogoStyle == null || cfg.LogoStyle.Length == 0));
                StackPanel sp = new StackPanel();
                sp.HorizontalAlignment = HorizontalAlignment.Center;
                UIElement lg = Logo.Element(54, Logo.For(key));
                sp.Children.Add(lg);
                TextBlock cap = UI.Text(o[1], 11.5, sel ? "T1" : "T2", sel);
                cap.HorizontalAlignment = HorizontalAlignment.Center;
                cap.Margin = new Thickness(0, 6, 0, 0);
                sp.Children.Add(cap);
                Border tile = new Border();
                tile.Padding = new Thickness(9, 9, 9, 8);
                tile.Margin = new Thickness(0, 0, 8, 8);
                tile.Width = 90;
                tile.CornerRadius = new CornerRadius(12);
                tile.BorderThickness = new Thickness(2);
                tile.Background = Brushes.Transparent;
                tile.Cursor = System.Windows.Input.Cursors.Hand;
                if (sel) tile.SetResourceReference(Border.BorderBrushProperty, "Acc"); else tile.SetResourceReference(Border.BorderBrushProperty, "Line");
                tile.Child = sp;
                tile.MouseLeftButtonUp += delegate
                {
                    cfg.LogoStyle = key;
                    Logo.Choice = key;
                    cfg.SideNoctua = true; cfg.IconNoctua = true;   // choosing a Noctua logo means using it in the sidebar and as the app icon
                    cfg.Save();
                    logo = null;
                    LogoChanged();
                };
                wp.Children.Add(tile);
            }
            return wp;
        }

        UIElement CustomThemeEditor()
        {
            StackPanel p = new StackPanel();
            p.Margin = new Thickness(0, 4, 0, 14);
            TextBlock head = UI.Text("Custom palette  (beta)", 14.5, "T1", true);
            head.Margin = new Thickness(0, 0, 0, 4);
            p.Children.Add(head);
            p.Children.Add(UI.Wrap("Type a hex colour like #7aa2ff, or click a swatch to pick one. The background, sidebar and text colours are used in dark mode (leave the sidebar or text empty for automatic); the accent is used in both modes.", 12.5, "T3"));
            string[] labels = new string[] { "Background", "Accent", "Text", "Sidebar" };
            string[] vals = new string[] { cfg.CustomBase, cfg.CustomAccent, cfg.CustomText, cfg.CustomSide };
            for (int i = 0; i < 4; i++)
            {
                int ix = i;
                Grid row = UI.Cols(0, 0, 0);
                row.Margin = new Thickness(0, 10, 0, 0);
                row.HorizontalAlignment = HorizontalAlignment.Left;
                TextBlock lb = UI.Text(labels[i], 13.5, "T2", false);
                lb.Width = 100; lb.VerticalAlignment = VerticalAlignment.Center;
                UI.At(row, lb, 0);
                TextBox tb = UI.Input(i >= 2 ? "automatic" : "#rrggbb", vals[i]);
                tb.Width = 130;
                tb.Margin = new Thickness(0, 0, 12, 0);
                Border sw = new Border();
                sw.Width = 36; sw.Height = 28; sw.CornerRadius = new CornerRadius(8);
                sw.BorderThickness = new Thickness(1);
                sw.SetResourceReference(Border.BorderBrushProperty, "Line2");
                Action paint = delegate
                {
                    Color c;
                    if (Theme.TryHex(tb.Text, out c)) sw.Background = new SolidColorBrush(c); else sw.Background = Brushes.Transparent;
                };
                paint();
                tb.TextChanged += delegate
                {
                    paint();
                    Color c;
                    bool ok = Theme.TryHex(tb.Text, out c);
                    if (!ok && !(ix >= 2 && tb.Text.Trim().Length == 0)) return;
                    if (ix == 0) cfg.CustomBase = tb.Text.Trim();
                    else if (ix == 1) cfg.CustomAccent = tb.Text.Trim();
                    else if (ix == 2) cfg.CustomText = tb.Text.Trim();
                    else cfg.CustomSide = tb.Text.Trim();
                    cfg.Save();
                    ApplyTheme();
                };
                UI.At(row, tb, 1);
                UI.At(row, sw, 2);
                p.Children.Add(row);
                // click the swatch to open a colour picker under this row
                ContentControl pickHost = new ContentControl();
                p.Children.Add(pickHost);
                sw.Cursor = System.Windows.Input.Cursors.Hand;
                sw.ToolTip = "Pick a colour";
                sw.MouseLeftButtonUp += delegate
                {
                    if (pickHost.Content != null) { pickHost.Content = null; return; }
                    Color cur;
                    if (!Theme.TryHex(tb.Text, out cur)) cur = Color.FromRgb(128, 128, 128);
                    pickHost.Content = ColorPick.Build(cur, delegate(Color nc) { tb.Text = ColorPick.Hex(nc); });
                };
            }
            return p;
        }

        UIElement NavEditor()
        {
            List<string[]> all = NavItems(true);
            List<string> hidden = new List<string>(cfg.NavHide.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            StackPanel col = new StackPanel();
            for (int i = 0; i < all.Count; i++)
            {
                string[] d = all[i];
                int idx = i;
                bool locked = d[0] == "settings";
                Grid g = UI.Cols(0, 1, 0, 0, 0);
                g.Margin = new Thickness(0, 4, 0, 4);
                TextBlock ic = UI.Icon(d[2], 16, "T2");
                ic.Width = 34;
                UI.At(g, ic, 0);
                TextBlock nm = UI.Text(d[1], 14, "T1", false);
                nm.VerticalAlignment = VerticalAlignment.Center;
                UI.At(g, nm, 1);
                CheckBox vis = new CheckBox();
                vis.Content = "Show";
                vis.IsChecked = locked || !hidden.Contains(d[0]);
                vis.IsEnabled = !locked;
                vis.Margin = new Thickness(0, 0, 18, 0);
                vis.VerticalAlignment = VerticalAlignment.Center;
                string key = d[0];
                vis.Click += delegate
                {
                    if (vis.IsChecked == true) hidden.Remove(key); else if (!hidden.Contains(key)) hidden.Add(key);
                    SaveNav(all, hidden);
                };
                UI.At(g, vis, 2);
                Button up = UI.Btn("", "Ghost", delegate
                {
                    string[] t = all[idx]; all[idx] = all[idx - 1]; all[idx - 1] = t;
                    SaveNav(all, hidden);
                });
                up.FontFamily = (FontFamily)Application.Current.Resources["Icons"];
                up.Padding = new Thickness(12, 8, 12, 8);
                up.IsEnabled = i > 0;
                up.Margin = new Thickness(0, 0, 6, 0);
                UI.At(g, up, 3);
                Button dn = UI.Btn("", "Ghost", delegate
                {
                    string[] t = all[idx]; all[idx] = all[idx + 1]; all[idx + 1] = t;
                    SaveNav(all, hidden);
                });
                dn.FontFamily = (FontFamily)Application.Current.Resources["Icons"];
                dn.Padding = new Thickness(12, 8, 12, 8);
                dn.IsEnabled = i < all.Count - 1;
                UI.At(g, dn, 4);
                col.Children.Add(g);
            }
            Button reset = UI.Btn("Reset sidebar", "Ghost", delegate { cfg.NavOrder = ""; cfg.NavHide = ""; cfg.Save(); BuildNavItems(); if (navHost != null) navHost.Refresh(); });
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Margin = new Thickness(0, 10, 0, 0);
            col.Children.Add(reset);
            return UI.Card(col, 20);
        }

        // one picture setting in its own card: a preview, what it is using right now and the buttons for it
        UIElement PicCard(string title, string status, UIElement preview, params Button[] btns)
        {
            Grid g = UI.Cols(0, 1);
            FrameworkElement pv = (FrameworkElement)preview;
            pv.Margin = new Thickness(0, 0, 20, 0);
            pv.VerticalAlignment = VerticalAlignment.Top;
            UI.At(g, pv, 0);
            StackPanel info = new StackPanel();
            info.Children.Add(UI.Text(title, 15, "T1", true));
            info.Children.Add(UI.Margin(UI.Text(status, 12.5, "T2", false), 0, 2, 0, 12));
            WrapPanel row = new WrapPanel();
            foreach (Button b in btns) { b.Margin = new Thickness(0, 0, 8, 8); row.Children.Add(b); }
            info.Children.Add(row);
            UI.At(g, info, 1);
            Border card = UI.Card(g, 20);
            card.Margin = new Thickness(0, 0, 0, 14);
            return card;
        }

        UIElement PhotoPreview()
        {
            Border b = new Border();
            b.Width = 76; b.Height = 76;
            b.CornerRadius = new CornerRadius(38);
            if (photo != null) { ImageBrush ib = new ImageBrush(photo); ib.Stretch = Stretch.UniformToFill; b.Background = ib; }
            else
            {
                b.SetResourceReference(Border.BackgroundProperty, "AccSoft");
                TextBlock it = UI.Text(Rows.Initials(current != null ? current.Name : ""), 26, "AccText", true);
                it.HorizontalAlignment = HorizontalAlignment.Center; it.VerticalAlignment = VerticalAlignment.Center;
                b.Child = it;
            }
            return b;
        }

        UIElement PageSettings()
        {
            List<UIElement> kids = new List<UIElement>();

            kids.Add(PageKit.Section("Appearance"));
            string[] modeKeys = new string[] { "system", "light", "dark" };
            kids.Add(SuSeg(new string[] { "System", "Light", "Dark" }, Math.Max(0, Array.IndexOf(modeKeys, cfg.Mode)), delegate(int k) { ChangeMode(modeKeys[k]); }));

            kids.Add(PageKit.Section("Accent theme"));
            themeHost = Live(delegate
            {
                StackPanel tp = new StackPanel();
                Button themesBtn = UI.Btn(cfg.ThemesOpen ? "Hide themes" : "Show all themes", "Ghost", delegate { cfg.ThemesOpen = !cfg.ThemesOpen; cfg.Save(); themeHost.Refresh(); });
                themesBtn.HorizontalAlignment = HorizontalAlignment.Left;
                themesBtn.Margin = new Thickness(0, 0, 0, 14);
                tp.Children.Add(themesBtn);
                if (cfg.ThemesOpen)
                {
                    WrapPanel sw = new WrapPanel();
                    foreach (ThemeDef d in Theme.All) { if (d.Name == "Custom" && !cfg.Unlocked) continue; if (Theme.IsHoliday(d.Name) && d.Name != Theme.Holiday) continue; sw.Children.Add(SwatchCard(d)); }
                    tp.Children.Add(sw);
                }
                if (cfg.Theme.Equals("Custom", StringComparison.OrdinalIgnoreCase)) tp.Children.Add(CustomThemeEditor());
                ThemeToggles(tp, delegate { themeHost.Refresh(); });
                if (!cfg.ThemesOpen) tp.Children.Add(UI.Text("Current accent: " + Theme.Find(Theme.Current).Shown(Theme.Dark), 13.5, "T2", false));
                return tp;
            });
            kids.Add(themeHost);

            kids.Add(PageKit.Section("Grades"));
            kids.Add(Toggle("Count dropped classes in my GPA", cfg.CountDropped, delegate(bool v) { cfg.CountDropped = v; }));
            kids.Add(Toggle("Show a rounded number (92) instead of a letter grade (A-)", cfg.NumbersOnly, delegate(bool v) { cfg.NumbersOnly = v; Theme.NumbersOnly = v; }));

            kids.Add(PageKit.Section("Attendance"));
            kids.Add(Toggle("Show days absent instead of number of total absences", cfg.AbsDays, delegate(bool v) { cfg.AbsDays = v; cfg.Save(); }));

            kids.Add(PageKit.Section("Notifications"));
            Action refreshLead = null;
            kids.Add(Toggle("Notify me before a class starts", cfg.NotifyStart, delegate(bool v) { cfg.NotifyStart = v; cfg.Save(); ApplyTray(false); refreshLead(); }));
            kids.Add(Toggle("Notify me before a class ends", cfg.NotifyEnd, delegate(bool v) { cfg.NotifyEnd = v; cfg.Save(); ApplyTray(false); refreshLead(); }));
            CheckBox trayBox = Toggle("Keep running in the system tray when I close the window (so reminders keep working)", cfg.TrayOnClose && !cfg.NoTray, delegate(bool v) { cfg.TrayOnClose = v; cfg.Save(); ApplyTray(false); });
            trayBox.IsEnabled = !cfg.NoTray;
            kids.Add(trayBox);
            kids.Add(Toggle("Show notifications inside the app (a pop-up in the top right instead of Windows and the tray icon)", cfg.NoTray, delegate(bool v)
            {
                cfg.NoTray = v;
                if (v) cfg.TrayOnClose = false;   // in-app notifications replace the tray icon
                cfg.Save(); ApplyTray(false);
                trayBox.IsChecked = cfg.TrayOnClose;
                trayBox.IsEnabled = !v;
            }));
            kids.Add(Toggle("Tell me when there is a new assignment or grade (checked every minute)", cfg.NotifyNew, delegate(bool v) { cfg.NotifyNew = v; }));
            UIElement leadLbl = UI.Margin(UI.Text("HOW EARLY", 11.5, "T3", true), 2, 10, 0, 8);
            kids.Add(leadLbl);
            int[] leads = new int[] { 0, 1, 2, 5, 10, 15 };
            UIElement leadSeg = SuSeg(new string[] { "On time", "1 min", "2 min", "5 min", "10 min", "15 min" }, Math.Max(0, Array.IndexOf(leads, cfg.NotifyLead)), delegate(int k) { cfg.NotifyLead = leads[k]; cfg.Save(); });
            kids.Add(leadSeg);
            refreshLead = delegate
            {
                bool en = cfg.NotifyStart || cfg.NotifyEnd;   // the lead time only matters when a reminder is on
                leadLbl.Opacity = en ? 1 : 0.4; leadSeg.Opacity = en ? 1 : 0.4; leadSeg.IsEnabled = en;
            };
            refreshLead();
            Button test = UI.Btn("Send a test notification", "Ghost", delegate { Toast("Noctua", "Notifications are working. You will see class reminders here."); });
            test.HorizontalAlignment = HorizontalAlignment.Left;
            test.Margin = new Thickness(0, 14, 0, 0);
            kids.Add(test);

            kids.Add(PageKit.Section("Sidebar"));
            kids.Add(UI.Margin(UI.Text("Reorder the buttons or switch them off. Settings is always available.", 13.5, "T2", false), 0, -4, 0, 12));
            navHost = Live(delegate { return NavEditor(); });
            kids.Add(navHost);

            kids.Add(PageKit.Section("Pictures"));
            picHost = Live(delegate
            {
                StackPanel pp = new StackPanel();
                bool ownPhoto = File.Exists(Disk.At("photo.png"));
                Button ph1 = UI.Btn("Upload photo", "Ghost", delegate { CropPicture("photo"); });
                Button ph2 = UI.Btn("Campus photo", "Ghost", delegate { RemoveCustom("photo.png", true); });
                Button ph3 = UI.Btn(cfg.HidePhoto ? "Show photo" : "Hide photo", "Ghost", delegate { cfg.HidePhoto = !cfg.HidePhoto; cfg.Save(); UpdateTop(); picHost.Refresh(); });
                pp.Children.Add(PicCard("Profile photo", ownPhoto ? "Using your own picture." : (photo != null ? "Using the photo from Campus." : "No photo yet."), PhotoPreview(), ph1, ph2, ph3));

                if (cfg.Unlocked)
                {
                bool ownIcon = OwnIcon;
                Button ic1 = UI.Btn("Upload", "Ghost", delegate { CropPicture("icon"); });
                Button ic2 = UI.Btn("Campus logo", "Ghost", delegate { UseCampusLogoAsIcon(); });
                Button ic3 = UI.Btn("Noctua logo", "Ghost", delegate { UseMoonAsIcon(); });
                pp.Children.Add(PicCard("App icon", ownIcon ? "Using your own icon in the taskbar and tray." : "Using the Noctua logo in the taskbar and tray.", AppMark(76), ic1, ic2, ic3));
                }

                bool ownLogo = !cfg.SideNoctua && File.Exists(Disk.At("logo.png"));
                Button lg1 = UI.Btn("Upload", "Ghost", delegate { CropPicture("logo"); });
                Button lg2 = UI.Btn("Campus logo", "Ghost", delegate { RemoveCustom("logo.png", false); });
                Button lg3 = UI.Btn("Noctua logo", "Ghost", delegate { UseMoonAsLogo(); });
                pp.Children.Add(PicCard("School logo", cfg.SideNoctua ? "Using the Noctua logo in the sidebar." : (ownLogo ? "Using your own logo in the sidebar." : (logo != null ? "Using the logo from your school's Campus site in the sidebar." : "No school logo found yet.")), LogoMark(76), lg1, lg2, lg3));
                return pp;
            });
            kids.Add(picHost);

            kids.Add(PageKit.Section("Noctua logo"));
            kids.Add(UI.Margin(UI.Text("Follows your theme unless you pick one. It is used in the sidebar, the taskbar and the tray.", 13.5, "T2", false), 0, -4, 0, 12));
            logoHost = Live(delegate { return LogoPicker(); });
            kids.Add(logoHost);

            kids.Add(PageKit.Section("Period names"));
            kids.Add(UI.Margin(UI.Text("How a class's period is written on the Classes and Home pages.", 13.5, "T2", false), 0, -4, 0, 12));
            kids.Add(SuSeg(new string[] { "As Campus names them", "Periods" }, cfg.PeriodNames, delegate(int k) { cfg.PeriodNames = k; cfg.Save(); }));

            kids.Add(PageKit.Section("Schedule and rotating days"));
            string rot = cfg.RotOn ? "Rotating days: " + cfg.RotLabels + "." : "Rotating days are off.";
            string sched = cfg.GridDays.Count == 0
                ? "No schedule yet. Set up your letter days and times once to see what is happening now, what is next and how long is left."
                : cfg.GridDays.Count + " letter day" + (cfg.GridDays.Count == 1 ? "" : "s") + " (" + string.Join(", ", cfg.GridDays.ToArray()) + "), " + cfg.GridStarts.Count + " rows.  " + rot;
            Button guide = UI.Btn("Schedule setup", "Pill", delegate { StartScheduleEdit(); });
            guide.HorizontalAlignment = HorizontalAlignment.Left;
            guide.Margin = new Thickness(0, 14, 0, 0);
            StackPanel sc = new StackPanel();
            sc.Children.Add(UI.Wrap(sched, 13.5, "T2"));
            sc.Children.Add(guide);
            kids.Add(UI.Card(sc, 20));

            kids.Add(PageKit.Section("Refresh"));
            int[] mins = new int[] { 5, 15, 30, 0 };
            kids.Add(SuSeg(new string[] { "Every 5 min", "Every 15 min", "Every 30 min", "Off" }, Math.Max(0, Array.IndexOf(mins, cfg.Interval)), delegate(int k) { cfg.Interval = mins[k]; cfg.Save(); ApplyInterval(); }));

            kids.Add(PageKit.Section("Accessibility"));
            LiveHost zoomHost = null;
            zoomHost = Live(delegate
            {
                StackPanel zp = new StackPanel();
                zp.Children.Add(UI.Text("Zoom: " + Math.Round(cfg.Zoom * 100) + "%", 14, "T1", true));
                zp.Children.Add(UI.Margin(UI.Wrap("Makes everything bigger or smaller, including menus and pop-up windows. You can also hold Ctrl and scroll, or press Ctrl and plus or minus.", 12.5, "T3"), 0, 4, 0, 10));
                Button zo = UI.Btn("Zoom out", "Ghost", delegate { SetZoom(cfg.Zoom - 0.1); zoomHost.Refresh(); });
                Button zi = UI.Btn("Zoom in", "Ghost", delegate { SetZoom(cfg.Zoom + 0.1); zoomHost.Refresh(); });
                Button zr = UI.Btn("Reset zoom", "Ghost", delegate { SetZoom(1.0); zoomHost.Refresh(); });
                zr.IsEnabled = Math.Abs(cfg.Zoom - 1.0) > 0.001;
                zo.Margin = new Thickness(0, 0, 8, 0); zi.Margin = new Thickness(0, 0, 8, 0);
                StackPanel zb = UI.Row(zo, zi, zr);
                zp.Children.Add(zb);
                return zp;
            });
            kids.Add(zoomHost);

            kids.Add(PageKit.Section("Updates"));
            kids.Add(UpdatesSection());

            kids.Add(PageKit.Section("More"));
            Button d1 = UI.Btn("Diagnostics", "Ghost", delegate { Go("debug"); });
            Button d2 = UI.Btn("Open data folder", "Ghost", delegate { try { Process.Start(new ProcessStartInfo(Disk.Dir()) { UseShellExecute = true }); } catch (Exception) { } });
            FrameworkElement quickRow = QuickSignInSetting();
            Button d3 = UI.Btn("Sign out", "Ghost", delegate { SignOut(); });
            d1.Margin = new Thickness(0, 0, 8, 0); d2.Margin = new Thickness(0, 0, 8, 0);
            kids.Add(UI.Margin(quickRow, 0, 0, 0, 10));
            kids.Add(UI.Row(d1, d2, d3));

            TextBlock ver = UI.Text("Noctua  \u00B7  version " + AppVersion, 11, "T3", false);
            ver.Margin = new Thickness(2, 28, 0, 0);
            ver.Opacity = 0.8;
            ver.Background = Brushes.Transparent;
            ver.MouseLeftButtonUp += delegate { VersionTap(); };
            kids.Add(ver);

            return Body(kids.ToArray());
        }

        int verTaps;
        DateTime verLast = DateTime.MinValue;
        void VersionTap()
        {
            if ((DateTime.Now - verLast).TotalSeconds > 4) verTaps = 0;
            verLast = DateTime.Now;
            if (++verTaps < 8) return;
            verTaps = 0;
            cfg.Unlocked = !cfg.Unlocked;
            if (cfg.Unlocked)
            {
                cfg.Save();
                Notify("Noctua", "You unlocked special features! \U0001F38A", "settings");
            }
            else
            {
                if (cfg.Theme.Equals("Custom", StringComparison.OrdinalIgnoreCase)) { cfg.Theme = "Midnight"; ChangeTheme("Midnight"); }
                cfg.Save();
                Notify("Noctua", "Special features disabled.", "settings");
            }
            UpdateIcon();   // a custom app icon only counts while the special features are on
            CheckUpdates(true);   // the beta channel only counts while they are on
            ShowView(false);
        }

        public const int Updates = 43;
        public static readonly string AppVersion = Updater.CurrentText;

        // ------------------------------------------------------------ diagnostics
        string ReportText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Noctua diagnostics");
            sb.AppendLine("Generated: " + DateTime.Now.ToString("F"));
            sb.AppendLine("Contains endpoint names, HTTP status and field names only. No grades, names or other values.");
            sb.AppendLine();
            if (snap != null)
            {
                foreach (DiagRow d in snap.Diag)
                {
                    sb.AppendLine(d.Key + "  " + d.Path + "  status=" + d.Status + "  ok=" + d.Ok + "  bytes=" + d.Bytes
                        + (d.Records > 0 ? "  records=" + d.Records : "")
                        + (d.Error != null ? "  error=" + d.Error : ""));
                    if (d.Shape != null) sb.AppendLine(d.Shape);
                    sb.AppendLine();
                }
                if (snap.Modules.Count > 0)
                {
                    List<string> mo = new List<string>();
                    foreach (KeyValuePair<string, bool> kv in snap.Modules) mo.Add(kv.Key + "=" + (kv.Value ? "on" : "off"));
                    mo.Sort();
                    sb.AppendLine("Portal modules (what the school switched on): " + string.Join(", ", mo.ToArray()));
                }
                sb.AppendLine("Address discovery: " + (snap.DiscoverNote.Length > 0 ? snap.DiscoverNote : "not needed"));
                sb.AppendLine("Calendar: " + snap.CalStats);
                foreach (string dl2 in ScheduleDebug()) sb.AppendLine(dl2);
                sb.AppendLine("Bell schedules found on the site: " + snap.AutoBells.Count + "; classes with period placements: " + snap.Roster.FindAll(delegate(RosterItem q) { return q.Places.Count > 0; }).Count);
                foreach (string dl in snap.DiscoverLog) sb.AppendLine("  discovery: " + dl);
                foreach (Course dc in snap.Courses)
                    if (dc.Dropped) sb.AppendLine("  dropped class: term=" + dc.Term + " ends=" + (dc.EndDate.HasValue ? dc.EndDate.Value.ToString("yyyy-MM-dd") : "none") + " score=" + (dc.Percent.HasValue || dc.Letter.Length > 0 ? "yes" : "no")
                        + " hiddenFromLaterQuarters=" + snap.GoneIn(dc.Name, dc.Section, true, dc.EndDate, snap.Terms.Count > 0 ? snap.Terms[snap.Terms.Count - 1] : ""));
                foreach (KeyValuePair<string, DateTime[]> td in snap.TermDates) sb.AppendLine("  term " + td.Key + ": " + td.Value[0].ToString("yyyy-MM-dd") + " to " + td.Value[1].ToString("yyyy-MM-dd"));
                for (int mi2 = 0; mi2 < snap.Messages.Count && mi2 < 2; mi2++)
                {
                    Msg mm = snap.Messages[mi2];
                    sb.AppendLine("  message shape: url='" + System.Text.RegularExpressions.Regex.Replace(mm.Url ?? "", @"\d+", "#") + "' hasId=" + (mm.Id.Length > 0) + " hasContext=" + (mm.ContextId.Length > 0) + " hasRecipient=" + (mm.RecipientId.Length > 0)
                        + " idEqualsContext=" + (mm.Id == mm.ContextId));
                }
                sb.AppendLine(photo != null ? "Photo: loaded" : "Photo: none");
                sb.AppendLine(logo != null ? "Logo: loaded" : "Logo: none");
                sb.AppendLine("Parsed: students=" + snap.Students.Count + " courses=" + snap.Courses.Count + " terms=" + snap.Terms.Count
                    + " assignments=" + snap.Assigns.Count + " roster=" + snap.Roster.Count + " attendance=" + snap.Attendance.Count
                    + " messages=" + snap.Messages.Count + " notices=" + snap.Notices.Count + " documents=" + snap.Docs.Count
                    + " dropped=" + snap.Courses.FindAll(delegate(Course c) { return c.Dropped; }).Count
                    + " calendarDays=" + snap.CalDays.Count);
                if (current != null)
                    sb.AppendLine("Profile: id=" + (current.Number.Length > 0 ? "yes" : "no") + " grade=" + (current.Grade.Length > 0 ? "yes" : "no")
                        + " school=" + (current.School.Length > 0 ? "yes" : "no"));
                if (api != null)
                {
                    string[] disc = api.DiscoveredPaths();
                    int shown = 0;
                    sb.AppendLine();
                    sb.AppendLine("Portal addresses that look relevant:");
                    foreach (string p in disc)
                    {
                        if (shown >= 60) break;
                        if (Regex.IsMatch(p, "messag|inbox|notice|announce|document|attend|absen|picture|photo|logo|assign|calendar|schedule", RegexOptions.IgnoreCase))
                        {
                            sb.AppendLine(p);
                            shown++;
                        }
                    }
                }
            }
            else sb.AppendLine("No data loaded yet.");
            if (api != null)
            {
                string[] sn = api.SeenList();
                if (sn.Length > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Addresses the portal's own pages asked for (names only):");
                    foreach (string x in sn) sb.AppendLine(x);
                }
            }
            if (moreDiag.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("More pages (last look):");
                foreach (string x in moreDiag) sb.AppendLine(x);
            }
            if (snap != null && snap.AttFields.Length > 0) { sb.AppendLine(); sb.AppendLine("Attendance event fields: " + snap.AttFields); }
            sb.AppendLine();
            sb.AppendLine("Settings: mode=" + cfg.Mode + " theme=" + cfg.Theme + " rail=" + (cfg.RailCollapsed ? "collapsed" : "open") + " notify=" + cfg.NotifyStart + "/" + cfg.NotifyEnd + "/" + cfg.NotifyLead
                + " dropGpa=" + cfg.CountDropped + " numbers=" + cfg.NumbersOnly + " schedules=" + cfg.Schedules.Count + " periodMap=" + cfg.PeriodMap.Count
                + " dayScheds=" + cfg.DayScheds.Count + " rotation=" + cfg.RotOn + " setupDone=" + cfg.SetupDone);
            sb.AppendLine();
            sb.AppendLine("App log (last 80 lines):");
            foreach (string ln in Log.Tail(80)) sb.AppendLine(ln);
            return sb.ToString();
        }

        // structure only: which periods and schedule names exist and how today was worked out, never class names
        List<string> ScheduleDebug()
        {
            List<string> l = new List<string>();
            try
            {
                l.Add("Schedule debug:");
                DayPlan p = Sched.Plan(cfg, snap, term, DateTime.Today);
                l.Add("  today=" + DateTime.Today.ToString("yyyy-MM-dd ddd") + " schoolDay=" + p.School + " dayLabel='" + p.DayLabel + "' (" + p.LabelFrom + ") bellSchedule='" + (p.Sched != null ? p.Sched.Name : "none") + "' slots=" + p.Slots.Count);
                foreach (Slot s in p.Slots)
                {
                    string src;
                    string v;
                    if (cfg.PeriodMap.TryGetValue(Settings.PeriodKey("", s.B.Label, p.DayLabel), out v) || cfg.PeriodMap.TryGetValue(Settings.PeriodKey("", s.B.Label, ""), out v)) src = "you chose";
                    else src = s.IsClass ? "from Campus" : "no class";
                    l.Add("  period '" + s.B.Label + "' " + s.B.Text() + " -> " + (s.IsClass ? "class" : (s.Free ? "free" : "block")) + " (" + src + ")");
                }
                l.Add("  roster placements (period names and schedule names only):");
                foreach (RosterItem r in snap.Roster)
                {
                    List<string> ps = new List<string>();
                    foreach (Placement pl in r.Places) ps.Add("[" + pl.Term + ": " + pl.Name + " / " + pl.SchedName + "]");
                    l.Add("    dropped=" + r.Dropped + " " + string.Join(" ", ps.ToArray()));
                }
                string[] labels = Sched.AllLabels(cfg, snap);
                l.Add("  day labels (" + labels.Length + "): " + string.Join(", ", labels));
            }
            catch (Exception ex) { l.Add("  could not build schedule debug: " + ex.Message); Log.Error("ScheduleDebug", ex); }
            return l;
        }

        UIElement PageDebug()
        {
            Button copy = UI.Btn("Copy report", "Pill", null);
            copy.Click += delegate
            {
                try { Clipboard.SetText(ReportText()); copy.Content = "Copied"; }
                catch (Exception) { copy.Content = "Could not copy"; }
            };
            Button again = UI.Btn("Run again", "Ghost", delegate { RefreshData(); });
            Button log = UI.Btn("Open log file", "Ghost", delegate { try { Process.Start(new ProcessStartInfo(Log.PathOf()) { UseShellExecute = true }); } catch (Exception) { } });
            again.Margin = new Thickness(8, 0, 8, 0);
            StackPanel bar = UI.Row(copy, again, log);
            bar.Margin = new Thickness(0, 0, 0, 8);
            CheckBox legacy = Toggle("Legacy addresses (try the old guessed addresses again, even ones that failed before)", cfg.Legacy, delegate(bool v)
            {
                cfg.Legacy = v; Api.Legacy = v; cfg.Save();
            });
            legacy.Margin = new Thickness(0, 0, 0, 14);

            List<ItemSpec> items = new List<ItemSpec>();
            if (snap != null)
            {
                foreach (DiagRow d in snap.Diag)
                {
                    ItemSpec it = new ItemSpec();
                    it.Title = d.Key + "   " + d.Path;
                    it.Sub = d.Error != null ? d.Error : "HTTP " + d.Status + "  ·  " + Math.Round(d.Bytes / 1024.0, 1) + " KB" + (d.Records > 0 ? "  ·  " + d.Records + " records" : "");
                    it.Badge = d.Ok ? "OK" : "Failed";
                    it.BadgeBg = d.Ok ? "AccSoft" : "BadSoft";
                    it.BadgeFg = d.Ok ? "AccText" : "Bad";
                    items.Add(it);
                }
                ItemSpec p = new ItemSpec();
                p.Title = "Parsed";
                p.Sub = snap.Students.Count + " students  ·  " + snap.Courses.Count + " courses  ·  " + snap.Assigns.Count
                    + " assignments  ·  " + snap.Roster.Count + " in schedule  ·  " + snap.Messages.Count + " messages  ·  "
                    + snap.Notices.Count + " announcements  ·  " + snap.Docs.Count + " documents";
                items.Add(p);
            }
            UIElement main = PageKit.ListCard("", "Nothing yet. Press Refresh.", items);

            List<ItemSpec> recent = new List<ItemSpec>();
            string[] tail = Log.Tail(14);
            for (int i = tail.Length - 1; i >= 0; i--)
            {
                ItemSpec it = new ItemSpec();
                it.Title = tail[i].Length > 150 ? tail[i].Substring(0, 150) + "…" : tail[i];
                it.Bold = false;
                recent.Add(it);
            }
            UIElement rec = PageKit.ListCard("Recent activity (also in the copied report)", "Nothing logged yet.", recent);
            ((FrameworkElement)rec).Margin = new Thickness(0, 18, 0, 0);
            return Body(bar, legacy, main, rec);
        }
    }
}
