using System;
using System.Collections;
using System.Drawing;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace sweepnet
{
    public sealed partial class AuthForm : Form
    {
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
        private readonly ComboBox project = new DialogChoice(rounded: true);
        private readonly ComboBox language = new DialogChoice(rounded: true);
        private readonly ComboBox method = new DialogChoice(rounded: true);
        private readonly Button projects = new DialogPlusButton();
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
            BuildLayout();
            projects.Click += (_, _) => EditProjects();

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
            SiteManagerClass.LoadFromSettings();
            LoadProjects(selectedProject ?? Options.GetOption("wiki"));
            if (Properties.Settings.Default.i2.StartsWith("dpapi:", StringComparison.Ordinal) &&
                Options.GetOptionInt(Options.SAVE_PASS) == 1)
                method.SelectedIndex = 1;
            Translate();
            RestoreBotCredentials();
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

        private void ShowMethod()
        {
            bool bot = UsesBotPassword;
            layout.SuspendLayout();
            botNameField.Visible = bot;
            botHelp.Visible = bot;
            remember.Text = bot ? "Remember bot password".T() : "Stay signed in".T();
            layout.ResumeLayout(performLayout: true);
            password.Clear();
            if (bot)
                RestoreBotCredentials();
            SetNotice(bot
                ? "Enter the name you chose on the Bot passwords page and the separate password it generated.".T()
                : "Use your usual wiki username and password. If needed, the wiki will ask for a verification code.".T());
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
            layoutHints.SetToolTip(projects, projects.AccessibleName);
            project.AccessibleName = projectLabel.Text;
            language.AccessibleName = languageLabel.Text;
            method.AccessibleName = methodLabel.Text;
            username.AccessibleName = userLabel.Text;
            botName.AccessibleName = botNameLabel.Text;
            password.AccessibleName = passwordLabel.Text;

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
            using var window = new SiteManager(selected);
            if (window.ShowDialog(this) == DialogResult.OK)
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
            var dialog = new Form { Text = "Verification code".T(), ShowInTaskbar = false };
            StyleWindow(dialog, new Size(405, 190));
            dialog.StartPosition = FormStartPosition.CenterParent;
            dialog.AutoScroll = true;
            var layout = DialogLayout.Column(DockStyle.Top);
            layout.Padding = new Padding(24, 21, 24, 20);

            var prompt = new Label
            {
                Text = question,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 12)
            };
            var codeInput = new TextBox
            {
                AccessibleName = "Verification code".T()
            };
            code = codeInput;
            var entry = Entry(codeInput);
            entry.Dock = DockStyle.Top;
            entry.Margin = new Padding(0, 0, 0, 16);
            var confirm = DialogLayout.Action("Continue", primary: true);
            confirm.DialogResult = DialogResult.OK;
            confirm.Margin = Padding.Empty;
            var cancel = DialogLayout.Action("Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            var buttons = DialogLayout.ActionRow(AnchorStyles.Right, cancel, confirm);
            layout.Controls.Add(prompt, 0, 0);
            layout.Controls.Add(entry, 0, 1);
            layout.Controls.Add(buttons, 0, 2);
            layout.Resize += (_, _) => LimitLabelWidth(prompt, layout);
            dialog.Controls.Add(layout);
            FitWindow(dialog, layout);
            dialog.AcceptButton = confirm;
            dialog.CancelButton = cancel;
            dialog.Shown += (_, _) => codeInput.Focus();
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
                    if (field.Parent is SignInEntry)
                        field.BorderStyle = BorderStyle.None;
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
            if (!SystemInformation.HighContrast)
            {
                notice.ForeColor = error ? DesktopTheme.Error : DesktopTheme.Muted;
                notice.BackColor = DesktopTheme.Mix(DesktopTheme.Surface,
                    error ? DesktopTheme.Error : DesktopTheme.Accent, DesktopTheme.IsDark ? .065f : .04f);
            }
        }
    }
}
