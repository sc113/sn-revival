using System.Drawing;
using System.Windows.Forms;

namespace sweepnet
{
    public sealed class AboutForm : Form
    {
        public AboutForm()
        {
            Text = "About".T();
            Icon = AppIdentity.Icon;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(416, 292);
            BackColor = DesktopTheme.Surface;
            DesktopTheme.ThemeTitleBar(this);
            ForeColor = DesktopTheme.Text;

            var content = new TableLayoutPanel
            {
                ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(24)
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.Controls.Add(new PictureBox { Image = AppIdentity.Badge, Size = new Size(44, 44),
                SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 0, 0, 5) });
            content.Controls.Add(new Label
            {
                Text = $"{Version.GetName()} {Version.GetDisplayVersion()}",
                Font = new Font("Segoe UI", 18, FontStyle.Bold),
                AutoSize = true, Margin = new Padding(0, 0, 0, 8)
            });
            content.Controls.Add(new Label
            {
                Text = "Desktop tool for reviewing edits in MediaWiki (FlaggedRevs).".T(),
                AutoSize = true, MaximumSize = new Size(368, 0), Margin = new Padding(0, 0, 0, 16),
                ForeColor = DesktopTheme.Muted
            });
            content.Controls.Add(Link("Source code on GitHub".T(), "https://github.com/sweep-net-wiki/sweep-net"));
            content.Controls.Add(Link("Википедия:Sweep-Net", "https://ru.wikipedia.org/wiki/Википедия:Sweep-Net"));
            content.Controls.Add(Link("GPL-3.0 or later".T(), "https://www.gnu.org/licenses/gpl-3.0.html"));
            content.Controls.Add(new Label
            {
                Text = string.Join("\n", "Original author — Haffman".T(), "Redesign — Solidest".T(), "Ukrainian translation — Base".T()),
                AutoSize = true, MaximumSize = new Size(368, 0), Margin = new Padding(0, 8, 0, 14),
                ForeColor = DesktopTheme.Muted
            });
            var close = new DialogButton
            {
                Text = "Close".T(), AutoSize = true, MinimumSize = new Size(96, 36),
                Anchor = AnchorStyles.Right, Margin = Padding.Empty, DialogResult = DialogResult.Cancel
            };
            DesktopTheme.StyleButton(close);
            content.Controls.Add(close);
            content.SizeChanged += (_, _) =>
            {
                if (content.Height > 0 && content.Height != ClientSize.Height)
                    ClientSize = new Size(ClientSize.Width, content.Height);
            };
            Controls.Add(content);
            AcceptButton = CancelButton = close;
        }

        private static LinkLabel Link(string title, string url)
        {
            var link = new LinkLabel
            {
                Text = title, LinkColor = DesktopTheme.Accent,
                AutoSize = true, Margin = new Padding(0, 0, 0, 8)
            };
            link.LinkClicked += (_, _) => MainForm.OpenUrl(url);
            return link;
        }
    }
}
