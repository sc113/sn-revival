using System;
using System.Collections;
using System.Drawing;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace sweepnet
{
    public sealed class AuthForm : Form
    {
        private readonly TableLayoutPanel layout = new();
        private readonly Label heading = new();
        private readonly Label projectLabel = new();
        private readonly Label languageLabel = new();
        private readonly Label methodLabel = new();
        private readonly Label userLabel = new();
        private readonly Label passwordLabel = new();
        private readonly Label botNameLabel = new();
        private readonly Label notice = new();
        private readonly TextBox username = new();
        private readonly TextBox password = new() { UseSystemPasswordChar = true };
        private readonly TextBox botName = new();
        private readonly ComboBox project = Choice();
        private readonly ComboBox language = Choice();
        private readonly ComboBox method = Choice();
        private readonly Button projects = new DialogButton { Text = "+" };
        private readonly Button signIn = new DialogButton();
        private readonly LinkLabel botHelp = new();
        private readonly CheckBox remember = new DialogCheckBox { AutoSize = true };
        private readonly bool switchingProject;
        private bool busy;

        public CoreOperations Connection { get; private set; }
        private bool UsesBotPassword => method.SelectedIndex == 1;
        private string Address => project.SelectedItem is string key ? SiteManagerClass.table[key] as string : null;

        public AuthForm() : this(restoreSignIn: true) { }

        internal AuthForm(bool restoreSignIn, string selectedProject = null, CoreOperations previousProject = null)
        {
            switchingProject = selectedProject != null;
            SuspendLayout();
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(460, 460);
            Icon = AppIdentity.Icon;
            BackColor = DesktopTheme.Surface;
            DesktopTheme.ThemeTitleBar(this);
            Font = new Font("Segoe UI", 10);
            ForeColor = DesktopTheme.Text;

            layout.Dock = DockStyle.Top;
            layout.AutoSize = true;
            layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.SizeChanged += (_, _) => FitToContents();
            layout.Padding = new Padding(30, 22, 30, 18);
            layout.ColumnCount = 1;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(layout);

            heading.Font = new Font(Font.FontFamily, 23, FontStyle.Bold);
            heading.Text = Version.GetName() + " " + Version.GetVersion();
            heading.TextAlign = ContentAlignment.MiddleLeft;
            var identity = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill };
            identity.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 55));
            identity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            identity.Controls.Add(new PictureBox { Image = AppIdentity.Badge, Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 7, 4), SizeMode = PictureBoxSizeMode.Zoom }, 0, 0);
            heading.Dock = DockStyle.Fill;
            identity.Controls.Add(heading, 1, 0);
            Add(identity, 60);
            Add(projectLabel, 24);

            var projectRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            projectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            projectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            project.Dock = DockStyle.Fill;
            project.Margin = new Padding(0, 2, 6, 0);
            projects.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            projects.Margin = new Padding(0, 2, 0, 0);
            projects.Height = project.Height;
            project.SizeChanged += (_, _) => projects.Height = project.Height;
            projects.Click += (_, _) => EditProjects();
            DesktopTheme.StyleButton(projects);
            projectRow.Controls.Add(project);
            projectRow.Controls.Add(projects, 1, 0);
            Add(projectRow, 38);

            Add(languageLabel, 24);
            Add(language, 36);
            Add(methodLabel, 24);
            Add(method, 36);
            Add(userLabel, 24);
            Add(username, 36);
            Add(botNameLabel, 24);
            Add(botName, 36);
            Add(passwordLabel, 24);
            Add(password, 36);
            Add(botHelp, 26);
            Add(remember, 28);
            Add(notice, 58);
            Add(signIn, 40);
            signIn.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            signIn.Height = 40;
            DesktopTheme.StyleButton(signIn, primary: true);
            notice.ForeColor = DesktopTheme.Muted;
            notice.TextAlign = ContentAlignment.MiddleLeft;
            password.Margin = username.Margin = botName.Margin = new Padding(0, 2, 0, 0);
            foreach (var field in new[] { username, password, botName })
                DesktopTheme.StyleInput(field);
            botHelp.LinkColor = DesktopTheme.Accent;

            method.SelectedIndexChanged += (_, _) => ShowMethod();
            language.SelectedIndexChanged += (_, _) =>
            {
                if (language.SelectedItem is Language selected)
                {
                    Options.SetOption("language", selected.short_name);
                    i18n.LoadLanguage(selected.short_name);
                    Translate();
                }
            };
            project.SelectedIndexChanged += (_, _) => { password.Clear(); RestoreBotCredentials(); };
            signIn.Click += SignIn;
            AcceptButton = signIn;
            botHelp.LinkClicked += (_, _) => OpenBotPasswords();
            FormClosing += (_, e) => { if (busy && DialogResult != DialogResult.OK) e.Cancel = true; };

            method.Items.AddRange(new object[] { "", "" });
            method.SelectedIndex = 0;
            language.DisplayMember = nameof(Language.med_name);
            language.Items.AddRange(i18n.GetLanguages());
            for (int i = 0; i < language.Items.Count; i++)
            {
                if (((Language)language.Items[i]).short_name == Options.GetOption("language"))
                {
                    language.SelectedIndex = i;
                    break;
                }
            }
            LoadProjects(selectedProject ?? Options.GetOption("wiki"));
            if (Properties.Settings.Default.i2.StartsWith("dpapi:", StringComparison.Ordinal) &&
                Options.GetOptionInt(Options.SAVE_PASS) == 1)
                method.SelectedIndex = 1;
            Translate();
            RestoreBotCredentials();
            Load += (_, _) => FitToContents();
            Shown += async (_, _) =>
            {
                username.Focus();
                if (restoreSignIn)
                    await RestoreSignInAsync();
                else if (previousProject?.SignedInUser is { } user && !user.Contains('@') &&
                    previousProject.mysite.CanUseWikipediaSession && project.SelectedItem as string == selectedProject)
                    await ReuseWikipediaSessionAsync(previousProject);
            };
            ResumeLayout(performLayout: true);
        }

        private static ComboBox Choice() => new DialogChoice();

        private void Add(Control control, int height)
        {
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0);
            layout.Controls.Add(control, 0, row);
        }

        private void ShowMethod()
        {
            bool bot = UsesBotPassword;
            layout.SuspendLayout();
            ToggleRow(botNameLabel, bot, 24);
            ToggleRow(botName, bot, 36);
            ToggleRow(botHelp, bot, 26);
            remember.Text = bot ? "Remember bot password".T() : "Stay signed in".T();
            layout.ResumeLayout(performLayout: true);
            password.Clear();
            if (bot)
                RestoreBotCredentials();
            SetNotice(bot
                ? "Enter the name you chose on the Bot passwords page and the separate password it generated.".T()
                : "Use your usual wiki username and password. If needed, the wiki will ask for a verification code.".T());
        }

        private void ToggleRow(Control control, bool visible, int height)
        {
            control.Visible = visible;
            float scale = AutoScaleDimensions.Height / 96f;
            layout.RowStyles[layout.GetRow(control)].Height = visible ? height * scale : 0;
        }

        private void FitToContents()
        {
            if (layout.Height > 0 && ClientSize.Height != layout.Height)
                ClientSize = new Size(ClientSize.Width, layout.Height);
        }

        private void Translate()
        {
            Text = "Sign in to the wiki".T();
            projectLabel.Text = "Project".T();
            languageLabel.Text = "Language".T();
            methodLabel.Text = "Sign-in method".T();
            userLabel.Text = "Wiki username".T();
            botNameLabel.Text = "Bot password name".T();
            botName.PlaceholderText = "For example, Sweep-Net".T();
            passwordLabel.Text = "Password".T();
            signIn.Text = "Sign in".T();
            botHelp.Text = "Create or manage bot passwords".T();
            projects.AccessibleName = "List of projects".T();

            int selected = Math.Max(0, method.SelectedIndex);
            if (!Equals(method.Items[0], "Wiki account".T()) || !Equals(method.Items[1], "Bot password".T()))
            {
                method.Items[0] = "Wiki account".T();
                method.Items[1] = "Bot password".T();
                method.SelectedIndex = selected;
            }
            ShowMethod();
        }

        private void LoadProjects(string selected)
        {
            SiteManagerClass.LoadFromSettings();
            project.Items.Clear();
            foreach (DictionaryEntry entry in SiteManagerClass.table)
                project.Items.Add(entry.Key);
            project.Sorted = true;
            if (project.Items.Contains(selected))
                project.SelectedItem = selected;
            else if (project.Items.Count > 0)
                project.SelectedIndex = 0;
        }

        private void EditProjects()
        {
            string selected = project.SelectedItem as string;
            using var window = new SiteManager();
            window.ShowDialog(this);
            LoadProjects(selected);
        }

        private void OpenBotPasswords()
        {
            if (Address == null)
                return;
            string address = Address.Contains("://") ? Address : "https://" + Address;
            if (!Uri.TryCreate(address, UriKind.Absolute, out Uri uri))
                return;
            string directory = uri.AbsolutePath.EndsWith(".php", StringComparison.OrdinalIgnoreCase)
                ? new Uri(uri, ".").AbsolutePath : uri.AbsolutePath.TrimEnd('/') + "/";
            if (directory == "/")
                directory = "/w/";
            var target = new UriBuilder(uri) { Scheme = "https", Port = uri.IsDefaultPort ? -1 : uri.Port,
                Path = directory + "index.php", Query = "title=Special:BotPasswords", Fragment = "" };
            MainForm.OpenUrl(target.Uri.AbsoluteUri);
        }

        private byte[] PasswordEntropy() => Encoding.UTF8.GetBytes("Sweep-Net " + Address);

        private void RestoreBotCredentials()
        {
            var settings = Properties.Settings.Default;
            if (!UsesBotPassword || Address == null || !settings.i2.StartsWith("dpapi:", StringComparison.Ordinal))
                return;
            try
            {
                string secret = Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(settings.i2.Substring(6)), PasswordEntropy(), DataProtectionScope.CurrentUser));
                string[] parts = settings.i1.Split('@', 2);
                if (parts.Length == 2)
                {
                    username.Text = parts[0];
                    botName.Text = parts[1];
                    password.Text = secret;
                    remember.Checked = true;
                }
            }
            catch (Exception error) when (error is CryptographicException or FormatException)
            {
                remember.Checked = false;
            }
        }

        private void SaveSuccessfulLogin(string user, string secret, string key)
        {
            Options.SetOption("wiki", key);
            if (Version.single && switchingProject && !remember.Checked &&
                RememberedSignIn.Load() is { } saved && saved.Project != key)
            {
                Options.SaveOptions();
                return;
            }
            Options.SetOption(Options.SAVE_PASS, remember.Checked && UsesBotPassword ? 1 : 0);
            if (!Version.single)
                return;
            var settings = Properties.Settings.Default;
            if (UsesBotPassword && remember.Checked)
            {
                settings.i1 = user;
                settings.i2 = "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(
                    Encoding.UTF8.GetBytes(secret), PasswordEntropy(), DataProtectionScope.CurrentUser));
            }
            else
            {
                settings.i1 = "";
                settings.i2 = "";
            }
            if (remember.Checked)
                RememberedSignIn.Save(new SavedSignIn(key, user, Connection.mysite.ExportSession()));
            else
                RememberedSignIn.Forget();
            Options.SaveOptions();
        }

        private async Task RestoreSignInAsync()
        {
            SavedSignIn saved = RememberedSignIn.Load();
            if (saved?.Session == null || !project.Items.Contains(saved.Project))
                return;

            project.SelectedItem = saved.Project;
            bool bot = saved.User?.Contains('@') == true;
            method.SelectedIndex = bot ? 1 : 0;
            string[] user = (saved.User ?? "").Split('@', 2);
            username.Text = user[0];
            if (bot)
                botName.Text = user[1];
            remember.Checked = true;
            string address = Address;
            if (string.IsNullOrWhiteSpace(address))
                return;

            busy = true;
            SetInputsEnabled(false);
            SetNotice("Restoring your session…".T());
            try
            {
                var connection = new CoreOperations();
                if (!await Task.Run(() => connection.TryRestore(address, saved)))
                {
                    if (Version.single)
                        RememberedSignIn.Forget();
                    SetNotice("Your session has expired. Sign in again.".T());
                    password.Focus();
                    return;
                }

                SiteManagerClass.current = saved.Project;
                connection.ProjectKey = saved.Project;
                Connection = connection;
                if (Version.single)
                {
                    try { RememberedSignIn.Save(saved with { Session = connection.mysite.ExportSession() }); }
                    catch (Exception error) { Logging.AddLog(error.Message); }
                }
                DialogResult = DialogResult.OK;
            }
            catch (Exception error)
            {
                SetNotice(error.Message, true);
            }
            finally
            {
                busy = false;
                SetInputsEnabled(true);
            }
        }

        private async Task ReuseWikipediaSessionAsync(CoreOperations previousProject)
        {
            string address = Address;
            string key = (string)project.SelectedItem;
            if (string.IsNullOrWhiteSpace(address))
                return;

            busy = true;
            SetInputsEnabled(false);
            SetNotice("Connecting to the wiki…".T());
            try
            {
                var connection = new CoreOperations();
                if (!await Task.Run(() => connection.TryReuseWikipediaSession(address, previousProject)))
                {
                    SetNotice("Sign in to the selected wiki to continue.".T());
                    return;
                }

                connection.ProjectKey = key;
                Connection = connection;
                DialogResult = DialogResult.OK;
            }
            catch (Exception error)
            {
                SetNotice(error.Message, true);
            }
            finally
            {
                busy = false;
                SetInputsEnabled(true);
            }
        }

        private async void SignIn(object sender, EventArgs e)
        {
            if (busy)
                return;
            string address = Address;
            if (address == null)
            {
                SetNotice("Choose project!".T(), true);
                return;
            }

            string user = username.Text.Trim();
            string secret = password.Text;
            string application = botName.Text.Trim();
            if (string.IsNullOrWhiteSpace(user) || secret.Length == 0 ||
                user.Contains('@') || (UsesBotPassword && (string.IsNullOrWhiteSpace(application) || application.Contains('@'))))
            {
                SetNotice(UsesBotPassword ? "Enter your wiki username, bot password name and bot password.".T()
                    : "Enter your usual wiki username and password.".T(), true);
                return;
            }
            if (UsesBotPassword)
                user += "@" + application;

            string key = (string)project.SelectedItem;
            bool keepSignIn = remember.Checked;
            busy = true;
            SetInputsEnabled(false);
            SetNotice("Connecting to the wiki…".T());
            var connection = new CoreOperations();
            try
            {
                await Task.Run(() => connection.Connect(address, user, secret,
                    question => (string)Invoke(() => AskForCode(question)), keepSignIn));
                SiteManagerClass.current = key;
                connection.ProjectKey = key;
                Connection = connection;
                try { SaveSuccessfulLogin(user, secret, key); }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "Unable to save local settings".T());
                }
                DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                SetNotice("Sign-in cancelled.".T());
            }
            catch (Exception error)
            {
                SetNotice(error.Message, true);
            }
            finally
            {
                busy = false;
                SetInputsEnabled(true);
            }
        }

        private string AskForCode(string question)
        {
            using var dialog = CreateCodeDialog(question, out TextBox code);
            return dialog.ShowDialog(this) == DialogResult.OK ? code.Text : null;
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape && !busy)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            return base.ProcessDialogKey(keyData);
        }

        internal static Form CreateCodeDialog(string question, out TextBox code)
        {
            var dialog = new Form
            {
                Text = "Verification code".T(),
                AutoScaleDimensions = new SizeF(96, 96),
                AutoScaleMode = AutoScaleMode.Dpi,
                ClientSize = new Size(400, 160),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = DesktopTheme.Surface
            };
            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                ColumnCount = 1,
                Padding = new Padding(20)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var prompt = new Label
            {
                Text = question,
                AutoSize = true,
                MaximumSize = new Size(360, 0),
                Margin = new Padding(0, 0, 0, 12)
            };
            code = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 0, 0, 14),
                AccessibleName = "Verification code".T()
            };
            var confirm = new DialogButton
            {
                Text = "Continue".T(),
                Anchor = AnchorStyles.Right,
                AutoSize = true,
                MinimumSize = new Size(124, 36),
                Padding = new Padding(12, 0, 12, 0),
                Margin = Padding.Empty,
                DialogResult = DialogResult.OK
            };
            var cancel = new DialogButton
            {
                Text = "Cancel".T(), AutoSize = true, MinimumSize = new Size(96, 36),
                Padding = new Padding(12, 0, 12, 0), Margin = new Padding(0, 0, 8, 0),
                DialogResult = DialogResult.Cancel
            };
            var buttons = new FlowLayoutPanel
            {
                Anchor = AnchorStyles.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, Margin = Padding.Empty
            };
            DesktopTheme.StyleButton(confirm, primary: true);
            DesktopTheme.StyleButton(cancel);
            buttons.Controls.AddRange([cancel, confirm]);
            layout.Controls.Add(prompt, 0, 0);
            layout.Controls.Add(code, 0, 1);
            layout.Controls.Add(buttons, 0, 2);
            layout.SizeChanged += (_, _) =>
            {
                if (layout.Height > 0 && dialog.ClientSize.Height != layout.Height)
                    dialog.ClientSize = new Size(dialog.ClientSize.Width, layout.Height);
            };
            dialog.Controls.Add(layout);
            DesktopTheme.ThemeTitleBar(dialog);
            code.BackColor = DesktopTheme.Surface;
            code.ForeColor = prompt.ForeColor = DesktopTheme.Text;
            dialog.AcceptButton = confirm;
            dialog.CancelButton = cancel;
            dialog.ActiveControl = code;
            return dialog;
        }

        private void SetInputsEnabled(bool enabled)
        {
            layout.SuspendLayout();
            try
            {
                foreach (Control control in new Control[] { project, projects, language, method, remember, botHelp, signIn })
                    control.Enabled = enabled;
                foreach (var field in new[] { username, password, botName })
                {
                    field.ReadOnly = !enabled;
                    field.TabStop = enabled;
                    DesktopTheme.StyleInput(field, readOnly: !enabled);
                }
                if (!DesktopTheme.IsDark && !SystemInformation.HighContrast)
                    signIn.BackColor = enabled ? DesktopTheme.AccentFill : DesktopTheme.Hover;
            }
            finally
            {
                layout.ResumeLayout(performLayout: true);
            }
            layout.Invalidate(invalidateChildren: true);
        }

        private void SetNotice(string text, bool error = false)
        {
            notice.Text = text;
            notice.ForeColor = error ? DesktopTheme.Error : DesktopTheme.Muted;
        }
    }
}
