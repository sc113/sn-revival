using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace sweepnet
{
    internal enum FeedIcon
    {
        Settings, Restart, Refresh, LoadMore, Play, Pause, Sidebar, PendingCount, PendingAge, LatestAge, SortMenu, Gear, Age, Size, Participants, BrowserEdit, BrowserDiff,
        Visited, Back, Check, Next, Undo, Cross, Minus, Heart, PageLookup
    }

    internal sealed class PageLookupButton : ToolStripButton
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Guided { get; set; }
    }

    public class ThemedListBox : ListBox
    {
        internal virtual void RefreshNativeTheme()
        {
            if (!IsHandleCreated || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                return;

            // Windows picks the scrollbar colors when the native list window is created.
            int top = TopIndex;
            RecreateHandle();
            if (top > 0)
                TopIndex = top;
        }
    }

    internal sealed class FeedOptionButton : CheckBox
    {
        private readonly FeedIcon icon;
        private bool hovered;
        private bool pressed;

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

        internal static Color MetadataAccent => DesktopTheme.VisualAccent;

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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            pressed = e.Button == MouseButtons.Left;
            base.OnMouseDown(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            pressed = false;
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            bool active = Enabled && Checked && !SystemInformation.HighContrast;
            if (!SystemInformation.HighContrast)
            {
                using var backdrop = new SolidBrush(DesktopTheme.FeedControls);
                e.Graphics.FillRectangle(backdrop, ClientRectangle);
                DesktopTheme.DrawGlassButton(e.Graphics, ClientRectangle, MetadataAccent, Enabled,
                    active, hovered, hovered && pressed);
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
            }
            DesktopTheme.DrawFeedIcon(e.Graphics, ClientRectangle, icon, active ? Color.White
                : !Enabled ? SystemColors.GrayText : SystemInformation.HighContrast ? SystemColors.ControlText : MetadataAccent);
        }
    }

    internal sealed class ToolbarBadge(Func<Color> accentColor, Func<Color> surfaceColor = null) : ToolStripLabel
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnPaint(e);
                return;
            }

            Rectangle bounds = Rectangle.Inflate(new Rectangle(Point.Empty, Size), -1, -1);
            int height = Math.Min(bounds.Height, Font.Height + (Owner?.LogicalToDeviceUnits(4) ?? 4));
            bounds.Y += (bounds.Height - height) / 2;
            bounds.Height = height;
            if (bounds.Width < 2 || bounds.Height < 2)
                return;

            Color accent = accentColor();
            bool dark = DesktopTheme.IsDark;
            Color surface = surfaceColor?.Invoke() ?? DesktopTheme.Surface;
            using var fill = new LinearGradientBrush(bounds,
                DesktopTheme.Mix(surface, accent, dark ? .24f : .08f),
                DesktopTheme.Mix(surface, accent, dark ? .13f : .15f), LinearGradientMode.Vertical);
            using var border = new Pen(DesktopTheme.Mix(surface, accent, .38f));
            var corners = new Size(bounds.Height, bounds.Height);
            GraphicsState state = e.Graphics.Save();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillRoundedRectangle(fill, bounds, corners);
            e.Graphics.DrawRoundedRectangle(border, bounds, corners);
            e.Graphics.Restore(state);
            TextRenderer.DrawText(e.Graphics, Text, Font, bounds, accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    internal static class DesktopTheme
    {
        internal static readonly Size ToolbarButtonSize = new(41, 36);
        internal static readonly Size DisplayButtonSize = new(30, 30);

        internal static bool IsDark { get; set; }
        internal static void SetDarkMode(bool enabled)
        {
            IsDark = enabled && !SystemInformation.HighContrast;
            Application.SetColorMode(IsDark ? SystemColorMode.Dark : SystemColorMode.Classic);
        }

        public static Color Background => Tone(0xf2f6fb, 0x151c27);
        public static Color Surface => Tone(0xffffff, 0x1b2432);
        public static Color Text => Tone(0x182333, 0xe6edf7);
        public static Color Muted => Tone(0x4c5c6f, 0xb3c0d2);
        public static Color Accent => Tone(0x245bae, 0xa4c9ff);
        internal static Color VisualAccent => Tone(0x456183, 0x92afd3);
        private static Color GuideAccent => Tone(0x199cbb, 0x68d9f4);
        internal static Color AccentFill => Tone(0x245bae, 0x315a92);
        internal static Color AccentHover => Tone(0x1f4e97, 0x274e82);
        public static Color Border => Tone(0xcfdae8, 0x425168);
        public static Color Hover => Tone(0xe0ecff, 0x303f57);
        internal static Color Field => Tone(0xffffff, 0x222f41);
        internal static Color InactiveField => Tone(0xf2f6fb, 0x202a39);
        internal static Color ScrollTrack => Tone(0xf0f3f7, 0x171717);
        internal static Color ScrollThumb => Tone(0x858f9d, 0x9a9a9a);
        public static Color Error => Tone(0xa82435, 0xffa7b4);
        internal static Color Success => Tone(0x147047, 0x97dbb7);
        internal static Color Warning => Tone(0x975013, 0xf4c080);
        internal static Color FeedControls => Tone(0xffffff, 0x232f40);

        private static Color Tone(int light, int dark) => Color.FromArgb(unchecked((int)0xff000000) | (IsDark ? dark : light));

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal static void ApplyTitleBar(Form form)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || SystemInformation.HighContrast)
                return;
            int caption = IsDark ? ColorTranslator.ToWin32(Surface) : -1;
            int text = IsDark ? ColorTranslator.ToWin32(Text) : -1;
            int immersiveDark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref immersiveDark, sizeof(int));
            DwmSetWindowAttribute(form.Handle, 35, ref caption, sizeof(int));
            DwmSetWindowAttribute(form.Handle, 36, ref text, sizeof(int));
        }

        internal static void ThemeTitleBar(Form form) => form.HandleCreated += (_, _) => ApplyTitleBar(form);

        internal static (Color Text, Color Background) FirstAgeColors =>
            (Tone(0x75582f, 0xe1c9a2), Tone(0xf6f0e6, 0x41392f));

        internal static (Color Text, Color Background) LatestAgeColors =>
            (Tone(0x41454c, 0xe2e4e9), Tone(0xe8eaed, 0x404550));

        internal static (Color Text, Color Background) SizeColors(int delta) => delta switch
        {
            > 0 => (Tone(0x17603e, 0x9be3bd), Tone(0xdef2e8, 0x253e36)),
            < 0 => (Tone(0x8f2d43, 0xffb2c0), Tone(0xf7e3e8, 0x462c3a)),
            _ => (Tone(0x245185, 0xbad5f8), Tone(0xe1ebf9, 0x2b3d56))
        };

        private static readonly Dictionary<string, string> Symbols = new()
        {
            ["toolStripButton6"] = "☰",
            ["pro_mode"] = "⧉",
            ["d_diff"] = "±",
            ["d_view"] = "▤",
            ["edit_page_button"] = "✎",
            ["button_show_stable_version_in_browser"] = "🛡",
            ["button_show_in_browser"] = "🌐",
            ["diff_view_color"] = "▧",
            ["diff_view_wiki"] = "◫",
            ["diff_view_inline"] = "≡",
            ["p_back"] = "←",
            ["p_review"] = "✓",
            ["p_next"] = "→",
            ["p_gmc"] = "☷"
        };

        private static readonly Font SymbolFont = new("Segoe UI Symbol", 15f);
        private static readonly Font EmojiFont = new("Segoe UI Emoji", 14f);
        internal const string SidebarButton = "toggle_feed_sidebar";
        internal const string ThemeButton = "toggle_theme";

        internal static void DrawFeedIcon(Graphics graphics, Rectangle bounds, FeedIcon icon, Color color)
        {
            float size = System.Math.Min(bounds.Width, bounds.Height) * .66f;
            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(bounds.Left + (bounds.Width - size) / 2, bounds.Top + (bounds.Height - size) / 2);
            graphics.ScaleTransform(size / 16, size / 16);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float stroke = icon is FeedIcon.PendingCount or FeedIcon.PendingAge or FeedIcon.LatestAge or FeedIcon.Size
                ? 1.05f : 1.25f;
            using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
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
                    graphics.DrawArc(pen, 3, 3, 10, 10, 215, 285);
                    graphics.DrawLines(pen, [new PointF(3, 3), new(3, 7), new(7, 7)]);
                    break;
                case FeedIcon.Refresh:
                    graphics.DrawArc(pen, 3, 3, 10, 10, 190, 140);
                    graphics.DrawArc(pen, 3, 3, 10, 10, 10, 140);
                    graphics.DrawLines(pen, new PointF[] { new(12.5f, 2.5f), new(12.5f, 5.5f), new(9.5f, 5.5f) });
                    graphics.DrawLines(pen, new PointF[] { new(3.5f, 13.5f), new(3.5f, 10.5f), new(6.5f, 10.5f) });
                    break;
                case FeedIcon.LoadMore:
                    graphics.FillPolygon(brush, new PointF[] { new(1, 3), new(8, 8), new(1, 13) });
                    graphics.DrawLine(pen, 9, 8, 15, 8);
                    graphics.DrawLine(pen, 12, 5, 12, 11);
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
                case FeedIcon.Gear:
                    graphics.TranslateTransform(8, 8);
                    graphics.DrawEllipse(pen, -4.8f, -4.8f, 9.6f, 9.6f);
                    graphics.DrawEllipse(pen, -1.8f, -1.8f, 3.6f, 3.6f);
                    for (int tooth = 0; tooth < 8; tooth++)
                    {
                        graphics.DrawLine(pen, 0, -5, 0, -6.5f);
                        graphics.RotateTransform(45);
                    }
                    break;
                case FeedIcon.SortMenu:
                    graphics.DrawLines(pen, [new PointF(4, 6), new(8, 10), new(12, 6)]);
                    break;
                case FeedIcon.PendingCount:
                    graphics.DrawLine(pen, 6.5f, 2, 4.5f, 14);
                    graphics.DrawLine(pen, 11.5f, 2, 9.5f, 14);
                    graphics.DrawLine(pen, 2, 6, 14, 6);
                    graphics.DrawLine(pen, 2, 10, 14, 10);
                    break;
                case FeedIcon.PendingAge:
                case FeedIcon.LatestAge:
                    if (icon == FeedIcon.LatestAge)
                        graphics.TranslateTransform(-1, 0);
                    graphics.DrawEllipse(pen, .5f, 3.5f, 9, 9);
                    graphics.DrawLines(pen, [new PointF(5, 5.3f), new(5, 8), new(6.8f, 9.2f)]);
                    if (icon == FeedIcon.PendingAge)
                    {
                        graphics.DrawLines(pen, [new PointF(12.2f, 6), new(14, 4), new(14, 12)]);
                        graphics.DrawLine(pen, 12.5f, 12, 15.5f, 12);
                    }
                    else
                    {
                        graphics.DrawLines(pen, [new PointF(13.8f, 4.4f), new(17.4f, 8), new(13.8f, 11.6f)]);
                        graphics.DrawLine(pen, 12, 8, 17, 8);
                    }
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
                case FeedIcon.Participants:
                    graphics.DrawEllipse(pen, 3.25f, 3, 4, 4);
                    graphics.DrawArc(pen, 1.5f, 8.5f, 7.5f, 6, 180, 180);
                    graphics.DrawLine(pen, 10, 4.5f, 14.5f, 4.5f);
                    graphics.DrawLine(pen, 10, 8, 14.5f, 8);
                    graphics.DrawLine(pen, 10.5f, 11.5f, 13, 11.5f);
                    break;
                case FeedIcon.BrowserEdit:
                    graphics.DrawLines(pen, new PointF[] { new(7, 13), new(1.5f, 13), new(1.5f, 3), new(14.5f, 3), new(14.5f, 6) });
                    graphics.DrawLine(pen, 1.5f, 6, 14.5f, 6);
                    graphics.DrawLines(pen, new PointF[] { new(9, 11.5f), new(12.5f, 8), new(14.5f, 10),
                        new(11, 13.5f), new(8.5f, 14), new(9, 11.5f) });
                    break;
                case FeedIcon.BrowserDiff:
                    graphics.DrawRectangle(pen, 1, 3, 14, 10);
                    graphics.DrawLine(pen, 8, 3, 8, 13);
                    graphics.DrawLine(pen, 3, 8, 6, 8);
                    graphics.DrawLine(pen, 10, 8, 13, 8);
                    graphics.DrawLine(pen, 11.5f, 6.5f, 11.5f, 9.5f);
                    break;
                case FeedIcon.Back:
                case FeedIcon.Next:
                    if (icon == FeedIcon.Back)
                    {
                        graphics.TranslateTransform(16, 0);
                        graphics.ScaleTransform(-1, 1);
                    }
                    graphics.DrawLine(pen, 3, 8, 13, 8);
                    graphics.DrawLines(pen, [new PointF(10, 5), new(13, 8), new(10, 11)]);
                    break;
                case FeedIcon.Visited:
                case FeedIcon.Undo:
                    if (icon == FeedIcon.Undo)
                    {
                        graphics.TranslateTransform(16, 0);
                        graphics.ScaleTransform(-1, 1);
                    }
                    graphics.DrawArc(pen, 3, 4, 8, 8, 180, 180);
                    graphics.DrawLine(pen, 11, 8, 11, 12);
                    graphics.DrawLines(pen, [new PointF(9, 10), new(11, 12), new(13, 10)]);
                    break;
                case FeedIcon.Check:
                    graphics.DrawLines(pen, [new PointF(3, 8.5f), new(6.5f, 12.5f), new(13, 3.5f)]);
                    break;
                case FeedIcon.Cross:
                    graphics.DrawLine(pen, 4.5f, 4.5f, 11.5f, 11.5f);
                    graphics.DrawLine(pen, 11.5f, 4.5f, 4.5f, 11.5f);
                    break;
                case FeedIcon.Minus:
                    graphics.DrawLine(pen, 4, 8, 12, 8);
                    break;
                case FeedIcon.Heart:
                    using (var heart = new GraphicsPath())
                    {
                        heart.StartFigure();
                        heart.AddBezier(8, 13.5f, 4, 11, 1.8f, 8.5f, 1.8f, 5.8f);
                        heart.AddBezier(1.8f, 5.8f, 1.8f, 2.5f, 6, 1.8f, 8, 5);
                        heart.AddBezier(8, 5, 10, 1.8f, 14.2f, 2.5f, 14.2f, 5.8f);
                        heart.AddBezier(14.2f, 5.8f, 14.2f, 8.5f, 12, 11, 8, 13.5f);
                        heart.CloseFigure();
                        graphics.DrawPath(pen, heart);
                    }
                    break;
                case FeedIcon.PageLookup:
                    graphics.DrawLines(pen, [new PointF(11, 5), new(11, 4), new(8, 1.5f), new(2, 1.5f),
                        new(2, 14.5f), new(11, 14.5f), new(11, 13)]);
                    graphics.DrawLine(pen, 6, 9, 14, 9);
                    graphics.DrawLines(pen, [new PointF(11.5f, 6.5f), new(14, 9), new(11.5f, 11.5f)]);
                    break;
            }
            graphics.Restore(state);
        }

        internal static Color Mix(Color background, Color tint, float amount) => Color.FromArgb(
            (int)(background.R + (tint.R - background.R) * amount),
            (int)(background.G + (tint.G - background.G) * amount),
            (int)(background.B + (tint.B - background.B) * amount));

        internal static void DrawGlassButton(Graphics graphics, Rectangle area, Color color,
            bool enabled, bool active, bool hover, bool pressed, float tintBoost = 0, bool guided = false)
        {
            var bounds = Rectangle.Inflate(area, -2, -2);
            if (bounds.Width < 8 || bounds.Height < 8)
                return;
            var corner = new Size(5, 5);
            Color top, bottom, edge;
            if (!enabled)
            {
                top = Mix(Surface, color, .06f);
                bottom = Mix(Surface, color, .035f);
                edge = Mix(Surface, color, .14f);
            }
            else if (active && !IsDark)
            {
                top = pressed ? Mix(color, Color.Black, .23f) : hover ? Mix(color, Color.Black, .12f) : Mix(color, Color.White, .13f);
                bottom = Mix(color, Color.Black, pressed ? .38f : hover ? .25f : .12f);
                edge = Mix(color, Color.Black, .25f);
            }
            else
            {
                Color baseColor = IsDark ? Surface : Color.White;
                float tint = pressed ? .40f : hover ? (active ? .09f : .24f) : .12f;
                float strength = tint + (active ? .18f : IsDark ? .06f : 0) + tintBoost;
                top = Mix(baseColor, color, IsDark ? strength + .08f : strength * .75f);
                bottom = Mix(baseColor, color, IsDark ? strength * .76f : strength);
                edge = Mix(baseColor, color, IsDark ? Math.Min(.80f, strength + .23f) : strength + .13f);
            }

            GraphicsState state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (guided && enabled)
                DrawGuideGlow(graphics, bounds, corner);
            if (enabled && !pressed)
            {
                using var shadow = new SolidBrush(Color.FromArgb(IsDark ? 85 : 28, Color.Black));
                var below = bounds;
                below.Offset(0, 1);
                graphics.FillRoundedRectangle(shadow, below, corner);
            }
            using var fill = new LinearGradientBrush(bounds, top, bottom, LinearGradientMode.Vertical);
            graphics.FillRoundedRectangle(fill, bounds, corner);
            using var outline = new Pen(edge);
            graphics.DrawRoundedRectangle(outline, bounds, corner);
            if (enabled && !pressed)
            {
                using var sheen = new Pen(Color.FromArgb(IsDark ? 27 : 145, Color.White));
                graphics.DrawLine(sheen, bounds.Left + 5, bounds.Top + 1, bounds.Right - 5, bounds.Top + 1);
            }
            if (guided && enabled)
                DrawGuideRim(graphics, bounds, corner);
            graphics.Restore(state);
        }

        internal static void DrawGuideGlow(Graphics graphics, Rectangle bounds, Size corners)
        {
            for (int spread = 3; spread > 0; spread--)
            {
                int opacity = (4 - spread) * (IsDark ? 23 : 18);
                using var glow = new SolidBrush(Color.FromArgb(opacity, GuideAccent));
                graphics.FillRoundedRectangle(glow, Rectangle.Inflate(bounds, spread, spread),
                    corners + new Size(spread * 2, spread * 2));
            }
        }

        internal static void DrawGuideRim(Graphics graphics, Rectangle bounds, Size corners)
        {
            Color reflection = Mix(GuideAccent, Color.White, .72f);
            Color rim = Color.FromArgb(IsDark ? 220 : 174, GuideAccent);
            using var glass = new LinearGradientBrush(bounds, rim, rim, 35f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = [rim, reflection, rim], Positions = [0f, .34f, 1f]
                }
            };
            using var edge = new Pen(glass);
            graphics.DrawRoundedRectangle(edge, bounds, corners);
        }

        public static void StyleButton(Button button, bool primary = false)
        {
            if (SystemInformation.HighContrast)
                return;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Hover;
            button.FlatAppearance.MouseDownBackColor = primary ? Mix(AccentHover, Color.Black, .2f) : Mix(Hover, Accent, .22f);
            button.ForeColor = primary ? Color.White : Text;
            button.BackColor = primary ? AccentFill : Surface;
            button.UseVisualStyleBackColor = false;
        }

        internal static void StyleInput(TextBoxBase input, bool readOnly = false)
        {
            if (SystemInformation.HighContrast)
                return;
            input.BackColor = readOnly ? InactiveField : Field;
            input.ForeColor = readOnly ? Muted : Text;
            if (IsDark)
                input.BorderStyle = BorderStyle.FixedSingle;
        }

        public static void Apply(Control root, bool recolor = false, params ToolStrip[] borderlessStrips)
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
                strip.Renderer = new GlyphRenderer(borderlessStrips.Contains(strip)) { RoundedEdges = false };
                foreach (ToolStripItem item in strip.Items)
                {
                    if (item is ToolStripLabel)
                        item.ForeColor = Muted;
                    if (!recolor && item is ToolStripButton && HasGlyph(item.Name))
                    {
                        item.DisplayStyle = ToolStripItemDisplayStyle.Text;
                        item.AutoSize = false;
                        item.Size = root.LogicalToDeviceUnits(ToolbarButtonSize);
                        item.Margin = new Padding(1, 3, 1, 3);
                    }
                }
                strip.BackColor = Surface;
                strip.ForeColor = Text;
            }
            if (root is Panel or SplitContainer)
                root.BackColor = Background;
            if (root is TextBoxBase input)
                StyleInput(input, input.ReadOnly);
            if (root is ComboBox or ListBox or ListView or TreeView or TabPage)
                root.BackColor = Surface;
            if (recolor && root is ThemedListBox list)
                list.RefreshNativeTheme();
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
                Apply(child, recolor, borderlessStrips);
            if (recolor)
                root.Invalidate();
        }

        private static FeedIcon? ToolbarIcon(string name) => name switch
        {
            SidebarButton => FeedIcon.Sidebar,
            "show_user_info_button" => FeedIcon.Participants,
            "edit_inside_wikipedia" => FeedIcon.BrowserEdit,
            "diff_button" => FeedIcon.BrowserDiff,
            "show_history_in_browser" => FeedIcon.Age,
            "back_article_button" => FeedIcon.Back,
            "review_button" => FeedIcon.Check,
            "next_article_button" => FeedIcon.Next,
            "cancel_button" => FeedIcon.Undo,
            "reject_button" => FeedIcon.Cross,
            "thank_button" => FeedIcon.Heart,
            "open_page_button" => FeedIcon.PageLookup,
            _ => null
        };

        private static bool HasGlyph(string name) => Symbols.ContainsKey(name) || name == ThemeButton || ToolbarIcon(name) != null;

        private sealed class GlyphRenderer(bool borderless) : ToolStripProfessionalRenderer(new ToolColors())
        {
            private const TextFormatFlags GlyphFormat = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine;
            private readonly Dictionary<(string Symbol, int Dpi), Rectangle> glyphBounds = new();

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (!borderless)
                    base.OnRenderToolStripBorder(e);
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                if (!borderless)
                {
                    base.OnRenderToolStripBackground(e);
                    return;
                }

                using var background = new SolidBrush(e.ToolStrip.Parent?.BackColor ?? e.BackColor);
                e.Graphics.FillRectangle(background, e.AffectedBounds);
            }

            private static Color ActionColor(string name) => name switch
            {
                "review_button" or "p_review" => Success,
                "reject_button" => Error,
                "thank_button" => Tone(0x664bb0, 0xcbbaff),
                "cancel_button" => Warning,
                "edit_page_button" => Tone(0x6a3d9c, 0xd3adff),
                "diff_view_color" or "diff_view_wiki" or "diff_view_inline" or "show_user_info_button" or
                    "pro_mode" or "p_gmc" or SidebarButton or ThemeButton => VisualAccent,
                _ => Accent
            };

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if (!HasGlyph(e.Item.Name) || e.Item.IsOnOverflow)
                {
                    base.OnRenderButtonBackground(e);
                    return;
                }

                bool guided = e.Item is PageLookupButton { Guided: true };
                Color color = e.Item.Enabled ? ActionColor(e.Item.Name) : Muted;
                float tintBoost = e.Item.Owner?.Name == "pages_tool_panel" ? .055f : 0f;
                DrawGlassButton(e.Graphics, new Rectangle(Point.Empty, e.Item.Size), color,
                    e.Item.Enabled, IsActive(e.Item), e.Item.Selected, e.Item.Pressed, tintBoost,
                    guided: guided);
            }

            private static bool IsActive(ToolStripItem item) => item is ToolStripButton { Checked: true, Enabled: true };

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                Color color = IsActive(e.Item) ? Color.White : e.Item.Enabled ? ActionColor(e.Item.Name) : Muted;
                if (ToolbarIcon(e.Item.Name) is { } icon && !e.Item.IsOnOverflow)
                {
                    if (icon == FeedIcon.Check && e.Item is ToolStripButton { Checked: true })
                        icon = FeedIcon.Minus;
                    DrawFeedIcon(e.Graphics, new Rectangle(Point.Empty, e.Item.Size), icon, color);
                    return;
                }
                string symbol = e.Item.Name == ThemeButton ? (IsDark ? "☀" : "☾") : Symbols.GetValueOrDefault(e.Item.Name);
                if (symbol == null || e.Item.IsOnOverflow)
                {
                    base.OnRenderItemText(e);
                    return;
                }
                if (e.Item.Name == "p_review" && e.Item is ToolStripButton { Checked: true })
                    symbol = "−";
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
