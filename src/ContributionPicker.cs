using System;
using System.Collections.Generic;
using System.Drawing;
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
        private readonly FlowLayoutPanel chips = new() { Dock = DockStyle.Top, AutoScroll = true, WrapContents = false, Height = 50 };
        private readonly ListBox activeResults = CreateResultsList();
        private readonly ListBox myResults = CreateResultsList();
        private readonly Label status = new() { AutoSize = true, Dock = DockStyle.Top, Visible = false };
        private readonly List<Button> rankingButtons = new();
        private readonly Dictionary<int, ContributorCount[]> rankings = new();
        private Button stop;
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
            var save = SmallButton("+", "Remember this username");
            save.Margin = new Padding(6, 0, 0, 0);
            save.Click += (_, _) => Remember();
            row.Controls.Add(save, 1, 0);
            Controls.Add(row);
            chips.Margin = new Padding(0, 5, 0, 0);
            Controls.Add(chips);
            ShowChips();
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

        private void ShowChips()
        {
            chips.SuspendLayout();
            foreach (var child in chips.Controls.Cast<Control>().ToArray())
                child.Dispose();
            foreach (string name in saved)
            {
                var nameButton = SmallButton(name);
                nameButton.Text = name;
                nameButton.Click += (_, _) => input.Text = name;
                var remove = SmallButton("×", string.Format("Remove {0} from saved usernames".T(), name));
                remove.Click += (_, _) => { saved.Remove(name); SaveHistory(); };
                nameButton.Margin = Padding.Empty;
                remove.Margin = new Padding(1, 0, 0, 0);
                var pair = DialogLayout.ActionRow(AnchorStyles.Left, nameButton, remove);
                pair.Margin = new Padding(0, 0, 8, 0);
                chips.Controls.Add(pair);
            }
            chips.Visible = saved.Count > 0;
            chips.ResumeLayout(performLayout: true);
        }

        internal Control CreateRankings()
        {
            var group = DialogLayout.Column(DockStyle.Top);
            group.Controls.Add(DialogLayout.Heading("Active editors without autopatrol"));
            group.Controls.Add(DialogLayout.ActionRow(AnchorStyles.Left,
                RankingButton("24 hours", 1), RankingButton("7 days", 7), RankingButton("30 days", 30)));
            group.Controls.Add(activeResults);

            var personalHeading = DialogLayout.Heading("My patrol activity");
            personalHeading.Margin = new Padding(0, 14, 0, 6);
            group.Controls.Add(personalHeading);
            var mine = RankingButton("Editors I reviewed most", 0);
            group.Controls.Add(mine);
            group.Controls.Add(myResults);
            stop = SmallButton("Cancel loading");
            stop.Click += (_, _) => request?.Cancel();
            stop.Visible = false;
            group.Controls.Add(stop);
            group.Controls.Add(status);
            foreach (ListBox list in new[] { activeResults, myResults })
            {
                list.SelectedIndexChanged += (_, _) =>
                {
                    if (list.SelectedItem is ContributorCount editor)
                        input.Text = editor.Name;
                };
            }
            activeResults.AccessibleName = "Active editors without autopatrol".T();
            myResults.AccessibleName = "Editors I reviewed most".T();
            return group;
        }

        private static ListBox CreateResultsList() => new()
        {
            Dock = DockStyle.Top, Height = 145, Visible = false, IntegralHeight = false,
            BackColor = SystemInformation.HighContrast ? SystemColors.Window : DesktopTheme.Surface,
            ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : DesktopTheme.Text
        };

        private Button RankingButton(string text, int days)
        {
            var button = SmallButton(text, days == 0 ? "Count current manual patrol marks by your account, grouped by the revision author." :
                "Rank registered editors by recent edits. The wiki may take time to return the full period.");
            button.Enabled = connection != null && (days > 0 || !string.IsNullOrWhiteSpace(connection.SignedInUser));
            if (button.Enabled)
                rankingButtons.Add(button);
            button.Click += async (_, _) => await LoadRanking(days, button.Text);
            return button;
        }

        private Button SmallButton(string text, string hint = null)
        {
            var button = new DialogButton { Text = text.T(), AutoSize = true, Padding = new Padding(7, 0, 7, 0),
                MinimumSize = new Size(32, 32), Margin = new Padding(0, 0, 5, 0), UseMnemonic = false };
            DesktopTheme.StyleButton(button);
            if (hint != null)
                hints.SetToolTip(button, hint.T());
            return button;
        }

        private async Task LoadRanking(int days, string title)
        {
            if (request != null)
                return;
            ListBox list = days == 0 ? myResults : activeResults;
            if (rankings.TryGetValue(days, out var cached))
            {
                Display(list, title, cached);
                return;
            }
            using var operation = new CancellationTokenSource();
            request = operation;
            foreach (Button button in rankingButtons)
                button.Enabled = false;
            stop.Visible = status.Visible = true;
            list.Visible = false;
            status.Text = "Loading editor ranking…".T();
            var progress = new Progress<int>(count =>
            {
                if (request == operation && !IsDisposed)
                    status.Text = string.Format("Entries read: {0:N0}".T(), count);
            });
            try
            {
                var ranking = await Task.Run(() => days == 0
                    ? ContributionRankings.MyReviewedAuthors(connection.mysite, connection.SignedInUser.Split('@')[0], progress, operation.Token)
                    : ContributionRankings.ActiveEditors(connection.mysite, days, progress, operation.Token), operation.Token);
                if (!IsDisposed && !operation.IsCancellationRequested)
                    Display(list, title, rankings[days] = ranking);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
                if (!IsDisposed)
                    status.Text = "Loading cancelled.".T();
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                    status.Text = "Could not load the editor ranking.".T() + " " + error.Message;
            }
            finally
            {
                request = null;
                if (!IsDisposed)
                {
                    stop.Visible = false;
                    foreach (Button button in rankingButtons)
                        button.Enabled = true;
                }
            }
        }

        private void Display(ListBox list, string title, ContributorCount[] ranking)
        {
            list.Items.Clear();
            list.Items.AddRange(ranking);
            list.Visible = ranking.Length > 0;
            status.Visible = true;
            status.Text = ranking.Length == 0 ? "No editors found.".T() : title + " · " + ranking.Length;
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
    }
}
