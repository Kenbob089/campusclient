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

        public static async Task<bool> Supported()
        {
            try { return await Creds.KeyCredentialManager.IsSupportedAsync(); }
            catch (Exception) { return false; }
        }

        // asks for Windows Hello and turns a signature over the challenge into the encryption key; null when cancelled or not possible
        static async Task<byte[]> Key(byte[] challenge, bool create)
        {
            BringPromptForward();
            Creds.KeyCredentialRetrievalResult r = null;
            if (!create) r = await Creds.KeyCredentialManager.OpenAsync(KeyName);
            if (create) r = await Creds.KeyCredentialManager.RequestCreateAsync(KeyName, Creds.KeyCredentialCreationOption.ReplaceExisting);
            if (r.Status != Creds.KeyCredentialStatus.Success) return null;
            BringPromptForward();
            var signed = await r.Credential.RequestSignAsync(WinCrypto.CryptographicBuffer.CreateFromByteArray(challenge));
            if (signed.Status != Creds.KeyCredentialStatus.Success) return null;
            byte[] sig;
            WinCrypto.CryptographicBuffer.CopyToByteArray(signed.Result, out sig);
            return SHA256.HashData(sig);
        }

        // saves the sign-in; false when Windows Hello was cancelled or is not available
        public static async Task<bool> Save(string url, string user, string name, string secret, bool cookie)
        {
            try
            {
                if (string.IsNullOrEmpty(secret)) return false;
                byte[] challenge = RandomNumberGenerator.GetBytes(32), nonce = RandomNumberGenerator.GetBytes(12);
                byte[] key = await Key(challenge, true);
                if (key == null) return false;
                byte[] plain = Encoding.UTF8.GetBytes(secret), data = new byte[plain.Length], tag = new byte[16];
                using (AesGcm aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, data, tag);
                Array.Clear(key, 0, key.Length);
                Array.Clear(plain, 0, plain.Length);
                Saved s = new Saved
                {
                    Url = url, User = user ?? "", Name = name ?? "", Cookie = cookie,
                    Challenge = Convert.ToBase64String(challenge), Nonce = Convert.ToBase64String(nonce),
                    Tag = Convert.ToBase64String(tag), Data = Convert.ToBase64String(data)
                };
                Write(s);
                return Load() != null;
            }
            catch (Exception ex) { Log.Error("quick sign-in setup", ex); return false; }
        }

        // the saved password or session, after Windows Hello; null when cancelled or unreadable
        public static async Task<string> Open(Saved s)
        {
            try
            {
                byte[] key = await Key(Convert.FromBase64String(s.Challenge), false);
                if (key == null) return null;
                byte[] data = Convert.FromBase64String(s.Data), plain = new byte[data.Length];
                using (AesGcm aes = new AesGcm(key, 16)) aes.Decrypt(Convert.FromBase64String(s.Nonce), data, Convert.FromBase64String(s.Tag), plain);
                Array.Clear(key, 0, key.Length);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex) { Log.Error("quick sign-in", ex); return null; }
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
