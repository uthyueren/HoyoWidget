using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using HoyoWidget.HoyoLab;

namespace HoyoWidget.Core
{
    /// <summary>Stores the HoYoLAB cookie string encrypted with Windows DPAPI (current user only).</summary>
    public static class CredentialStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HoyoWidget.v1.account");

        public static string? Load()
        {
            try
            {
                if (!File.Exists(AppPaths.AccountFile)) return null;
                var bytes = ProtectedData.Unprotect(File.ReadAllBytes(AppPaths.AccountFile), Entropy, DataProtectionScope.CurrentUser);
                var stored = Encoding.UTF8.GetString(bytes);
                var cookie = HoyoLabClient.Minimize(stored);
                // Older versions also kept account-level tokens: rewrite the file without them.
                if (cookie != stored) Save(cookie);
                return string.IsNullOrWhiteSpace(cookie) ? null : cookie;
            }
            catch (Exception)
            {
                return null; // unreadable (other user / machine) = logged out
            }
        }

        public static void Save(string cookie)
        {
            var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(HoyoLabClient.Minimize(cookie)), Entropy, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(AppPaths.AccountFile, bytes);
        }

        public static void Clear()
        {
            try
            {
                if (File.Exists(AppPaths.AccountFile)) File.Delete(AppPaths.AccountFile);
            }
            catch (Exception)
            {
                // ignore
            }
        }
    }
}
