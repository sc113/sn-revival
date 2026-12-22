using System;
using System.IO;
using System.ComponentModel;
using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace sweepnet
{
    internal enum DiffView { Color, Wiki, Inline }

    internal sealed class DiffSurface : Panel
    {
        private const string Host = "https://sweepnet.invalid/";
        private readonly WebView2 view = new() { Dock = DockStyle.Fill, AllowExternalDrop = false };
        private readonly string script;
        private string document = "";
        private string address = "";
        private string ready = "";
        private string nonce = "";
        private bool started;
        private DiffView diffView;
        private CancellationTokenSource inlineRequest;
        private bool inlineAttempted;
        private static readonly Regex Comparison = new("<body data-sweep-comparison=\"([0-9]+):([0-9]+)\"");

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal Func<long, long, CancellationToken, string> InlineCompare { get; set; }

        public event EventHandler DocumentReady;
        public event Action<string, string, bool> LinkCheck;
        public event Action<string> ExternalLink;
        public event Action<string> UserClicked;
        public event Action<JsonElement> EditRequested;
        public event Action DraftChanged;
        public event Action<Keys> ShortcutPressed;
        public event Action PointerPressed;
        public bool IsEditing { get; private set; }
        public bool HasDraft { get; private set; }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string WikiOrigin { get; set; } = "";

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string DocumentText
        {
            set
            {
                document = value ?? "";
                IsEditing = false;
                HasDraft = false;
                if (view.CoreWebView2 != null)
                    Render();
            }
        }

        public DiffSurface()
        {
            using var source = typeof(DiffSurface).Assembly.GetManifestResourceStream("sweepnet.diff-view.js");
            using var reader = new StreamReader(source);
            script = reader.ReadToEnd();
            Controls.Add(view);
            ApplyTheme();
            view.Visible = false;
        }

        public async Task InitializeAsync()
        {
            if (started)
                return;
            started = true;
            string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sweep-Net", "WebView2");
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            if (Disposing || IsDisposed)
                return;
            await view.EnsureCoreWebView2Async(environment);
            if (Disposing || IsDisposed)
                return;

            var browser = view.CoreWebView2;
            browser.Settings.AreDefaultContextMenusEnabled = false;
            browser.Settings.AreDevToolsEnabled = false;
            browser.Settings.AreHostObjectsAllowed = false;
            browser.Settings.AreBrowserAcceleratorKeysEnabled = false;
            browser.Settings.IsGeneralAutofillEnabled = false;
            browser.Settings.IsPasswordAutosaveEnabled = false;
            browser.NavigationStarting += (_, e) => e.Cancel = !string.Equals(e.Uri, address, StringComparison.Ordinal);
            browser.FrameNavigationStarting += (_, e) => e.Cancel = true;
            browser.NewWindowRequested += (_, e) => e.Handled = true;
            browser.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            browser.DownloadStarting += (_, e) => e.Cancel = true;
            browser.AddWebResourceRequestedFilter(Host + "*", CoreWebView2WebResourceContext.Document);
            browser.WebResourceRequested += (_, e) =>
            {
                if (e.Request.Uri != address)
                {
                    e.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "");
                    return;
                }

                string entry = "<script nonce=\"" + nonce + "\">" + ThemeScript() + DiffViewScript() + "\n" + script + "</script>";
                string html = document.Contains("</body>", StringComparison.OrdinalIgnoreCase)
                    ? document.Insert(document.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase),
                        entry)
                    : document + entry;
                byte[] bytes = Encoding.UTF8.GetBytes(html);
                string origin = Uri.TryCreate(WikiOrigin, UriKind.Absolute, out Uri wiki) && wiki.Scheme == "https"
                    ? " " + wiki.GetLeftPart(UriPartial.Authority) : "";
                e.Response = environment.CreateWebResourceResponse(new MemoryStream(bytes), 200, "OK",
                    "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n" +
                    "Content-Security-Policy: default-src 'none'; script-src 'nonce-" + nonce +
                    "'; style-src 'unsafe-inline'; img-src data: https://upload.wikimedia.org https://thumb.wikimedia.org" + origin +
                    "; frame-ancestors 'none'; form-action 'none'\r\n");
            };
            browser.NavigationCompleted += (_, e) =>
            {
                if (Disposing || IsDisposed || !e.IsSuccess || !string.Equals(view.Source?.AbsoluteUri, address, StringComparison.Ordinal))
                    return;
                ready = address;
                DocumentReady?.Invoke(this, EventArgs.Empty);
            };
            browser.WebMessageReceived += OnMessage;
            view.Visible = true;
            Render();
        }

        private void Render()
        {
            CancelInline();
            ready = "";
            nonce = Guid.NewGuid().ToString("N");
            address = Host + nonce;
            view.CoreWebView2.Navigate(address);
        }

        private void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!string.Equals(e.Source, ready, StringComparison.Ordinal) || ready.Length == 0)
                return;
            using JsonDocument payload = JsonDocument.Parse(e.WebMessageAsJson);
            JsonElement data = payload.RootElement;
            if (!data.TryGetProperty("type", out JsonElement type))
                return;
            switch (type.GetString())
            {
                case "pointer":
                    PointerPressed?.Invoke();
                    break;
                case "link":
                    LinkCheck?.Invoke(data.GetProperty("id").GetString(), data.GetProperty("title").GetString(),
                        data.TryGetProperty("open", out JsonElement open) && open.GetBoolean());
                    break;
                case "external":
                    ExternalLink?.Invoke(data.GetProperty("url").GetString());
                    break;
                case "user":
                    if (data.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String)
                        UserClicked?.Invoke(name.GetString());
                    break;
                case "focus":
                    IsEditing = data.GetProperty("editing").GetBoolean();
                    break;
                case "apply":
                    EditRequested?.Invoke(data.Clone());
                    break;
                case "draft":
                    HasDraft = data.GetProperty("dirty").GetBoolean();
                    DraftChanged?.Invoke();
                    break;
                case "shortcut":
                    ShortcutPressed?.Invoke((Keys)data.GetProperty("key").GetInt32());
                    break;
            }
        }

        public void FocusView() => view.Focus();

        private static string ThemeName => SystemInformation.HighContrast ? "light" : DesktopTheme.IsDark ? "dark" : "light";

        private static string ThemeScript()
        {
            bool contrast = SystemInformation.HighContrast;
            string track = ColorTranslator.ToHtml(contrast ? Color.FromArgb(SystemColors.Window.ToArgb()) : DesktopTheme.ScrollTrack);
            string thumb = ColorTranslator.ToHtml(contrast ? Color.FromArgb(SystemColors.WindowText.ToArgb()) : DesktopTheme.ScrollThumb);
            return $"document.documentElement.dataset.sweepTheme='{ThemeName}';" +
                $"document.documentElement.classList.toggle('skin-theme-clientpref-night',{(ThemeName == "dark" ? "true" : "false")});" +
                $"document.documentElement.style.setProperty('--sweep-scroll-track','{track}');" +
                $"document.documentElement.style.setProperty('--sweep-scroll-thumb','{thumb}');";
        }

        public void ApplyTheme()
        {
            BackColor = view.DefaultBackgroundColor = SystemInformation.HighContrast ? SystemColors.Window : DesktopTheme.Surface;
            Run(ThemeScript());
        }

        private string DiffViewScript() =>
            "document.documentElement.dataset.sweepDiff=" + JsonSerializer.Serialize(diffView.ToString().ToLowerInvariant()) + ";";

        internal void SetDiffView(DiffView mode)
        {
            diffView = mode;
            Run(DiffViewScript());
            LoadInline();
        }

        internal async void LoadInline()
        {
            if (diffView != DiffView.Inline || inlineAttempted || ready.Length == 0 || InlineCompare == null || IsDisposed)
                return;
            inlineAttempted = true;
            Match match = Comparison.Match(document);
            if (!match.Success || !long.TryParse(match.Groups[1].Value, out long from) ||
                !long.TryParse(match.Groups[2].Value, out long to))
                return;
            var request = new CancellationTokenSource();
            inlineRequest = request;
            try
            {
                string html = await Task.Run(() => InlineCompare(from, to, request.Token), request.Token);
                if (inlineRequest == request && html.Contains("mw-diff-inline-", StringComparison.Ordinal))
                    Run("sweepNetInline(" + JsonSerializer.Serialize(html) + ")");
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception error) { Logging.AddLog(error.Message); }
            finally
            {
                if (inlineRequest == request)
                    inlineRequest = null;
                request.Dispose();
            }
        }

        private void CancelInline()
        {
            inlineRequest?.Cancel();
            inlineRequest = null;
            inlineAttempted = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                CancelInline();
            base.Dispose(disposing);
        }

        public void ScrollPage() => Run("window.scrollBy(0, Math.round(window.innerHeight * 0.9))");

        public void ScrollToDifference(bool keepAuthors = false) =>
            Run("sweepNetScroll(" + (keepAuthors ? "true" : "false") + ")");

        public void SetAuthors(string html, bool scrollTop = false) =>
            Run("sweepNetAuthors(" + JsonSerializer.Serialize(html) + "," + (scrollTop ? "true" : "false") + ")");

        public void EnableEditing() => Run("sweepNetEdit(" + JsonSerializer.Serialize(new
        {
            apply = "Save all changes".T(),
            minor = "Minor change?".T(),
            discard = "Discard draft".T(),
            stage = "Keep this change in the draft".T(),
            saveLine = "Save only this line to the wiki".T()
        }) + ")");

        public void EditStatus(string message, bool busy = false, int[] saved = null) =>
            Run("sweepNetStatus(" + JsonSerializer.Serialize(new { message, busy, saved }) + ")");

        public void FocusDraft()
        {
            view.Focus();
            Run("sweepNetFocusDraft()");
        }

        internal bool FindInPreview()
        {
            if (ready.Length == 0 || !document.Contains("class=\"sweep-preview\""))
                return false;
            view.Focus();
            Run("window.sweepFind?.()");
            return true;
        }

        public void SetLinkStatus(string id, bool exists) =>
            Run("sweepNetLink(" + JsonSerializer.Serialize(id) + "," + (exists ? "true" : "false") + ")");

        private async void Run(string command)
        {
            if (ready.Length == 0 || view.CoreWebView2 == null || IsDisposed)
                return;
            try
            {
                await view.ExecuteScriptAsync("if (location.href === " + JsonSerializer.Serialize(ready) + ") { " + command + "; }");
            }
            catch (Exception error)
            {
                Logging.AddLog(error.Message);
            }
        }
    }
}
