using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace sweepnet
{
    public partial class SiteManager
    {
        private readonly IContainer components = new Container();
        private readonly DataGridView dataGridView1 = new();
        private Button savebutton;
        private Button cancelbutton;

        private void InitializeLayout()
        {
            SuspendLayout();
            Text = T("List of projects");
            Icon = AppIdentity.Icon;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(680, 350);
            MinimumSize = new Size(465, 275);
            MaximizeBox = MinimizeBox = false;

            var layout = DialogLayout.Column(DockStyle.Fill);
            layout.AutoSize = false;
            layout.Padding = new Padding(16, 14, 16, 2);
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var menu = new ContextMenuStrip(components);
            var remove = new ToolStripMenuItem(T("Remove the entry"));
            remove.Click += RemoveProject;
            menu.Items.Add(remove);
            menu.Opening += (_, e) => e.Cancel = dataGridView1.CurrentRow is null or { IsNewRow: true };

            dataGridView1.AccessibleName = Text;
            dataGridView1.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dataGridView1.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dataGridView1.Dock = DockStyle.Fill;
            dataGridView1.Margin = Padding.Empty;
            dataGridView1.RowHeadersWidth = 34;
            dataGridView1.ContextMenuStrip = menu;
            dataGridView1.CellMouseDown += dataGridView1_CellMouseDown;
            dataGridView1.Columns.AddRange(
                new DataGridViewTextBoxColumn { HeaderText = T("URL for API requests (example)"),
                    ToolTipText = "https://ru.wikipedia.org/w/api.php", FillWeight = 70, SortMode = DataGridViewColumnSortMode.NotSortable },
                new DataGridViewTextBoxColumn { HeaderText = T("Name (to be shown in the list)"),
                    FillWeight = 30, SortMode = DataGridViewColumnSortMode.NotSortable });
            layout.Controls.Add(dataGridView1, 0, 0);

            savebutton = DialogLayout.Action("Save", primary: true);
            savebutton.Click += button1_Click;
            cancelbutton = DialogLayout.Action("Close");
            cancelbutton.DialogResult = DialogResult.Cancel;
            cancelbutton.Margin = Padding.Empty;
            var buttons = DialogLayout.ActionRow(AnchorStyles.Right, savebutton, cancelbutton);
            buttons.Margin = new Padding(0, 12, 0, 0);
            layout.Controls.Add(buttons, 0, 1);
            CancelButton = cancelbutton;
            Load += SiteManager_Load;

            DesktopTheme.Apply(this);
            DesktopTheme.Apply(menu);
            DesktopTheme.StyleButton(savebutton, primary: true);
            ResumeLayout(performLayout: true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                components.Dispose();
            base.Dispose(disposing);
        }
    }
}
