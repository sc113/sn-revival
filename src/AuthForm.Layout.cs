using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace sweepnet
{
    public sealed partial class AuthForm
    {
        private readonly TableLayoutPanel layout = DialogLayout.Column(DockStyle.Top);
        private readonly ToolTip layoutHints = new();
        private Control botNameField;

        private void BuildLayout()
        {
            StyleWindow(this, new Size(453, 500));
            DoubleBuffered = true;
            AutoScroll = true;

            const int formInset = 26;
            var identity = new TableLayoutPanel
            {
                ColumnCount = 2,
                Dock = DockStyle.Top,
                Height = 76,
                Padding = new Padding(15, 11, 15, 11),
                Margin = new Padding(formInset, 16, formInset, 0)
            };
            identity.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 57));
            identity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            identity.Controls.Add(new PictureBox
            {
                Image = AppIdentity.Badge, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0),
                SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent
            }, 0, 0);
            heading.Text = Version.GetName() + " " + Version.GetVersion();
            heading.Font = new Font("Segoe UI Semibold", 21f);
            heading.Dock = DockStyle.Fill;
            heading.Margin = Padding.Empty;
            heading.BackColor = Color.Transparent;
            heading.TextAlign = ContentAlignment.MiddleLeft;
            if (!SystemInformation.HighContrast)
                heading.ForeColor = Color.FromArgb(248, 250, 255);
            identity.Controls.Add(heading, 1, 0);
            identity.Paint += PaintIdentity;
            layout.Controls.Add(identity);

            var fields = DialogLayout.Column(DockStyle.Top);
            fields.Padding = new Padding(formInset, 16, formInset, 22);
            layout.Controls.Add(fields);

            var projectRow = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
                ColumnCount = 2, Margin = Padding.Empty
            };
            projectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            projectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            project.Dock = DockStyle.Top;
            project.Margin = new Padding(0, 0, 5, 0);
            projects.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            projects.Margin = Padding.Empty;
            projects.Height = project.Height;
            project.SizeChanged += (_, _) => projects.Height = project.Height;
            DesktopTheme.StyleButton(projects);
            projectRow.Controls.Add(project, 0, 0);
            projectRow.Controls.Add(projects, 1, 0);

            var site = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
                ColumnCount = 2, Margin = new Padding(0, 0, 0, 2)
            };
            site.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            site.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            var projectField = Field(projectLabel, projectRow);
            projectField.Margin = new Padding(0, 0, 12, 10);
            site.Controls.Add(projectField, 0, 0);
            site.Controls.Add(Field(languageLabel, language), 1, 0);
            fields.Controls.Add(site);
            fields.Controls.Add(Field(methodLabel, method));

            var divider = new Panel
            {
                Height = 1, Dock = DockStyle.Top, Margin = new Padding(0, 3, 0, 13),
                BackColor = SystemInformation.HighContrast ? SystemColors.ControlDark : DesktopTheme.Border
            };
            fields.Controls.Add(divider);
            fields.Controls.Add(Field(userLabel, Entry(username)));
            botNameField = Field(botNameLabel, Entry(botName));
            fields.Controls.Add(botNameField);
            fields.Controls.Add(Field(passwordLabel, Entry(password)));

            botHelp.AutoSize = true;
            botHelp.Margin = new Padding(0, 0, 0, 8);
            if (!SystemInformation.HighContrast)
            {
                botHelp.LinkColor = DesktopTheme.Accent;
                botHelp.ActiveLinkColor = DesktopTheme.VisualAccent;
                botHelp.DisabledLinkColor = DesktopTheme.Muted;
            }
            fields.Controls.Add(botHelp);
            remember.Margin = new Padding(0, 0, 0, 8);
            fields.Controls.Add(remember);

            notice.AutoSize = true;
            notice.Dock = DockStyle.Top;
            notice.Font = new Font("Segoe UI", 9.5f);
            notice.Padding = new Padding(10, 7, 10, 7);
            notice.Margin = new Padding(0, 1, 0, 10);
            fields.Controls.Add(notice);

            signIn.Dock = DockStyle.Top;
            signIn.Height = 40;
            signIn.Margin = Padding.Empty;
            signIn.Font = new Font("Segoe UI Semibold", 10.5f);
            DesktopTheme.StyleButton(signIn, primary: true);
            fields.Controls.Add(signIn);

            fields.Resize += (_, _) => LimitLabelWidth(notice, fields);
            Controls.Add(layout);
            FitWindow(this, layout);
        }

        private static void StyleWindow(Form window, Size clientSize)
        {
            bool contrast = SystemInformation.HighContrast;
            window.AutoScaleDimensions = new SizeF(96, 96);
            window.AutoScaleMode = AutoScaleMode.Dpi;
            window.ClientSize = clientSize;
            window.StartPosition = FormStartPosition.CenterScreen;
            window.FormBorderStyle = FormBorderStyle.FixedDialog;
            window.MaximizeBox = false;
            window.MinimizeBox = false;
            window.Icon = AppIdentity.Icon;
            window.Font = new Font("Segoe UI", 10f);
            window.BackColor = contrast ? SystemColors.Window : DesktopTheme.Surface;
            window.ForeColor = contrast ? SystemColors.WindowText : DesktopTheme.Text;
            DesktopTheme.ThemeTitleBar(window);
        }

        private static TableLayoutPanel Field(Label caption, Control input)
        {
            var field = DialogLayout.Column(DockStyle.Top);
            field.Margin = new Padding(0, 0, 0, 10);
            caption.AutoSize = true;
            caption.Margin = new Padding(0, 0, 0, 4);
            caption.Font = new Font("Segoe UI Semibold", 9.5f);
            input.Dock = DockStyle.Top;
            input.Margin = Padding.Empty;
            field.Controls.Add(caption);
            field.Controls.Add(input);
            return field;
        }

        private static Control Entry(TextBox input)
        {
            if (SystemInformation.HighContrast)
                return input;
            return new SignInEntry(input);
        }

        private static void LimitLabelWidth(Label label, TableLayoutPanel column)
        {
            int width = column.ClientSize.Width - column.Padding.Horizontal - label.Margin.Horizontal;
            if (width > 0 && label.MaximumSize.Width != width)
                label.MaximumSize = new Size(width, 0);
        }

        private static void FitWindow(Form window, Control content)
        {
            void Fit()
            {
                Rectangle workArea = Screen.GetWorkingArea(window);
                int available = workArea.Height - (window.Height - window.ClientSize.Height);
                int height = Math.Min(content.Height, available - window.LogicalToDeviceUnits(16));
                if (height <= 0 || window.ClientSize.Height == height)
                    return;
                window.ClientSize = new Size(window.ClientSize.Width, height);
                if (window.Visible && window.Bottom > workArea.Bottom)
                    window.Top = Math.Max(workArea.Top, workArea.Bottom - window.Height);
            }

            content.SizeChanged += (_, _) => Fit();
            window.Load += (_, _) => Fit();
        }

        private static void PaintIdentity(object sender, PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
                return;
            var identity = (Control)sender;
            var bounds = new Rectangle(0, 0, identity.Width - 1, identity.Height - 1);
            if (bounds.Width < 2 || bounds.Height < 2)
                return;
            bool dark = DesktopTheme.IsDark;
            Color navy = dark ? Color.FromArgb(29, 42, 84) : Color.FromArgb(19, 39, 78);
            Color indigo = dark ? Color.FromArgb(63, 53, 117) : Color.FromArgb(48, 45, 114);
            Color teal = dark ? Color.FromArgb(22, 86, 109) : Color.FromArgb(18, 93, 115);
            using var wash = new LinearGradientBrush(bounds, navy, teal, 14f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = [navy, indigo, teal], Positions = [0f, .49f, 1f]
                }
            };
            int radius = identity.LogicalToDeviceUnits(12);
            using var frame = new GraphicsPath();
            frame.AddRoundedRectangle(bounds, new Size(radius, radius));
            using var reflection = new GraphicsPath();
            reflection.AddBezier(bounds.Right * .59f, bounds.Bottom, bounds.Right * .83f, bounds.Bottom,
                bounds.Right * .73f, bounds.Top, bounds.Right * .94f, bounds.Top);
            reflection.AddLine(bounds.Right, bounds.Top, bounds.Right, bounds.Bottom);
            reflection.CloseFigure();
            using var sheen = new LinearGradientBrush(bounds, Color.Transparent,
                Color.FromArgb(33, 161, 234, 255), LinearGradientMode.ForwardDiagonal);
            using var outline = new Pen(Color.FromArgb(dark ? 65 : 35, 185, 210, 255));

            var graphics = e.Graphics;
            GraphicsState state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.FillPath(wash, frame);
            GraphicsState reflectionState = graphics.Save();
            graphics.SetClip(frame, CombineMode.Intersect);
            graphics.FillPath(sheen, reflection);
            graphics.Restore(reflectionState);
            graphics.DrawPath(outline, frame);
            graphics.Restore(state);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                layoutHints.Dispose();
            base.Dispose(disposing);
        }

        private sealed class SignInEntry : Panel
        {
            private readonly TextBox input;

            internal SignInEntry(TextBox input)
            {
                this.input = input;
                Height = 35;
                Margin = Padding.Empty;
                TabStop = false;
                DoubleBuffered = true;
                DesktopTheme.StyleInput(input, input.ReadOnly);
                input.BorderStyle = BorderStyle.None;
                input.GotFocus += (_, _) => Invalidate();
                input.LostFocus += (_, _) => Invalidate();
                input.ReadOnlyChanged += (_, _) => Invalidate();
                Controls.Add(input);
            }

            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                if (input == null)
                    return;
                int inset = LogicalToDeviceUnits(10);
                input.SetBounds(inset, (Height - input.PreferredHeight) / 2,
                    Math.Max(0, Width - 2 * inset), input.PreferredHeight);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left && !input.ReadOnly)
                    input.Focus();
            }

            protected override void OnPaintBackground(PaintEventArgs e) =>
                DialogLayout.DrawField(e.Graphics, this, input.BackColor,
                    input.Focused && !input.ReadOnly ? DesktopTheme.Accent : DesktopTheme.Border);
        }
    }
}
