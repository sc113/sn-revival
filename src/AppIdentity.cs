using System.Drawing;

namespace sweepnet
{
    internal static class AppIdentity
    {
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
