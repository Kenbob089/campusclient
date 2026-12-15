using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CampusMidnight
{
    sealed partial class MainWindow
    {
        string inboxTab = "message";

        void OpenCampusPage(string page) { OpenCampusWindow(page); }

        // says why a page is empty: the school switched it off, or Campus did not answer on any address this app knows
        string ModuleNote(string pattern, string what)
        {
            bool known = false, on = false;
            if (snap != null)
                foreach (KeyValuePair<string, bool> kv in snap.Modules)
                    if (System.Text.RegularExpressions.Regex.IsMatch(kv.Key, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase)) { known = true; if (kv.Value) on = true; }
            if (known && !on) return "Your school has turned " + what + " off in the Campus portal, so there is nothing to show here.";
            if (known && on) return "Campus says " + what + " are switched on for your school, but it did not hand any over to this app. Open Campus to see them there; Diagnostics > Copy report shows what was tried.";
            return "No " + what + " came through. Campus may keep them somewhere this app can't reach yet. Open Campus to see them there; Diagnostics > Copy report shows what was tried.";
        }

        ItemSpec MsgRow(Msg m)
        {
            ItemSpec it = new ItemSpec();
            it.Title = m.Subject.Length > 0 ? m.Subject : "(no subject)";
            string prev = "";
            if (m.Body.Length > 0)
            {
                // the preview skips the title and date that open the text
                List<RBlock> pb = Rich.FromPlain(m.Body.Length > 600 ? m.Body.Substring(0, 600) : m.Body);
                Rich.DropRepeats(pb, m.Subject, m.Date, m.From);
                StringBuilder psb = new StringBuilder();
                for (int pi = 0; pi < pb.Count && psb.Length < 140; pi++) psb.Append(psb.Length > 0 ? " " : "").Append(pb[pi].Plain());
                prev = psb.ToString().Replace("\n", " ").Replace("\r", " ");
            }
            if (prev.Length > 110) prev = prev.Substring(0, 110) + "…";
            string sub = m.Date.HasValue ? Rows.DayLabel(m.Date.Value) : "";
            if (m.From.Length > 0) sub += (sub.Length > 0 ? "  ·  " : "") + m.From;
            if (prev.Length > 0) sub += (sub.Length > 0 ? "  ·  " : "") + prev;
            it.Sub = sub;
            it.Dot = !m.Read;
            it.Arrow = true;
            if (m.Kind == "notice") { it.Badge = "Announcement"; it.BadgeBg = "AccSoft"; it.BadgeFg = "AccText"; }
            Msg mm = m;
            it.Click = delegate { OpenMessage(mm); };
            return it;
        }

        UIElement PageInbox()
        {
            List<UIElement> kids = new List<UIElement>();
            string[] keys = new string[] { "message", "notice" };
            string[] names = new string[] { "Messages (" + snap.Messages.Count + ")", "Announcements (" + snap.Notices.Count + ")" };
            kids.Add(SegBar(names, inboxTab == "notice" ? 1 : 0, delegate(int k)
            {
                inboxTab = keys[k];
                Dispatcher.BeginInvoke(new Action(delegate { ShowView(false); }));
            }));
            List<Msg> list = inboxTab == "notice" ? snap.Notices : snap.Messages;
            if (list.Count == 0)
            {
                kids.Add(PageKit.Notice(ModuleNote(inboxTab == "notice" ? "notice|announce" : "messag|inbox|messenger",
                    inboxTab == "notice" ? "announcements" : "messages"), false));
                Button open = UI.Btn("Open in Campus", "Pill", delegate { OpenCampusPage("message-center"); });
                open.HorizontalAlignment = HorizontalAlignment.Left;
                kids.Add(open);
                return Body(kids.ToArray());
            }
            int unread = 0;
            foreach (Msg m in list) if (!m.Read) unread++;
            List<ItemSpec> rows = new List<ItemSpec>();
            for (int i = 0; i < list.Count && i < 200; i++) rows.Add(MsgRow(list[i]));
            kids.Add(PageKit.ListCard(list.Count + (list.Count == 1 ? " item" : " items") + (unread > 0 ? "  ·  " + unread + " unread" : ""), "", rows));
            return Body(kids.ToArray());
        }

        string docYear = "";   // "" = all school years

        UIElement PageDocs()
        {
            List<UIElement> kids = new List<UIElement>();
            if (snap.Docs.Count == 0)
            {
                kids.Add(PageKit.Notice(ModuleNote("document", "documents"), false));
                Button open = UI.Btn("Open in Campus", "Pill", delegate { OpenCampusPage("documents"); });
                open.HorizontalAlignment = HorizontalAlignment.Left;
                kids.Add(open);
                return Body(kids.ToArray());
            }
            // the school years that have documents, newest first (the same choice Campus gives in its School Year box)
            List<string> years = new List<string>();
            foreach (Doc d in snap.Docs) if (d.Year.Length > 0 && !years.Contains(d.Year)) years.Add(d.Year);
            years.Sort(delegate(string x, string y) { return string.CompareOrdinal(y, x); });
            if (docYear.Length > 0 && !years.Contains(docYear)) docYear = "";
            if (years.Count > 1)
            {
                string[] names = new string[years.Count + 1];
                names[0] = "All years";
                for (int i = 0; i < years.Count; i++) names[i + 1] = years[i];
                kids.Add(SegBar(names, docYear.Length == 0 ? 0 : years.IndexOf(docYear) + 1, delegate(int k)
                {
                    docYear = k == 0 ? "" : years[k - 1];
                    Dispatcher.BeginInvoke(new Action(delegate { ShowView(false); }));
                }));
            }
            List<Doc> docs = snap.Docs.FindAll(delegate(Doc d) { return docYear.Length == 0 || d.Year == docYear; });
            // year (newest first), then category (Other last), then newest document first
            docs.Sort(delegate(Doc x, Doc y)
            {
                int c = string.CompareOrdinal(y.Year, x.Year);
                if (c != 0) return c;
                bool xo = x.Category == "Other", yo = y.Category == "Other";
                if (xo != yo) return xo ? 1 : -1;
                c = string.Compare(x.Category, y.Category, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                DateTime dx = x.Date ?? DateTime.MinValue, dy = y.Date ?? DateTime.MinValue;
                c = dy.CompareTo(dx);
                return c != 0 ? c : string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
            });
            List<string> cats = new List<string>();
            foreach (Doc d in docs) if (!cats.Contains(d.Category)) cats.Add(d.Category);
            List<ItemSpec> rows = new List<ItemSpec>();
            string lastYear = null, lastCat = null;
            foreach (Doc d in docs)
            {
                if (d.Year != lastYear)
                {
                    lastYear = d.Year; lastCat = null;
                    if (years.Count > 1 || d.Year.Length == 0)
                    {
                        ItemSpec h = new ItemSpec();
                        h.Header = true;
                        h.Glyph = "\uE8B7";
                        h.Title = d.Year.Length > 0 ? "School year " + d.Year : "Other (documents not related to a specific school year)";
                        rows.Add(h);
                    }
                }
                if (d.Category != lastCat)
                {
                    lastCat = d.Category;
                    if (cats.Count > 1 && d.Category.Length > 0)
                    {
                        ItemSpec ch = new ItemSpec();
                        ch.SubHeader = true;
                        ch.Title = d.Category;
                        rows.Add(ch);
                    }
                }
                ItemSpec it = new ItemSpec();
                it.Title = d.Name;
                string[] kind = DocKind(d);
                it.FileExt = kind[2];
                it.FileColor = (Color)ColorConverter.ConvertFromString(kind[3]);
                string sub = kind[0];
                if (d.Date.HasValue) sub += (sub.Length > 0 ? "  \u00B7  " : "") + d.Date.Value.ToString("MMM d, yyyy");
                it.Sub = sub;
                Doc dd = d;
                it.Click = delegate { OpenDoc(dd); };
                it.Arrow = true;
                it.Indent = cats.Count > 1 && d.Category.Length > 0 ? 14 : 0;
                rows.Add(it);
            }
            kids.Add(PageKit.ListCard(docs.Count + (docs.Count == 1 ? " document" : " documents") , "", rows));
            return Body(kids.ToArray());
        }

        // which messages and announcements were opened here, kept on disk so a refresh from Campus can not make them unread again
        HashSet<string> readIds;
        string readFor = "";

        static string ReadKey(Msg m)
        {
            string id = m.Id.Length > 0 ? m.Id : m.Subject + "|" + (m.Date.HasValue ? m.Date.Value.Ticks.ToString() : "");
            return m.Kind + "|" + id;
        }

        string ReadPath()
        {
            return Disk.At("read-" + Disk.SafeName((api != null ? api.Host : "") + "-" + snapFor) + ".txt");
        }

        void LoadReadIds()
        {
            string p = ReadPath();
            if (readIds != null && readFor == p) return;
            readIds = new HashSet<string>();
            readFor = p;
            try { if (System.IO.File.Exists(p)) foreach (string l in System.IO.File.ReadAllLines(p, Encoding.UTF8)) if (l.Length > 0) readIds.Add(l); }
            catch (Exception) { }
        }

        // a new load from Campus: anything opened before stays read
        void ApplyReadIds(Snapshot s)
        {
            if (s == null) return;
            LoadReadIds();
            foreach (Msg m in s.Messages) if (!m.Read && readIds.Contains(ReadKey(m))) m.Read = true;
            foreach (Msg m in s.Notices) if (!m.Read && readIds.Contains(ReadKey(m))) m.Read = true;
        }

        void RememberRead(Msg m)
        {
            LoadReadIds();
            if (!readIds.Add(ReadKey(m))) return;
            try
            {
                if (readIds.Count > 2000) readIds.Clear();
                System.IO.File.WriteAllLines(readFor, new List<string>(readIds).ToArray(), Encoding.UTF8);
            }
            catch (Exception) { }
        }

        void OpenMessage(Msg m)
        {
            StackPanel p = new StackPanel();
            p.Children.Add(UI.Text(m.Kind == "notice" ? "ANNOUNCEMENT" : "MESSAGE", 11.5, "AccText", true));
            p.Children.Add(UI.Margin(UI.Wrap(m.Subject.Length > 0 ? m.Subject : "(no subject)", 22, "T1"), 0, 4, 0, 4));
            string meta = m.From;
            if (m.Date.HasValue) meta += (meta.Length > 0 ? "  ·  " : "") + m.Date.Value.ToString("dddd, MMMM d, yyyy");
            if (meta.Length > 0) p.Children.Add(UI.Margin(UI.Wrap(meta, 13.5, "T2"), 0, 0, 0, 14));
            ContentControl bodyHost = new ContentControl();
            bool fetchBody = m.Kind == "message" && m.Body.Length == 0 && api != null && m.Id.Length > 0;
            bodyHost.Content = MessageCard(m, m.Body.Length > 0 ? m.Body : (fetchBody ? "Loading the message…" : "This message has no text."), m.Html, m.Body.Length == 0);
            p.Children.Add(bodyHost);
            if (fetchBody)
            {
                Api a0 = api;
                string mid = m.Id, rid0 = m.RecipientId, cid = m.ContextId, murl = m.Url;
                ThreadPool.QueueUserWorkItem(delegate(object st0)
                {
                    string got = "", gotHtml = "";
                    try { got = a0.MessageBody(mid, rid0, cid, murl, out gotHtml); } catch (Exception) { }
                    Dispatcher.BeginInvoke(new Action(async delegate
                    {
                        if (got.Length == 0)
                        {
                            try { got = await WebMessageBody(m); } catch (Exception) { got = ""; }
                        }
                        if (got.Length > 0) { m.Body = got; m.Html = gotHtml; bodyHost.Content = MessageCard(m, got, gotHtml, false); }
                        else bodyHost.Content = TextCardUi("", "Campus would not hand over the text of this message. Use Open in Campus to read it.", true);
                    }));
                });
            }
            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.Margin = new Thickness(0, 8, 0, 0);
            string own = api != null && m.Kind == "message" ? api.MessagePath(m.Url) : "";
            // Campus' own link when it gave one; otherwise the message centre, where the message can be opened by hand
            string viewPath = own.Length > 0 ? own : "message-center";
            Button open = UI.Btn("Open in Campus", "Pill", delegate { OpenCampusPage(viewPath); });
            Button copy = UI.Btn("Copy text", "Ghost", null);
            copy.Margin = new Thickness(10, 0, 0, 0);
            copy.Click += delegate
            {
                try { Clipboard.SetText(m.Body); copy.Content = "Copied"; }
                catch (Exception) { copy.Content = "Could not copy"; }
            };
            btns.Children.Add(open);
            btns.Children.Add(copy);
            p.Children.Add(btns);
            bool wasUnread = !m.Read;
            if (wasUnread) { m.Read = true; RememberRead(m); UpdateBadges(); }
            NewWindow(m.Subject.Length > 0 ? m.Subject : "Message", p, 640, 640).ShowDialog();
            if (wasUnread && view == "inbox") ShowView(false);
        }

        // the text of a message with its links, bold, italics and bullets, without the title and date that are already on top
        UIElement MessageCard(Msg m, string plain, string html, bool muted)
        {
            if (muted) return TextCardUi("", plain, true);
            Api pa = api;
            Rich.Loader = delegate(string u) { return pa != null ? pa.FetchBytes(u) : null; };
            List<RBlock> blocks = null;
            if (html != null && html.Length > 0)
            {
                blocks = Rich.FromHtml(html);
                // a whole web page has more words than the message: then the plain text is the safer thing to draw
                if (Rich.Length(blocks) > plain.Length * 1.6 + 40) blocks = null;
            }
            if (blocks == null || blocks.Count == 0) blocks = Rich.FromPlain(plain);
            Rich.Autolink(blocks);
            Rich.DropRepeats(blocks, m.Subject, m.Date, m.From);
            if (blocks.Count == 0) return TextCardUi("", "This message has no text.", true);
            Border b = UI.Card(Rich.Render(blocks, Rich.Open), 20);
            b.Margin = new Thickness(0, 0, 0, 14);
            return b;
        }

        // what kind of file this is: { plain name, icon glyph, short label, colour }, from the file name first,
        // then the type Campus gives, then the end of the link
        static string[] DocKind(Doc d)
        {
            string ext = "";
            try { ext = System.IO.Path.GetExtension(d.Name ?? "").TrimStart('.').ToLowerInvariant(); } catch (Exception) { }
            if (ext.Length == 0 || ext.Length > 5) ext = (d.Type ?? "").ToLowerInvariant();
            if (ext.Length == 0 || ext.Length > 24)
            {
                try
                {
                    string u = (d.Url ?? "");
                    int q = u.IndexOfAny(new char[] { '?', '#' });
                    if (q >= 0) u = u.Substring(0, q);
                    ext = System.IO.Path.GetExtension(u).TrimStart('.').ToLowerInvariant();
                }
                catch (Exception) { ext = ""; }
            }
            if (ext.Contains("pdf")) return new string[] { "PDF document", "\uE8A5", "PDF", "#E5484D" };
            if (ext.Contains("doc") || ext.Contains("word") || ext == "rtf" || ext == "odt") return new string[] { "Word document", "\uE8A5", "DOC", "#3B82F6" };
            if (ext.Contains("xls") || ext.Contains("sheet") || ext == "csv" || ext == "ods") return new string[] { ext == "csv" ? "CSV spreadsheet" : "Excel spreadsheet", "\uE9D9", ext == "csv" ? "CSV" : "XLS", "#22A06B" };
            if (ext.Contains("ppt") || ext.Contains("presentation") || ext == "odp") return new string[] { "PowerPoint slides", "\uE8A5", "PPT", "#F08A24" };
            if (ext == "jpg" || ext == "jpeg" || ext == "png" || ext == "gif" || ext == "bmp" || ext == "webp" || ext.Contains("image"))
                return new string[] { "Image (" + ext.ToUpperInvariant().Replace("IMAGE/", "") + ")", "\uE91B", ext == "png" ? "PNG" : (ext == "gif" ? "GIF" : "IMG"), "#A855F7" };
            if (ext == "mp4" || ext == "mov" || ext == "avi" || ext == "mkv" || ext.Contains("video")) return new string[] { "Video", "\uE714", "VID", "#EC4899" };
            if (ext == "mp3" || ext == "wav" || ext == "m4a" || ext.Contains("audio")) return new string[] { "Audio", "\uE8D6", "AUD", "#14B8A6" };
            if (ext == "zip" || ext == "rar" || ext == "7z") return new string[] { "Zip folder", "\uE8B7", "ZIP", "#B08A2A" };
            if (ext == "txt" || ext.Contains("text/plain")) return new string[] { "Text file", "\uE8A5", "TXT", "#8A94A6" };
            if (ext == "htm" || ext == "html" || ext.Contains("html")) return new string[] { "Web page", "\uE774", "WEB", "#0EA5E9" };
            // Campus makes its own reports (schedules, progress reports) as PDF files
            string nm = (d.Name ?? "").ToLowerInvariant();
            if (nm.Contains("schedule") || nm.Contains("report") || nm.Contains("transcript") || nm.Contains("progress"))
                return new string[] { string.IsNullOrEmpty(d.Type) ? "Report" : d.Type, "\uE8A5", "PDF", "#E5484D" };
            return new string[] { string.IsNullOrEmpty(d.Type) ? "Document" : d.Type, "\uE8A5", "FILE", "#7C8CFF" };
        }

        void OpenDoc(Doc d)
        {
            if (api == null) return;
            if (d.Url.Length == 0) { OpenCampusPage("documents"); return; }
            // opens inside the same Campus web window the links use (signed in already)
            if (!api.IsDemo)
            {
                string path = d.Url;
                Uri full;
                if (Uri.TryCreate(path, UriKind.Absolute, out full) && (full.Scheme == "http" || full.Scheme == "https"))
                {
                    if (string.Equals(full.Host, new Uri(api.Origin).Host, StringComparison.OrdinalIgnoreCase)) path = full.PathAndQuery;
                    else path = null;
                }
                else if (!path.StartsWith("/")) path = "/campus/" + path;
                if (path != null) { OpenCampusWindow(path, true); return; }
            }
            Api a = api;
            stampText = "Opening " + d.Name + "…";
            stampBad = false;
            UpdateTop();
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                string file = a.Download(d.Url, d.Name);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (file != null)
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(file);
                            psi.UseShellExecute = true;
                            Process.Start(psi);
                            stampText = snap != null ? "Updated " + snap.At.ToString("h:mm tt") : "";
                        }
                        catch (Exception) { stampText = "Could not open that file."; stampBad = true; }
                    }
                    else { stampText = "Could not download that document."; stampBad = true; }
                    UpdateTop();
                }));
            });
        }
    }
}
