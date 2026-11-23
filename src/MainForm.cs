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

using System.Xml;
using sweepnet.core;



namespace sweepnet
{
    public partial class MainForm : Form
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
        bool new_mode = false;

        bool list_visible = true;
        bool started = false;
        private volatile bool closing;
        private readonly GlobalMouseHandler mouseHandler = new();
        private ToolStripItem[] revisionTools;
        internal bool ChangeAccountRequested { get; private set; }

        bool running = false;
        bool startc_showed = false;

        bool prof_group = false;

        int current_direction = 0; //0-next,1-prev
        int clear_stip = 0;
        TextInputForm tmp_tif = null;

        public MainForm(CoreOperations connection)
        {
            aw = connection;
            domain = aw.domain;
            mouseHandler.TheMouseMoved += gmh_TheMouseWheelMoved;
            Application.AddMessageFilter(mouseHandler);
            Start();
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
            if (diff_browser.IsEditing)
                return false;

            if (running && current_revision != null)
            {
                if (keyData == AllHotKeys.list["review"].key)
                {
                    DoReviewArticle(true); return true;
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
                    if (show_user_info_button.Checked)
                    {
                        HideUserInfoBox();
                        show_user_info_button.Checked = false;
                    }
                    else
                    {
                        ShowUserInfoBox();
                        show_user_info_button.Checked = true;
                    }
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
                aw.Update();
                SetStatus(null, T("Updating.."));

                SwitchNewMode(StreamConfig.GetMode() == 0);
                SwitchView(0);

                SwitchRevbox(false);
                SwitchListbox(true);
            }
            catch { }
        }

        public void Stop_Work()
        {
            try
            {
                DeactivateAll();
                aw.CancelFeed();
                aw.Clear();
                wl.Clear();
                label1.Text = "";
                aw.dc.ClearList();
                aw.rrc.ClearList();
                running = false;
                restart_stream_button.Enabled = false;
                ClearBrowsers("");
                SetStatus("", "");
                current_revision = null;

                SwitchListbox(false);
                SwitchRevbox(false);
            }
            catch (Exception) { }
        }

        public void NextArticle() => ShowRevision(aw.GetRevision(), 0);

        public void PrevArticle()
        {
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

        private void ShowRevision(Element revision, int direction)
        {
            if (current_revision != null && current_revision != revision)
                aw.dc.Skip(current_revision);

            current_revision = revision;
            current_direction = direction;
            if (revision == null)
            {
                DeactivateAll();
                ClearBrowsers(T("Choose a page from the list or wait for the feed."));
                wl.RefreshSelection(null);
                return;
            }

            revision.showed = true;
            ActivateAll();
            Invoke(pnp);
        }

        public void ClosingForm()
        {
            closing = true;
            Application.RemoveMessageFilter(mouseHandler);
            aw.CancelFeed();
            aw.dc.Stop();
            aw.rrc.Stop();
            aw.mysite.Dispose();
        }

        public void InitForm()
        {
            InitializeComponent();
            Icon = AppIdentity.Icon;
            ConfigureToolbar();
            ConfigureWorkspace();
            DesktopTheme.Apply(this);
            diff_browser.BackColor = DesktopTheme.Surface;
            DeactivateAll();
            wl = new WorkList(listbox);
            rl = new RevList(revbox, components);
            rl.Picked += PickRevision;
            rl.ContextRequested += ShowRevisionMenu;

            ar = new AuthorsRequests(aw);
            de = new DiffEditor(aw);
            diff_browser.WikiOrigin = domain;
            diff_browser.DocumentReady += BrowserReady;
            diff_browser.EditRequested += de.Apply;
            diff_browser.ShortcutPressed += key => HandleShortcut(key);
            diff_browser.LinkCheck += async (id, title, open) =>
            {
                if (open)
                    OpenUrl(aw.mysite.PageUrl(title));
                else
                    await WBcallback.ShowLink(aw, title, id, diff_browser);
            };

            this.Text = Version.GetName() + " " + Version.GetVersion();
        }

        private void ConfigureToolbar()
        {
            pages_tool_panel.SuspendLayout();
            pages_tool_panel.Items.Clear();
            revs_tool_panel.Items.Clear();
            revs_tool_panel.Visible = false;
            pages_tool_panel.GripStyle = ToolStripGripStyle.Hidden;
            pages_tool_panel.LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow;

            AddGroup("Review tools", back_article_button, review_button, next_article_button, cancel_button, reject_button);
            AddGroup("Diff tools", d_diff, d_view, edit_page_button, existence_button, show_user_info_button, pro_mode);
            AddGroup("In browser", button_show_in_browser, button_show_stable_version_in_browser, diff_button,
                show_history_in_browser, edit_inside_wikipedia);
            AddGroup("Feed tools", stream_config_button, restart_stream_button);
            revisionTools = AddGroup("Revisions", p_back, p_review, p_next, p_gmc);
            SetRevisionToolsVisible(false);
            pages_tool_panel.ResumeLayout(performLayout: true);

            var account = new ToolStripMenuItem(T("Change account")) { Alignment = ToolStripItemAlignment.Right };
            account.Click += (_, _) => ChangeAccount();
            main_menu.Items.Add(account);
        }

        private ToolStripItem[] AddGroup(string caption, params ToolStripItem[] buttons)
        {
            var items = new List<ToolStripItem>();
            if (pages_tool_panel.Items.Count > 0)
                items.Add(new ToolStripSeparator());
            items.Add(new ToolStripLabel(T(caption))
            {
                Font = new Font(pages_tool_panel.Font, FontStyle.Bold),
                ForeColor = DesktopTheme.Muted,
                Margin = new Padding(5, 0, 4, 0),
                Overflow = ToolStripItemOverflow.Never
            });
            items.AddRange(buttons);
            pages_tool_panel.Items.AddRange(items.ToArray());
            return items.ToArray();
        }

        private void SetRevisionToolsVisible(bool visible)
        {
            foreach (ToolStripItem item in revisionTools)
                item.Available = visible;
        }

        private void ChangeAccount()
        {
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
            main_panel.Padding = new Padding(12, 0, 12, 10);
            MinimumSize = new Size(720, 430);
            splitContainer1.BringToFront();
            splitContainer1.FixedPanel = FixedPanel.Panel1;
            splitContainer1.Panel1Collapsed = true;
            splitContainer2.FixedPanel = FixedPanel.Panel2;
            panel3.Dock = panel5.Dock = panel6.Dock = DockStyle.Fill;
            panel5.BackColor = DesktopTheme.Surface;
            revbox.IntegralHeight = listbox.IntegralHeight = false;
            listbox.BorderStyle = revbox.BorderStyle = BorderStyle.None;
            listbox.ItemHeight = 28;
            revbox.ItemHeight = 23;
            AddSidebarHeading(panel6, "Pages in the feed");
            revisionHelp = new Label
            {
                Text = T("Click to see an edit. Ctrl+click to compare two revisions."),
                Dock = DockStyle.Top,
                Padding = new Padding(9, 0, 9, 4)
            };
            panel3.Controls.Add(revisionHelp);
            revisionHelp.SendToBack();
            AddSidebarHeading(panel3, "Revisions");
            revbox.AccessibleName = T("Revisions");
            revbox.AccessibleDescription = revisionHelp.Text;
            splitContainer1.Panel1MinSize = splitContainer1.LogicalToDeviceUnits(170);

            panel2.Height = 52;
            panel2.Padding = new Padding(0, 7, 0, 7);
            panel2.Controls.Remove(label2);
            label1.AutoSize = false;
            label1.AutoEllipsis = true;
            label1.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            label1.TextAlign = ContentAlignment.MiddleLeft;
            label1.Padding = new Padding(4, 0, 8, 0);
            label1.Dock = DockStyle.Fill;

            panel2.Controls.Add(panel1);
            panel1.Dock = DockStyle.Right;
            panel1.Width = 44;
            panel1.Padding = new Padding(4, 0, 0, 0);
            cb_l.Dock = DockStyle.Fill;
            cb_l.TextAlign = ContentAlignment.MiddleCenter;
            cb_l.Font = new Font("Segoe UI Symbol", 13f);
            cb_l.FlatAppearance.BorderColor = DesktopTheme.Border;
            cb_l.FlatAppearance.CheckedBackColor = DesktopTheme.Accent;

            control_box.Dock = DockStyle.Right;
            control_box.Width = 184;
            var transport = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            control_box.Controls.Add(transport);
            foreach (Button button in new[] { start, reload, pause })
            {
                transport.Controls.Add(button);
                button.Margin = new Padding(0, 0, 5, 0);
                button.Size = new Size(36, 36);
                button.Font = new Font("Segoe UI Symbol", 13f);
            }
            transport.Controls.Add(time_label);
            time_label.Margin = new Padding(3, 8, 0, 0);
            label1.BringToFront();

            DpiChanged += (_, _) => UpdateListRowHeights();
            Shown += (_, _) => UpdateListRowHeights();
            ResumeLayout(performLayout: true);
        }

        private void AddSidebarHeading(Panel pane, string title)
        {
            var heading = new Label { Text = T(title), Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Dock = DockStyle.Top, Height = 32, Padding = new Padding(9, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft };
            pane.Controls.Add(heading);
            heading.SendToBack();
        }

        private void UpdateListRowHeights()
        {
            listbox.ItemHeight = Math.Max(listbox.Font.Height + 6, listbox.LogicalToDeviceUnits(25));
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

            Thread t = new System.Threading.Thread(CheckStatusPanel);
            t.IsBackground = true;
            t.Start();
        }

        public void CheckEvents()
        {
            DoUpdateTraffic();
            String ev = aw.GetEvent();
            if (ev == null) { return; }

            switch (ev)
            {
                case "endupdating":
                    SetStatus(null, T("Updated"));//Обновление завершено
                    if (aw.GetCountOfAlailableData() == 0) { SetStatus(null, T("No data")); }//Нет подходящих данных
                    else
                    {
                        if (!activated)
                        {
                            ActivateAll();
                        }

                        if (current_revision == null)
                        {
                            Invoke((MethodInvoker)delegate { wl.UpdateItems(aw); });

                            NextArticle();
                        }
                    }
                    break;
                case "updatingerr":
                    MessageBox.Show(T("An error occured whlie updating the list! Restart it."));//Ошибка обновления списка! Перезапустите
                    break;
                case "updstarted":
                    SetStatus(null, T("Updating.."));//Начало обновления
                    break;
                case "reviewed":
                    UpdateStatistics();
                    break;
                case "upd-ex":
                    MessageBox.Show(T("An error occured whlie updating the list! Restart it."));//Исключение в потоке! Перезапустите его
                    Stop_Work();
                    break;
                case "nodata_fin":
                case "nodata":
                    if (current_revision == null)
                        SetStatus(null, T("No data"));
                    break;
                case "zero_and_started":
                    MessageBox.Show(T("The list is not yet completely fetched! Wait"));//Списки еще не успели загрузиться! Подождите
                    break;
                case "reverted":
                    SetStatus(null, T("The changes have been reverted."));//Правки отклонены
                    break;

                default:
                    if (ev.StartsWith("feed-error:", StringComparison.Ordinal))
                    {
                        MessageBox.Show(this, ev.Substring("feed-error:".Length), T("Error"));
                        Stop_Work();
                        break;
                    }
                    if (current_revision != null)
                    {
                        if (ev.Equals("diff" + current_revision.rand))
                        {
                            current_diff = aw.dc.GetRevDiff(current_revision);
                            if (current_diff == null) return;
                            String q = current_diff.data;
                            Logging.AddLog("diff for " + current_revision.title + " sent to browser [" + q.Length + "]");
                            if (!pro_mode.Checked)
                            {
                                de.Initialize(current_diff.pieces, current_diff.element, diff_browser);
                                diff_browser.DocumentText = current_diff.data;
                                UpdatePageHeading();
                            }
                            pro_mode.Enabled = HasRevisionHistory;

                        }
                        else if (ev.Equals("skip" + current_revision.rand))
                        {
                            de.Stop();
                            if (current_direction == 0 || !TryShowPreviousRevision())
                                NextArticle();
                        }
                        else if (ev.Equals("unreviewed" + current_revision.curr_id))
                        {
                            review_button.Checked = false; UpdateStatistics();
                            SetStatus(null, T("Unreviewed")); //Отметка снята.
                            review_button.Text = T("Review") + " (" + AllHotKeys.list["review"].name + ")";
                        }
                        else if (ev.Equals("reviewed" + current_revision.curr_id))
                        {
                            review_button.Checked = true;
                            review_button.Text = T("Unreview") + " (" + AllHotKeys.list["review"].name + ")";
                        }
                        else if (pro_mode.Checked && ev == waiting_diff)
                        {
                            string html = aw.rrc.GetRevDiff(ev);
                            if (html != null)
                                diff_browser.DocumentText = html;
                        }
                        else if (show_user_info_button.Checked && current_revision.page.curr != null &&
                            ev.Equals("AuthorsReady" + (current_revision.page.stable?.revid ?? -1) + "_" + current_revision.page.curr.revid))
                        {
                            diff_browser.SetAuthors(AuthorsRequests.MakeUpTable(ar.result), scrollTop: true);
                        }
                    }
                    if (ev.StartsWith("notreviewed_"))
                    {
                        ev = ev.Replace("notreviewed_", "");
                        // MessageBox.Show("При попытке отпатрулировать статью \""+ev+"\" возникло исключение.");
                        lttr(ev);
                    }
                    else if (ev.StartsWith("notreviewed-"))
                    {
                        ev = ev.Replace("notreviewed-", "");
                        lttr(ev);
                        // MessageBox.Show("Из-за проблем на сервере на удалось отпатрулировать статью \"" + ev + "\"");
                    }
                    else if (rw_waiting_list != null && ev.StartsWith("reviewed"))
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

        void ShowUserInfoBox()
        {
            SweepNetPage page = current_revision?.page;
            if (page?.curr != null)
                ar.RequestAuthors(page, page.stable?.revid ?? -1, page.curr.revid);
        }

        private void SetEnable(bool value)
        {
            activated = value;

            review_button.Enabled = value;
            reject_button.Enabled = value;
            edit_page_button.Enabled = value;
            button_show_stable_version_in_browser.Enabled = value;
            next_article_button.Enabled = value;
            diff_button.Enabled = value;
            cancel_button.Enabled = value;
            button_show_in_browser.Enabled = value;
            show_history_in_browser.Enabled = value;
            back_article_button.Enabled = value;
            edit_inside_wikipedia.Enabled = value;
            d_diff.Enabled = value;
            d_view.Enabled = value;
            restart_stream_button.Enabled = value || running;
            show_user_info_button.Enabled = value;
            existence_button.Enabled = value;
            if (value == false) { pro_mode.Enabled = value; }
        }

        public void DeactivateAll()
        {
            SetEnable(false);
            SwitchView(0);
            current_diff = null;
            de?.Stop();
            label1.Text = "";
            ClearBrowsers("Sweep-Net");
        }

        public void ActivateAll()
        {
            SetEnable(true);
        }

        public void SetStatus(String s1, String s2)
        {
            if (s1 != null) { toolStripStatusLabel1.Text = s1; }
            if (s2 != null) { toolStripStatusLabel2.Text = s2; }
            clear_stip = 8;
        }

        public void CheckStatusPanel()
        {
            try
            {
                while (!closing)
                {
                    if (clear_stip == 0)
                    {
                        toolStripStatusLabel2.Text = "";
                        clear_stip--;
                    }
                    if (clear_stip > 0)
                    {
                        clear_stip--;
                    }
                    Thread.Sleep(1000);
                }
            }
            catch { }
        }

        public void ClearBrowsers(String text)
        {
            diff_browser.DocumentText = "<html><body>" + text + "</body></html>";
        }

        public void UpdateStatistics()
        {
            toolStripStatusLabel1.Text = aw.pc + "/" + aw.wc;
        }

        public void ProcessNextPage()
        {
            try
            {
                ClearBrowsers("");
                SwitchView(0);
                pro_mode.Enabled = false;

                if (aw.CanBack()) { back_article_button.Enabled = true; }
                else { back_article_button.Enabled = false; }

                if (current_revision.reviewed) { review_button.Checked = true; review_button.Text = T("Unreview") + " (" + AllHotKeys.list["review"].name + ")"; }//Снять отметку
                else { review_button.Checked = false; review_button.Text = T("Review") + " (" + AllHotKeys.list["review"].name + ")"; }//Отпатрулировать

                if (current_revision.rejected) { reject_button.Enabled = false; cancel_button.Enabled = false; }
                else { reject_button.Enabled = true; cancel_button.Enabled = true; }

                if (current_revision.stable_id == -1) { diff_button.Enabled = false; }
                else { diff_button.Enabled = true; }

                show_user_info_button.Enabled = true;
                show_user_info_button.Checked = false;
                HideUserInfoBox();

                aw.dc.RequestData(current_revision);

                UpdatePageHeading();

                UpdateStatistics();
                wl.ScrollTo(current_revision);
                wl.UpdateItems(aw, false);

                show_user_info_button.Enabled = current_revision.page.CheckAuthors();
            }
            catch (Exception)
            {
                // MessageBox.Show(e.StackTrace + e.Message);
            }
        }

        public void lttr(String title)
        {
            var result = MessageBox.Show(String.Format(T("Due to an exception the \"{0}\" page has not been reviewed. Dou you want to open it in a web browser?"), title), T("Error"), //Ошибка при патрулировании
                                            MessageBoxButtons.YesNo,
                                            MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
            {
                OpenUrl(domain + aw.mysite.ScriptPath + "index.php?title=" + HttpUtility.UrlEncode(title.Replace(' ', '_')) + "&redirect=no");
            }
        }

        public void SwitchNewMode(bool v)
        {
            new_mode = v;
            if (new_mode == true)
            {
                timer2.Enabled = true;
                control_box.Visible = true;
                pause.Enabled = true;
            }
            else
            {
                timer2.Enabled = false;
                control_box.Visible = false;
            }
        }

        private bool HasRevisionHistory => current_revision?.revisions?.root.children.Count > 0;

        public void UpdateCurrentDiff()
        {
            if (aw != null && aw.dc != null && current_revision != null) { aw.dc.AddRev_first(current_revision, true, true); }
        }

        private void UpdatePageHeading()
        {
            string bytes = current_revision.loaded ? current_revision.diff_size.ToString("+#;-#;0") : "?";
            label1.Text = string.Format(T("Page: {0};      Changes: {1} bytes"), current_revision.title, bytes);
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
                rw_waiting_list = null;
                waiting_diff = null;
                aw.rrc.ClearList();

                if (check && wasOpen && current_diff?.element == current_revision)
                {
                    de.Initialize(current_diff.pieces, current_diff.element, diff_browser);
                    diff_browser.DocumentText = current_diff.data;
                    UpdatePageHeading();
                }
                return;
            }

            if (!HasRevisionHistory || pro_mode.Checked)
                return;

            pro_mode.Checked = true;
            pro_mode.ToolTipText = T("Hide page revisions");
            SetRevisionToolsVisible(true);
            SwitchRevbox(true);

            prof_group = p_gmc.Checked = false;
            previousComparison = null;
            contextRevision = null;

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
            splitContainer2.Panel2Collapsed = !s;
            listbox.Visible = s;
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
            // Main Menu
            TranslateControls(настройкиToolStripMenuItem, оПрограммеToolStripMenuItem);

            // Toolbar
            TranslateControls(stream_config_button);
            pro_mode.Text = T("Revisions");
            pro_mode.ToolTipText = T("Show page revisions");
            TranslateControls(cancel_button, d_diff, d_view, restart_stream_button, edit_page_button);
            TranslateControls(button_show_stable_version_in_browser,
                button_show_in_browser, diff_button, button_show_in_browser,
                show_history_in_browser, edit_inside_wikipedia);

            back_article_button.Text = T("Back");
            next_article_button.Text = T("Skip") + " (" + AllHotKeys.list["next"].name + ")";
            review_button.Text = T("Review") + " (" + AllHotKeys.list["review"].name + ")";
            reject_button.Text = T("Revert changes") + " (" + AllHotKeys.list["revert"].name + ")";
            show_user_info_button.Text = T("Show information about the editors") + " (" + AllHotKeys.list["authors"].name + ")";

            // (pro)
            p_back.Text = T("Older revision");
            p_next.Text = T("Newer revision");
            p_gmc.Text = T("Group consecutive edits by author");
            p_review.Text = T("Review the selected changes");
            var hints = new ToolTip(components);
            AddHint(hints, start, "Resume feed");
            AddHint(hints, pause, "Pause feed");
            AddHint(hints, reload, "Refresh feed");
            AddHint(hints, cb_l, "Toggle page list");

            // Rev context
            TranslateControls(sourceToolStripMenuItem, ViewToolStripMenuItem, restore_old_v_and_review);
            backToolStripMenuItem.Text = T("Back to comparison");
        }


        // Шаблоны для событий

        public void DoReviewArticle(bool s)
        {
            if (current_revision == null) { return; }
            if (s)
            {
                aw.Review(current_revision.curr_id);
                NextArticle();
            }
            else
            {
                aw.Unreview(current_revision.curr_id);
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
            using var configuration = new StreamConf();
            if (configuration.ShowDialog(this) == DialogResult.OK)
            {
                Stop_Work();
                Start_Work();
            }
        }

        public void DoCancelInArticle()
        {
            TextInputForm cc = new TextInputForm("Undo the edit".T(), String.Format("Restoring revision {0}:".T(), current_revision.curr_id));
            cc.ShowDialog(this);
            if (cc.successfully)
            {
                aw.Cancel(current_revision.curr_id, current_revision.stable_id, cc.Text);
                NextArticle();
            }
        }

        public void DoListTick()
        {
            if (!list_visible)
            {
                return;
            }
            wl.UpdateItems(aw);
        }

        public void DoNewModeTick()
        {
            aw.Update();
        }

        public void DoNewStart()
        {
            timer2.Enabled = true;
            pause.Enabled = true;
        }

        public void DoNewPause()
        {
            timer2.Enabled = false;
            pause.Enabled = false;
        }

        public void DoListBoxIndexChanged()
        {
            double? selected = wl?.SelectedRevisionId;
            if (!running || selected == null || selected == current_revision?.rand)
                return;

            Element target = aw.OpenRevision(selected.Value);
            if (target == null)
            {
                wl.RefreshSelection(current_revision);
                wl.UpdateItems(aw, check_hash: false);
                SetStatus(null, T("This page is no longer in the feed."));
                return;
            }

            ShowRevision(target, 0);
        }

        public void DoRevertArticle()
        {
            if (current_revision == null) { return; }
            aw.Revert(current_revision.curr_id, current_revision.stable_id);
            NextArticle();
        }

        public void DoViewClick()
        {
            if (d_view.Checked)
            {
                d_view.Checked = false;
                d_diff.Checked = true;
                aw.dc.SwitchToDiffs();
                UpdateCurrentDiff();
            }
            else
            {
                d_view.Checked = true;
                d_diff.Checked = false;
                aw.dc.SwitchToView();
                UpdateCurrentDiff();
            }
        }

        public void DoDiffClick()
        {
            if (d_diff.Checked)
            {
                d_view.Checked = true;
                d_diff.Checked = false;
                aw.dc.SwitchToView();
                aw.dc.AddRev_first(current_revision, true, true);
            }
            else
            {
                d_view.Checked = false;
                d_diff.Checked = true;
                aw.dc.SwitchToDiffs();
                aw.dc.AddRev_first(current_revision, true, true);
            }
        }

        public void DoEditArticle()
        {
            if (current_revision == null) { return; }
            Editor ed = new Editor(aw.PageCreate(current_revision.title), this);
            ed.curr = current_revision;
            ed.ShowDialog();
            if (ed.reviewed)
            {
                NextArticle();
            }
        }

        public void DoOpenDiff()
        {
            if (current_revision == null) { return; }
            if (current_revision.stable_id == -1)
            {
                DoOpenPage();
                return;
            }
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?action=historysubmit&diff=" + current_revision.curr_id + "&oldid=" + current_revision.stable_id);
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
            if (current_revision == null) { return; }
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?title=" + HttpUtility.UrlEncode(current_revision.title.Replace(" ", "_")) + "&action=edit");
        }

        public void DoOpenStable()
        {
            if (current_revision == null) { return; }
            OpenUrl(domain + aw.mysite.ScriptPath + "index.php?oldid=" + current_revision.stable_id);
        }

        public void DoOpenSettings()
        {
            using var settings = new SettingsForm { main_form = this };
            settings.ShowDialog(this);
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
            p_review.Enabled = true;
            p_review.Checked = current_revision.page.list
                .Where(revision => revision.revid >= start && revision.revid <= end)
                .All(revision => revision.flagged);
            p_review.Text = p_review.Checked ? T("Unreview the selected changes") : T("Review the selected changes");
            p_review.ToolTipText = p_review.Text;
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

        private void ShowRevisionSelection(RevisionNode first, RevisionNode second, RevisionNode focus, bool preview = false)
        {
            first ??= second;
            (curr2a, curr2b) = first.revision.revid > second.revision.revid ? (second, first) : (first, second);
            revisionFocus = focus;
            rl.Highlight(focus, curr2a, curr2b);
            DoProfCheckReviewButton();

            int sizeDelta = curr2b.revision.size - curr2a.revision.size;
            label1.Text = curr2a == curr2b ? current_revision.title
                : string.Format(T("Page: {0};      Selected changes: {1} bytes"),
                    current_revision.title, sizeDelta.ToString("+#;-#;0"));
            de.Stop();
            ClearBrowsers("<p>" + HttpUtility.HtmlEncode(T("Loading revision…")) + "</p>");
            waiting_diff = aw.rrc.Request(curr2a, curr2a == curr2b ? null : curr2b, current_revision, preview);
        }

        private void ShowRevisionMenu(RevisionRow row, Point point)
        {
            contextRevision = row.Last;
            restore_old_v_and_review.Enabled = contextRevision.revision.revid != current_revision.curr_id;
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

            if (curr2a == null || curr2b == null) { return; }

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
            String text = Tools.BytesCountToString(aw.mysite.BytesSent) + " / " + Tools.BytesCountToString(aw.mysite.BytesReceived);
            traffic_label.Text = text;
        }

        // События

        private void Form1_FormClosed(object sender, FormClosedEventArgs e)
        {
            ClosingForm();
        }

        private void toolStripButton7_Click(object sender, EventArgs e)
        {
            DoStreamConf();
        }

        private void Form1_Activated(object sender, EventArgs e)
        {
            if (startc_showed) { return; }
            startc_showed = true;
            SwitchView(0);
            DeactivateAll();
            DoStreamConf();
        }

        private void review_button_Click(object sender, EventArgs e)
        {
            SwitchView(0, true);
            DoReviewArticle(!review_button.Checked);

        }

        private void toolStripButton3_Click(object sender, EventArgs e)
        {
            SwitchView(0, true);
            NextArticle();
        }

        private void toolStripButton11_Click(object sender, EventArgs e)
        {
            SwitchView(0, true);
            PrevArticle();
        }

        private void cancel_button_Click(object sender, EventArgs e)
        {
            SwitchView(0, true);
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
            DoNewModeTick();
        }

        private void listbox_SelectedIndexChanged(object sender, EventArgs e)
        {
            DoListBoxIndexChanged();
        }

        private void reject_button_Click(object sender, EventArgs e)
        {
            SwitchView(0, true);
            DoRevertArticle();
        }

        private void d_diff_Click(object sender, EventArgs e)
        {
            SwitchView(0, true);
            DoDiffClick();
        }

        private void d_view_Click(object sender, EventArgs e)
        {
            SwitchView(0, true);
            DoViewClick();
        }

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

        private void toolStripButton8_Click(object sender, EventArgs e)
        {
            Stop_Work();
            Start_Work();
        }

        private void SettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DoOpenSettings();
        }

        private void AboutToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DoOpenAboutForm();
        }

        private void cb_l_CheckedChanged(object sender, EventArgs e)
        {
            cb_l.ForeColor = cb_l.Checked ? Color.White : DesktopTheme.Text;
            listbox.Visible = !cb_l.Checked;
            SwitchListbox(!cb_l.Checked);
        }

        private void KeyPressHandler(object sender, KeyPressEventArgs e)
        {
            if (!running) { return; }
            if (current_revision == null) { return; }

            if (e.KeyChar == 'j' || e.KeyChar == 'о')
            {
                DoReviewArticle(true);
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
            SwitchView(pro_mode.Checked ? 0 : 1, true);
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
            if (Options.GetOptionInt("scroll_diff") == 1)
                diff_browser.ScrollToDifference(keepAuthors: true);
        }

        private void toolStripMenuItem1_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show(T("Do you really want to restore that revision as current?"), "Warning!", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) ==
                DialogResult.Yes)
            {
                if (contextRevision == null)
                    return;
                aw.Revert(current_revision.curr_id, contextRevision.revision.revid);
                NextArticle();
            }
        }

        private void show_user_info_button_Click(object sender, EventArgs e)
        {
            if (!show_user_info_button.Checked)
            {
                ShowUserInfoBox();
                show_user_info_button.Checked = true;
            }
            else
            {
                HideUserInfoBox();
                show_user_info_button.Checked = false;
            }
        }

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

        private void existence_button_Click(object sender, EventArgs e)
        {
            tmp_tif = new TextInputForm("Check the existence of a file/page", "");
            tmp_tif.ProcessTheInput += ProcessExistence;
            tmp_tif.Show(this);
        }

        public void ProcessExistence(object o, string text)
        {
            text = text.Trim();
            WBcallback.ProcessLinkThreaded(aw, text);
        }

        private void toolStripButton1_Click_2(object sender, EventArgs e)
        {

        }

    }
}
