using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace sweepnet
{
    internal sealed class TechnicalEditSettingsForm : Form
    {
        private readonly System.Collections.Generic.Dictionary<TechnicalChange, CheckBox> criteria = new();
        private readonly ComboBox templates, categories, files;
        private readonly NumericUpDown maxSymbols;
        private readonly NumericUpDown revisions;

        internal TechnicalEditOptions Options => new(
            criteria.Where(item => item.Value.Checked).Aggregate(TechnicalChange.None, (mask, item) => mask | item.Key),
            (int)maxSymbols.Value, (int)revisions.Value, (int)templates.SelectedItem, (int)categories.SelectedItem, (int)files.SelectedItem);

        internal TechnicalEditSettingsForm(TechnicalEditOptions options)
        {
            Text = "Configure minor technical edits".T();
            Icon = AppIdentity.Icon;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(650, 460);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            BackColor = DesktopTheme.Background;
            ForeColor = DesktopTheme.Text;
            DesktopTheme.ThemeTitleBar(this);

            var body = DialogLayout.Column(DockStyle.Top);
            body.Padding = new Padding(16);
            body.Controls.Add(DialogLayout.Heading("Minor technical edit"));
            var grid = new TableLayoutPanel
            {
                ColumnCount = 4, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty,
                BackColor = DesktopTheme.Surface, Padding = new Padding(6)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
            body.Controls.Add(grid);
            int row = 0;
            Header("Page elements");
            templates = AddRow("Templates", TechnicalChange.Template, TechnicalChange.RemoveTemplate, options.MaxTemplates);
            categories = AddRow("Categories", TechnicalChange.Category, TechnicalChange.RemoveCategory, options.MaxCategories);
            files = AddRow("Files", TechnicalChange.File, TechnicalChange.RemoveFile, options.MaxFiles);
            Header("Text changes");
            AddRow("Wikilinks", TechnicalChange.Wikilinks, TechnicalChange.RemoveLink);
            AddRow("Punctuation", TechnicalChange.Punctuation, TechnicalChange.RemovePunctuation);
            AddRow("Special characters", TechnicalChange.Symbols, TechnicalChange.RemoveSymbols);
            maxSymbols = Number("Maximum changed characters per edit".T(), options.MaxSymbols);
            maxSymbols.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            maxSymbols.Margin = new Padding(4, 3, 4, 3);
            grid.Controls.Add(maxSymbols, 3, row - 2);
            grid.SetRowSpan(maxSymbols, 2);
            var note = new Label
            {
                Text = "Punctuation and special characters share one limit per edit. A replacement counts as one.".T(), ForeColor = DesktopTheme.Muted,
                AutoSize = true, Margin = new Padding(0, 5, 0, 0)
            };
            body.Controls.Add(note);
            revisions = AddNumber("Maximum pending revisions", options.MaxEdits);
            var cancel = DialogLayout.Action("Cancel");
            var save = DialogLayout.Action("Save", primary: true);
            cancel.DialogResult = DialogResult.Cancel;
            save.DialogResult = DialogResult.OK;
            var buttons = DialogLayout.ActionRow(AnchorStyles.Right, cancel, save);
            buttons.Margin = new Padding(0, 14, 0, 0);
            body.Controls.Add(buttons);
            Controls.Add(body);
            Load += (_, _) => ClientSize = new Size(ClientSize.Width, body.Bottom);
            AcceptButton = save;
            CancelButton = cancel;
            foreach (var pair in criteria.Where(pair => (pair.Key & TechnicalChange.Marks) != 0))
                pair.Value.CheckedChanged += (_, _) => UpdateLimit();
            UpdateLimit();

            void UpdateLimit() => maxSymbols.Enabled = criteria.Any(pair =>
                (pair.Key & TechnicalChange.Marks) != 0 && pair.Value.Checked);

            void Header(string caption)
            {
                string[] titles = [caption, "Addition", "Removal", "Limit"];
                for (int col = 0; col < titles.Length; col++)
                {
                    grid.Controls.Add(new Label
                    {
                        Text = titles[col].T(), AutoSize = true, ForeColor = DesktopTheme.Muted,
                        Font = new Font(Font, FontStyle.Bold), Margin = new Padding(2, row == 0 ? 4 : 12, 2, 6),
                        Anchor = col == 0 ? AnchorStyles.Left : AnchorStyles.None
                    }, col, row);
                }
                row++;
            }

            ComboBox AddRow(string caption, TechnicalChange add, TechnicalChange remove, int limit = 0)
            {
                var label = new Label { Text = caption.T(), AutoSize = true, Anchor = AnchorStyles.Left };
                grid.Controls.Add(label, 0, row);
                foreach (var change in new[] { add, remove })
                {
                    var box = new DialogCheckBox
                    {
                        AccessibleName = label.Text + " · " + (change == add ? "Addition" : "Removal").T(),
                        Checked = options.Includes(change), CheckAlign = ContentAlignment.MiddleCenter,
                        Size = new Size(24, 24), Anchor = AnchorStyles.None
                    };
                    criteria.Add(change, box);
                    grid.Controls.Add(box, change == add ? 1 : 2, row);
                }
                ComboBox input = null;
                if (limit > 0)
                {
                    input = new DialogChoice { AccessibleName = label.Text + " · " + "Limit".T() };
                    input.Items.AddRange([1, 2, 3, 4, 5]);
                    input.SelectedItem = limit;
                    input.Dock = DockStyle.Fill;
                    input.Margin = new Padding(4, 3, 4, 3);
                    grid.Controls.Add(input, 3, row);
                    void RefreshLimit() => input.Enabled = criteria[add].Checked || criteria[remove].Checked;
                    criteria[add].CheckedChanged += (_, _) => RefreshLimit();
                    criteria[remove].CheckedChanged += (_, _) => RefreshLimit();
                    RefreshLimit();
                }
                row++;
                return input;
            }

            NumericUpDown Number(string text, int value) => new()
                {
                    Minimum = 1, Maximum = int.MaxValue, Value = value, Width = 86,
                    AccessibleName = text, Anchor = AnchorStyles.Left, Margin = Padding.Empty,
                    BackColor = DesktopTheme.Field, ForeColor = DesktopTheme.Text
                };

            NumericUpDown AddNumber(string caption, int value)
            {
                string text = caption.T();
                var input = Number(text, value);
                var label = new Label
                {
                    Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0)
                };
                var row = DialogLayout.ActionRow(AnchorStyles.Left, label, input);
                row.Margin = new Padding(0, 9, 0, 0);
                body.Controls.Add(row);
                return input;
            }

        }
    }
}
