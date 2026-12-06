using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace sweepnet
{
    internal sealed class LinkDetailsForm : Form
    {
        internal LinkDetailsForm(WikiLinkDetails details)
        {
            Text = (details.IsFile ? "File details" : "Page details").T();
            Icon = AppIdentity.Icon;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(540, 240);
            Padding = new Padding(18);
            DesktopTheme.Apply(this);

            var layout = DialogLayout.Column(DockStyle.Top);
            var card = new DetailsCard(details.Exists)
            {
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(16, 14, 16, 12),
                Margin = new Padding(0, 0, 0, 15)
            };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var name = NewLabel(details.Title);
            name.Font = new Font(Font, FontStyle.Bold);
            name.Margin = new Padding(0, 0, 0, 10);
            name.MaximumSize = new Size(455, 0);
            card.Controls.Add(name, 0, 0);
            card.SetColumnSpan(name, 2);
            var status = AddRow(card, "Status", (details.Exists ? "Exists" : "Not found").T());
            if (!SystemInformation.HighContrast)
                status.ForeColor = details.Exists ? DesktopTheme.Success : DesktopTheme.Error;
            if (details.Created is { } created)
            {
                AddRow(card, "Creation date", created.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss zzz", CultureInfo.InvariantCulture));
                AddRow(card, "First revision author", details.Author ?? "Hidden author".T());
            }
            layout.Controls.Add(card);

            var open = DialogLayout.Action("Open in Sweep-Net", primary: details.Exists);
            open.DialogResult = DialogResult.OK;
            open.Enabled = details.Exists;
            var browser = DialogLayout.Action("Open in browser", primary: !details.Exists);
            browser.DialogResult = DialogResult.Yes;
            var close = DialogLayout.Action("Close");
            close.DialogResult = DialogResult.Cancel;
            close.Margin = Padding.Empty;
            layout.Controls.Add(DialogLayout.ActionRow(AnchorStyles.Right, open, browser, close));
            Controls.Add(layout);
            layout.SizeChanged += (_, _) => FitHeight();
            Load += (_, _) => FitHeight();
            AcceptButton = details.Exists ? open : browser;
            CancelButton = close;

            void FitHeight()
            {
                int height = layout.Bottom + Padding.Bottom;
                if (height > Padding.Vertical && height != ClientSize.Height)
                    ClientSize = new Size(ClientSize.Width, height);
            }
        }

        private static Label AddRow(TableLayoutPanel card, string title, string content)
        {
            var caption = NewLabel(title.T());
            caption.Margin = new Padding(0, 4, 18, 4);
            if (!SystemInformation.HighContrast)
                caption.ForeColor = DesktopTheme.Muted;
            var value = NewLabel(content);
            value.Margin = new Padding(0, 4, 0, 4);
            int row = card.GetRow(card.Controls[card.Controls.Count - 1]) + 1;
            card.Controls.Add(caption, 0, row);
            card.Controls.Add(value, 1, row);
            return value;
        }

        private static Label NewLabel(string text) => new()
        {
            Text = text, AutoSize = true, Dock = DockStyle.Fill, BackColor = Color.Transparent, UseMnemonic = false
        };

        private sealed class DetailsCard(bool exists) : TableLayoutPanel
        {
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                base.OnPaintBackground(e);
                if (SystemInformation.HighContrast || Width < 2 || Height < 2)
                    return;
                Color status = exists ? DesktopTheme.Success : DesktopTheme.Error;
                using var fill = new SolidBrush(DesktopTheme.Mix(DesktopTheme.Surface, status, .09f));
                using var border = new Pen(DesktopTheme.Mix(DesktopTheme.Border, status, .24f));
                var radius = new Size(LogicalToDeviceUnits(10), LogicalToDeviceUnits(10));
                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                GraphicsState state = e.Graphics.Save();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillRoundedRectangle(fill, bounds, radius);
                e.Graphics.DrawRoundedRectangle(border, bounds, radius);
                e.Graphics.Restore(state);
            }
        }
    }
}
