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
        private readonly Dictionary<int, (ContributorCount[] Rows, string Notice)> rankings = new();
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
            var group = DialogLayout.Column(DockStyle.Fill);
            group.AutoSize = false;
            var active = AddSection("Active editors without autopatrol", ("24 hours", 1), ("7 days", 7), ("30 days", 30));
            var personal = AddSection("My patrol activity", ("Authors of edits I reviewed", 0));
            group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            group.RowCount = 9;
            group.SizeChanged += (_, _) => ResizeTables();
            group.VisibleChanged += (_, _) => ResizeTables();
            active.ContentsChanged += ResizeTables;
            personal.ContentsChanged += ResizeTables;
            return group;

            void ResizeTables()
            {
                if (!group.Visible)
                    return;
                int room = Math.Max(0, group.ClientSize.Height - active.ReservedHeight - personal.ReservedHeight);
                int activeHeight = Math.Min(active.PreferredResultHeight, Math.Max(room / 2, room - personal.PreferredResultHeight));
                group.SuspendLayout();
                active.FitResults(activeHeight);
                personal.FitResults(Math.Min(personal.PreferredResultHeight, room - activeHeight));
                group.ResumeLayout(performLayout: true);
            }

            RankingSection AddSection(string title, params (string Title, int Days)[] buttons)
            {
                var section = new RankingSection(title);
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

        private async Task LoadRanking(RankingSection section, int days, Button source)
        {
            if (request != null)
                return;
            if (rankings.TryGetValue(days, out var cached))
            {
                section.Display(source, cached.Rows, cached.Notice);
                return;
            }
            using var operation = new CancellationTokenSource();
            request = operation;
            foreach (Button button in rankingButtons)
                button.Enabled = false;
            section.BeginLoading();
            var progress = new Progress<int>(count =>
            {
                if (request == operation && !IsDisposed)
                    section.ShowStatus(string.Format("Entries read: {0:N0}".T(), count));
            });
            try
            {
                var (rows, notice) = await Task.Run(() =>
                {
                    if (days != 0)
                        return (ContributionRankings.ActiveEditors(connection.mysite, days, progress, operation.Token), (string)null);
                    PersonalRanking result = ContributionRankings.ReviewedAuthors(connection.mysite,
                        connection.mysite.AccountName ?? connection.SignedInUser.Split('@')[0], progress, operation.Token);
                    string message = result.Limited
                        ? string.Format("Partial ranking · log entries processed: {0:N0}".T(), result.EntriesRead)
                        : string.Format("Patrols in the last {0} days".T(), ContributionRankings.PersonalDays);
                    return (result.Editors, message);
                }, operation.Token);
                if (!IsDisposed && !operation.IsCancellationRequested)
                {
                    if (rows.Length > 0 || days != 0)
                        rankings[days] = (rows, notice);
                    section.Display(source, rows, notice);
                }
                else if (!IsDisposed)
                    section.ShowStatus("Loading cancelled.".T());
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
                    section.EndLoading();
                    foreach (Button button in rankingButtons)
                        button.Enabled = true;
                }
            }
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
            private bool resultsExpanded;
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
                    if (Results.Items.Count == 0)
                        return;
                    resultsExpanded = !resultsExpanded;
                    UpdateResults();
                };
                UpdateResults();
            }

            internal int ReservedHeight => Heading.Height + Heading.Margin.Vertical + Actions.Margin.Vertical +
                Actions.GetPreferredSize(Size.Empty).Height +
                (Info.Visible ? Info.GetPreferredSize(Size.Empty).Height + Info.Margin.Vertical : 0);

            internal int PreferredResultHeight => resultsExpanded
                ? Results.Items.Count * Results.ItemHeight + Results.LogicalToDeviceUnits(2) + Results.Margin.Vertical
                : 0;

            internal void FitResults(int space)
            {
                if (!resultsExpanded)
                    return;
                int height = Math.Max(2, space - Results.Margin.Vertical);
                if (Results.Height != height)
                    Results.Height = height;
            }

            private void UpdateResults()
            {
                bool hasResults = Results.Items.Count > 0;
                Heading.Text = (hasResults ? (resultsExpanded ? "▾  " : "▸  ") : "") + title;
                Heading.TabStop = hasResults;
                Results.Visible = hasResults && resultsExpanded;
                ContentsChanged?.Invoke();
            }

            internal void BeginLoading()
            {
                Results.Items.Clear();
                resultsExpanded = false;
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
                if (!Info.Visible)
                {
                    Info.Visible = true;
                    ContentsChanged?.Invoke();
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
                resultsExpanded = ranking.Length > 0;
                if (ranking.Length == 0)
                    ShowStatus(notice == null ? "No editors found.".T() : "No editors found.".T() + " " + notice);
                else if (notice != null)
                    ShowStatus(notice);
                else
                    Info.Visible = false;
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
                Margin = new Padding(8, 0, 0, 5);
                Visible = false;
                IntegralHeight = false;
                BorderStyle = BorderStyle.FixedSingle;
                if (SystemInformation.HighContrast)
                    return;
                DrawMode = DrawMode.OwnerDrawFixed;
                BackColor = DesktopTheme.Surface;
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
                int inset = LogicalToDeviceUnits(7);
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
