using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace sweepnet
{
    internal sealed class EditorLineNumbers : Control
    {
        private const uint GetFirstVisibleLine = 0x00ce;
        private const uint PositionFromCharacter = 0x00d6;

        private readonly RichTextBox editor;
        private readonly List<int> lineStarts = [0];

        internal EditorLineNumbers(RichTextBox editor)
        {
            this.editor = editor;
            Dock = DockStyle.Left;
            Font = editor.Font;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            editor.TextChanged += (_, _) => IndexLines();
            editor.VScroll += (_, _) => Invalidate();
            editor.SelectionChanged += (_, _) => Invalidate();
            editor.SizeChanged += (_, _) => Invalidate();
            editor.FontChanged += (_, _) => { Font = editor.Font; FitWidth(); };
            IndexLines();
        }

        internal int StartOfLine(int number) => number > 0 && number <= lineStarts.Count ? lineStarts[number - 1] : -1;

        private void IndexLines()
        {
            string text = editor.Text;
            lineStarts.Clear();
            lineStarts.Add(0);
            for (int index = text.IndexOf('\n'); index >= 0; index = text.IndexOf('\n', index + 1))
                lineStarts.Add(index + 1);
            FitWidth();
        }

        private void FitWidth()
        {
            string digits = lineStarts.Count.ToString(CultureInfo.InvariantCulture);
            int textWidth = TextRenderer.MeasureText(new string('0', digits.Length), Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            Width = Math.Max(LogicalToDeviceUnits(32), textWidth + LogicalToDeviceUnits(16));
            Invalidate();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            FitWidth();
        }

        internal IEnumerable<(int Number, int Y)> VisibleLines()
        {
            if (!editor.IsHandleCreated)
                yield break;

            int displayLine = (int)SendMessage(editor.Handle, GetFirstVisibleLine, 0, 0);
            int firstCharacter = Math.Max(0, editor.GetFirstCharIndexFromLine(displayLine));
            int first = lineStarts.BinarySearch(firstCharacter);
            if (first < 0)
                first = ~first;
            for (int line = first; line < lineStarts.Count; line++)
            {
                Point position = Point.Empty;
                SendMessage(editor.Handle, PositionFromCharacter, ref position, lineStarts[line]);
                if (position.Y >= editor.ClientSize.Height)
                    yield break;
                yield return (line + 1, position.Y);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            bool contrast = SystemInformation.HighContrast;
            Color foreground = contrast ? SystemColors.WindowText : DesktopTheme.Muted;
            using var divider = new Pen(contrast ? SystemColors.WindowText : DesktopTheme.Border);
            int right = Width - LogicalToDeviceUnits(8);
            e.Graphics.DrawLine(divider, right, 0, right, Height);
            int numberWidth = right - LogicalToDeviceUnits(7);
            foreach ((int number, int y) in VisibleLines())
                TextRenderer.DrawText(e.Graphics, number.ToString(CultureInfo.InvariantCulture), Font,
                    new Rectangle(0, y, numberWidth, Font.Height), foreground,
                    TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern nint SendMessage(nint window, uint message, ref Point wParam, nint lParam);
    }
}
