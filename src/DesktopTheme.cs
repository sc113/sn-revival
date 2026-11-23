using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Windows.Forms;

namespace sweepnet
{
    internal enum FeedIcon { Settings, Restart, Refresh, Play, Pause, Sidebar, Age, Size }

    internal sealed class FeedOptionButton : CheckBox
    {
        private readonly FeedIcon icon;
        private bool hovered;

        internal FeedOptionButton(FeedIcon icon)
        {
            this.icon = icon;
            if (!SystemInformation.HighContrast)
            {
                FlatStyle = FlatStyle.Flat;
                UseVisualStyleBackColor = false;
                BackColor = DesktopTheme.Surface;
                FlatAppearance.BorderColor = DesktopTheme.Border;
                FlatAppearance.MouseOverBackColor = DesktopTheme.Hover;
                FlatAppearance.CheckedBackColor = DesktopTheme.Accent;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            bool active = Enabled && Checked && !SystemInformation.HighContrast;
            if (active)
            {
                Rectangle interior = Rectangle.Inflate(ClientRectangle, -1, -1);
                using var background = new SolidBrush(hovered ? DesktopTheme.AccentHover : DesktopTheme.Accent);
                e.Graphics.FillRectangle(background, interior);
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(interior, -2, -2), Color.White, background.Color);
            }
            DesktopTheme.DrawFeedIcon(e.Graphics, ClientRectangle, icon, active ? Color.White
                : !Enabled ? SystemColors.GrayText : SystemInformation.HighContrast ? SystemColors.ControlText : DesktopTheme.Accent);
        }
    }

    internal static class DesktopTheme
    {
        public static readonly Color Background = Color.FromArgb(242, 246, 251);
        public static readonly Color Surface = Color.White;
        public static readonly Color Text = Color.FromArgb(24, 35, 51);
        public static readonly Color Muted = Color.FromArgb(76, 92, 111);
        public static readonly Color Accent = Color.FromArgb(36, 91, 174);
        internal static readonly Color AccentHover = Color.FromArgb(31, 78, 151);
        public static readonly Color Border = Color.FromArgb(207, 218, 232);
        public static readonly Color Hover = Color.FromArgb(224, 236, 255);
        public static readonly Color Error = Color.FromArgb(168, 36, 53);

        internal static (Color Text, Color Background) SizeColors(int delta) => delta switch
        {
            > 0 => (Color.FromArgb(23, 96, 62), Color.FromArgb(222, 242, 232)),
            < 0 => (Color.FromArgb(143, 45, 67), Color.FromArgb(247, 227, 232)),
            _ => (Color.FromArgb(36, 81, 133), Color.FromArgb(225, 235, 249))
        };

        private static readonly Dictionary<string, string> Symbols = new()
        {
            ["toolStripButton6"] = "☰",
            ["back_article_button"] = "←",
            ["review_button"] = "✓",
            ["next_article_button"] = "→",
            ["cancel_button"] = "↶",
            ["reject_button"] = "×",
            ["open_page_button"] = "↗",
            ["pro_mode"] = "⧉",
            ["show_user_info_button"] = "👥",
            ["d_diff"] = "±",
            ["d_view"] = "▤",
            ["edit_page_button"] = "✎",
            ["button_show_stable_version_in_browser"] = "🛡",
            ["button_show_in_browser"] = "🌐",
            ["diff_button"] = "⇄",
            ["show_history_in_browser"] = "◷",
            ["edit_inside_wikipedia"] = "✍",
            ["p_back"] = "←",
            ["p_review"] = "✓",
            ["p_next"] = "→",
            ["p_gmc"] = "☷"
        };

        private static readonly Font SymbolFont = new("Segoe UI Symbol", 15f);
        private static readonly Font EmojiFont = new("Segoe UI Emoji", 14f);
        private const string SidebarButton = "toggle_feed_sidebar";

