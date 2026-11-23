using System.Linq;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using System.Xml.Linq;
using System;
using System.Collections.Specialized;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using sweepnet;

public sealed class SweepNetFixture : HttpMessageHandler
{
    private int reviewRequests;
    private int editRequests;
    private int csrfRequests;
    private int historyRequests;
    private int clientLoginRequests;
    private int throttleRequests;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        Check(request.RequestUri.Scheme == "https", "HTTPS");
        Check(request.RequestUri.AbsolutePath == "/wiki/w/api.php", "custom API path");
        Check(request.Headers.UserAgent.ToString().Contains("Sweep-Net/"), "User-Agent");
        NameValueCollection data = request.Method == HttpMethod.Post
            ? HttpUtility.ParseQueryString(await request.Content.ReadAsStringAsync())
            : HttpUtility.ParseQueryString(request.RequestUri.Query);
        Check(data["format"] == "xml", "response format");

        string response;
        switch (data["action"])
        {
            case "clientlogin":
                clientLoginRequests++;
                Check(request.Method == HttpMethod.Post && data["logintoken"] == "LOGIN+\\", "interactive login token");
                if (clientLoginRequests == 1)
                {
                    Check(data["username"] == "Example" && data["password"] == "account&pass" &&
                        data["rememberMe"] == "1", "account login and remember flag");
                    response = "<clientlogin status='UI'><requests><request><fields>" +
                        "<OATHToken type='string' /></fields></request></requests></clientlogin>";
                }
                else
                {
                    Check(data["logincontinue"] == "1" && data["OATHToken"] == "246810" &&
                        data["password"] == null, "MFA continuation");
                    response = "<clientlogin status='PASS' username='Example'/>";
                }
                break;
            case "retry":
                if (++throttleRequests == 1)
                {
                    var busy = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                    busy.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
                    return busy;
                }
                response = "<success/>";
                break;
            case "login":
                Check(request.Method == HttpMethod.Post && data["lgname"] == "Example@Sweep" &&
                    data["lgpassword"] == "test&pass" && data["lgtoken"] == "LOGIN+\\", "login body");
                response = "<login result='Success'/>";
                break;
            case "review":
                reviewRequests++;
                Check(data["assert"] == "user" && data["revid"] == "4294967298" &&
                    data["comment"] == "A & B", "review request");
                Check(data["token"] == "CSRF" + csrfRequests + "+\\", "review token");
                Check((reviewRequests == 3) == (data["unapprove"] == "1"), "unreview request");
                response = reviewRequests == 1 ? "<error code='badtoken' info='Expired'/>" : "<review result='Success'/>";
                break;
            case "edit":
                editRequests++;
                Check(data["assert"] == "user" && data["maxlag"] == "5" && data["nocreate"] == "1" &&
                    data["baserevid"] == "4294967298" && data["title"] == "Test & article",
                    "edit conflict protection and title");
                if (editRequests <= 2)
                {
                    Check(data["text"] == "New text & symbols", "edit text");
                    response = editRequests == 1 ? "<edit result='Success' newrevid='4294967299'/>"
                        : "<error code='editconflict' info='The base revision changed'/>";
                }
                else
                {
                    Check(data["undo"] == "4294967298" && data["undoafter"] == "4294967296", "revert range");
                    response = "<edit result='Success' newrevid='4294967300'/>";
                }
                break;
            case "compare":
                Check(data["fromrev"] == "4294967296" && data["torev"] == "4294967298", "compare range");
                response = "<compare>&lt;tr&gt;Diff&lt;/tr&gt;</compare>";
                break;
            case "parse":
                Check(data["oldid"] == "4294967298", "preview revision");
                response = "<parse><text>&lt;p&gt;Preview&lt;/p&gt;</text></parse>";
                break;
            case "query":
                if (data["meta"] == "siteinfo")
                    response = "<query><general/><namespaces><ns id='6' canonical='File'>File</ns></namespaces></query>";
                else if (data["meta"] == "userinfo")
                    response = "<query><userinfo><rights><r>read</r><r>review</r></rights></userinfo></query>";
                else if (data["meta"] == "tokens")
                {
                    bool csrf = data["type"] == "csrf";
                    Check(!csrf || data["assert"] == "user", "authenticated CSRF query");
                    response = "<query><tokens " + (csrf ? "csrftoken='CSRF" + (++csrfRequests) : "logintoken='LOGIN") + "+\\'/></query>";
                }
                else if (data["rvprop"] == "ids|content")
                {
                    Check(data["rvslots"] == "main", "revision slots");
                    response = "<query><pages><page title='Test &amp; article'><revisions><rev revid='4294967298'>" +
                        "<slots><slot role='main' xml:space='preserve'>  Page text\n</slot></slots></rev></revisions></page></pages></query>";
                }
                else
                {
                    historyRequests++;
                    if (historyRequests == 1)
                    {
                        response = "<continue rvcontinue='20261122|4294967296' continue='||flagged'/>" +
                            "<query><pages><page ns='0'><flagged stable_revid='4294967296'/>" +
                            "<revisions><rev revid='4294967298' timestamp='2026-11-23T00:00:00Z' size='35'/>" +
                            "</revisions></page></pages></query>";
                    }
                    else
                    {
                        Check(data["rvcontinue"] == "20261122|4294967296" && data["continue"] == "||flagged", "complete continuation");
                        response = "<query><pages><page ns='0'><revisions>" +
                            "<rev revid='4294967296' timestamp='2026-11-22T00:00:00Z' user='Reviewer' comment='Stable' size='10'/>" +
                            "</revisions></page></pages></query>";
                    }
                }
                break;
            default:
                throw new Exception("Unexpected API action");
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") };
    }

