using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace sweepnet
{
    partial class SettingsForm
    {
        private readonly DialogTabs tabControl1 = new();
        private readonly TextBox recent_count = new();
        private readonly CheckBox check_links = Check("Grant the ability to check the existence of pages");
        private readonly CheckBox auto_scroll = Check("Authomatically scroll page to the first difference");
        private readonly ComboBox diff_style = new DialogChoice();
        private readonly ComboBox language = new DialogChoice();
        private readonly ComboBox project = new DialogChoice();
        private readonly CheckBox skip_null = Check("Skip articles with no difference between current and stable versions");
        private readonly TextBox rw_comm = new();
        private readonly TextBox rj_comm = new();
        private readonly CheckBox applyonlytotheproject1 = Check("Apply only to this project");
        private readonly CheckBox applyonlytotheproject2 = Check("Apply only to this project");
        private readonly TextBox buff1 = new();
        private readonly TextBox buff2 = new();
        private readonly TextBox buff3 = new();
        private readonly TextBox pd_wait = new();

        private void InitializeLayout()
        {
            SuspendLayout();
            Text = T("Settings");
            Icon = AppIdentity.Icon;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(660, 545);
            MinimumSize = new Size(565, 465);
            MaximizeBox = MinimizeBox = false;
            Padding = new Padding(18, 12, 18, 16);

            var shell = DialogLayout.Column(DockStyle.Fill);
            shell.AutoSize = false;
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(shell);
            shell.Controls.Add(tabControl1, 0, 0);

            var common = AddPage("Common");
            var workspace = Section(common, "Wiki connection");
            language.DisplayMember = nameof(Language.med_name);
            language.Items.AddRange(i18n.GetLanguages());
            project.Items.AddRange(SiteManagerClass.table.Keys.Cast<string>().Order(StringComparer.Ordinal).ToArray());
            workspace.Controls.Add(ValueRow("Project", project));
            var monitoring = Section(common, "Real-time changes");
            monitoring.Controls.Add(ValueRow("Control the state of ", recent_count, "recent edits"));
            var pages = Section(common, "Pages");
            pages.Controls.Add(check_links);
            diff_style.Items.AddRange(T("New///Old").Split("///", StringSplitOptions.None));
            pages.Controls.Add(ValueRow("Diff style", diff_style));
            pages.Controls.Add(auto_scroll);
            Section(common, "Interface settings").Controls.Add(ValueRow("Language", language));

            var details = AddPage("Detailed");
            var reviewing = Section(details, "Reviewing");
            reviewing.Controls.Add(skip_null);
            AddSummary(reviewing, "Review summary (optional)", rw_comm, applyonlytotheproject1);
            AddSummary(reviewing, "Rejection summary ({0} is the revision number)", rj_comm, applyonlytotheproject2);
            var buffers = Section(details, "Buffers");
            buffers.Controls.Add(ValueRow("Preload data for", buff1, T("articles") + " (5–480)"));
            buffers.Controls.Add(ValueRow("In real-time changes mode preload for", buff2, T("articles") + " (5–480)"));
            buffers.Controls.Add(ValueRow("Preload differences for", buff3, T("articles") + " (3–480)"));

            var pro = AddPage("Pro mode");
            var revisions = Section(pro, "Revision list");
            revisions.Controls.Add(ValueRow("Delay between choosing revisions and displaying difference", pd_wait, "(ms, 1s = 1000ms)"));
            tabControl1.TabPages.Add(CreateShortcutsTab());

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2,
                Margin = new Padding(0, 16, 0, 0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var defaults = DialogLayout.Action("Default");
            defaults.Click += (_, _) => { Options.FillDefault(); LoadSettings(); };
            var save = DialogLayout.Action("Save", primary: true);
            save.Click += save_Click;
            var close = DialogLayout.Action("Close");
            close.DialogResult = DialogResult.Cancel;
            var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right, WrapContents = false, Margin = Padding.Empty };
            close.Margin = Padding.Empty;
            actions.Controls.AddRange([save, close]);
            footer.Controls.Add(defaults, 0, 0);
            footer.Controls.Add(actions, 1, 0);
            shell.Controls.Add(footer, 0, 1);
            CancelButton = close;
            Load += SettingsForm_Load;
            DesktopTheme.ThemeTitleBar(this);
            if (!SystemInformation.HighContrast)
            {
                BackColor = DesktopTheme.Background;
                ForeColor = DesktopTheme.Text;
            }
            ResumeLayout(performLayout: true);
        }

        private TableLayoutPanel AddPage(string title)
        {
            var tab = DialogLayout.Page(title);
            var column = DialogLayout.Column(DockStyle.Top);
            tab.Controls.Add(column);
            tabControl1.TabPages.Add(tab);
            return column;
        }

        private static TableLayoutPanel Section(TableLayoutPanel page, string title)
        {
            var section = DialogLayout.Column(DockStyle.Top);
            section.Margin = new Padding(0, 0, 0, 16);
            section.Controls.Add(DialogLayout.Heading(title));
            page.Controls.Add(section);
            return section;
        }

        private static CheckBox Check(string title) => new DialogCheckBox
        {
            Text = T(title), AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 10)
        };

        private static Label FieldLabel(string title) => new()
        {
            Text = T(title), AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0),
            TextAlign = ContentAlignment.MiddleLeft
        };

        private static Control ValueRow(string title, Control input, string unit = null)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3,
                Margin = new Padding(0, 0, 0, 9) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, input is ComboBox ? 150 : 76));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, unit == null ? 0 : 115));
            row.Controls.Add(FieldLabel(title), 0, 0);
            if (input is TextBox text)
                DesktopTheme.StyleInput(text);
            input.Margin = new Padding(0);
            input.Dock = DockStyle.Fill;
            input.AccessibleName = T(title).Trim();
            row.Controls.Add(input, 1, 0);
            if (unit != null)
            {
                var units = FieldLabel(unit);
                units.Margin = new Padding(9, 0, 0, 0);
                row.Controls.Add(units, 2, 0);
            }
            return row;
        }

        private static void AddSummary(TableLayoutPanel group, string title, TextBox input, CheckBox projectOnly)
        {
            var label = FieldLabel(title);
            label.Margin = new Padding(0, 0, 0, 5);
            group.Controls.Add(label);
            DesktopTheme.StyleInput(input);
            input.AccessibleName = label.Text;
            input.Margin = new Padding(0, 0, 0, 5);
            input.Dock = DockStyle.Top;
            group.Controls.Add(input);
            group.Controls.Add(projectOnly);
        }
    }
}
