using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
                UpdateTheme();
            }
        }

        internal void UpdateTheme()
        {
            BackColor = DesktopTheme.Surface;
            FlatAppearance.BorderColor = DesktopTheme.Border;
            FlatAppearance.MouseOverBackColor = DesktopTheme.Hover;
            FlatAppearance.CheckedBackColor = DesktopTheme.AccentFill;
            Invalidate();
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
                using var background = new SolidBrush(hovered ? DesktopTheme.AccentHover : DesktopTheme.AccentFill);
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
        internal static bool IsDark { get; set; }
        public static Color Background => Tone(0xf2f6fb, 0x151c27);
        public static Color Surface => Tone(0xffffff, 0x1b2432);
        public static Color Text => Tone(0x182333, 0xe6edf7);
        public static Color Muted => Tone(0x4c5c6f, 0xb3c0d2);
        public static Color Accent => Tone(0x245bae, 0xa4c9ff);
        internal static Color AccentFill => Tone(0x245bae, 0x315a92);
        internal static Color AccentHover => Tone(0x1f4e97, 0x274e82);
        public static Color Border => Tone(0xcfdae8, 0x425168);
        public static Color Hover => Tone(0xe0ecff, 0x303f57);
        public static Color Error => Tone(0xa82435, 0xffa7b4);
        internal static Color Success => Tone(0x147047, 0x97dbb7);
        internal static Color Warning => Tone(0x975013, 0xf4c080);

        private static Color Tone(int light, int dark) => Color.FromArgb(unchecked((int)0xff000000) | (IsDark ? dark : light));

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal static void ApplyTitleBar(Form form)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || SystemInformation.HighContrast)
                return;
            int caption = IsDark ? ColorTranslator.ToWin32(Surface) : -1;
            int text = IsDark ? ColorTranslator.ToWin32(Text) : -1;
            DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
            DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));
        }

        internal static void ThemeTitleBar(Form form) => form.HandleCreated += (_, _) => ApplyTitleBar(form);

        internal static (Color Text, Color Background) SizeColors(int delta) => delta switch
        {
            > 0 => (Tone(0x17603e, 0x9be3bd), Tone(0xdef2e8, 0x253e36)),
            < 0 => (Tone(0x8f2d43, 0xffb2c0), Tone(0xf7e3e8, 0x462c3a)),
            _ => (Tone(0x245185, 0xbad5f8), Tone(0xe1ebf9, 0x2b3d56))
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
        internal const string ThemeButton = "toggle_theme";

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
            button.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Hover;
            button.ForeColor = primary ? Color.White : Text;
            button.BackColor = primary ? AccentFill : Surface;
            button.UseVisualStyleBackColor = false;
        }

        public static void Apply(Control root, ToolStrip reviewStrip = null, bool recolor = false)
        {
            if (SystemInformation.HighContrast)
                return;
            root.ForeColor = Text;
            if (root is Form form)
            {
                root.BackColor = Background;
                if (!recolor)
                    ThemeTitleBar(form);
                else
                    ApplyTitleBar(form);
            }
            if (root is Button button)
                StyleButton(button);
            if (root is ToolStrip strip)
            {
                strip.Renderer = new GlyphRenderer(strip == reviewStrip) { RoundedEdges = false };
                foreach (ToolStripItem item in strip.Items)
                {
                    if (item is ToolStripLabel)
                        item.ForeColor = Muted;
                    if (!recolor && item is ToolStripButton && HasGlyph(item.Name))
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
            if (root is TextBoxBase or ComboBox or ListBox or ListView or TreeView or TabPage)
                root.BackColor = Surface;
            if (root is FeedOptionButton option)
                option.UpdateTheme();
            if (root is LinkLabel link)
                link.LinkColor = Accent;
            if (root is DataGridView grid && IsDark)
            {
                grid.EnableHeadersVisualStyles = false;
                grid.BackgroundColor = Surface;
                grid.GridColor = Border;
                grid.DefaultCellStyle.BackColor = Surface;
                grid.DefaultCellStyle.ForeColor = Text;
                grid.DefaultCellStyle.SelectionBackColor = Hover;
                grid.DefaultCellStyle.SelectionForeColor = Text;
                grid.ColumnHeadersDefaultCellStyle.BackColor = grid.RowHeadersDefaultCellStyle.BackColor = Background;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = grid.RowHeadersDefaultCellStyle.ForeColor = Text;
            }
            foreach (Control child in root.Controls)
                Apply(child, reviewStrip, recolor);
            if (recolor)
                root.Invalidate();
        }

        private static bool HasGlyph(string name) => Symbols.ContainsKey(name) || name is SidebarButton or ThemeButton;

        private sealed class GlyphRenderer(bool isReviewStrip) : ToolStripProfessionalRenderer(new ToolColors())
        {
            private const TextFormatFlags GlyphFormat = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine;
            private readonly Dictionary<(string Symbol, int Dpi), Rectangle> glyphBounds = new();

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (!isReviewStrip)
                {
                    base.OnRenderToolStripBorder(e);
                    return;
                }

                Rectangle frame = Rectangle.Inflate(e.ToolStrip.ClientRectangle, -1, -1);
                if (frame.Width <= 2 || frame.Height <= 2)
                    return;
                int radius = Math.Min(e.ToolStrip.LogicalToDeviceUnits(6), Math.Min(frame.Width, frame.Height) / 2);
                using var line = new Pen(Border);
                GraphicsState state = e.Graphics.Save();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawRoundedRectangle(line, frame, new Size(radius, radius));
                e.Graphics.Restore(state);
            }

            private static Color ActionColor(string name) => name switch
            {
                "review_button" or "p_review" => Success,
                "reject_button" => Error,
                "cancel_button" => Warning,
                "edit_page_button" => Tone(0x6a3d9c, 0xd3adff),
                "show_user_info_button" or "pro_mode" or "p_gmc" => Tone(0x166f78, 0x8dd6dd),
                _ => Accent
            };

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if (!HasGlyph(e.Item.Name) || e.Item.IsOnOverflow)
                {
                    base.OnRenderButtonBackground(e);
                    return;
                }

                var bounds = Rectangle.Inflate(new Rectangle(Point.Empty, e.Item.Size), -1, -1);
                Color color = e.Item.Enabled ? ActionColor(e.Item.Name) : Muted;
                bool active = IsActive(e.Item);
                bool highlighted = e.Item.Enabled && (e.Item.Selected || e.Item.Pressed);
                int tint = !e.Item.Enabled ? 10 : highlighted ? 42 : 23;
                Color fill = active ? (IsDark ? Color.FromArgb(color.R / 3, color.G / 3, color.B / 3) : color)
                    : Color.FromArgb(tint, color);
                using var brush = new SolidBrush(fill);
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
                string symbol = e.Item.Name == ThemeButton ? (IsDark ? "☀" : "☾") : Symbols.GetValueOrDefault(e.Item.Name);
                if (symbol == null || e.Item.IsOnOverflow)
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
            public override Color MenuItemSelectedGradientBegin => Hover;
            public override Color MenuItemSelectedGradientEnd => Hover;
            public override Color MenuItemPressedGradientBegin => Hover;
            public override Color MenuItemPressedGradientMiddle => Hover;
            public override Color MenuItemPressedGradientEnd => Hover;
            public override Color ToolStripDropDownBackground => Surface;
            public override Color ImageMarginGradientBegin => Surface;
            public override Color ImageMarginGradientMiddle => Surface;
            public override Color ImageMarginGradientEnd => Surface;
            public override Color MenuItemBorder => Border;
            public override Color ToolStripBorder => Border;
            public override Color SeparatorDark => Border;
        }
    }
}
