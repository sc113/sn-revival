using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel;
using System.Data;
using System.Web;
using System.Drawing;
using System.Text;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

using System.Xml;
using sweepnet.core;



namespace sweepnet
{
    public partial class MainForm : ResizableWindow
    {
        public Element current_revision = null;
        public RevisionNode curr2a, curr2b;
        private RevisionNode revisionFocus, contextRevision;
        private (RevisionNode Earlier, RevisionNode Later, RevisionNode Focus)? previousComparison;
        private string waiting_diff;

        public DiffDataResult current_diff = null;

        public CoreOperations aw;
        public DiffEditor de;
        public AuthorsRequests ar;
        public String domain = "";

        public WorkList wl;
        private RevList rl;
        private Label revisionHelp;

        private List<WikiRevision> rw_waiting_list = null;

        public delegate void _tevent();
        _tevent tevent;
        public delegate void _pnp();
        _pnp pnp;

        bool activated = false;

        bool list_visible = true;
        private bool customFeedWidth;
        bool started = false;
        private volatile bool closing;
        private readonly GlobalMouseHandler mouseHandler = new();
        private ToolStrip viewTools;
        private ToolStripButton themeToggle;
        private ToolStrip diffViewButtons;
        private ToolbarBadge reviewedCount;
        private ToolbarBadge viewedCount;
        private string PatrolUnavailableHint => T("You can browse the feed and diffs. Patrolling, editing and undo are disabled in this wiki.");
        private ToolStripLabel actionStatus;
        private Label feedStatus;
        private Label feedOverview;
        private string feedProgressHint = "";
        // Paint native list rows and the surrounding controls in one pass during resizing.
        private sealed class FeedPanel : Panel
        {
            private bool resizing;

            internal void SetResizing(bool value)
            {
                if (resizing == value) return;
                resizing = value;
                UpdateStyles();
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    const int WS_EX_COMPOSITED = 0x02000000;
                    var parameters = base.CreateParams;
                    if (resizing) parameters.ExStyle |= WS_EX_COMPOSITED;
                    return parameters;
                }
            }
        }

        private readonly FeedPanel feedHeader = new();
        private FeedScanProgress shownFeedScan;
        private bool shownFeedUpdating;
        private ToolStripLabel articleCaption;
        private ToolStripLabel infoCaption;
        private ToolStripLabel browserCaption;
        private ToolStripLabel openPageCaption;
        private Button feedSettings;
        private Button feedRestart;
        private bool liveFeed;
        private bool feedLoaded;
        private bool feedEmpty;
        private bool revisionsRequested;
        private bool? revisionPreviewOverride;
        private bool openingPage;
        private bool reviewInProgress;
        private readonly ToolStripButton thankButton = new() { Name = "thank_button", AutoSize = false, Enabled = false };
        private readonly HashSet<long> thanked = new();
        private bool sendingThanks;
        private ToolTip feedHints;
        private ToolStripButton feedVisibility;
        private Button feedSort;
        private CheckBox feedCountVisibility;
        private CheckBox feedPendingVisibility;
        private CheckBox feedAgeVisibility;
        private CheckBox feedSizeVisibility;
        private TableLayoutPanel feedCard;
        private static readonly Size FeedButtonSize = new(
            (int)Math.Round(DesktopTheme.ToolbarButtonSize.Width * .95),
            (int)Math.Round(DesktopTheme.ToolbarButtonSize.Height * .95));
        internal bool ChangeAccountRequested { get; private set; }
        internal string RequestedLanguage { get; private set; }
        internal string RequestedProject { get; private set; }

        bool running = false;
        private bool feedFailed;
        private bool feedTimedOut;
        private string feedErrorDetails;
        bool startc_showed = false;

        bool prof_group = false;

        int current_direction = 0; //0-next,1-prev
        private long statusExpires;

