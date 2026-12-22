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
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string name);

        internal static readonly uint TaskbarButtonCreated = RegisterWindowMessage("TaskbarButtonCreated");
        private static readonly Icon SmallIcon = new(Icon, 16, 16);
        private static readonly Icon TaskbarIcon = new(Icon, 48, 48);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

        internal static void SetTaskbarIcon(nint window)
        {
            const uint wmSetIcon = 0x80;
            const int iconSmall = 0;
            const int iconBig = 1;
            SendMessage(window, wmSetIcon, iconSmall, SmallIcon.Handle);
            SendMessage(window, wmSetIcon, iconBig, TaskbarIcon.Handle);
        }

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