        internal static void DrawFeedIcon(Graphics graphics, Rectangle bounds, FeedIcon icon, Color color)
        {
            float size = System.Math.Min(bounds.Width, bounds.Height) * .66f;
            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(bounds.Left + (bounds.Width - size) / 2, bounds.Top + (bounds.Height - size) / 2);
            graphics.ScaleTransform(size / 16, size / 16);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(color, 1.25f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var brush = new SolidBrush(color);
            switch (icon)
            {
                case FeedIcon.Settings:
                    graphics.DrawLine(pen, 2.5f, 4, 13.5f, 4);
                    graphics.DrawLine(pen, 2.5f, 8, 13.5f, 8);
                    graphics.DrawLine(pen, 2.5f, 12, 13.5f, 12);
                    graphics.FillRectangle(brush, 5, 2, 2, 4);
                    graphics.FillRectangle(brush, 9, 6, 2, 4);
                    graphics.FillRectangle(brush, 5, 10, 2, 4);
                    break;
                case FeedIcon.Restart:
                    graphics.DrawLine(pen, 2.5f, 3, 2.5f, 13);
                    graphics.DrawLine(pen, 5.5f, 8, 13.5f, 8);
                    graphics.DrawLines(pen, new PointF[] { new(8.5f, 5), new(5.5f, 8), new(8.5f, 11) });
                    break;
                case FeedIcon.Refresh:
                    graphics.DrawArc(pen, 3, 3, 10, 10, 190, 140);
                    graphics.DrawArc(pen, 3, 3, 10, 10, 10, 140);
                    graphics.DrawLines(pen, new PointF[] { new(12.5f, 2.5f), new(12.5f, 5.5f), new(9.5f, 5.5f) });
                    graphics.DrawLines(pen, new PointF[] { new(3.5f, 13.5f), new(3.5f, 10.5f), new(6.5f, 10.5f) });
                    break;
                case FeedIcon.Play:
                    graphics.FillPolygon(brush, new PointF[] { new(3.75f, 2.5f), new(12.25f, 8), new(3.75f, 13.5f) });
                    break;
                case FeedIcon.Pause:
                    graphics.FillRectangle(brush, 5, 3, 2, 10);
                    graphics.FillRectangle(brush, 9, 3, 2, 10);
                    break;
                case FeedIcon.Sidebar:
                    graphics.DrawRectangle(pen, 2, 3, 12, 10);
                    graphics.DrawLine(pen, 9, 3, 9, 13);
                    break;
                case FeedIcon.Age:
                    graphics.DrawEllipse(pen, 2.5f, 2.5f, 11, 11);
                    graphics.DrawLines(pen, new PointF[] { new(8, 4.5f), new(8, 8), new(10.5f, 9) });
                    break;
                case FeedIcon.Size:
                    graphics.DrawLine(pen, 2.5f, 8, 7, 8);
                    graphics.DrawLine(pen, 4.75f, 5.75f, 4.75f, 10.25f);
                    graphics.DrawLine(pen, 9, 8, 13.5f, 8);
                    break;
            }
            graphics.Restore(state);
        }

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

        public static void Apply(Control root, ToolStrip reviewStrip = null)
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
                strip.Renderer = new GlyphRenderer(strip == reviewStrip) { RoundedEdges = false };
                foreach (ToolStripItem item in strip.Items)
                {
                    if (item is ToolStripButton && (Symbols.ContainsKey(item.Name) || item.Name == SidebarButton))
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
                Apply(child, reviewStrip);
        }

        private sealed class GlyphRenderer(bool isReviewStrip) : ToolStripProfessionalRenderer(new ToolColors())
        {
            private const TextFormatFlags GlyphFormat = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine;
            private readonly Dictionary<(string Symbol, int Dpi), Rectangle> glyphBounds = new();

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (!isReviewStrip)
                    base.OnRenderToolStripBorder(e);
            }

            private static Color ActionColor(string name) => name switch
            {
                "review_button" or "p_review" => Color.FromArgb(20, 112, 71),
                "reject_button" => Error,
                "cancel_button" => Color.FromArgb(151, 80, 19),
                "edit_page_button" => Color.FromArgb(106, 61, 156),
                "show_user_info_button" or "pro_mode" or "p_gmc" => Color.FromArgb(22, 111, 120),
                _ => Accent
            };

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if ((!Symbols.ContainsKey(e.Item.Name) && e.Item.Name != SidebarButton) || e.Item.IsOnOverflow)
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
                if (e.Item.Name == SidebarButton && !e.Item.IsOnOverflow)
                {
                    DrawFeedIcon(e.Graphics, new Rectangle(Point.Empty, e.Item.Size), FeedIcon.Sidebar,
                        IsActive(e.Item) ? Color.White : Accent);
                    return;
                }
                if (!Symbols.TryGetValue(e.Item.Name, out string symbol) || e.Item.IsOnOverflow)
                {
                    base.OnRenderItemText(e);
                    return;
                }
                if ((e.Item.Name == "review_button" || e.Item.Name == "p_review") &&
                    e.Item is ToolStripButton { Checked: true })
                    symbol = "−";
                Color color = IsActive(e.Item) ? Color.White : e.Item.Enabled ? ActionColor(e.Item.Name) : Muted;
                Font font = char.IsSurrogatePair(symbol, 0) ? EmojiFont : SymbolFont;
                var key = (symbol, e.ToolStrip.DeviceDpi);
                if (!glyphBounds.TryGetValue(key, out Rectangle ink))
                {
                    ink = MeasureGlyph(e.Graphics, symbol, font);
                    glyphBounds.Add(key, ink);
                }
                var origin = new Point((e.Item.Width - ink.Width) / 2 - ink.Left, (e.Item.Height - ink.Height) / 2 - ink.Top);
                TextRenderer.DrawText(e.Graphics, symbol, font, origin, color, GlyphFormat);
            }

            private static Rectangle MeasureGlyph(Graphics graphics, string symbol, Font font)
            {
                int size = Math.Max(40, (int)Math.Ceiling(font.SizeInPoints * graphics.DpiX / 72) * 3);
                using var bitmap = new Bitmap(size, size);
                bitmap.SetResolution(graphics.DpiX, graphics.DpiY);
                using (Graphics sample = Graphics.FromImage(bitmap))
                {
                    sample.Clear(Color.White);
                    TextRenderer.DrawText(sample, symbol, font, new Point(4, 4), Color.Black, GlyphFormat);
                }

                int left = size, right = -1, top = size, bottom = -1;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color pixel = bitmap.GetPixel(x, y);
                    if (pixel.R + pixel.G + pixel.B > 720)
                        continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
                return right >= left
                    ? Rectangle.FromLTRB(left - 4, top - 4, right - 3, bottom - 3)
                    : new Rectangle(Point.Empty, TextRenderer.MeasureText(graphics, symbol, font, Size.Empty, GlyphFormat));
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
