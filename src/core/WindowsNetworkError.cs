using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;

namespace sweepnet
{
    internal static class WindowsNetworkError
    {
        private const int IgnoreInserts = 0x200;
        private const int FromModule = 0x800;
        private const int FromSystem = 0x1000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int FormatMessageW(int flags, IntPtr module, int code, int language,
            StringBuilder buffer, int size, IntPtr arguments);

        internal static string Timeout(TimeSpan duration, Exception error) =>
            $"{Message(12002, error)} ({duration:c})";

        internal static string Describe(HttpRequestException error)
        {
            // HttpClient uses managed error categories. WinHTTP supplies the corresponding Windows messages.
            return error.HttpRequestError switch
            {
                HttpRequestError.SecureConnectionError => $"TLS — {Message(12157, error)}",
                HttpRequestError.NameResolutionError => Message(12007, error),
                HttpRequestError.ConnectionError => Message(12029, error),
                HttpRequestError.ResponseEnded => Message(12030, error),
                HttpRequestError.InvalidResponse => Message(12152, error),
                _ => error.Message
            };
        }

        private static string Message(int code, Exception fallback)
        {
            if (!NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "winhttp.dll"), out var module))
                return fallback.Message;
            try
            {
                var buffer = new StringBuilder(1024);
                // Language ID zero uses Windows' own language fallback order.
                int length = FormatMessageW(FromModule | FromSystem | IgnoreInserts, module, code, 0,
                    buffer, buffer.Capacity, IntPtr.Zero);
                return length > 0 ? buffer.ToString().Trim() : fallback.Message;
            }
            finally
            {
                NativeLibrary.Free(module);
            }
        }
    }
}