    private static void Check(bool condition, string scenario)
    {
        if (!condition)
            throw new Exception("Failed: " + scenario);
    }

    public static void Run()
    {
        var fixture = new SweepNetFixture();
        using (var site = new MediaWikiSite("http://test.invalid/wiki/w/api.php", fixture))
        {
            site.Discover();
            Check(site.SiteRoot == "https://test.invalid" && site.ScriptPath == "/wiki/w/", "site discovery");
            site.Login("Example", "account&pass", prompt =>
            {
                Check(prompt.Contains("authenticator"), "MFA prompt");
                return "246810";
            }, remember: true);
            site.Login("Example@Sweep", "test&pass");
            Check(site.Query("action=retry").Element("success") != null && fixture.throttleRequests == 2, "HTTP 429 retry");
            Check(site.CanReview(), "review permission");
            var session = new WikiSession("https://test.invalid/wiki/w/api.php", new[]
            {
                new WikiCookie("TestSession", "synthetic value", "/", DateTime.UtcNow.AddDays(1), true),
                new WikiCookie("ExpiredSession", "expired", "/", DateTime.UtcNow.AddDays(-1), true)
            });
            byte[] encrypted = RememberedSignIn.Protect(new SavedSignIn("test", "Example", session));
            Check(!System.Text.Encoding.UTF8.GetString(encrypted).Contains("synthetic value"), "protected session data");
            SavedSignIn saved = RememberedSignIn.Unprotect(encrypted);
            Check(saved.User == "Example" && saved.Session.Cookies.Length == 2, "saved-session round trip");
            Check(!site.RestoreSession(saved.Session with { Endpoint = "https://another.invalid/api.php" }), "reject other wiki");
            Check(site.RestoreSession(saved.Session) && site.ExportSession().Cookies.Length == 1 &&
                site.ExportSession().Cookies[0].Name == "TestSession", "restored session with expired cookie filtered");
            string link = WBcallback.ProcessPage("[[Example & article]]", site);
            Check(link.Contains("https://test.invalid/wiki/w/index.php?title=Example_%26_article") &&
                !link.Contains("sweepnet.invalid"), "wiki tooltip href");
            site.Review(4294967298, false, "A & B");
            site.Review(4294967298, true, "A & B");
            Check(fixture.reviewRequests == 3, "retry only the bad token");

            var edit = new WikiPageEditor(site, "Test & article");
            edit.Load();
            Check(edit.Revision.Text == "  Page text\n", "preserved wikitext");
            Check(edit.Save("New text & symbols", "Summary", false) == 4294967299, "edit result");
            try
            {
                edit.Save("New text & symbols", "Summary", false);
                throw new Exception("Expected an edit conflict");
            }
            catch (MediaWikiException error) { if (error.Code != "editconflict") throw; }
            Check(fixture.editRequests == 2, "do not retry a conflict");
            Check(site.Edit(edit.Revision.Title, edit.Revision.Id, "Undo", false,
                "&undo=4294967298&undoafter=4294967296") == 4294967300, "undo result");

            var page = new SweepNetPage(site, "Test & article");
            Check(page.LoadRevision(-1), "revision history");
            Check(page.stable.revid == 4294967296 && page.curr.revid == 4294967298 &&
                page.unflagged_count == 1 && page.curr.diffsize == 25 &&
                page.curr.user == "" && page.curr.comm == "", "history with hidden metadata");
            Check(site.Compare(4294967296, 4294967298) == "<tr>Diff</tr>", "comparison");
            Check(site.Render(4294967298) == "<p>Preview</p>", "preview");

            string html = "<tr><td class='diff-lineno'>Line 5:</td><td class='diff-lineno'>Line 9:</td></tr>" +
                "<tr><td class='diff-context diff-side-added'>context</td></tr>" +
                "<tr><td class='diff-empty'></td></tr>" +
                "<tr><td class='diff-addedline diff-side-added'><div> &amp; <ins>text</ins> </div></td></tr>";
            var pieces = DiffEditor.SplitIntoPieces(ref html);
            Check(pieces.Count == 1 && pieces[0].starting == 10 && pieces[0].text == " & text " &&
                html.Contains("for_buttons") && html.Contains("data-sweep-edit=\"1\""), "professional diff editing");
        }
    }
}


internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--ui") || args.Contains("--layouts"))
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetDefaultFont(new Font("Segoe UI", 10));
        }

        foreach (string language in new[] { "ru", "en", "uk" })
        {
            if (!i18n.LoadLanguage(language) || i18n.GetText("diff_head").Length == 0)
                throw new Exception("Missing locale or diff stylesheet: " + language);
        }
        i18n.LoadLanguage("en");
        SweepNetFixture.Run();
        Console.WriteLine("Fixture passed: account/2FA, saved-session restoration, wiki links, bot login, retry after 429 and badtoken, review, unreview, edit conflict, undo, revision history, comparison, preview and diff editing.");

        if (args.Contains("--ui") || args.Contains("--layouts"))
            TestDialogLayouts();

        if (args.Contains("--live") || args.Contains("--ui"))
            TestLive(args.Contains("--ui"));
    }

    private static void TestLive(bool verifyUi)
    {
        using var site = new MediaWikiSite("https://ru.wikipedia.org");
        site.Discover();
        foreach (var feed in new (string Module, string Parameters)[]
        {
            ("recentchanges", "rclimit=2&rcnamespace=0&rcprop=title|ids&rctype=edit|new"),
            ("oldreviewedpages", "orlimit=2&ornamespace=0"),
            ("unreviewedpages", "urlimit=2&urnamespace=0"),
            ("usercontribs", "uclimit=2&ucuser=Haffman&ucprop=title|ids")
        })
        {
            string query = "action=query&list=" + feed.Module + "&" + feed.Parameters;
            XElement first = site.Query(query);
            string next = MediaWikiSite.ContinueWith(first);
            if (first.Element("query")?.Element(feed.Module) == null || next == null ||
                site.Query(query + next).Element("query")?.Element(feed.Module) == null)
                throw new Exception("Missing data or continuation for " + feed.Module);
        }

        var page = new SweepNetPage(site, "C-Block");
        if (!page.LoadRevision(-1) || page.stable == null || page.curr == null)
            throw new Exception("Live history is missing stable and current revisions");
        string diff = site.Compare(60744350, 155526189);
        if (DiffEditor.SplitIntoPieces(ref diff).Count == 0 || site.GetText(60744350).Length == 0 ||
            site.Render(60744350).Length == 0)
            throw new Exception("Live diff or preview returned no data");
        Console.WriteLine("Live read-only passed: four API feeds with continuation, history, diff, text and preview.");

        if (verifyUi)
            TestUi(site);
    }

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static void PrepareWindow(Form form)
    {
        form.ShowInTaskbar = false;
        form.Opacity = 0;
        form.Show();
        Application.DoEvents();
    }

    private static void TestDialogLayouts()
    {
        Type options = typeof(AuthForm).Assembly.GetType("sweepnet.Options");
        options.GetMethod("LoadOptions").Invoke(null, null);
        options.GetMethod("SetOption", new[] { typeof(string), typeof(string) }).Invoke(null, new object[] { "language", "ru" });
        i18n.LoadLanguage("ru");
        StreamConfig.LoadDefault();

        int dpi;
        using (var auth = new AuthForm(restoreSignIn: false))
        {
            PrepareWindow(auth);
            dpi = auth.DeviceDpi;
            ComboBox method = Field<ComboBox>(auth, "method");
            Require(auth.Icon != null && Field<CheckBox>(auth, "remember").Visible &&
                Field<CheckBox>(auth, "remember").Text == "Запомнить вход", "Remember option and icon on account login");
            Button signIn = Field<Button>(auth, "signIn");
            foreach (int mode in new[] { 0, 1, 0 })
            {
                method.SelectedIndex = mode;
                auth.PerformLayout();
                Require(signIn.Height <= auth.LogicalToDeviceUnits(44) && signIn.Bottom + signIn.Height / 4 <= auth.ClientSize.Height,
                    $"Sign-in button overflow at {auth.DeviceDpi} DPI, mode {mode}: {signIn.Bounds} / {auth.ClientSize}");
            }
            auth.Close();
        }

        var createCode = typeof(AuthForm).GetMethod("CreateCodeDialog", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (string language in new[] { "ru", "uk", "en" })
        {
            i18n.LoadLanguage(language);
            object[] arguments = { i18n.GetXml("Enter the verification code from your authenticator app."), null };
            using var codeDialog = (Form)createCode.Invoke(null, arguments);
            PrepareWindow(codeDialog);
            var code = (TextBox)arguments[1];
            var prompt = (Label)code.Parent.Controls[0];
            var button = (Button)codeDialog.AcceptButton;
            Require(prompt.Height >= prompt.GetPreferredSize(new Size(prompt.Width, 0)).Height &&
                prompt.Bottom < code.Top && code.Bottom < button.Top && button.Bottom < codeDialog.ClientSize.Height,
                $"Verification dialog layout failed at {codeDialog.DeviceDpi} DPI in {language}");
            codeDialog.Close();
        }

        i18n.LoadLanguage("ru");
        using (var stream = new StreamConf())
        {
            PrepareWindow(stream);
            TabControl modes = Field<TabControl>(stream, "modes");
            Require(modes.TabCount == 5 && modes.TabPages.Cast<TabPage>().All(page => page.Text.Length > 1) &&
                Enumerable.Range(0, modes.TabCount).All(i => modes.GetTabRect(i).Right <= modes.ClientSize.Width),
                $"Stream modes do not fit at {stream.DeviceDpi} DPI: {modes.Size}, parent {modes.Parent.Size}, window {stream.ClientSize}, tabs {string.Join(", ", Enumerable.Range(0, modes.TabCount).Select(i => modes.TabPages[i].Text + " " + modes.GetTabRect(i).Right))}");
            modes.SelectedIndex = 1;
            var pending = Field<ComboBox>(stream, "pending");
            pending.SelectedIndex = 2;
            Require(Field<TableLayoutPanel>(stream, "pendingDateField").Visible &&
                !Field<TableLayoutPanel>(stream, "categoryField").Visible, "Date field should follow the pending source");
            pending.SelectedIndex = 5;
            Require(!Field<TableLayoutPanel>(stream, "pendingDateField").Visible &&
                Field<TableLayoutPanel>(stream, "categoryField").Visible, "Category field should follow the pending source");
            Field<TextBox>(stream, "category").Text = "Sample category";
            Field<CheckBox>(stream, "redirects").Checked = false;
            typeof(StreamConf).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stream, null);
            Require(StreamConfig.GetParamRedir() == "nonredirects" && StreamConfig.GetParamCategory() == "Sample category",
                "Stream settings did not preserve the category and redirect filter");
        }

        using (var settings = new SettingsForm())
        {
            var tabs = Field<TabControl>(settings, "tabControl1");
            Require(tabs.TabPages.Cast<TabPage>().Any(tab => tab.Text == "Горячие клавиши" &&
                tab.Controls[0].Controls.Count == 12), "Keyboard shortcut table inside Settings");
        }
        StreamConfig.SetOption("user_time", "23.11.2026 14:30:25");
        Require(StreamConfig.GetDateFromMode4() == new DateTime(2026, 11, 23, 14, 30, 25), "Contribution date");
        Console.WriteLine($"Dialog layouts passed at {dpi} DPI ({dpi / 96d:P0}).");
    }

    private static void TestUi(MediaWikiSite site)
    {
        var flags = BindingFlags.Static | BindingFlags.Public;
        Assembly app = typeof(MainForm).Assembly;
        Type options = app.GetType("sweepnet.Options");
        options.GetMethod("LoadOptions", flags).Invoke(null, null);
        i18n.LoadLanguage("ru");

        using var form = new MainForm(new CoreOperations { mysite = site, domain = site.SiteRoot });
        typeof(MainForm).GetField("startc_showed", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public)
            .SetValue(form, true);
        StreamConfig.SetOption("mode", 3);
        StreamConfig.list = new System.Collections.Generic.List<string> { "C-Block" };
        form.Shown += (_, _) => { form.WindowState = FormWindowState.Maximized; form.Start_Work(); };
        if (!Environment.GetCommandLineArgs().Contains("--keep-ui"))
        {
            form.ShowInTaskbar = false;
            form.Opacity = 0;
        }

        using var timer = new System.Windows.Forms.Timer { Interval = 750 };
        int ticks = 0;
        Exception failure = null;
        timer.Tick += async (_, _) =>
        {
            if (++ticks > 38)
            {
                timer.Stop();
                failure = new Exception("The diff did not reach WebView2");
                form.Close();
                return;
            }
            if (form.current_diff?.data.Contains("first_difference") != true)
                return;
            timer.Stop();
            try
            {
                var surface = Field<DiffSurface>(form, "diff_browser");
                Control workspace = Field<Control>(form, "main_panel");
                Control sidebar = Field<Control>(form, "listbox");
                var review = Field<ToolStripButton>(form, "review_button");
                var toolbar = Field<ToolStrip>(form, "pages_tool_panel");
                Require(surface.Height >= workspace.Height * 0.72 && sidebar.Parent.Height == surface.Height &&
                    review.Width >= 37 && review.Height >= 34 &&
                    toolbar.Items.OfType<ToolStripLabel>().Any(label => label.Text == "Проверка") &&
                    !Field<ToolStrip>(form, "revs_tool_panel").Visible,
                    $"Workspace is compressed at {form.DeviceDpi} DPI: diff {surface.Size}, list {sidebar.Size}, workspace {workspace.Size}, button {review.Size}.");

                object viewer = surface.GetType().GetField("view", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(surface);
                var evaluate = viewer.GetType().GetMethod("ExecuteScriptAsync");
                string state = await (Task<string>)evaluate.Invoke(viewer,
                    new object[] { "(document.getElementById('first_difference') && typeof window.sweepNetEdit === 'function') ? window.innerHeight : 0" });
                if (state == "0" || state == "null")
                {
                    timer.Start();
                    return;
                }
                int contentHeight = int.Parse(state);
                Require(contentHeight >= 250, $"WebView2 viewport is only {contentHeight} CSS pixels tall");
                Require(await (Task<string>)evaluate.Invoke(viewer, new object[] { "Boolean(document.querySelector('.sweep-summary'))" }) == "true",
                    "Summary block in the editable live diff");
                await CheckEditorTableAsync(form, surface, viewer, evaluate);
                await CheckRevisionModeAsync(form, site, viewer, evaluate);
                await CheckFeedSelectionAsync(form, surface);
                await CheckMovedParagraphAsync(site, surface, viewer, evaluate);
                Console.WriteLine($"UI passed at {form.DeviceDpi} DPI: {contentHeight} CSS-pixel viewport, one toolbar row, summary, editor table, revision mode, recovering page selection and two-way paragraph navigation.");

                if (!Environment.GetCommandLineArgs().Contains("--keep-ui"))
                    form.Close();
            }
            catch (Exception error)
            {
                failure = error;
                form.Close();
            }
        };
        timer.Start();
        Application.Run(form);
        if (failure != null)
            throw failure;
    }

    private static async Task CheckEditorTableAsync(MainForm form, DiffSurface surface, object viewer, MethodInfo evaluate)
    {
        var toggle = Field<ToolStripButton>(form, "show_user_info_button");
        toggle.PerformClick();
        for (int i = 0; i < 60; i++)
        {
            string table = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                Boolean(document.querySelector('.sweep-authors thead th') &&
                    document.querySelector('.sweep-authors tbody tr') &&
                    getComputedStyle(document.querySelector('.sweep-authors thead th')).fontWeight === '700')
                """ });
            if (table == "true")
            {
                var toolbar = Field<ToolStrip>(form, "pages_tool_panel");
                using var bitmap = new Bitmap(toggle.Width, toggle.Height);
                using var graphics = Graphics.FromImage(bitmap);
                toolbar.Renderer.DrawButtonBackground(new ToolStripItemRenderEventArgs(graphics, toggle));
                Require(bitmap.GetPixel(3, 3).A == 255, "Active button uses solid fill");
                toggle.PerformClick();
                return;
            }
            await Task.Delay(150);
        }
        throw new Exception("The live editor details table did not load");
    }

    private static async Task CheckRevisionModeAsync(MainForm form, MediaWikiSite site, object viewer, MethodInfo evaluate)
    {
        Element element = form.current_revision;
        var page = element.page;
        var original = (page.list, page.stable, page.curr);
        var revisions = site.Query("action=query&prop=revisions&rvlimit=3&rvprop=ids|timestamp|size&titles=" +
            MediaWikiSite.Encode(element.title)).Descendants("rev").Reverse().Select(rev => new WikiRevision
            {
                revid = (long)rev.Attribute("revid"),
                timestamp = (string)rev.Attribute("timestamp"),
                size = (int)rev.Attribute("size"),
                user = "Same author",
                rand = Tools.FullRandom()
            }).ToList();
        Require(revisions.Count == 3, "The revision test requires three public versions");
        var earlier = revisions[0];
        var middle = revisions[1];
        var latest = revisions[2];
        earlier.flagged = true;
        page.list = revisions;
        page.stable = earlier;
        page.curr = latest;
        element.MakeRevisions();

        var toolbarButton = Field<ToolStripButton>(form, "pro_mode");
        var group = Field<ToolStripButton>(form, "p_gmc");
        var leftPanel = Field<SplitContainer>(form, "splitContainer1");
        var list = Field<MyRevBox>(form, "revbox");
        var nativeMouseUp = typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic);
        var pick = typeof(MainForm).GetMethod("PickRevision", BindingFlags.Instance | BindingFlags.NonPublic);

        void ClickRow(int index, MouseButtons button = MouseButtons.Left)
        {
            var rect = list.GetItemRectangle(index);
            nativeMouseUp.Invoke(list, new object[] { new MouseEventArgs(button, 1, rect.X + 12, rect.Y + rect.Height / 2, 0) });
        }

        Require(toolbarButton.Enabled, "The revision button works with one pending editor");
        toolbarButton.PerformClick();
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, latest.revid);
        Require(toolbarButton.Checked && !leftPanel.Panel1Collapsed && list.Items.Count == 3 &&
            form.curr2a.revision == earlier && form.curr2b.revision == latest &&
            !Field<ToolStripButton>(form, "p_next").Enabled, "Show all unreviewed changes on opening history");

        group.PerformClick();
        Require(list.Items.Count == 2, "Group consecutive edits by the same author");
        ClickRow(0);
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, latest.revid);
        group.PerformClick();
        ClickRow(1);
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, middle.revid);
        ClickRow(0);
        await WaitForRevisionDocument(viewer, evaluate, middle.revid, latest.revid);

        ClickRow(2);
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid);
        pick.Invoke(form, new[] { list.Items[0], (object)true });
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, latest.revid);
        pick.Invoke(form, new[] { list.Items[2], (object)true });
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, latest.revid);
        Require(form.curr2a.revision == earlier && form.curr2b.revision == latest,
            "Arbitrary comparisons always run from earlier to later");

        ClickRow(1, MouseButtons.Right);
        Field<ToolStripMenuItem>(form, "ViewToolStripMenuItem").PerformClick();
        Field<ContextMenuStrip>(form, "rev_context").Close();
        await WaitForRevisionDocument(viewer, evaluate, middle.revid, preview: true);
        ClickRow(1, MouseButtons.Right);
        Field<ToolStripMenuItem>(form, "backToolStripMenuItem").PerformClick();
        Field<ContextMenuStrip>(form, "rev_context").Close();
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, latest.revid);

        toolbarButton.PerformClick();
        Require(!toolbarButton.Checked && leftPanel.Panel1Collapsed, "Close revision view");
        page.stable = null;
        page.list = [latest];
        element.MakeRevisions();
        toolbarButton.PerformClick();
        await WaitForRevisionDocument(viewer, evaluate, latest.revid);
        Require(toolbarButton.Checked && list.Items.Count == 1, "An only revision opens as text");
        toolbarButton.PerformClick();

        (page.list, page.stable, page.curr) = original;
        element.MakeRevisions();
    }

    private static async Task WaitForRevisionDocument(object viewer, MethodInfo evaluate, long earlier, long? later = null,
        bool preview = false)
    {
        string expected = later.HasValue ? $"{earlier},{later}" : earlier.ToString();
        string body = preview ? ".sweep-preview" : ".sweep-diff";
        string script = "Boolean(document.querySelector('" + body + "') && " +
            "Array.from(document.querySelectorAll('[data-revision-id]'), node => node.dataset.revisionId).join(',') === '" +
            expected + "')";
        for (int attempt = 0; attempt < 80; attempt++)
        {
            if (await (Task<string>)evaluate.Invoke(viewer, new object[] { script }) == "true")
                return;
            await Task.Delay(150);
        }
        throw new Exception("Revision output did not load for " + expected);
    }

    private static async Task CheckFeedSelectionAsync(MainForm form, DiffSurface surface)
    {
        CoreOperations core = form.aw;
        Element vanished = form.current_revision;
        vanished.delete_me = vanished.skip_me = true;
        core.NewEvent("skip" + vanished.rand);
        for (int i = 0; i < 30 && form.current_revision != null; i++)
            await Task.Delay(100);

        var sidebar = Field<MyListBox>(form, "listbox");
        Require(form.current_revision == null && sidebar.Enabled && Field<Label>(form, "label1").Text == "",
            "Skipping an unavailable page leaves the sidebar enabled and clears the stale title");

        var stale = new Element { title = "Vanishing fixture page" };
        stale.FinishStart(core.mysite);
        var available = new Element { title = vanished.title };
        available.FinishStart(core.mysite);
        lock (core.list.list)
        {
            core.list.Add(stale);
            core.list.Add(available);
        }
        form.wl.UpdateItems(core, check_hash: false);
        int staleIndex = sidebar.Items.IndexOf(stale.rand.ToString());
        int availableIndex = sidebar.Items.IndexOf(available.rand.ToString());
        Require(staleIndex >= 0 && availableIndex >= 0, "Selection fixture rows exist");
        stale.delete_me = true;
        sidebar.SelectedIndex = staleIndex;
        Require(form.current_revision == null && sidebar.Enabled, "Clicking a stale row does not open another page or disable the sidebar");
        availableIndex = sidebar.Items.IndexOf(available.rand.ToString());
        Require(availableIndex >= 0, "A valid row remains selectable");
        sidebar.SelectedIndex = availableIndex;
        Require(form.current_revision == available && sidebar.Enabled, "A valid row opens after the selected page disappeared");
        for (int i = 0; i < 60 && form.current_diff?.element != available; i++)
            await Task.Delay(150);
        Require(form.current_diff?.element == available, "Diff for the newly selected row is loaded");
        await Task.Delay(300);
    }

    private static async Task CheckMovedParagraphAsync(MediaWikiSite site, DiffSurface surface, object viewer, MethodInfo evaluate)
    {
        string moved = "Параграф о первом разделе статьи. Он содержит достаточно слов для точного определения перемещения.";
        string other = "Длинный абзац, который останется на этой позиции. Он нужен, чтобы проверить сравнение версий страницы.\n" +
            "Второй абзац, остающийся рядом с предыдущим. Он значительно отличается и содержит другие формулировки.";
        string diff = site.Query("action=compare&prop=diff&fromtext=" + MediaWikiSite.Encode(moved + "\n" + other) +
            "&totext=" + MediaWikiSite.Encode(other + "\n" + moved)).Element("compare").Value;
        Require(diff.Contains("mw-diff-movedpara-left") && diff.Contains("mw-diff-movedpara-right"), "Live move markup from MediaWiki");
        var ready = new TaskCompletionSource();
        EventHandler loaded = (_, _) => ready.TrySetResult();
        surface.DocumentReady += loaded;
        try
        {
            surface.DocumentText = "<html><body><table class=\"sweep-diff\">" + diff +
                "<tr><td class=\"diff-deletedline\"><del class=\"diffchange\"> </del></td></tr></table></body></html>";
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
            string check = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                (() => {
                    const buttons = Array.from(document.querySelectorAll('button[data-sweep-move]'));
                    return buttons.length === 2 && buttons[0].textContent === '↪' && buttons[1].textContent === '↩' &&
                        buttons.every(button => {
                            button.click();
                            const name = button.dataset.sweepMove.slice(1);
                            return document.getElementsByName(name)[0].closest('tr').classList.contains('sweep-move-target');
                        }) &&
                        document.querySelector('del').classList.contains('sweep-whitespace') &&
                        getComputedStyle(document.querySelector('del')).backgroundImage.includes('linear-gradient');
                })()
                """ });
            Require(check == "true", "Moved-paragraph controls or deletion marking in WebView2");
        }
        finally
        {
            surface.DocumentReady -= loaded;
        }
    }

}
