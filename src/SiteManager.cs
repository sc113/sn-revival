using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace sweepnet
{
    public partial class SiteManager : ResizableWindow
    {
        private readonly string selectedProject;

        public static string T(string s) { return s.T(); }

        public SiteManager() : this(null) => SiteManagerClass.LoadFromSettings();

        internal SiteManager(string selectedProject)
        {
            this.selectedProject = selectedProject;
            InitializeLayout();
        }

        private void SiteManager_Load(object sender, EventArgs e)
        {
            UpdateGridSpacing();
            foreach (var project in SiteManagerClass.table.Cast<DictionaryEntry>()
                .OrderBy(project => (string)project.Key, StringComparer.OrdinalIgnoreCase))
            {
                int row = projectGrid.Rows.Add(project.Key, project.Value);
                if (Equals(project.Key, selectedProject))
                    projectGrid.CurrentCell = projectGrid[0, row];
            }
            removeProjectButton.Enabled = projectGrid.CurrentRow != null;
            ActiveControl = projectGrid;
        }

        private void SaveProjects(object sender, EventArgs e)
        {
            if (!projectGrid.EndEdit())
                return;

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DataGridViewRow row in projectGrid.Rows)
            {
                string name = row.Cells[0].Value as string;
                string address = row.Cells[1].Value as string;
                bool noName = string.IsNullOrWhiteSpace(name);
                bool noAddress = string.IsNullOrWhiteSpace(address);
                if (noName && noAddress)
                    continue;
                if (noName || noAddress)
                {
                    EditProblemCell(row.Cells[noName ? 0 : 1], "Enter both a name and a wiki address.");
                    return;
                }
                if (!entries.TryAdd(name, address))
                {
                    EditProblemCell(row.Cells[0], "There must be no duplicated names!");
                    return;
                }
            }

            SiteManagerClass.table.Clear();
            foreach (var project in entries)
                SiteManagerClass.table.Add(project.Key, project.Value);
            SiteManagerClass.SaveToSettings();
            DialogResult = DialogResult.OK;
            Close();
        }

        private void EditProblemCell(DataGridViewCell cell, string message)
        {
            MessageBox.Show(this, T(message), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            projectGrid.CurrentCell = cell;
            projectGrid.Focus();
            projectGrid.BeginEdit(selectAll: true);
        }

        private void AddProject()
        {
            if (!projectGrid.EndEdit())
                return;
            int row = projectGrid.Rows.Add();
            projectGrid.CurrentCell = projectGrid[0, row];
            projectGrid.Focus();
            projectGrid.BeginEdit(selectAll: false);
        }

        private void SelectRowForMenu(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && e.ColumnIndex >= 0 && e.RowIndex >= 0)
                projectGrid.CurrentCell = projectGrid[e.ColumnIndex, e.RowIndex];
        }

        private void RemoveProject(object sender, EventArgs e)
        {
            if (!projectGrid.EndEdit() || projectGrid.CurrentRow is not { } row)
                return;
            var result = MessageBox.Show(this, T("Do you really want to remove this entry?"), T("Warning"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
                projectGrid.Rows.Remove(row);
        }
    }

    public static class SiteManagerClass
    {
        public static Hashtable table = new Hashtable();

        public static Hashtable review_summaries = new Hashtable();
        public static Hashtable rollback_summaries = new Hashtable();

        public static string current = "";

        public static void LoadFromSettings()
        {
            table.Clear();
            if (!string.IsNullOrEmpty(Properties.Settings.Default.add_names3))
                Tools.StringsToHashTable(table, Properties.Settings.Default.add_names3, Properties.Settings.Default.add_url3);
            review_summaries = Tools.XmlToHashtable(Properties.Settings.Default.add_customreviewsummaries);
            rollback_summaries = Tools.XmlToHashtable(Properties.Settings.Default.add_customrollbacksummaries);
        }

        public static void SaveToSettings()
        {
            if (!Version.single) return;
            String n = Tools._GetHashTableKeys(table), v = Tools._GetHashTableValues(table);
            Properties.Settings.Default.add_names3 = n;
            Properties.Settings.Default.add_url3 = v;
            Properties.Settings.Default.add_customreviewsummaries = Tools.HashtableToXml(review_summaries);
            Properties.Settings.Default.add_customrollbacksummaries = Tools.HashtableToXml(rollback_summaries);
            Properties.Settings.Default.Save();
        }
    }
}
