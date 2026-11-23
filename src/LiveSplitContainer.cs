using System;
using System.Windows.Forms;

namespace sweepnet
{
    internal sealed class LiveSplitContainer : SplitContainer
    {
        private int? pressOffset;
        private int initialDistance;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Enabled && e.Button == MouseButtons.Left && !IsSplitterFixed && !Panel1Collapsed &&
                !Panel2Collapsed && SplitterRectangle.Contains(e.Location))
            {
                initialDistance = SplitterDistance;
                pressOffset = PointerDistance(e) - initialDistance;
                Select();
                Capture = true;
                return;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (pressOffset is int offset)
            {
                int maximum = (Orientation == Orientation.Vertical ? ClientSize.Width : ClientSize.Height)
                    - SplitterWidth - Panel2MinSize;
                if (maximum >= Panel1MinSize)
                    SplitterDistance = Math.Clamp(PointerDistance(e) - offset, Panel1MinSize, maximum);
                return;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && pressOffset != null)
                Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
                pressOffset = null;
            base.OnMouseCaptureChanged(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && pressOffset != null)
            {
                SplitterDistance = initialDistance;
                Capture = false;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private int PointerDistance(MouseEventArgs e) => Orientation == Orientation.Horizontal ? e.Y
            : RightToLeft == RightToLeft.Yes ? ClientSize.Width - e.X : e.X;
    }
}
