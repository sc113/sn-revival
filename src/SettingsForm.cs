using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using sweepnet.core;

namespace sweepnet
{
    public partial class SettingsForm : Form
    {
        internal string SelectedLanguage => (language.SelectedItem as Language)?.short_name ?? i18n.CurrentLanguage;
        internal string SelectedProject => project.SelectedItem as string ?? SiteManagerClass.current;
        public SettingsForm() => InitializeLayout();

        private static TabPage CreateShortcutsTab()
        {
            var tab = DialogLayout.Page("Hot Keys");
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, CellBorderStyle = TableLayoutPanelCellBorderStyle.None,
                BackColor = DesktopTheme.Surface
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 78));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            table.Controls.Add(ShortcutCell(T("Action"), true), 0, 0);
            table.Controls.Add(ShortcutCell(T("Key"), true), 1, 0);
            var entries = new (string Action, string Key)[]
            {
                ("Review", "review"),
                ("Next page", "next"),
                ("Revert changes", "revert"),
                ("Scroll the diff", "scroll"),
                ("Show information about the editors", "authors")
            };

            for (int i = 0; i < entries.Length; i++)
            {
                var (action, key) = entries[i];
                table.Controls.Add(ShortcutCell(T(action), false), 0, i + 1);
                Keys code = AllHotKeys.list[key].key;
                Label value = ShortcutCell(code == Keys.Space ? T("Spacebar") : code.ToString(), true);
                value.BackColor = DesktopTheme.Hover;
                value.ForeColor = DesktopTheme.Accent;
                value.TextAlign = ContentAlignment.MiddleCenter;
                table.Controls.Add(value, 1, i + 1);
            }

            tab.Controls.Add(table);
            return tab;
        }

        private static Label ShortcutCell(string text, bool bold) => new()
        {
            Text = text, AutoSize = true, Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 10, bold ? FontStyle.Bold : FontStyle.Regular),
            Padding = new Padding(8, 5, 8, 5), Margin = new Padding(0, 0, 0, 4),
            ForeColor = DesktopTheme.Text, TextAlign = ContentAlignment.MiddleLeft
        };

        public static string T(string s) { return s.T(); }
        private void LoadSettings()
        {
            language.SelectedItem = language.Items.Cast<Language>().FirstOrDefault(item => item.short_name == i18n.CurrentLanguage);
            project.SelectedItem = SiteManagerClass.current;
            //save_password.Checked = (Options.GetOptionInt("save_pass") == 1 ? true : false);
            skip_null.Checked = (Options.GetOptionInt("skip_null") == 1 ? true : false);
            check_links.Checked = (Options.GetOptionInt("check_links") == 1 ? true : false);


            buff1.Text = Options.GetOption("buff1");
            buff2.Text = Options.GetOption("buff2");
            buff3.Text = Options.GetOption("buff3");

            recent_count.Text = Options.GetOption("recent_count");
            
            bool tmp = SiteManagerClass.review_summaries.ContainsKey(SiteManagerClass.current) && !(SiteManagerClass.review_summaries[SiteManagerClass.current].ToString().Equals(""));
            rw_comm.Text =  tmp?SiteManagerClass.review_summaries[SiteManagerClass.current].ToString():Options.GetOption("rw_comm");
            applyonlytotheproject1.Checked = tmp;

            tmp = SiteManagerClass.rollback_summaries.ContainsKey(SiteManagerClass.current) && !(SiteManagerClass.rollback_summaries[SiteManagerClass.current].ToString().Equals(""));
            rj_comm.Text = tmp ? SiteManagerClass.rollback_summaries[SiteManagerClass.current].ToString() : Options.GetOption("rj_comm");
            applyonlytotheproject2.Checked = tmp;

            pd_wait.Text = Options.GetOption("pd_wait");
            diff_style.SelectedIndex = Options.GetOption("diff_style").Equals("") ? 0 : 1;
            auto_scroll.Checked = Options.GetOptionInt("scroll_diff") == 1 ? true : false;
        }

        public void _st(int n)
        {
            tabControl1.SelectedIndex = n;
        }

        private bool CheckSettings()
        {
            if (!Tools.IsNumeric(buff1.Text) || Convert.ToInt32(buff1.Text) < 5 || Convert.ToInt32(buff1.Text) > 480) { _st(1); MessageBox.Show(T("Check the preloading data buffer size!")); return false; } //Неверно введен размер буфера для предзагрузки данных!
            if (!Tools.IsNumeric(buff2.Text) || Convert.ToInt32(buff2.Text) < 5 || Convert.ToInt32(buff2.Text) > 480) { _st(1); MessageBox.Show(T("Check the size of real-time changes buffer!")); return false; } //Неверно введен размер буфера для предзагрузки данных для мониторинга свежих!
            if (!Tools.IsNumeric(buff3.Text) || Convert.ToInt32(buff3.Text) < 3 || Convert.ToInt32(buff3.Text) > 480) { _st(1); MessageBox.Show(T("Check the size of diffs buffer!")); return false; } //Неверно введен размер буфера для предзагрузки диффов!
            if (!Tools.IsNumeric(recent_count.Text) || Convert.ToInt32(recent_count.Text) < 2 || Convert.ToInt32(recent_count.Text) > 10000) { _st(0); MessageBox.Show(T("Check the recent changes number!")); return false; } //Неверно введено количество "свежих" правок!
            if (rw_comm.Text.Length > 60) { _st(1); MessageBox.Show(T("Your custom summary is too long!")); return false; }
            if (rj_comm.Text.Length > 60) { _st(1); MessageBox.Show(T("Your custom summary is too long!")); return false; }

            if (!Tools.IsNumeric(pd_wait.Text) || Convert.ToInt32(pd_wait.Text) < 0 || Convert.ToInt32(pd_wait.Text) > 10000) { _st(2); MessageBox.Show(T("Check the delay length number!")); return false; } //Неверно введен размер задержки после выбора правок!
            
            return true;
        }

        public void SaveSettings()
        {
            Options.SetOption("skip_null", skip_null.Checked ? 1 : 0);

            Options.SetOption("check_links", check_links.Checked ? 1 : 0);


            Options.SetOption("buff1", buff1.Text);
            Options.SetOption("buff2", buff2.Text);
            Options.SetOption("buff3", buff3.Text);

            Options.SetOption("recent_count", recent_count.Text);

            if (applyonlytotheproject1.Checked)
            {
                SiteManagerClass.review_summaries[SiteManagerClass.current] = rw_comm.Text;
            }
            else
            {
                Options.SetOption("rw_comm", rw_comm.Text);
                SiteManagerClass.review_summaries[SiteManagerClass.current] = "";
            }

            if (applyonlytotheproject2.Checked)
            {
                SiteManagerClass.rollback_summaries[SiteManagerClass.current]=rj_comm.Text;
            }
            else
            {
                Options.SetOption("rj_comm", rj_comm.Text);
                SiteManagerClass.rollback_summaries[SiteManagerClass.current] = "";
            }

            SiteManagerClass.SaveToSettings();

            Options.SetOption("pd_wait", pd_wait.Text);
            Options.SetOption("diff_style", diff_style.SelectedIndex == 0 ? "" : "_old");
            Options.SetOption("scroll_diff", auto_scroll.Checked ? 1 : 0);

            Options.SaveOptions();
        }

        private void SettingsForm_Load(object sender, EventArgs e)
        {
            Options.LoadOptions();
            LoadSettings();
        }

        private void save_Click(object sender, EventArgs e)
        {
            if (CheckSettings() == true)
            {
                SaveSettings();
                DialogResult = DialogResult.OK;
            }
        }

    }
}
