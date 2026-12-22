using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CampusMidnight
{
    // the in-app notification centre, the once-a-minute check for new work and grades, and the offline pill
    sealed partial class MainWindow
    {
        sealed class NoteItem
        {
            public DateTime At = DateTime.Now;
            public string Title = "", Body = "", Go = "";
            public bool Read;
        }

        readonly List<NoteItem> notes = new List<NoteItem>();
        bool notesLoaded;
        Button bellButton;
        Border bellBadge;
        TextBlock bellBadgeText;
        Popup centre;
        Border offlinePill;
        TextBlock offlineText;
        readonly DispatcherTimer watch = new DispatcherTimer();
        bool offline, reconnecting;
        string snapFor = "";

        // ------------------------------------------------------------ storage
        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "").Replace("\n", "\\n"); }
        static string Unesc(string s)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    i++;
                    sb.Append(s[i] == 'n' ? '\n' : (s[i] == 't' ? '\t' : s[i]));
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        void LoadNotes()
        {
            if (notesLoaded) return;
            notesLoaded = true;
            try
            {
                string p = Disk.At("notifications.txt");
                if (!File.Exists(p)) return;
                foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string[] f = line.Split('\t');
                    if (f.Length < 5) continue;
                    NoteItem n = new NoteItem();
                    long ticks;
                    if (!long.TryParse(f[0], out ticks)) continue;
                    n.At = new DateTime(ticks);
                    n.Read = f[1] == "1";
                    n.Go = f[2];
                    n.Title = Unesc(f[3]);
                    n.Body = Unesc(f[4]);
                    notes.Add(n);
                }
            }
            catch (Exception ex) { Log.Error("loading notifications", ex); }
        }

        void SaveNotes()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (NoteItem n in notes) sb.AppendLine(n.At.Ticks + "\t" + (n.Read ? "1" : "0") + "\t" + n.Go + "\t" + Esc(n.Title) + "\t" + Esc(n.Body));
                File.WriteAllText(Disk.At("notifications.txt"), sb.ToString(), Encoding.UTF8);
            }
            catch (Exception) { }
        }

        int UnreadNotes()
        {
            int n = 0;
            foreach (NoteItem x in notes) if (!x.Read) n++;
            return n;
        }

        // ------------------------------------------------------------ raising a notification
        // goes in the notification centre and to Windows, like the class reminders always did
        void Notify(string title, string body, string go)
        {
            AddNote(title, body, go);
            PushToast(title, body, go);
        }

        void AddNote(string title, string body, string go)
        {
            LoadNotes();
            NoteItem n = new NoteItem();
            n.Title = title; n.Body = body; n.Go = go;
            notes.Insert(0, n);
            if (notes.Count > 80) notes.RemoveRange(80, notes.Count - 80);
            SaveNotes();
            UpdateBell();
        }

        // ------------------------------------------------------------ the bell in the top bar
        FrameworkElement BuildTopRight()
        {
            LoadNotes();
            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.VerticalAlignment = VerticalAlignment.Center;

            offlinePill = new Border();
            offlinePill.CornerRadius = new CornerRadius(14);
            offlinePill.Height = 28;
            offlinePill.VerticalAlignment = VerticalAlignment.Center;
            offlinePill.Padding = new Thickness(10, 0, 12, 0);
            offlinePill.Margin = new Thickness(0, 0, 8, 0);
            offlinePill.Cursor = Cursors.Hand;
            offlinePill.SetResourceReference(Border.BackgroundProperty, "BadSoft");
            offlinePill.Visibility = Visibility.Collapsed;
            StackPanel pr = new StackPanel();
            pr.Orientation = Orientation.Horizontal;
            pr.VerticalAlignment = VerticalAlignment.Center;
            TextBlock ri = UI.Icon("\uE72C", 12, "Bad");
            ri.Margin = new Thickness(0, 0, 6, 0);
            ri.VerticalAlignment = VerticalAlignment.Center;
            offlineText = UI.Text("Failed to load", 12, "Bad", true);
            offlineText.VerticalAlignment = VerticalAlignment.Center;
            pr.Children.Add(ri); pr.Children.Add(offlineText);
            offlinePill.Child = pr;
            offlinePill.MouseLeftButtonUp += delegate { Reconnect(); };
            offlinePill.ToolTip = "Reload and sign in again";
            sp.Children.Add(offlinePill);

            Grid bellHost = BellVisual(out bellButton, out bellBadge, out bellBadgeText);
            sp.Children.Add(bellHost);
            UpdateBell();
            return sp;
        }

        // the bell with its unread count, as used in the top bar (and again in full screen)
        Grid BellVisual(out Button btn, out Border badge, out TextBlock badgeText)
        {
            Grid bellHost = new Grid();
            Button bb = UI.IconBtn("\uE7ED", 16, null);
            System.Windows.Shapes.Path bell = new System.Windows.Shapes.Path();
            bell.Data = Geometry.Parse("M12,3 C8.5,3 6.5,5.7 6.5,9 L6.5,12.5 C6.5,14 5.5,15.2 4.5,16.2 L19.5,16.2 C18.5,15.2 17.5,14 17.5,12.5 L17.5,9 C17.5,5.7 15.5,3 12,3 Z M10,19 C10.3,20.2 11,21 12,21 C13,21 13.7,20.2 14,19");
            bell.StrokeThickness = 1.7;
            bell.StrokeLineJoin = PenLineJoin.Round;
            bell.StrokeStartLineCap = PenLineCap.Round;
            bell.StrokeEndLineCap = PenLineCap.Round;
            bell.Fill = Brushes.Transparent;
            bell.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "T2");
            bell.Stretch = Stretch.Uniform;
            bell.Width = 18; bell.Height = 18;
            bb.Content = bell;
            bb.VerticalAlignment = VerticalAlignment.Center;
            bb.Click += delegate { ToggleCentre(); };
            bb.ToolTip = "Notifications";
            bellHost.Children.Add(bb);
            Border bd = new Border();
            bd.CornerRadius = new CornerRadius(8);
            bd.MinWidth = 16; bd.Height = 16;
            bd.Padding = new Thickness(4, 0, 4, 0);
            bd.HorizontalAlignment = HorizontalAlignment.Right;
            bd.VerticalAlignment = VerticalAlignment.Top;
            bd.Margin = new Thickness(0, 2, 0, 0);
            bd.IsHitTestVisible = false;
            bd.SetResourceReference(Border.BackgroundProperty, "Acc");
            TextBlock bt = UI.Text("", 10.5, "T1", true);
            bt.SetResourceReference(TextBlock.ForegroundProperty, "AccOn");
            bt.HorizontalAlignment = HorizontalAlignment.Center;
            bt.VerticalAlignment = VerticalAlignment.Center;
            bt.TextAlignment = TextAlignment.Center;
            bt.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;   // digits sit in the middle of the dot, not on the baseline
            bt.LineHeight = 15;
            bt.Margin = new Thickness(1, -1, 1, 0);
            bd.Padding = new Thickness(0);
            bd.Child = bt;
            bellHost.Children.Add(bd);
            btn = bb; badge = bd; badgeText = bt;
            return bellHost;
        }

        Button BellAnchor() { return fsOn && fsBellBtn != null ? fsBellBtn : bellButton; }

        void UpdateBell()
        {
            if (bellBadge == null) return;
            int n = UnreadNotes();
            bellBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            bellBadgeText.Text = n > 9 ? "9+" : n.ToString();
            if (fsBellBadge != null)
            {
                fsBellBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
                fsBellBadgeText.Text = n > 9 ? "9+" : n.ToString();
            }
            if (offlinePill != null)
            {
                offlinePill.Visibility = offline ? Visibility.Visible : Visibility.Collapsed;
                offlineText.Text = reconnecting ? "Reloading…" : "Failed to load";
            }
        }

        static string Ago(DateTime t)
        {
            TimeSpan d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "Just now";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + " min ago";
            if (d.TotalHours < 24 && t.Date == DateTime.Today) return (int)d.TotalHours + " h ago";
            if (t.Date == DateTime.Today.AddDays(-1)) return "Yesterday";
            return t.ToString("MMM d");
        }

        // "view" or "view|target": go to the page, then open the exact assignment, class or message
        void OpenNote(string go)
        {
            if (string.IsNullOrEmpty(go)) return;
            if (!IsVisible) ShowFromTray();
            else if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
            if (go == "centre") { Dispatcher.BeginInvoke(new Action(ToggleCentre), System.Windows.Threading.DispatcherPriority.Background); return; }
            string[] parts = go.Split(new char[] { '|' }, 2);
            string target = parts.Length > 1 ? parts[1] : "";
            if (parts[0].Length > 0) Go(parts[0]);
            if (snap == null) return;
            if (target.StartsWith("assign:"))
            {
                string key = target.Substring(7);
                foreach (Assign a in snap.Assigns) if (AKey(a) == key) { OpenAssign(a); return; }
            }
            else if (target.StartsWith("msg:"))
            {
                string id = target.Substring(4);
                foreach (Msg m in snap.Messages) if (m.Id == id) { OpenMessage(m); return; }
                foreach (Msg m in snap.Notices) if (m.Id == id) { OpenMessage(m); return; }
            }
            else if (target.StartsWith("course:"))
            {
                string nm = target.Substring(7);
                foreach (Course c in snap.Courses) if (string.Equals(c.Name, nm, StringComparison.OrdinalIgnoreCase)) { OpenCourse(c); return; }
            }
        }

        void ToggleCentre()
        {
            if (centre != null && centre.IsOpen) { centre.IsOpen = false; return; }
            BuildCentre();
        }

        void BuildCentre()
        {
            LoadNotes();
            // everything popped up is in the list now, so the pop-ups go away
            if (toastHost != null) toastHost.Children.Clear();
            if (fsToastHost != null) fsToastHost.Children.Clear();
            if (centre == null)
            {
                centre = new Popup();
                centre.StaysOpen = false;
                centre.AllowsTransparency = true;
                centre.Placement = PlacementMode.Custom;
                // the panel's right edge lines up with the bell and it hangs just below it, wherever the bell is
                centre.CustomPopupPlacementCallback = delegate(Size popup, Size target, Point offset)
                {
                    double zz = UI.Zoom;
                    double x = target.Width + 14 * zz - popup.Width + 26 * zz;
                    return new CustomPopupPlacement[] {
                        new CustomPopupPlacement(new Point(x, target.Height), PopupPrimaryAxis.None),
                        new CustomPopupPlacement(new Point(0, target.Height), PopupPrimaryAxis.None) };
                };
            }
            centre.PlacementTarget = BellAnchor();
            centre.IsOpen = false;

            StackPanel col = new StackPanel();
            Grid head = UI.Cols(1, 0, 0);
            head.Margin = new Thickness(4, 0, 0, 10);
            UI.At(head, UI.Text("Notifications", 16, "T1", true), 0);
            Button mark = UI.Btn("Mark all read", "Flat", delegate { foreach (NoteItem x in notes) x.Read = true; SaveNotes(); UpdateBell(); BuildCentre(); });
            mark.Padding = new Thickness(8, 4, 8, 4);
            mark.Foreground = (Brush)Application.Current.Resources["AccText"];
            mark.FontSize = 12.5;
            Button clear = UI.Btn("Clear", "Flat", delegate { notes.Clear(); SaveNotes(); UpdateBell(); BuildCentre(); });
            clear.Padding = new Thickness(8, 4, 8, 4);
            clear.Foreground = (Brush)Application.Current.Resources["T3"];
            clear.FontSize = 12.5;
            UI.At(head, mark, 1);
            UI.At(head, clear, 2);
            col.Children.Add(head);

            StackPanel list = new StackPanel();
            if (notes.Count == 0)
            {
                TextBlock e = UI.Wrap("Nothing yet. New assignments, new grades and class reminders will show up here.", 13, "T3");
                e.Margin = new Thickness(4, 14, 4, 18);
                list.Children.Add(e);
            }
            foreach (NoteItem n in notes)
            {
                NoteItem ni = n;
                Grid g = UI.Cols(0, 1);
                // a round badge with an icon for the kind of notification; a small dot marks the ones not seen yet
                Grid badge = new Grid();
                badge.Width = 34; badge.Height = 34;
                badge.Margin = new Thickness(0, 0, 12, 0);
                badge.VerticalAlignment = VerticalAlignment.Top;
                Border bg = new Border();
                bg.CornerRadius = new CornerRadius(17);
                bg.SetResourceReference(Border.BackgroundProperty, "AccSoft");
                badge.Children.Add(bg);
                TextBlock ig = new TextBlock();
                ig.Text = NoteGlyph(n);
                ig.FontFamily = new FontFamily("Segoe MDL2 Assets");
                ig.FontSize = 15;
                ig.HorizontalAlignment = HorizontalAlignment.Center;
                ig.VerticalAlignment = VerticalAlignment.Center;
                ig.SetResourceReference(TextBlock.ForegroundProperty, "AccText");
                badge.Children.Add(ig);
                if (!n.Read)
                {
                    Border dot = new Border();
                    dot.Width = 10; dot.Height = 10; dot.CornerRadius = new CornerRadius(5);
                    dot.HorizontalAlignment = HorizontalAlignment.Right; dot.VerticalAlignment = VerticalAlignment.Top;
                    dot.Margin = new Thickness(0, -1, -1, 0);
                    dot.BorderThickness = new Thickness(2);
                    dot.SetResourceReference(Border.BackgroundProperty, "Acc");
                    dot.SetResourceReference(Border.BorderBrushProperty, "Bg2");
                    badge.Children.Add(dot);
                }
                UI.At(g, badge, 0);
                StackPanel tx = new StackPanel();
                Grid tl = UI.Cols(1, 0);
                UI.At(tl, UI.Text(n.Title, 13.5, "T1", true), 0);
                TextBlock ag = UI.Text(Ago(n.At), 11.5, "T3", false);
                ag.Margin = new Thickness(10, 1, 0, 0);
                UI.At(tl, ag, 1);
                tx.Children.Add(tl);
                if (n.Body.Length > 0) tx.Children.Add(UI.Margin(UI.Wrap(n.Body, 12.5, "T2"), 0, 2, 0, 0));
                UI.At(g, tx, 1);
                Border row = new Border();
                row.CornerRadius = new CornerRadius(9);
                row.Padding = new Thickness(8, 8, 8, 8);
                row.Background = Brushes.Transparent;
                row.Child = g;
                row.Cursor = Cursors.Hand;
                row.MouseEnter += delegate { row.SetResourceReference(Border.BackgroundProperty, "Bg3"); };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate
                {
                    centre.IsOpen = false;
                    OpenNote(ni.Go);
                };
                list.Children.Add(row);
            }
            ScrollViewer sv = UI.Scroll(list);
            double z = UI.Zoom;
            sv.MaxHeight = Math.Max(240, Math.Min(480, (SystemParameters.WorkArea.Height - 160) / z));
            col.Children.Add(sv);

            Border card = new Border();
            card.Width = 380;
            card.Padding = new Thickness(14);
            card.Margin = new Thickness(12 * z, 6 * z, 26 * z, 30 * z);
            card.LayoutTransform = new ScaleTransform(z, z);   // popups are separate windows, so they follow the app zoom themselves
            card.CornerRadius = new CornerRadius(14);
            card.SetResourceReference(Border.BackgroundProperty, "Bg2");
            card.SetResourceReference(Border.BorderBrushProperty, "Line2");
            card.BorderThickness = new Thickness(1);
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = Theme.ShadowOp, Color = Theme.Dark ? Colors.Black : Color.FromRgb(40, 50, 75) };
            card.Child = col;
            centre.Child = card;
            centre.IsOpen = true;
            UI.FadeIn(card, 0);
            // the rows above keep their unread dots; the count on the bell goes away now they have been seen
            bool any = UnreadNotes() > 0;
            foreach (NoteItem x in notes) x.Read = true;
            if (any) { SaveNotes(); UpdateBell(); }
        }

        // the icon for a notification, from what it says
        static string NoteGlyph(NoteItem n)
        {
            string t = (n.Title ?? "").ToLowerInvariant();
            string go = n.Go ?? "";
            if (t.StartsWith("update") || t.StartsWith("noctua") || t.Contains("special feature") || go.StartsWith("settings")) return "\uE713";   // gear
            if (t.StartsWith("graded") || t.Contains("assignments graded") || t.StartsWith("score changed") || go.StartsWith("grades")) return "\uE73E";   // check mark
            if (t.Contains("new assignment") || go.StartsWith("assignments")) return "\uE7C3";   // page
            if (t.Contains("missed")) return "\uE81C";   // history
            if (t.Contains("message") || t.Contains("announcement") || go.StartsWith("inbox")) return "\uE715";   // mail
            if (t.Contains("starts") || t.Contains("ends") || t.Contains("class") || go.StartsWith("now")) return "\uE121";   // clock
            if (t.Contains("offline") || t.Contains("failed")) return "\uE7BA";   // warning
            return "\uEA8F";   // bell
        }

        // ------------------------------------------------------------ what was seen last time, kept on disk so work that arrived while Noctua was closed is noticed
        string SeenPath(string pid)
        {
            return Disk.At("seen-" + Disk.SafeName((api != null ? api.Host : "") + "-" + (pid ?? "")) + ".txt");
        }

        void SaveSeen(Snapshot s, string pid)
        {
            if (s == null || api == null || api.IsDemo || !s.HasAny) return;
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (Assign a in s.Assigns)
                    sb.AppendLine("A\t" + Esc(a.Id) + "\t" + Esc(a.Course) + "\t" + Esc(a.Name) + "\t" + (a.Due.HasValue ? a.Due.Value.Ticks.ToString() : "") + "\t" + a.Status + "\t" + Esc(a.ScoreText)
                        + "\t" + (a.Percent.HasValue ? a.Percent.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") + "\t" + (a.InDropped ? "1" : "0"));
                foreach (Msg m in s.Messages) sb.AppendLine("M\t" + Esc(m.Id) + "\t" + Esc(m.Subject) + "\t" + Esc(m.From));
                foreach (Msg m in s.Notices) sb.AppendLine("N\t" + Esc(m.Id) + "\t" + Esc(m.Subject) + "\t" + Esc(m.From));
                File.WriteAllText(SeenPath(pid), sb.ToString(), Encoding.UTF8);
            }
            catch (Exception) { }
        }

        Snapshot LoadSeen(string pid)
        {
            try
            {
                string p = SeenPath(pid);
                if (!File.Exists(p)) return null;
                Snapshot s = new Snapshot();
                foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string[] f = line.Split('\t');
                    if (f[0] == "A" && f.Length >= 9)
                    {
                        Assign a = new Assign();
                        a.Id = Unesc(f[1]); a.Course = Unesc(f[2]); a.Name = Unesc(f[3]);
                        long tk; if (long.TryParse(f[4], out tk)) a.Due = new DateTime(tk);
                        a.Status = f[5]; a.ScoreText = Unesc(f[6]);
                        double pc; if (double.TryParse(f[7], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pc)) a.Percent = pc;
                        a.InDropped = f[8] == "1";
                        s.Assigns.Add(a);
                    }
                    else if ((f[0] == "M" || f[0] == "N") && f.Length >= 4)
                    {
                        Msg m = new Msg();
                        m.Id = Unesc(f[1]); m.Subject = Unesc(f[2]); m.From = Unesc(f[3]);
                        (f[0] == "M" ? s.Messages : s.Notices).Add(m);
                    }
                }
                return s.HasAny ? s : null;
            }
            catch (Exception) { return null; }
        }

        // ------------------------------------------------------------ what changed since last time
        static string AKey(Assign a)
        {
            return a.Id.Length > 0 ? "id:" + a.Id : a.Course + "|" + a.Name + "|" + (a.Due.HasValue ? a.Due.Value.ToString("yyyyMMdd") : "");
        }

        static string Fingerprint(Snapshot s)
        {
            if (s == null) return "";
            double sum = 0;
            foreach (Course c in s.Courses) if (c.Percent.HasValue) sum += c.Percent.Value;
            int graded = 0;
            foreach (Assign a in s.Assigns) if (a.Status == "graded") graded++;
            return s.Courses.Count + "|" + Math.Round(sum, 2) + "|" + s.Assigns.Count + "|" + graded + "|" + s.Messages.Count + "|" + s.Notices.Count + "|" + s.Docs.Count;
        }

        // new work, newly graded work and new messages between two loads
        List<string[]> Changes(Snapshot oldS, Snapshot newS)
        {
            List<string[]> found = new List<string[]>();   // title, body, view
            if (oldS == null || newS == null || !oldS.HasAny) return found;
            Dictionary<string, Assign> before = new Dictionary<string, Assign>();
            foreach (Assign a in oldS.Assigns) before[AKey(a)] = a;
            List<string[]> fresh = new List<string[]>(), graded = new List<string[]>();
            foreach (Assign a in newS.Assigns)
            {
                if (a.InDropped) continue;
                Assign o;
                string due = a.Due.HasValue ? "  ·  due " + a.Due.Value.ToString("MMM d") : "";
                if (!before.TryGetValue(AKey(a), out o))
                {
                    if (a.Status == "graded" && a.ScoreText.Length > 0) graded.Add(new string[] { "Graded: " + a.Name, a.Course + "  ·  " + a.ScoreText + (a.Percent.HasValue ? "  (" + Rows.Fmt(a.Percent) + "%)" : ""), "assignments|assign:" + AKey(a) });
                    else fresh.Add(new string[] { "New assignment: " + a.Name, a.Course + due, "assignments|assign:" + AKey(a) });
                }
                else if (o.Status != "graded" && a.Status == "graded" && a.ScoreText.Length > 0)
                    graded.Add(new string[] { "Graded: " + a.Name, a.Course + "  ·  " + a.ScoreText + (a.Percent.HasValue ? "  (" + Rows.Fmt(a.Percent) + "%)" : ""), "assignments|assign:" + AKey(a) });
                else if (o.Status == "graded" && a.Status == "graded" && o.ScoreText != a.ScoreText && a.ScoreText.Length > 0)
                    graded.Add(new string[] { "Score changed: " + a.Name, a.Course + "  ·  " + o.ScoreText + " to " + a.ScoreText, "assignments|assign:" + AKey(a) });
            }
            AddGrouped(found, fresh, " new assignments", "assignments");
            AddGrouped(found, graded, " assignments graded", "grades");
            HashSet<string> seen = new HashSet<string>();
            foreach (Msg m in oldS.Messages) seen.Add(m.Id);
            foreach (Msg m in oldS.Notices) seen.Add(m.Id);
            List<string[]> msgs = new List<string[]>();
            foreach (Msg m in newS.Messages) if (m.Id.Length > 0 && !seen.Contains(m.Id)) msgs.Add(new string[] { "New message: " + (m.Subject.Length > 0 ? m.Subject : "(no subject)"), m.From, "inbox|msg:" + m.Id });
            foreach (Msg m in newS.Notices) if (m.Id.Length > 0 && !seen.Contains(m.Id)) msgs.Add(new string[] { "New announcement: " + (m.Subject.Length > 0 ? m.Subject : "(no subject)"), m.From, "inbox|msg:" + m.Id });
            AddGrouped(found, msgs, " new messages", "inbox");
            return found;
        }

        static void AddGrouped(List<string[]> into, List<string[]> items, string plural, string view)
        {
            if (items.Count == 0) return;
            if (items.Count <= 3) { into.AddRange(items); return; }
            into.Add(new string[] { items.Count + plural, items[0][0] + " and more", view });   // no single target: just the page
        }

        // ------------------------------------------------------------ loading
        static bool LooksOffline(Exception ex)
        {
            for (Exception e = ex; e != null; e = e.InnerException)
            {
                WebException we = e as WebException;
                if (we != null && (we.Status == WebExceptionStatus.ConnectFailure || we.Status == WebExceptionStatus.NameResolutionFailure
                    || we.Status == WebExceptionStatus.Timeout || we.Status == WebExceptionStatus.ProxyNameResolutionFailure
                    || we.Status == WebExceptionStatus.SendFailure || we.Status == WebExceptionStatus.ReceiveFailure
                    || we.Status == WebExceptionStatus.ConnectionClosed)) return true;
                if (e is System.Net.Sockets.SocketException) return true;
            }
            return false;
        }

        void SetOffline(bool v)
        {
            if (offline == v && !reconnecting) { UpdateBell(); return; }
            offline = v;
            if (!v) reconnecting = false;
            Log.Write(v ? "offline: keeping the data already loaded" : "back online");
            UpdateBell();
        }

        // the red pill: check the connection, sign in again if the session ended, then refresh
        void Reconnect()
        {
            if (reconnecting || api == null) return;
            reconnecting = true;
            UpdateBell();
            Api a = api;
            Task.Run(delegate
            {
                bool reach = false, auth = false;
                try { reach = a.Reachable(); auth = reach && a.CheckAuth(); } catch (Exception) { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    reconnecting = false;
                    if (a != api) return;
                    if (!reach) { UpdateBell(); return; }
                    if (!auth) { SetOffline(false); SessionEnded(); return; }
                    SetOffline(false);
                    RefreshData(false);
                }));
            });
        }

        void StartWatch()
        {
            watch.Interval = TimeSpan.FromSeconds(15);   // Campus cannot push news, so it is asked often and the answer shows the moment it arrives
            watch.Tick -= WatchTick;
            watch.Tick += WatchTick;
            watch.Start();
        }

        void WatchTick(object sender, EventArgs e)
        {
            if (api == null) return;
            RefreshData(true);
        }
    }
}
