using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace sweepnet
{
    internal sealed class ContributionPicker : TableLayoutPanel
    {
        private readonly TextBox input;
        private readonly CoreOperations connection;
        private readonly ToolTip hints = new();
        private readonly List<string> saved;
        private readonly string preference;
        private readonly FlowLayoutPanel chips = new() { Dock = DockStyle.Top, AutoScroll = true, WrapContents = false, Visible = false };
        private readonly List<Button> rankingButtons = new();
        private readonly Dictionary<int, ContributorCount[]> rankings = new();
        private ContributionRankings.ReviewHistory personalHistory;
        private PersonalRanking? personalRanking;
        private Button morePatrols;
        private bool arrangingRankings;
        private CancellationTokenSource request;

        internal ContributionPicker(TextBox input, CoreOperations connection)
        {
            this.input = input;
            this.connection = connection;
            preference = "contribution_users_" + Uri.EscapeDataString(connection?.ProjectKey ?? connection?.mysite.SiteRoot ?? "local");
            saved = (Options.GetOption(preference) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();

            Dock = DockStyle.Top;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ColumnCount = 1;
            Margin = new Padding(0, 0, 0, 10);
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            string label = "Wiki username".T();
            Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 0, 0, 4) });
            input.AccessibleName = label;
            input.AccessibleDescription = "Use a bare username or a prefix such as User: or u:.".T();
            hints.SetToolTip(input, input.AccessibleDescription);
            var row = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            input.Margin = Padding.Empty;
            row.Controls.Add(input, 0, 0);
            var save = new DialogButton { Text = "+", Size = new Size(28, 26), UseMnemonic = false, AccessibleName = "Remember this username".T() };
            DesktopTheme.StyleButton(save);
            hints.SetToolTip(save, save.AccessibleName);
            save.Margin = new Padding(6, 0, 0, 0);
            save.Click += (_, _) => Remember();
            row.Controls.Add(save, 1, 0);
            Controls.Add(row);
            chips.Margin = new Padding(0, 5, 0, 0);
            chips.Layout += (_, _) => SizeChipRow();
            Controls.Add(chips);
        }

        internal string User => ContributionRankings.NormalizeUser(input.Text, connection?.mysite);
        internal static bool IsValid(string name) => !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(['|', '\r', '\n', '[', ']', '{', '}', '#']) < 0;

        internal void Remember()
        {
            string name = User;
            if (!IsValid(name))
                return;
            input.Text = name;
            if (saved.Contains(name, StringComparer.OrdinalIgnoreCase))
                return;
            saved.Insert(0, name);
            SaveHistory();
        }

        private void SaveHistory()
        {
            Options.SetOption(preference, string.Join('\n', saved));
            Options.SaveOptions();
            ShowChips();
        }

        internal void ShowChips()
        {
            chips.SuspendLayout();
            foreach (var child in chips.Controls.Cast<Control>().ToArray())
                child.Dispose();
            foreach (string name in saved)
            {
                var nameButton = new ChipButton(name) { Height = LogicalToDeviceUnits(21) };
                nameButton.Width = Math.Min(LogicalToDeviceUnits(205),
                    TextRenderer.MeasureText(name, Font, Size.Empty, TextFormatFlags.NoPadding).Width + LogicalToDeviceUnits(6));
                nameButton.Click += (_, _) => input.Text = name;
                hints.SetToolTip(nameButton, name);
                var remove = new ChipButton("×") { Height = nameButton.Height };
                remove.Width = LogicalToDeviceUnits(18);
                remove.AccessibleName = string.Format("Remove {0} from saved usernames".T(), name);
                hints.SetToolTip(remove, remove.AccessibleName);
                remove.Click += (_, _) => { saved.Remove(name); SaveHistory(); };
                var pair = new UserChip(LogicalToDeviceUnits(3), LogicalToDeviceUnits(6), nameButton, remove);
                chips.Controls.Add(pair);
            }
            chips.Visible = saved.Count > 0;
            chips.ResumeLayout(performLayout: true);
        }

        private void SizeChipRow()
        {
            int width = 0;
            int height = 0;
            foreach (Control chip in chips.Controls)
            {
                width += chip.Width + chip.Margin.Horizontal;
                height = Math.Max(height, chip.Height);
            }
            if (width > chips.ClientSize.Width)
                height += SystemInformation.HorizontalScrollBarHeight;
            if (chips.Height != height)
                chips.Height = height;
        }

        internal Control CreateRankings()
        {
            var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
            var group = DialogLayout.Column(DockStyle.None);
            group.AutoSize = false;
            group.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            viewport.Controls.Add(group);
            var active = AddSection("Active editors without autopatrol", ("24 hours", 1), ("7 days", 7), ("30 days", 30));
            var personal = AddSection("My patrol activity", ("Authors of edits I reviewed", 0));
            Button personalSource = personal.Actions.Controls.OfType<Button>().Single();
            morePatrols = SmallButton("Another {0} days");
            morePatrols.Visible = false;
            morePatrols.Click += async (_, _) => await LoadRanking(personal, 0, personalSource, extend: true);
            personal.Info.Controls.Add(morePatrols);
            personal.Info.Controls.SetChildIndex(morePatrols, 0);
            rankingButtons.Add(morePatrols);
            group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            group.RowCount = 9;
            viewport.SizeChanged += (_, _) => ResizeTables();
            viewport.VisibleChanged += (_, _) => ResizeTables();
            active.ContentsChanged += ResizeTables;
            personal.ContentsChanged += ResizeTables;
            return viewport;

            void ResizeTables()
            {
                if (!viewport.Visible || arrangingRankings)
                    return;
                arrangingRankings = true;
                try
                {
                    int reserved = active.ReservedHeight + personal.ReservedHeight;
                    int needed = reserved + active.MinimumResultHeight + personal.MinimumResultHeight;
                    group.Size = new Size(viewport.ClientSize.Width, Math.Max(viewport.Height, needed));
                    int room = group.ClientSize.Height - reserved;
                    int activeHeight = Math.Min(active.PreferredResultHeight,
                        Math.Clamp(Math.Max(room / 2, room - personal.PreferredResultHeight),
                            active.MinimumResultHeight, room - personal.MinimumResultHeight));
                    group.SuspendLayout();
                    active.FitResults(activeHeight);
                    personal.FitResults(Math.Min(personal.PreferredResultHeight, room - activeHeight));
                    group.ResumeLayout(performLayout: true);
                }
                finally { arrangingRankings = false; }
            }

            RankingSection AddSection(string title, params (string Title, int Days)[] buttons)
            {
                var section = new RankingSection(title);
                if (buttons[0].Days == 0)
                    section.Heading.Margin = new Padding(0, 8, 0, 3);
                section.Actions.Controls.AddRange(buttons.Select(option => RankingButton(section, option.Title, option.Days)).ToArray());
                section.Cancel.Click += (_, _) => request?.Cancel();
                section.Results.SelectedIndexChanged += (_, _) =>
                {
                    if (section.Results.SelectedItem is ContributorCount editor)
                        input.Text = editor.Name;
                };
                foreach (Control row in new Control[] { section.Heading, section.Actions, section.Info, section.Results })
                {
                    group.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    group.Controls.Add(row);
                }
                return section;
            }
        }

        private Button RankingButton(RankingSection section, string text, int days)
        {
            var button = SmallButton(text);
            hints.SetToolTip(button, days == 0
                ? string.Format("Current manual patrol marks from the last {0} days. Loads up to {1:N0} log entries or {2} seconds.".T(),
                    ContributionRankings.PersonalDays, ContributionRankings.PersonalEntries, ContributionRankings.PersonalTimeLimit.TotalSeconds)
                : "Rank registered editors by recent edits. The wiki may take time to return the full period.".T());
            button.Enabled = connection != null && (days > 0 || !string.IsNullOrWhiteSpace(connection.SignedInUser));
            if (button.Enabled)
                rankingButtons.Add(button);
            button.Click += async (_, _) => await LoadRanking(section, days, button);
            return button;
        }

        private static Button SmallButton(string text)
        {
            var button = new DialogButton { Text = text.T(), AutoSize = true, Padding = new Padding(7, 0, 7, 0),
                MinimumSize = new Size(32, 26), MaximumSize = new Size(4096, 28), Margin = new Padding(0, 0, 5, 0), UseMnemonic = false };
            DesktopTheme.StyleButton(button);
            return button;
        }

        private async Task LoadRanking(RankingSection section, int days, Button source, bool extend = false)
        {
            if (request != null)
                return;
            if (days == 0 && !extend && personalRanking is { } savedRanking)
            {
                DisplayPersonal(section, source, savedRanking);
                return;
            }
            if (rankings.TryGetValue(days, out var cached))
            {
                section.Display(source, cached, null);
                return;
            }
            using var operation = new CancellationTokenSource();
            request = operation;
            foreach (Button button in rankingButtons)
                button.Enabled = false;
            if (days == 0)
                morePatrols.Visible = false;
            section.BeginLoading(keepResults: extend);
            var progress = new Progress<RankingProgress>(value =>
            {
                if (request == operation && !IsDisposed)
                    section.ShowStatus(value.EntryLimit is int limit
                        ? string.Format("This batch: {0:N0} of up to {1:N0}".T(), value.Entries, limit)
                        : value.Days == 1
                            ? string.Format("Read {0:N0} · {1:0.#} / 24 h".T(), value.Entries, value.Scanned.TotalHours)
                            : string.Format("Read {0:N0} · {1:0.#} / {2} d".T(), value.Entries, value.Scanned.TotalDays, value.Days));
            });
            try
            {
                if (days == 0)
                {
                    personalHistory ??= new ContributionRankings.ReviewHistory(
                        connection.mysite.AccountName ?? connection.SignedInUser.Split('@')[0], DateTimeOffset.UtcNow);
                    personalRanking = await Task.Run(() => personalHistory.ReadMore(connection.mysite, progress, operation.Token),
                        operation.Token);
                    if (!IsDisposed)
                        DisplayPersonal(section, source, personalRanking.Value);
                }
                else
                {
                    var rows = await Task.Run(() => ContributionRankings.ActiveEditors(connection.mysite, days, progress, operation.Token),
                        operation.Token);
                    operation.Token.ThrowIfCancellationRequested();
                    if (!IsDisposed)
                    {
                        rankings[days] = rows;
                        section.Display(source, rows, null);
                    }
                }
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                if (!IsDisposed)
                    section.ShowStatus("Loading cancelled.".T());
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                    section.ShowStatus("Could not load the editor ranking.".T() + " " + error.Message);
            }
            finally
            {
                request = null;
                if (!IsDisposed)
                {
                    if (days == 0 && personalRanking.HasValue)
                        morePatrols.Visible = true;
                    section.EndLoading();
                    foreach (Button button in rankingButtons)
                        button.Enabled = true;
                }
            }
        }

        private void DisplayPersonal(RankingSection section, Button source, PersonalRanking result)
        {
            string message = result.Limited
                ? string.Format("Partial ranking for {0} days · {1:N0} log entries".T(), result.Days, result.EntriesRead)
                : string.Format("Patrols in the last {0} days".T(), result.Days);
            morePatrols.Text = result.Limited ? "Continue loading".T()
                : string.Format("Another {0} days".T(), ContributionRankings.PersonalDays);
            hints.SetToolTip(morePatrols, result.Limited ? "Resume the current period.".T()
                : "Add the preceding period to the ranking.".T());
            morePatrols.Visible = true;
            section.Display(source, result.Editors, message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                request?.Cancel();
                hints.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class ChipButton : Button
        {
            internal ChipButton(string text)
            {
                Text = text;
                Margin = Padding.Empty;
                UseMnemonic = false;
                DesktopTheme.StyleButton(this);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                bool contrast = SystemInformation.HighContrast;
                bool hover = ClientRectangle.Contains(PointToClient(MousePosition));
                Color background = contrast ? (hover ? SystemColors.Highlight : SystemColors.Control)
                    : hover ? DesktopTheme.Hover : UserChip.Fill;
                Color ink = contrast ? (hover ? SystemColors.HighlightText : SystemColors.ControlText)
                    : Text == "×" ? DesktopTheme.Muted : DesktopTheme.Text;
                using var fill = new SolidBrush(background);
                e.Graphics.FillRectangle(fill, ClientRectangle);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ink,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1), ink, background);
            }
        }

        private sealed class UserChip : FlowLayoutPanel
        {
            internal static Color Fill => DesktopTheme.Background;

            internal UserChip(int padding, int gap, Button name, Button remove)
            {
                AutoSize = true;
                AutoSizeMode = AutoSizeMode.GrowAndShrink;
                WrapContents = false;
                Padding = new Padding(padding);
                Margin = new Padding(0, 0, gap, 0);
                Controls.AddRange([name, remove]);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                base.OnPaintBackground(e);
                if (SystemInformation.HighContrast)
                    return;
                using var fill = new SolidBrush(Fill);
                using var border = new Pen(DesktopTheme.Border);
                var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
                var corners = new Size(LogicalToDeviceUnits(8), LogicalToDeviceUnits(8));
                var state = e.Graphics.Save();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillRoundedRectangle(fill, bounds, corners);
                e.Graphics.DrawRoundedRectangle(border, bounds, corners);
                e.Graphics.Restore(state);
            }
        }

        private sealed class RankingSection
        {
            private readonly string title;
            private bool expanded = true;
            private bool hasStatus;
            internal readonly Button Heading;
            internal readonly FlowLayoutPanel Actions = DialogLayout.ActionRow(AnchorStyles.Left);
            internal readonly FlowLayoutPanel Info;
            internal readonly Button Cancel = SmallButton("Cancel loading");
            internal readonly ListBox Results = new RankingList();
            internal event Action ContentsChanged;
            internal readonly Label Status = new()
            {
                AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0),
                ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : DesktopTheme.Muted
            };

            internal RankingSection(string title)
            {
                this.title = title.T();
                Heading = new Button
                {
                    AccessibleName = this.title, AutoEllipsis = true, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                    TextAlign = ContentAlignment.MiddleLeft, Height = 27,
                    Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold), Margin = new Padding(0, 0, 0, 3)
                };
                DesktopTheme.StyleButton(Heading);
                if (!SystemInformation.HighContrast)
                {
                    Heading.ForeColor = DesktopTheme.VisualAccent;
                    Heading.BackColor = DesktopTheme.Mix(DesktopTheme.Surface, DesktopTheme.VisualAccent, .08f);
                    Heading.FlatAppearance.MouseOverBackColor = DesktopTheme.Mix(DesktopTheme.Surface, DesktopTheme.VisualAccent, .16f);
                }
                Actions.Margin = new Padding(8, 0, 0, 5);
                Cancel.Visible = false;
                Info = DialogLayout.ActionRow(AnchorStyles.Left, Status, Cancel);
                Info.Margin = new Padding(8, 2, 0, 7);
                Info.Visible = false;
                Results.AccessibleName = this.title;
                Heading.Click += (_, _) =>
                {
                    expanded = !expanded;
                    UpdateResults();
                };
                UpdateResults();
            }

            internal int ReservedHeight => Heading.Height + Heading.Margin.Vertical + (expanded
                ? Actions.GetPreferredSize(Size.Empty).Height + Actions.Margin.Vertical +
                    (hasStatus ? Info.GetPreferredSize(Size.Empty).Height + Info.Margin.Vertical : 0)
                : 0);

            internal int MinimumResultHeight => expanded && Results.Items.Count > 0
                ? Results.ItemHeight + Results.LogicalToDeviceUnits(2) + Results.Margin.Vertical : 0;
            internal int PreferredResultHeight => MinimumResultHeight > 0
                ? MinimumResultHeight + (Results.Items.Count - 1) * Results.ItemHeight : 0;

            internal void FitResults(int space)
            {
                if (MinimumResultHeight == 0)
                    return;
                int height = Math.Max(2, space - Results.Margin.Vertical);
                if (Results.Height != height)
                    Results.Height = height;
            }

            private void UpdateResults()
            {
                Heading.Text = (expanded ? "▾  " : "▸  ") + title;
                Actions.Visible = expanded;
                Info.Visible = expanded && hasStatus;
                Results.Visible = expanded && Results.Items.Count > 0;
                ContentsChanged?.Invoke();
            }

            internal void BeginLoading(bool keepResults)
            {
                if (!keepResults)
                    Results.Items.Clear();
                Cancel.Visible = true;
                ShowStatus("Loading editor ranking…".T());
                UpdateResults();
            }

            internal void EndLoading()
            {
                Cancel.Visible = false;
                ContentsChanged?.Invoke();
            }

            internal void ShowStatus(string message)
            {
                Status.Text = message;
                if (!hasStatus)
                {
                    hasStatus = true;
                    UpdateResults();
                }
            }

            internal void Display(Button source, ContributorCount[] ranking, string notice)
            {
                foreach (Button button in Actions.Controls)
                    DesktopTheme.StyleButton(button, primary: button == source);
                Results.BeginUpdate();
                Results.Items.Clear();
                Results.Items.AddRange(ranking);
                Results.EndUpdate();
                if (ranking.Length == 0)
                    ShowStatus(notice == null ? "No editors found.".T() : "No editors found.".T() + " " + notice);
                else if (notice != null)
                    ShowStatus(notice);
                else
                    hasStatus = false;
                UpdateResults();
            }
        }

        private sealed class RankingList : ThemedListBox
        {
            private const TextFormatFlags RowText = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

            internal RankingList()
            {
                Dock = DockStyle.Top;
                MaximumSize = new Size(360, 4096);
                Margin = new Padding(8, 3, 6, 6);
                Visible = false;
                IntegralHeight = false;
                if (SystemInformation.HighContrast)
                    return;
                BorderStyle = BorderStyle.None;
                DrawMode = DrawMode.OwnerDrawFixed;
                BackColor = DesktopTheme.Mix(DesktopTheme.Surface, DesktopTheme.Accent, .035f);
                ForeColor = DesktopTheme.Text;
            }

            protected override void OnFontChanged(EventArgs e)
            {
                base.OnFontChanged(e);
                ItemHeight = Font.Height + LogicalToDeviceUnits(7);
            }

            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || Items[e.Index] is not ContributorCount editor)
                    return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                using var row = new SolidBrush(selected ? DesktopTheme.Hover : BackColor);
                e.Graphics.FillRectangle(row, e.Bounds);
                int inset = LogicalToDeviceUnits(8);
                string count = editor.Count.ToString("N0");
                int badgeWidth = Math.Max(LogicalToDeviceUnits(34),
                    TextRenderer.MeasureText(e.Graphics, count, Font, Size.Empty, RowText).Width + inset * 2);
                var badge = new Rectangle(e.Bounds.Right - inset - badgeWidth, e.Bounds.Top + LogicalToDeviceUnits(3),
                    badgeWidth, e.Bounds.Height - LogicalToDeviceUnits(6));
                var (ink, background) = DesktopTheme.SizeColors(0);
                using var fill = new SolidBrush(background);
                var state = e.Graphics.Save();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int radius = LogicalToDeviceUnits(8);
                e.Graphics.FillRoundedRectangle(fill, badge, new Size(radius, radius));
                e.Graphics.Restore(state);
                TextRenderer.DrawText(e.Graphics, count, Font, badge, ink, RowText | TextFormatFlags.HorizontalCenter);
                var name = Rectangle.FromLTRB(e.Bounds.Left + inset, e.Bounds.Top, badge.Left - inset, e.Bounds.Bottom);
                TextRenderer.DrawText(e.Graphics, editor.Name, Font, name, ForeColor, RowText | TextFormatFlags.EndEllipsis);
                e.DrawFocusRectangle();
            }
        }
    }
}
