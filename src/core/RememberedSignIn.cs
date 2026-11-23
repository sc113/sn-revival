using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace sweepnet
{
    internal sealed record WikiCookie(string Name, string Value, string Path, DateTime Expires, bool HttpOnly);
    internal sealed record WikiSession(string Endpoint, WikiCookie[] Cookies);
    internal sealed record SavedSignIn(string Project, string User, WikiSession Session);

    internal static class RememberedSignIn
    {
        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sweep-Net", "sign-in.dat");

        internal static byte[] Protect(SavedSignIn signIn) =>
            ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(signIn), null, DataProtectionScope.CurrentUser);

        internal static SavedSignIn Unprotect(byte[] encrypted) =>
            JsonSerializer.Deserialize<SavedSignIn>(ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser));

        public static SavedSignIn Load()
        {
            try
            {
                return File.Exists(FilePath) ? Unprotect(File.ReadAllBytes(FilePath)) : null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
            {
                Logging.AddLog("Could not load the saved sign-in.");
                return null;
            }
        }

        public static void Save(SavedSignIn signIn)
        {
            if (signIn.Session.Cookies.Length == 0)
                return;

            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temporary, Protect(signIn));
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        public static void Forget() => File.Delete(FilePath);
    }
}
