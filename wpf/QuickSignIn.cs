using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Creds = Windows.Security.Credentials;
using WinCrypto = Windows.Security.Cryptography;

namespace CampusMidnight
{
    // Quick sign-in with Windows Hello. The password (or the saved sign-in session) is encrypted with a key that only exists after
    // Windows Hello has signed a random value, so the file is useless without the person's PIN, face or finger. Windows keeps the
    // Hello key itself (in the TPM where the PC has one) and counts wrong PINs. The whole file is also tied to this Windows account.
    static class QuickSignIn
    {
        const string KeyName = "Noctua quick sign-in";

        public class Saved
        {
            public string Url { get; set; }
            public string User { get; set; }        // empty for Google/Microsoft sign-ins
            public string Name { get; set; }        // shown on the "Continue as" button
            public bool Cookie { get; set; }
            public string Method { get; set; }      // "hello" (default) or "password"
            public bool Stale { get; set; }         // the saved password was refused: replace it at the next normal sign-in
            public string Challenge { get; set; }
            public string Nonce { get; set; }
            public string Tag { get; set; }
            public string Data { get; set; }
        }

        static string FilePath() { return Disk.At("quick.bin"); }

        public static Saved Load()
        {
            try
            {
                if (!File.Exists(FilePath())) return null;
                string json = Vault.Unprotect(File.ReadAllText(FilePath()));
                Saved s = json == null ? null : JsonSerializer.Deserialize<Saved>(json);
                return s != null && !string.IsNullOrEmpty(s.Data) ? s : null;
            }
            catch (Exception) { return null; }
        }

        public static void Write(Saved s)
        {
            try
            {
                string enc = Vault.Protect(JsonSerializer.Serialize(s));
                if (enc.Length > 0) File.WriteAllText(FilePath(), enc);
            }
            catch (Exception ex) { Log.Write("quick sign-in not saved: " + ex.Message); }
        }

        public static async Task<bool> HelloReady()
        {
            try { return await Creds.KeyCredentialManager.IsSupportedAsync(); }
            catch (Exception) { return false; }
        }

        sealed class HelloKey { public byte[] Key; public bool Cancelled, Missing; }

        // asks for Windows Hello and turns a signature over the challenge into the encryption key
        static async Task<HelloKey> Hello(byte[] challenge, bool create)
        {
            HelloKey k = new HelloKey();
            try
            {
                BringPromptForward();
                Creds.KeyCredentialRetrievalResult r;
                if (create) r = await Creds.KeyCredentialManager.RequestCreateAsync(KeyName, Creds.KeyCredentialCreationOption.ReplaceExisting);
                else r = await Creds.KeyCredentialManager.OpenAsync(KeyName);
                if (r.Status != Creds.KeyCredentialStatus.Success)
                {
                    k.Cancelled = r.Status == Creds.KeyCredentialStatus.UserCanceled;
                    k.Missing = r.Status == Creds.KeyCredentialStatus.NotFound;
                    return k;
                }
                BringPromptForward();
                var signed = await r.Credential.RequestSignAsync(WinCrypto.CryptographicBuffer.CreateFromByteArray(challenge));
                if (signed.Status != Creds.KeyCredentialStatus.Success)
                {
                    k.Cancelled = signed.Status == Creds.KeyCredentialStatus.UserCanceled;
                    return k;
                }
                byte[] sig;
                WinCrypto.CryptographicBuffer.CopyToByteArray(signed.Result, out sig);
                k.Key = SHA256.HashData(sig);
            }
            catch (Exception ex) { Log.Error("Windows Hello", ex); }
            return k;
        }

        static byte[] PasswordKey(string password, byte[] salt)
        {
            return Rfc2898DeriveBytes.Pbkdf2(password, salt, 300000, HashAlgorithmName.SHA256, 32);
        }