        public MainForm(CoreOperations connection)
        {
            Icon = AppIdentity.Icon;
            aw = connection;
            domain = aw.domain;
            mouseHandler.TheMouseMoved += gmh_TheMouseWheelMoved;
            Application.AddMessageFilter(mouseHandler);
            Start();
        }


        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            AppIdentity.SetTaskbarIcon(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0 && m.Msg == AppIdentity.TaskbarButtonCreated)
                AppIdentity.SetTaskbarIcon(m.HWnd);
        }

        internal static void OpenUrl(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }

        public string T(string n)
        {
            if (!DesignMode)
                return i18n.GetXml(n);
            else return n;
        }

        private void gmh_TheMouseWheelMoved()
        {
            if (!started || closing)
                return;

            Point cur_pos = System.Windows.Forms.Cursor.Position;
            if (diff_browser.RectangleToScreen(diff_browser.DisplayRectangle).Contains(cur_pos))
            {
                diff_browser.FocusView();
            }
            else if (listbox.RectangleToScreen(listbox.DisplayRectangle).Contains(cur_pos))
            {
                listbox.Focus();
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
            HandleShortcut(keyData) || base.ProcessCmdKey(ref msg, keyData);

        private bool HandleShortcut(Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F) && diff_browser.FindInPreview())
                return true;
            if (diff_browser.IsEditing)
                return false;

            if (running && current_revision != null)
            {
                if (keyData == AllHotKeys.list["review"].key)
                {
                    DoReviewArticle(!review_button.Checked); return true;
                }
                else if (keyData == AllHotKeys.list["next"].key)
                {
                    DoNextArticle(); return true;
                }
                else if (keyData == AllHotKeys.list["revert"].key)
                {
                    DoRevertArticle(); return true;
                }
                else if (keyData == AllHotKeys.list["scroll"].key)
                {
                    diff_browser.ScrollPage();
                    return true;
                }
                else if (keyData == AllHotKeys.list["authors"].key)
                {
                    ToggleAuthors();
                    return true;
                }
            }
            return false;
        }


        private async void Form1_Load(object sender, EventArgs e)
        {
            UpdateLanguage();
            try
            {
                await diff_browser.InitializeAsync();
            }
            catch (Exception error)
            {
                if (closing || Disposing || IsDisposed)
                    return;
                MessageBox.Show(this, "Unable to start Microsoft Edge WebView2.".T() + "\n" + error.Message, T("Error"));
                Close();
                return;
            }
        }

        // Глобальные функции


        public void Start()
        {
            System.Windows.Forms.Control.CheckForIllegalCrossThreadCalls = false;

            StreamConfig.LoadOptions();

            InitForm();
            StartMainThreads();

            started = true;
        }

        public void CheckEventsThread()
        {
            while (!closing)
            {
                Thread.Sleep(70);
                try
                {
                    Invoke(tevent);
                }
                catch { continue; }
            }
        }

        public void Start_Work()
        {
            try
            {
                ActivateAll();
                aw.updating = false;

                running = true;
                current_revision = null;
                feedLoaded = false;
                feedEmpty = false;
                feedFailed = false;
                SwitchNewMode(StreamConfig.GetMode() == 0);
                aw.Update();
                UpdateStatistics();
                SwitchView(0);

                SwitchRevbox(false);
                SwitchListbox(true);
            }
            catch { }
        }

        public void Stop_Work()
        {
            if (!de.CanLeave())
                return;
            try
            {
                DeactivateAll();
                aw.CancelFeed();
                aw.Clear();
                wl.Clear();
                aw.dc.ClearList();
                aw.rrc.ClearList();
                running = false;
                feedFailed = false;
                SwitchNewMode(false);
                reload.Enabled = feedRestart.Enabled = false;
                ClearBrowsers("");
                SetStatus("");
                reviewedCount.Available = viewedCount.Available = false;
                FitViewToolbar();
                current_revision = null;

                SwitchListbox(false);
                SwitchRevbox(false);
            }
            catch (Exception) { }
        }

        public void NextArticle()
        {
            if (de.CanLeave())
                ShowRevision(aw.GetRevision(), 0);
        }

        public void PrevArticle()
        {
            if (!de.CanLeave())
                return;
            if (!TryShowPreviousRevision())
                MessageBox.Show(this, T("You can't step back!"));
        }

        private bool TryShowPreviousRevision()
        {
            Element previous = aw.GoBack();
            if (previous == null)
                return false;
            ShowRevision(previous, 1);
            return true;
        }

        private void ShowRevision(Element revision, int direction, bool keepFeedPosition = false)
        {
            if (current_revision != null && current_revision != revision)
                aw.dc.Skip(current_revision);

            current_revision = revision;
            current_direction = direction;
            if (revision == null)
            {
                DeactivateAll();
                ClearBrowsers(T("Choose a page from the list or wait for the feed."));
                wl.UpdateItems(aw, null);
                return;
            }

            revision.showed = true;
            ActivateAll();
            wl.UpdateItems(aw, revision, ensureVisible: !keepFeedPosition);
            Invoke(pnp);
        }

        public void ClosingForm()
        {
            closing = true;
            Application.RemoveMessageFilter(mouseHandler);
            aw.CancelFeed();
            aw.dc.Stop();
            aw.rrc.Stop();
        }

        public void InitForm()
        {
            InitializeComponent();
            Shown += (_, _) => AppIdentity.SetTaskbarIcon(Handle);
            ConfigureToolbar();
            ConfigureWorkspace();
            DesktopTheme.Apply(this, borderlessStrips: [pages_tool_panel, revs_tool_panel, diffViewButtons]);
            foreach (var button in pages_tool_panel.Items.OfType<ToolStripButton>())
                button.Margin = new Padding(1, 1, 1, 0);
            FitViewToolbar();
            ApplyWorkspaceColors();
            DeactivateAll();
            wl = new WorkList(listbox);
            listbox.RowClicked += OpenFeedRow;
            rl = new RevList(revbox, components);
            rl.Picked += PickRevision;
            rl.ContextRequested += ShowRevisionMenu;

            ar = new AuthorsRequests(aw);
            de = new DiffEditor(aw);
            diff_browser.WikiOrigin = domain;
            diff_browser.InlineCompare = (from, to, cancellation) =>
            {
                string html = aw.mysite.Compare(from, to, inline: true, cancellation);
                return Options.GetOptionInt("check_links") == 1 ? WBcallback.ProcessPage(html, aw.mysite, "inline-") : html;
            };
            diff_browser.DocumentReady += BrowserReady;
            diff_browser.EditRequested += de.Apply;
            diff_browser.DraftChanged += de.ReloadSavedDiff;
            diff_browser.ExternalLink += OpenUrl;
            diff_browser.ShortcutPressed += key => HandleShortcut(key);
            diff_browser.PointerPressed += CloseMainMenu;
            diff_browser.UserClicked += name =>
            {
                if (!string.IsNullOrWhiteSpace(name))
                    OpenUrl(aw.mysite.PageUrl(WBcallback.UserPage(name)));
            };
            diff_browser.LinkCheck += async (id, title, open) =>
            {
                if (open)
                    OpenUrl(aw.mysite.PageUrl(title));
                else
                    await WBcallback.ShowLink(aw, title, id, diff_browser, OpenPageForReviewAsync);
            };

            this.Text = Version.GetName() + " " + Version.GetVersion();
        }

        private void ApplyWorkspaceColors()
        {
            if (!SystemInformation.HighContrast)
            {
                BackColor = main_panel.BackColor = panel6.BackColor = DesktopTheme.Surface;
                feedSort.FlatAppearance.BorderSize = 0;
                feedHeader.BackColor = feedSort.Parent.BackColor = feedSort.BackColor = DesktopTheme.Surface;
                feedStatus.BackColor = DesktopTheme.Background;
                feedStatus.ForeColor = DesktopTheme.Muted;
                feedOverview.BackColor = DesktopTheme.Background;
                feedOverview.ForeColor = DesktopTheme.Muted;
                feedStatus.Parent.BackColor = DesktopTheme.Background;
                feedCard.BackColor = control_box.BackColor = DesktopTheme.FeedControls;
                splitContainer2.BackColor = DesktopTheme.Background;
                pages_tool_panel.Parent.BackColor = DesktopTheme.Surface;
                diffViewButtons.Parent.BackColor = DesktopTheme.Surface;
                diffViewButtons.Parent.Controls["actionGrip"].BackColor = DesktopTheme.Surface;
                panel5.BackColor = DesktopTheme.Surface;
            }
            diff_browser.ApplyTheme();
            themeToggle.Text = DesktopTheme.IsDark ? "☀" : "☾";
            themeToggle.ToolTipText = themeToggle.AccessibleName = T(DesktopTheme.IsDark ? "Switch to light theme" : "Switch to dark theme");
        }

        private void ConfigureToolbar()
        {
            pages_tool_panel.Items.Clear();
            pages_tool_panel.AccessibleName = T("Review tools");
            pages_tool_panel.Items.AddRange([back_article_button, review_button,
                next_article_button, cancel_button, reject_button, thankButton]);
            thankButton.Click += async (_, _) => await ThankSelectedRevisionAsync();
            pages_tool_panel.CanOverflow = false;
            pages_tool_panel.ShowItemToolTips = true;
            pages_tool_panel.Padding = new Padding(4, 0, 4, 0);

            viewTools = new ToolStrip
            {
                GripStyle = ToolStripGripStyle.Hidden,
                LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow,
                Dock = DockStyle.Top,
                ShowItemToolTips = true
            };
            pro_mode.Text = T("Revisions");
            articleCaption = CreateGroupLabel("Overview");
            infoCaption = CreateGroupLabel("Info");
            browserCaption = CreateGroupLabel("In browser");
            openPageCaption = CreateGroupLabel("Open a page");
            viewTools.Items.AddRange([articleCaption, d_diff, d_view, edit_page_button,
                new ToolStripSeparator(), infoCaption, show_user_info_button, pro_mode, new ToolStripSeparator(),
                browserCaption, button_show_in_browser, button_show_stable_version_in_browser, diff_button,
                show_history_in_browser, edit_inside_wikipedia, new ToolStripSeparator(), openPageCaption, open_page_button]);
            open_page_button.AutoSize = false;
            viewTools.SizeChanged += (_, _) => FitViewToolbar();
            viewTools.DpiChangedAfterParent += (_, _) => FitViewToolbar();
            revs_tool_panel.Items.Clear();
            revs_tool_panel.Items.AddRange([p_back, p_review, p_next, p_gmc]);
            revs_tool_panel.ShowItemToolTips = true;
            revs_tool_panel.Visible = false;

            ConfigureMainMenu();
            themeToggle = new ToolStripButton
            {
                Name = DesktopTheme.ThemeButton, Alignment = ToolStripItemAlignment.Right,
                Overflow = ToolStripItemOverflow.Never, Enabled = !SystemInformation.HighContrast
            };
            themeToggle.Click += (_, _) =>
            {
                DesktopTheme.SetDarkMode(!DesktopTheme.IsDark);
                Options.SetOption(Options.DarkTheme, DesktopTheme.IsDark ? 1 : 0);
                Options.SaveOptions();
                DesktopTheme.Apply(this, recolor: true, borderlessStrips: [pages_tool_panel, revs_tool_panel, diffViewButtons]);
                ApplyWorkspaceColors();
            };
            reviewedCount = CreateProgressBadge(reviewed: true);
            viewedCount = CreateProgressBadge(reviewed: false);
            diffViewButtons = CreateDiffViewButtons();
            ApplyDiffView();
            feedVisibility = new ToolStripButton(T("Page list"))
            {
                Name = DesktopTheme.SidebarButton,
                Alignment = ToolStripItemAlignment.Right,
                Overflow = ToolStripItemOverflow.Never,
                ToolTipText = T("Toggle page list"),
                Checked = true
            };
            feedVisibility.Click += (_, _) => SwitchListbox(!list_visible);
            viewTools.Items.AddRange([feedVisibility, themeToggle, viewedCount, reviewedCount]);
            UpdateStatistics();
        }

        private void ConfigureMainMenu()
        {
            MainMenuStrip = main_menu;
            main_menu.ShowItemToolTips = true;
            var application = new ToolStripMenuItem(T("Application"));
            application.DropDownItems.Add(new ToolStripMenuItem(T("Options"), null, (_, _) => DoOpenSettings()));
            application.DropDownItems.Add(new ToolStripMenuItem(T("Change account"), null, (_, _) => ChangeAccount()));
            application.DropDownItems.Add(new ToolStripSeparator());
            application.DropDownItems.Add(new ToolStripMenuItem(T("Exit"), null, (_, _) => Close()));

            var information = new ToolStripMenuItem(T("Information"));
            var checkVersion = new ToolStripMenuItem(T("Check for a new version"));
            checkVersion.Click += async (_, _) => await CheckVersionAsync(checkVersion);
            information.DropDownItems.Add(checkVersion);
            if (aw.mysite.IsRussianWikipedia)
            {
                information.DropDownItems.Add(new ToolStripMenuItem(T("Edits tagged Sweep-Net"), null, (_, _) =>
                    OpenUrl("https://ru.wikipedia.org/wiki/Служебная:Свежие_правки?days=30&limit=500&tagfilter=" + MediaWikiSite.EditTag)));
            }
            information.DropDownItems.Add(new ToolStripMenuItem(T("Patrol log"), null, (_, _) =>
                OpenUrl(aw.mysite.PatrolLogUrl)));
            information.DropDownItems.Add(new ToolStripSeparator());
            information.DropDownItems.Add(new ToolStripMenuItem(T("About"), null, (_, _) => DoOpenAboutForm()));

            actionStatus = new ToolStripLabel { Alignment = ToolStripItemAlignment.Right, Margin = new Padding(8, 1, 0, 1) };
            var readOnly = new ToolbarBadge(() => DesktopTheme.Warning)
            {
                Text = T("Read-only · no patrol rights"),
                Alignment = ToolStripItemAlignment.Right,
                ToolTipText = PatrolUnavailableHint,
                Available = !aw.mysite.HasReviewRight,
                Padding = new Padding(9, 1, 9, 1),
                Margin = new Padding(8, 1, 4, 1)
            };
            main_menu.Items.AddRange([application, information, readOnly, actionStatus]);
        }

        private void CloseMainMenu()
        {
            foreach (var item in main_menu.Items.OfType<ToolStripMenuItem>())
                if (item.DropDown.Visible)
                    item.HideDropDown();
        }

        private async Task CheckVersionAsync(ToolStripMenuItem command)
        {
            command.Enabled = false;
            string title = command.Text;
            try
            {
                System.Version published = await Task.Run(WikiRelease.Latest);
                if (closing || IsDisposed)
                    return;

                int comparison = WikiRelease.CompareToInstalled(published);
                string message = comparison switch
                {
                    > 0 => string.Format(T("Sweep-Net {0} is available."), published),
                    < 0 => string.Format(T("Wikipedia lists Sweep-Net {0}. Your version {1} is newer."), published, Version.GetVersion()),
                    _ => string.Format(T("You have the latest version of Sweep-Net ({0})."), Version.GetVersion())
                };
                MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (comparison > 0 && !closing)
                    OpenUrl(WikiRelease.ArticleUrl);
            }
            catch (Exception error)
            {
                if (!closing && !IsDisposed)
                    MessageBox.Show(this, T("Could not check the latest version.") + "\n\n" + error.Message,
                        title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!closing && !IsDisposed)
                    command.Enabled = true;
            }
        }

        private ToolStrip CreateDiffViewButtons()
        {
            var strip = new ToolStrip
            {
                AccessibleName = T("Display"), GripStyle = ToolStripGripStyle.Hidden,
                CanOverflow = false, Dock = DockStyle.None, AutoSize = false, ShowItemToolTips = true
            };
            strip.Items.Add(CreateGroupLabel("Display"));
            string[] labels = ["Colored", "Wikipedia style", "Inline"];
            string[] symbols = ["▧", "◫", "≡"];
            string[] names = ["diff_view_color", "diff_view_wiki", "diff_view_inline"];
            for (int i = 0; i < labels.Length; i++)
            {
                var mode = (DiffView)i;
                string label = T(labels[i]);
                var choice = new ToolStripButton(symbols[i])
                {
                    Name = names[i], AccessibleName = label, ToolTipText = label, Overflow = ToolStripItemOverflow.Never
                };
                choice.Click += (_, _) =>
                {
                    Options.SetOption(Options.DiffView, (int)mode);
                    Options.SaveOptions();
                    ApplyDiffView();
                };
                strip.Items.Add(choice);
            }
            return strip;
        }

        private void ApplyDiffView()
        {
            var buttons = diffViewButtons.Items.OfType<ToolStripButton>().ToArray();
            int current = Math.Clamp(Options.GetOptionInt(Options.DiffView), 0, buttons.Length - 1);
            for (int i = 0; i < buttons.Length; i++)
                buttons[i].Checked = i == current;
            diff_browser.SetDiffView((DiffView)current);
        }

        private static ToolbarBadge CreateProgressBadge(bool reviewed) => new(
            () => reviewed ? DesktopTheme.Success : DesktopTheme.Accent,
            () => reviewed && DesktopTheme.IsDark ? Color.FromArgb(23, 44, 41) : DesktopTheme.Surface)
        {
            Alignment = ToolStripItemAlignment.Right, Overflow = ToolStripItemOverflow.Never,
            Padding = new Padding(9, 1, 9, 1), Margin = new Padding(3, 1, reviewed ? 2 : 8, 1)
        };

        private ToolStripLabel CreateGroupLabel(string title) => new(T(title))
        {
            Font = new Font(pages_tool_panel.Font, FontStyle.Bold),
            ForeColor = DesktopTheme.Muted,
            Margin = new Padding(5, 0, 4, 0)
        };

        private static int CommandWidth(ToolStripItem item) =>
            (item.AutoSize ? item.GetPreferredSize(Size.Empty).Width : item.Width) + item.Margin.Horizontal;

        private void FitViewToolbar()
        {
            if (viewTools.ClientSize.Width <= 0)
                return;

            var buttons = viewTools.Items.OfType<ToolStripButton>().ToArray();
            int normalWidth = viewTools.LogicalToDeviceUnits(DesktopTheme.ToolbarButtonSize.Width);
            Size displaySize = viewTools.LogicalToDeviceUnits(DesktopTheme.DisplayButtonSize);
            var displayButtons = buttons.Where(button => button.Name is DesktopTheme.ThemeButton or DesktopTheme.SidebarButton).ToArray();
            int commandCount = buttons.Length - displayButtons.Length - 1;
            int lookupWidth = viewTools.LogicalToDeviceUnits(DesktopTheme.ToolbarButtonSize.Height);
            int overhead = viewTools.Padding.Horizontal + 8 + buttons.Sum(button => button.Margin.Horizontal) +
                viewTools.Items.OfType<ToolStripSeparator>().Sum(CommandWidth) +
                viewTools.Items.OfType<ToolbarBadge>().Where(badge => badge.Available).Sum(CommandWidth) +
                displayButtons.Length * displaySize.Width + lookupWidth + CommandWidth(openPageCaption);
            int available = viewTools.ClientSize.Width - overhead;
            bool showCaptions = available >= commandCount * normalWidth +
                CommandWidth(articleCaption) + CommandWidth(infoCaption) + CommandWidth(browserCaption);
            int buttonWidth = Math.Clamp(available / Math.Max(1, commandCount), 1, normalWidth);
            viewTools.SuspendLayout();
            open_page_button.Size = new Size(lookupWidth, lookupWidth);
            if (!SystemInformation.HighContrast)
            {
                foreach (ToolStripButton button in buttons)
                    if (displayButtons.Contains(button))
                    {
                        if (button.Size != displaySize)
                            button.Size = displaySize;
                    }
                    else if (button != open_page_button && button.Width != buttonWidth)
                        button.Width = buttonWidth;
            }
            articleCaption.Available = infoCaption.Available = browserCaption.Available = showCaptions;
            viewTools.ResumeLayout(performLayout: true);
        }

        private static Panel CenteredStrip(ToolStrip strip, Action<int> fit = null, int rowHeight = 44)
        {
            var host = new Panel { Dock = DockStyle.Top, Margin = Padding.Empty, Height = rowHeight };
            strip.GripStyle = ToolStripGripStyle.Hidden;
            strip.LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow;
            strip.Dock = DockStyle.None;
            strip.AutoSize = false;
            strip.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            host.Controls.Add(strip);
            bool arranging = false;

            void Arrange()
            {
                if (arranging)
                    return;

                arranging = true;
                try
                {
                    int height = fit == null ? host.LogicalToDeviceUnits(rowHeight) : host.Height;
                    strip.SuspendLayout();
                    fit?.Invoke(host.ClientSize.Width);
                    int preferredWidth = strip.Padding.Horizontal + 4 +
                        strip.Items.Cast<ToolStripItem>().Where(item => item.Available).Sum(CommandWidth);
                    int width = Math.Min(host.ClientSize.Width, preferredWidth);
                    if (fit == null && host.MinimumSize.Height != height)
                        host.MinimumSize = new Size(0, height);
                    if (host.Height != height)
                        host.Height = height;
                    strip.Bounds = new Rectangle((host.ClientSize.Width - width) / 2, 0, width, height);
                }
                finally
                {
                    try { strip.ResumeLayout(true); }
                    finally { arranging = false; }
                }
            }

            host.SizeChanged += (_, _) => Arrange();
            host.DpiChangedAfterParent += (_, _) => Arrange();
            if (fit == null)
                strip.LayoutCompleted += (_, _) => Arrange();
            else
                host.Layout += (_, _) => Arrange();
            Arrange();
            return host;
        }

        private const int DefaultActionHeight = 38;
        private int actionHeight = DefaultActionHeight;

        private void FitReviewActions(int width)
        {
            var buttons = pages_tool_panel.Items.OfType<ToolStripButton>().ToArray();
            double scale = actionHeight / (double)DefaultActionHeight;
            thankButton.Margin = new Padding(pages_tool_panel.LogicalToDeviceUnits(15), thankButton.Margin.Top,
                thankButton.Margin.Right, thankButton.Margin.Bottom);
            int overhead = pages_tool_panel.Padding.Horizontal + 4 + buttons.Sum(button => button.Margin.Horizontal);
            int space = width - overhead;
            if (space <= 0)
                return;
            int baseHeight = pages_tool_panel.LogicalToDeviceUnits(DefaultActionHeight);
            int height = Math.Max(1, Math.Min((int)Math.Round(baseHeight * scale),
                (int)(space * (double)DefaultActionHeight / (43 * (buttons.Length - 1) + 30))));
            int side = (int)Math.Round(height * 30.0 / DefaultActionHeight);
            int buttonWidth = Math.Min((space - side) / (buttons.Length - 1), (int)Math.Round(height * 43.0 / DefaultActionHeight));
            foreach (var button in buttons)
                button.Size = button == thankButton ? new Size(side, side) : new Size(buttonWidth, height);
        }

        private void ConfigureActionRow()
        {
            const int rowHeight = 43;
            var row = new Panel { Dock = DockStyle.Top, Height = rowHeight };
            Panel actions = CenteredStrip(pages_tool_panel, FitReviewActions, rowHeight);
            actions.Dock = DockStyle.None;
            var grip = new Panel { Name = "actionGrip", Cursor = Cursors.SizeNS, AccessibleName = "Resize action buttons".T() };
            grip.Paint += (_, e) =>
            {
                int y = grip.Height / 2;
                using var pen = new Pen(grip.Capture || grip.ClientRectangle.Contains(grip.PointToClient(Cursor.Position))
                    ? DesktopTheme.Accent : DesktopTheme.Border, grip.LogicalToDeviceUnits(2));
                e.Graphics.DrawLine(pen, grip.Width / 4, y, grip.Width * 3 / 4, y);
            };
            grip.MouseEnter += (_, _) => grip.Invalidate();
            grip.MouseLeave += (_, _) => grip.Invalidate();
            bool arranging = false;
            int origin = 0, initial = 0;
            grip.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (e.Clicks == 2)
                {
                    grip.Capture = false;
                    actionHeight = DefaultActionHeight;
                    Arrange();
                    return;
                }
                origin = grip.PointToScreen(e.Location).Y;
                initial = actionHeight;
                grip.Capture = true;
            };
            grip.MouseMove += (_, e) =>
            {
                if (!grip.Capture || e.Button != MouseButtons.Left) return;
                int delta = grip.PointToScreen(e.Location).Y - origin;
                actionHeight = Math.Clamp(initial + (int)Math.Round(delta * 96.0 / grip.DeviceDpi), 30, 96);
                Arrange();
            };
            grip.MouseUp += (_, _) => grip.Capture = false;
            row.Controls.Add(feedHeader);
            row.Controls.Add(grip);
            row.Controls.Add(actions);
            row.Controls.Add(diffViewButtons);
            // The centered actions host also spans the empty space beside its buttons.
            diffViewButtons.BringToFront();
            main_panel.Controls.Add(row);
            row.SendToBack();
            viewTools.SendToBack();

            void Arrange()
            {
                if (arranging || row.ClientSize.Width == 0)
                    return;
                arranging = true;
                try
                {
                    int height = row.LogicalToDeviceUnits(actionHeight + 5);
                    int gripHeight = row.LogicalToDeviceUnits(8);
                    int left = -row.Left;
                    for (Control pane = panel5; pane != main_panel; pane = pane.Parent)
                        left += pane.Left;

                    int headerHeight = list_visible ? feedSort.Parent.Height + feedCard.PreferredSize.Height : 0;
                    height = Math.Max(height, headerHeight - gripHeight);
                    // A tall feed header can keep the host size fixed during a short drag.
                    if (actions.Height == height && actions.Width == panel5.ClientSize.Width)
                        actions.PerformLayout();
                    actions.Bounds = new Rectangle(left, 0, panel5.ClientSize.Width, height);
                    int gripWidth = row.LogicalToDeviceUnits(60);
                    int center = left + diff_browser.Left + diff_browser.ClientSize.Width / 2;
                    grip.Bounds = new Rectangle(center - gripWidth / 2, height, gripWidth, gripHeight);
                    foreach (var button in diffViewButtons.Items.OfType<ToolStripButton>())
                        button.Size = row.LogicalToDeviceUnits(DesktopTheme.DisplayButtonSize);
                    int modeWidth = diffViewButtons.Padding.Horizontal + 3 +
                        diffViewButtons.Items.Cast<ToolStripItem>().Sum(CommandWidth);
                    int available = actions.Left + pages_tool_panel.Left - row.LogicalToDeviceUnits(8);
                    bool secondRow = diffViewButtons.Visible && available < modeWidth;
                    diffViewButtons.Bounds = new Rectangle(0, secondRow ? height + gripHeight : 0, modeWidth, secondRow ? row.LogicalToDeviceUnits(37) : height);
                    row.Height = height + gripHeight + (secondRow ? diffViewButtons.Height : 0);
                    feedHeader.Bounds = new Rectangle(row.Width - panel6.Width, row.Height - headerHeight,
                        panel6.Width, headerHeight);
                }
                finally { arranging = false; }
            }

            row.SizeChanged += (_, _) => Arrange();
            row.DpiChangedAfterParent += (_, _) => Arrange();
            diff_browser.SizeChanged += (_, _) => Arrange();
            panel5.SizeChanged += (_, _) => Arrange();
            panel6.SizeChanged += (_, _) => Arrange();
            feedHeader.VisibleChanged += (_, _) => Arrange();
            splitContainer1.SplitterMoved += (_, _) => Arrange();
            splitContainer2.SplitterMoved += (_, _) => Arrange();
            pages_tool_panel.LayoutCompleted += (_, _) => Arrange();
            diffViewButtons.VisibleChanged += (_, _) => Arrange();
            Arrange();
        }

        private void SetRevisionToolsVisible(bool visible) => revs_tool_panel.Visible = visible;

        private void ChangeAccount()
        {
            if (!de.CanLeave())
                return;
            if (MessageBox.Show(this, T("Sign out of Sweep-Net and switch to another account?"), T("Change account"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            try
            {
                RememberedSignIn.Forget();
                if (Version.single)
                {
                    Properties.Settings.Default.i1 = "";
                    Properties.Settings.Default.i2 = "";
                    Options.SetOption(Options.SAVE_PASS, 0);
                    Options.SaveOptions();
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, T("Unable to save local settings"));
                return;
            }

            ChangeAccountRequested = true;
            Close();
        }

        private void ConfigureWorkspace()
        {
            SuspendLayout();
            main_panel.Dock = DockStyle.Fill;
            main_panel.BringToFront();
            main_panel.Padding = new Padding(6, 0, 6, 0);
            splitContainer1.BringToFront();
            splitContainer1.FixedPanel = FixedPanel.Panel1;
            splitContainer1.Panel1Collapsed = true;
            splitContainer2.FixedPanel = FixedPanel.Panel2;
            panel3.Dock = panel5.Dock = panel6.Dock = DockStyle.Fill;
            main_panel.Controls.Add(viewTools);
            panel5.BackColor = DesktopTheme.Surface;
            revbox.IntegralHeight = false;
            listbox.BorderStyle = revbox.BorderStyle = BorderStyle.None;
            revbox.ItemHeight = 23;
            ConfigureFeedControls();
            splitContainer2.SplitterMoved += (_, _) =>
            {
                if (!splitContainer2.Capture)
                    return;
                customFeedWidth = true;
                panel6.SetResizing(true);
                feedHeader.SetResizing(true);
                listbox.Invalidate();
                listbox.Update();
                feedHeader.Update();
            };
            splitContainer2.MouseCaptureChanged += (_, _) =>
            {
                if (splitContainer2.Capture || closing) return;
                panel6.SetResizing(false);
                feedHeader.SetResizing(false);
                if (panel6.Visible) panel6.Refresh();
            };
            splitContainer2.SizeChanged += (_, _) => ApplyDefaultFeedWidth();
            ConfigureFeedSort(AddSidebarHeading(feedHeader, "Pages in the feed", ContentAlignment.MiddleCenter));
            ConfigureActionRow();
            var feedFooter = DialogLayout.Column(DockStyle.Bottom);
            feedFooter.Font = new Font(Font.FontFamily, 9f);
            feedStatus = new Label
            {
                Dock = DockStyle.Top, Height = LogicalToDeviceUnits(20), AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = Padding.Empty
            };
            feedOverview = new Label
            {
                Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(3, 0, 3, 3), Margin = Padding.Empty, Visible = false
            };
            feedStatus.SizeChanged += (_, _) => FitFeedStatus(feedStatus);
            feedOverview.SizeChanged += (_, _) => FitFeedStatus(feedOverview);
            feedFooter.Controls.Add(feedStatus);
            feedFooter.Controls.Add(feedOverview);
            panel6.Controls.Add(feedFooter);
            feedFooter.SendToBack();
            revisionHelp = new Label
            {
                Text = T("Click to see an edit. Ctrl+click to compare two revisions."),
                Dock = DockStyle.Top,
                Padding = new Padding(9, 0, 9, 4)
            };
            panel3.Controls.Add(revisionHelp);
            revisionHelp.SendToBack();
            Panel revisionActions = CenteredStrip(revs_tool_panel);
            panel3.Controls.Add(revisionActions);
            revisionActions.SendToBack();
            AddSidebarHeading(panel3, "Revisions");
            revbox.AccessibleName = T("Revisions");
            revbox.AccessibleDescription = revisionHelp.Text;
            DpiChanged += (_, _) => UpdateListRowHeights();
            Shown += (_, _) => UpdateListRowHeights();
            ResumeLayout(performLayout: true);
        }

        private void ConfigureFeedControls()
        {
            feedCard = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 1,
                Dock = DockStyle.Top,
                Padding = new Padding(7, 2, 7, 2),
                Margin = Padding.Empty
            };
            feedCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            feedCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            feedCard.Paint += (_, e) =>
            {
                if (DesktopTheme.IsDark)
                {
                    using var highlight = new Pen(DesktopTheme.Mix(DesktopTheme.FeedControls, DesktopTheme.Accent, .18f));
                    using var shadow = new Pen(DesktopTheme.Mix(DesktopTheme.Surface, Color.Black, .35f));
                    e.Graphics.DrawLine(highlight, 0, 0, feedCard.Width, 0);
                    e.Graphics.DrawLine(shadow, 0, feedCard.Height - 1, feedCard.Width, feedCard.Height - 1);
                }
                else
                {
                    using var border = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : DesktopTheme.Border);
                    e.Graphics.DrawRectangle(border, 0, 0, feedCard.Width - 1, feedCard.Height - 1);
                }
            };

            feedSettings = new Button { Text = "⚙", UseVisualStyleBackColor = true };
            feedSettings.Click += (_, _) => DoStreamConf();
            feedRestart = new Button { UseVisualStyleBackColor = true };
            feedRestart.Click += (_, _) => RestartStream();
            control_box.Controls.Add(feedSettings);
            control_box.Controls.Add(feedRestart);
            control_box.Controls.SetChildIndex(feedSettings, 0);
            control_box.Controls.SetChildIndex(feedRestart, 1);
            control_box.Controls.SetChildIndex(reload, 1);

            control_box.Visible = true;
            control_box.Anchor = AnchorStyles.None;
            control_box.AutoSize = true;
            control_box.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            control_box.WrapContents = false;
            control_box.Margin = Padding.Empty;
            foreach (Button button in new[] { feedSettings, feedRestart, reload, start, pause })
            {
                button.Margin = new Padding(2, 0, 2, 0);
                button.Size = FeedButtonSize;
                button.Text = "";
            }
            PaintFeedSymbol(feedSettings, FeedIcon.Settings, () => list_visible && ShowStartHint && !running);
            PaintFeedSymbol(feedRestart, FeedIcon.Restart);
            PaintFeedSymbol(reload, FeedIcon.LoadMore);
            PaintFeedSymbol(start, FeedIcon.Play);
            PaintFeedSymbol(pause, FeedIcon.Pause);
            start.Visible = pause.Visible = false;
            feedCountVisibility = CreateFeedOption(FeedIcon.PendingCount, Options.ShowPendingCounts);
            feedPendingVisibility = CreateFeedOption(FeedIcon.PendingAge, Options.ShowPendingAges);
            feedAgeVisibility = CreateFeedOption(FeedIcon.LatestAge, Options.ShowEditAges);
            feedSizeVisibility = CreateFeedOption(FeedIcon.Size, Options.ShowEditSizes);
            feedCountVisibility.Margin = new Padding(8, 0, 2, 0);
            control_box.Controls.AddRange([feedCountVisibility, feedPendingVisibility, feedAgeVisibility, feedSizeVisibility]);
            listbox.ShowEditDetails(feedAgeVisibility.Checked, feedSizeVisibility.Checked, feedPendingVisibility.Checked, feedCountVisibility.Checked);
            feedCard.Controls.Add(control_box, 0, 0);

            feedHeader.Controls.Add(feedCard);
            feedCard.SendToBack();
            UpdateFeedMinimumWidth();
        }

        private void UpdateFeedMinimumWidth()
        {
            Size actionSize = LogicalToDeviceUnits(FeedButtonSize);
            Size displaySize = LogicalToDeviceUnits(DesktopTheme.DisplayButtonSize);
            foreach (ButtonBase button in control_box.Controls.OfType<ButtonBase>())
            {
                Size size = button is FeedOptionButton ? displaySize : actionSize;
                if (button.Size != size)
                    button.Size = size;
            }
            Control[] controls = liveFeed
                ? [feedSettings, reload, feedRestart, pause, feedCountVisibility, feedPendingVisibility, feedAgeVisibility, feedSizeVisibility]
                : [feedSettings, reload, feedRestart, feedCountVisibility, feedPendingVisibility, feedAgeVisibility, feedSizeVisibility];
            int feedWidth = Math.Max(LogicalToDeviceUnits(230),
                feedCard.Padding.Horizontal + controls.Sum(control => control.Width + control.Margin.Horizontal));
            int diffWidth = LogicalToDeviceUnits(192);
            MinimumSize = LogicalToDeviceUnits(new Size(720, 430));
            splitContainer1.Panel1MinSize = LogicalToDeviceUnits(170);
            int workspaceWidth = diffWidth + (list_visible ? feedWidth + splitContainer2.SplitterWidth : 0);
            splitContainer1.Panel2MinSize = workspaceWidth;
            splitContainer2.Panel1MinSize = diffWidth;
            int feedLimit = splitContainer2.ClientSize.Width - feedWidth - splitContainer2.SplitterWidth;
            if (!splitContainer2.Panel2Collapsed && feedLimit >= diffWidth && splitContainer2.SplitterDistance > feedLimit)
                splitContainer2.SplitterDistance = feedLimit;
            splitContainer2.Panel2MinSize = feedWidth;
            ApplyDefaultFeedWidth();
        }

        private void ApplyDefaultFeedWidth()
        {
            if (customFeedWidth || splitContainer2.Panel2Collapsed || !IsHandleCreated || IsDisposed)
                return;
            int available = splitContainer2.ClientSize.Width - splitContainer2.SplitterWidth;
            int width = Math.Max(splitContainer2.Panel2MinSize, (int)Math.Round(available * 0.15));
            int distance = available - width;
            if (distance >= splitContainer2.Panel1MinSize && distance != splitContainer2.SplitterDistance)
                splitContainer2.SplitterDistance = distance;
        }

        private bool NeedsFeedMetadata => StreamConfig.PendingRevisions != default || StreamConfig.EditAges != default ||
            feedCountVisibility.Checked || feedPendingVisibility.Checked ||
            feedAgeVisibility.Checked || wl.Sort is not (FeedSort.Stream or FeedSort.Title);

        private CheckBox CreateFeedOption(FeedIcon icon, string option)
        {
            var toggle = new FeedOptionButton(icon)
            {
                Appearance = Appearance.Button, Size = DesktopTheme.DisplayButtonSize, Anchor = AnchorStyles.Left,
                Margin = new Padding(2, 0, 2, 0), Checked = Options.GetOptionInt(option) != 0
            };
            toggle.CheckedChanged += (_, _) =>
            {
                listbox.ShowEditDetails(feedAgeVisibility.Checked, feedSizeVisibility.Checked, feedPendingVisibility.Checked, feedCountVisibility.Checked);
                if (!NeedsFeedMetadata)
                    aw.CancelPendingCounts();
                Options.SetOption(option, toggle.Checked ? 1 : 0);
                Options.SaveOptions();
            };
            return toggle;
        }

        private static void PaintFeedSymbol(Button button, FeedIcon icon, Func<bool> showHint = null)
        {
            button.Paint += (_, e) =>
            {
                bool highContrast = SystemInformation.HighContrast;
                if (!highContrast)
                {
                    bool hover = button.ClientRectangle.Contains(button.PointToClient(MousePosition));
                    bool pressed = hover && button.Capture && MouseButtons.HasFlag(MouseButtons.Left);
                    using var backdrop = new SolidBrush(DesktopTheme.FeedControls);
                    e.Graphics.FillRectangle(backdrop, button.ClientRectangle);
                    bool guided = showHint?.Invoke() == true;
                    DesktopTheme.DrawGlassButton(e.Graphics, button.ClientRectangle, DesktopTheme.Accent, button.Enabled,
                        active: false, hover, pressed, guided: guided);
                    if (button.Focused && button.TabStop)
                        ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(button.ClientRectangle, -4, -4));
                }
                DesktopTheme.DrawFeedIcon(e.Graphics, button.ClientRectangle, icon,
                    !button.Enabled ? SystemColors.GrayText : highContrast ? SystemColors.ControlText : DesktopTheme.Accent);
            };
        }

        private void ConfigureFeedSort(Label heading)
        {
            feedSort = new Button();
            feedSort.Paint += (_, e) => DesktopTheme.DrawFeedIcon(e.Graphics, feedSort.ClientRectangle,
                FeedIcon.SortMenu, feedSort.ForeColor);
            heading.Height = 24;
            heading.AutoEllipsis = true;
            heading.Controls.Add(feedSort);
            heading.Padding = new Padding(0, 0, 32, 0);
            feedSort.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            feedSort.Bounds = new Rectangle(heading.Width - 32, 0, 32, heading.Height);
            var menu = new ContextMenuStrip(components);
            feedSort.ContextMenuStrip = menu;
            menu.Opening += (_, _) => DesktopTheme.Apply(menu, recolor: true);
            void Add(FeedSort order, string label)
            {
                var item = new ToolStripMenuItem(label) { Checked = order == FeedSort.Stream };
                item.Click += (_, _) =>
                {
                    foreach (var choice in menu.Items.OfType<ToolStripMenuItem>())
                        choice.Checked = choice == item;
                    wl.Sort = order;
                    wl.UpdateItems(aw, current_revision);
                    feedSort.AccessibleName = T("Sort loaded pages") + " · " + label;
                    feedHints.SetToolTip(feedSort, feedSort.AccessibleName);
                };
                menu.Items.Add(item);
            }
            Add(FeedSort.Stream, T("Feed order"));
            Add(FeedSort.Title, T("By title"));
            menu.Items.Add(new ToolStripSeparator());
            Add(FeedSort.FirstNewest, T("First pending edit") + " · " + T("Newest first"));
            Add(FeedSort.FirstOldest, T("First pending edit") + " · " + T("Oldest first"));
            Add(FeedSort.LatestNewest, T("Latest edit") + " · " + T("Newest first"));
            Add(FeedSort.LatestOldest, T("Latest edit") + " · " + T("Oldest first"));
            menu.Items.Add(new ToolStripSeparator());
            Add(FeedSort.MostPending, T("Most pending revisions first"));
            Add(FeedSort.FewestPending, T("Fewest pending revisions first"));
            feedSort.Click += (_, _) => menu.Show(feedSort, new Point(feedSort.Width, feedSort.Height),
                ToolStripDropDownDirection.BelowLeft);
        }

        private Label AddSidebarHeading(Panel pane, string title, ContentAlignment alignment = ContentAlignment.MiddleLeft)
        {
            var heading = new Label { Text = T(title), Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Dock = DockStyle.Top, Height = 32,
                Padding = alignment == ContentAlignment.MiddleLeft ? new Padding(9, 0, 0, 0) : Padding.Empty,
                TextAlign = alignment };
            pane.Controls.Add(heading);
            heading.SendToBack();
            return heading;
        }

        private void UpdateListRowHeights()
        {
            UpdateFeedMinimumWidth();
            listbox.UpdateRowHeight();
            UpdateFeedStatus();
            revbox.ItemHeight = Math.Max(revbox.Font.Height * 2 + 4, revbox.LogicalToDeviceUnits(43));
            revisionHelp.Height = revisionHelp.Font.Height * 3 + revisionHelp.Padding.Bottom;
        }

        private static void AddHint(ToolTip tooltip, Control control, string text)
        {
            control.AccessibleName = text.T();
            tooltip.SetToolTip(control, control.AccessibleName);
        }

        public void StartMainThreads()
        {
            tevent = new _tevent(CheckEvents);
            pnp = new _pnp(ProcessNextPage);

            Thread tev = new Thread(CheckEventsThread);
            tev.IsBackground = true;
            tev.Start();

        }

        public void CheckEvents()
        {
            if (statusExpires > 0 && Environment.TickCount64 >= statusExpires)
            {
                actionStatus.Text = "";
                statusExpires = 0;
            }
            if (running && !feedFailed)
                aw.RefillFeed();
            if (shownFeedScan != aw.FeedScan || shownFeedUpdating != aw.updating)
                UpdateFeedStatus();
            String ev = aw.GetEvent();
            if (ev == null) { return; }

            switch (ev)
            {
                case "endupdating":
                    feedFailed = false;
                    feedLoaded = true;
                    feedEmpty = aw.GetCountOfAlailableData() == 0;
                    UpdateFeedStatus();
                    if (!feedEmpty)
                    {
                        if (!activated)
                        {
                            ActivateAll();
                        }

                        if (current_revision == null)
                        {
                            NextArticle();
                        }
                    }
                    break;
                case "updatingerr":
                case "upd-ex":
                    ShowFeedError(T("An error occured whlie updating the list! Restart it."));
                    break;
                case "feed-timeout":
                    ShowFeedError(T("The wiki took too long to load the feed. Restart the feed to try again."), timedOut: true);
                    break;
                case "updstarted":
                    UpdateFeedStatus();
                    break;
                case "reviewed":
                    UpdateStatistics();
                    break;
                case "nodata_fin":
                case "nodata":
                    if (current_revision == null)
                    {
                        feedLoaded = true;
                        feedEmpty = true;
                        UpdateFeedStatus();
                    }
                    break;
                case "zero_and_started":
                    MessageBox.Show(T("The list is not yet completely fetched! Wait"));//Списки еще не успели загрузиться! Подождите
                    break;
                case "reverted":
                    SetStatus(T("The changes have been reverted."));
                    break;

                default:
                    if (ev.StartsWith("review-error:", StringComparison.Ordinal))
                    {
                        MessageBox.Show(this, ev["review-error:".Length..], T("Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        break;
                    }
                    if (ev.StartsWith("feed-error:", StringComparison.Ordinal))
                    {
                        ShowFeedError(ev["feed-error:".Length..]);
                        break;
                    }
                    if (current_revision != null)
                    {
                        if (ev.Equals("diff" + current_revision.rand))
                        {
                            if (!de.CanLeave(showDraft: false))
                                return;
                            current_diff = aw.dc.GetRevDiff(current_revision);
                            if (current_diff == null) return;
                            UpdateReviewButton();
                            UpdateThanksButton();
                            String q = current_diff.data;
                            Logging.AddLog("diff for " + current_revision.title + " sent to browser [" + q.Length + "]");
                            pro_mode.Enabled = HasRevisionHistory;
                            if (revisionsRequested && HasRevisionHistory)
                            {
                                if (!pro_mode.Checked)
                                    SwitchView(1);
                                else if (revisionFocus == null)
                                    PopulateRevisionView();
                            }
                            else
                            {
                                if (pro_mode.Checked)
                                    SwitchView(0);
                                de.Initialize(current_diff.pieces, current_diff.element, diff_browser);
                                diff_browser.DocumentText = current_diff.data;
                            }
                            diff_button.Enabled = current_revision.ComparisonBase is { } baseline &&
                                baseline.revid != current_revision.page.curr?.revid;

                        }
                        else if (ev.Equals("skip" + current_revision.rand))
                        {
                            if (!de.CanLeave(showDraft: false))
                                return;
                            de.Stop();
                            if (current_direction == 0 || !TryShowPreviousRevision())
                                NextArticle();
                        }
                        else if (ev.Equals("unreviewed" + current_revision.curr_id))
                        {
                            UpdateReviewButton();
                            UpdateStatistics();
                            SetStatus(T("Unreviewed"));
                        }
                        else if (ev.Equals("reviewed" + current_revision.curr_id))
                        {
                            UpdateReviewButton();
                        }
                        else if (pro_mode.Checked && ev == waiting_diff)
                        {
                            string html = aw.rrc.GetRevDiff(ev);
                            if (html != null)
                            {
                                waiting_diff = null;
                                diff_browser.DocumentText = html;
                            }
                        }
                        else if (show_user_info_button.Checked && ar.result is { ready: true } authors &&
                            authors.page == current_revision.page && AuthorRange() == (authors.start, authors.end) &&
                            ev == "AuthorsReady" + authors.start + "_" + authors.end)
                        {
                            diff_browser.SetAuthors(AuthorsRequests.MakeUpTable(authors), scrollTop: true);
                        }
                    }
                    if (rw_waiting_list != null && ev.StartsWith("reviewed"))
                    {
                        de.Stop();
                        for (int a = 0; a < rw_waiting_list.Count; a++)
                        {
                            if (ev.Equals("reviewed" + rw_waiting_list[a].revid))
                            {
                                rw_waiting_list[a].flagged = true;
                                rw_waiting_list.RemoveAt(a);
                                current_revision.page.UpdateRwStatus();
                                DoProfCheckReviewButton();
                                current_revision.stable_id = current_revision.page.stable?.revid ?? -1;
                                break;
                            }
                        }
                    }
                    else if (rw_waiting_list != null && ev.StartsWith("unreviewed"))
                    {
                        de.Stop();
                        for (int a = 0; a < rw_waiting_list.Count; a++)
                        {
                            if (ev.Equals("unreviewed" + rw_waiting_list[a].revid))
                            {
                                rw_waiting_list[a].flagged = false;
                                rw_waiting_list.RemoveAt(a);
                                current_revision.page.UpdateRwStatus();
                                DoProfCheckReviewButton();
                                current_revision.stable_id = current_revision.page.stable?.revid ?? -1;
                                break;
                            }
                        }
                    }
                    break;

            }
        }

        public void ScrollBrowser() => diff_browser.ScrollToDifference();

        void HideUserInfoBox() => diff_browser.SetAuthors("");

        private void ToggleAuthors()
        {
            show_user_info_button.Checked = !show_user_info_button.Checked;
            if (show_user_info_button.Checked)
                ShowUserInfoBox();
            else
                HideUserInfoBox();
        }

        private void ShowUserInfoBox()
        {
            if (current_diff?.element != current_revision || current_revision == null)
                return;
            var (start, end) = AuthorRange();
            if (end > 0)
                ar.RequestAuthors(current_revision.page, start, end);
        }

        private (long Start, long End) AuthorRange()
        {
            if (pro_mode.Checked)
            {
                if (curr2a == null || curr2b == null)
                    return (-1, 0);
                long earlier = curr2a.revision.revid;
                long later = curr2b.revision.revid;
                return (IsRevisionPreview || earlier == later ? later - 1 : earlier, later);
            }

            SweepNetPage page = current_revision.page;
            return (current_revision.ComparisonBase?.revid ?? -1, page.curr?.revid ?? 0);
        }

        private void SetEnable(bool value)
        {
            activated = value;

            bool canChange = value && aw.mysite.HasReviewRight;
            UpdateReviewButton();
            reject_button.Enabled = edit_page_button.Enabled =
                cancel_button.Enabled = edit_inside_wikipedia.Enabled = canChange;
            button_show_stable_version_in_browser.Enabled = value;
            next_article_button.Enabled = value;
            diff_button.Enabled = value;
            button_show_in_browser.Enabled = value;
            show_history_in_browser.Enabled = value;
            back_article_button.Enabled = value;
            d_diff.Enabled = value;
            d_view.Enabled = value;
            feedRestart.Enabled = value || running;
            show_user_info_button.Enabled = value;
            open_page_button.Enabled = !openingPage;
            UpdateThanksButton();
            UpdateStartHint();
            if (value == false) { pro_mode.Enabled = value; }
        }

        public void DeactivateAll()
        {
            SetEnable(false);
            SwitchView(0);
            current_diff = null;
            de?.Stop();
            diff_browser.DocumentText = "<html><body><main class=\"sweep-start\"><h1>Sweep-Net</h1><p>" +
                HttpUtility.HtmlEncode(T("Choose a page from the list on the right to review its changes.")) + "</p><p>" +
                HttpUtility.HtmlEncode(T("To choose what to review, open Feed settings. To enter a title, click Open page.")) +
                "</p></main></body></html>";
        }

        public void ActivateAll()
        {
            SetEnable(true);
        }

        private void SetStatus(string message)
        {
            actionStatus.Text = message;
            statusExpires = message.Length == 0 ? 0 : Environment.TickCount64 + 8000;
        }

        private void UpdateFeedStatus()
        {
            shownFeedUpdating = aw.updating;
            shownFeedScan = aw.FeedScan;
            bool showScan = running && !liveFeed && !feedFailed && shownFeedScan != null;
            bool technicalBatch = showScan && shownFeedScan.Stage == FeedScanStage.Found && aw.IsTechnicalFeed;
            bool canContinue = showScan && !shownFeedUpdating && (shownFeedScan.Stage == FeedScanStage.Paused || technicalBatch);
            string hint = null;
            bool listMode = !liveFeed && StreamConfig.GetWMode() == WorkMode.List;
            reload.Enabled = running && !shownFeedUpdating && !listMode &&
                (liveFeed || feedFailed || shownFeedScan?.Stage != FeedScanStage.Exhausted);
            string stateText;
            if (!running)
                stateText = "";
            else if (feedFailed)
            {
                stateText = T(feedTimedOut ? "Wiki timed out · retry the feed" : "Feed paused · restart to retry");
                if (shownFeedScan != null)
                    stateText += Environment.NewLine + DescribeScanCount(shownFeedScan);
                hint = feedErrorDetails;
            }
            else if (showScan)
            {
                var scan = shownFeedScan;
                string state = scan.Stage switch
                {
                    FeedScanStage.Requesting => T("Waiting for the wiki to return pages…"),
                    FeedScanStage.Checking => string.Format(T("Checking this batch: {0:N0} pages…"), scan.BatchSize),
                    FeedScanStage.Paused => T("Paused: no new matches"),
                    FeedScanStage.Exhausted => T("Search finished · no more matches"),
                    _ => T("Batch loaded · more pages available")
                };
                string caption = scan.Stage switch
                {
                    FeedScanStage.Found when technicalBatch => T(shownFeedUpdating ? "Loading edit details" : "Queue ready"),
                    FeedScanStage.Found => T("Batch ready"),
                    FeedScanStage.Exhausted => T("Search finished"),
                    _ => state
                };
                stateText = caption + " · " + DescribeScanCount(scan);
                if (scan.Stage == FeedScanStage.Paused)
                    stateText += Environment.NewLine + "▶+ " + T("Continue searching");
                hint = canContinue
                    ? T("There are more pages to check. Continue from the current position or change the filters.")
                    : state;
            }
            else if (!liveFeed)
                stateText = T(aw.updating || !feedLoaded ? "Waiting for the wiki to return pages…" : feedEmpty ? "No pages in the feed" : "Feed refreshed");
            else if (!timer2.Enabled)
                stateText = T("Automatic refresh paused");
            else if (aw.updating)
                stateText = T("Refreshing the feed…");
            else if (feedLoaded)
                stateText = string.Format(T("Auto-refresh every {0} s"), TimeSpan.FromMilliseconds(timer2.Interval).TotalSeconds);
            else
                stateText = T("Connecting to the feed…");
            SetFeedLabel(feedStatus, stateText);
            UpdateFeedOverview();
            DoUpdateTraffic();
            if (feedHints != null)
            {
                string restartHint = T(feedFailed ? "Retry loading the feed" :
                    shownFeedScan?.Stage == FeedScanStage.Paused ? "Continue searching" : "Start the feed from the beginning");
                feedRestart.AccessibleName = restartHint;
                SetFeedHint(feedRestart, restartHint);
                reload.AccessibleName = T(feedFailed ? "Retry loading the feed" : liveFeed ? "Refresh feed" : "Load more pages");
                string rules = running ? DescribeFeedBatch() : null;
                SetFeedHint(reload, reload.AccessibleName + Environment.NewLine + rules);
                SetFeedHint(feedStatus, string.Join(Environment.NewLine, new[] { hint, rules }.Where(t => !string.IsNullOrEmpty(t))));
            }
        }

        private string DescribeFeedBatch()
        {
            var mode = StreamConfig.GetWMode();
            if (liveFeed) return string.Format(T("Refresh the latest edits (up to {0} per request)."), Options.GetOption("recent_count"));

            if (mode == WorkMode.List) return T("The entire list is already loaded.");
            int size = mode == WorkMode.Contribution ? Math.Min(aw.count_p, 50) : aw.count_p;
            string source = mode switch
            {
                WorkMode.Contribution => T("Contributions") + " · " + StreamConfig.GetUser(),
                WorkMode.UnreviewedArticles => T("Unreviewed pages"),
                _ => StreamConfig.GetSubmode_1() switch
                {
                    StreamConfig.PendingMarkupAddition => T("Minor technical edit"),
                    StreamConfig.PendingWikiProject => T("WikiProject") + " · " + StreamConfig.GetOption("wiki_project"),
                    StreamConfig.PendingStabilized => T("Stabilized pages"),
                    StreamConfig.PendingDisambiguation => T("Disambiguation pages"),
                    0 => T("Newest first"),
                    1 => T("Oldest first"),
                    2 => T("From a date") + " · " + StreamConfig.GetStart_1(),
                    3 => T("From your watchlist"),
                    4 => T("Random position"),
                    5 => T("From a category") + " · " + StreamConfig.GetParamCategory(),
                    _ => T("Re-review")
                }
            };
            var lines = new List<string> { source };
            if (aw.IsProjectFeed)
                lines.Add(string.Format(T("Category: up to {0} entries per request. Check up to {1} pages at a time."),
                    WikiProjectFeed.CategoryBatchSize, WikiProjectFeed.SubjectBatchSize));
            else if (mode == WorkMode.DatedArticles && StreamConfig.GetSubmode_1() == StreamConfig.PendingStabilized &&
                StreamConfig.GetDirection() != "auto")
                size = 50;
            if (!aw.IsProjectFeed)
                lines.Add(string.Format(T("Up to {0} entries per request before filtering."), size));
            if (aw.IsTechnicalFeed || mode == WorkMode.Contribution)
                lines.Add(string.Format(T("Without matches, pause after {0} batches or {1} s."),
                    CoreOperations.TechnicalSearchBatchLimit, CoreOperations.TechnicalSearchTimeSlice.TotalSeconds));
            if (aw.IsTechnicalFeed)
            {
                var rules = StreamConfig.TechnicalEditFilter;
                lines.Add(T(StreamConfig.GetDirection() == "older" ? "Oldest first" : "Newest first"));
                lines.Add(T("Maximum pending revisions") + ": " + rules.MaxEdits);
                AddRule("Templates", TechnicalChange.Template, TechnicalChange.RemoveTemplate, rules.MaxTemplates);
                AddRule("Categories", TechnicalChange.Category, TechnicalChange.RemoveCategory, rules.MaxCategories);
                AddRule("Files", TechnicalChange.File, TechnicalChange.RemoveFile, rules.MaxFiles);
                AddRule("Wikilinks", TechnicalChange.Wikilinks, TechnicalChange.RemoveLink);
                AddRule("Punctuation", TechnicalChange.Punctuation, TechnicalChange.RemovePunctuation);
                AddRule("Special characters", TechnicalChange.Symbols, TechnicalChange.RemoveSymbols);
                if (rules.Includes(TechnicalChange.Marks))
                    lines.Add(T("Punctuation and special characters per edit") + ": " + rules.MaxSymbols);

                void AddRule(string name, TechnicalChange add, TechnicalChange remove, int? limit = null)
                {
                    if (!rules.Includes(add | remove)) return;
                    string signs = (rules.Includes(add) ? "+" : "") + (rules.Includes(remove) ? "−" : "");
                    lines.Add($"{T(name)}  {signs} {limit}".TrimEnd());
                }
            }
            int maxDiff = StreamConfig.GetOptionInt("max_diff");
            if (maxDiff > 0) lines.Add(T("Maximum diff size (bytes)") + ": " + maxDiff);
            var range = StreamConfig.PendingRevisions;
            if (range.Min > 0 || range.Max > 0)
                lines.Add(T("Pending revisions") + $": {range.Min}–" + (range.Max > 0 ? range.Max.ToString() : "∞"));
            if (shownFeedScan?.Stage != FeedScanStage.Exhausted)
                lines.Add(T("Append matches from the current position."));
            return string.Join(Environment.NewLine, lines);
        }

        private string DescribeScanCount(FeedScanProgress scan)
        {
            int? total = scan.Total ?? (scan.Stage == FeedScanStage.Exhausted ? scan.Examined : null);
            return total.HasValue
                ? string.Format(T("Scanned: {0:N0} of {1:N0}"), scan.Examined, total.Value)
                : string.Format(T("Scanned: {0:N0}"), scan.Examined);
        }

        private void UpdateFeedOverview()
        {
            feedOverview.Visible = running;
            if (!running)
                return;

            FeedOverview progress = aw.GetFeedOverview();
            string loaded = string.Format(T("Loaded: {0:N0} of {1:N0}"), progress.Loaded, progress.Total);
            if (progress.Loading > 0)
                loaded += " · " + string.Format(T("Queued: {0:N0}"), progress.Loading);
            string viewed = string.Format(T("Viewed: {0:N0}"), progress.Viewed);
            string reviewed = string.Format(T("Reviewed: {0:N0}"), progress.Reviewed);
            feedProgressHint = viewed + " · " + reviewed + Environment.NewLine +
                T("Counts refer to pages currently in the feed. More may be found while searching.");
            var lines = new List<string> { loaded };
            if (progress.Reverted > 0)
                lines.Add(string.Format(T("Reverted: {0:N0}"), progress.Reverted));
            if (progress.Errors > 0)
                lines.Add(string.Format(T("Pages with errors: {0:N0}"), progress.Errors));
            if (reviewInProgress)
                lines.Add(T("Updating the review mark…"));
            else if (current_revision != null && current_diff == null)
                lines.Add(T("Loading revision…"));
            SetFeedLabel(feedOverview, string.Join(Environment.NewLine, lines));
            SetFeedHint(feedOverview, string.Format(T("Left to review: {0:N0}"), progress.Remaining) +
                Environment.NewLine + T("Counts refer to pages currently in the feed. More may be found while searching."));
        }

        private void SetFeedHint(Control control, string hint)
        {
            if (feedHints != null && feedHints.GetToolTip(control) != (hint ?? ""))
                feedHints.SetToolTip(control, hint);
        }

        private void SetFeedLabel(Label label, string value)
        {
            if (label.Text != value)
                label.Text = value;
            FitFeedStatus(label);
        }

        private void FitFeedStatus(Label label)
        {
            if (label.Width <= label.Padding.Horizontal)
                return;
            Size measured = TextRenderer.MeasureText(label.Text, label.Font,
                new Size(label.Width - label.Padding.Horizontal, int.MaxValue), TextFormatFlags.WordBreak);
            int height = Math.Max(LogicalToDeviceUnits(20), measured.Height + label.Padding.Vertical + LogicalToDeviceUnits(2));
            if (label.Height != height)
                label.Height = height;
        }

        private void ShowFeedError(string message, bool timedOut = false)
        {
            if (feedFailed)
                return;
            feedFailed = true;
            feedTimedOut = timedOut;
            feedErrorDetails = message;
            timer2.Enabled = false;
            UpdateFeedButtons();
        }

        public void ClearBrowsers(String text)
        {
            diff_browser.DocumentText = "<html><body>" + text + "</body></html>";
        }

        public void UpdateStatistics()
        {
            string reviewed = string.Format(T("Reviewed {0}"), aw.pc);
            string viewed = string.Format(T("Viewed {0}"), aw.wc);
            if (reviewedCount.Available && reviewedCount.Text == reviewed && viewedCount.Text == viewed)
                return;

            viewTools.SuspendLayout();
            reviewedCount.Text = reviewed;
            viewedCount.Text = viewed;
            reviewedCount.Available = viewedCount.Available = true;
            FitViewToolbar();
            viewTools.ResumeLayout(performLayout: true);
        }

        public void ProcessNextPage()
        {
            try
            {
                current_diff = null;
                de.Stop();
                if (revisionsRequested && pro_mode.Checked)
                    ResetRevisionSelection();
                else
                    SwitchView(0);
                pro_mode.Enabled = false;
                diff_browser.DocumentText = DiffBase.PageMessage(current_revision.title, T("Loading revision…"));

                if (aw.CanBack()) { back_article_button.Enabled = true; }
                else { back_article_button.Enabled = false; }

                UpdateReviewButton();

                reject_button.Enabled = cancel_button.Enabled = aw.mysite.HasReviewRight && !current_revision.rejected;

                if (current_revision.stable_id == -1) { diff_button.Enabled = false; }
                else { diff_button.Enabled = true; }

                show_user_info_button.Enabled = true;
                aw.dc.RequestData(current_revision);
                UpdateStatistics();
            }
            catch (Exception)
            {
                // MessageBox.Show(e.StackTrace + e.Message);
            }
        }

        public void SwitchNewMode(bool live)
        {
            liveFeed = live;
            timer2.Enabled = live;
            UpdateFeedMinimumWidth();
            UpdateFeedButtons();
        }

        private void UpdateFeedButtons()
        {
            start.Visible = liveFeed && !timer2.Enabled;
            pause.Visible = liveFeed && timer2.Enabled;
            UpdateFeedStatus();
        }

        private bool HasRevisionHistory => current_revision?.revisions?.root.children.Count > 0;

        public void UpdateCurrentDiff()
        {
            if (aw != null && aw.dc != null && current_revision != null) { aw.dc.AddRev_first(current_revision, true, true); }
        }

        public void SwitchView(int prof_mode, bool check = false)
        {
            if (prof_mode == 0)
            {
                if (check && !pro_mode.Checked)
                    return;

                bool wasOpen = pro_mode.Checked;
                pro_mode.Checked = false;
                pro_mode.ToolTipText = T("Show page revisions");
                SetRevisionToolsVisible(false);
                SwitchRevbox(false);
                ResetRevisionSelection();

                if (check && wasOpen && current_diff?.element == current_revision)
                {
                    de.Initialize(current_diff.pieces, current_diff.element, diff_browser);
                    diff_browser.DocumentText = current_diff.data;
                }
                return;
            }

            if (!HasRevisionHistory || pro_mode.Checked)
                return;

            pro_mode.Checked = true;
            pro_mode.ToolTipText = T("Hide page revisions");
            SetRevisionToolsVisible(true);
            SwitchRevbox(true);

            PopulateRevisionView();
        }

        private void ResetRevisionSelection()
        {
            rw_waiting_list = null;
            waiting_diff = null;
            aw.rrc.ClearList();
            previousComparison = null;
            revisionPreviewOverride = null;
            UpdateDiffViewVisibility();
            contextRevision = revisionFocus = curr2a = curr2b = null;
            UpdateThanksButton();
            p_gmc.Enabled = p_back.Enabled = p_next.Enabled = p_review.Enabled = false;
            rl?.Clear();
        }

        private void PopulateRevisionView()
        {
            p_gmc.Checked = prof_group;
            p_gmc.Enabled = true;
            var history = current_revision.revisions;
            var latest = history.root.children[^1].last;
            var stable = history.Get(current_revision.page.stable?.revid ?? -1);
            var earlier = stable == latest ? null : stable;
            earlier ??= PreviousRevision(latest);
            rl.ShowHistory(history, prof_group, earlier, latest);
            ShowRevisionSelection(earlier, latest, latest);
        }

        public void SwitchRevbox(bool s)
        {
            splitContainer1.Panel1Collapsed = !s;
            revbox.Visible = s;
        }

        public void SwitchListbox(bool s)
        {
            list_visible = s;
            feedHeader.Visible = s;
            splitContainer2.Panel2Collapsed = !s;
            UpdateFeedMinimumWidth();
            listbox.Visible = s;
            feedVisibility.Checked = s;
            UpdateStartHint();
            if (s)
                wl?.UpdateItems(aw, current_revision);
        }

        private bool ShowStartHint => current_revision == null && !openingPage;

        private void UpdateStartHint()
        {
            open_page_button.Guided = ShowStartHint;
            open_page_button.Invalidate();
            feedSettings.Invalidate();
        }


        public void TranslateControls(params Component[] controls)
        {
            foreach (Component ctl in controls)
            {
                // if (ctl is UserControl)
                //{


                // if (ctl is ToolStripButton) ((ToolStripButton)ctl).Text = T(((ToolStripButton)ctl).Text);
                if (ctl is ToolStripItem) ((ToolStripItem)ctl).Text = T(((ToolStripItem)ctl).Text);
                else if (ctl is ToolStripMenuItem) ((ToolStripMenuItem)ctl).Text = T(((ToolStripMenuItem)ctl).Text);
                //}
            }
        }

        public void UpdateLanguage()
        {
            // Toolbar
            pro_mode.Text = T("Revisions");
            pro_mode.ToolTipText = T("Show page revisions");
            d_diff.Text = T("Show diffs");
            d_view.Text = T("Preview page");
            TranslateControls(cancel_button, edit_page_button);
            open_page_button.Text = SystemInformation.HighContrast ? "↪" : T("Open a page for review");
            open_page_button.AccessibleName = T("Open a page");
            open_page_button.ToolTipText = T("Open a page for review");
            UpdateThanksButton();
            TranslateControls(button_show_stable_version_in_browser,
                button_show_in_browser, diff_button, button_show_in_browser,
                show_history_in_browser, edit_inside_wikipedia);

            back_article_button.Text = T("Back");
            next_article_button.Text = T("Skip") + " (" + AllHotKeys.list["next"].name + ")";
            UpdateReviewButton();
            reject_button.Text = T("Revert changes") + " (" + AllHotKeys.list["revert"].name + ")";
            show_user_info_button.Text = T("Show information about the editors") + " (" + AllHotKeys.list["authors"].name + ")";

            // (pro)
            p_back.Text = T("Older revision");
            p_next.Text = T("Newer revision");
            p_gmc.Text = T("Group consecutive edits by author");
            p_review.Text = T("Review the selected changes");
            p_review.ToolTipText = aw.mysite.HasReviewRight ? p_review.Text : PatrolUnavailableHint;
            feedHints = new ToolTip(components) { AutoPopDelay = 15000 };
            AddHint(feedHints, feedSort, "Sort loaded pages");
            AddHint(feedHints, feedSettings, "Stream configuration");
            AddHint(feedHints, reload, "Load more pages");
            AddHint(feedHints, start, "Resume feed");
            AddHint(feedHints, pause, "Pause feed");
            AddHint(feedHints, feedCountVisibility, "Pending revisions");
            AddHint(feedHints, feedPendingVisibility, "Age of the first pending edit");
            AddHint(feedHints, feedAgeVisibility, "Age of the latest edit");
            AddHint(feedHints, feedSizeVisibility, "Latest edit size change");
            UpdateFeedButtons();

            // Rev context
            TranslateControls(sourceToolStripMenuItem, ViewToolStripMenuItem, restore_old_v_and_review);
            backToolStripMenuItem.Text = T("Back to comparison");
        }


        // Шаблоны для событий

        internal WikiRevision RevisionForThanks => pro_mode.Checked ? curr2b?.revision : current_revision?.page?.curr;

        private void UpdateThanksButton()
        {
            WikiRevision revision = RevisionForThanks;
            bool sent = revision != null && thanked.Contains(revision.revid);
            string user = revision?.user;
            thankButton.Enabled = activated && !sendingThanks && !sent && revision?.revid > 0 &&
                !string.IsNullOrWhiteSpace(user) && !Tools.IsValidIPAddress(user) &&
                !string.Equals(user, aw.SignedInUser?.Split('@', 2)[0], StringComparison.OrdinalIgnoreCase);
            string label = T(sent ? "Thanks sent" : "Thank the editor");
            thankButton.ToolTipText = thankButton.AccessibleName = label;
            thankButton.Text = SystemInformation.HighContrast ? "♡" : label;
        }

        private async Task ThankSelectedRevisionAsync()
        {
            if (!thankButton.Enabled || RevisionForThanks is not { } revision)
                return;
            string prompt = string.Format(T("Thank {0} for revision {1}?"), revision.user, revision.revid);
            if (MessageBox.Show(this, prompt, T("Thank the editor"), MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            sendingThanks = true;
            UpdateThanksButton();
            try
            {
                await Task.Run(() => aw.mysite.Thank(revision.revid));
                thanked.Add(revision.revid);
                if (!closing && !IsDisposed)
                    SetStatus(T("Thanks sent"));
            }
            catch (Exception error)
            {
                if (!closing && !IsDisposed)
                    MessageBox.Show(this, error.Message, T("Could not send thanks"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                sendingThanks = false;
                if (!closing && !IsDisposed)
                    UpdateThanksButton();
            }
        }

        private static bool CheckingSavedRevision(Element article) =>
            article is { RetainAfterEditOrReview: true } && article.page?.maxid != article.curr_id;

        private void UpdateReviewButton()
        {
            bool checking = CheckingSavedRevision(current_revision);
            review_button.Checked = !checking && current_revision?.reviewed == true;
            review_button.Enabled = activated && aw.mysite.HasReviewRight && !reviewInProgress && !checking;
            string action = T(review_button.Checked ? "Unreview" : "Review");
            review_button.Text = checking ? T("Checking the saved revision…")
                : action + " (" + AllHotKeys.list["review"].name + ")";
            review_button.ToolTipText = aw.mysite.HasReviewRight ? review_button.Text : PatrolUnavailableHint;
        }

        public async void DoReviewArticle(bool s)
        {
            Element article = current_revision;
            if (!aw.mysite.HasReviewRight || article == null || reviewInProgress || !de.CanLeave())
                return;
            if (CheckingSavedRevision(article))
            {
                UpdateReviewButton();
                SetStatus(T("Checking the saved revision…"));
                return;
            }
            long revision = article.curr_id;
            if (revision <= 0)
                return;

            reviewInProgress = true;
            UpdateReviewButton();
            bool success = await Task.Run(() => aw.Review_(revision, s ? 0 : 1));
            reviewInProgress = false;
            if (closing || IsDisposed)
                return;
            UpdateReviewButton();
            if (current_revision != article || article.curr_id != revision)
                return;

            if (s && success)
                NextArticle();
            else if (!s)
            {
                article.RetainAfterEditOrReview = true;
                if (pro_mode.Checked)
                    ResetRevisionSelection();
                aw.UpdateDiff(article);
            }
        }

        public void DoNextArticle()
        {
            NextArticle();
        }

        public void DoPrevArticle()
        {
            PrevArticle();
        }

        public void DoStreamConf()
        {
            if (!de.CanLeave())
                return;
            using var configuration = new StreamConf(aw.mysite.DisambiguationCategory != null, aw, guideStart: ShowStartHint && !running);
            if (configuration.ShowDialog(this) == DialogResult.OK && de.CanLeave())
            {
                Stop_Work();
                Start_Work();
            }
        }

        public void DoCancelInArticle()
        {
            if (!aw.mysite.HasReviewRight || current_revision is not { } target || !de.CanLeave())
                return;
            long latest = target.curr_id;
            long earlier = target.stable_id > 0 ? target.stable_id : target.page?.ComparisonBase?.revid ?? -1;
            if (earlier <= 0 || earlier == latest)
            {
                MessageBox.Show(this, T("No earlier revision to restore."), T("Undo the edit"));
                return;
            }
            using var dialog = TextInputForm.ForUndo(earlier);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            aw.Cancel(latest, earlier, dialog.SummaryText);
            if (current_revision == target)
                NextArticle();
        }

        public void DoListTick()
        {
            if (running && !closing)
            {
                var range = StreamConfig.PendingRevisions;
                var ages = StreamConfig.EditAges;
                bool filtering = range != default || ages != default;
                if (filtering)
                {
                    var now = DateTimeOffset.UtcNow;
                    foreach (var article in aw.GetFeedArticles())
                    {
                        if (article == current_revision)
                            continue;
                        article.ApplyFeedFilters(range, ages, now);
                        if (article.delete_me)
                            aw.dc.Skip(article);
                    }
                }
                if (filtering || (list_visible && NeedsFeedMetadata))
                    aw.UpdatePendingCounts();
            }
            if (!list_visible)
                return;
            wl.UpdateItems(aw, current_revision);
            UpdateFeedStatus();
        }

        public void DoNewModeTick()
        {
            if (feedFailed)
                RetryFeed();
            else
                aw.Update();
        }

        public void DoNewStart()
        {
            timer2.Enabled = true;
            if (feedFailed)
                RetryFeed();
            UpdateFeedButtons();
        }

        public void DoNewPause()
        {
            timer2.Enabled = false;
            UpdateFeedButtons();
        }

        public void DoListBoxIndexChanged() => OpenFeedRow(wl?.SelectedArticle);

        private void OpenFeedRow(Element article)
        {
            if (!running || article == null || article == current_revision)
                return;
            if (!de.CanLeave())
            {
                wl.UpdateItems(aw, current_revision);
                return;
            }

            Element target = aw.OpenRevision(article);
            if (target == null)
            {
                wl.UpdateItems(aw, current_revision);
                SetStatus(T("This page is no longer in the feed."));
                return;
            }

            ShowRevision(target, 0, keepFeedPosition: true);
        }

        public void DoRevertArticle()
        {
            if (!aw.mysite.HasReviewRight || current_revision == null || !de.CanLeave()) { return; }
            aw.Revert(current_revision.curr_id, current_revision.stable_id);
            NextArticle();
        }

        public void DoViewClick() => ShowDiffMode(preview: true);

        public void DoDiffClick() => ShowDiffMode(preview: false);

        private void ShowDiffMode(bool preview)
        {
            if (current_revision == null || !de.CanLeave())
                return;

            if (d_view.Checked != preview)
            {
                d_view.Checked = preview;
                d_diff.Checked = !preview;
                UpdateDiffViewVisibility();
                current_diff = null;
                if (preview)
                    aw.dc.SwitchToView();
                else
                    aw.dc.SwitchToDiffs();
                UpdateCurrentDiff();
            }
            if (pro_mode.Checked && revisionFocus != null)
            {
                previousComparison = null;
                ShowRevisionSelection(curr2a, curr2b, revisionFocus);
            }
        }

        public void DoEditArticle()
        {
            if (!aw.mysite.HasReviewRight || current_revision == null || !de.CanLeave()) { return; }
            using var ed = new Editor(aw.PageCreate(current_revision.title), aw, current_revision);
            ed.ShowDialog(this);
            if (ed.Reviewed)
            {
                NextArticle();
            }
        }

        public void DoOpenDiff()
        {
            if (current_revision == null) { return; }
            var baseline = current_revision.ComparisonBase;
            if (baseline == null || baseline.revid == current_revision.curr_id)
                return;
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?action=historysubmit&diff=" +
                current_revision.curr_id + "&oldid=" + baseline.revid);
        }

        public void DoOpenPage()
        {
            if (current_revision == null) { return; }
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?title=" + HttpUtility.UrlEncode(current_revision.title.Replace(' ', '_')) + "&redirect=no");
        }

        public void DoOpenHistory()
        {
            if (current_revision == null) { return; }
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?title=" + HttpUtility.UrlEncode(current_revision.title.Replace(' ', '_')) + "&action=history");
        }

        public void DoOpenToEdit()
        {
            if (!aw.mysite.HasReviewRight || current_revision == null) { return; }
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?title=" + HttpUtility.UrlEncode(current_revision.title.Replace(" ", "_")) + "&action=edit");
        }

        public void DoOpenStable()
        {
            if (current_revision == null) { return; }
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?oldid=" + current_revision.stable_id);
        }

        public void DoOpenSettings()
        {
            if (!de.CanLeave())
                return;
            using var settings = new SettingsForm();
            if (settings.ShowDialog(this) != DialogResult.OK)
                return;
            if (settings.SelectedLanguage != i18n.CurrentLanguage || settings.SelectedProject != SiteManagerClass.current)
            {
                RequestedLanguage = settings.SelectedLanguage;
                RequestedProject = settings.SelectedProject;
                Close();
                return;
            }
            ApplyDiffView();
            UpdateCurrentDiff();
            aw.dc.FullReset();
        }

        public void DoOpenAboutForm()
        {
            using var about = new AboutForm();
            about.ShowDialog(this);
        }

        private void DoProfCheckReviewButton()
        {
            p_next.Enabled = rl.Adjacent(revisionFocus, newer: true) != null;
            p_back.Enabled = rl.Adjacent(revisionFocus, newer: false) != null;
            if (curr2b == null)
            {
                p_review.Enabled = false;
                return;
            }

            long end = curr2b.revision.revid;
            long start = curr2a == curr2b ? end : curr2a.revision.revid + 1;
            p_review.Enabled = aw.mysite.HasReviewRight;
            p_review.Checked = current_revision.page.list
                .Where(revision => revision.revid >= start && revision.revid <= end)
                .All(revision => revision.flagged);
            p_review.Text = p_review.Checked ? T("Unreview the selected changes") : T("Review the selected changes");
            p_review.ToolTipText = aw.mysite.HasReviewRight ? p_review.Text : PatrolUnavailableHint;
        }

        private static RevisionNode PreviousRevision(RevisionNode revision)
        {
            var previous = revision.prev;
            return previous?.last ?? previous;
        }

        private void PickRevision(RevisionRow row, bool compareWithSelection)
        {
            previousComparison = null;
            var earlier = compareWithSelection && revisionFocus != row.Last
                ? revisionFocus : PreviousRevision(row.First);
            ShowRevisionSelection(earlier, row.Last, row.Last);
        }

        private bool IsRevisionPreview => revisionPreviewOverride ?? d_view.Checked;

        private void UpdateDiffViewVisibility() => diffViewButtons.Visible = !IsRevisionPreview;

        private void ShowRevisionSelection(RevisionNode first, RevisionNode second, RevisionNode focus, bool? preview = null)
        {
            first ??= second;
            (curr2a, curr2b) = first.revision.revid > second.revision.revid ? (second, first) : (first, second);
            revisionFocus = focus;
            revisionPreviewOverride = preview;
            UpdateThanksButton();
            UpdateDiffViewVisibility();
            rl.Highlight(focus, curr2a, curr2b);
            DoProfCheckReviewButton();

            de.Stop();
            diff_browser.DocumentText = DiffBase.PageMessage(current_revision.title, T("Loading revision…"));
            waiting_diff = aw.rrc.Request(curr2a, curr2a == curr2b ? null : curr2b, current_revision, IsRevisionPreview);
        }

        private void ShowRevisionMenu(RevisionRow row, Point point)
        {
            contextRevision = row.Last;
            restore_old_v_and_review.Enabled = aw.mysite.HasReviewRight && contextRevision.revision.revid != current_revision.curr_id;
            backToolStripMenuItem.Enabled = previousComparison.HasValue;
            rev_context.Show(revbox, point);
        }

        private void ShowVersionFromMenu(bool preview)
        {
            if (contextRevision == null)
                return;

            previousComparison ??= (curr2a, curr2b, revisionFocus);
            ShowRevisionSelection(contextRevision, contextRevision, contextRevision, preview);
        }

        public void DoProfReviewSelected(bool gr)
        {
            // MessageBox.Show(gr ? "PAT" : "NPAT");

            if (!aw.mysite.HasReviewRight || curr2a == null || curr2b == null) { return; }

            RevisionNode max = null;
            RevisionNode min = null;
            if (curr2a.revision.revid > curr2b.revision.revid) { max = curr2a; min = curr2b; } else { max = curr2b; min = curr2a; }
            //if (min.count > 1) { min = min.children[0]; }
            long revfin = max.revision.revid;
            long revstart = min.revision.revid == revfin ? revfin : min.revision.revid + 1;
            WikiRevision tmp = null; WikiRevision tmps = null;
            List<WikiRevision> rwlist = new List<WikiRevision>();
            for (int a = 0; a < current_revision.page.list.Count; a++)
            {
                tmp = current_revision.page.list[a];
                if (tmp.revid >= revstart && tmp.revid <= revfin)
                {
                    if (gr == false && tmp.flagged != gr) { rwlist.Add(tmp); }
                    else { tmps = tmp; }
                }
            }
            if (gr && tmps != null) { rwlist.Add(tmps); }
            if (rwlist.Count == 0) { return; }

            List<long> revid = new List<long>();
            for (int a = 0; a < rwlist.Count; a++) { revid.Add(rwlist[a].revid); }

            rw_waiting_list = rwlist;

            if (gr) { aw.ReviewL(revid); }
            else { aw.UnreviewL(revid); }
        }

        public void DoUpdateTraffic()
        {
            if (aw == null || aw.mysite == null) { return; }
            string traffic = string.Format(T("Traffic: sent {0}, received {1}"),
                Tools.BytesCountToString(aw.mysite.BytesSent), Tools.BytesCountToString(aw.mysite.BytesReceived));
            reviewedCount.ToolTipText = (running && feedProgressHint.Length > 0 ? feedProgressHint :
                T("Reviewed / viewed pages")) + Environment.NewLine + traffic;
            viewedCount.ToolTipText = reviewedCount.ToolTipText;
            actionStatus.ToolTipText = traffic;
        }

        // События

        private void Form1_FormClosed(object sender, FormClosedEventArgs e)
        {
            ClosingForm();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.CloseReason == CloseReason.UserClosing && de?.CanLeave() == false)
                e.Cancel = true;
        }

        private void Form1_Activated(object sender, EventArgs e)
        {
            if (startc_showed || closing || Disposing || IsDisposed) { return; }
            startc_showed = true;
            SwitchView(0);
            DeactivateAll();
            DoStreamConf();
        }

        private void review_button_Click(object sender, EventArgs e)
        {
            DoReviewArticle(!review_button.Checked);

        }

        private void toolStripButton3_Click(object sender, EventArgs e)
        {
            NextArticle();
        }

        private void toolStripButton11_Click(object sender, EventArgs e)
        {
            PrevArticle();
        }

        private void cancel_button_Click(object sender, EventArgs e)
        {
            DoCancelInArticle();
        }

        private void timer1_Tick(object sender, EventArgs e)
        {
            DoListTick();
        }

        private void timer2_Tick(object sender, EventArgs e)
        {
            DoNewModeTick();
        }

        private void start_Click(object sender, EventArgs e)
        {
            DoNewStart();
        }

        private void pause_Click(object sender, EventArgs e)
        {
            DoNewPause();
        }

        private void reload_Click(object sender, EventArgs e)
        {
            if (!reload.Enabled) return;
            if (liveFeed || feedFailed)
                DoNewModeTick();
            else
                aw.ResumeFeed(append: true);
            UpdateFeedStatus();
        }

        private void listbox_SelectedIndexChanged(object sender, EventArgs e)
        {
            DoListBoxIndexChanged();
        }

        private void reject_button_Click(object sender, EventArgs e)
        {
            DoRevertArticle();
        }

        private void d_diff_Click(object sender, EventArgs e) => DoDiffClick();

        private void d_view_Click(object sender, EventArgs e) => DoViewClick();

        private void toolStripButton1_Click(object sender, EventArgs e)
        {
            DoEditArticle();
        }

        private void diff_button_Click(object sender, EventArgs e)
        {
            DoOpenDiff();
        }

        private void toolStripButton9_Click(object sender, EventArgs e)
        {
            DoOpenPage();
        }

        private void toolStripButton2_Click(object sender, EventArgs e)
        {
            DoOpenStable();
        }

        private void toolStripButton10_Click(object sender, EventArgs e)
        {
            DoOpenHistory();
        }

        private void toolStripButton5_Click(object sender, EventArgs e)
        {
            DoOpenToEdit();
        }

        private void RestartStream()
        {
            if (feedFailed || aw.FeedScan is { Stage: FeedScanStage.Paused })
            {
                RetryFeed();
                return;
            }
            if (!de.CanLeave())
                return;
            Stop_Work();
            Start_Work();
        }

        private void RetryFeed()
        {
            if (!aw.ResumeFeed())
                return;
            feedFailed = false;
            feedLoaded = false;
            UpdateFeedButtons();
        }

        private void KeyPressHandler(object sender, KeyPressEventArgs e)
        {
            if (!running) { return; }
            if (current_revision == null) { return; }

            if (e.KeyChar == 'j' || e.KeyChar == 'о')
            {
                DoReviewArticle(!review_button.Checked);
            }
            if (e.KeyChar == 'k' || e.KeyChar == 'л')
            {
                DoNextArticle();
            }
            if (e.KeyChar == 'l' || e.KeyChar == 'д')
            {
                DoRevertArticle();
            }
            if (e.KeyChar == ' ')
            {
                diff_browser.ScrollPage();
            }
        }

        private void pro_mode_Click(object sender, EventArgs e)
        {
            if (!de.CanLeave())
                return;
            revisionsRequested = !pro_mode.Checked;
            SwitchView(revisionsRequested ? 1 : 0, true);
        }

        private void p_next_Click(object sender, EventArgs e)
        {
            if (rl.Adjacent(revisionFocus, newer: true) is { } revision)
                PickRevision(revision, compareWithSelection: false);
        }

        private void p_back_Click(object sender, EventArgs e)
        {
            if (rl.Adjacent(revisionFocus, newer: false) is { } revision)
                PickRevision(revision, compareWithSelection: false);
        }

        private void p_gmc_Click(object sender, EventArgs e)
        {
            prof_group = p_gmc.Checked;
            rl.ShowHistory(current_revision.revisions, prof_group, curr2a, curr2b);
            rl.Highlight(revisionFocus, curr2a, curr2b);
            DoProfCheckReviewButton();
        }

        private void p_review_Click(object sender, EventArgs e)
        {
            if (!aw.mysite.HasReviewRight)
                return;
            DoProfReviewSelected(!p_review.Checked);
            if (rl.Adjacent(revisionFocus, newer: true) is { } revision)
                PickRevision(revision, compareWithSelection: false);
        }

        private void backToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (previousComparison is not { } comparison)
                return;
            previousComparison = null;
            rl.ShowHistory(current_revision.revisions, prof_group, comparison.Earlier, comparison.Later);
            ShowRevisionSelection(comparison.Earlier, comparison.Later, comparison.Focus);
        }

        private void sourceToolStripMenuItem_Click(object sender, EventArgs e) => ShowVersionFromMenu(preview: false);

        private void ViewToolStripMenuItem_Click(object sender, EventArgs e) => ShowVersionFromMenu(preview: true);

        private void BrowserReady(object sender, EventArgs e)
        {
            de.OnDocumentReady();
            diff_browser.LoadInline();
            if (show_user_info_button.Checked)
                ShowUserInfoBox();
            else if (Options.GetOptionInt("scroll_diff") == 1)
                diff_browser.ScrollToDifference(keepAuthors: true);
        }

        private void toolStripMenuItem1_Click(object sender, EventArgs e)
        {
            if (!aw.mysite.HasReviewRight || current_revision == null || contextRevision == null)
                return;
            if (MessageBox.Show(T("Do you really want to restore that revision as current?"), "Warning!", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) ==
                DialogResult.Yes)
            {
                aw.Revert(current_revision.curr_id, contextRevision.revision.revid);
                NextArticle();
            }
        }

        private void show_user_info_button_Click(object sender, EventArgs e) => ToggleAuthors();

        private void Form1_KeyDown(object sender, KeyEventArgs e)
        {
            //    this.Text = e.KeyCode == Keys.Q ? "pT" : "pF";
        }

        private void Form1_KeyUp(object sender, KeyEventArgs e)
        {
            //  this.Text = e.KeyCode == Keys.Q ? "uT" : "uF";
        }

        private void toolStripButton1_Click_1(object sender, EventArgs e)
        {
            //  HtmlElement el = webBrowser1.Document.GetElementById("TMP");
            //  if( el!=null)
            //  el.InnerHtml = @"<textarea style=""position:absolute;top:0px;bottom:0px;left:0px;right:0px;width:100%;height:100%;"">eeeeAA</textarea>"; //aw.GetDiffHtml();

        }

        private async void open_page_button_Click(object sender, EventArgs e)
        {
            if (!de.CanLeave())
                return;
            using var input = TextInputForm.ForPageReview();
            if (input.ShowDialog(this) == DialogResult.OK)
                await OpenPageForReviewAsync(input.text.Trim());
        }

        internal async System.Threading.Tasks.Task OpenPageForReviewAsync(string title)
        {
            if (openingPage || string.IsNullOrWhiteSpace(title) || !de.CanLeave())
                return;
            if (title.Contains('|'))
            {
                MessageBox.Show(this, T("Incorrect page name!"), T("Open a page for review"));
                return;
            }

            openingPage = true;
            open_page_button.Enabled = false;
            UpdateStartHint();
            SetStatus(T("Loading revision…"));
            try
            {
                var page = new SweepNetPage(aw.mysite, title);
                bool found = await System.Threading.Tasks.Task.Run(() => page.LoadRevision(-1));
                if (closing || IsDisposed)
                    return;
                if (!found)
                {
                    MessageBox.Show(this, string.Format(T("page \"{0}\" does not exist"), title), T("Open a page for review"));
                    return;
                }

                if (!de.CanLeave())
                    return;
                ShowRevision(aw.OpenPageForReview(page), 0);
                SetStatus(page.curr == page.stable ? T("This page has no pending edits.") : "");
            }
            catch (Exception error)
            {
                if (!closing && !IsDisposed)
                    MessageBox.Show(this, error.Message, T("Error"));
            }
            finally
            {
                openingPage = false;
                if (!closing && !IsDisposed)
                {
                    open_page_button.Enabled = true;
                    UpdateStartHint();
                }
            }
        }

        private void toolStripButton1_Click_2(object sender, EventArgs e)
        {

        }

    }
}
