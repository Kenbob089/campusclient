using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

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

        void OpenMoreInfo()
        {
            if (moreWin != null) { try { moreWin.Activate(); if (moreWin.WindowState == WindowState.Minimized) moreWin.WindowState = WindowState.Normal; return; } catch (Exception) { moreWin = null; } }
            StackPanel p = new StackPanel();
            p.Margin = new Thickness(26, 22, 26, 26);
            p.Children.Add(UI.Text("More", 22, "T1", true));
            string who = current != null ? current.Name : "";
            p.Children.Add(UI.Margin(UI.Wrap("Everything in the More menu of the Campus portal" + (who.Length > 0 ? " for " + who : "") + ".", 13, "T3"), 0, 4, 0, 16));

            WrapPanel tabs = new WrapPanel();
            foreach (MoreTab t in MoreTabs)
            {
                MoreTab tt = t;
                Button b = UI.Btn(t.Title, t.Key == moreKey ? "Pill" : "Ghost", delegate { moreKey = tt.Key; MoreShow(); });
                b.Margin = new Thickness(0, 0, 8, 8);
                b.Tag = t.Key;
                tabs.Children.Add(b);
            }
            moreTabsPanel = tabs;
            p.Children.Add(tabs);

            moreHost = new ContentControl();
            moreHost.Margin = new Thickness(0, 8, 0, 0);
            p.Children.Add(moreHost);

            p.Children.Add(UI.Margin(UI.Text("QUICK LINKS", 11.5, "T3", true), 2, 26, 0, 8));
            WrapPanel q = new WrapPanel();
            Action<string, Action> link = delegate(string label, Action go)
            {
                Button b = UI.Btn(label, "Ghost", delegate { go(); });
                b.Margin = new Thickness(0, 0, 8, 8);
                q.Children.Add(b);
            };
            link("Open Campus", delegate { OpenSite(); });
            link("Open Campus in my browser", delegate { OpenSiteExternal(); });
            link("Grades", delegate { Go("grades"); });
            link("Assignments", delegate { Go("assignments"); });
            link("Schedule", delegate { Go("schedule"); });
            link("Attendance", delegate { Go("attendance"); });
            link("Documents", delegate { Go("docs"); });
            link("Inbox", delegate { Go("inbox"); });
            p.Children.Add(q);

            moreWin = NewWindow("More", p, 760, 760);
            moreWin.Closed += delegate { moreWin = null; moreHost = null; moreTabsPanel = null; };
            MoreShow();
            moreWin.Show();
        }

        WrapPanel moreTabsPanel;

        void MoreShow()
        {
            if (moreHost == null) return;
            if (moreTabsPanel != null)
                foreach (UIElement u in moreTabsPanel.Children)
                {
                    Button b = u as Button;
                    if (b == null) continue;
                    b.Style = (Style)Application.Current.Resources[(string)b.Tag == moreKey ? "Pill" : "Ghost"];
                }
            MoreTab tab = null;
            foreach (MoreTab t in MoreTabs) if (t.Key == moreKey) tab = t;
            if (tab == null) return;
            string got;
            if (moreCache.TryGetValue(tab.Key, out got)) { moreHost.Content = MoreBody(tab, got); return; }
            moreHost.Content = UI.Card(UI.Wrap("Loading " + tab.Title + "…", 13.5, "T3"), 18);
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
