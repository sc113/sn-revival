using System.Drawing;
using System.Windows.Forms;

namespace sweepnet
{
    public partial class Editor
    {
        private readonly RichTextBox text = new() { AcceptsTab = true, HideSelection = false, ReadOnly = true };
        private EditorLineNumbers lineNumbers;
        private readonly TextBox textBox1 = new();
        private readonly TextBox comm = new();
        private readonly CheckBox minor = new DialogCheckBox { AutoSize = true };
        private readonly CheckBox review = new DialogCheckBox { AutoSize = true, Checked = true };
        private Button savebutton;
        private Button closebutton;

        private void InitializeLayout()
        {
            SuspendLayout();
            Icon = AppIdentity.Icon;
            Text = "Editor".T();
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(820, 560);
            MinimumSize = new Size(545, 390);

            var layout = DialogLayout.Column(DockStyle.Fill);
            layout.AutoSize = false;
            layout.Padding = new Padding(14, 12, 14, 2);
            foreach (SizeType sizing in new[] { SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize })
                layout.RowStyles.Add(new RowStyle(sizing, sizing == SizeType.Percent ? 100 : 0));
            Controls.Add(layout);

            var lineLabel = new Label { Text = "Line".T(), AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 0, 8, 0) };
            textBox1.AccessibleName = lineLabel.Text;
            textBox1.Width = 72;
            textBox1.Anchor = AnchorStyles.Left;
            textBox1.Margin = new Padding(0, 0, 8, 0);
            textBox1.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter && !text.ReadOnly)
                {
                    e.SuppressKeyPress = true;
                    GoToLine(sender, e);
                }
            };
            Button go = DialogLayout.Action("Go");
            go.MinimumSize = new Size(84, 32);
            go.Margin = Padding.Empty;
            go.Enabled = false;
            text.ReadOnlyChanged += (_, _) => go.Enabled = !text.ReadOnly;
            go.Click += GoToLine;
            var navigation = DialogLayout.ActionRow(AnchorStyles.Left, lineLabel, textBox1, go);
            navigation.Margin = new Padding(0, 0, 0, 10);
            layout.Controls.Add(navigation, 0, 0);

            var surface = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(8) };
            surface.Paint += (_, e) =>
            {
                using var border = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : DesktopTheme.Border);
                e.Graphics.DrawRectangle(border, 0, 0, surface.Width - 1, surface.Height - 1);
            };
            text.AccessibleName = "Wikitext".T();
            text.BorderStyle = BorderStyle.None;
            text.Dock = DockStyle.Fill;
            text.Font = new Font("Consolas", 11);
            text.LinkClicked += text_LinkClicked;
            text.KeyDown += text_KeyDown;
            lineNumbers = new EditorLineNumbers(text);
            surface.Controls.Add(text);
            surface.Controls.Add(lineNumbers);
            layout.Controls.Add(surface, 0, 1);

            var summary = DialogLayout.Column(DockStyle.Top);
            var summaryLabel = new Label { Text = "Summary".T(), AutoSize = true, Margin = new Padding(0, 0, 0, 5) };
            comm.AccessibleName = summaryLabel.Text;
            comm.Margin = Padding.Empty;
            comm.Dock = DockStyle.Top;
            summary.Controls.Add(summaryLabel, 0, 0);
            summary.Controls.Add(comm, 0, 1);
            summary.Controls.Add(SummaryShortcuts.Create(comm, this, layout.Padding.Horizontal), 0, 2);
            layout.Controls.Add(summary, 0, 2);

            minor.Text = "Minor edit".T();
            review.Text = "Review it".T();
            minor.Anchor = review.Anchor = AnchorStyles.Left;
            minor.Margin = new Padding(0, 0, 15, 0);
            review.Margin = Padding.Empty;
            var options = DialogLayout.ActionRow(AnchorStyles.Left, minor, review);

            savebutton = DialogLayout.Action("Save", primary: true);
            savebutton.Enabled = false;
            savebutton.Click += SaveArticle;
            closebutton = DialogLayout.Action("Close");
            closebutton.DialogResult = DialogResult.Cancel;
            closebutton.Margin = Padding.Empty;
            var actions = DialogLayout.ActionRow(AnchorStyles.Right, savebutton, closebutton);

            var footer = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
                Margin = new Padding(0, 12, 0, 0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(options, 0, 0);
            footer.Controls.Add(actions, 1, 0);
            layout.Controls.Add(footer, 0, 3);
            CancelButton = closebutton;
            Load += (_, _) =>
            {
                int minimumWidth = options.GetPreferredSize(Size.Empty).Width + actions.GetPreferredSize(Size.Empty).Width
                    + layout.Padding.Horizontal + Padding.Horizontal + Width - ClientSize.Width + LogicalToDeviceUnits(12);
                MinimumSize = new Size(System.Math.Max(MinimumSize.Width, minimumWidth), MinimumSize.Height);
            };
            Shown += Editor_Shown;

            DesktopTheme.Apply(this);
            DesktopTheme.StyleButton(savebutton, primary: true);
            text.BorderStyle = BorderStyle.None;
            lineNumbers.BackColor = SystemInformation.HighContrast ? SystemColors.Window : DesktopTheme.Background;
            surface.BackColor = text.BackColor;
            ResumeLayout(performLayout: true);
        }
    }
}
