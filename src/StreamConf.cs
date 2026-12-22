using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace sweepnet
{
    public sealed class StreamConf : Form
    {
        private readonly DialogTabs modes = new();
        private readonly ToolTip sourceHints = new();
        private readonly Dictionary<int, RadioButton> pendingChoices = new();
        private readonly Dictionary<int, RadioButton> unreviewedChoices = new();
        private int pendingSource;
        private int preferredDirection;
        private int unreviewedSource;
        private readonly DialogInfoButton directionInfo;
        private TechnicalEditOptions technicalRules = StreamConfig.TechnicalEditFilter;
        private readonly Button technicalSettings;
        private readonly ComboBox contribution = Choice();
        private readonly ComboBox direction = Choice();
        private readonly TextBox pendingDate = new();
        private readonly TextBox category = new();
        private readonly ComboBox wikiProject = Choice();
        private readonly Label wikiProjectStatus = Label("");
        private readonly CoreOperations connection;
        private readonly CancellationTokenSource projectLookupCancellation = new();
        private bool loadingWikiProjects;
        private readonly TextBox startPage = new();
        private readonly TextBox contributor = new();
        private readonly ContributionPicker contributorPicker;
        private readonly TextBox contributionDate = new();
        private readonly TextBox pages = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
        private readonly CheckBox[] namespaces = new[]
        {
            Check("Main namespace"), Check("Files"), Check("Templates"), Check("Categories")
        };
        private readonly CheckBox otherProjectNamespaces = Check("Other namespaces");
        private static readonly string[] NamespaceIds = { "0", "6", "10", "14" };
        private readonly CheckBox articles = Check("Regular pages");
        private readonly CheckBox redirects = Check("Redirects");
        private readonly CheckBox unreviewedPages = Check("Unreviewed pages");
        private readonly CheckBox pendingDiffs = Check("Changes to reviewed pages");
        private readonly TextBox maxDiff = new();
        private readonly TextBox firstDays = new();
        private readonly TextBox latestDays = new();
        private readonly TextBox minPending = new();
        private readonly TextBox maxPending = new();
        private readonly Label error = new() { AutoSize = true, ForeColor = DesktopTheme.Error, Dock = DockStyle.Fill };

        private readonly TableLayoutPanel pendingDateField;
        private readonly TableLayoutPanel categoryField;
        private readonly TableLayoutPanel wikiProjectField;
        private readonly TableLayoutPanel startPageField;
        private readonly TableLayoutPanel contributionDateField;
        private readonly TableLayoutPanel pageTypes;
        private readonly TableLayoutPanel reviewTypes;
        private readonly TableLayoutPanel sortDirection;

        public StreamConf() : this(SiteManagerClass.current == "ru.wiki") { }

        internal StreamConf(bool hasDisambiguation) : this(hasDisambiguation, null) { }

        internal StreamConf(bool hasDisambiguation, CoreOperations connection, bool guideStart = false)
        {
            this.connection = connection;
            SuspendLayout();
            Text = "Stream configuration".T();
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1000, 692);
            MinimumSize = new Size(814, 470);
            Icon = AppIdentity.Icon;
            BackColor = DesktopTheme.Background;
            DesktopTheme.ThemeTitleBar(this);
            ForeColor = DesktopTheme.Text;

            var shell = DialogLayout.Column(DockStyle.Fill);
            shell.Padding = new Padding(16);
            shell.AutoSize = false;
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(shell);

            var content = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Margin = Padding.Empty };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
            shell.Controls.Add(content, 0, 0);
            modes.Margin = new Padding(0, 0, 16, 0);
            content.Controls.Add(modes, 0, 0);

            TabPage recentTab = NewTab("Fresh");
            var recentBody = DialogLayout.Column(DockStyle.Top);
            recentTab.Controls.Add(recentBody);
            recentBody.Controls.Add(DialogLayout.Heading("Recent edits"));
            recentBody.Controls.Add(Hint("Follow new edits as they appear. Pause or refresh the feed from the main window."));

            TabPage pendingTab = NewTab("Re-review");
            var pendingBody = DialogLayout.Column(DockStyle.Top);
            pendingTab.Controls.Add(pendingBody);
            pendingBody.Controls.Add(DialogLayout.Heading("Pending review"));
            pendingBody.Controls.Add(Hint("These pages have a reviewed version and newer changes waiting for review."));
            var order = PendingGroup("Order",
                (0, "Newest first", "Start with the pages that have been waiting for review the shortest time."),
                (1, "Oldest first", "Start with the pages that have been waiting for review the longest time."),
                (2, "From a date", "Start at the specified date and time in UTC."),
                (4, "Random position", "Start at a random point among the pending edits."));
            pendingBody.Controls.Add(order);
            pendingDate.PlaceholderText = "23.11.2026 14:30";
            pendingDateField = Field("Date and time (UTC)", pendingDate);
            pendingDateField.Margin = new Padding(0, 5, 0, 0);
            order.Controls.Add(pendingDateField);

            var subsets = new List<(int, string, string)>
            {
                (3, "From your watchlist", "Show only pending pages on your watchlist."),
                (5, "From a category", "Show only pending pages in the specified category.")
            };
            if (hasDisambiguation)
                subsets.Add((StreamConfig.PendingDisambiguation, "Disambiguation pages", "Show pending disambiguation pages from this wiki's category."));
            if (connection?.mysite.IsRussianWikipedia ?? hasDisambiguation)
                subsets.Add((StreamConfig.PendingWikiProject, "WikiProject article", "Show pending articles of the chosen Russian Wikipedia project."));
            if ((connection?.mysite.IsRussianWikipedia ?? hasDisambiguation) || connection?.mysite.IsUkrainianWikipedia == true)
                subsets.Add((StreamConfig.PendingStabilized, "Stabilized pages", "Show stabilized pages with pending edits in this wiki."));
            var pagesGroup = PendingGroup("Page selection", subsets.ToArray());
            pendingBody.Controls.Add(pagesGroup);
            categoryField = Field("Category name", category, "Enter the name without the category prefix.");
            categoryField.Margin = new Padding(0, 5, 0, 0);
            pagesGroup.Controls.Add(categoryField);
            wikiProjectField = Field("WikiProject", wikiProject);
            wikiProjectField.Margin = new Padding(0, 5, 0, 0);
            wikiProjectStatus.ForeColor = DesktopTheme.Muted;
            wikiProjectStatus.Visible = false;
            wikiProjectField.Controls.Add(wikiProjectStatus);
            wikiProject.Enabled = false;
            string prefix = "";
            long lastKey = 0;
            wikiProject.DropDown += (_, _) => prefix = "";
            wikiProject.LostFocus += (_, _) => prefix = "";
            wikiProject.KeyPress += (_, e) =>
            {
                if (char.IsControl(e.KeyChar)) return;
                e.Handled = true;
                long now = Environment.TickCount64;
                if (now - lastKey > 1500) prefix = "";
                lastKey = now;
                string candidate = prefix + e.KeyChar;
                int match = wikiProject.FindString(candidate, -1);
                if (match < 0) return;
                prefix = candidate;
                wikiProject.SelectedIndex = match;
            };
            pagesGroup.Controls.Add(wikiProjectField);

            var change = PendingGroup("Pending edit criteria", (StreamConfig.PendingMarkupAddition, "Minor technical edit",
                "Each pending edit must match the selected criteria within the edit limit."));
            RadioButton technicalChoice = pendingChoices[StreamConfig.PendingMarkupAddition];
            technicalChoice.Margin = new Padding(0, 0, 0, 5);
            var changeButtons = (TableLayoutPanel)technicalChoice.Parent;
            changeButtons.ColumnCount = 2;
            changeButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            technicalSettings = new Button
            {
                AccessibleName = "Configure minor technical edits".T(), Size = new Size(34, 32),
                Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 0, 5)
            };
            DesktopTheme.StyleButton(technicalSettings);
            technicalSettings.Paint += (_, e) => DesktopTheme.DrawFeedIcon(e.Graphics, technicalSettings.ClientRectangle,
                FeedIcon.Gear, technicalSettings.ForeColor);
            sourceHints.SetToolTip(technicalSettings, technicalSettings.AccessibleName);
            technicalSettings.Click += (_, _) =>
            {
                using var settings = new TechnicalEditSettingsForm(technicalRules);
                if (settings.ShowDialog(this) == DialogResult.OK)
                    technicalRules = settings.Options;
            };
            changeButtons.Controls.Add(technicalSettings, 1, 0);
            pendingBody.Controls.Add(change);

            TabPage newTab = NewTab("Never reviewed");
            var newBody = DialogLayout.Column(DockStyle.Top);
            newTab.Controls.Add(newBody);
            newBody.Controls.Add(DialogLayout.Heading("Unreviewed pages"));
            newBody.Controls.Add(Hint("These pages have no reviewed version yet."));
            var startGroup = SourceGroup("Start of the list", unreviewedChoices, SelectUnreviewedSource,
                (0, "Alphabetically", "These pages have no reviewed version yet."),
                (1, "Starting from a page", "Page title"));
            newBody.Controls.Add(startGroup);
            startPageField = Field("Page title", startPage);
            startGroup.Controls.Add(startPageField);

            TabPage listTab = NewTab("List");
            var listBody = DialogLayout.Column(DockStyle.Fill);
            listBody.AutoSize = false;
            listBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            listBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            listBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            listBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            listTab.Controls.Add(listBody);
            listBody.Controls.Add(DialogLayout.Heading("Page list"), 0, 0);
            listBody.Controls.Add(Hint("Enter a list of pages you want to work with (page per line)."), 0, 1);
            pages.Dock = DockStyle.Fill;
            pages.Margin = new Padding(0, 0, 0, 10);
            pages.AccessibleName = "Page list".T();
            listBody.Controls.Add(pages, 0, 2);
            var fileButtons = ButtonRow(FlowDirection.LeftToRight);
            var open = DialogLayout.Action("Open text file");
            var export = DialogLayout.Action("Save as text file");
            open.Click += (_, _) => OpenList();
            export.Click += (_, _) => SaveList();
            fileButtons.Controls.Add(open);
            fileButtons.Controls.Add(export);
            listBody.Controls.Add(fileButtons, 0, 3);

            TabPage userTab = NewTab("Contributions");
            userTab.AutoScroll = false;
            userTab.Padding = new Padding(18, 14, 18, 12);
            var userBody = DialogLayout.Column(DockStyle.Fill);
            userBody.AutoSize = false;
            for (int i = 0; i < 3; i++)
                userBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            userBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            userTab.Controls.Add(userBody);
            userBody.Controls.Add(DialogLayout.Heading("User's contributions"));
            contributorPicker = new ContributionPicker(contributor, connection);
            userBody.Controls.Add(contributorPicker);
            AddChoices(contribution, "Full contribution", "Starting from a date (UTC)");
            var periodRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty };
            periodRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            periodRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            periodRow.Controls.Add(Field("Period", contribution), 0, 0);
            contributionDate.PlaceholderText = pendingDate.PlaceholderText;
            contributionDateField = Field("Date and time (UTC)", contributionDate);
            contributionDateField.Margin = new Padding(10, 0, 0, 8);
            periodRow.Controls.Add(contributionDateField, 1, 0);
            userBody.Controls.Add(periodRow);
            userBody.Controls.Add(contributorPicker.CreateRankings());

            var filterScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = DesktopTheme.Surface, Margin = Padding.Empty };
            content.Controls.Add(filterScroll, 1, 0);
            void AlignFilters()
            {
                var margin = new Padding(0, modes.DisplayRectangle.Top, 0, modes.Height - modes.DisplayRectangle.Bottom);
                if (filterScroll.Margin != margin)
                    filterScroll.Margin = margin;
            }
            modes.Layout += (_, _) => AlignFilters();
            Shown += (_, _) => AlignFilters();
            var filters = DialogLayout.Column(DockStyle.Top);
            filters.Padding = new Padding(12, 10, 12, 4);
            filterScroll.Controls.Add(filters);
            filters.Controls.Add(DialogLayout.Heading("Filters"));
            var namespaceGroup = DialogLayout.Column(DockStyle.Top);
            namespaceGroup.Margin = new Padding(0, 0, 0, 14);
            namespaceGroup.Controls.Add(Label("Namespaces"));
            var namespaceGrid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Top, Margin = Padding.Empty };
            namespaceGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            namespaceGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int i = 0; i < namespaces.Length; i++)
                namespaceGrid.Controls.Add(namespaces[i], i % 2, i / 2);
            namespaceGroup.Controls.Add(namespaceGrid);
            namespaceGroup.Controls.Add(otherProjectNamespaces);
            filters.Controls.Add(namespaceGroup);

            pageTypes = Group("Page types", articles, redirects);
            filters.Controls.Add(pageTypes);
            reviewTypes = Group("Show in the feed", unreviewedPages, pendingDiffs);
            filters.Controls.Add(reviewTypes);
            maxDiff.PlaceholderText = "0";
            var diffSize = Field("Maximum diff size (bytes)", maxDiff);
            AddInfoHint(diffSize, "0 means no limit.");
            if (diffSize.GetControlFromPosition(0, 0).PreferredSize.Width <= 186)
                AlignNumber(diffSize, maxDiff);
            else
            {
                maxDiff.Dock = DockStyle.None;
                maxDiff.Anchor = AnchorStyles.Right;
                maxDiff.Width = 72;
                maxDiff.TextAlign = HorizontalAlignment.Right;
            }
            filters.Controls.Add(diffSize);
            TableLayoutPanel Limits(string title, string first, TextBox low, string last, TextBox high)
            {
                var rows = DialogLayout.Column(DockStyle.Top);
                foreach (var (caption, input) in new[] { (first, low), (last, high) })
                {
                    var line = Field(caption, input);
                    line.Margin = new Padding(0, 1, 0, 2);
                    rows.Controls.Add(line);
                    AlignNumber(line, input);
                }
                var group = Group(title, rows);
                AddInfoHint(group, "0 means no limit for that bound.");
                return group;
            }
            filters.Controls.Add(Limits("Pending revisions", "Minimum", minPending, "Maximum", maxPending));
            filters.Controls.Add(Limits("Max age in days", "First pending edit", firstDays, "Latest edit", latestDays));
            direction.SelectedIndexChanged += DirectionChanged;
            sortDirection = Field("Direction", direction);
            directionInfo = AddInfoHint(sortDirection, "Older starts with recent changes. Newer starts with old changes.");
            filters.Controls.Add(sortDirection);
            foreach (TableLayoutPanel group in filters.Controls.OfType<TableLayoutPanel>())
            {
                group.Margin = new Padding(0, 0, 0, 8);
                if (group.GetControlFromPosition(0, 0) is Label title)
                    title.Font = new Font(Font, FontStyle.Bold);
            }

            error.Margin = new Padding(0, 8, 0, 0);
            error.Visible = false;
            shell.Controls.Add(error, 0, 1);
            var buttons = ButtonRow(FlowDirection.RightToLeft);
            buttons.Margin = new Padding(0, 14, 0, 0);
            var apply = DialogLayout.Action("Start feed", primary: true, guided: guideStart);
            var close = DialogLayout.Action("Close");
            close.DialogResult = DialogResult.Cancel;
            apply.Click += (_, _) => Apply();
            buttons.Controls.Add(apply);
            buttons.Controls.Add(close);
            shell.Controls.Add(buttons, 0, 2);
            CancelButton = close;

            int sourceWidth = pendingChoices.Values.Concat(unreviewedChoices.Values).Max(button => button.PreferredSize.Width);
            foreach (RadioButton button in pendingChoices.Values.Concat(unreviewedChoices.Values))
                button.MinimumSize = new Size(sourceWidth, button.MinimumSize.Height);
            LoadConfig();
            modes.SelectedIndexChanged += (_, _) => UpdateFields();
            Shown += (_, _) => { contributorPicker.ShowChips(); LoadWikiProjects(); };
            contribution.SelectedIndexChanged += (_, _) => UpdateFields();
            UpdateFields();
            foreach (var input in new[] { pendingDate, category, startPage, contributor, contributionDate, pages, maxDiff, minPending, maxPending, firstDays, latestDays })
                DesktopTheme.StyleInput(input);
            ResumeLayout(performLayout: true);
        }

        private WorkMode Mode => (WorkMode)modes.SelectedIndex;

        private TableLayoutPanel PendingGroup(string title, params (int Id, string Label, string Hint)[] choices) =>
            SourceGroup(title, pendingChoices, SelectPendingSource, choices);

        private TableLayoutPanel SourceGroup(string title, Dictionary<int, RadioButton> items, Action<int> select,
            params (int Id, string Label, string Hint)[] choices)
        {
            int columns = choices.Length == 1 ? 1 : 2;
            var grid = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left,
                ColumnCount = columns, Margin = Padding.Empty
            };
            for (int column = 0; column < columns; column++)
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int index = 0; index < choices.Length; index++)
            {
                var (id, label, hint) = choices[index];
                var button = new RadioButton
                {
                    Text = label.T(), AutoSize = true, AutoCheck = false, Appearance = Appearance.Button,
                    TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(9, 0, 9, 0),
                    MinimumSize = new Size(0, 32), Margin = new Padding(0, 0, 6, 5),
                    Anchor = AnchorStyles.Left, AccessibleDescription = hint.T()
                };
                if (!SystemInformation.HighContrast)
                {
                    button.UseVisualStyleBackColor = false;
                    button.FlatStyle = FlatStyle.Flat;
                }
                button.Click += (_, _) =>
                {
                    select(id);
                    UpdateFields();
                };
                sourceHints.SetToolTip(button, button.AccessibleDescription);
                grid.Controls.Add(button, index % columns, index / columns);
                items.Add(id, button);
            }
            var group = Group(title, grid);
            group.Padding = new Padding(10, 5, 6, 3);
            group.Margin = new Padding(0, 0, 0, 9);
            if (!SystemInformation.HighContrast)
                group.BackColor = DesktopTheme.Mix(DesktopTheme.Surface, DesktopTheme.Accent, .045f);
            var heading = (Label)group.Controls[0];
            heading.Font = new Font(Font, FontStyle.Bold);
            if (columns > 1)
            {
                var buttons = grid.Controls.OfType<RadioButton>().ToArray();
                group.SizeChanged += (_, _) => ArrangeButtons();
                group.DpiChangedAfterParent += (_, _) => ArrangeButtons();

                void ArrangeButtons()
                {
                    int columnWidth = buttons.Max(button => button.PreferredSize.Width + button.Margin.Horizontal);
                    int fit = group.ClientSize.Width - group.Padding.Horizontal >= 2 * columnWidth ? 2 : 1;
                    if (grid.ColumnCount == fit)
                        return;

                    grid.SuspendLayout();
                    grid.ColumnCount = fit;
                    for (int index = 0; index < buttons.Length; index++)
                        grid.SetCellPosition(buttons[index], new TableLayoutPanelCellPosition(index % fit, index / fit));
                    grid.ResumeLayout(performLayout: true);
                }
            }
            return group;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                projectLookupCancellation.Cancel();
                projectLookupCancellation.Dispose();
                sourceHints.Dispose();
            }
            base.Dispose(disposing);
        }

        private void SelectPendingSource(int id)
        {
            pendingSource = id;
            StyleSourceOptions(pendingChoices, id);
        }

        private void SelectUnreviewedSource(int id)
        {
            unreviewedSource = id;
            StyleSourceOptions(unreviewedChoices, id);
        }

        private static void StyleSourceOptions(Dictionary<int, RadioButton> choices, int id)
        {
            foreach (var (choice, button) in choices)
            {
                button.Checked = choice == id;
                if (SystemInformation.HighContrast)
                    continue;
                Color fill = button.Checked ? DesktopTheme.AccentFill : DesktopTheme.Surface;
                button.BackColor = button.FlatAppearance.CheckedBackColor = fill;
                button.ForeColor = button.Checked ? Color.White : DesktopTheme.Text;
                button.FlatAppearance.BorderColor = button.Checked ? DesktopTheme.Accent : DesktopTheme.Border;
                button.FlatAppearance.MouseOverBackColor = button.Checked ? DesktopTheme.AccentHover : DesktopTheme.Hover;
                button.FlatAppearance.MouseDownBackColor = button.Checked ? DesktopTheme.AccentHover : DesktopTheme.Hover;
            }
        }

        private static ComboBox Choice() => new DialogChoice();

        private static CheckBox Check(string text) => new() { AutoSize = true, Text = text.T(), Margin = new Padding(0, 2, 4, 3) };

        private static Label Label(string text) => new()
        {
            Text = text.T(), AutoSize = true, MaximumSize = new Size(488, 0), Margin = new Padding(0, 0, 0, 4)
        };

        private static Label Hint(string text)
        {
            Label label = Label(text);
            label.ForeColor = DesktopTheme.Muted;
            label.Margin = new Padding(0, 0, 0, 14);
            return label;
        }

        private void DirectionChanged(object sender, EventArgs e)
        {
            preferredDirection = direction.SelectedIndex;
            if (Mode == WorkMode.DatedArticles && pendingSource is 0 or 1)
                SelectPendingSource(preferredDirection);
        }

        private void UpdateDirectionHint()
        {
            int source = Mode == WorkMode.DatedArticles ? pendingSource : -1;
            bool technical = source == StreamConfig.PendingMarkupAddition;
            bool bySource = source is StreamConfig.PendingWikiProject or StreamConfig.PendingStabilized;
            string title = (technical ? "Order" : "Direction").T();
            directionInfo.Parent.Controls.OfType<Label>().Single().Text = title;
            directionInfo.AccessibleName = title;
            direction.SelectedIndexChanged -= DirectionChanged;
            direction.Items.Clear();
            if (technical)
                AddChoices(direction, "Oldest first", "Newest first");
            else
                AddChoices(direction, "Older", "Newer");
            if (bySource || source == 2)
                AddChoices(direction, !bySource ? "Longer time span" :
                    source == StreamConfig.PendingWikiProject ? "Article category order" : "Stabilization list order");
            direction.SelectedIndex = source is 0 or 1 ? source :
                preferredDirection < direction.Items.Count ? preferredDirection : technical ? 1 : 0;
            direction.SelectedIndexChanged += DirectionChanged;

            string order = technical ? "Order is based on the first pending edit." :
                source == 2 || Mode == WorkMode.Contribution && contribution.SelectedIndex == 1
                    ? "From the selected date, go back or forward."
                    : "Older starts with recent changes. Newer starts with old changes.";
            string hint = order.T();
            if (bySource)
                hint += Environment.NewLine + (source == StreamConfig.PendingWikiProject
                    ? "Without date sorting, pages follow the project category."
                    : "Without date sorting, pages follow the stabilization list.").T();
            else if (source == 2)
                hint += Environment.NewLine + "Longer time span goes toward the more distant end of the range.".T();
            directionInfo.AccessibleDescription = direction.AccessibleDescription = hint;
            sourceHints.SetToolTip(directionInfo, hint);
            sourceHints.SetToolTip(direction, hint);
        }

        private DialogInfoButton AddInfoHint(TableLayoutPanel group, string text)
        {
            var heading = (Label)group.GetControlFromPosition(0, 0);
            group.Controls.Remove(heading);
            heading.Anchor = AnchorStyles.Left;
            heading.Margin = new Padding(0, 0, 2, 0);
            string hint = text.T();
            var info = new DialogInfoButton
            {
                AccessibleName = heading.Text,
                AccessibleDescription = hint
            };
            sourceHints.SetToolTip(info, hint);
            info.Click += (_, _) => sourceHints.Show(info.AccessibleDescription, info, 0, info.Height, 10000);
            info.LostFocus += (_, _) => sourceHints.Hide(info);
            var row = DialogLayout.ActionRow(AnchorStyles.Left, heading, info);
            row.Margin = new Padding(0, 0, 0, 4);
            group.Controls.Add(row, 0, 0);
            return info;
        }

        private static void AlignNumber(TableLayoutPanel line, TextBox input)
        {
            var caption = line.GetControlFromPosition(0, 0);
            caption.Anchor = AnchorStyles.Left;
            caption.Margin = Padding.Empty;
            line.ColumnCount = 2;
            line.ColumnStyles.Clear();
            line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
            line.SetCellPosition(input, new TableLayoutPanelCellPosition(1, 0));
            input.TextAlign = HorizontalAlignment.Right;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(Width, area.Width - 16), Math.Min(Height, area.Height - 16));
            CenterToParent();
        }

        private static TableLayoutPanel Field(string title, Control input, string hint = null)
        {
            var field = Group(title, input);
            input.Dock = DockStyle.Top;
            input.Margin = new Padding(0, 0, 0, 1);
            input.AccessibleName = title.T();
            if (hint != null)
            {
                Label help = Hint(hint);
                help.Margin = new Padding(0, 5, 0, 0);
                field.Controls.Add(help);
            }
            return field;
        }

        private static TableLayoutPanel Group(string title, params Control[] inputs)
        {
            var group = DialogLayout.Column(DockStyle.Top);
            group.Margin = new Padding(0, 0, 0, 14);
            group.Controls.Add(Label(title));
            foreach (Control input in inputs)
                group.Controls.Add(input);
            return group;
        }

        private TabPage NewTab(string title)
        {
            TabPage page = DialogLayout.Page(title);
            modes.TabPages.Add(page);
            return page;
        }

        private static FlowLayoutPanel ButtonRow(FlowDirection flow) => new()
        {
            AutoSize = true, Dock = DockStyle.Fill, FlowDirection = flow, WrapContents = false, Margin = Padding.Empty
        };

        private static void AddChoices(ComboBox box, params string[] values) => box.Items.AddRange(values.Select(v => v.T()).ToArray());

        private void LoadConfig()
        {
            modes.SelectedIndex = Math.Clamp(StreamConfig.GetMode(), 0, modes.TabCount - 1);
            string[] savedNamespaces = StreamConfig.GetNamespaces().Split('|');
            for (int i = 0; i < namespaces.Length; i++)
                namespaces[i].Checked = savedNamespaces.Contains(NamespaceIds[i]);
            articles.Checked = StreamConfig.GetOptionInt("art") == 1;
            redirects.Checked = StreamConfig.GetOptionInt("redir") == 1;
            maxDiff.Text = StreamConfig.GetOption("max_diff");
            firstDays.Text = StreamConfig.EditAges.FirstDays.ToString(CultureInfo.InvariantCulture);
            latestDays.Text = StreamConfig.EditAges.LatestDays.ToString(CultureInfo.InvariantCulture);
            minPending.Text = StreamConfig.PendingRevisions.Min.ToString(CultureInfo.InvariantCulture);
            maxPending.Text = StreamConfig.PendingRevisions.Max.ToString(CultureInfo.InvariantCulture);
            preferredDirection = StreamConfig.GetDirection() switch { "newer" => 1, "auto" when StreamConfig.GetOption("dir") != "" => 2, _ => 0 };
            bool fixedReviewMode = Mode is WorkMode.DatedArticles or WorkMode.UnreviewedArticles;
            unreviewedPages.Checked = fixedReviewMode || StreamConfig.IsArticlesEnabled();
            pendingDiffs.Checked = fixedReviewMode || StreamConfig.IsDiffsEnabled();
            int savedPendingSource = StreamConfig.GetSubmode_1();
            SelectPendingSource(pendingChoices.ContainsKey(savedPendingSource) ? savedPendingSource : 0);
            pendingDate.Text = StreamConfig.GetStart_1();
            category.Text = StreamConfig.GetParamCategory();
            otherProjectNamespaces.Checked = StreamConfig.GetOptionInt("wiki_project_other_ns") == 1;
            SelectUnreviewedSource(Math.Clamp(StreamConfig.GetSubmode_2(), 0, 1));
            startPage.Text = StreamConfig.GetStart_2();
            pages.Lines = StreamConfig.list.ToArray();
            contribution.SelectedIndex = Math.Clamp(StreamConfig.GetSubmode_4(), 0, contribution.Items.Count - 1);
            contributor.Text = StreamConfig.GetUser();
            contributionDate.Text = StreamConfig.GetStart_4();
        }

        private void UpdateFields()
        {
            pendingDateField.Visible = pendingSource == 2;
            categoryField.Visible = pendingSource == 5;
            wikiProjectField.Visible = pendingSource == StreamConfig.PendingWikiProject;
            otherProjectNamespaces.Visible = Mode == WorkMode.DatedArticles && pendingSource == StreamConfig.PendingWikiProject;
            startPageField.Visible = unreviewedSource == 1;
            contributionDateField.Visible = contribution.SelectedIndex == 1;

            pageTypes.Visible = Mode is WorkMode.DatedArticles or WorkMode.UnreviewedArticles;
            reviewTypes.Visible = Mode is not (WorkMode.DatedArticles or WorkMode.UnreviewedArticles);
            sortDirection.Visible = Mode == WorkMode.Contribution ||
                Mode == WorkMode.DatedArticles && pendingSource != 4;
            UpdateDirectionHint();
            error.Visible = false;
            LoadWikiProjects();
        }

        private async void LoadWikiProjects()
        {
            if (!IsHandleCreated || Mode != WorkMode.DatedArticles || pendingSource != StreamConfig.PendingWikiProject ||
                connection == null || loadingWikiProjects || wikiProject.Items.Count > 0)
                return;
            loadingWikiProjects = true;
            CancellationToken token = projectLookupCancellation.Token;
            wikiProjectStatus.Text = "Loading WikiProjects…".T();
            wikiProjectStatus.Visible = true;
            try
            {
                string[] projects = await Task.Run(() => connection.LoadWikiProjects(token), token);
                if (token.IsCancellationRequested)
                    return;
                wikiProject.Items.AddRange(projects);
                wikiProject.Enabled = projects.Length > 0;
                if (wikiProject.Enabled)
                {
                    int saved = wikiProject.Items.IndexOf(StreamConfig.GetOption("wiki_project"));
                    wikiProject.SelectedIndex = Math.Max(0, saved);
                    wikiProjectStatus.Visible = false;
                }
                else
                    wikiProjectStatus.Text = "No WikiProjects with article categories were found.".T();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested)
                    wikiProjectStatus.Text = "Could not load WikiProjects.".T() + " " + error.Message;
            }
            finally { loadingWikiProjects = false; }
        }

        private void Apply()
        {
            string[] desiredNamespaces = NamespaceIds.Where((_, i) => namespaces[i].Checked).ToArray();
            string[] pageTitles = pages.Lines.Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
            if (desiredNamespaces.Length == 0 && !(otherProjectNamespaces.Visible && otherProjectNamespaces.Checked))
            { ShowError("Choose at least one namespace!"); return; }
            if (Mode is WorkMode.DatedArticles or WorkMode.UnreviewedArticles && !articles.Checked && !redirects.Checked)
            { ShowError("Choose at least one page type!"); return; }
            if (!int.TryParse(maxDiff.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int diffLimit) ||
                diffLimit > 256 * 1024 * 1024)
            { ShowError("Check the diff size!", maxDiff); return; }
            if (!int.TryParse(minPending.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int pendingMin))
            { ShowError("Enter a non-negative number of pending revisions.", minPending); return; }
            if (!int.TryParse(maxPending.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int pendingMax))
            { ShowError("Enter a non-negative number of pending revisions.", maxPending); return; }
            if (!int.TryParse(firstDays.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int firstLimit))
            { ShowError("Enter a non-negative number of days.", firstDays); return; }
            if (!int.TryParse(latestDays.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int latestLimit))
            { ShowError("Enter a non-negative number of days.", latestDays); return; }
            if (pendingMax > 0 && pendingMin > pendingMax)
            { ShowError("The maximum must be at least the minimum.", maxPending); return; }
            if (Mode is not (WorkMode.DatedArticles or WorkMode.UnreviewedArticles) && !unreviewedPages.Checked && !pendingDiffs.Checked)
            { ShowError("Choose what you want to work with!"); return; }

            switch (Mode)
            {
                case WorkMode.DatedArticles:
                    if (pendingSource == 2 && !StreamConfig.IsValidDate(pendingDate.Text))
                    { ShowError("Incorrect date!", pendingDate); return; }
                    if (pendingSource == 5 && InvalidName(category.Text))
                    { ShowError("Incorrect category!", category); return; }
                    if (pendingSource == StreamConfig.PendingMarkupAddition && technicalRules.Changes == TechnicalChange.None)
                    { ShowError("Choose at least one technical criterion.", technicalSettings); return; }
                    if (pendingSource == StreamConfig.PendingMarkupAddition && pendingMin > technicalRules.MaxEdits)
                    { ShowError("The minimum number of pending revisions exceeds the technical edit limit.", minPending); return; }
                    if (pendingSource == StreamConfig.PendingWikiProject)
                    {
                        if (wikiProject.SelectedItem is not string project)
                        { ShowError("Choose a WikiProject!", wikiProject); return; }
                        StreamConfig.SetOption("wiki_project", project);
                        StreamConfig.SetOption("wiki_project_other_ns", otherProjectNamespaces.Checked ? 1 : 0);
                    }
                    StreamConfig.SetOption("smode_1", pendingSource);
                    StreamConfig.SetOption("start_1", pendingDate.Text.Trim());
                    StreamConfig.SetOption("category", category.Text.Trim());
                    break;
                case WorkMode.UnreviewedArticles:
                    if (unreviewedSource == 1 && InvalidName(startPage.Text))
                    { ShowError("Incorrect page name!", startPage); return; }
                    StreamConfig.SetOption("smode_2", unreviewedSource);
                    StreamConfig.SetOption("start_2", startPage.Text.Trim());
                    break;
                case WorkMode.List:
                    if (pageTitles.Length == 0) { ShowError("The list is empty!", pages); return; }
                    StreamConfig.list.Clear();
                    StreamConfig.list.AddRange(pageTitles);
                    break;
                case WorkMode.Contribution:
                    string user = contributorPicker.User;
                    if (!ContributionPicker.IsValid(user)) { ShowError("Incorrect user!", contributor); return; }
                    if (contribution.SelectedIndex == 1 && !StreamConfig.IsValidDate(contributionDate.Text))
                    { ShowError("Incorrect date!", contributionDate); return; }
                    StreamConfig.SetOption("smode_4", contribution.SelectedIndex);
                    StreamConfig.SetOption("user", user);
                    StreamConfig.SetOption("user_time", contributionDate.Text.Trim());
                    contributorPicker.Remember();
                    break;
            }

            StreamConfig.SetOption("mode", modes.SelectedIndex);
            StreamConfig.SetOption("ns", string.Join("|", desiredNamespaces));
            StreamConfig.SetOption("art", articles.Checked ? 1 : 0);
            StreamConfig.SetOption("redir", redirects.Checked ? 1 : 0);
            StreamConfig.SetOption("max_diff", diffLimit);
            StreamConfig.SetOption("dir", preferredDirection);
            StreamConfig.EditAges = new(firstLimit, latestLimit);
            StreamConfig.PendingRevisions = new(pendingMin, pendingMax);
            StreamConfig.TechnicalEditFilter = technicalRules;
            StreamConfig.SetOption("show_articles", Mode == WorkMode.UnreviewedArticles ||
                (Mode != WorkMode.DatedArticles && unreviewedPages.Checked) ? 1 : 0);
            StreamConfig.SetOption("show_diffs", Mode == WorkMode.DatedArticles ||
                (Mode != WorkMode.UnreviewedArticles && pendingDiffs.Checked) ? 1 : 0);
            StreamConfig.SaveOptions();
            DialogResult = DialogResult.OK;
        }

        private static bool InvalidName(string text) => string.IsNullOrWhiteSpace(text) || text.Contains('|');

        private void ShowError(string text, Control input = null)
        {
            error.Text = text.T();
            error.Visible = true;
            input?.Focus();
        }

        private void OpenList()
        {
            using var file = new OpenFileDialog { Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*".T() };
            if (file.ShowDialog(this) != DialogResult.OK)
                return;
            try { pages.Text = File.ReadAllText(file.FileName); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            { ShowError(exception.Message); }
        }

        private void SaveList()
        {
            using var file = new SaveFileDialog { Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*".T(), DefaultExt = "txt" };
            if (file.ShowDialog(this) != DialogResult.OK)
                return;
            try { File.WriteAllText(file.FileName, pages.Text); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            { ShowError(exception.Message); }
        }
    }
}
