using System;
using System.Drawing;
using System.Windows.Forms;

namespace sweepnet
{
    internal static class SummaryShortcuts
    {
        private static readonly (string Label, string Text)[] Edit =
        [
            ("Wikilinks", "internal links"), ("Layout", "formatting"), ("Style", "style"),
            ("Spelling", "spelling"), ("Punctuation", "punctuation"), ("Grammar", "grammar"),
            ("Typos", "corrected typos"), ("Categories", "categories"),
            ("Sources", "sources"), ("Citation needed", "requested a source"), ("External links", "external links"),
            ("Additions", "additional information"), ("Clarification", "clarification"), ("Corrections", "corrected inaccuracies"),
            ("Update", "updated information")
        ];

        private static readonly (string Label, string Text)[] Undo =
        [
            ("Vandalism", "vandalism"), ("No source", "changes without sources"),
            ("Deletion", "unexplained removal of content"), ("Incorrect", "factually incorrect changes"),
            ("Advertising", "removed promotional material"), ("Spam", "removed spam"),
            ("Neutrality", "neutrality concerns"), ("Unconstructive", "unconstructive changes"),
            ("Duplicate", "duplicate content"), ("Broken markup", "the edit broke the markup"),
            ("Lost sources", "restored removed sources"), ("Talk page", "please discuss on the talk page")
        ];

        internal static Control Create(TextBox input, Form form, int horizontalPadding, bool undo = false)
        {
            var row = new ShortcutRow(form, horizontalPadding)
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 6, 0, 0), AccessibleName = "Quick summaries".T()
            };
            var hints = new ToolTip();
            var font = new Font(form.Font.FontFamily, Math.Max(7, form.Font.SizeInPoints - 1), form.Font.Style, GraphicsUnit.Point);
            row.Font = font;
            row.Disposed += (_, _) => { hints.Dispose(); font.Dispose(); };
            foreach (var (label, text) in undo ? Undo : Edit)
            {
                string summary = text.T();
                var button = new DialogButton
                {
                    Text = label.T(), AccessibleDescription = summary, UseMnemonic = false,
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    MaximumSize = new Size(4096, 25), Padding = new Padding(5, 0, 5, 0),
                    Margin = new Padding(0, 0, 4, 4)
                };
                DesktopTheme.StyleButton(button);
                hints.SetToolTip(button, summary);
                button.Click += (_, _) =>
                {
                    if (input.TextLength == 0)
                        input.Text = summary;
                    else
                        input.AppendText((char.IsWhiteSpace(input.Text[^1]) ? "" : ", ") + summary);
                    input.Focus();
                    input.SelectionStart = input.TextLength;
                };
                row.Controls.Add(button);
            }
            return row;
        }

        private sealed class ShortcutRow(Form form, int horizontalPadding) : FlowLayoutPanel
        {
            public override Size GetPreferredSize(Size proposedSize)
            {
                int width = Math.Max(1, form.ClientSize.Width - form.LogicalToDeviceUnits(horizontalPadding));
                Size size = base.GetPreferredSize(new Size(width, 0));
                return new Size(Math.Min(width, size.Width), size.Height);
            }
        }
    }
}
