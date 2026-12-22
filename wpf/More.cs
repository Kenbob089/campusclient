using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CampusMidnight
{
    // The "More" pages of the Campus portal. Nothing here is assumed: Noctua opens the portal in the background (signed in), finds the
    // More menu, reads every page in it, and shows the pages and the portal's own menu links.
    partial class MainWindow
    {
        public class MoreLink { public string Text { get; set; } public string Href { get; set; } }
        public class MorePage { public string Title { get; set; } public string Href { get; set; } public string Body { get; set; } public bool Done { get; set; } public string Note { get; set; } }
        public class MoreData { public List<MorePage> Pages { get; set; } public List<MoreLink> Links { get; set; } public string When { get; set; } }

        MoreData moreData = new MoreData { Pages = new List<MorePage>(), Links = new List<MoreLink>(), When = "" };
        public readonly List<string> moreDiag = new List<string>();
        bool moreBusy;
        string moreStatus = "";
        int moreSel;
        Window moreWin;
        ContentControl moreNavHost, moreBodyHost;
        TextBlock moreTitle, moreSub;
        Button moreRefresh;
        ScrollViewer moreScroll;
        string moreOwner = "";      // the cache file of the account the pages in memory belong to
        string moreShown = "";      // what the right-hand side shows, so reading other pages does not rebuild it
        string moreError = "";

        string MoreCachePath() { return Disk.At("more2-" + Disk.SafeName((api != null ? api.Host : "") + "-" + (current != null ? current.Id : "")) + ".json"); }

        void MoreLoadCache()
        {
            try
            {
                string p = MoreCachePath();
                if (!File.Exists(p)) return;
                MoreData d = System.Text.Json.JsonSerializer.Deserialize<MoreData>(File.ReadAllText(p, Encoding.UTF8));
                if (d != null && d.Pages != null && d.Pages.Count > 0) { moreData = d; if (moreData.Links == null) moreData.Links = new List<MoreLink>(); }
            }
            catch (Exception) { }
        }

        void MoreSaveCache()
        {
            try { File.WriteAllText(MoreCachePath(), System.Text.Json.JsonSerializer.Serialize(moreData), Encoding.UTF8); } catch (Exception) { }
        }

        // signing out or changing student: the open window and the pages in memory belong to the last one
        void CloseMore()
        {
            if (moreWin != null) { try { moreWin.Close(); } catch (Exception) { } moreWin = null; }
            moreData = new MoreData { Pages = new List<MorePage>(), Links = new List<MoreLink>(), When = "" };
            moreOwner = "";
        }

        // ---------------------------------------------------------------- the window
        void OpenMoreInfo()
        {
            if (moreOwner != MoreCachePath())
            {
                // another account or student: nothing of the last one may stay on screen
                if (moreWin != null) { try { moreWin.Close(); } catch (Exception) { } moreWin = null; }
                moreData = new MoreData { Pages = new List<MorePage>(), Links = new List<MoreLink>(), When = "" };
                moreOwner = MoreCachePath();
                moreError = "";
            }
            if (moreWin != null) { try { moreWin.Activate(); if (moreWin.WindowState == WindowState.Minimized) moreWin.WindowState = WindowState.Normal; return; } catch (Exception) { moreWin = null; } }
            moreNavHost = new ContentControl();
            moreBodyHost = new ContentControl();
            moreBodyHost.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            moreTitle = UI.Text("", 22, "T1", true);
            moreSub = UI.Text("", 12, "T3", false);
            Button refresh = UI.Btn("Look again", "Ghost", delegate { MoreDiscover(true); });
            moreRefresh = refresh;
            refresh.VerticalAlignment = VerticalAlignment.Center;
            Button openC = UI.Btn("Open in Campus", "Ghost", delegate { MoreOpenSelected(); });
            openC.VerticalAlignment = VerticalAlignment.Center;
            openC.Margin = new Thickness(8, 0, 0, 0);
            Grid head = UI.Cols(1, 0, 0);
            StackPanel heading = new StackPanel();
            heading.Children.Add(moreTitle);
            heading.Children.Add(moreSub);
            UI.At(head, heading, 0);
            UI.At(head, refresh, 1);
            UI.At(head, openC, 2);
            head.Margin = new Thickness(0, 0, 0, 16);
            StackPanel right = new StackPanel();
            right.Margin = new Thickness(28, 22, 28, 28);
            right.Children.Add(head);
            right.Children.Add(moreBodyHost);

            Border navBox = new Border();
            navBox.SetResourceReference(Border.BackgroundProperty, "Bg1");
            navBox.SetResourceReference(Border.BorderBrushProperty, "Line");
            navBox.BorderThickness = new Thickness(0, 0, 1, 0);
            navBox.Child = UI.Scroll(moreNavHost);

            Grid all = new Grid();
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = new GridLength(280);
            ColumnDefinition c1 = new ColumnDefinition(); c1.Width = new GridLength(1, GridUnitType.Star);
            all.ColumnDefinitions.Add(c0); all.ColumnDefinitions.Add(c1);
            UIElement rs = UI.Scroll(right);
            moreScroll = rs as ScrollViewer;
            Grid.SetColumn(navBox, 0); Grid.SetColumn(rs, 1);
            all.Children.Add(navBox); all.Children.Add(rs);
            all.LayoutTransform = new ScaleTransform(cfg.Zoom, cfg.Zoom);

            moreWin = NewWindow("More", new Grid(), 1000, 720);
            moreWin.Content = all;
            moreWin.Closed += delegate { moreWin = null; moreNavHost = null; moreBodyHost = null; moreTitle = null; moreSub = null; moreRefresh = null; moreScroll = null; };
            moreShown = "";
            moreSel = 0;
            if (moreData.Pages.Count == 0) MoreLoadCache();
            MoreDraw();
            moreWin.Show();
            // nothing read yet (or a week old): look through the portal
            bool stale = moreData.Pages.Count == 0 || string.IsNullOrEmpty(moreData.When) || (DateTime.Now - ParseWhen(moreData.When)).TotalDays > 7;
            if (stale && !moreBusy) MoreDiscover(false);
        }

        static DateTime ParseWhen(string s) { DateTime d; return DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out d) ? d : DateTime.MinValue; }

        void MoreOpenSelected()
        {
            if (moreSel >= 0 && moreSel < moreData.Pages.Count && !string.IsNullOrEmpty(moreData.Pages[moreSel].Href) && api != null && !api.IsDemo)
                OpenCampusWindow(MorePathOf(moreData.Pages[moreSel].Href));
            else OpenSite();
        }

        // a full address inside Noctua's Campus window is passed on as a path
        string MorePathOf(string href)
        {
            try
            {
                Uri u = new Uri(href);
                if (api != null && string.Equals(u.Host, new Uri(api.Origin).Host, StringComparison.OrdinalIgnoreCase)) return u.PathAndQuery;
            }
            catch (Exception) { }
            return "";
        }

        Border MoreNavRow(string glyph, string label, bool selected, bool quick, Action go)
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
            if (selected) row.SetResourceReference(Border.BackgroundProperty, "Bg3"); else row.Background = Brushes.Transparent;
            row.Cursor = System.Windows.Input.Cursors.Hand;
            row.Child = g;
            if (!selected)
            {
                row.MouseEnter += delegate { row.SetResourceReference(Border.BackgroundProperty, "Bg2"); };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            }
            row.MouseLeftButtonUp += delegate { go(); };
            return row;
        }

        static string MoreGlyph(string title)
        {
            string t = (title ?? "").ToLowerInvariant();
            if (t.Contains("address")) return "";
            if (t.Contains("assess") || t.Contains("test")) return "";
            if (t.Contains("behav") || t.Contains("discipline")) return "";
            if (t.Contains("contact")) return "";
            if (t.Contains("demograph")) return "";
            if (t.Contains("family") || t.Contains("household")) return "";
            if (t.Contains("health") || t.Contains("nurse")) return "";
            if (t.Contains("locker")) return "";
            if (t.Contains("transport") || t.Contains("bus")) return "";
            if (t.Contains("it ") || t.Contains("technology") || t.Contains("device")) return "";
            if (t.Contains("gpa")) return "";
            if (t.Contains("fee") || t.Contains("pay")) return "";
            return "";
        }

        static string LinkGlyph(string title)
        {
            string t = (title ?? "").ToLowerInvariant();
            if (t.Contains("today") || t.Contains("home")) return "";
            if (t.Contains("message")) return "";
            if (t.Contains("calendar")) return "";
            if (t.Contains("assign")) return "";
            if (t.Contains("grade")) return "";
            if (t.Contains("attend")) return "";
            if (t.Contains("schedule")) return "";
            if (t.Contains("document")) return "";
            if (t.Contains("more")) return "";
            return "";
        }

        void MoreDraw()
        {
            if (moreNavHost == null) return;
            StackPanel nav = new StackPanel();
            nav.Margin = new Thickness(14, 18, 14, 18);
            nav.Children.Add(UI.Margin(UI.Text("More", 22, "T1", true), 8, 0, 0, 0));
            string who = current != null ? current.Name : "";
            nav.Children.Add(UI.Margin(UI.Text(who.Length > 0 ? who : "Campus portal", 12.5, "T3", false), 8, 2, 0, 14));
            nav.Children.Add(UI.Margin(UI.Text("PAGES", 11, "T3", true), 8, 0, 0, 4));
            if (moreData.Pages.Count == 0)
            {
                nav.Children.Add(UI.Margin(UI.Wrap(moreBusy ? (moreStatus.Length > 0 ? moreStatus : "Looking through Campus…") : "No pages found yet.", 12.5, "T3"), 8, 4, 8, 4));
            }
            for (int i = 0; i < moreData.Pages.Count; i++)
            {
                int ii = i;
                MorePage mp = moreData.Pages[i];
                nav.Children.Add(MoreNavRow(MoreGlyph(mp.Title), mp.Title, i == moreSel, false, delegate { moreSel = ii; MoreDraw(); if (moreScroll != null) moreScroll.ScrollToTop(); }));
            }
            if (moreBusy && moreData.Pages.Count > 0) nav.Children.Add(UI.Margin(UI.Wrap(moreStatus, 12, "T3"), 8, 6, 8, 0));
            nav.Children.Add(UI.Margin(UI.Text("QUICK LINKS", 11, "T3", true), 8, 18, 0, 4));
            nav.Children.Add(MoreNavRow("", "Open Campus", false, true, delegate { OpenSite(); }));
            foreach (MoreLink l in moreData.Links)
            {
                MoreLink ll = l;
                bool outside = false;
                try { outside = !string.IsNullOrEmpty(l.Href) && api != null && !string.Equals(new Uri(l.Href).Host, new Uri(api.Origin).Host, StringComparison.OrdinalIgnoreCase); } catch (Exception) { }
                nav.Children.Add(MoreNavRow(outside ? "\uE8A7" : LinkGlyph(l.Text), l.Text, false, true, delegate
                {
                    string path = MorePathOf(ll.Href);
                    if (path.Length > 0) OpenCampusWindow(path);
                    else if (outside) { try { Process.Start(new ProcessStartInfo(ll.Href) { UseShellExecute = true }); } catch (Exception) { } }
                    else OpenSite();
                }));
            }
            nav.Children.Add(MoreNavRow("", "Open Campus in my browser", false, true, delegate { OpenSiteExternal(); }));
            moreNavHost.Content = nav;

            if (moreSel >= moreData.Pages.Count) moreSel = 0;
            if (moreRefresh != null) { moreRefresh.IsEnabled = !moreBusy; moreRefresh.Content = moreBusy ? "Looking\u2026" : "Look again"; }
            DateTime when = ParseWhen(moreData.When);
            if (moreSub != null) moreSub.Text = moreError.Length > 0 ? moreError : (when == DateTime.MinValue ? "" : "Read from Campus " + when.ToString("MMM d, h:mm tt"));
            if (moreData.Pages.Count == 0)
            {
                if (moreTitle != null) moreTitle.Text = "More";
                moreShown = "";
                string empty = moreBusy ? (moreStatus.Length > 0 ? moreStatus : "Looking through Campus\u2026")
                    : moreError.Length > 0 ? moreError : "Noctua didn't find a More menu in your Campus portal. You can still open Campus from the quick links.";
                moreBodyHost.Content = UI.Card(UI.Wrap(empty, 13.5, "T3"), 20);
                return;
            }
            MorePage sel = moreData.Pages[moreSel];
            if (moreTitle != null) moreTitle.Text = sel.Title;
            string key = sel.Title + "|" + sel.Done + "|" + (sel.Body ?? "").GetHashCode() + "|" + sel.Note;
            if (key == moreShown) return;     // leaves the contact search as typed while other pages are read
            moreShown = key;
            moreBodyHost.Content = sel.Done ? MoreBody(sel) : UI.Card(UI.Wrap("Reading " + sel.Title + "\u2026", 13.5, "T3"), 20);
        }

        // the page's text, shown as label and value rows where the page is laid out that way
        UIElement MoreBody(MorePage mp)
        {
            StackPanel col = new StackPanel();
            string body = (mp.Body ?? "").Replace("\r", "");
            string[] lines = body.Split('\n');
            List<string> clean = new List<string>();
            foreach (string raw in lines) { string t = raw.TrimEnd(); if (t.Trim().Length > 0) clean.Add(t); }
            if (clean.Count == 0)
            {
                col.Children.Add(UI.Card(UI.Col(
                    UI.Text(mp.Title, 15, "T1", true),
                    UI.Margin(UI.Wrap(mp.Note != null && mp.Note.Length > 0 ? mp.Note : "Nothing was shown on this page.", 13, "T3"), 0, 6, 0, 12),
                    UI.Btn("Open in Campus", "Pill", delegate { MoreOpenSelected(); })), 20));
                return col;
            }
            if (Regex.IsMatch(mp.Title + " " + mp.Href, "contact", RegexOptions.IgnoreCase))
            {
                UIElement cv = MoreContacts(clean);
                if (cv != null) { col.Children.Add(cv); return col; }
            }
            StackPanel card = new StackPanel();
            for (int i = 0; i < clean.Count; i++)
            {
                string line = clean[i].Trim();
                string[] cells = clean[i].Split('\t');
                List<string> cs = new List<string>();
                foreach (string c in cells) if (c.Trim().Length > 0) cs.Add(c.Trim());
                if (cs.Count == 2)
                {
                    card.Children.Add(MoreKV(cs[0], cs[1]));
                }
                else if (cs.Count > 2)
                {
                    Grid g = new Grid();
                    foreach (string c in cs) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    for (int k = 0; k < cs.Count; k++) { TextBlock tb = UI.Wrap(cs[k], 13, k == 0 ? "T1" : "T2"); tb.Margin = new Thickness(0, 4, 10, 4); UI.At(g, tb, k); }
                    card.Children.Add(g);
                }
                else if (line.EndsWith(":") && i + 1 < clean.Count && clean[i + 1].IndexOf('\t') < 0 && !clean[i + 1].Trim().EndsWith(":"))
                {
                    card.Children.Add(MoreKV(line.TrimEnd(':'), clean[i + 1].Trim()));
                    i++;
                }
                else if (line.Length <= 38 && !Regex.IsMatch(line, @"[.!?]$") && (i + 1 >= clean.Count || clean[i + 1].Trim().Length > 0))
                {
                    card.Children.Add(UI.Margin(UI.Text(line, 14, "T1", true), 0, card.Children.Count == 0 ? 0 : 14, 0, 4));
                }
                else card.Children.Add(UI.Margin(UI.Wrap(line, 13.5, "T2"), 0, 3, 0, 3));
            }
            col.Children.Add(UI.Card(card, 20));
            return col;
        }

        // rows of a table, or label/value lines that start over when a label comes round again, as a list of records
        static List<List<KeyValuePair<string, string>>> MoreRecords(List<string> clean)
        {
            List<List<KeyValuePair<string, string>>> recs = new List<List<KeyValuePair<string, string>>>();
            List<string[]> table = new List<string[]>();
            foreach (string ln in clean)
            {
                List<string> cs = new List<string>();
                foreach (string c in ln.Split('\t')) cs.Add(c.Trim());
                if (cs.Count >= 3) table.Add(cs.ToArray());
            }
            if (table.Count >= 2)
            {
                string[] head = table[0];
                for (int r = 1; r < table.Count; r++)
                {
                    List<KeyValuePair<string, string>> rec = new List<KeyValuePair<string, string>>();
                    for (int c = 0; c < table[r].Length && c < head.Length; c++)
                        if (head[c].Length > 0 && table[r][c].Length > 0) rec.Add(new KeyValuePair<string, string>(head[c], table[r][c]));
                    if (rec.Count > 0) recs.Add(rec);
                }
                return recs;
            }
            List<KeyValuePair<string, string>> cur = new List<KeyValuePair<string, string>>();
            HashSet<string> labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string ln in clean)
            {
                string k = null, v = null;
                string[] cs = ln.Split('\t');
                if (cs.Length == 2) { k = cs[0].Trim().TrimEnd(':'); v = cs[1].Trim(); }
                else { Match m = Regex.Match(ln.Trim(), @"^([A-Za-z][A-Za-z /]{1,24}):\s+(.+)$"); if (m.Success) { k = m.Groups[1].Value; v = m.Groups[2].Value; } }
                if (k == null || v == null || k.Length == 0) continue;
                if (labels.Contains(k) && cur.Count > 0) { recs.Add(cur); cur = new List<KeyValuePair<string, string>>(); labels.Clear(); }
                labels.Add(k);
                cur.Add(new KeyValuePair<string, string>(k, v));
            }
            if (cur.Count > 0) recs.Add(cur);
            return recs.Count >= 2 ? recs : null;
        }

        // the contact list: a search box and one card per contact
        UIElement MoreContacts(List<string> clean)
        {
            List<List<KeyValuePair<string, string>>> recs = MoreRecords(clean);
            if (recs == null || recs.Count == 0) return null;
            ContentControl host = new ContentControl();
            Action<string> draw = delegate(string q)
            {
                q = (q ?? "").Trim().ToLowerInvariant();
                string[] words = q.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                StackPanel list = new StackPanel();
                int shown = 0;
                foreach (List<KeyValuePair<string, string>> rec in recs)
                {
                    StringBuilder all = new StringBuilder();
                    foreach (KeyValuePair<string, string> kv in rec) all.Append(kv.Value).Append(' ');
                    string hay = all.ToString().ToLowerInvariant();
                    bool ok = true;
                    foreach (string w in words) if (hay.IndexOf(w, StringComparison.Ordinal) < 0) { ok = false; break; }
                    if (!ok) continue;
                    string name = "", rel = "";
                    foreach (KeyValuePair<string, string> kv in rec)
                    {
                        string lk = kv.Key.ToLowerInvariant();
                        if (name.Length == 0 && lk.Contains("name")) name = kv.Value;
                        if (rel.Length == 0 && (lk.Contains("relationship") || lk.Contains("type"))) rel = kv.Value;
                    }
                    if (name.Length == 0) name = rec[0].Value;
                    StackPanel c = new StackPanel();
                    Grid top = UI.Cols(1, 0);
                    UI.At(top, UI.Text(name, 15, "T1", true), 0);
                    if (rel.Length > 0) UI.At(top, UI.Chip(rel, "AccSoft", "AccText"), 1);
                    c.Children.Add(top);
                    foreach (KeyValuePair<string, string> kv in rec)
                    {
                        if (kv.Value == name || kv.Value == rel) continue;
                        c.Children.Add(MoreKV(kv.Key, kv.Value));
                    }
                    Border card = UI.Card(c, 16);
                    card.Margin = new Thickness(0, 0, 0, 10);
                    list.Children.Add(card);
                    shown++;
                }
                if (shown == 0) list.Children.Add(UI.Card(UI.Wrap("No contact matches.", 13.5, "T3"), 20));
                host.Content = list;
            };
            TextBox box = UI.Input("Search contacts", "");
            box.Padding = new Thickness(34, 0, 12, 0);
            Grid sbox = new Grid();
            TextBlock sico = new TextBlock();
            sico.Text = "\uE721";
            sico.FontFamily = new FontFamily("Segoe MDL2 Assets");
            sico.FontSize = 14;
            sico.IsHitTestVisible = false;
            sico.VerticalAlignment = VerticalAlignment.Center;
            sico.Margin = new Thickness(14, 0, 0, 0);
            sico.HorizontalAlignment = HorizontalAlignment.Left;
            sico.SetResourceReference(TextBlock.ForegroundProperty, "T3");
            sbox.Children.Add(box);
            sbox.Children.Add(sico);
            sbox.Margin = new Thickness(0, 0, 0, 14);
            box.TextChanged += delegate { draw(box.Text); };
            draw("");
            StackPanel all2 = new StackPanel();
            all2.Children.Add(sbox);
            all2.Children.Add(host);
            return all2;
        }

        UIElement MoreKV(string label, string value)
        {
            Grid r = UI.Cols(0, 1);
            r.Margin = new Thickness(0, 4, 0, 4);
            TextBlock l = UI.Text(label, 13, "T3", false);
            l.Width = 200;
            l.TextWrapping = TextWrapping.Wrap;
            l.VerticalAlignment = VerticalAlignment.Top;
            UI.At(r, l, 0);
            UI.At(r, UI.Wrap(value, 13.5, "T1"), 1);
            return r;
        }

        // ---------------------------------------------------------------- finding the pages
        void MoreSetStatus(string s)
        {
            moreStatus = s;
            if (moreNavHost != null) MoreDraw();
        }

        const string MoreCollectScript = "(function(){var out=[],seen={};function add(e){var t=(e.innerText||e.textContent||'').replace(/\\s+/g,' ').trim();if(!t||t.length>45)return;var h='';try{h=e.href||''}catch(x){}var k=t+'|'+h;if(seen[k])return;seen[k]=1;out.push({t:t,h:h,v:(e.offsetParent!==null)?1:0});}"
            + "function walk(r){var els=r.querySelectorAll('a,[role=menuitem],[role=link],[role=tab],button,li');for(var i=0;i<els.length;i++){add(els[i]);}var all=r.querySelectorAll('*');for(var j=0;j<all.length;j++){if(all[j].shadowRoot)walk(all[j].shadowRoot);}}"
            + "walk(document);var f=document.querySelectorAll('iframe');for(var q=0;q<f.length;q++){try{walk(f[q].contentDocument)}catch(e){}}return JSON.stringify(out);})()";

        const string MoreReadScript = "(function(){function t(d){try{var m=d.querySelector('main,[role=main],.content-area,#content');return (m||d.body).innerText||''}catch(e){return ''}}var s=t(document);var f=document.querySelectorAll('iframe');for(var i=0;i<f.length;i++){try{s+='\\n'+t(f[i].contentDocument)}catch(e){}}return s;})()";

        // the "Quick links" block of the More page: the links the school put there
        const string MoreQuickScript = "(function(){var out=[],seen={};function norm(s){return (s||'').replace(/\\s+/g,' ').trim();}"
            + "var hs=document.querySelectorAll('h1,h2,h3,h4,h5,h6,div,span,p,legend,label,strong,b');"
            + "for(var i=0;i<hs.length;i++){var h=hs[i];var t=norm(h.innerText).toLowerCase();if((t!=='quick links'&&t!=='quick link')||h.offsetParent===null)continue;"
            + "var c=h.parentElement;for(var up=0;up<6&&c;up++,c=c.parentElement){var as=c.querySelectorAll('a[href],[role=link],button');var n=0;"
            + "for(var k=0;k<as.length;k++){var a=as[k];if(h.contains(a))continue;var x=norm(a.innerText||a.textContent);if(!x||x.length>60)continue;var u='';try{u=a.href||''}catch(e){}var key=x+'|'+u;if(seen[key])continue;seen[key]=1;out.push({t:x,h:u,v:1});n++;}"
            + "if(n>0)return JSON.stringify(out);}}return JSON.stringify(out);})()";

        static async Task<List<RawLink>> MoreQuick(WebView2 wv)
        {
            List<RawLink> res = new List<RawLink>();
            try
            {
                string raw = await wv.CoreWebView2.ExecuteScriptAsync(MoreQuickScript);
                string json = System.Text.Json.JsonSerializer.Deserialize<string>(raw);
                if (!string.IsNullOrEmpty(json)) res = System.Text.Json.JsonSerializer.Deserialize<List<RawLink>>(json) ?? res;
            }
            catch (Exception) { }
            return res;
        }

        class RawLink { public string t { get; set; } public string h { get; set; } public int v { get; set; } }

        static async Task<List<RawLink>> MoreCollect(WebView2 wv)
        {
            List<RawLink> res = new List<RawLink>();
            try
            {
                string raw = await wv.CoreWebView2.ExecuteScriptAsync(MoreCollectScript);
                string json = System.Text.Json.JsonSerializer.Deserialize<string>(raw);
                if (!string.IsNullOrEmpty(json)) res = System.Text.Json.JsonSerializer.Deserialize<List<RawLink>>(json) ?? res;
            }
            catch (Exception) { }
            return res;
        }

        static async Task<string> MoreRead(WebView2 wv)
        {
            string last = "";
            for (int i = 0; i < 14; i++)
            {
                await Task.Delay(900);
                try
                {
                    string raw = await wv.CoreWebView2.ExecuteScriptAsync(MoreReadScript);
                    string t = System.Text.Json.JsonSerializer.Deserialize<string>(raw) ?? "";
                    if (t.Trim().Length > 20 && t == last) return t;   // the page stopped changing
                    last = t;
                }
                catch (Exception) { }
            }
            return last;
        }

        static async Task<bool> MoreNavigate(WebView2 wv, string url)
        {
            TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
            EventHandler<CoreWebView2NavigationCompletedEventArgs> h = delegate(object s, CoreWebView2NavigationCompletedEventArgs e) { done.TrySetResult(e.IsSuccess); };
            wv.CoreWebView2.NavigationCompleted += h;
            wv.CoreWebView2.Navigate(url);
            await Task.WhenAny(done.Task, Task.Delay(20000));
            wv.CoreWebView2.NavigationCompleted -= h;
            return done.Task.IsCompleted && done.Task.Result;
        }

        static async Task<bool> MoreClick(WebView2 wv, string label)
        {
            string script = "(function(t){function walk(root){var all=root.querySelectorAll('a,button,[role=menuitem],[role=link],[role=tab],li,span,div');for(var i=0;i<all.length;i++){var e=all[i];var x=(e.innerText||'').replace(/\\s+/g,' ').trim().toLowerCase();if(x===t&&e.children.length<=3&&e.offsetParent!==null){e.click();return 'ok';}}for(var j=0;j<root.querySelectorAll('*').length;j++){var s=root.querySelectorAll('*')[j];if(s.shadowRoot){var r=walk(s.shadowRoot);if(r)return r;}}return '';}return walk(document);})("
                + System.Text.Json.JsonSerializer.Serialize(label.ToLowerInvariant()) + ")";
            try
            {
                string raw = await wv.CoreWebView2.ExecuteScriptAsync(script);
                return raw != null && raw.Contains("ok");
            }
            catch (Exception) { return false; }
        }

        static readonly Regex MoreKnown = new Regex("address|assessment|behavior|contact|demograph|family|health|locker|transport|information|gpa|fee|immuniz|test", RegexOptions.IgnoreCase);

        async void MoreDiscover(bool force)
        {
            if (moreBusy) return;
            if (api == null) return;
            moreBusy = true;
            moreError = "";
            string owner = MoreCachePath();
            MoreData before = moreData;
            string selTitle = moreSel >= 0 && moreSel < moreData.Pages.Count ? moreData.Pages[moreSel].Title : "";
            MoreSetStatus("Looking through Campus…");
            Window w = null;
            try
            {
                if (api.IsDemo) { MoreDemo(); return; }
                w = new Window();
                w.Width = 1100; w.Height = 800;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -12000; w.Top = -12000;
                w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStyle = WindowStyle.None;
                WebView2 wv = new WebView2();
                w.Closed += delegate { KillWeb(wv); };
                w.Content = wv;
                w.Show();
                await PrepareWeb(wv);

                string role = api.Portal == "parents" ? "parent" : "student";
                string giPath = "/campus/apps/portal/" + role + "/general-info/";
                string app = string.IsNullOrEmpty(api.AppName) ? "" : "appName=" + Uri.EscapeDataString(api.AppName);
                moreDiag.Clear();

                // the portal's own menu words, read from the home page: only used to clean page text
                if (!await MoreNavigate(wv, CampusUrl("home")))
                {
                    moreError = "Couldn't reach Campus. Check your connection, then press Look again.";
                    return;
                }
                await Task.Delay(4500);
                List<MoreLink> menu = new List<MoreLink>();
                string host = new Uri(api.Origin).Host;
                foreach (RawLink r in await MoreCollect(wv))
                    if (r.v == 1 && r.t.Length >= 3) menu.Add(new MoreLink { Text = r.t, Href = r.h });
                moreDiag.Add("menu words: " + menu.Count);

                // the More page itself: its tabs. The usual ones exist on every Campus; custom tabs are found by their address.
                MoreSetStatus("Opening the More page\u2026");
                await MoreNavigate(wv, CampusUrl("general-info"));
                await Task.Delay(4500);
                List<MorePage> pages = new List<MorePage>();
                HashSet<string> keys = new HashSet<string>();
                string[] defaults = new string[] { "address-information", "assessments", "behavior", "contact-list", "demographics", "family-information", "health", "lockers", "transportation" };
                foreach (string d in defaults)
                {
                    keys.Add(d);
                    pages.Add(new MorePage { Title = MoreTitleOf(d), Href = api.Origin + giPath + d + (app.Length > 0 ? "?" + app : ""), Body = "", Done = false });
                }
                List<RawLink> onMore = await MoreCollect(wv);
                moreDiag.Add("More page elements: " + onMore.Count);
                List<MoreLink> links = new List<MoreLink>();
                HashSet<string> qseen = new HashSet<string>();
                foreach (RawLink r in await MoreQuick(wv))
                    if (qseen.Add(r.t.ToLowerInvariant())) links.Add(new MoreLink { Text = r.t, Href = r.h ?? "" });
                moreDiag.Add("quick links found: " + links.Count);
                foreach (RawLink r in onMore)
                {
                    if (string.IsNullOrEmpty(r.h)) continue;
                    int gi = r.h.IndexOf("/general-info/", StringComparison.OrdinalIgnoreCase);
                    if (gi < 0) continue;
                    string tail = r.h.Substring(gi + 14);
                    string slug = Regex.Match(tail, @"^[^?#]+").Value.TrimEnd('/');
                    if (slug.Length == 0) continue;
                    if (slug.StartsWith("custom-tab", StringComparison.OrdinalIgnoreCase))
                    {
                        string title = "";
                        Match tn = Regex.Match(tail, @"[?&]toolName=([^&#]+)");
                        if (tn.Success) title = Uri.UnescapeDataString(tn.Groups[1].Value.Replace('+', ' '));
                        if (title.Length == 0) title = r.t;
                        if (keys.Add(slug + "|" + title)) pages.Add(new MorePage { Title = title, Href = r.h, Body = "", Done = false });
                    }
                    else if (!keys.Contains(slug) && !MoreHasTitle(pages, r.t.Length > 0 ? r.t : MoreTitleOf(slug)))
                    {
                        keys.Add(slug);
                        pages.Add(new MorePage { Title = r.t.Length > 0 ? r.t : MoreTitleOf(slug), Href = r.h, Body = "", Done = false });
                    }
                }
                moreDiag.Add("pages: " + pages.Count);
                if (owner != MoreCachePath()) return;     // the student was changed meanwhile
                // show what was read last time until each page has been read again
                foreach (MorePage p in pages)
                    foreach (MorePage old in before.Pages)
                        if (MoreSameTitle(p.Title, old.Title) && !string.IsNullOrEmpty(old.Body)) { p.Body = old.Body; p.Done = true; break; }
                moreData = new MoreData { Pages = pages, Links = links.Count > 0 ? links : before.Links, When = before.When };
                moreSel = 0;
                for (int i = 0; i < pages.Count; i++) if (pages[i].Title == selTitle) moreSel = i;
                MoreSetStatus("Reading the pages\u2026");
                if (moreNavHost != null) MoreDraw();

                // read each page
                for (int i = 0; i < pages.Count; i++)
                {
                    MorePage p = pages[i];
                    MoreSetStatus("Reading " + p.Title + " (" + (i + 1) + " of " + pages.Count + ")\u2026");
                    int seenBefore = api.SeenList().Length;
                    try
                    {
                        if (await MoreNavigate(wv, p.Href))
                        {
                            string text = await MoreRead(wv);
                            p.Body = MoreClean(text, menu, pages);
                            p.Note = p.Body.Trim().Length == 0 ? "Campus showed nothing on this page." : "";
                        }
                        else if (string.IsNullOrEmpty(p.Body)) p.Note = "This page could not be loaded.";
                    }
                    catch (Exception ex) { p.Note = "This page could not be read."; Log.Error("more page " + p.Title, ex); }
                    string[] sn = api.SeenList();
                    StringBuilder dl = new StringBuilder();
                    for (int k = seenBefore; k < sn.Length; k++) { if (dl.Length > 0) dl.Append("; "); dl.Append(sn[k]); }
                    string path = p.Href; try { path = new Uri(p.Href).AbsolutePath; } catch (Exception) { }
                    moreDiag.Add(path + " -> " + p.Body.Length + " chars" + (dl.Length > 0 ? "; asked for: " + dl : ""));
                    p.Done = true;
                    if (moreNavHost != null) MoreDraw();
                }
                if (owner != MoreCachePath()) return;
                string keep = moreSel >= 0 && moreSel < pages.Count ? pages[moreSel].Title : "";
                MoreDedupe(pages);
                moreData.Pages = pages;
                moreData.When = DateTime.Now.ToString("o");
                for (int i = 0; i < pages.Count; i++) if (pages[i].Title == keep) moreSel = i;
                if (moreSel >= pages.Count) moreSel = 0;
                MoreSaveCache();
            }
            catch (Exception ex)
            {
                Log.Error("more discover", ex);
                moreError = "Couldn't read the pages from Campus. Press Look again to retry.";
                moreStatus = "";
            }
            finally
            {
                try { if (w != null) w.Close(); } catch (Exception) { }
                moreBusy = false;
                moreStatus = "";
                if (moreNavHost != null) MoreDraw();
            }
        }

        static string MoreNorm(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", ""); }

        static bool MoreSameTitle(string a, string b)
        {
            string x = MoreNorm(a), y = MoreNorm(b);
            if (x.Length == 0 || y.Length == 0) return false;
            return x == y || (Math.Min(x.Length, y.Length) >= 5 && (x.StartsWith(y) || y.StartsWith(x)));
        }

        static bool MoreHasTitle(List<MorePage> pages, string title)
        {
            foreach (MorePage p in pages) if (MoreSameTitle(p.Title, title)) return true;
            return false;
        }

        // one page per Campus page: of two with the same name (or the same text) the one that has content stays
        static void MoreDedupe(List<MorePage> pages)
        {
            for (int i = 0; i < pages.Count; i++)
                for (int j = i + 1; j < pages.Count; j++)
                {
                    bool same = MoreSameTitle(pages[i].Title, pages[j].Title)
                        || (pages[i].Body.Trim().Length > 0 && pages[i].Body == pages[j].Body);
                    if (!same) continue;
                    if (pages[j].Body.Length > pages[i].Body.Length) { pages[i] = pages[j]; }
                    pages.RemoveAt(j);
                    j--;
                }
        }

        // Campus's own "no data / unavailable" notices are not information
        static readonly Regex MoreNotice = new Regex("^(welcome to campus (student|parent)|please contact the district|click below if you wish|log in to campus (parent|student)|this tool is currently unavailable|there is no data to display|you do not have an active enrollment)|no data to display for this tool|active enrollment in this district", RegexOptions.IgnoreCase);

        // takes the portal's own menu words and page names out of a page's text
        static string MoreClean(string text, List<MoreLink> links, List<MorePage> pages)
        {
            HashSet<string> skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MoreLink l in links) skip.Add(l.Text);
            foreach (MorePage p in pages) skip.Add(p.Title);
            foreach (string s in new string[] { "Skip to content", "Skip to main content", "Menu", "Close", "Help", "Sign Out", "Log Out", "Back" }) skip.Add(s);
            StringBuilder sb = new StringBuilder();
            foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string t = raw.TrimEnd();
                if (t.Trim().Length == 0) continue;
                if (skip.Contains(t.Trim())) continue;
                if (MoreNotice.IsMatch(t.Trim())) continue;
                sb.Append(t).Append('\n');
            }
            return sb.ToString().Trim();
        }

        // the pretend school has no portal, so its More pages are built from sample data
        void MoreDemo()
        {
            string[] names = new string[] { "Address Information", "Assessments", "Behavior", "Contact List", "Demographics", "Family Information", "Health", "Lockers", "Transportation", "IT Information", "Rolling Cum GPA" };
            string[] keys = new string[] { "address", "assessments", "behavior", "contacts", "demographics", "family", "health", "lockers", "transportation", "itInformation", "rollingCumGpa" };
            List<MorePage> pages = new List<MorePage>();
            for (int i = 0; i < names.Length; i++)
            {
                List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
                StringBuilder sb = new StringBuilder();
                if (keys[i] == "contacts")
                {
                    try
                    {
                        IList cl = J.L(J.Parse(Demo.MoreInfo("contacts")));
                        bool first = true;
                        foreach (object o in cl)
                        {
                            Dictionary<string, object> cd = J.D(o);
                            if (first) { List<string> hs = new List<string>(); foreach (string k in cd.Keys) hs.Add(MoreLabel(k)); sb.Append(string.Join("\t", hs.ToArray())).Append('\n'); first = false; }
                            List<string> vs = new List<string>();
                            foreach (object v in cd.Values) vs.Add(v is bool ? ((bool)v ? "Yes" : "No") : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture));
                            sb.Append(string.Join("\t", vs.ToArray())).Append('\n');
                        }
                    }
                    catch (Exception) { }
                    pages.Add(new MorePage { Title = names[i], Href = "", Body = sb.ToString().Trim(), Done = true });
                    continue;
                }
                try { object d = J.Parse(Demo.MoreInfo(keys[i])); if (d != null) MoreFlatten(d, "", 0, rows); } catch (Exception) { }
                string last = null;
                foreach (KeyValuePair<string, string> kv in rows)
                {
                    int bar = kv.Key.LastIndexOf('|');
                    string g = bar >= 0 ? kv.Key.Substring(0, bar) : "";
                    string lab = bar >= 0 ? kv.Key.Substring(bar + 1) : kv.Key;
                    if (g != last) { if (g.Length > 0) sb.Append(g).Append('\n'); last = g; }
                    sb.Append(lab).Append('\t').Append(kv.Value).Append('\n');
                }
                pages.Add(new MorePage { Title = names[i], Href = "", Body = sb.ToString().Trim(), Done = true });
            }
            List<MoreLink> links = new List<MoreLink>();
            foreach (string l in new string[] { "Today", "Message Center", "Calendar", "Assignments", "Grades", "Attendance", "Schedule", "Documents" }) links.Add(new MoreLink { Text = l, Href = "" });
            moreData = new MoreData { Pages = pages, Links = links, When = DateTime.Now.ToString("o") };
        }

        static readonly string[] MoreSkip = new string[] { "id", "personid", "links", "_links", "href", "etag", "structureid", "version", "hash", "guid", "uuid" };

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

        static string MoreTitleOf(string slug)
        {
            string[] w = slug.Split('-');
            for (int i = 0; i < w.Length; i++) if (w[i].Length > 0) w[i] = char.ToUpperInvariant(w[i][0]) + w[i].Substring(1);
            return string.Join(" ", w);
        }

        static string MoreLabel(string key)
        {
            string s = Regex.Replace(key, "([a-z0-9])([A-Z])", "$1 $2").Replace('_', ' ').Trim();
            if (s.Length == 0) return key;
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }
    }
}
