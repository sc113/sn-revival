using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Collections;

namespace sweepnet
{
    public partial class SiteManager : ResizableWindow
    {

        public static string T(string s) { return s.T(); }
        public SiteManager()
        {
            InitializeLayout();
        }

        private void SiteManager_Load(object sender, EventArgs e)
        {
            SiteManagerClass.LoadFromSettings();
            SiteManagerClass.LoadToGrid(dataGridView1);
        }

        private void button1_Click(object sender, EventArgs e)
        {
            if (!dataGridView1.EndEdit())
                return;
            var names = new HashSet<string>();
            foreach (DataGridViewRow row in dataGridView1.Rows)
            {
                if (row.Cells[1].Value is string name && !names.Add(name))
                {
                    MessageBox.Show(this, T("There must be no duplicated names!"), Text);
                    return;
                }
            }
            SiteManagerClass.LoadFromGrid(dataGridView1);
            SiteManagerClass.SaveToSettings();
            this.Close();
        }

        private void dataGridView1_CellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && e.ColumnIndex >= 0 && e.RowIndex >= 0)
            {
                dataGridView1.ClearSelection();
                dataGridView1.CurrentCell = dataGridView1[e.ColumnIndex, e.RowIndex];
            }
            
        }

        private void RemoveProject(object sender, EventArgs e)
        {
            if (dataGridView1.CurrentRow is not { IsNewRow: false } row)
                return;
            var result = MessageBox.Show(this, T("Do you really want to remove this entry?"), T("Warning"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
                dataGridView1.Rows.Remove(row);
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
        
        public static void LoadToGrid(DataGridView d)
        {
            d.Rows.Clear();
            foreach (DictionaryEntry dd in table)
            {
                d.Rows.Add(dd.Value, dd.Key);
            }
        }

        public static void LoadFromGrid(DataGridView d)
        {
            table.Clear();
            foreach (DataGridViewRow dd in d.Rows)
            {
                if (dd.Cells[1].Value is string name && dd.Cells[0].Value is string url)
                    table[name] = url;
            }
        }
    }
}
