using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace sweepnet
{
    internal sealed class DialogTabs : TabControl
    {
        internal DialogTabs()
        {
            Dock = DockStyle.Fill;
            Padding = new Point(11, 8);
            Multiline = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            bool contrast = SystemInformation.HighContrast;
            using var background = new SolidBrush(contrast ? SystemColors.Control : DesktopTheme.Background);
            e.Graphics.FillRectangle(background, e.ClipRectangle);
            for (int index = 0; index < TabCount; index++)
            {
                var bounds = Rectangle.Inflate(GetTabRect(index), -2, -2);
                bool selected = index == SelectedIndex;
                Color fill = selected ? (contrast ? SystemColors.Highlight : DesktopTheme.Hover) : background.Color;
                Color text = contrast ? (selected ? SystemColors.HighlightText : SystemColors.ControlText)
                    : selected ? DesktopTheme.Text : DesktopTheme.Muted;
                using var brush = new SolidBrush(fill);
                e.Graphics.FillRectangle(brush, bounds);
                if (selected)
                {
                    using var mark = new SolidBrush(contrast ? text : DesktopTheme.Accent);
                    int height = LogicalToDeviceUnits(2);
                    e.Graphics.FillRectangle(mark, bounds.Left, bounds.Bottom - height, bounds.Width, height);
                }
                TextRenderer.DrawText(e.Graphics, TabPages[index].Text, Font, bounds, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                if (selected && Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds, -3, -3), text, fill);
            }
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
        }
    }

    internal sealed class DialogChoice : ComboBox
    {
        private readonly bool rounded;

        internal DialogChoice(bool rounded = false)
        {
            this.rounded = rounded && !SystemInformation.HighContrast;
            DropDownStyle = ComboBoxStyle.DropDownList;
            if ((!DesktopTheme.IsDark && !this.rounded) || SystemInformation.HighContrast)
                return;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            DrawMode = DrawMode.OwnerDrawFixed;
            if (this.rounded)
                ItemHeight = Font.Height + LogicalToDeviceUnits(9);
            BackColor = DesktopTheme.Field;
            ForeColor = DesktopTheme.Text;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (rounded)
                ItemHeight = Font.Height + LogicalToDeviceUnits(9);
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            if (rounded)
                ItemHeight = Font.Height + LogicalToDeviceUnits(9);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var bounds = ClientRectangle;
            Color text = Enabled ? DesktopTheme.Text : DesktopTheme.Muted;
            using var fill = new SolidBrush(Enabled ? DesktopTheme.Field : DesktopTheme.InactiveField);
            using var border = new Pen(Enabled && (Focused || DroppedDown) ? DesktopTheme.Accent : DesktopTheme.Border);
            if (rounded)
                DialogLayout.DrawField(e.Graphics, this, fill.Color, border.Color);
            else
            {
                e.Graphics.FillRectangle(fill, bounds);
                e.Graphics.DrawRectangle(border, 0, 0, bounds.Width - 1, bounds.Height - 1);
            }
            int arrowWidth = LogicalToDeviceUnits(23);
            DrawText(e.Graphics, Text, Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right - arrowWidth, bounds.Bottom), text);
            int x = bounds.Right - arrowWidth / 2;
            int y = bounds.Height / 2;
            int dx = LogicalToDeviceUnits(4);
            int dy = LogicalToDeviceUnits(2);
            using var arrow = new Pen(text, 1.25f);
            e.Graphics.DrawLines(arrow, [new Point(x - dx, y - dy), new Point(x, y + dy), new Point(x + dx, y - dy)]);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using var fill = new SolidBrush(selected ? DesktopTheme.Hover : DesktopTheme.Field);
            e.Graphics.FillRectangle(fill, e.Bounds);
            if (e.Index >= 0)
                DrawText(e.Graphics, GetItemText(Items[e.Index]), e.Bounds, DesktopTheme.Text);
            e.DrawFocusRectangle();
        }

        private void DrawText(Graphics graphics, string text, Rectangle bounds, Color color) =>
            TextRenderer.DrawText(graphics, text, Font, Rectangle.Inflate(bounds, -LogicalToDeviceUnits(rounded ? 8 : 5), 0), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    internal sealed class DialogInfoButton : Button
    {
        private bool hot;

        internal DialogInfoButton()
        {
            Text = "ⓘ";
            Size = new Size(22, 22);
            Margin = Padding.Empty;
            Anchor = AnchorStyles.Left;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnPaint(e);
                return;
            }

            e.Graphics.Clear(Parent?.BackColor ?? DesktopTheme.Surface);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            float x = Width / 2f, y = Height / 2f;
            bool focused = Focused && ShowFocusCues;
            if (hot || focused)
            {
                using var background = new SolidBrush(DesktopTheme.Hover);
                e.Graphics.FillEllipse(background, x - 10 * scale, y - 10 * scale, 20 * scale, 20 * scale);
            }
            Color ink = hot || focused ? DesktopTheme.Accent : DesktopTheme.Muted;
            using var line = new Pen(ink, 1.15f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var dot = new SolidBrush(ink);
            e.Graphics.DrawEllipse(line, x - 6 * scale, y - 6 * scale, 12 * scale, 12 * scale);
            e.Graphics.FillEllipse(dot, x - .8f * scale, y - 3.5f * scale, 1.6f * scale, 1.6f * scale);
            e.Graphics.DrawLine(line, x, y - .6f * scale, x, y + 3 * scale);
        }
    }

    internal class DialogButton : Button
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool Guided { get; init; }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnPaint(e);
                return;
            }

            bool hover = Enabled && ClientRectangle.Contains(PointToClient(MousePosition));
            bool pressed = hover && Capture && (MouseButtons & MouseButtons.Left) != 0;
            Color background = !Enabled ? DesktopTheme.InactiveField : pressed ? FlatAppearance.MouseDownBackColor
                : hover ? FlatAppearance.MouseOverBackColor : BackColor;
            Color text = Enabled ? ForeColor : DesktopTheme.Muted;
            using var backdrop = new SolidBrush(Parent?.BackColor ?? DesktopTheme.Background);
            e.Graphics.FillRectangle(backdrop, ClientRectangle);
            using var fill = new SolidBrush(background);
            bool keyboardFocus = Focused && ShowFocusCues;
            using var border = new Pen(keyboardFocus ? DesktopTheme.Accent : DesktopTheme.Border);
            var area = new Rectangle(0, 0, Width - 1, Height - 1);
            int radius = LogicalToDeviceUnits(6);
            var corners = new Size(radius, radius);
            bool guided = Guided && Enabled;
            GraphicsState state = e.Graphics.Save();
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (guided)
            {
                area.Inflate(-2, -2);
                DesktopTheme.DrawGuideGlow(e.Graphics, area, corners);
            }
            e.Graphics.FillRoundedRectangle(fill, area, corners);
            e.Graphics.DrawRoundedRectangle(border, area, corners);
            if (guided && !keyboardFocus)
                DesktopTheme.DrawGuideRim(e.Graphics, area, corners);
            e.Graphics.Restore(state);
            DrawContent(e.Graphics, text);
        }

        protected virtual void DrawContent(Graphics graphics, Color color) =>
            TextRenderer.DrawText(graphics, Text, Font, ClientRectangle, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    internal sealed class DialogPlusButton : DialogButton
    {
        internal DialogPlusButton() => Text = "+";

        protected override void DrawContent(Graphics graphics, Color color)
        {
            int arm = LogicalToDeviceUnits(4);
            int stroke = Math.Max(1, LogicalToDeviceUnits(2));
            int span = 2 * arm + stroke;
            int left = (Width - span) / 2;
            int top = (Height - span) / 2;
            using var brush = new SolidBrush(color);
            graphics.FillRectangle(brush, left, top + arm, span, stroke);
            graphics.FillRectangle(brush, left + arm, top, stroke, span);
        }
    }

    internal sealed class DialogCheckBox : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled || !DesktopTheme.IsDark || SystemInformation.HighContrast)
            {
                base.OnPaint(e);
                return;
            }

            using var background = new SolidBrush(Parent?.BackColor ?? BackColor);
            e.Graphics.FillRectangle(background, ClientRectangle);
            int size = LogicalToDeviceUnits(12);
            var box = new Rectangle(1, (Height - size) / 2, size, size);
            using var fill = new SolidBrush(Checked ? DesktopTheme.AccentFill : DesktopTheme.InactiveField);
            using var line = new Pen(Checked ? DesktopTheme.Muted : DesktopTheme.Border);
            e.Graphics.FillRectangle(fill, box);
            e.Graphics.DrawRectangle(line, box);
            if (Checked)
                e.Graphics.DrawLines(line, [new Point(box.X + size / 4, box.Y + size / 2),
                    new Point(box.X + size / 2, box.Y + size * 3 / 4), new Point(box.X + size * 3 / 4, box.Y + size / 4)]);
            TextRenderer.DrawText(e.Graphics, Text, Font,
                Rectangle.FromLTRB(box.Right + LogicalToDeviceUnits(6), 0, Width, Height), DesktopTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    internal static class DialogLayout
    {
        internal static void DrawField(Graphics graphics, Control field, Color fill, Color outline)
        {
            if (field.Width < 2 || field.Height < 2)
                return;
            using var background = new SolidBrush(field.Parent?.BackColor ?? DesktopTheme.Surface);
            graphics.FillRectangle(background, field.ClientRectangle);
            using var brush = new SolidBrush(fill);
            using var border = new Pen(outline);
            var bounds = new Rectangle(0, 0, field.Width - 1, field.Height - 1);
            int radius = field.LogicalToDeviceUnits(7);
            GraphicsState state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.FillRoundedRectangle(brush, bounds, new Size(radius, radius));
            graphics.DrawRoundedRectangle(border, bounds, new Size(radius, radius));
            graphics.Restore(state);
        }

        internal static TableLayoutPanel Column(DockStyle dock)
        {
            var column = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, Dock = dock, Margin = Padding.Empty };
            column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return column;
        }

        internal static TabPage Page(string title) => new(title.T())
        {
            UseVisualStyleBackColor = false, BackColor = SystemInformation.HighContrast ? SystemColors.Window : DesktopTheme.Surface,
            Padding = new Padding(22, 19, 22, 19), AutoScroll = true
        };

        internal static Label Heading(string title) => new()
        {
            Text = title.T(), Font = new Font("Segoe UI", 12, FontStyle.Bold), AutoSize = true,
            Margin = new Padding(0, 0, 0, 12)
        };

        internal static Button Action(string title, bool primary = false, bool guided = false)
        {
            var button = new DialogButton { Text = title.T(), Guided = guided, AutoSize = true, MinimumSize = new Size(94, 37),
                Padding = new Padding(12, 0, 12, 0), Margin = new Padding(0, 0, 8, 0) };
            DesktopTheme.StyleButton(button, primary);
            return button;
        }

        internal static FlowLayoutPanel ActionRow(AnchorStyles anchor, params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = anchor, WrapContents = false, Margin = Padding.Empty };
            row.Controls.AddRange(controls);
            return row;
        }
    }
}
