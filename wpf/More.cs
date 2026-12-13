using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    // The "More" tabs of the Campus portal (address, health, lockers...) in one popup window, with quick links.
    partial class MainWindow
    {
        class MoreTab
        {
            public string Key, Title, Words;
            public string[] Paths;
            public MoreTab(string key, string title, string words, params string[] paths) { Key = key; Title = title; Words = words; Paths = paths; }
        }

        static readonly MoreTab[] MoreTabs = new MoreTab[]
        {
            new MoreTab("address", "Address Information", "address", "address", "addresses", "student/address", "demographics/address"),
            new MoreTab("assessments", "Assessments", "assess|test", "assessments", "assessment/results", "testScores", "student/assessments"),
            new MoreTab("behavior", "Behavior", "behav|discipline", "behavior", "behaviors", "behavior/summary", "student/behavior"),
            new MoreTab("contacts", "Contact List", "contact", "contacts", "contactList", "emergencyContacts", "student/contacts"),
            new MoreTab("demographics", "Demographics", "demograph", "demographics", "student/demographics"),
            new MoreTab("family", "Family Information", "family|household", "family", "familyInformation", "household", "student/family"),
            new MoreTab("health", "Health", "health|immun", "health", "healthInformation", "student/health"),
            new MoreTab("lockers", "Lockers", "locker", "lockers", "locker", "student/lockers"),
            new MoreTab("transportation", "Transportation", "transport|bus", "transportation", "transport", "student/transportation"),
            new MoreTab("it", "IT Information", "itinfo|technology|\\bit\\b", "itInformation", "technology", "student/itInformation"),
            new MoreTab("gpa", "Rolling Cum GPA", "gpa|cum", "rollingCumGpa", "rollingCumulativeGpa", "gpa", "cumulativeGpa")
        };

        Window moreWin;
        readonly Dictionary<string, string> moreCache = new Dictionary<string, string>();   // tab key -> what the portal answered
        readonly HashSet<string> moreLoading = new HashSet<string>();
        string moreKey = "address";
        ContentControl moreHost;
        TextBlock moreTitle;
        Button moreOpen;
        readonly Dictionary<string, Border> moreNav = new Dictionary<string, Border>();

        static string MoreGlyph(string key)
        {
            switch (key)
            {
                case "address": return "\uE80F";
                case "assessments": return "\uE73E";
                case "behavior": return "\uE7C1";
                case "contacts": return "\uE77B";
                case "demographics": return "\uE716";
                case "family": return "\uE902";
                case "health": return "\uEB51";
                case "lockers": return "\uE72E";
                case "transportation": return "\uE707";
                case "it": return "\uE7F4";
                case "gpa": return "\uE734";
            }
            return "\uE8A5";
        }

        // a row in the left list: an icon in a soft square and a label
        Border MoreNavRow(string glyph, string label, bool quick, Action go)
        {
            Grid g = UI.Cols(0, 1);
            Border ib = new Border();
            ib.Width = 30; ib.Height = 30; ib.CornerRadius = new CornerRadius(8);
            ib.Margin = new Thickness(0, 0, 10, 0);
            ib.SetResourceReference(Border.BackgroundProperty, quick ? "Bg4" : "AccSoft");
            TextBlock ig = new TextBlock();
            ig.Text = glyph;
            ig.FontFamily = new FontFamily("Segoe MDL2 Assets");
            ig.FontSize = 14;
            ig.HorizontalAlignment = HorizontalAlignment.Center;
            ig.VerticalAlignment = VerticalAlignment.Center;
            ig.SetResourceReference(TextBlock.ForegroundProperty, quick ? "T2" : "AccText");
            ib.Child = ig;
            UI.At(g, ib, 0);
            TextBlock t = UI.Text(label, 13.5, "T1", false);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            UI.At(g, t, 1);
            Border row = new Border();
            row.CornerRadius = new CornerRadius(10);
            row.Padding = new Thickness(8, 7, 8, 7);
            row.Margin = new Thickness(0, 1, 0, 1);
            row.Background = Brushes.Transparent;
            row.Cursor = System.Windows.Input.Cursors.Hand;
            row.Child = g;
            row.MouseLeftButtonUp += delegate { go(); };
            return row;
        }

        void OpenMoreInfo()
        {
            if (moreWin != null) { try { moreWin.Activate(); if (moreWin.WindowState == WindowState.Minimized) moreWin.WindowState = WindowState.Normal; return; } catch (Exception) { moreWin = null; } }
            moreNav.Clear();

            // left: the pages, then the quick links
            StackPanel nav = new StackPanel();
            nav.Margin = new Thickness(14, 18, 14, 18);
            nav.Children.Add(UI.Margin(UI.Text("More", 22, "T1", true), 8, 0, 0, 0));
            string who = current != null ? current.Name : "";
            if (who.Length > 0) nav.Children.Add(UI.Margin(UI.Text(who, 12.5, "T3", false), 8, 2, 0, 14));
            else nav.Children.Add(UI.Margin(UI.Text("Campus portal", 12.5, "T3", false), 8, 2, 0, 14));
            nav.Children.Add(UI.Margin(UI.Text("PAGES", 11, "T3", true), 8, 0, 0, 4));
            foreach (MoreTab t in MoreTabs)
            {
                MoreTab tt = t;
                Border r = MoreNavRow(MoreGlyph(t.Key), t.Title, false, delegate { moreKey = tt.Key; MoreShow(); });
                moreNav[t.Key] = r;
                nav.Children.Add(r);
            }
            nav.Children.Add(UI.Margin(UI.Text("QUICK LINKS", 11, "T3", true), 8, 18, 0, 4));
            nav.Children.Add(MoreNavRow("\uE774", "Open Campus", true, delegate { OpenSite(); }));
            nav.Children.Add(MoreNavRow("\uE8A7", "Open Campus in my browser", true, delegate { OpenSiteExternal(); }));
            nav.Children.Add(MoreNavRow("\uE9D9", "Grades", true, delegate { Go("grades"); }));
            nav.Children.Add(MoreNavRow("\uE7C3", "Assignments", true, delegate { Go("assignments"); }));
            nav.Children.Add(MoreNavRow("\uE787", "Schedule", true, delegate { Go("schedule"); }));
            nav.Children.Add(MoreNavRow("\uE8D4", "Attendance", true, delegate { Go("attendance"); }));
            nav.Children.Add(MoreNavRow("\uE8A5", "Documents", true, delegate { Go("docs"); }));
            nav.Children.Add(MoreNavRow("\uE715", "Inbox", true, delegate { Go("inbox"); }));
            ScrollViewer navScroll = UI.Scroll(nav);
            Border navBox = new Border();
            navBox.SetResourceReference(Border.BackgroundProperty, "Bg1");
            navBox.SetResourceReference(Border.BorderBrushProperty, "Line");
            navBox.BorderThickness = new Thickness(0, 0, 1, 0);
            navBox.Child = navScroll;

            // right: the page itself
            moreTitle = UI.Text("", 22, "T1", true);
            moreOpen = UI.Btn("Open in Campus", "Ghost", delegate { OpenSite(); });
            moreOpen.VerticalAlignment = VerticalAlignment.Center;
            Grid head = UI.Cols(1, 0);
            UI.At(head, moreTitle, 0);
            UI.At(head, moreOpen, 1);
            head.Margin = new Thickness(0, 0, 0, 16);
            moreHost = new ContentControl();
            moreHost.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            StackPanel right = new StackPanel();
            right.Margin = new Thickness(28, 22, 28, 28);
            right.Children.Add(head);
            right.Children.Add(moreHost);
            ScrollViewer rightScroll = UI.Scroll(right);

            Grid all = new Grid();
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = new GridLength(270);
            ColumnDefinition c1 = new ColumnDefinition(); c1.Width = new GridLength(1, GridUnitType.Star);
            all.ColumnDefinitions.Add(c0); all.ColumnDefinitions.Add(c1);
            Grid.SetColumn(navBox, 0); Grid.SetColumn(rightScroll, 1);
            all.Children.Add(navBox); all.Children.Add(rightScroll);
            all.LayoutTransform = new ScaleTransform(cfg.Zoom, cfg.Zoom);

            moreWin = NewWindow("More", new Grid(), 980, 700);
            moreWin.Content = all;
            moreWin.Closed += delegate { moreWin = null; moreHost = null; moreTitle = null; };
            MoreShow();
            moreWin.Show();
        }

        void MoreShow()
        {
            if (moreHost == null) return;
            foreach (KeyValuePair<string, Border> kv in moreNav)
            {
                if (kv.Key == moreKey) kv.Value.SetResourceReference(Border.BackgroundProperty, "Bg3");
                else kv.Value.Background = Brushes.Transparent;
            }
            MoreTab tab = null;
            foreach (MoreTab t in MoreTabs) if (t.Key == moreKey) tab = t;
            if (tab == null) return;
            if (moreTitle != null) moreTitle.Text = tab.Title;
            string got;
            if (moreCache.TryGetValue(tab.Key, out got)) { moreHost.Content = MoreBody(tab, got); return; }
            moreHost.Content = UI.Card(UI.Wrap("Loading " + tab.Title + "\u2026", 13.5, "T3"), 18);
            if (moreLoading.Contains(tab.Key) || api == null || current == null) return;
            moreLoading.Add(tab.Key);
            Api a = api;
            string pid = current.Id;
            string key = tab.Key;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = "";
                try { text = a.MoreInfo(tab.Words, tab.Paths, pid); } catch (Exception ex) { Log.Error("more " + key, ex); }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    moreLoading.Remove(key);
                    moreCache[key] = text ?? "";
                    if (moreHost != null && moreKey == key) MoreShow();
                }));
            });
        }

        UIElement MoreBody(MoreTab tab, string json)
        {
            StackPanel col = new StackPanel();
            object data = json.Length > 0 ? J.Parse(json) : null;
            List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
            if (data != null) MoreFlatten(data, "", 0, rows);
            if (rows.Count == 0)
            {
                col.Children.Add(UI.Card(UI.Col(
                    UI.Text(tab.Title, 15, "T1", true),
                    UI.Margin(UI.Wrap("Noctua couldn't read this page from Campus. Your school may not use it, or it may only be available on the Campus site.", 13, "T3"), 0, 6, 0, 12),
                    UI.Btn("Open Campus", "Pill", delegate { OpenSite(); })), 20));
                return col;
            }
            // the rows come grouped by the heading they were found under
            string group = null;
            StackPanel card = null;
            foreach (KeyValuePair<string, string> kv in rows)
            {
                int bar = kv.Key.LastIndexOf('|');
                string g = bar >= 0 ? kv.Key.Substring(0, bar) : "";
                string label = bar >= 0 ? kv.Key.Substring(bar + 1) : kv.Key;
                if (card == null || g != group)
                {
                    if (card != null) col.Children.Add(UI.Margin(UI.Card(card, 18), 0, 0, 0, 12));
                    card = new StackPanel();
                    group = g;
                    if (g.Length > 0) card.Children.Add(UI.Margin(UI.Text(g, 14, "T1", true), 0, 0, 0, 8));
                }
                Grid r = UI.Cols(0, 1);
                r.Margin = new Thickness(0, 4, 0, 4);
                TextBlock l = UI.Text(label, 13, "T3", false);
                l.Width = 190;
                l.VerticalAlignment = VerticalAlignment.Top;
                UI.At(r, l, 0);
                UI.At(r, UI.Wrap(kv.Value, 13.5, "T1"), 1);
                card.Children.Add(r);
            }
            if (card != null) col.Children.Add(UI.Card(card, 18));
            return col;
        }

        static readonly string[] MoreSkip = new string[] { "id", "personid", "links", "_links", "href", "etag", "structureid", "version", "hash", "guid", "uuid" };

        // turns the portal's answer into label/value lines; nested records get their own heading
        static void MoreFlatten(object o, string heading, int depth, List<KeyValuePair<string, string>> rows)
        {
            if (depth > 4 || rows.Count > 400) return;
            Dictionary<string, object> d = J.D(o);
            IList l = J.L(o);
            if (d != null)
            {
                foreach (KeyValuePair<string, object> kv in d)
                {
                    string k = kv.Key;
                    if (Array.IndexOf(MoreSkip, k.ToLowerInvariant()) >= 0 || k.StartsWith("_")) continue;
                    if (J.Container(kv.Value))
                    {
                        MoreFlatten(kv.Value, heading.Length > 0 ? heading + " › " + MoreLabel(k) : MoreLabel(k), depth + 1, rows);
                        continue;
                    }
                    string v = kv.Value == null ? "" : Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture).Trim();
                    if (v.Length == 0 || v == "null") continue;
                    if (kv.Value is bool) v = (bool)kv.Value ? "Yes" : "No";
                    rows.Add(new KeyValuePair<string, string>(heading + "|" + MoreLabel(k), J.StripHtml(v)));
                }
            }
            else if (l != null)
            {
                int n = 0;
                foreach (object item in l)
                {
                    n++;
                    if (J.Container(item)) MoreFlatten(item, (heading.Length > 0 ? heading : "Item") + (l.Count > 1 ? " " + n : ""), depth + 1, rows);
                    else if (item != null) rows.Add(new KeyValuePair<string, string>(heading + "|" + n, Convert.ToString(item, System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
        }

        static string MoreLabel(string key)
        {
            string s = Regex.Replace(key, "([a-z0-9])([A-Z])", "$1 $2").Replace('_', ' ').Trim();
            if (s.Length == 0) return key;
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }
    }
}
