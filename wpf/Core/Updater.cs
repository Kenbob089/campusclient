using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace CampusMidnight
{
    // Looks for a newer Noctua on the GitHub release, downloads it beside the running exe and swaps it in.
    // Windows lets a running exe be renamed, so the swap is: Noctua.exe -> Noctua.exe.<pid>.old, new file -> Noctua.exe,
    // start the new one (it waits for this process to exit), then close this one.
    static class Updater
    {
        public const string BaseUrl = "https://github.com/Kenbob089/campusclient/releases/download/latest/";
        public const string BetaUrl = "https://github.com/Kenbob089/campusclient/releases/download/beta/";
        public const string SetupUrl = "https://github.com/Kenbob089/campusclient/releases/download/installer-latest/";

        public static bool JustUpdated;          // this run was started by an update
        public static bool StartHidden;          // ...and Noctua was in the tray before it

        public static Version CurrentV;
        public static Version LatestV;
        public static int CurrentBeta, LatestBeta;   // 0 = a normal release, otherwise the number in "1.0.43-beta.1"
        public static bool BetaChannel;              // also look at the beta release
        static string source = BaseUrl;              // where the newest version was found
        static string readyFor = "";                 // the version of the downloaded file
        public static string Latest = "";        // as shown
        public static bool Checking, Downloading, Ready;
        public static double Progress;
        public static string Error = "";
        public static string Waiting = "";       // why an automatic update has not happened yet (shown in Settings)
        public static bool StartMin;             // the new copy starts minimized (the old one was open but not in use)
        public static string Changelog = "";     // newest list from GitHub (empty = not fetched, use the built-in one)
        public static DateTime LastCheck = DateTime.MinValue;
        public static event Action Changed;

        static DateTime lastRaise = DateTime.MinValue;

        static Updater()
        {
            CurrentV = Norm(ReadVersion(Environment.ProcessPath));
            if (CurrentV == null) CurrentV = new Version(1, 0, 0, 0);
            // the file version has no room for "beta", the product version does
            try
            {
                Version v; int b;
                if (ParseVersion(FileVersionInfo.GetVersionInfo(Environment.ProcessPath).ProductVersion, out v, out b)) CurrentBeta = b;
            }
            catch (Exception) { }
        }

        public static Version Norm(Version v)
        {
            if (v == null) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        static Version ReadVersion(string path)
        {
            try
            {
                string s = FileVersionInfo.GetVersionInfo(path).FileVersion;
                Version v;
                if (!string.IsNullOrEmpty(s) && Version.TryParse(s, out v)) return v;
            }
            catch (Exception) { }
            return null;
        }

        // "1.0.43", "1.0.43-beta.2", with or without "+commit"
        static bool ParseVersion(string s, out Version v, out int beta)
        {
            v = null; beta = 0;
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim().Split('+')[0];
            int dash = s.IndexOf('-');
            if (dash >= 0)
            {
                string tag = s.Substring(dash + 1);
                s = s.Substring(0, dash);
                int dot = tag.LastIndexOf('.');
                if (dot < 0 || !int.TryParse(tag.Substring(dot + 1), out beta) || beta < 1) beta = 1;
            }
            if (!Version.TryParse(s, out v)) return false;
            v = Norm(v);
            return true;
        }

        // a beta comes before the release with the same number
        static int Compare(Version a, int aBeta, Version b, int bBeta)
        {
            int c = a.CompareTo(b);
            return c != 0 ? c : (aBeta == 0 ? int.MaxValue : aBeta).CompareTo(bBeta == 0 ? int.MaxValue : bBeta);
        }

        static string Show(Version v, int beta) { return Show(v) + (beta > 0 ? " beta " + beta : ""); }

        public static string Show(Version v)
        {
            if (v == null) return "";
            return v.Revision > 0 ? v.ToString(4) : v.ToString(3);
        }

        public static string CurrentText { get { return Show(CurrentV, CurrentBeta); } }
        public static bool Available { get { return LatestV != null && Compare(LatestV, LatestBeta, CurrentV, CurrentBeta) > 0; } }

        static void Raise(bool force)
        {
            if (!force && (DateTime.Now - lastRaise).TotalMilliseconds < (Downloading ? 1000 : 250)) return;
            lastRaise = DateTime.Now;
            Action a = Changed;
            if (a == null) return;
            System.Windows.Threading.Dispatcher d = System.Windows.Application.Current != null ? System.Windows.Application.Current.Dispatcher : null;
            if (d == null) return;
            // the settings page lives on the UI thread, so hand it over there
            d.BeginInvoke(new Action(delegate { try { a(); } catch (Exception) { } }));
        }

        static HttpClient Http()
        {
            HttpClient h = new HttpClient();
            h.Timeout = TimeSpan.FromMinutes(15);
            h.DefaultRequestHeaders.UserAgent.ParseAdd("Noctua/" + Show(CurrentV));
            h.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
            return h;
        }

        // must be called on the UI thread so the events come back on it
        // transient problems (no Wi-Fi yet, DNS hiccup, GitHub busy) are worth a second and third try
        static async Task<HttpResponseMessage> GetTry(HttpClient h, string url)
        {
            for (int i = 1; ; i++)
            {
                try
                {
                    HttpResponseMessage r = await h.GetAsync(url);
                    if ((int)r.StatusCode < 500 || i >= 3) return r;
                    r.Dispose();
                }
                catch (HttpRequestException) { if (i >= 3) throw; }
                catch (TaskCanceledException) { if (i >= 3) throw; }
                await Task.Delay(i * 2000);
            }
        }

        public static bool Offline;   // the last check failed because GitHub could not be reached

        static string Friendly(Exception ex)
        {
            if (ex is HttpRequestException || ex is TaskCanceledException || ex is IOException)
                return "Couldn't reach GitHub. Check your internet connection; Noctua will try again.";
            return "Couldn't check for updates: " + ex.Message;
        }

        public static async Task Check()
        {
            if (Checking) return;
            Checking = true; Error = ""; Offline = false;
            Raise(true);
            try
            {
                using (HttpClient h = Http())
                {
                    h.Timeout = TimeSpan.FromSeconds(15);
                    using (HttpResponseMessage r = await GetTry(h, BaseUrl + "version.txt"))
                    {
                        if (!r.IsSuccessStatusCode)
                            throw new Exception("GitHub answered " + (int)r.StatusCode + (r.StatusCode == System.Net.HttpStatusCode.NotFound ? " (the latest release has no version.txt yet: run the Noctua build once)" : ""));
                        string s = (await r.Content.ReadAsStringAsync()).Trim();
                        Version v; int beta;
                        if (!ParseVersion(s, out v, out beta)) throw new Exception("version.txt is not a version number");
                        string where = BaseUrl;
                        if (BetaChannel)
                        {
                            try
                            {
                                Version bv; int bb;
                                string t = await h.GetStringAsync(BetaUrl + "version.txt");
                                if (ParseVersion(t, out bv, out bb) && Compare(bv, bb, v, beta) > 0) { v = bv; beta = bb; where = BetaUrl; }
                            }
                            catch (Exception) { }     // there may be no beta at the moment
                        }
                        LatestV = v; LatestBeta = beta; source = where;
                        Latest = Show(LatestV, LatestBeta);
                        if (Ready && readyFor != Latest) Ready = false;     // a different version than the one downloaded
                        LastCheck = DateTime.Now;
                    }
                    try
                    {
                        string c = await h.GetStringAsync(source + "changelog.txt");
                        if (c.Trim().Length > 0) Changelog = c;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception ex)
            {
                Offline = ex is HttpRequestException || ex is TaskCanceledException || ex is IOException;
                Error = Friendly(ex);
                Log.Write("update check failed: " + ex.Message);
            }
            Checking = false;
            Raise(true);
        }

        public static async Task Download()
        {
            if (Downloading || Ready || !Available) return;
            Downloading = true; Progress = 0; Error = "";
            Raise(true);
            // the whole download runs away from the window, so nothing on screen waits for it
            await Task.Run(DownloadCore);
            Downloading = false;
            Raise(true);
        }

        static async Task DownloadCore()
        {
            string exe = Environment.ProcessPath;
            string tmp = exe + ".new";
            try
            {
                using (HttpClient h = Http())
                using (HttpResponseMessage r = await h.GetAsync(source + "Noctua.exe", HttpCompletionOption.ResponseHeadersRead))
                {
                    if (!r.IsSuccessStatusCode) throw new Exception("GitHub answered " + (int)r.StatusCode);
                    long total = r.Content.Headers.ContentLength ?? -1;
                    using (Stream s = await r.Content.ReadAsStreamAsync())
                    using (FileStream f = File.Create(tmp))
                    {
                        byte[] buf = new byte[81920]; long got = 0; int n;
                        while ((n = await s.ReadAsync(buf, 0, buf.Length)) > 0)
                        {
                            await f.WriteAsync(buf, 0, n); got += n;
                            if (total > 0) { Progress = (double)got / total; Raise(false); }
                        }
                    }
                }
                if (new FileInfo(tmp).Length < 1000000) throw new Exception("the download looks incomplete");
                await FetchNewUninstaller();
                Ready = true; readyFor = Latest;
            }
            catch (Exception ex)
            {
                Error = "The update could not be downloaded. " + (ex is UnauthorizedAccessException ? "Noctua can't write to its own folder." : ex is HttpRequestException || ex is TaskCanceledException ? "Check your internet connection and try again." : ex.Message);
                Log.Write("update download failed: " + ex.Message);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
            }
        }

        // an installed copy also keeps Uninstall.exe (a copy of the installer): when the installer has a newer version it comes down with the update
        static string UninstallerPath() { return Path.Combine(Path.GetDirectoryName(Environment.ProcessPath), "Uninstall.exe"); }

        static async Task FetchNewUninstaller()
        {
            string un = UninstallerPath(), unNew = un + ".new";
            try
            {
                try { if (File.Exists(unNew)) File.Delete(unNew); } catch (Exception) { }
                if (!Disk.Installed || !File.Exists(un)) return;
                using (HttpClient h = Http())
                {
                    h.Timeout = TimeSpan.FromSeconds(60);
                    Version latest;
                    string s = (await h.GetStringAsync(SetupUrl + "installer-version.txt")).Trim();
                    if (!Version.TryParse(s, out latest)) return;
                    Version have = null;
                    try { Version.TryParse(FileVersionInfo.GetVersionInfo(un).FileVersion, out have); } catch (Exception) { }
                    if (have != null && Norm(have) >= Norm(latest)) return;
                    byte[] data = await h.GetByteArrayAsync(SetupUrl + "NoctuaSetup.exe");
                    if (data.Length < 100000) return;
                    File.WriteAllBytes(unNew, data);
                }
            }
            catch (Exception ex) { Log.Write("installer copy not updated: " + ex.Message); try { if (File.Exists(unNew)) File.Delete(unNew); } catch (Exception) { } }
        }

        // swaps the files and starts the new copy. The caller closes this one afterwards.
        public static bool Apply(bool hidden, bool minimized = false)
        {
            string exe = Environment.ProcessPath;
            string nw = exe + ".new";
            string old = exe + "." + Process.GetCurrentProcess().Id + ".old";
            if (!Ready || !File.Exists(nw)) return false;
            bool moved = false;
            try
            {
                File.Move(exe, old);
                moved = true;
                File.Move(nw, exe);
                try
                {
                    string un = UninstallerPath(), unNew = un + ".new";
                    if (File.Exists(unNew)) { File.Copy(unNew, un, true); File.Delete(unNew); }   // the uninstaller becomes the newest installer
                }
                catch (Exception ex) { Log.Write("uninstaller not replaced: " + ex.Message); }
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.Arguments = "--updated --wait " + Process.GetCurrentProcess().Id + (hidden ? " --hidden" : (minimized ? " --min" : ""));
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                Error = "The update could not be installed: " + ex.Message;
                Log.Write("update apply failed: " + ex.Message);
                try { if (moved && !File.Exists(exe) && File.Exists(old)) File.Move(old, exe); } catch (Exception) { }
                Raise(true);
                return false;
            }
        }

        // leftovers from a finished update
        public static void Cleanup()
        {
            Task.Run(delegate
            {
                try
                {
                    System.Threading.Thread.Sleep(6000);
                    string exe = Environment.ProcessPath;
                    string dir = Path.GetDirectoryName(exe);
                    foreach (string f in Directory.GetFiles(dir, Path.GetFileName(exe) + ".*.old"))
                    {
                        try { File.Delete(f); } catch (Exception) { }
                    }
                }
                catch (Exception) { }
            });
        }

        // the list shown by "What's new": GitHub's if we have it, otherwise the one built into this version
        public static string ChangelogText()
        {
            string all = FullChangelog();
            if (CurrentBeta > 0 || (Available && LatestBeta > 0)) return all;
            System.Text.StringBuilder kept = new System.Text.StringBuilder();
            bool skip = false;
            foreach (string line in all.Replace("\r", "").Split('\n'))
            {
                if (line.Length > 1 && line[0] == 'v' && char.IsDigit(line[1])) skip = line.Contains("-beta");
                if (!skip) kept.Append(line).Append('\n');
            }
            return kept.ToString();
        }

        static string FullChangelog()
        {
            if (Changelog.Length > 0) return Changelog;
            try
            {
                using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("changelog.txt"))
                {
                    if (s != null) using (StreamReader r = new StreamReader(s)) return r.ReadToEnd();
                }
            }
            catch (Exception) { }
            return "No change list is available.";
        }

        // ---- is the person away? (no keyboard or mouse for this long, anywhere in Windows)
        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO p);

        public static double IdleSeconds()
        {
            try
            {
                LASTINPUTINFO i = new LASTINPUTINFO();
                i.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref i)) return 0;
                uint now = unchecked((uint)Environment.TickCount);
                return unchecked(now - i.dwTime) / 1000.0;
            }
            catch (Exception) { return 0; }
        }
    }
}
