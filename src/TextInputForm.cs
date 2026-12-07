using System.Drawing;
using System.Windows.Forms;

namespace sweepnet
{
    public partial class TextInputForm : Form
    {
        public string text => textBox1.Text;
        internal string SummaryText => text.ReplaceLineEndings(" ").Trim();
        public bool successfully => DialogResult == DialogResult.OK;

        public TextInputForm(string title, string defaultText) : this(title, defaultText, null, "OK".T(), "")
        {
        }

        private TextInputForm(string title, string defaultText, string prompt, string action, string placeholder,
            bool multiline = false, bool allowEmpty = false, bool undo = false)
        {
            InitializeComponent();
            Icon = AppIdentity.Icon;
            Text = title;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = multiline ? LogicalToDeviceUnits(new Size(540, 210)) : new Size(440, 140);

            var fields = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(20, 17, 20, 16)
            };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            if (prompt != null)
            {
                fields.Controls.Add(new Label
                {
                    Text = prompt,
                    AutoSize = true,
                    Margin = new Padding(0, 0, 0, 7),
                    Font = new Font(Font, FontStyle.Bold)
                });
            }

            textBox1.Text = defaultText;
            textBox1.PlaceholderText = placeholder;
            textBox1.AccessibleName = prompt ?? title;
            textBox1.Dock = DockStyle.Top;
            textBox1.Margin = Padding.Empty;
            if (multiline)
            {
                textBox1.Multiline = true;
                textBox1.AcceptsReturn = true;
                textBox1.ScrollBars = ScrollBars.Vertical;
                textBox1.Height = LogicalToDeviceUnits(105);
            }
            fields.Controls.Add(textBox1);
            if (multiline)
                fields.Controls.Add(SummaryShortcuts.Create(textBox1, this, fields.Padding.Horizontal, undo));

            button1.Text = action;
            button1.DialogResult = DialogResult.OK;
            bool required = prompt != null && !allowEmpty;
            button1.Enabled = !required || !string.IsNullOrWhiteSpace(defaultText);
            if (required)
                textBox1.TextChanged += (_, _) => button1.Enabled = !string.IsNullOrWhiteSpace(textBox1.Text);

            var cancel = new DialogButton { Text = "Cancel".T(), DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Margin = new Padding(0, 15, 0, 0)
            };
            foreach (Button button in new[] { button1, cancel })
            {
                button.AutoSize = true;
                button.Padding = new Padding(8, 3, 8, 3);
                button.MinimumSize = new Size(96, 34);
                buttons.Controls.Add(button);
            }
            fields.Controls.Add(buttons);
            fields.SizeChanged += (_, _) =>
            {
                if (fields.Height > 0 && fields.Height != ClientSize.Height)
                    ClientSize = new Size(ClientSize.Width, fields.Height);
            };
            Controls.Add(fields);

            AcceptButton = button1;
            CancelButton = cancel;
            ActiveControl = textBox1;
            textBox1.SelectionStart = textBox1.Text.Length;
            DesktopTheme.Apply(this);
            if (!SystemInformation.HighContrast)
                DesktopTheme.StyleButton(button1, primary: true);
        }

        internal static TextInputForm ForPageReview() => new("Open a page for review".T(), "",
            "Page title".T(), "Open page".T(), "Enter a title from the current wiki".T());

        internal static TextInputForm ForEditSummary() =>
            new("Enter a summary".T(), "", "Summary".T(), "Apply changes".T(), "", multiline: true, allowEmpty: true);

        internal static TextInputForm ForUndo(long baseRevision) => new("Undo the edit".T(), "",
            CoreOperations.FormatUndoSummary(baseRevision), "Undo the edit".T(),
            "Optional reason".T(), multiline: true, allowEmpty: true, undo: true);
    }
}
