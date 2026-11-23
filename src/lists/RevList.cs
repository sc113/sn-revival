using System;
using System.ComponentModel;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace sweepnet
{
    internal record RevisionRow(RevisionNode First, RevisionNode Last, int Count)
    {
        public override string ToString()
        {
            string author = Last.revision.user;
            if (string.IsNullOrWhiteSpace(author))
                author = "Hidden author".T();
            return Count == 1 ? author : string.Format("{0} · {1} edits".T(), author, Count);
        }

        public string Date => Tools.ConvertTimestampToDate(Last.revision.timestamp);
    }

    public class MyRevBox : ThemedListBox
    {
        private long earlierId = -1;
        private long laterId = -1;

        internal void Highlight(long earlier, long later)
        {
            earlierId = earlier;
            laterId = later;
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not RevisionRow row)
                return;

            bool earlier = row.Last.revision.revid == earlierId;
            bool later = row.Last.revision.revid == laterId;
            bool highContrast = SystemInformation.HighContrast;
            Color background = highContrast ? (earlier || later ? SystemColors.Highlight : SystemColors.Window)
                : later ? DesktopTheme.AccentFill : earlier ? DesktopTheme.Hover : DesktopTheme.Surface;
            Color text = highContrast ? (earlier || later ? SystemColors.HighlightText : SystemColors.WindowText)
                : later ? Color.White : DesktopTheme.Text;
            Color detail = highContrast || later ? text : DesktopTheme.Muted;

            using var fill = new SolidBrush(background);
            e.Graphics.FillRectangle(fill, e.Bounds);
            Rectangle rowBounds = Rectangle.Inflate(e.Bounds, -LogicalToDeviceUnits(8), 0);
            int textHeight = e.Bounds.Height / 2;
            var top = new Rectangle(rowBounds.X, rowBounds.Y + 2, rowBounds.Width, textHeight - 2);
            var bottom = new Rectangle(rowBounds.X, rowBounds.Y + textHeight, rowBounds.Width, textHeight - 2);
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            string marker = earlier ? (later ? "Selected revision" : "Before") : later ? "After" : "";
            if (marker.Length != 0)
            {
                string label = marker.T();
                int width = TextRenderer.MeasureText(e.Graphics, label, Font).Width;
                TextRenderer.DrawText(e.Graphics, label, Font,
                    new Rectangle(bottom.Right - width, bottom.Y, width, bottom.Height), detail, flags);
                bottom.Width = Math.Max(0, bottom.Width - width - 4);
            }
            TextRenderer.DrawText(e.Graphics, row.ToString(), Font, top, text, flags);
            TextRenderer.DrawText(e.Graphics, row.Date, Font, bottom, detail, flags);
            e.DrawFocusRectangle();
        }
    }

    internal sealed class RevList
    {
        private readonly MyRevBox control;
        private readonly ToolTip tooltip;
        private int hoveredIndex = -1;

        internal event Action<RevisionRow, bool> Picked;
        internal event Action<RevisionRow, Point> ContextRequested;

        public RevList(MyRevBox control, IContainer components)
        {
            this.control = control;
            tooltip = new ToolTip(components);
            tooltip.Popup += (_, e) =>
            {
                e.Cancel = hoveredIndex == ListBox.NoMatches || !control.Visible ||
                    RowIndexAt(control.PointToClient(Control.MousePosition)) != hoveredIndex;
            };
            control.MouseUp += (_, e) =>
            {
                int index = control.IndexFromPoint(e.Location);
                if (index == ListBox.NoMatches)
                    return;

                var row = (RevisionRow)control.Items[index];
                if (e.Button == MouseButtons.Left)
                    Picked?.Invoke(row, (Control.ModifierKeys & Keys.Control) != 0);
                else if (e.Button == MouseButtons.Right)
                    ContextRequested?.Invoke(row, e.Location);
            };
            control.KeyUp += (_, e) =>
            {
                if (control.SelectedItem is not RevisionRow row)
                    return;
                if (e.KeyCode == Keys.Apps || (e.Shift && e.KeyCode == Keys.F10))
                {
                    var rect = control.GetItemRectangle(control.SelectedIndex);
                    ContextRequested?.Invoke(row, new Point(rect.Left, rect.Bottom));
                }
                else if (e.KeyCode is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Enter)
                    Picked?.Invoke(row, e.Control);
            };
            control.MouseMove += (_, e) =>
            {
                int index = RowIndexAt(e.Location);
                if (index == hoveredIndex)
                    return;
                ClearHover();
                if (index == ListBox.NoMatches)
                    return;
                hoveredIndex = index;
                var row = (RevisionRow)control.Items[index];
                var revision = row.Last.revision;
                string status = (revision.flagged ? "Reviewed" : "Not reviewed").T();
                tooltip.SetToolTip(control, row + "\n" + row.Date + " · " + status +
                    (string.IsNullOrWhiteSpace(revision.comm) ? "" : "\n" + revision.comm));
            };
            control.MouseLeave += (_, _) => ClearHover();
        }

        private int RowIndexAt(Point point)
        {
            int index = control.IndexFromPoint(point);
            return index != ListBox.NoMatches && control.GetItemRectangle(index).Contains(point)
                ? index : ListBox.NoMatches;
        }

        private void ClearHover()
        {
            if (hoveredIndex == ListBox.NoMatches)
                return;
            hoveredIndex = ListBox.NoMatches;
            tooltip.Hide(control);
            tooltip.SetToolTip(control, null);
        }

        internal void ShowHistory(TRevisionSet history, bool groupAuthors, RevisionNode earlier, RevisionNode later)
        {
            ClearHover();
            control.BeginUpdate();
            try
            {
                control.Items.Clear();
                foreach (var group in history.root.children.AsEnumerable().Reverse())
                {
                    // Keep both ends of the displayed comparison visible.
                    bool hasInnerSelection = group.children.Any(node => node != group.last && (node == earlier || node == later));
                    if (groupAuthors && group.count > 1 && !hasInnerSelection)
                        control.Items.Add(new RevisionRow(group.children[0], group.last, group.count));
                    else
                    {
                        foreach (var node in group.children.AsEnumerable().Reverse())
                            control.Items.Add(new RevisionRow(node, node, 1));
                    }
                }
            }
            finally
            {
                control.EndUpdate();
            }
        }

        internal void Highlight(RevisionNode focus, RevisionNode earlier, RevisionNode later)
        {
            control.Highlight(earlier?.revision.revid ?? -1, later?.revision.revid ?? -1);
            int index = 0;
            foreach (RevisionRow row in control.Items)
            {
                if (row.Last == focus)
                {
                    control.SelectedIndex = index;
                    break;
                }
                index++;
            }
        }

        internal void Clear()
        {
            ClearHover();
            control.Items.Clear();
        }

        internal RevisionRow Adjacent(RevisionNode focus, bool newer)
        {
            int index = 0;
            foreach (RevisionRow row in control.Items)
            {
                if (row.Last == focus)
                {
                    int adjacent = index + (newer ? -1 : 1);
                    return adjacent >= 0 && adjacent < control.Items.Count ? (RevisionRow)control.Items[adjacent] : null;
                }
                index++;
            }
            return null;
        }
    }
}

