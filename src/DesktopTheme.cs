using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

namespace sweepnet
{
    internal static class DesktopTheme
    {
        public static readonly Color Background = Color.FromArgb(242, 246, 251);
        public static readonly Color Surface = Color.White;
        public static readonly Color Text = Color.FromArgb(24, 35, 51);
        public static readonly Color Muted = Color.FromArgb(76, 92, 111);
        public static readonly Color Accent = Color.FromArgb(36, 91, 174);
        public static readonly Color Border = Color.FromArgb(207, 218, 232);
        public static readonly Color Hover = Color.FromArgb(224, 236, 255);
        public static readonly Color Error = Color.FromArgb(168, 36, 53);

        private static readonly Dictionary<string, string> Symbols = new()
        {
            ["toolStripButton6"] = "☰",
            ["back_article_button"] = "←",
            ["review_button"] = "✓",
            ["next_article_button"] = "→",
            ["cancel_button"] = "↶",
            ["reject_button"] = "×",
            ["existence_button"] = "🔎",
            ["show_user_info_button"] = "👥",
            ["d_diff"] = "±",
            ["d_view"] = "▤",
            ["edit_page_button"] = "✎",
            ["button_show_stable_version_in_browser"] = "🛡",
            ["button_show_in_browser"] = "🌐",
            ["diff_button"] = "⇄",
            ["show_history_in_browser"] = "◷",
            ["edit_inside_wikipedia"] = "✎",
            ["restart_stream_button"] = "↻",
            ["p_back"] = "←",
            ["p_review"] = "✓",
            ["p_next"] = "→",
            ["p_gmc"] = "☷"
        };

        private static readonly Font SymbolFont = new("Segoe UI Symbol", 15f);
        private static readonly Font EmojiFont = new("Segoe UI Emoji", 14f);

        public static void StyleButton(Button button, bool primary = false)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(25, 73, 146) : Hover;
            button.ForeColor = primary ? Color.White : Text;
            button.BackColor = primary ? Accent : Surface;
            button.UseVisualStyleBackColor = false;
        }

        public static void Apply(Control root)
        {
            if (SystemInformation.HighContrast)
                return;
            root.ForeColor = Text;
            if (root is Form)
                root.BackColor = Background;
            if (root is Button button)
                StyleButton(button);
            if (root is ToolStrip strip)
            {
                strip.Renderer = new GlyphRenderer() { RoundedEdges = false };
                foreach (ToolStripItem item in strip.Items)
                {
                    if (item is ToolStripButton && Symbols.ContainsKey(item.Name))
                    {
                        item.DisplayStyle = ToolStripItemDisplayStyle.Text;
                        item.AutoSize = false;
                        item.Size = new Size(root.LogicalToDeviceUnits(41), root.LogicalToDeviceUnits(36));
                        item.Margin = new Padding(1, 3, 1, 3);
                    }
                }
                strip.BackColor = Surface;
                strip.ForeColor = Text;
            }
            if (root is Panel or SplitContainer)
                root.BackColor = Background;
            if (root is TextBoxBase or ListBox or ListView or TreeView)
                root.BackColor = Surface;
            foreach (Control child in root.Controls)
                Apply(child);
        }

        private sealed class GlyphRenderer() : ToolStripProfessionalRenderer(new ToolColors())
        {
            private static Color ActionColor(string name) => name switch
            {
                "review_button" or "p_review" => Color.FromArgb(20, 112, 71),
                "reject_button" => Error,
                "cancel_button" => Color.FromArgb(151, 80, 19),
                "edit_page_button" or "edit_inside_wikipedia" => Color.FromArgb(106, 61, 156),
                "existence_button" or "show_user_info_button" or "p_gmc" => Color.FromArgb(22, 111, 120),
                _ => Accent
            };

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if ((!Symbols.ContainsKey(e.Item.Name) && e.Item.Name != "pro_mode") || e.Item.IsOnOverflow)
                {
                    base.OnRenderButtonBackground(e);
                    return;
                }

                var bounds = Rectangle.Inflate(new Rectangle(Point.Empty, e.Item.Size), -1, -1);
                Color color = e.Item.Enabled ? ActionColor(e.Item.Name) : Muted;
                bool active = IsActive(e.Item);
                bool highlighted = e.Item.Enabled && (e.Item.Selected || e.Item.Pressed);
                int tint = !e.Item.Enabled ? 10 : highlighted ? 42 : 23;
                using var brush = new SolidBrush(active ? color : Color.FromArgb(tint, color));
                e.Graphics.FillRectangle(brush, bounds);
                if (highlighted)
                {
                    using var outline = new Pen(Color.FromArgb(90, color));
                    e.Graphics.DrawRectangle(outline, bounds);
                }
            }

            private static bool IsActive(ToolStripItem item) => item is ToolStripButton { Checked: true, Enabled: true };

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (!Symbols.TryGetValue(e.Item.Name, out string symbol) || e.Item.IsOnOverflow)
                {
                    if (e.Item.Name == "pro_mode" && IsActive(e.Item) && !e.Item.IsOnOverflow)
                        e.TextColor = Color.White;
                    base.OnRenderItemText(e);
                    return;
                }
                if ((e.Item.Name == "review_button" || e.Item.Name == "p_review") &&
                    e.Item is ToolStripButton { Checked: true })
                    symbol = "−";
                Color color = IsActive(e.Item) ? Color.White : e.Item.Enabled ? ActionColor(e.Item.Name) : Muted;
                TextRenderer.DrawText(e.Graphics, symbol, char.IsSurrogatePair(symbol, 0) ? EmojiFont : SymbolFont,
                    new Rectangle(Point.Empty, e.Item.Size), color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private sealed class ToolColors : ProfessionalColorTable
        {
            public override Color ToolStripGradientBegin => Surface;
            public override Color ToolStripGradientMiddle => Surface;
            public override Color ToolStripGradientEnd => Surface;
            public override Color MenuStripGradientBegin => Surface;
            public override Color MenuStripGradientEnd => Surface;
            public override Color StatusStripGradientBegin => Background;
            public override Color StatusStripGradientEnd => Background;
            public override Color ButtonSelectedHighlight => Hover;
            public override Color ButtonSelectedGradientBegin => Hover;
            public override Color ButtonSelectedGradientMiddle => Hover;
            public override Color ButtonSelectedGradientEnd => Hover;
            public override Color ButtonSelectedBorder => Border;
            public override Color MenuItemSelected => Hover;
            public override Color MenuItemBorder => Border;
            public override Color ToolStripBorder => Border;
            public override Color SeparatorDark => Border;
        }
    }
}
