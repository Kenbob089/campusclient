using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CampusMidnight
{
    // a little piece of formatted text: normal, bold, italic, underlined, or a link
    class RSpan
    {
        public string Text = "";
        public bool Bold, Italic, Underline, Break;
        public string Href = "";
    }

    // one paragraph or one bullet
    class RBlock
    {
        public List<RSpan> Spans = new List<RSpan>();
        public string Marker = "";   // "•" or "1." for list items
        public int Level;
        public string Img = "", Alt = "";   // a picture instead of text

        public string Plain()
        {
            StringBuilder sb = new StringBuilder();
            foreach (RSpan s in Spans) sb.Append(s.Break ? " " : s.Text);
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }
    }

    // Turns the HTML (or plain text) of a message into formatted blocks: links, bold, italics, underline, bullets.
    static class Rich
    {
        class Frame { public string Name; public bool B, I, U; public string Href = ""; }
        class ListState { public bool Ordered; public int N; }

        static readonly Regex TagRx = new Regex(@"<!--.*?-->|<(/?)([a-zA-Z][a-zA-Z0-9:]*)([^>]*)>", RegexOptions.Singleline);
        static readonly Regex UrlRx = new Regex(@"(https?://[^\s<>""']+|www\.[^\s<>""']+|[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+)", RegexOptions.IgnoreCase);
        static readonly Regex LabelRx = new Regex(@"^(message|date|from|to|subject|sent|recipients?|cc|bcc|reply|forward|close|print|attachments?)\s*:?$", RegexOptions.IgnoreCase);
        static readonly string[] BlockTags = new string[] { "p", "div", "tr", "table", "blockquote", "section", "article", "header", "footer", "hr", "pre", "center", "form", "tbody", "thead", "ul", "ol" };
        static readonly string[] VoidTags = new string[] { "br", "img", "hr", "input", "meta", "link", "col", "wbr" };

        // ------------------------------------------------------------ HTML
        public static List<RBlock> FromHtml(string html)
        {
            List<RBlock> res = new List<RBlock>();
            if (string.IsNullOrEmpty(html)) return res;
            Match bm = Regex.Match(html, @"<body[^>]*>(.*)</body>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (bm.Success) html = bm.Groups[1].Value;
            html = Regex.Replace(html, @"<(script|style|head|title|noscript)\b.*?</\1>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);

            List<Frame> stack = new List<Frame>();
            List<ListState> lists = new List<ListState>();
            RBlock cur = new RBlock();
            int pos = 0;
            foreach (Match m in TagRx.Matches(html))
            {
                if (m.Index > pos) AddText(cur, html.Substring(pos, m.Index - pos), stack);
                pos = m.Index + m.Length;
                if (!m.Groups[2].Success) continue;   // a comment
                bool close = m.Groups[1].Value == "/";
                string name = m.Groups[2].Value.ToLowerInvariant();
                string attrs = m.Groups[3].Value;
                if (name.IndexOf(':') >= 0) continue;   // Word's <o:p> and friends

                if (name == "br") { if (!close) cur.Spans.Add(new RSpan { Break = true }); continue; }
                if (name == "img")
                {
                    if (close) continue;
                    Match sm = Regex.Match(attrs, @"src\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                    if (!sm.Success) continue;
                    Match am = Regex.Match(attrs, @"alt\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase);
                    Flush(res, cur);
                    RBlock ib = new RBlock();
                    ib.Img = System.Net.WebUtility.HtmlDecode(sm.Groups[1].Value).Trim();
                    ib.Alt = am.Success ? System.Net.WebUtility.HtmlDecode(am.Groups[1].Value).Trim() : "";
                    res.Add(ib);
                    cur = new RBlock();
                    cur.Level = Math.Max(0, lists.Count - 1);
                    continue;
                }
                if (name == "li")
                {
                    Flush(res, cur);
                    cur = new RBlock();
                    if (!close && lists.Count > 0)
                    {
                        ListState ls = lists[lists.Count - 1];
                        ls.N++;
                        cur.Marker = ls.Ordered ? ls.N + "." : "•";
                        cur.Level = lists.Count - 1;
                    }
                    else if (!close) { cur.Marker = "•"; }
                    continue;
                }
                if (name == "ul" || name == "ol")
                {
                    Flush(res, cur);
                    cur = new RBlock();
                    if (!close) lists.Add(new ListState { Ordered = name == "ol" });
                    else if (lists.Count > 0) lists.RemoveAt(lists.Count - 1);
                    cur.Level = Math.Max(0, lists.Count - 1);
                    continue;
                }
                if (Array.IndexOf(BlockTags, name) >= 0 || Regex.IsMatch(name, @"^h[1-6]$"))
                {
                    Flush(res, cur);
                    cur = new RBlock();
                    cur.Level = Math.Max(0, lists.Count - 1);
                }
                if (name == "td" || name == "th")
                {
                    if (close) AddText(cur, " ", stack);
                    continue;
                }
                if (Array.IndexOf(VoidTags, name) >= 0) continue;

                if (!close)
                {
                    Frame f = new Frame();
                    f.Name = name;
                    if (name == "b" || name == "strong" || Regex.IsMatch(name, @"^h[1-6]$")) f.B = true;
                    if (name == "i" || name == "em" || name == "cite") f.I = true;
                    if (name == "u" || name == "ins") f.U = true;
                    if (attrs.Length > 0)
                    {
                        Match st = Regex.Match(attrs, @"style\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase);
                        if (st.Success)
                        {
                            string css = st.Groups[1].Value.ToLowerInvariant();
                            if (Regex.IsMatch(css, @"font-weight\s*:\s*(bold|[6-9]00)")) f.B = true;
                            if (Regex.IsMatch(css, @"font-style\s*:\s*italic")) f.I = true;
                            if (Regex.IsMatch(css, @"text-decoration[^;]*underline")) f.U = true;
                        }
                        if (name == "a")
                        {
                            Match hm = Regex.Match(attrs, @"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                            if (hm.Success)
                            {
                                string h = System.Net.WebUtility.HtmlDecode(hm.Groups[1].Value).Trim();
                                if (Regex.IsMatch(h, @"^(https?://|mailto:)", RegexOptions.IgnoreCase)) f.Href = h;
                            }
                        }
                    }
                    stack.Add(f);
                }
                else
                {
                    for (int i = stack.Count - 1; i >= 0; i--)
                        if (stack[i].Name == name) { stack.RemoveRange(i, stack.Count - i); break; }
                }
            }
            if (pos < html.Length) AddText(cur, html.Substring(pos), stack);
            Flush(res, cur);
            return res;
        }

        static void AddText(RBlock cur, string raw, List<Frame> stack)
        {
            string t = System.Net.WebUtility.HtmlDecode(raw).Replace(' ', ' ');
            t = Regex.Replace(t, @"\s+", " ");
            if (t.Length == 0) return;
            if (t == " " && cur.Spans.Count == 0) return;
            RSpan last = cur.Spans.Count > 0 ? cur.Spans[cur.Spans.Count - 1] : null;
            bool atStart = last == null || last.Break || (last.Text.Length > 0 && last.Text[last.Text.Length - 1] == ' ');
            if (atStart && t[0] == ' ') t = t.TrimStart();
            if (t.Length == 0) return;
            bool b = false, i = false, u = false;
            string href = "";
            foreach (Frame f in stack) { if (f.B) b = true; if (f.I) i = true; if (f.U) u = true; if (f.Href.Length > 0) href = f.Href; }
            if (last != null && !last.Break && last.Bold == b && last.Italic == i && last.Underline == u && last.Href == href) { last.Text += t; return; }
            cur.Spans.Add(new RSpan { Text = t, Bold = b, Italic = i, Underline = u, Href = href });
        }

        static void Flush(List<RBlock> res, RBlock cur)
        {
            // take off breaks and spaces at both ends
            while (cur.Spans.Count > 0 && cur.Spans[0].Break) cur.Spans.RemoveAt(0);
            while (cur.Spans.Count > 0 && cur.Spans[cur.Spans.Count - 1].Break) cur.Spans.RemoveAt(cur.Spans.Count - 1);
            if (cur.Spans.Count > 0)
            {
                RSpan l = cur.Spans[cur.Spans.Count - 1];
                if (!l.Break) l.Text = l.Text.TrimEnd();
            }
            if (cur.Plain().Length > 0 || cur.Img.Length > 0) res.Add(cur);
        }

        // ------------------------------------------------------------ plain text
        public static List<RBlock> FromPlain(string text)
        {
            List<RBlock> res = new List<RBlock>();
            if (string.IsNullOrEmpty(text)) return res;
            RBlock cur = null;
            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0) { if (cur != null) { Flush(res, cur); cur = null; } continue; }
                Match bm = Regex.Match(t, @"^([•·●▪\-\*–]|\d{1,2}[.)])\s+(.+)$");
                if (bm.Success)
                {
                    if (cur != null) Flush(res, cur);
                    cur = new RBlock();
                    string mk = bm.Groups[1].Value;
                    cur.Marker = char.IsDigit(mk[0]) ? mk.TrimEnd(')') .TrimEnd('.') + "." : "•";
                    cur.Spans.Add(new RSpan { Text = bm.Groups[2].Value });
                    continue;
                }
                if (cur != null && cur.Marker.Length == 0 && !Regex.IsMatch(cur.Plain(), @"[.!?:;)""”]$") && char.IsLower(t[0]))
                {
                    // a line that was wrapped in the middle of a sentence
                    cur.Spans.Add(new RSpan { Text = " " + t });
                    continue;
                }
                if (cur != null && cur.Marker.Length == 0)
                {
                    cur.Spans.Add(new RSpan { Break = true });
                    cur.Spans.Add(new RSpan { Text = t });
                    continue;
                }
                if (cur != null) Flush(res, cur);
                cur = new RBlock();
                cur.Spans.Add(new RSpan { Text = t });
            }
            if (cur != null) Flush(res, cur);
            return res;
        }

        // ------------------------------------------------------------ links in plain words
        public static void Autolink(List<RBlock> blocks)
        {
            foreach (RBlock b in blocks)
            {
                List<RSpan> outp = new List<RSpan>();
                foreach (RSpan s in b.Spans)
                {
                    if (s.Break || s.Href.Length > 0 || s.Text.Length == 0) { outp.Add(s); continue; }
                    int pos = 0;
                    foreach (Match m in UrlRx.Matches(s.Text))
                    {
                        string v = m.Value;
                        int cut = 0;
                        while (v.Length - cut > 1 && ".,;:!?)]".IndexOf(v[v.Length - cut - 1]) >= 0) cut++;
                        if (cut > 0) v = v.Substring(0, v.Length - cut);
                        if (m.Index > pos) outp.Add(Copy(s, s.Text.Substring(pos, m.Index - pos), ""));
                        string href = v.Contains("@") && !v.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? "mailto:" + v
                            : (v.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + v : v);
                        outp.Add(Copy(s, v, href));
                        pos = m.Index + v.Length;
                    }
                    if (pos == 0) { outp.Add(s); continue; }
                    if (pos < s.Text.Length) outp.Add(Copy(s, s.Text.Substring(pos), ""));
                }
                b.Spans = outp;
            }
        }

        static RSpan Copy(RSpan s, string text, string href)
        {
            return new RSpan { Text = text, Bold = s.Bold, Italic = s.Italic, Underline = s.Underline, Href = href };
        }

        // ------------------------------------------------------------ the title and date are already shown above the message
        static string Norm(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim(); }

        static bool IsDateOf(string t, DateTime? date)
        {
            if (t.Length > 40) return false;
            DateTime dt;
            if (!DateTime.TryParse(t, CultureInfo.CurrentCulture, DateTimeStyles.None, out dt) && !DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return false;
            return !date.HasValue || dt.Date == date.Value.Date;
        }

        static bool IsHeaderLine(string t, string ns, string nf, DateTime? date)
        {
            t = t.Trim();
            if (t.Length == 0) return true;
            if (LabelRx.IsMatch(t)) return true;
            string nt = Norm(t);
            if (nt.Length == 0) return true;
            if (ns.Length > 0 && nt == ns) return true;
            if (nf.Length > 0 && nt == nf) return true;
            if (t.Length <= 40)
            {
                DateTime dt;
                if (DateTime.TryParse(t, CultureInfo.CurrentCulture, DateTimeStyles.None, out dt) || DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) return true;
            }
            Match lm = Regex.Match(t, @"^(subject|date|from|sent|message|to)\s*:\s*(.*)$", RegexOptions.IgnoreCase);
            if (lm.Success)
            {
                string v = lm.Groups[2].Value;
                string nv = Norm(v);
                if (nv.Length == 0 || (ns.Length > 0 && nv == ns) || (nf.Length > 0 && nv == nf) || IsDateOf(v, null)) return true;
            }
            // "Subject   Oct 9, 2026 2:38 PM" on one line
            if (ns.Length > 0 && nt.StartsWith(ns) && nt.Length - ns.Length <= 40 && Regex.IsMatch(nt.Substring(ns.Length), @"\d")) return true;
            return false;
        }

        // the title, sender and date are already shown above the message, so lines that only repeat them are taken off the top
        public static void DropRepeats(List<RBlock> blocks, string subject, DateTime? date, string from)
        {
            string ns = Norm(subject), nf = Norm(from);
            int dropped = 0;
            while (blocks.Count > 0 && dropped < 10)
            {
                RBlock b = blocks[0];
                if (b.Img.Length > 0 || b.Marker.Length > 0) break;
                // split the first block into its lines and look at the first one
                int brk = -1;
                for (int i = 0; i < b.Spans.Count; i++) if (b.Spans[i].Break) { brk = i; break; }
                string first;
                if (brk < 0) first = b.Plain();
                else
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < brk; i++) sb.Append(b.Spans[i].Text);
                    first = sb.ToString();
                }
                if (!IsHeaderLine(first, ns, nf, date)) break;
                if (brk < 0) blocks.RemoveAt(0);
                else
                {
                    b.Spans.RemoveRange(0, brk + 1);
                    while (b.Spans.Count > 0 && b.Spans[0].Break) b.Spans.RemoveAt(0);
                    if (b.Spans.Count > 0) b.Spans[0].Text = b.Spans[0].Text.TrimStart();
                    if (b.Plain().Length == 0) blocks.RemoveAt(0);
                }
                dropped++;
            }
            // a lone label ("Reply", "Date:") anywhere else
            blocks.RemoveAll(delegate(RBlock bb) { return bb.Img.Length == 0 && bb.Marker.Length == 0 && LabelRx.IsMatch(bb.Plain()); });
        }

        public static int Length(List<RBlock> blocks)
        {
            int n = 0;
            foreach (RBlock b in blocks) n += b.Plain().Length;
            return n;
        }

        // ------------------------------------------------------------ drawing
        public static UIElement Render(List<RBlock> blocks, Action<string> openLink)
        {
            StackPanel p = new StackPanel();
            foreach (RBlock b in blocks)
            {
                if (b.Img.Length > 0) { p.Children.Add(RenderImage(b, openLink)); continue; }
                TextBlock tb = new TextBlock();
                tb.TextWrapping = TextWrapping.Wrap;
                tb.FontSize = 13.5;
                tb.SetResourceReference(TextBlock.ForegroundProperty, "T1");
                foreach (RSpan s in b.Spans)
                {
                    if (s.Break) { tb.Inlines.Add(new LineBreak()); continue; }
                    Run r = new Run(s.Text);
                    if (s.Bold) r.FontWeight = FontWeights.SemiBold;
                    if (s.Italic) r.FontStyle = FontStyles.Italic;
                    if (s.Underline) r.TextDecorations = TextDecorations.Underline;
                    if (s.Href.Length > 0)
                    {
                        Hyperlink h = new Hyperlink(r);
                        h.SetResourceReference(TextElement.ForegroundProperty, "AccText");
                        string url = s.Href;
                        h.ToolTip = url;
                        h.Click += delegate { openLink(url); };
                        tb.Inlines.Add(h);
                    }
                    else tb.Inlines.Add(r);
                }
                FrameworkElement el = tb;
                if (b.Marker.Length > 0)
                {
                    Grid g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    TextBlock mk = new TextBlock();
                    mk.Text = b.Marker;
                    mk.FontSize = 13.5;
                    mk.SetResourceReference(TextBlock.ForegroundProperty, "T2");
                    Grid.SetColumn(mk, 0);
                    Grid.SetColumn(tb, 1);
                    g.Children.Add(mk);
                    g.Children.Add(tb);
                    g.Margin = new Thickness(b.Level * 20, 0, 0, 4);
                    el = g;
                }
                else el.Margin = new Thickness(b.Level * 20, 0, 0, 9);
                p.Children.Add(el);
            }
            return p;
        }

        // how pictures are downloaded (signed in, so pictures kept on the school's site work); set by the window
        public static Func<string, byte[]> Loader;

        static UIElement RenderImage(RBlock b, Action<string> openLink)
        {
            Border box = new Border();
            box.Margin = new Thickness(b.Level * 20, 2, 0, 10);
            box.HorizontalAlignment = HorizontalAlignment.Left;
            box.CornerRadius = new CornerRadius(10);
            box.ClipToBounds = true;
            TextBlock wait = new TextBlock();
            wait.Text = b.Alt.Length > 0 ? b.Alt : "Loading picture…";
            wait.FontSize = 12.5;
            wait.FontStyle = FontStyles.Italic;
            wait.SetResourceReference(TextBlock.ForegroundProperty, "T3");
            box.Child = wait;
            string src = b.Img, alt = b.Alt;
            Func<string, byte[]> loader = Loader;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] data = null;
                try
                {
                    Match dm = Regex.Match(src, @"^data:image/[a-z0-9.+\-]+;base64,(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                    if (dm.Success) data = Convert.FromBase64String(dm.Groups[1].Value);
                    else if (loader != null) data = loader(src);
                }
                catch (Exception) { }
                box.Dispatcher.BeginInvoke(new Action(delegate
                {
                    try
                    {
                        if (data == null || data.Length == 0) { wait.Text = alt.Length > 0 ? alt : "(picture could not be loaded)"; return; }
                        System.Windows.Media.Imaging.BitmapImage bi = new System.Windows.Media.Imaging.BitmapImage();
                        using (System.IO.MemoryStream ms = new System.IO.MemoryStream(data))
                        {
                            bi.BeginInit();
                            bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                            bi.DecodePixelWidth = 900;
                            bi.StreamSource = ms;
                            bi.EndInit();
                        }
                        bi.Freeze();
                        Image im = new Image();
                        im.Source = bi;
                        im.Stretch = Stretch.Uniform;
                        im.StretchDirection = StretchDirection.DownOnly;
                        im.MaxWidth = 560;
                        im.ToolTip = alt;
                        System.Windows.Media.RenderOptions.SetBitmapScalingMode(im, System.Windows.Media.BitmapScalingMode.HighQuality);
                        if (Regex.IsMatch(src, @"^https?://", RegexOptions.IgnoreCase)) { im.Cursor = System.Windows.Input.Cursors.Hand; im.MouseLeftButtonUp += delegate { openLink(src); }; }
                        box.Child = im;
                    }
                    catch (Exception) { wait.Text = alt.Length > 0 ? alt : "(picture could not be loaded)"; }
                }));
            });
            return box;
        }

        public static void Open(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (!Regex.IsMatch(url, @"^(https?://|mailto:)", RegexOptions.IgnoreCase)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }
    }
}
