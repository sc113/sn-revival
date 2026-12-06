using System.Drawing;
using System.Runtime.InteropServices;

namespace sweepnet
{
    internal static class AppIdentity
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        internal static void RegisterTaskbarIdentity() =>
            SetCurrentProcessExplicitAppUserModelID("SweepNet.Desktop");

        public static readonly Icon Icon = LoadIcon();

        private static Icon LoadIcon()
        {
            using var stream = typeof(AppIdentity).Assembly.GetManifestResourceStream("sweepnet.SweepNet.ico");
            using var icon = new Icon(stream);
            return (Icon)icon.Clone();
        }

        public static readonly Bitmap Badge = MakeBadge();

        private static Bitmap MakeBadge()
        {
            using var icon = new Icon(Icon, 64, 64);
            return icon.ToBitmap();
        }
    }
}
