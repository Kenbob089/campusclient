using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace CampusMidnight
{
    // The standard Windows Security box, for computers where Windows Hello is not set up: it asks for the password of the person
    // signed in to Windows and checks it with Windows. Noctua keeps nothing of it except the key made from it for a moment.
    static class WinPassword
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDUI_INFO
        {
            public int cbSize;
            public IntPtr hwndParent;
            public string pszMessageText;
            public string pszCaptionText;
            public IntPtr hbmBanner;
        }

        [DllImport("credui.dll", CharSet = CharSet.Unicode)]
        static extern int CredUIPromptForWindowsCredentials(ref CREDUI_INFO info, int authError, ref uint authPackage, IntPtr inBuffer, uint inSize,
            out IntPtr outBuffer, out uint outSize, [MarshalAs(UnmanagedType.Bool)] ref bool save, int flags);

        [DllImport("credui.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredUnPackAuthenticationBuffer(int flags, IntPtr buffer, uint size, StringBuilder user, ref int userMax,
            StringBuilder domain, ref int domainMax, StringBuilder password, ref int passwordMax);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool LogonUser(string user, string domain, string password, int type, int provider, out IntPtr token);

        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);

        const int CurrentUserOnly = 0x200, Cancelled = 1223, WrongPassword = 1326, BlankNotAllowed = 1327;

        // the verified Windows password, or null when the box was closed
        public static string Ask(string message)
        {
            int error = 0;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                CREDUI_INFO info = new CREDUI_INFO();
                info.cbSize = Marshal.SizeOf<CREDUI_INFO>();
                Window w = Application.Current != null ? Application.Current.MainWindow : null;
                if (w != null) info.hwndParent = new WindowInteropHelper(w).Handle;
                info.pszCaptionText = "Noctua";
                info.pszMessageText = message;
                uint package = 0, size;
                IntPtr buffer;
                bool save = false;
                if (CredUIPromptForWindowsCredentials(ref info, error, ref package, IntPtr.Zero, 0, out buffer, out size, ref save, CurrentUserOnly) != 0) return null;
                try
                {
                    StringBuilder user = new StringBuilder(513), domain = new StringBuilder(513), pass = new StringBuilder(513);
                    int ul = user.Capacity, dl = domain.Capacity, pl = pass.Capacity;
                    if (!CredUnPackAuthenticationBuffer(1, buffer, size, user, ref ul, domain, ref dl, pass, ref pl)) return null;
                    string name = user.ToString(), dom = domain.ToString(), pw = pass.ToString();
                    int slash = name.IndexOf('\\');
                    if (slash >= 0) { dom = name.Substring(0, slash); name = name.Substring(slash + 1); }
                    if (Check(name, dom.Length > 0 ? dom : ".", pw)) return pw;
                    error = WrongPassword;
                }
                finally { CoTaskMemFree(buffer); }
            }
            return null;
        }

        static bool Check(string user, string domain, string password)
        {
            IntPtr token;
            if (!LogonUser(user, domain, password, 3, 0, out token))
                return password.Length == 0 && Marshal.GetLastWin32Error() == BlankNotAllowed;   // an account without a password
            try
            {
                using (WindowsIdentity them = new WindowsIdentity(token))
                using (WindowsIdentity me = WindowsIdentity.GetCurrent())
                    return them.User != null && them.User.Equals(me.User);
            }
            finally { CloseHandle(token); }
        }
    }
}
