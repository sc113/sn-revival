using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace sweepnet
{
    internal sealed class TechnicalEditSettingsForm : Form
    {
        private readonly (TechnicalChange Change, CheckBox Box)[] criteria;
        private readonly NumericUpDown maxSymbols;
        private readonly NumericUpDown revisions;

        internal TechnicalEditOptions Options => new(
            criteria.Where(item => item.Box.Checked).Aggregate(TechnicalChange.None, (mask, item) => mask | item.Change),
            (int)maxSymbols.Value, (int)revisions.Value);

        internal TechnicalEditSettingsForm(TechnicalEditOptions options)
        {
            Text = "Configure minor technical edits".T();
            Icon = AppIdentity.Icon;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(420, 350);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            BackColor = DesktopTheme.Background;
            ForeColor = DesktopTheme.Text;
            DesktopTheme.ThemeTitleBar(this);

            var body = DialogLayout.Column(DockStyle.Top);
            body.Padding = new Padding(16);
            body.Controls.Add(DialogLayout.Heading("Minor technical edit"));
            criteria =
            [
                (TechnicalChange.Template, AddCheck("Addition of one template", TechnicalChange.Template)),
                (TechnicalChange.RemoveTemplate, AddCheck("Removal of one template", TechnicalChange.RemoveTemplate)),
                (TechnicalChange.Category, AddCheck("Addition of one category", TechnicalChange.Category)),
                (TechnicalChange.File, AddCheck("Addition of one file", TechnicalChange.File)),
                (TechnicalChange.Wikilinks, AddCheck("Add or change wikilinks without changing text", TechnicalChange.Wikilinks)),
                (TechnicalChange.RemoveLink, AddCheck("Remove wikilinks without changing text", TechnicalChange.RemoveLink)),
                (TechnicalChange.Punctuation, AddCheck("Punctuation changes", TechnicalChange.Punctuation)),
                (TechnicalChange.Symbols, AddCheck("Other symbol changes", TechnicalChange.Symbols))
            ];
            maxSymbols = AddNumber("Maximum changed characters per edit", options.MaxSymbols);
            var note = new Label
            {
                Text = "One replacement counts as one character.".T(), ForeColor = DesktopTheme.Muted,
                AutoSize = true, Margin = new Padding(0, 5, 0, 0)
            };
            body.Controls.Add(note);
            revisions = AddNumber("Maximum pending edits", options.MaxEdits);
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
            criteria[^2].Box.CheckedChanged += (_, _) => UpdateLimit();
            criteria[^1].Box.CheckedChanged += (_, _) => UpdateLimit();
            UpdateLimit();

            void UpdateLimit() => maxSymbols.Enabled = criteria[^2].Box.Checked || criteria[^1].Box.Checked;

            NumericUpDown AddNumber(string caption, int value)
            {
                string text = caption.T();
                var input = new NumericUpDown
                {
                    Minimum = 1, Maximum = int.MaxValue, Value = value, Width = 86,
                    AccessibleName = text, Anchor = AnchorStyles.Left, Margin = Padding.Empty,
                    BackColor = DesktopTheme.Field, ForeColor = DesktopTheme.Text
                };
                var label = new Label
                {
                    Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0)
                };
                var row = DialogLayout.ActionRow(AnchorStyles.Left, label, input);
                row.Margin = new Padding(0, 9, 0, 0);
                body.Controls.Add(row);
                return input;
            }

            CheckBox AddCheck(string caption, TechnicalChange change)
            {
                var box = new DialogCheckBox
                {
                    Text = caption.T(), AutoSize = true, Checked = options.Includes(change),
                    Margin = new Padding(0, 2, 0, 4)
                };
                body.Controls.Add(box);
                return box;
            }
        }
    }
}
