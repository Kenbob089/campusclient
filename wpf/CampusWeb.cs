using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CampusMidnight
{
    // Campus itself, inside Noctua: a window with the real portal, already signed in.
    // It also learns which addresses the portal uses for messages, documents and attendance.
    sealed partial class MainWindow
    {
        Window campusWin;
        WebView2 campusWv;
        bool webDiscBusy;

        // page: "" (home), a page name like documents, or a full path starting with /
        string CampusUrl(string page)
        {
            if (!string.IsNullOrEmpty(page) && page.StartsWith("/")) return api.Origin + page;
            if (!string.IsNullOrEmpty(page) && page.StartsWith("menu:")) page = "home";   // opened at home, then the menu item is clicked
            string role = api.Portal == "parents" ? "parent" : "student";
            string pg = string.IsNullOrEmpty(page) ? "home" : page;
            string u = api.Origin + "/campus/nav-wrapper/" + role + "/portal/" + role + "/" + pg;
            if (!string.IsNullOrEmpty(api.AppName)) u += "?appName=" + Uri.EscapeDataString(api.AppName);
            return u;
        }

        static readonly Regex CapWanted = new Regex("attend|absen|document|messag|inbox|messenger|notice|announce|behavior|fee|health", RegexOptions.IgnoreCase);

        // makes the web view ready: own profile folder, the signed-in cookies, and a listener that notes portal addresses
        async Task PrepareWeb(WebView2 wv)
        {
            string data = Path.Combine(Disk.Dir(), "webview");
            CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, data);
            await wv.EnsureCoreWebView2Async(env);
            string host = new Uri(api.Origin).Host;
            Api a = api;
            foreach (Cookie c in a.CookieList())
            {
                try
                {
                    CoreWebView2Cookie wc = wv.CoreWebView2.CookieManager.CreateCookie(c.Name, c.Value, host, string.IsNullOrEmpty(c.Path) ? "/" : c.Path);
                    wc.IsSecure = c.Secure; wc.IsHttpOnly = c.HttpOnly;
                    wv.CoreWebView2.CookieManager.AddOrUpdateCookie(wc);
                }
                catch (Exception) { }
            }
            wv.CoreWebView2.WebResourceResponseReceived += delegate(object s2, CoreWebView2WebResourceResponseReceivedEventArgs e2)
            {
                try
                {
                    Uri u = new Uri(e2.Request.Uri);
                    if (!string.Equals(u.Host, host, StringComparison.OrdinalIgnoreCase)) return;
                    string pq = u.AbsolutePath;
                    int sc = e2.Response.StatusCode;
                    if (!Regex.IsMatch(pq, @"\.(js|css|png|svg|jpg|gif|ico|woff2?|ttf|map|html)$", RegexOptions.IgnoreCase)) a.Seen(sc, pq, u.Query);
                    if (sc < 200 || sc >= 300) return;
                    if (!(pq.Contains("/api/") || pq.Contains("/resources/"))) return;
                    if (pq.EndsWith(".js") || pq.EndsWith(".css") || pq.EndsWith(".png") || pq.EndsWith(".svg") || pq.EndsWith(".json") || pq.Contains("/nav-wrapper/assets/")) return;
                    // addresses that need a query (dates, ids) are noted with it first
                    if (u.Query.Length > 1 && CapWanted.IsMatch(pq)) a.Capture(pq + u.Query);
                    a.Capture(pq);
                }
                catch (Exception) { }
            };
        }

        void OpenCampusWindow(string page) { OpenCampusWindow(page, false); }

        // A WebView2 that is only left for the garbage collector can throw from its finalizer, which closes the whole app.
        // Disposing it ourselves, when its window closes, and telling the collector not to finalize it again avoids that.
        static void KillWeb(WebView2 wv)
        {
            try { wv.Dispose(); } catch (Exception) { }
            try { GC.SuppressFinalize(wv); } catch (Exception) { }
        }

        // Some Campus pages have no address that works when typed in (the page comes up blank). For those the portal is
        // opened at its home and the item in its own menu is clicked, like a person would.
        async void ClickCampusMenu(WebView2 wv, string label)
        {
            const string script = "(function(t){function walk(root){var all=root.querySelectorAll('*');for(var i=0;i<all.length;i++){var e=all[i];var x=(e.innerText||'').trim().toLowerCase();if(x===t&&e.children.length<=3&&e.offsetParent!==null){var c=e.closest('a,button,[role=menuitem],[role=link],li')||e;c.click();return 'ok';}if(e.shadowRoot){var r=walk(e.shadowRoot);if(r)return r;}}return '';}return walk(document);})(" ;
            string call = script + System.Text.Json.JsonSerializer.Serialize(label.ToLowerInvariant()) + ")";
            for (int i = 0; i < 24; i++)
            {
                await Task.Delay(800);
                try
                {
                    if (wv.CoreWebView2 == null) continue;
                    string raw = await wv.CoreWebView2.ExecuteScriptAsync(call);
                    if (raw != null && raw.Contains("ok")) return;
                }
                catch (Exception) { }
            }
        }

        int docWindows;

        // doc = a document window: always a new one, so several can be open at once
        void OpenCampusWindow(string page, bool doc)
        {
            if (api == null || api.IsDemo || string.IsNullOrEmpty(api.LoginUrl)) { OpenSiteExternal(); return; }
            if (!doc && campusWin != null)
            {
                try
                {
                    if (campusWv != null && campusWv.CoreWebView2 != null)
                    {
                        campusWv.CoreWebView2.Navigate(CampusUrl(page));
                        if (page.StartsWith("menu:")) ClickCampusMenu(campusWv, page.Substring(5));
                    }
                    campusWin.Activate();
                    return;
                }
                catch (Exception) { campusWin = null; }
            }

            Window win = new Window();
            if (!doc) campusWin = win;
            win.Title = doc ? "Document" : "Campus";
            Window own = this;
            foreach (Window ow in Application.Current.Windows) if (ow != win && ow.IsActive && ow.IsVisible) { own = ow; break; }
            win.Owner = own;
            Rect wa = SystemParameters.WorkArea;
            win.Width = Math.Min(1180, wa.Width - 80); win.Height = Math.Min(820, wa.Height - 80);
            win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            if (doc)
            {
                // each new document window sits a little lower and to the right of the last
                int off = (docWindows % 8) * 30;
                docWindows++;
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                // the middle of the Noctua window (or the screen, if it is maximized or minimized)
                Rect box = wa;
                if (own.WindowState == WindowState.Normal && own.ActualWidth > 0) box = new Rect(own.Left, own.Top, own.ActualWidth, own.ActualHeight);
                win.Width = Math.Min(win.Width, Math.Max(480, box.Width - 40));
                win.Height = Math.Min(win.Height, Math.Max(360, box.Height - 40));
                win.Left = box.Left + (box.Width - win.Width) / 2 + off - 60;
                win.Top = box.Top + (box.Height - win.Height) / 2 + off - 60;
                win.Left = Math.Max(wa.Left, Math.Min(win.Left, wa.Right - win.Width));
                win.Top = Math.Max(wa.Top, Math.Min(win.Top, wa.Bottom - win.Height));
            }
            win.FontFamily = new FontFamily("Segoe UI");
            win.UseLayoutRounding = true;
            win.SetResourceReference(Window.BackgroundProperty, "Bg0");
            try { win.Icon = Icon; } catch (Exception) { }
            win.SourceInitialized += delegate { try { ChromeColors(new WindowInteropHelper(win).Handle); } catch (Exception) { } };
            win.Closed += delegate
            {
                if (doc) { docWindows = Math.Max(0, docWindows - 1); return; }
                campusWin = null; campusWv = null;
                try
                {
                    if (api != null && api.CapturedNew > 0)
                    {
                        api.CapturedNew = 0;
                        api.ResetDiscovery();
                        RefreshData(false);
                    }
                }
                catch (Exception) { }
            };
            win.PreviewKeyDown += delegate(object s0, KeyEventArgs e0) { if (e0.Key == Key.Escape) win.Close(); };

            Grid g = new Grid();
            RowDefinition r0 = new RowDefinition(); r0.Height = GridLength.Auto;
            RowDefinition r1 = new RowDefinition(); r1.Height = new GridLength(1, GridUnitType.Star);
            g.RowDefinitions.Add(r0); g.RowDefinitions.Add(r1);

            WebView2 wv = new WebView2();
            win.Closed += delegate { KillWeb(wv); };
            if (!doc) campusWv = wv;
            Grid.SetRow(wv, 1);
            wv.Visibility = Visibility.Hidden;
            TextBlock status = UI.Text("Opening Campus…", 14, "T2", false);
            status.HorizontalAlignment = HorizontalAlignment.Center;
            status.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(status, 1);

            Button back = UI.IconBtn("", 14, delegate { try { if (wv.CanGoBack) wv.GoBack(); } catch (Exception) { } });
            Button fwd = UI.IconBtn("", 14, delegate { try { if (wv.CanGoForward) wv.GoForward(); } catch (Exception) { } });
            Button rel = UI.IconBtn("", 14, delegate { try { wv.Reload(); } catch (Exception) { } });
            Button home = UI.IconBtn("", 14, delegate { try { if (wv.CoreWebView2 != null) wv.CoreWebView2.Navigate(CampusUrl("")); } catch (Exception) { } });
            home.ToolTip = "Campus home";
            Button ext = UI.Btn("Open in browser", "Ghost", delegate { OpenSiteExternal(); });
            back.ToolTip = "Back"; fwd.ToolTip = "Forward"; rel.ToolTip = "Reload";
            ext.VerticalAlignment = VerticalAlignment.Center;
            ext.Margin = new Thickness(8, 0, 0, 0);
            StackPanel bar = UI.Row(back, fwd, rel, home, ext);
            bar.Margin = new Thickness(8, 6, 8, 6);
            Grid.SetRow(bar, 0);
            g.Children.Add(bar); g.Children.Add(wv); g.Children.Add(status);
            win.Content = g;

            string url = CampusUrl(page);
            win.Loaded += async delegate
            {
                try
                {
                    await PrepareWeb(wv);
                    wv.CoreWebView2.NewWindowRequested += delegate(object s1, CoreWebView2NewWindowRequestedEventArgs e1) { e1.Handled = true; wv.CoreWebView2.Navigate(e1.Uri); };
                    wv.CoreWebView2.NavigationCompleted += delegate { status.Visibility = Visibility.Collapsed; wv.Visibility = Visibility.Visible; };
                    wv.CoreWebView2.Navigate(url);
                    if (page.StartsWith("menu:")) ClickCampusMenu(wv, page.Substring(5));
                }
                catch (Exception ex)
                {
                    Log.Write("campus window: " + ex.Message);
                    try { win.Close(); } catch (Exception) { }
                    OpenSiteExternal();
                }
            };
            win.Show();
        }

        readonly System.Threading.SemaphoreSlim msgGate = new System.Threading.SemaphoreSlim(1, 1);

        // Campus fills a message page in with script after it loads, so a plain download only gets the empty form.
        // This opens the page out of sight in the web view, waits for the words to appear and reads them.
        async Task<string> WebMessageBody(Msg m)
        {
            if (api == null || api.IsDemo || string.IsNullOrEmpty(api.LoginUrl)) return "";
            List<string> urls = new List<string>();
            foreach (string pth in api.MessagePaths(m.Id, m.RecipientId, m.ContextId, m.Url)) urls.Add(api.Origin + pth);
            if (urls.Count > 5) urls.RemoveRange(5, urls.Count - 5);
            string result = "";
            await msgGate.WaitAsync();
            Window w = new Window();
            try
            {
                w.Width = 900; w.Height = 700;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -12000; w.Top = -12000;
                w.ShowInTaskbar = false; w.ShowActivated = false; w.WindowStyle = WindowStyle.None;
                WebView2 wv = new WebView2();
                w.Closed += delegate { KillWeb(wv); };
                w.Content = wv;
                w.Show();
                await PrepareWeb(wv);
                const string script = "(function(){function t(d){try{return d.body?d.body.innerText:''}catch(e){return ''}}var s=t(document);var f=document.querySelectorAll('iframe');for(var i=0;i<f.length;i++){try{s+='\\n'+t(f[i].contentDocument)}catch(e){}}return s;})()";
                foreach (string u in urls)
                {
                    TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
                    EventHandler<CoreWebView2NavigationCompletedEventArgs> h = delegate { done.TrySetResult(true); };
                    wv.CoreWebView2.NavigationCompleted += h;
                    wv.CoreWebView2.Navigate(u);
                    await Task.WhenAny(done.Task, Task.Delay(15000));
                    wv.CoreWebView2.NavigationCompleted -= h;
                    string last = "";
                    for (int i = 0; i < 16; i++)
                    {
                        await Task.Delay(700);
                        string raw = await wv.CoreWebView2.ExecuteScriptAsync(script);
                        string txt = "";
                        try { txt = System.Text.Json.JsonSerializer.Deserialize<string>(raw) ?? ""; } catch (Exception) { }
                        string clean = Api.MessageText(txt);
                        if (clean.Length > 0 && clean == last) { result = clean; break; }   // stopped changing: it has finished filling in
                        last = clean;
                    }
                    if (result.Length > 0) break;
                }
            }
            catch (Exception ex) { Log.Write("message page: " + ex.Message); }
            try { w.Close(); } catch (Exception) { }
            msgGate.Release();
            try
            {
                if (api != null && api.CapturedNew > 0) { api.CapturedNew = 0; api.ResetDiscovery(); }
            }
            catch (Exception) { }
            return result;
        }

        // once in a while, opens the attendance, documents and message pages out of sight so the app learns which addresses they use
        async void WebDiscover()
        {
            if (api == null || api.IsDemo || webDiscBusy || campusWin != null) return;
            string stamp = Disk.At("webdisc-" + Disk.SafeName(api.Host) + ".txt");
            try { if (api.SeenList().Length > 0 && File.Exists(stamp) && (DateTime.Now - File.GetLastWriteTime(stamp)).TotalHours < 12) return; } catch (Exception) { }
            webDiscBusy = true;
            Window w = new Window();
            try
            {
                w.Width = 900; w.Height = 700;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -12000; w.Top = -12000;
                w.ShowInTaskbar = false;
                w.ShowActivated = false;
                w.WindowStyle = WindowStyle.None;
                WebView2 wv = new WebView2();
                w.Closed += delegate { KillWeb(wv); };
                w.Content = wv;
                w.Show();
                await PrepareWeb(wv);
                string[] pages = new string[] { "attendance", "documents", "message-center" };
                foreach (string pg in pages)
                {
                    TaskCompletionSource<bool> done = new TaskCompletionSource<bool>();
                    EventHandler<CoreWebView2NavigationCompletedEventArgs> h = delegate { done.TrySetResult(true); };
                    wv.CoreWebView2.NavigationCompleted += h;
                    wv.CoreWebView2.Navigate(CampusUrl(pg));
                    await Task.WhenAny(done.Task, Task.Delay(20000));
                    wv.CoreWebView2.NavigationCompleted -= h;
                    await Task.Delay(6000);
                }
                try { File.WriteAllText(stamp, DateTime.Now.ToString("o")); } catch (Exception) { }
            }
            catch (Exception ex) { Log.Write("web discovery: " + ex.Message); }
            try { w.Close(); } catch (Exception) { }
            webDiscBusy = false;
            try
            {
                if (api != null && api.CapturedNew > 0)
                {
                    api.CapturedNew = 0;
                    api.ResetDiscovery();
                    RefreshData(false);
                }
            }
            catch (Exception) { }
        }
    }
}
