using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace sweepnet
{
    public partial class SiteManager
    {
        private readonly IContainer components = new Container();
        private readonly DataGridView projectGrid = new();
        private Button addProjectButton;
        private Button removeProjectButton;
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
            ClientSize = new Size(680, 408);
            MinimumSize = new Size(465, 275);
            MaximizeBox = MinimizeBox = false;

            var layout = DialogLayout.Column(DockStyle.Fill);
            layout.AutoSize = false;
            layout.Padding = new Padding(16, 14, 16, 2);
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            addProjectButton = DialogLayout.Action("Add project");
            addProjectButton.Click += (_, _) => AddProject();
            removeProjectButton = DialogLayout.Action("Remove");
            removeProjectButton.AccessibleName = T("Remove the entry");
            removeProjectButton.Click += RemoveProject;
            var editActions = DialogLayout.ActionRow(AnchorStyles.Left, addProjectButton, removeProjectButton);
            editActions.Margin = new Padding(0, 0, 0, 10);
            layout.Controls.Add(editActions, 0, 0);

            var menu = new ContextMenuStrip(components);
            var remove = new ToolStripMenuItem(T("Remove the entry"));
            remove.Click += RemoveProject;
            menu.Items.Add(remove);
            menu.Opening += (_, e) => e.Cancel = projectGrid.CurrentRow == null;

            projectGrid.AccessibleName = Text;
            projectGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            projectGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            projectGrid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            projectGrid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            projectGrid.BorderStyle = BorderStyle.None;
            projectGrid.Dock = DockStyle.Fill;
            projectGrid.RowHeadersVisible = false;
            projectGrid.AllowUserToAddRows = false;
            projectGrid.AllowUserToDeleteRows = false;
            projectGrid.AllowUserToResizeRows = false;
            projectGrid.MultiSelect = false;
            projectGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            projectGrid.ContextMenuStrip = menu;
            projectGrid.CellMouseDown += SelectRowForMenu;
            projectGrid.CurrentCellChanged += (_, _) => removeProjectButton.Enabled = projectGrid.CurrentRow != null;
            projectGrid.EditingControlShowing += (_, e) =>
            {
                if (SystemInformation.HighContrast)
                    return;
                e.CellStyle.BackColor = e.Control.BackColor = DesktopTheme.Field;
                e.CellStyle.ForeColor = e.Control.ForeColor = DesktopTheme.Text;
            };
            projectGrid.Columns.AddRange(
                new DataGridViewTextBoxColumn { HeaderText = T("Project name"), MinimumWidth = 115, FillWeight = 29,
                    SortMode = DataGridViewColumnSortMode.NotSortable },
                new DataGridViewTextBoxColumn { HeaderText = T("Wiki address"), MinimumWidth = 175, FillWeight = 71,
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    ToolTipText = "https://ru.wikipedia.org/\nhttps://ru.wikipedia.org/w/api.php" });
            var frame = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(1) };
            frame.Controls.Add(projectGrid);
            layout.Controls.Add(frame, 0, 1);

            savebutton = DialogLayout.Action("Save", primary: true);
            savebutton.Click += SaveProjects;
            cancelbutton = DialogLayout.Action("Close");
            cancelbutton.DialogResult = DialogResult.Cancel;
            cancelbutton.Margin = Padding.Empty;
            var buttons = DialogLayout.ActionRow(AnchorStyles.Right, savebutton, cancelbutton);
            buttons.Margin = new Padding(0, 12, 0, 0);
            layout.Controls.Add(buttons, 0, 2);
            CancelButton = cancelbutton;
            Load += SiteManager_Load;
            projectGrid.DpiChangedAfterParent += (_, _) => UpdateGridSpacing();

            DesktopTheme.Apply(this);
            DesktopTheme.Apply(menu);
            DesktopTheme.StyleButton(savebutton, primary: true);
            StyleGrid(frame);
            ResumeLayout(performLayout: true);
        }

        private void StyleGrid(Panel frame)
        {
            projectGrid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 10f);
            if (SystemInformation.HighContrast)
            {
                frame.BackColor = SystemColors.WindowFrame;
                return;
            }

            frame.BackColor = DesktopTheme.Border;
            projectGrid.EnableHeadersVisualStyles = false;
            projectGrid.BackgroundColor = DesktopTheme.Surface;
            projectGrid.GridColor = DesktopTheme.Mix(DesktopTheme.Surface, DesktopTheme.Border, .60f);
            projectGrid.DefaultCellStyle.BackColor = DesktopTheme.Surface;
            projectGrid.DefaultCellStyle.ForeColor = DesktopTheme.Text;
            projectGrid.DefaultCellStyle.SelectionBackColor = DesktopTheme.Hover;
            projectGrid.DefaultCellStyle.SelectionForeColor = DesktopTheme.Text;
            projectGrid.AlternatingRowsDefaultCellStyle.BackColor =
                DesktopTheme.Mix(DesktopTheme.Surface, DesktopTheme.Accent, .035f);
            var header = projectGrid.ColumnHeadersDefaultCellStyle;
            header.BackColor = header.SelectionBackColor =
                DesktopTheme.Mix(DesktopTheme.Surface, DesktopTheme.Accent, DesktopTheme.IsDark ? .12f : .07f);
            header.ForeColor = header.SelectionForeColor = DesktopTheme.Text;
            projectGrid.Columns[1].DefaultCellStyle.ForeColor = DesktopTheme.Muted;
        }

        private void UpdateGridSpacing()
        {
            int gap = projectGrid.LogicalToDeviceUnits(11);
            var insets = new Padding(gap, 0, gap, 0);
            projectGrid.ColumnHeadersDefaultCellStyle.Padding = insets;
            projectGrid.DefaultCellStyle.Padding = insets;
            projectGrid.ColumnHeadersHeight = projectGrid.LogicalToDeviceUnits(35);
            int height = projectGrid.LogicalToDeviceUnits(33);
            projectGrid.RowTemplate.Height = height;
            foreach (DataGridViewRow row in projectGrid.Rows)
                row.Height = height;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                components.Dispose();
            base.Dispose(disposing);
        }
    }
}
