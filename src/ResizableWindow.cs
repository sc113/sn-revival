using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace sweepnet
{
    public abstract class ResizableWindow : Form
    {
        private const int GripWidth = 6;

        protected ResizableWindow()
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            SizeGripStyle = SizeGripStyle.Show;
            UpdateResizePadding();
        }

        protected override void OnResize(EventArgs e)
        {
            UpdateResizePadding();
            base.OnResize(e);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            UpdateResizePadding();
        }

        private void UpdateResizePadding()
        {
            int edge = LogicalToDeviceUnits(GripWidth);
            var insets = WindowState == FormWindowState.Normal
                ? new Padding(edge, 0, edge, LogicalToDeviceUnits(16)) : Padding.Empty;
            if (Padding != insets)
                Padding = insets;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            const int nonClientHitTest = 0x0084;
            const int clientArea = 1, caption = 2, windowBorder = 18;
            if (m.Msg != nonClientHitTest || WindowState != FormWindowState.Normal)
                return;

            int edge = LogicalToDeviceUnits(GripWidth);
            long coordinates = m.LParam.ToInt64();
            var screen = new Point(unchecked((short)coordinates), unchecked((short)(coordinates >> 16)));
            switch (m.Result.ToInt32())
            {
                case clientArea:
                    Point cursor = PointToClient(screen);
                    if (ClientRectangle.Contains(cursor) && InsideResizeMargin(cursor, edge) is { } margin)
                        m.Result = (IntPtr)margin;
                    break;
                case caption:
                case windowBorder:
                    Rectangle frame = GetVisibleFrame(m.HWnd);
                    if (screen.Y >= frame.Top && screen.Y < frame.Top + edge)
                    {
                        int corner = LogicalToDeviceUnits(14);
                        m.Result = (IntPtr)(screen.X < frame.Left + corner ? ResizeHit.TopLeft
                            : screen.X >= frame.Right - corner ? ResizeHit.TopRight : ResizeHit.Top);
                    }
                    break;
            }
        }

        private ResizeHit? InsideResizeMargin(Point cursor, int edge)
        {
            bool left = cursor.X < edge;
            bool right = cursor.X >= ClientSize.Width - edge;
            if (cursor.Y >= ClientSize.Height - edge)
                return left ? ResizeHit.BottomLeft : right ? ResizeHit.BottomRight : ResizeHit.Bottom;
            return left ? ResizeHit.Left : right ? ResizeHit.Right : null;
        }

        private Rectangle GetVisibleFrame(IntPtr handle) =>
            DwmGetWindowAttribute(handle, 9, out NativeRect frame, Marshal.SizeOf<NativeRect>()) == 0
                ? Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom) : Bounds;

        private enum ResizeHit
        {
            Left = 10, Right = 11, Top = 12, TopLeft = 13, TopRight = 14,
            Bottom = 15, BottomLeft = 16, BottomRight = 17
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect value, int size);
    }
}