        // saves the sign-in; false when the person cancelled. Uses Windows Hello, or the Windows password where Hello is not set up.
        public static async Task<bool> Save(string url, string user, string name, string secret, bool cookie)
        {
            try
            {
                if (string.IsNullOrEmpty(secret)) return false;
                byte[] challenge = RandomNumberGenerator.GetBytes(32), nonce = RandomNumberGenerator.GetBytes(12);
                byte[] key = null;
                string method = "hello";
                if (await HelloReady())
                {
                    HelloKey h = await Hello(challenge, true);
                    if (h.Cancelled) return false;
                    key = h.Key;
                }
                if (key == null)
                {
                    method = "password";
                    string pw = WinPassword.Ask("Confirm your Windows password to turn on quick sign-in.");
                    if (pw == null) return false;
                    key = PasswordKey(pw, challenge);
                }
                byte[] plain = Encoding.UTF8.GetBytes(secret), data = new byte[plain.Length], tag = new byte[16];
                using (AesGcm aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, data, tag);
                Array.Clear(key, 0, key.Length);
                Array.Clear(plain, 0, plain.Length);
                Saved s = new Saved
                {
                    Url = url, User = user ?? "", Name = name ?? "", Cookie = cookie, Method = method,
                    Challenge = Convert.ToBase64String(challenge), Nonce = Convert.ToBase64String(nonce),
                    Tag = Convert.ToBase64String(tag), Data = Convert.ToBase64String(data)
                };
                Write(s);
                return Load() != null;
            }
            catch (Exception ex) { Log.Error("quick sign-in setup", ex); return false; }
        }

        // the saved password or session, after Windows has confirmed who is there; null when cancelled or unreadable
        public static async Task<string> Open(Saved s)
        {
            try
            {
                byte[] key;
                if (s.Method == "password")
                {
                    string pw = WinPassword.Ask("Confirm your Windows password to sign in to Noctua.");
                    if (pw == null) return null;
                    key = PasswordKey(pw, Convert.FromBase64String(s.Challenge));
                }
                else key = (await Hello(Convert.FromBase64String(s.Challenge), false)).Key;
                if (key == null) return null;
                byte[] data = Convert.FromBase64String(s.Data), plain = new byte[data.Length];
                using (AesGcm aes = new AesGcm(key, 16)) aes.Decrypt(Convert.FromBase64String(s.Nonce), data, Convert.FromBase64String(s.Tag), plain);
                Array.Clear(key, 0, key.Length);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex) { Log.Error("quick sign-in", ex); return null; }
        }

        // asked before quick sign-in is turned off
        public static async Task<bool> Confirm()
        {
            Saved s = Load();
            if (s == null) return true;
            try
            {
                if (s.Method == "password") return WinPassword.Ask("Confirm your Windows password to turn off quick sign-in.") != null;
                HelloKey k = await Hello(Convert.FromBase64String(s.Challenge), false);
                if (k.Key != null) { Array.Clear(k.Key, 0, k.Key.Length); return true; }
                if (k.Missing) return true;                 // Windows Hello was reset: the saved sign-in is unusable anyway
                if (k.Cancelled) return false;
                return WinPassword.Ask("Confirm your Windows password to turn off quick sign-in.") != null;
            }
            catch (Exception ex) { Log.Error("quick sign-in", ex); return false; }
        }

        public static async Task Forget()
        {
            try { if (File.Exists(FilePath())) File.Delete(FilePath()); } catch (Exception) { }
            try { await Creds.KeyCredentialManager.DeleteAsync(KeyName); } catch (Exception) { }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        // Windows sometimes opens the Hello prompt behind a desktop app
        static async void BringPromptForward()
        {
            try
            {
                for (int i = 0; i < 10; i++)
                {
                    await Task.Delay(250);
                    IntPtr h = FindWindow("Credential Dialog Xaml Host", null);
                    if (h != IntPtr.Zero) { SetForegroundWindow(h); return; }
                }
            }
            catch (Exception) { }
        }
    }
}
