using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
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
    private bool canPatrol = true;
    private int reviewRequests;
    private int editRequests;
    private int csrfRequests;
    private int thanksRequests;
    private int historyRequests;
    private int clientLoginRequests;
    private int throttleRequests;
    private Exception networkFailure;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        if (networkFailure != null)
            throw networkFailure;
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
                bool uk = request.RequestUri.IdnHost == "uk.wikipedia.org";
                string link = uk ? "[[Вікіпедія:Sweep-Net|Sweep-Net]]" : "[[:ru:Википедия:Sweep-Net|Sweep-Net]]";
                string expectedComment = reviewRequests == 3 ? (uk ? "позначку знято через " : "unreviewed via ") + link :
                    (uk ? "A & B (перевірено через " : "A & B (reviewed via ") + link + ")";
                Check(data["assert"] == "user" && data["revid"] == "4294967298" &&
                    data["comment"] == expectedComment && data["tags"] == null,
                    "review and unreview summaries, including bad-token retry");
                Check(data["token"] == "CSRF" + csrfRequests + "+\\", "review token");
                Check((reviewRequests == 3) == (data["unapprove"] == "1"), "unreview request");
                response = reviewRequests == 1 ? "<error code='badtoken' info='Expired'/>" : "<review result='Success'/>";
                break;
            case "thank":
                thanksRequests++;
                Check(request.Method == HttpMethod.Post && data["rev"] == "4294967298" &&
                    data["assert"] == "user" && data["token"] == "CSRF" + csrfRequests + "+\\" &&
                    data["source"] == "sweep-net", "thank the author of the selected revision");
                response = "<result success='1' recipient='Author'/>";
                break;
            case "edit":
                editRequests++;
                Check(data["assert"] == "user" && data["maxlag"] == "5" && data["nocreate"] == "1" &&
                    data["baserevid"] == "4294967298" && data["title"] == "Test & article" && data["tags"] == null,
                    "edit conflict protection and title");
                if (editRequests <= 2)
                {
                    Check(data["text"] == "New text & symbols", "edit text");
                    Check(data["summary"] == "Summary", "edit summary on another wiki");
                    response = editRequests == 1 ? "<edit result='Success' newrevid='4294967299'/>"
                        : "<error code='editconflict' info='The base revision changed'/>";
                }
                else
                {
                    Check(data["undo"] == "4294967298" && data["undoafter"] == "4294967296" &&
                        data["summary"] == "Undo", "revert range and summary");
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
                    response = "<query><general/><namespaces><ns id='6' canonical='File'>Файл</ns>" +
                        "<ns id='14' canonical='Category'>Категория</ns></namespaces>" +
                        "<namespacealiases><ns id='6'>Image</ns></namespacealiases></query>";
                else if (data["meta"] == "userinfo")
                    response = "<query><userinfo><rights><r>read</r>" + (canPatrol ? "<r>review</r>" : "") + "</rights></userinfo></query>";
                else if (data["meta"] == "tokens")
                {
                    bool csrf = data["type"] == "csrf";
                    Check(!csrf || data["assert"] == "user", "authenticated CSRF query");
                    response = "<query><tokens " + (csrf ? "csrftoken='CSRF" + (++csrfRequests) : "logintoken='LOGIN") + "+\\'/></query>";
                }
                else if (data["prop"] == "info|revisions")
                {
                    Check(data["rvdir"] == "newer" && data["rvlimit"] == "1", "look up the earliest visible revision");
                    response = "<query><pages><page title='Example'><revisions>" +
                        "<rev user='Creator' timestamp='2026-11-23T23:30:00Z'/></revisions></page></pages></query>";
                }
                else if (data["rvprop"] == "ids|flagged")
                {
                    Check(data["revids"] == "4294967298", "unreview checks the exact requested revision");
                    response = "<query><pages><page><revisions><rev revid='4294967298'>" +
                        (reviewRequests == 2 ? "<flagged/>" : "") + "</rev></revisions></page></pages></query>";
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
                            "<revisions><rev revid='4294967298' timestamp='2026-11-23T00:00:00Z' size='35'>" +
                            "<tags><tag>sweep-net</tag></tags></rev>" +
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
            fixture.canPatrol = false;
            Check(site.RestoreSession(saved.Session) && !site.HasReviewRight, "restore a signed-in account without patrol rights");
            site.Thank(4294967298);
            Check(fixture.thanksRequests == 1, "thanks does not require the patrol right");
            fixture.canPatrol = true;
            string link = WBcallback.ProcessPage("[[Example & article]]", site);
            Check(link.Contains("https://test.invalid/wiki/w/index.php?title=Example_%26_article") &&
                !link.Contains("sweepnet.invalid"), "wiki tooltip href");
            var linkDetails = WBcallback.CheckLink(site, "Example");
            Check(linkDetails.Exists && linkDetails.Created == DateTimeOffset.Parse("2026-11-23T23:30:00Z") &&
                linkDetails.Author == "Creator", "link check uses the author and time of the first revision");
            site.Review(4294967298, false, "A & B");
            site.Review(4294967298, true, "");
            Check(fixture.reviewRequests == 3, "retry only the bad token");
            var removal = new CoreOperations { mysite = site };
            fixture.networkFailure = new TaskCanceledException("raw timeout", new TimeoutException());
            try
            {
                site.Query("action=query&meta=siteinfo");
                throw new Exception("Expected a request timeout.");
            }
            catch (TimeoutException error)
            {
                Check(error.Message.Contains("00:00:20") && !error.Message.Contains("raw timeout") &&
                    error.InnerException == fixture.networkFailure, "Windows timeout message retains the configured duration.");
            }
            var tls = new HttpRequestException(HttpRequestError.SecureConnectionError, "raw TLS failure");
            fixture.networkFailure = tls;
            string systemMessage = WindowsNetworkError.Describe(tls);
            foreach (string language in new[] { "ru", "uk", "de", "en" })
            {
                i18n.LoadLanguage(language);
                Check(!removal.Review_(156772047), "TLS failure prevents review");
                string notice = removal.GetEvent();
                Check(notice.Contains(systemMessage) && notice.Contains("156772047") && !notice.Contains(tls.Message),
                    $"Windows TLS message is independent of the {language} interface.");
            }
            fixture.networkFailure = null;
            Check(!removal.Review_(4294967298, 1) && fixture.reviewRequests == 3 &&
                removal.GetEvent()?.StartsWith("review-error:", StringComparison.Ordinal) == true,
                "A version without a mark sends no remove request and reports the reason to the UI.");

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
                page.curr.user == "" && page.curr.comm == "" && page.curr.Tags.SequenceEqual(["sweep-net"]),
                "history with hidden metadata and a change tag");
            Check(site.Compare(4294967296, 4294967298) == "<tr>Diff</tr>", "comparison");
            Check(site.Render(4294967298) == "<p>Preview</p>", "preview");

            const string middleTimestamp = "2025-12-17T12:36:42Z";
            page.list.Insert(1, new WikiRevision { revid = 4294967297, user = "Other", timestamp = middleTimestamp,
                comm = "/* Lead */ Underlying change" });
            page.curr.comm = "Latest < &";
            page.unflagged_count = 2;
            var core = new CoreOperations { mysite = site };
            var article = new Element { page = page, stable_id = page.stable.revid, curr_id = page.curr.revid };
            var badges = new FeedState(article);
            Check(badges.FirstTimestamp == middleTimestamp && badges.Timestamp == page.curr.timestamp &&
                badges.PendingCount == 2, "Both feed dates and the pending count come from the same history.");
            string summary = DiffBase._GetDiff(core, article).data;
            Check(summary.Contains("<small class=\"sweep-edit-tag\">sweep-net</small>"),
                "show the revision's change tag beside its edit summary");
            Check(summary.Contains("Underlying change") && summary.Contains("Latest &lt; &amp;") &&
                !summary.Contains("data-comment-revision=\"4294967296\"") &&
                summary.IndexOf("Latest &lt;", StringComparison.Ordinal) < summary.IndexOf("Underlying change", StringComparison.Ordinal),
                "show each comment in the diff range, newest first and escaped");
            var middleTime = DateTimeOffset.Parse(middleTimestamp);
            Check(summary.Contains($"<time class=\"sweep-comment-time\" datetime=\"{middleTime:O}\">{middleTime.ToLocalTime():dd.MM.yyyy HH:mm}</time>"),
                "edit comments include a machine-readable timestamp and a compact local date and time");
            Check(summary.Contains("<span id=\"sweep-title\">Test &amp; article</span>") &&
                summary.Contains("<details class=\"sweep-summary\" open>") &&
                summary.Contains("<details class=\"sweep-comments\" open>") &&
                summary.Contains("class=\"sweep-size added\"") && summary.Contains("+25 bytes"),
                "integrate the article title and actual comparison size into the summary");
            Check(summary.Contains("data-sweep-user=\"true\"") && summary.Contains("User%3AOther") &&
                WBcallback.UserPage("~2026-1") == "Special:Contributions/~2026-1" &&
                WBcallback.UserPage("192.0.2.1") == "Special:Contributions/192.0.2.1",
                "link account names to the current wiki and IPs or temporary accounts to contributions");
            string contributors = Tools.GetColoredListOfUsers(site,
                new System.Collections.Hashtable { ["~2026-1"] = 10, ["192.0.2.1"] = 9, ["Example"] = 1, ["Reviewer"] = 4 });
            Check(contributors.Contains("<span class=\"sweep-author-guest\">" + WBcallback.UserLink(site, "~2026-1")) &&
                contributors.Contains("<span class=\"sweep-author-guest\">" + WBcallback.UserLink(site, "192.0.2.1")) &&
                contributors.Contains("<span class=\"sweep-author-account\">" + WBcallback.UserLink(site, "Example")) &&
                contributors.IndexOf(">Reviewer<", StringComparison.Ordinal) <
                    contributors.IndexOf(">Example<", StringComparison.Ordinal) &&
                contributors.IndexOf(">Example<", StringComparison.Ordinal) <
                    contributors.IndexOf(">~2026-1<", StringComparison.Ordinal),
                "Sort authors by edit count with IPs and temporary accounts last");
            page.curr.comm = "";
            Check(DiffBase._GetDiff(core, article).data.Contains("<small class=\"sweep-edit-tag\">sweep-net</small>"),
                "show the tag when its revision has no edit summary");

            page.stable = null;
            page.is_flagged = false;
            article.stable_id = -1;
            Check(DiffBase._GetDiff(core, article).data.Contains("<tr>Diff</tr>"),
                "compare the first and current versions when neither has been reviewed");
            page.list = [page.curr];
            string firstVersion = DiffBase._GetDiff(core, article).data;
            Check(firstVersion.Contains("Wikitext of the first revision") && firstVersion.Contains("Page text"),
                "show the source with a clear label only when no earlier revision exists");

            string html = "<tr><td class='diff-lineno'>Line 5:</td><td class='diff-lineno'>Line 9:</td></tr>" +
                "<tr><td class='diff-context diff-side-added'>context</td></tr>" +
                "<tr><td class='diff-empty'></td></tr>" +
                "<tr><td class='diff-addedline diff-side-added'><div> &amp; <ins>text</ins> </div></td></tr>";
            var pieces = DiffEditor.SplitIntoPieces(ref html);
            Check(pieces.Count == 1 && pieces[0].starting == 10 && pieces[0].text == " & text " &&
                html.Contains("sweep-line-source") && html.Contains("data-sweep-edit=\"1\"") &&
                html.Contains("Edit this line"), "diff editing keeps the line and labels the pencil");
        }

        using (var ukSite = new MediaWikiSite("https://uk.wikipedia.org/wiki/w/api.php", new SweepNetFixture()))
        {
            ukSite.Discover();
            ukSite.Review(4294967298, false, "A & B");
            ukSite.Review(4294967298, true, "");
        }

        foreach (string rejection in new[] { "badtags", "taggingnotallowed", "tags-apply-not-allowed-one", "tags-apply-no-permission" })
        {
            var tagFixture = new EditTagFixture(rejection);
            using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", tagFixture);
            site.Discover();
            Check(site.Edit("Example", 91, "My summary", false, "&text=Example") == 92 && tagFixture.Attempts == 2,
                "retry the same edit without the tag after " + rejection);
        }

        using var markupSite = new MediaWikiSite("https://test.invalid/wiki/w/api.php", new SweepNetFixture());
        markupSite.Discover();
        var unlink = new TechnicalEditOptions(TechnicalChange.RemoveLink, 1);
        var removeTemplate = new TechnicalEditOptions(TechnicalChange.RemoveTemplate, 1);
        Check(MarkupAddition.IsOnlyChange(markupSite, "A\n{{T|a={{B}}}}\nB", "A\nB", removeTemplate) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A{{X}}{{Y}}", "A", removeTemplate) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A{{T}}", "A", new(TechnicalChange.Template, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A", "A{{T}}", removeTemplate) &&
            MarkupAddition.IsOnlyChange(markupSite, "[[Москва|столица]] и [[Рим]]", "столица и [[Рим]]", unlink) &&
            !MarkupAddition.IsOnlyChange(markupSite, "[[Рим]]", "Рим", new(TechnicalChange.Wikilinks, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "[[Рим]]", "", unlink) &&
            !MarkupAddition.IsOnlyChange(markupSite, "[[Рим]]", "[[Италия|Рим]]", unlink) &&
            !MarkupAddition.IsOnlyChange(markupSite, "Рим", "[[Рим]]", unlink) &&
            !MarkupAddition.IsOnlyChange(markupSite, "[[Category:Rome]]", "Category:Rome", unlink),
            "Template removal and unlinking are independent and preserve surrounding text.");
        var limits = new TechnicalEditOptions(TechnicalChange.All, 1, MaxTemplates: 2, MaxCategories: 3, MaxFiles: 5);
        string fiveFiles = string.Concat(Enumerable.Repeat("[[File:Example.jpg]]", 5));
        Check(MarkupAddition.IsOnlyChange(markupSite, "", fiveFiles, limits) &&
            !MarkupAddition.IsOnlyChange(markupSite, "", fiveFiles + "[[File:Other.jpg]]", limits) &&
            MarkupAddition.IsOnlyChange(markupSite, "A B", "A {{X}} B{{Y}}", limits) &&
            MarkupAddition.IsOnlyChange(markupSite, "{{A}}\n{{B}}\nLead", "Lead", limits) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A", "A{{X}}{{Y}}{{Z}}", limits) &&
            MarkupAddition.IsOnlyChange(markupSite, "A[[Category:X]][[Category:Y]][[Category:Z]]", "A", limits) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A[[Category:X]]", "A", new(TechnicalChange.Category, 1)) &&
            MarkupAddition.IsOnlyChange(markupSite, "[[File:X|[[A]]]]", "", new(TechnicalChange.RemoveFile, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "[[File:X]]A", "B", limits) &&
            MarkupAddition.IsOnlyChange(markupSite, "A!", "A", new(TechnicalChange.RemovePunctuation, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A!", "A", new(TechnicalChange.Punctuation, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A", "A!", new(TechnicalChange.RemovePunctuation, 1)) &&
            MarkupAddition.IsOnlyChange(markupSite, "A🔹", "A", new(TechnicalChange.RemoveSymbols, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "A🔹", "A", new(TechnicalChange.Symbols, 1)),
            "Independent technical directions and per-kind limits.");
        bool Only(string addition) => MarkupAddition.IsOnlyChange(markupSite, "Lead", "Lead\n" + addition);
        Check(MarkupAddition.IsOnlyChange(markupSite, "Lead\n\n[[Category:Example]]", "Lead\n{{предки}}\n[[Category:Example]]") &&
            MarkupAddition.IsOnlyChange(markupSite, "Lead text", "Lead {{template|value={{nested}}}} text") &&
            !MarkupAddition.IsOnlyChange(markupSite, "Lead", "Another lead\n{{example}}") &&
            !Only("{{one}}\n{{two}}") && !Only("{{{parameter}}}"), "only one added template and no other substantive changes");
        Check(Only("[[Категория:Пример|Сортировка]]") && Only("[[Category:Example]]") &&
            Only("[[Image:Example.jpg|thumb|A [[link]] and {{caption}}]]") && Only("[[Файл:Пример.png]]") &&
            !Only("[[:Категория:Пример]]") && !Only("[[Ordinary article]]") && !Only("[[en:File:Example.png]]") &&
            !Only("[[File:Example.png]]\n[[Category:Example]]") && !Only("[[Category:Example]]\nNew text") &&
            !MarkupAddition.IsOnlyChange(markupSite, "Lead\n[[Category:Old]]", "Lead\n[[Category:New]]"),
            "one inserted category or file, with localized namespaces and no unrelated edits");
        Check(MarkupAddition.IsOnlyChange(markupSite, "Текст и Москва.", "Текст и [[Москва]].") &&
            MarkupAddition.IsOnlyChange(markupSite, "[[Target A|Город]]", "[[Target B|Город]]") &&
            MarkupAddition.IsOnlyChange(markupSite, "Текст верен.", "Текст верен!") &&
            MarkupAddition.IsOnlyChange(markupSite, "Москва столица", "Москва — столица") &&
            !MarkupAddition.IsOnlyChange(markupSite, "Текст верен.", "Текст, верен!") &&
            MarkupAddition.IsOnlyChange(markupSite, "Текст верен.", "Текст, верен!", new(TechnicalChange.Punctuation | TechnicalChange.RemovePunctuation, 2)) &&
            MarkupAddition.IsOnlyChange(markupSite, "Текст", "Текст 🔹", new(TechnicalChange.Symbols, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "Текст", "Текст 🔹", new(TechnicalChange.Punctuation, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "Москва", "[[Москва]]", new(TechnicalChange.Symbols, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "Текст", "Текст\n[[File:Example.jpg]]", new(TechnicalChange.Category, 1)) &&
            MarkupAddition.IsOnlyChange(markupSite, "Текст", "Текст\n[[File:Example.jpg]]", new(TechnicalChange.File, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "Текст", "Текст\n[[Category:Example]]", new(TechnicalChange.Template, 1)) &&
            MarkupAddition.IsOnlyChange(markupSite, "Текст", "Текст\n[[Category:Example]]", new(TechnicalChange.Category, 1)) &&
            !MarkupAddition.IsOnlyChange(markupSite, "[[Target A|Город]]", "[[Target B|Столица]]") &&
            !MarkupAddition.IsOnlyChange(markupSite, "{{A|B=C}}", "{{A=B|C}}"),
            "The technical source catches changes in wikilinks and punctuation while rejecting changes in text and delimiters.");

        TestWikipediaSession();
    }

    private static void TestWikipediaSession()
    {
        var fixture = new WikipediaSessionFixture();
        using var ru = new MediaWikiSite("https://ru.wikipedia.org", fixture);
        using var uk = new MediaWikiSite("https://uk.wikipedia.org", fixture);
        using var external = new MediaWikiSite("https://wikipedia.org.example.invalid/w/api.php", fixture);
        ru.Discover();
        uk.Discover();
        external.Discover();
        Check(!external.ReuseWikipediaSession(ru) && fixture.Issued == 0, "no CentralAuth requests for unrelated hosts");
        Check(uk.ReuseWikipediaSession(ru) && uk.HasReviewRight && fixture.Issued == 1,
            "reuse a Wikipedia account and check the local patrol right");
        uk.Review(91, false, "Review fixture");
        Check(fixture.Issued == 3 && fixture.Used == 3, "separate single-use credentials for permission check, CSRF and patrol POST");

        using var reader = new MediaWikiSite("https://uk.wikipedia.org", fixture);
        reader.Discover();
        fixture.CanReview = false;
        Check(reader.ReuseWikipediaSession(ru) && !reader.HasReviewRight &&
            reader.Query("action=query&list=oldreviewedpages").Descendants("p").Any(),
            "a shared account without patrol rights still reads the pending feed");
        fixture.Available = false;
        Check(!reader.ReuseWikipediaSession(ru), "request a sign-in when the original session expires");
    }

    private sealed class WikipediaSessionFixture : HttpMessageHandler
    {
        public int Issued { get; private set; }
        public int Used { get; private set; }
        public bool CanReview { get; set; } = true;
        public bool Available { get; set; } = true;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Uri uri = request.RequestUri;
            var query = HttpUtility.ParseQueryString(uri.Query);
            var body = request.Method == HttpMethod.Post
                ? HttpUtility.ParseQueryString(await request.Content.ReadAsStringAsync(cancellation)) : query;
            string response;
            if (query["meta"] == "siteinfo")
                response = "<query><general/><namespaces/></query>";
            else if (query["action"] == "centralauthtoken")
            {
                Check(uri.Host == "ru.wikipedia.org" && query["assert"] == "user", "CentralAuth token comes from the signed-in project");
                response = Available ? $"<centralauthtoken centralauthtoken='token-{++Issued}'/>" :
                    "<error code='assertuserfailed' info='Session expired'/>";
            }
            else
            {
                Check(uri.Host == "uk.wikipedia.org" && query["centralauthtoken"] == $"token-{++Used}" && Used == Issued,
                    "fresh CentralAuth token on the target API URL");
                response = body["action"] switch
                {
                    "review" when request.Method == HttpMethod.Post && body["token"] == "CSRF" &&
                        body["revid"] == "91" && body["assert"] == "user" && body["centralauthtoken"] == null &&
                        body["comment"] == "Review fixture (перевірено через [[Вікіпедія:Sweep-Net|Sweep-Net]])" && body["tags"] == null => "<review result='Success'/>",
                    "query" when query["meta"] == "userinfo" && query["assert"] == "user" =>
                        "<query><userinfo><rights>" + (CanReview ? "<r>review</r>" : "<r>read</r>") + "</rights></userinfo></query>",
                    "query" when query["meta"] == "tokens" => "<query><tokens csrftoken='CSRF'/></query>",
                    "query" when query["list"] == "oldreviewedpages" => "<query><oldreviewedpages><p pageid='1'/></oldreviewedpages></query>",
                    _ => throw new InvalidOperationException("Unexpected Wikimedia session fixture action")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") };
        }
    }

    private sealed class EditTagFixture(string rejection) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            string response;
            if (request.Method == HttpMethod.Post)
            {
                var data = HttpUtility.ParseQueryString(await request.Content.ReadAsStringAsync(cancellation));
                Check(data["action"] == "edit" && data["assert"] == "user" && data["baserevid"] == "91" &&
                    data["summary"] == "My summary" && data["text"] == "Example", "unchanged edit on tag retry");
                Check(data["tags"] == (Attempts == 0 ? "sweep-net" : null), "tag goes on the first attempt only");
                response = ++Attempts == 1 ? $"<error code='{rejection}' info='Tag rejected'/>" :
                    "<edit result='Success' newrevid='92'/>";
            }
            else
            {
                var data = HttpUtility.ParseQueryString(request.RequestUri.Query);
                response = data["meta"] == "siteinfo" ? "<query><general/></query>" :
                    "<query><tokens csrftoken='test'/></query>";
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") };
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
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetDefaultFont(new Font("Segoe UI", 10));
        }

        foreach (string language in new[] { "ru", "en", "uk", "de" })
        {
            if (!i18n.LoadLanguage(language) || i18n.GetText("diff_head").Length == 0)
                throw new Exception("Missing locale or diff stylesheet: " + language);
        }
        Require(i18n.GetXml("Thank the editor") == "Für die Bearbeitung danken" &&
            i18n.GetXml("Source code on GitHub") == "Quellcode auf GitHub", "German localization loads translated UI text.");
        i18n.LoadLanguage("en");
        SweepNetFixture.Run();
        TestReleaseVersion();
        TestUnreviewedFeed();
        TestPendingContributions();
        TestWikiProjects();
        TestStabilizedFeed();
        TestFeedOverview();
        var cutoff = DateTimeOffset.Parse("2026-05-10T00:00:00Z");
        var limits = new EditAgeLimits(5, 2);
        Require(limits.Includes("2026-05-05T00:00:00Z", "2026-05-08T00:00:00Z", cutoff) &&
            !limits.Includes("2026-05-04T23:59:59Z", "2026-05-09T00:00:00Z", cutoff) &&
            !limits.Includes("2026-05-06T00:00:00Z", "2026-05-07T23:59:59Z", cutoff) &&
            new EditAgeLimits().Includes(null, null, cutoff), "Age limits are independent, inclusive and optional.");
        TestPendingCounts();
        foreach (var icon in Enum.GetValues<FeedIcon>())
        {
            using var sample = new Bitmap(40, 40);
            using var graphics = Graphics.FromImage(sample);
            DesktopTheme.DrawFeedIcon(graphics, new Rectangle(0, 0, 40, 40), icon, Color.Black);
            var points = (from y in Enumerable.Range(0, 40)
                          from x in Enumerable.Range(0, 40)
                          where sample.GetPixel(x, y).A > 100
                          select new Point(x, y)).ToArray();
            Require(points.Length > 0, $"The {icon} glyph has visible pixels.");
            int dx = points.Min(p => p.X) + points.Max(p => p.X) - 39;
            int dy = points.Min(p => p.Y) + points.Max(p => p.Y) - 39;
            Require(Math.Abs(dx) <= 3 && Math.Abs(dy) <= 3, $"Icon {icon}: offset {dx / 2.0}, {dy / 2.0}");
        }
        TestBatchMarkup();
        TestContributionRankings();
        Console.WriteLine("Fixture passed: account/2FA, saved-session restoration, wiki links, bot login, retry after 429 and badtoken, review, unreview, edit conflict, undo, change tag rejection, revision history, comparison, preview and diff editing.");

        if (args.Contains("--ui") || args.Contains("--layouts"))
        {
            TestDialogLayouts();
            TestDarkDialogs();
            TestAllTabs();
            TestEditorDialog();
        }

        if (args.Contains("--ui"))
        {
            TestReadOnlyWorkspace();
            TestTechnicalFeedProgress();
            TestTechnicalFeedTimeout();
            TestUndoCommentUi();
            TestDiffEditingUi();
        }

        if (args.Contains("--live") || args.Contains("--ui"))
            TestLive(args.Contains("--ui"));

        int rankingArgument = Array.IndexOf(args, "--live-ranking");
        if (rankingArgument >= 0)
            CheckPublicRanking(args[rankingArgument + 1]);
    }

    private static void TestReleaseVersion()
    {
        Require(WikiRelease.CompareToVersion(WikiRelease.ReadVersion("{{Программа\r\n| последняя версия = 3.2\r\n}}"), "3.2.0") == 0 &&
            WikiRelease.CompareToVersion(WikiRelease.ReadVersion("{{Карточка программы\n| latest_release_version = 3.2.0\n}}"), "3.2.0") == 0,
            "Both infobox fields accept the current release and equivalent trailing zeros.");
        Require(WikiRelease.CompareToVersion(WikiRelease.ReadVersion("| последняя версия = 3.10"), "3.2.0") > 0 &&
            WikiRelease.CompareToVersion(WikiRelease.ReadVersion("| последняя версия = 3.1.1"), "3.2.0") < 0 &&
            WikiRelease.ReadVersion("Sweep-Net 9.0\n| дата последней версии = 2026") == null,
            "The published release compares numerically and historical text is ignored.");
        Require(WikiRelease.CompareToVersion(new System.Version(3, 2, 1), "3.2.1-2") > 0 &&
            WikiRelease.CompareToVersion(new System.Version(3, 2), "3.2.1-2") < 0 &&
            WikiRelease.CompareToVersion(new System.Version(3, 2, 1), "3.2.1") == 0,
            "The stable release supersedes builds with the same target version, while the previous release is older.");
        const string ru = "проверено через [[Википедия:Sweep-Net|Sweep-Net]]";
        Require(MediaWikiSite.ReviewComment("ru.wikipedia.org", null) == ru &&
            MediaWikiSite.ReviewComment("ru.wikipedia.org", "Проверено (проверено через Sweep-Net)") == $"Проверено ({ru})" &&
            MediaWikiSite.ReviewComment("ru.wikipedia.org", $"Проверено ({ru})") == $"Проверено ({ru})" &&
            MediaWikiSite.ReviewComment("uk.wikipedia.org", null).Contains("[[Вікіпедія:Sweep-Net|Sweep-Net]]") &&
            MediaWikiSite.ReviewComment("en.wikipedia.org", null).Contains("[[:ru:Википедия:Sweep-Net|Sweep-Net]]"),
            "Patrol comments link to the localized application page exactly once.");
    }

    private static void TestLive(bool verifyUi)
    {
        Console.WriteLine($"Published version on Wikipedia: {WikiRelease.Latest()}.");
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

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var unreviewed = new UnreviewedFeed("0|6|10|14", "all", null);
        var (firstBatch, _) = unreviewed.Read(site, 35, CancellationToken.None);
        var (secondBatch, _) = unreviewed.Read(site, 35, CancellationToken.None);
        Require(firstBatch.Length == 35 && secondBatch.Length > 0 &&
            firstBatch.Concat(secondBatch).Select(item => (long)item.Attribute("pageid")).Distinct().Count() ==
                firstBatch.Length + secondBatch.Length, "The full alphabetic feed continues across namespaces without duplicate pages");
        Console.WriteLine($"Unreviewed pages across four namespaces: {firstBatch.Length + secondBatch.Length} in {watch.Elapsed.TotalSeconds:F1} s.");
        var (redirectBatch, _) = new UnreviewedFeed("0|6|10|14", "redirects", null).Read(site, 15, CancellationToken.None);
        var redirectInfo = site.Query("action=query&prop=info&pageids=" +
            string.Join("|", redirectBatch.Select(item => (long)item.Attribute("pageid")))).Descendants("page").ToArray();
        Require(redirectBatch.Length > 0 && redirectInfo.Length == redirectBatch.Length &&
            redirectInfo.All(page => page.Attribute("redirect") != null), "Redirect-only feed returns only redirects");

        CheckReportedTechnicalEdits(site);
        Require(site.Query("action=query&list=oldreviewedpages&ornamespace=0&orlimit=2&orcategory=" +
            MediaWikiSite.Encode("Страницы_значений_по_алфавиту"))
            .Descendants("oldreviewedpages").Single().Elements("p").Any(), "The Russian disambiguation category supplies pending pages");
        var stabilization = new StabilizedFeed("0", "all", 0).Read(site, 10, CancellationToken.None);
        Require(stabilization.Items.Length > 0 && stabilization.Items.All(item =>
            (long)item.Attribute("revid") != (long)item.Attribute("stable_revid")),
            "The public stabilization list supplies pages with pending revisions and active stabilization.");

        var page = new SweepNetPage(site, "C-Block");
        if (!page.LoadRevision(-1) || page.stable == null || page.curr == null)
            throw new Exception("Live history is missing stable and current revisions");
        string diff = site.Compare(60744350, 155526189);
        if (DiffEditor.SplitIntoPieces(ref diff).Count == 0 || site.GetText(60744350).Length == 0 ||
            site.Render(60744350).Length == 0)
            throw new Exception("Live diff or preview returned no data");
        CheckReportedEditComment(site);
        CheckReportedUndoComment(site);
        CheckReportedUnreviewedPage(site);
        var articles = new[] { new Element { title = "C-Block" }, new Element { title = "Уго_24" } };
        var core = new CoreOperations { mysite = site };
        core.LoadFeedEditDetails(articles, CancellationToken.None);
        PendingCountLoader.Load(site, articles, CancellationToken.None);
        Require(articles.All(article => article.PendingCount.HasValue), "Pending counts load independently of diffs.");
        Require(articles.All(article => new FeedState(article).LastEdit != null && article.LatestEditSizeChange != null),
            "Load the time and byte difference of the latest edit for each queued page");
        var now = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
        Require(FeedRow.FormatLastEdit(now.AddSeconds(-59), now) == "(" + "<1 min".T() + ")" &&
            FeedRow.FormatLastEdit(now.AddMinutes(-15), now) == "(" + string.Format("{0} min".T(), 15) + ")" &&
            FeedRow.FormatLastEdit(now.AddHours(-1), now) == "(" + string.Format("{0} h".T(), 1) + ")" &&
            FeedRow.FormatLastEdit(now.AddDays(-2), now) == "(" + string.Format("{0} d".T(), 2) + ")",
            "Show elapsed time in minutes, hours or days");
        Console.WriteLine("Live read-only passed: four API feeds with continuation, history, reviewed and unreviewed diffs, reported edit comment, text and preview.");

        if (verifyUi)
            TestUi(site);
    }

    private static void TestPendingContributions()
    {
        using var site = new MediaWikiSite("https://test.invalid/w/api.php", new ContributionPagesFixture());
        site.Discover();
        XElement Edit(int page, int revision) => new("item", new XAttribute("pageid", page), new XAttribute("revid", revision));
        XElement[] edits = [Edit(1, 10), Edit(2, 20), Edit(3, 30), Edit(4, 41), Edit(4, 42), Edit(5, 50)];
        long[] Read(bool fresh, bool pending) => CoreOperations.PendingContributions(site, edits, fresh, pending, CancellationToken.None)
            .Select(p => (long)p.Attribute("revid")).ToArray();
        Require(Read(true, true).SequenceEqual([31L, 43L]) && Read(true, false).SequenceEqual([31L]) &&
            Read(false, true).SequenceEqual([43L]), "Exclude reviewed contributions, unrelated pending edits and missing pages before queueing.");
    }

    private sealed class ContributionPagesFixture : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
            if (query["meta"] != "siteinfo")
                Require(query["prop"] == "info|flagged" && query["pageids"] == "1|2|3|4|5", "Batch unique page IDs without fetching content.");
            string data = query["meta"] == "siteinfo" ? "<general/>" :
                "<pages><page pageid='1' lastrevid='10'><flagged stable_revid='10'/></page>" +
                "<page pageid='2' lastrevid='22'><flagged stable_revid='21'/></page>" +
                "<page pageid='3' lastrevid='31'/><page pageid='4' lastrevid='43'><flagged stable_revid='40'/></page>" +
                "<page pageid='5' missing=''/></pages>";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("<api><query>" + data + "</query></api>") });
        }
    }

    private static void TestUnreviewedFeed()
    {
        using var site = new MediaWikiSite("https://test.invalid/wiki/w/api.php", new UnreviewedFixture());
        site.Discover();
        var feed = new UnreviewedFeed("0|10", "redirects", "A name");
        var first = feed.Read(site, 2, CancellationToken.None);
        var second = feed.Read(site, 2, CancellationToken.None);
        var last = feed.Read(site, 2, CancellationToken.None);
        Require(!first.Finished && !second.Finished && last.Finished &&
            first.Items.Concat(second.Items).Concat(last.Items).Select(row => (string)row.Attribute("title"))
                .SequenceEqual(["A name", "Template:B", "C", "Template:D", "E"]), "Independent namespace cursors merge alphabetically");
        var original = new WikiRevision { revid = 21, user = "Creator", timestamp = "2026-12-01T10:00:00Z", comm = "" };
        var current = new WikiRevision { revid = 22, user = "Editor", timestamp = "2026-12-01T11:00:00Z", comm = "" };
        var page = new SweepNetPage(site, "A name") { list = [original, current], curr = current };
        var element = new Element { page = page, UnreviewedOnly = true };
        var wholePage = DiffBase._GetDiff(new CoreOperations { mysite = site }, element);
        Require(wholePage?.data.Contains("Complete current text") == true &&
            !wholePage.data.Contains("data-sweep-comparison") && page.ComparisonBase == original,
            "Never-reviewed pages show the whole current wikitext even when they have several revisions.");
    }

    private sealed class UnreviewedFixture : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
            string response;
            if (query["meta"] == "siteinfo")
                response = "<query><general/></query>";
            else if (query["revids"] == "22")
                response = "<query><pages><page title='A name'><revisions><rev revid='22'><slots><slot role='main'>" +
                    "Complete current text</slot></slots></rev></revisions></page></pages></query>";
            else
            {
                Require(query["generator"] == "unreviewedpages" && query["prop"] == "info|flagged" &&
                    query["gurfilterredir"] == "redirects" && query["gurlimit"] == "2",
                    "Namespace queries retain the redirects filter and page limit");
                response = (query["gurnamespace"], query.GetValues("gurstart")?.SingleOrDefault()) switch
                {
                    ("0", "A_name") => "<continue gurstart='E' continue='-||'/><query><pages>" +
                        "<page ns='0' title='C' lastrevid='3'/><page ns='0' title='A name' lastrevid='1'/>" +
                        "<page ns='0' title='Already reviewed' lastrevid='9'><flagged stable_revid='8'/></page></pages></query>",
                    ("10", "A_name") => "<query><pages><page ns='10' title='Template:B' lastrevid='2'/>" +
                        "<page ns='10' title='Template:D' lastrevid='4'/></pages></query>",
                    ("0", "E") => "<query><pages><page ns='0' title='E' lastrevid='5'/></pages></query>",
                    _ => throw new Exception("Unexpected unreviewed namespace or continuation")
                };
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") });
        }
    }

    private static void TestStabilizedFeed()
    {
        using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", new StabilizedFixture());
        site.Discover();
        var feed = new StabilizedFeed("0", "nonredirects", 0);
        var first = feed.Read(site, 2, CancellationToken.None);
        var second = feed.Read(site, 4, CancellationToken.None);
        Require(!first.Finished && (string)first.Items.Single().Attribute("title") == "Pending" &&
            (long)first.Items.Single().Attribute("stable_revid") == 91 && second.Finished &&
            (string)second.Items.Single().Attribute("title") == "Oldest",
            "The stabilization source preserves report order, skips duplicate, expired, removed, and already reviewed entries.");
        var sorted = new StabilizedFeed("0", "nonredirects", 0, direction: "newer");
        var oldest = sorted.Read(site, 1, CancellationToken.None);
        var newest = sorted.Read(site, 1, CancellationToken.None);
        Require(!oldest.Finished && newest.Finished &&
            (string)oldest.Items.Single().Attribute("title") == "Oldest" &&
            (string)newest.Items.Single().Attribute("title") == "Pending",
            "The stabilization source orders pending changes before returning the first batch.");

        using var ukrainian = new MediaWikiSite("https://uk.wikipedia.org/w/api.php", new StabilizedFixture());
        ukrainian.Discover();
        var ukFeed = new StabilizedFeed("0", "nonredirects", 0);
        var ukFirst = ukFeed.Read(ukrainian, 3, CancellationToken.None);
        var ukLast = ukFeed.Read(ukrainian, 3, CancellationToken.None);
        Require(!ukFirst.Finished && ukLast.Finished &&
            ukFirst.Items.Concat(ukLast.Items).Select(row => (string)row.Attribute("title")).SequenceEqual(["Pending", "Oldest"]) &&
            ukrainian.DisambiguationCategory == "Усі сторінки неоднозначності" &&
            new Uri(ukrainian.PatrolLogUrl).Host == "uk.wikipedia.org",
            "Ukrainian Wikipedia uses its configured pages, its own disambiguation category, and its own patrol log.");
    }

    private sealed class StabilizedFixture : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var q = HttpUtility.ParseQueryString(request.RequestUri.Query);
            string response = q switch
            {
                _ when q["meta"] == "siteinfo" => "<query><general/></query>",
                _ when q["generator"] == "configuredpages" && q["gcpnamespace"] == "0" && q["gcpstart"] == null =>
                    "<continue gcpstart='3'/><query><pages>" + Page("Pending") + Page("Expired") + Page("Reviewed") + "</pages></query>",
                _ when q["generator"] == "configuredpages" && q["gcpstart"] == "3" =>
                    "<query><pages>" + Page("Oldest") + Page("Not protected") + "</pages></query>",
                _ when q["titles"] == StabilizedFeed.Source =>
                    "<query><pages><page><revisions><rev><slots><slot role='main'>" +
                    "{|\n|-\n| [[Pending|Label]] || 4\n|-\n| [[Expired]] || 6\n|-\n| [[Pending]] || 4\n|-\n" +
                    "| [[Not protected]] || 2\n|-\n| [[Reviewed]] || 1\n|-\n| [[Oldest]] || 5\n|}\n[[Ignore]]" +
                    "</slot></slots></rev></revisions></page></pages></query>",
                _ when q["titles"] != null => "<query><pages>" +
                    string.Concat(q["titles"].Split('|').Select(Page)) + "</pages></query>",
                _ => throw new InvalidOperationException("Unexpected stabilization request.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") });
        }

        private static string Page(string title)
        {
            var (revision, date, expiry) = title switch
            {
                "Pending" => (101, "2026-02-01T00:00:00Z", "infinity"),
                "Oldest" => (102, "2025-02-01T00:00:00Z", "infinity"),
                "Expired" => (103, "2023-02-01T00:00:00Z", "2000-01-01T00:00:00Z"),
                "Not protected" => (105, "2023-02-01T00:00:00Z", ""),
                "Reviewed" => (91, "", "infinity"),
                _ => throw new InvalidOperationException("Unexpected stabilization title.")
            };
            return $"<page ns='0' title='{title}' lastrevid='{revision}'><flagged stable_revid='91'" +
                $" protection_expiry='{expiry}' pending_since='{date}'/></page>";
        }
    }

    private static void TestWikiProjects()
    {
        using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", new WikiProjectFixture());
        site.Discover();
        Require(WikiProjectFeed.LoadNames(site, CancellationToken.None).SequenceEqual(["Пример"]),
            "The project selector lists banner templates with a matching article category.");
        var feed = new WikiProjectFeed("Пример", "0|6|10|14", "all", 0, includeOtherNamespaces: true);
        var progress = new List<int>();
        var first = feed.Read(site, 30, CancellationToken.None, progress.Add);
        var second = feed.Read(site, 30, CancellationToken.None);
        Require(progress.SequenceEqual([7]) && feed.Examined == 8 && feed.Total == 8,
            "WikiProject search counts scanned category members across continuations.");
        Require(!first.Finished && second.Finished && second.Items.Length == 0 &&
            first.Items.Select(page => (string)page.Attribute("title"))
                .SequenceEqual(["Статья", "Файл:Изображение.jpg", "Шаблон:Пример", "Категория:Пример", "Портал:Пример"]),
            "The project source follows talk pages to their eligible subjects, omits missing and reviewed pages and deduplicates continuations.");

        var filtered = new WikiProjectFeed("Пример", "6|14", "redirects", 10).Read(site, 30, CancellationToken.None);
        Require(filtered.Items.Select(page => (string)page.Attribute("title")).SequenceEqual(["Файл:Изображение.jpg"]) &&
            (int)filtered.Items[0].Attribute("diff_size") == 5,
            "Project settings still filter subject namespaces, redirect status, and change size.");
        var nearest = new WikiProjectFeed("Пример", "0|6|10|14", "all", 0, direction: "older")
            .Read(site, 50, CancellationToken.None);
        var earliest = new WikiProjectFeed("Пример", "0|6|10|14", "all", 0, direction: "newer")
            .Read(site, 50, CancellationToken.None);
        Require(!nearest.Finished && !earliest.Finished && (long)nearest.Items.First().Attribute("pageid") == 4 &&
            (long)earliest.Items.First().Attribute("pageid") == 1,
            "The WikiProject source orders the available pages immediately, without waiting for category continuation.");

        var buffered = new WikiProjectFeed("Пример", "0|6|10|14", "all", 0, direction: "older");
        var firstSlot = buffered.FillQueue(site, 1, CancellationToken.None, null);
        int examined = buffered.Examined;
        var nextSlot = buffered.FillQueue(site, 1, CancellationToken.None, null);
        Require(firstSlot.Items.Length == 1 && nextSlot.Items.Length == 1 && buffered.Examined == examined &&
            (long)firstSlot.Items[0].Attribute("pageid") != (long)nextSlot.Items[0].Attribute("pageid"),
            "A freed project slot uses a distinct buffered match without scanning another batch.");

        var bulkFixture = new BulkWikiProjectFixture();
        using var bulkSite = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", bulkFixture);
        bulkSite.Discover();
        var bulk = new WikiProjectFeed("Пример", "0", "all", 0, direction: "older");
        var results = new List<long>();
        var firstBulk = bulk.Read(bulkSite, WikiProjectFeed.SubjectBatchSize, CancellationToken.None);
        Require(!firstBulk.Finished && bulk.Examined == 50 && bulkFixture.CategoryCalls == 1 && bulkFixture.SubjectCalls == 1 &&
            (long)firstBulk.Items.Single().Attribute("pageid") == 1,
            "The first match arrives after one category request for 500 members and one subject request for 50.");
        results.AddRange(firstBulk.Items.Select(page => (long)page.Attribute("pageid")));
        try
        {
            bulk.Read(bulkSite, WikiProjectFeed.SubjectBatchSize, CancellationToken.None);
            throw new Exception("Expected the simulated subject request failure.");
        }
        catch (InvalidOperationException error) when (error.Message == "Simulated subject failure") { }
        Require(bulk.Examined == 50 && bulkFixture.CategoryCalls == 1, "A failed subject batch keeps its position for retry.");
        bool complete;
        do
        {
            var batch = bulk.Read(bulkSite, WikiProjectFeed.SubjectBatchSize, CancellationToken.None);
            results.AddRange(batch.Items.Select(page => (long)page.Attribute("pageid")));
            complete = batch.Finished;
        } while (!complete);
        Require(bulkFixture.CategoryCalls == 2 && bulkFixture.SubjectCalls == 12 && bulk.Examined == 502 && bulk.Total == 502 &&
            results.SequenceEqual(Enumerable.Range(0, 11).Select(i => 1L + 50 * i)),
            "All subject chunks and category continuations are retained, including retry, and duplicate subjects are omitted.");
    }

    private sealed class BulkWikiProjectFixture : HttpMessageHandler
    {
        internal int CategoryCalls, SubjectCalls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var q = HttpUtility.ParseQueryString(request.RequestUri.Query);
            string response;
            if (q["meta"] == "siteinfo")
                response = "<query><general/></query>";
            else if (q["generator"] == "categorymembers")
            {
                Require(q["gcmlimit"] == "500" && q["maxlag"] == "5", "Category requests use the regular API limit and maxlag.");
                CategoryCalls++;
                response = q["gcmcontinue"] == null
                    ? "<continue gcmcontinue='next'/><query><pages>" + string.Concat(Enumerable.Range(1, 500)
                        .Select(i => $"<page index='{i}' pageid='{1000 + i}' ns='1' subjectid='{i}'/>")) + "</pages></query>"
                    : "<query><pages><page index='1' pageid='2001' ns='1' subjectid='1'/><page index='2' pageid='2002' ns='1' subjectid='501'/></pages></query>";
            }
            else if (q["prop"] == "info|flagged")
            {
                int[] ids = q["pageids"].Split('|').Select(int.Parse).ToArray();
                Require(ids.Length <= 50 && q["maxlag"] == "5", "Subject lookups respect the regular API limit and maxlag.");
                if (++SubjectCalls == 2)
                    throw new InvalidOperationException("Simulated subject failure");
                response = "<query><pages>" + string.Concat(ids.Select(id =>
                    $"<page pageid='{id}' ns='0' title='Article {id}' lastrevid='{id + 1000}' length='100'>" +
                    (id % 50 == 1 ? $"<flagged stable_revid='{id + 500}' pending_since='2026-01-01T00:00:00Z'/>" : "") +
                    "</page>")) + "</pages></query>";
            }
            else throw new InvalidOperationException("Unexpected bulk WikiProject query.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") });
        }
    }

    private sealed class WikiProjectFixture : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var q = HttpUtility.ParseQueryString(request.RequestUri.Query);
            string response = q switch
            {
                _ when q["meta"] == "siteinfo" => "<query><general/></query>",
                _ when q["list"] == "categorymembers" && q["cmtitle"] == "Категория:Шаблоны проектов:Баннеры" =>
                    "<query><categorymembers><cm title='Шаблон:Статья проекта Пример'/>" +
                    "<cm title='Шаблон:Статья проекта Без категории'/><cm title='Шаблон:Статья проекта'/></categorymembers></query>",
                _ when q["list"] == "allcategories" && q["acprefix"] == "Статьи проекта " =>
                    "<query><allcategories><c>Статьи проекта Пример</c><c>Статьи проекта Без баннера</c></allcategories></query>",
                _ when q["generator"] == "categorymembers" && q["gcmcontinue"] != null =>
                    "<query><pages><page pageid='99' ns='1' subjectid='1'/></pages></query>",
                _ when q["generator"] == "categorymembers" && q["gcmtitle"] == "Категория:Статьи проекта Пример" &&
                    q["inprop"] == "subjectid" => "<continue gcmcontinue='next'/><query><pages>" +
                    "<page index='1' pageid='11' ns='1' subjectid='1'/><page index='2' pageid='12' ns='7' subjectid='2'/>" +
                    "<page index='3' pageid='13' ns='11' subjectid='3'/><page index='4' pageid='14' ns='15' subjectid='4'/>" +
                    "<page index='5' pageid='15' ns='101' subjectid='5'/><page index='6' pageid='16' ns='1' subjectid='6'/>" +
                    "<page index='7' pageid='17' ns='1'/></pages></query>",
                _ when q["prop"] == "info|flagged" && q["pageids"] == "1|2|3|4|5|6" => "<query><pages>" +
                    Page(1, 0, "Статья") + Page(2, 6, "Файл:Изображение.jpg", "redirect=''") +
                    Page(3, 10, "Шаблон:Пример") + Page(4, 14, "Категория:Пример") + Page(5, 100, "Портал:Пример") +
                    "<page pageid='6' ns='0' title='Без проверенной версии' lastrevid='7'/></pages></query>",
                _ when q["revids"] == "102" => "<query><pages><page><revisions><rev revid='102' size='95'/></revisions></page></pages></query>",
                _ => throw new InvalidOperationException("Unexpected WikiProject query.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") });
        }

        private static string Page(int id, int ns, string title, string attributes = "") =>
            $"<page pageid='{id}' ns='{ns}' title='{title}' lastrevid='{id + 200}' length='100' {attributes}>" +
            $"<flagged stable_revid='{id + 100}' pending_since='2026-01-0{id}T00:00:00Z'/></page>";
    }

    private static void TestBatchMarkup()
    {
        Require(StreamConfig.TechnicalEditFilter == TechnicalEditOptions.Default,
            "Saved setups without the new settings use all criteria and the one-character limit.");
        StreamConfig.TechnicalEditFilter = new(TechnicalChange.Category, 7, 3, 2, 3, 5);
        Require(StreamConfig.TechnicalEditFilter == new TechnicalEditOptions(TechnicalChange.Category, 7, 3, 2, 3, 5),
            "The criteria mask, character limit and revision count round-trip together.");
        StreamConfig.TechnicalEditFilter = TechnicalEditOptions.Default;
        var fixture = new BatchMarkupFixture();
        using var site = new MediaWikiSite("https://test.invalid/w/api.php", fixture);
        site.Discover();
        var candidates = new[] { Candidate(1, 10, 11), Candidate(2, 20, 21), Candidate(3, 30, 35), Candidate(4, 40, 41) };
        var matches = MarkupAddition.FindPendingChanges(site, candidates, CancellationToken.None);
        Require(matches.SequenceEqual([candidates[0], candidates[3]]) &&
            fixture.ApiCalls == 2, "The default filter batches single changes and discards pages with longer histories.");
        var consecutive = TechnicalEditOptions.Default with { MaxEdits = 2 };
        Require(MarkupAddition.MatchesPendingEdits(site, Candidate(3, 30, 32), CancellationToken.None, consecutive),
            "Two technical edits qualify even when the API puts them on different pages.");
        Require(MarkupAddition.FindPendingChanges(site, candidates, CancellationToken.None, consecutive)
            .SequenceEqual([candidates[0], candidates[3]]), "The technical edit limit includes shorter matches and excludes longer histories.");
        Require(!MarkupAddition.MatchesPendingEdits(site, Candidate(3, 30, 33), CancellationToken.None, consecutive with { MaxEdits = 3 }),
            "A substantive edit after two technical changes disqualifies the page.");

        StreamConfig.LoadDefault();
        var changed = new Element
        {
            TechnicalMatch = (30, 32),
            page = new SweepNetPage(site, "Fixture") { ns = "0", flagged_rev = 30, maxid = 33 }
        };
        changed.Check();
        Require(changed.delete_me && changed.skip_me, "If a new edit arrives after filtering, the diff must not open unchecked.");
        TestPendingRevisionRange(site);

        static XElement Candidate(int page, int stable, int latest) =>
            new("p", new XAttribute("pageid", page), new XAttribute("stable_revid", stable), new XAttribute("revid", latest));
    }

    private static void CheckReportedTechnicalEdits(MediaWikiSite site)
    {
        var onceCaldas = new XElement("p", new XAttribute("stable_revid", 155307551), new XAttribute("revid", 156809653));
        var rules = new TechnicalEditOptions(TechnicalChange.All, 2, 1, 2, 5, 5);
        Require(MarkupAddition.FindPendingChanges(site, [onceCaldas], CancellationToken.None, rules).Length == 0,
            "Once Caldas contains multiple pending revisions and exceeds the one-edit limit.");
        string original = site.GetText(155307551);
        string intermediate = site.GetText(156809632);
        string latest = site.GetText(156809653);
        Require(!MarkupAddition.IsOnlyChange(site, original, intermediate, rules) &&
            !MarkupAddition.IsOnlyChange(site, intermediate, latest, rules) &&
            !MarkupAddition.IsOnlyChange(site, original, latest, rules),
            "Once Caldas contains prose in both edits, even when the revision count is ignored.");
        var cases = new[] { (Page: 1169670, Stable: 64973321L, First: 65052955L, Current: 156306308L),
            (Page: 5129503, Stable: 65149515L, First: 65328969L, Current: 154212843L) };
        foreach (var item in cases)
        {
            XElement Candidate(long current) => new("p", new XAttribute("pageid", item.Page),
                new XAttribute("stable_revid", item.Stable), new XAttribute("revid", current));
            Require(MarkupAddition.MatchesPendingEdits(site, Candidate(item.First), CancellationToken.None),
                "The first edit in the reported example is technical.");
            Require(MarkupAddition.FindPendingChanges(site, [Candidate(item.Current)], CancellationToken.None).Length == 0 &&
                !MarkupAddition.MatchesPendingEdits(site, Candidate(item.Current), CancellationToken.None,
                    TechnicalEditOptions.Default with { MaxEdits = 50 }),
                "The reported combined diff contains substantive changes and must be excluded.");
        }
        Console.WriteLine("Technical filter passed on public revisions of Онсе Кальдас, Черкесогаи and Samsung Gear Live.");
    }

    private static void TestPendingRevisionRange(MediaWikiSite site)
    {
        StreamConfig.LoadDefault();
        StreamConfig.PendingRevisions = new(2, 4);
        try
        {
            var now = DateTimeOffset.UtcNow;
            foreach (int count in new[] { 1, 2, 19, 167 })
            {
                var item = new Element { Pending = new PendingDetails(count, null) };
                item.ApplyFeedFilters(new(1, 1), default, now);
                Require(item.delete_me == (count != 1) && item.skip_me == item.delete_me,
                    $"Filter {count} pending revisions before loading the diff.");
            }
            var candidate = new Element();
            candidate.ApplyFeedFilters(new(1, 1), new(1, 1), now);
            Require(!candidate.delete_me, "Wait for missing feed metadata.");
            candidate.PendingTail = new PendingTail(1, 3);
            candidate.ApplyFeedFilters(new(1, 1), default, now);
            Require(candidate.delete_me, "Reject a long pending history without counting it in full.");
            var old = new Element { PendingSince = now.AddDays(-3).ToString("O") };
            old.ApplyFeedFilters(default, new(1, 0), now);
            Require(old.delete_me, "Filter the known first pending date independently.");
            foreach (int pending in new[] { 1, 2, 4, 5 })
            {
                var article = new Element
                {
                    page = new SweepNetPage(site, "Fixture") { ns = "0", flagged_rev = 1, maxid = 10, unflagged_count = pending }
                };
                article.Check();
                Require(article.delete_me == (pending is < 2 or > 4),
                    $"The inclusive pending revision range filters {pending} versions.");
            }
            Require(new PendingRevisionRange(2, 0).Includes(1000) && new PendingRevisionRange(0, 0).Includes(1),
                "Zero in either field leaves that end of the pending revision range open.");
        }
        finally { StreamConfig.PendingRevisions = default; }
    }

    private sealed class BatchMarkupFixture(bool timeOutOnFirstHistory = false) : HttpMessageHandler
    {
        public int ApiCalls;
        public int FeedCalls;
        public string Order;
        private int historyCalls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var q = HttpUtility.ParseQueryString(request.RequestUri.Query);
            if (q["meta"] != "siteinfo")
                Interlocked.Increment(ref ApiCalls);
            if (q["pageids"] == "3" && timeOutOnFirstHistory && Interlocked.Increment(ref historyCalls) == 1)
                throw new TaskCanceledException("Synthetic request timeout.", new TimeoutException());
            if (q["list"] == "oldreviewedpages")
            {
                Interlocked.Increment(ref FeedCalls);
                Order = q["ordir"];
            }
            string response = q switch
            {
                _ when q["meta"] == "siteinfo" =>
                    "<query><general/><namespaces><ns id='6'>File</ns></namespaces></query>",
                _ when q["list"] == "oldreviewedpages" => "<query><oldreviewedpages>" +
                    "<p title='Fixture 1' ns='0' pageid='1' revid='11' stable_revid='10'/>" +
                    "<p title='Fixture 2' ns='0' pageid='2' revid='21' stable_revid='20'/>" +
                    "<p title='Fixture 3' ns='0' pageid='3' revid='35' stable_revid='30'/>" +
                    "<p title='Fixture 4' ns='0' pageid='4' revid='41' stable_revid='40'/>" +
                    "</oldreviewedpages></query>",
                _ when q["revids"] == "11|21|35|41" && q["rvprop"] == "ids" =>
                    Revisions("<rev revid='11' parentid='10'/><rev revid='21' parentid='20'/><rev revid='35' parentid='34'/><rev revid='41' parentid='40'/>"),
                _ when q["revids"] == "10|11|20|21|40|41" => Revisions(
                    Revision(10, 9, "Lead") + Revision(11, 10, "Lead {{example}}") +
                    Revision(20, 19, "Lead") + Revision(21, 20, "Changed") +
                    Revision(40, 39, "Lead") + Revision(41, 40, "Lead\n[[File:Example.jpg]]")),
                _ when q["pageids"] == "3" && q["rvcontinue"] == "next" =>
                    Revisions(Revision(32, 31, "Lead! {{example}}") + Revision(33, 32, "Substantive new text")),
                _ when q["pageids"] == "3" && q["rvstartid"] == "30" && q["rvlimit"] != "2" =>
                    "<continue rvcontinue='next'/>" + Revisions(Revision(30, 29, "Lead") + Revision(31, 30, "Lead {{example}}")),
                _ when q["pageids"] == "3" && q["rvstartid"] == "30" =>
                    Revisions(Revision(30, 29, "Lead") + Revision(31, 30, "Lead {{example}}")),
                _ => throw new InvalidOperationException("Unexpected markup-filter query.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") });
        }

        private static string Revisions(string rows) => "<query><pages><page><revisions>" + rows + "</revisions></page></pages></query>";
        private static string Revision(int id, int parent, string text) =>
            $"<rev revid='{id}' parentid='{parent}'><slots><slot role='main' contentmodel='wikitext'>{text}</slot></slots></rev>";
    }

    private static void TestContributionRankings()
    {
        using var site = new MediaWikiSite("https://test.invalid/w/api.php", new RankingsFixture());
        site.Discover();
        foreach (string input in new[] { " Example_Name ", "User:Example_Name", "u:Example_Name", "Участник: Example_Name",
            "Участница:Example_Name", "Користувачка:Example_Name" })
            Require(ContributionRankings.NormalizeUser(input, site) == "Example Name", "Normalise supported username prefixes.");
        foreach (int days in new[] { 1, 7, 30 })
            Require(ContributionRankings.ActiveEditors(site, days, null, CancellationToken.None)
                .SequenceEqual([new ContributorCount("Active", 2), new ContributorCount("Second", 1)]),
                "Active-editor rankings follow continuation and exclude autopatrollers and temporary accounts.");
        Require(site.CheckSession() && site.AccountName == "Reviewer", "Use the wiki's canonical account name.");
        var now = new DateTimeOffset(2026, 12, 8, 11, 0, 0, TimeSpan.Zero);
        var history = new ContributionRankings.ReviewHistory(site.AccountName, now);
        var full = history.ReadMore(site, null, CancellationToken.None);
        Require(!full.Limited && full.EntriesRead == 5 && full.Editors.SequenceEqual([new ContributorCount("Active", 2)]),
            "The personal ranking counts current manual patrol marks by other authors, including first reviews.");
        var extended = history.ReadMore(site, null, CancellationToken.None);
        Require(!extended.Limited && extended.Days == 180 && extended.EntriesRead == 7 &&
            extended.Editors.SequenceEqual([new ContributorCount("Active", 3)]),
            "The preceding 90 days add to the existing counts without counting the same revision twice.");
        var limitedHistory = new ContributionRankings.ReviewHistory(site.AccountName, now);
        var limited = limitedHistory.ReadMore(site, null, CancellationToken.None, maxEntries: 3);
        Require(limited.Limited && limited.EntriesRead == 3 && limited.Editors.SequenceEqual(full.Editors),
            "The personal ranking stops at its log-entry budget and returns the finished results.");
        var resumed = limitedHistory.ReadMore(site, null, CancellationToken.None);
        Require(!resumed.Limited && resumed.EntriesRead == full.EntriesRead && resumed.Days == 90 &&
            resumed.Editors.SequenceEqual(full.Editors), "Resuming a limited request starts at the unread log entry.");

        var stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var slowSite = new MediaWikiSite("https://test.invalid/w/api.php", new RankingsFixture(stalledLog: stalled.Task));
        slowSite.Discover();
        var timedOut = new ContributionRankings.ReviewHistory("Reviewer", now).ReadMore(slowSite, null, CancellationToken.None,
            timeLimit: TimeSpan.FromMilliseconds(50));
        Require(timedOut.Limited && timedOut.EntriesRead == 0 && timedOut.Editors.Length == 0,
            "The personal ranking time limit cancels an outstanding request.");
    }

    private static void CheckPublicRanking(string reviewer)
    {
        using var site = new MediaWikiSite("https://ru.wikipedia.org");
        site.Discover();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var history = new ContributionRankings.ReviewHistory(reviewer, DateTimeOffset.UtcNow);
        var ranking = history.ReadMore(site, null, CancellationToken.None);
        Console.WriteLine($"Public ranking {reviewer}: {ranking.EntriesRead:N0} entries, {ranking.Editors.Length} authors, " +
            $"limited={ranking.Limited}, {watch.Elapsed.TotalSeconds:F1} s.");
        Require(ranking.EntriesRead > 0 && ranking.Editors.Length > 0 &&
            ranking.EntriesRead <= ContributionRankings.PersonalEntries &&
            watch.Elapsed <= ContributionRankings.PersonalTimeLimit + TimeSpan.FromSeconds(3),
            "The ranking produces results within the same entry and time budgets as the dialog.");
        watch.Restart();
        var more = history.ReadMore(site, null, CancellationToken.None);
        Console.WriteLine($"Public ranking {reviewer} continued: {more.EntriesRead:N0} entries, {more.Days} days requested, " +
            $"limited={more.Limited}, {watch.Elapsed.TotalSeconds:F1} s.");
        Require(more.EntriesRead > ranking.EntriesRead &&
            more.EntriesRead - ranking.EntriesRead <= ContributionRankings.PersonalEntries &&
            more.Days == (ranking.Limited ? ranking.Days : ranking.Days + ContributionRankings.PersonalDays),
            "A second public read continues from the cursor or appends the preceding period.");
    }

    private sealed class RankingsFixture(Task continuation = null, int extraEditors = 0, Task stalledLog = null) : HttpMessageHandler
    {
        private readonly int[] extraIds = Enumerable.Range(100, extraEditors).ToArray();
        private DateTimeOffset? rankingStart;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var q = HttpUtility.ParseQueryString(request.RequestUri.Query);
            if (continuation != null && q["rccontinue"] != null)
                await continuation.WaitAsync(cancellation);
            if (stalledLog != null && q["list"] == "logevents")
                await stalledLog.WaitAsync(cancellation);
            string response = q["list"] switch
            {
                "allusers" => "<query><allusers><u userid='1'/></allusers></query>",
                "recentchanges" when q["rccontinue"] == null => "<continue rccontinue='next'/><query><recentchanges>" +
                    "<rc user='Auto' userid='1'/><rc user='Active' userid='2'/><rc user='~2026-1' userid='5' timestamp='" +
                    DateTimeOffset.Parse(q["rcstart"]).AddTicks((DateTimeOffset.Parse(q["rcend"]) -
                        DateTimeOffset.Parse(q["rcstart"])).Ticks / 4).ToString("O") + "'/></recentchanges></query>",
                "recentchanges" => "<query><recentchanges><rc user='Second' userid='3'/><rc user='Active' userid='2'/>" +
                    string.Concat(extraIds.Select(id => $"<rc user='Editor {id}' userid='{id}'/>")) + "</recentchanges></query>",
                "logevents" when q["leuser"] == "Reviewer" => ReviewLog(q),
                null when q["meta"] == "siteinfo" => "<query><general/><namespaces><ns id='2'>Користувачка</ns></namespaces></query>",
                null when q["meta"] == "userinfo" => "<query><userinfo name='Reviewer'/></query>",
                null when q["revids"] != null => "<query><pages><page><revisions>" +
                    string.Concat(q["revids"].Split('|').Select(int.Parse).Select(Revision)) + "</revisions></page></pages></query>",
                _ => throw new InvalidOperationException("Unexpected ranking query.")
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") };
        }

        private string ReviewLog(System.Collections.Specialized.NameValueCollection query)
        {
            DateTimeOffset start = DateTimeOffset.Parse(query["lestart"]);
            DateTimeOffset end = DateTimeOffset.Parse(query["leend"]);
            rankingStart ??= start;
            bool older = start != rankingStart;
            Require(older ? start == rankingStart.Value.AddDays(-90).AddSeconds(-1) && end == rankingStart.Value.AddDays(-180)
                : end == start.AddDays(-90), "The two ranking periods meet without overlap or gaps.");
            string[] entries = older ? [Log("approve", 11), Log("approve", 14)] :
                new[] { Log("approve", 10), Log("approve-i", 11), Log("approve", 12), Log("unapprove", 13), Log("approve", 10) }
                    .Concat(extraIds.Select(id => Log("approve", id))).ToArray();
            int offset = int.TryParse(query["lecontinue"], out int cursor) ? cursor : 0;
            int length = Math.Min(entries.Length - offset, int.Parse(query["lelimit"]));
            string next = offset + length < entries.Length ? $"<continue lecontinue='{offset + length}'/>" : "";
            return next + "<query><logevents>" + string.Concat(entries.Skip(offset).Take(length)) + "</logevents></query>";
        }

        private static string Revision(int id) => id switch
        {
            10 or 11 or 14 => $"<rev revid='{id}' user='Active' userid='2'><flagged user='Reviewer'/></rev>",
            12 => "<rev revid='12' user='Second' userid='3'><flagged user='Someone else'/></rev>",
            >= 100 => $"<rev revid='{id}' user='Editor {id}' userid='{id}'><flagged user='Reviewer'/></rev>",
            _ => throw new InvalidOperationException("Unexpected reviewed revision.")
        };

        private static string Log(string action, int id) => $"<item action='{action}'><params><param _idx='0'>{id}</param></params></item>";
    }

    private static void CheckReportedEditComment(MediaWikiSite site)
    {
        const long before = 155752700, latest = 156332453;
        var response = site.Query("action=query&prop=revisions&revids=155752700%7C156331763%7C156332453&rvprop=ids%7Ctimestamp%7Cuser%7Ccomment");
        var revisions = response.Descendants("rev").Select(revision => new WikiRevision
        {
            revid = (long)revision.Attribute("revid"),
            timestamp = (string)revision.Attribute("timestamp"),
            user = (string)revision.Attribute("user") ?? "",
            comm = (string)revision.Attribute("comment") ?? ""
        }).OrderBy(revision => revision.revid).ToList();
        Require(revisions.Count == 3, "public revisions for the reported edit comment");
        var page = new SweepNetPage(site, (string)response.Descendants("page").Single().Attribute("title"))
        {
            list = revisions, stable = revisions[0], curr = revisions[^1], flagged_rev = before, unflagged_count = 2, is_flagged = true
        };
        var core = new CoreOperations { mysite = site };
        var article = new Element { page = page, stable_id = before, curr_id = latest };
        string summary = DiffBase._GetDiff(core, article).data;
        Require(summary.Contains("data-comment-revision=\"156332453\"") && summary.Contains("Отменить правку") &&
            !summary.Contains("data-comment-revision=\"156331763\""),
            "the reported comment is visible and an empty section marker is omitted");
    }

    private static void CheckReportedUndoComment(MediaWikiSite site)
    {
        const long revision = 156335001;
        var rows = site.Query("action=query&prop=revisions&revids=156309032|156335001&rvprop=ids|timestamp|user|comment")
            .Descendants("rev").Select(row => new WikiRevision
            {
                revid = (long)row.Attribute("revid"),
                user = (string)row.Attribute("user") ?? "",
                comm = (string)row.Attribute("comment") ?? "",
                timestamp = (string)row.Attribute("timestamp")
            }).OrderBy(row => row.revid).ToList();
        Require(rows.Count == 2 && rows[^1].revid == revision && rows[^1].comm == "Отменить правку",
            "Read the exact undo summary saved on the reported public revision");
        var page = new SweepNetPage(site, "Гордон, Энтони") { list = rows, curr = rows[^1] };
        var core = new CoreOperations { mysite = site };
        var article = new Element { page = page, curr_id = revision };
        string diff = DiffBase.__GetDiff(core, rows[0], rows[^1], article, pro_info: true)?.data;
        Require(diff?.Contains("data-comment-revision=\"156335001\"><time class=\"sweep-comment-time\"") == true &&
            diff.Contains("</time><span>Отменить правку</span>"),
            "The undo summary from the reported revision is shown in the diff");
    }

    private static void CheckReportedUnreviewedPage(MediaWikiSite site)
    {
        const string title = "Уго 24";
        string query = "action=query&prop=revisions&rvprop=ids|timestamp|size";
        XElement first = site.Query(query + "&rvlimit=1&rvdir=newer&titles=" + MediaWikiSite.Encode(title))
            .Descendants("rev").Single();
        XElement latest = site.Query(query + "&revids=156332780").Descendants("rev").Single();
        var page = new SweepNetPage(site, title)
        {
            list = new[] { first, latest }.Select(rev => new WikiRevision
            {
                revid = (long)rev.Attribute("revid"),
                timestamp = (string)rev.Attribute("timestamp"),
                size = (int)rev.Attribute("size")
            }).ToList()
        };
        page.curr = page.list[^1];
        var article = new Element { title = title, page = page, stable_id = -1 };
        var core = new CoreOperations { mysite = site };
        var result = DiffBase._GetDiff(core, article);
        Require(result?.data.Contains("diff-addedline") == true && result.data.Contains("first_difference"),
            "Reproduce the reported page with the first and current revisions side by side");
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

    private static Rectangle ScreenBounds(Control control) => control.RectangleToScreen(control.ClientRectangle);

    private static void RequireEscapeCloses(Form dialog, IWin32Window owner = null, Action beforeEscape = null)
    {
        dialog.Opacity = 0;
        dialog.ShowInTaskbar = false;
        bool handled = false;
        dialog.Shown += (_, _) => dialog.BeginInvoke(() =>
        {
            beforeEscape?.Invoke();
            Control focused = dialog.ActiveControl ?? dialog;
            var message = Message.Create(focused.Handle, 0x0100, (nint)Keys.Escape, 0);
            handled = focused.PreProcessMessage(ref message);
            if (dialog.DialogResult == DialogResult.None)
                dialog.Close();
        });
        Require(dialog.ShowDialog(owner) == DialogResult.Cancel && handled, $"{dialog.Text} closes with Escape");
    }

    private static void TestProjectPicker()
    {
        using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", new WikiProjectFixture());
        site.Discover();
        using var stream = new StreamConf(true, new CoreOperations { mysite = site });
        stream.ShowInTaskbar = false;
        stream.Opacity = 0;
        Exception failure = null;
        stream.Shown += async (_, _) =>
        {
            try
            {
                Field<TabControl>(stream, "modes").SelectedIndex = (int)WorkMode.DatedArticles;
                Field<Dictionary<int, RadioButton>>(stream, "pendingChoices")[StreamConfig.PendingWikiProject].PerformClick();
                var picker = Field<ComboBox>(stream, "wikiProject");
                for (int attempt = 0; attempt < 160 && !picker.Enabled; attempt++)
                    await Task.Delay(20);
                var other = Field<CheckBox>(stream, "otherProjectNamespaces");
                Require(picker.Visible && picker.Enabled && (string)picker.SelectedItem == "Пример" && other.Visible && other.Checked,
                    "Selecting the WikiProject source loads its projects and includes other namespaces.");
                picker.Items.AddRange(["Канада", "Коми", "Компьютерные игры", "Москва", "Омск", "Париж"]);
                foreach (char key in "комп")
                    typeof(Control).GetMethod("OnKeyPress", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(picker, [new KeyPressEventArgs(key)]);
                Require(picker.Text == "Компьютерные игры", "Search projects by the entire typed prefix.");
                picker.SelectedIndex = 0;
                typeof(StreamConf).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stream, null);
            }
            catch (Exception error) { failure = error; stream.Close(); }
        };
        DialogResult result = stream.ShowDialog();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        Require(result == DialogResult.OK && StreamConfig.GetSubmode_1() == StreamConfig.PendingWikiProject &&
            StreamConfig.GetOption("wiki_project") == "Пример", "Starting the feed saves the selected project.");
        StreamConfig.LoadDefault();
    }

    private static void TestContributionLayout()
    {
        var releaseQuery = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        const int extraEditors = 24;
        using var site = new MediaWikiSite("https://test.invalid/w/api.php", new RankingsFixture(releaseQuery.Task, extraEditors));
        site.Discover();
        var connection = new CoreOperations { mysite = site };
        typeof(CoreOperations).GetProperty("SignedInUser", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(connection, "Reviewer");
        using var stream = new StreamConf(hasDisambiguation: false, connection);
        var modes = Field<TabControl>(stream, "modes");
        var tab = modes.TabPages[(int)WorkMode.Contribution];
        var picker = Field<ContributionPicker>(stream, "contributorPicker");
        var contributor = Field<TextBox>(stream, "contributor");
        var viewport = tab.Controls[0].Controls.OfType<Panel>().Last();
        var group = viewport.Controls.OfType<TableLayoutPanel>().Single();
        Button[] headings = group.Controls.OfType<Button>().ToArray();
        FlowLayoutPanel[] rows = group.Controls.OfType<FlowLayoutPanel>().ToArray();
        ListBox[] lists = group.Controls.OfType<ListBox>().ToArray();
        var results = lists[0];
        var personalResults = lists[1];
        var month = rows[0].Controls.OfType<Button>().Last();
        var personal = rows[2].Controls.OfType<Button>().Single();
        var more = rows[3].Controls.OfType<Button>().First();
        var progress = rows[1].Controls.OfType<Label>().Single();
        var cancel = rows[1].Controls.OfType<Button>().Single();
        var personalStatus = rows[3].Controls.OfType<Label>().Single();
        Exception failure = null;
        stream.ShowInTaskbar = false;
        stream.Opacity = 0;
        stream.Shown += async (_, _) =>
        {
            try { await CheckRankings(); }
            catch (Exception error) { failure = error; }
            finally
            {
                releaseQuery.TrySetResult();
                Field<FlowLayoutPanel>(picker, "chips").Controls.Cast<Control>()
                    .FirstOrDefault()?.Controls.OfType<Button>().Last().PerformClick();
                stream.Close();
            }
        };
        stream.ShowDialog();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();

        using var reopened = new StreamConf(hasDisambiguation: false, connection);
        Field<TabControl>(reopened, "modes").SelectedIndex = (int)WorkMode.Contribution;
        PrepareWindow(reopened);
        var reopenedTab = Field<TabControl>(reopened, "modes").SelectedTab;
        var reopenedGroup = reopenedTab.Controls[0].Controls.OfType<Panel>().Last().Controls.OfType<TableLayoutPanel>().Single();
        var restored = reopenedGroup.Controls.OfType<ListBox>().Last();
        Require(restored.Visible && restored.Items.Count == extraEditors + 1 &&
            restored.Items[0] is ContributorCount { Count: 3 } &&
            reopenedGroup.Controls.OfType<FlowLayoutPanel>().Last().Controls.OfType<Label>().Single().Text.Contains("180"),
            "Reopening feed settings restores the personal ranking and its extended period.");

        async Task CheckRankings()
        {
            Rectangle initialBounds = stream.Bounds;
            modes.SelectedTab = tab;
            Require(stream.Bounds == initialBounds, "Switching to Contributions keeps the window the same size and position.");
            contributor.Text = "Test editor";
            picker.Remember();
            int space = headings[1].PointToScreen(Point.Empty).Y - month.PointToScreen(new Point(0, month.Height)).Y;
            Require(month.Visible && personal.Visible && !more.Visible && !results.Visible && !personalResults.Visible &&
                space >= stream.LogicalToDeviceUnits(8) && space <= stream.LogicalToDeviceUnits(22),
                "Both search rows are visible and adjacent before results arrive.");
            month.PerformClick();
            await WaitUntil(() => progress.Text == string.Format("Обработано 3 · {0:0.#} из 30 дн.", 7.5));
            int spaceAboveCancel = rows[1].Top + cancel.Top - rows[0].Top - month.Bottom;
            int spaceBelowCancel = headings[1].Top - rows[1].Top - cancel.Bottom;
            Require(progress.Visible && cancel.Visible && personal.Visible &&
                personalStatus.Text == "" && spaceAboveCancel >= stream.LogicalToDeviceUnits(4) &&
                spaceBelowCancel >= stream.LogicalToDeviceUnits(5),
                $"Monthly progress and cancellation have their own row with clear edges. Gaps: {spaceAboveCancel}, {spaceBelowCancel}.");
            releaseQuery.TrySetResult();
            await WaitUntil(() => results.Items.Count == extraEditors + 2 && results.Visible && month.Enabled);
            personal.PerformClick();
            await WaitUntil(() => personalResults.Items.Count == extraEditors + 1 && personalResults.Visible && personal.Enabled,
                () => $"Personal results {personalResults.Items.Count}, visible {personalResults.Visible}, " +
                    $"buttons {string.Join(", ", Field<List<Button>>(picker, "rankingButtons").Select(button => button.Enabled))}, " +
                    $"group {group.Size}, status {personalStatus.Text}.");
            Require(more.Visible && more.Text == "Ещё 90 дней", "The earlier period is available after the first result.");
            more.PerformClick();
            await WaitUntil(() => personal.Enabled && personalStatus.Text.Contains("180") &&
                personalResults.Items[0] is ContributorCount { Count: 3 });
            var originalHeights = lists.Select(list => list.ClientSize.Height).ToArray();
            Size defaultSize = stream.Size;
            foreach (Size size in new[] { defaultSize + new Size(0, stream.LogicalToDeviceUnits(260)), stream.MinimumSize })
            {
                stream.Size = size;
                await Task.Delay(20);
                foreach (ListBox list in new[] { results, personalResults })
                {
                    Require(!tab.AutoScroll && list.Visible && list.Bottom <= group.Height && !viewport.HorizontalScroll.Visible &&
                        list.Width < tab.Width && list.ClientSize.Height >= list.ItemHeight,
                        $"Both results fit at {stream.DeviceDpi} DPI. List {list.ClientSize}, row height {list.ItemHeight}, " +
                            $"tab {tab.Size}, group {group.Bounds}, viewport {viewport.ClientSize}, " +
                            $"scroll horizontal {viewport.HorizontalScroll.Visible}, vertical {viewport.VerticalScroll.Visible}, " +
                            $"list bottom {list.Bottom}, rows {string.Join(", ", group.GetRowHeights())}.");
                }
                Require(rows[3].Left + more.Right <= group.ClientSize.Width,
                    "The button for an earlier period fits at the minimum width.");
                if (size.Height > defaultSize.Height)
                {
                    Require(!viewport.VerticalScroll.Visible, "The expanded window scrolls inside the results only.");
                    Require(lists.Zip(originalHeights).All(pair => pair.First.ClientSize.Height > pair.Second &&
                        pair.First.ClientSize.Height > 6 * pair.First.ItemHeight),
                        $"Both expanded rankings grow beyond six visible rows when the dialog grows. " +
                        $"Was {string.Join(", ", originalHeights)}, now {string.Join(", ", lists.Select(list => list.Height))}.");
                }
            }
            results.SelectedIndex = 0;
            Require(contributor.Text == "Active", "Selecting a ranked member fills in the name.");
            headings[0].PerformClick();
            Require(!results.Visible && personalResults.Visible && !month.Visible && !rows[1].Visible && personal.Visible &&
                headings[1].Top - headings[0].Bottom <= stream.LogicalToDeviceUnits(15),
                "Collapsing the active section hides all its controls and closes the gap.");
            headings[1].PerformClick();
            Require(!results.Visible && !personalResults.Visible && !month.Visible && !personal.Visible && !more.Visible &&
                !rows[3].Visible, "Collapsing the personal section leaves only its heading.");
            headings[0].PerformClick();
            Require(results.Visible && results.Items.Count == extraEditors + 2 && !personalResults.Visible,
                "Expanding the active results restores them without refreshing or expanding the other list.");
        }
        static async Task WaitUntil(Func<bool> ready, Func<string> detail = null)
        {
            for (int attempt = 0; attempt < 200 && !ready(); attempt++)
                await Task.Delay(25);
            Require(ready(), "The contribution ranking UI updates after the fixture response. " + detail?.Invoke());
        }
    }

    private static void TestDialogLayouts()
    {
        Type options = typeof(AuthForm).Assembly.GetType("sweepnet.Options");
        options.GetMethod("LoadOptions").Invoke(null, null);
        options.GetMethod("SetOption", new[] { typeof(string), typeof(string) }).Invoke(null, new object[] { "language", "ru" });
        i18n.LoadLanguage("ru");
        StreamConfig.LoadDefault();

        using (var lookup = TextInputForm.ForPageReview())
        {
            PrepareWindow(lookup);
            var field = Field<TextBox>(lookup, "textBox1");
            var submit = (Button)lookup.AcceptButton;
            var cancel = (Button)lookup.CancelButton;
            Point submitBottom = lookup.PointToClient(submit.PointToScreen(new Point(submit.Width, submit.Height)));
            Require(lookup.Text == "Открыть страницу для патрулирования" &&
                field.AccessibleName == "Название страницы" &&
                !submit.Enabled && submit.Text == "Открыть" && cancel.Text == "Отмена" &&
                submitBottom.X < lookup.ClientSize.Width && submitBottom.Y < lookup.ClientSize.Height,
                $"The localized lookup window fits at {lookup.DeviceDpi} DPI: title '{lookup.Text}', field '{field.AccessibleName}', buttons '{submit.Text}'/'{cancel.Text}', enabled {submit.Enabled}, button edge {submitBottom}, client {lookup.ClientSize}.");
            field.Text = "Файл:Example.jpg";
            Require(submit.Enabled && lookup.text == field.Text, "The lookup takes the name entered by the user");
        }

        using (var about = new AboutForm())
        {
            PrepareWindow(about);
            var labels = about.Controls[0].Controls.OfType<Label>().ToArray();
            Require(labels.Any(label => label.Text == "Sweep-Net " + sweepnet.Version.GetVersion()) && labels.All(label => !label.Text.Contains("Base")),
                "The About dialog displays the release version");
            string credits = labels.Last().Text;
            Require(credits.Contains("Автор оригинала — Haffman") &&
                credits.Contains("Разработка — Solidest") && credits.Contains("Тестирование и идеи — Mitte27"),
                "About dialog credits");
        }

        int dpi;
        using (var auth = new AuthForm(restoreSignIn: false))
        {
            PrepareWindow(auth);
            dpi = auth.DeviceDpi;
            Require(Field<Label>(auth, "heading").Text == "Sweep-Net " + sweepnet.Version.GetVersion(), "The sign-in heading displays the release version");
            ComboBox method = Field<ComboBox>(auth, "method");
            method.SelectedIndex = 0;
            Require(auth.Icon != null && Field<CheckBox>(auth, "remember").Visible &&
                Field<CheckBox>(auth, "remember").Text == "Запомнить вход", "Remember option and icon on account login");
            Button signIn = Field<Button>(auth, "signIn");
            var botName = Field<TextBox>(auth, "botName");
            var project = Field<ComboBox>(auth, "project");
            var language = Field<ComboBox>(auth, "language");
            var projects = Field<Button>(auth, "projects");
            Require(ScreenBounds(project).Top == ScreenBounds(language).Top &&
                ScreenBounds(project).Top == ScreenBounds(projects).Top && project.Height == projects.Height &&
                ScreenBounds(project).Right < ScreenBounds(projects).Left && ScreenBounds(projects).Right < ScreenBounds(language).Left,
                "Project and language share a row with room for the project manager.");
            if (!SystemInformation.HighContrast)
            {
                using var glyph = new Bitmap(projects.Width, projects.Height);
                projects.DrawToBitmap(glyph, projects.ClientRectangle);
                var ink = (from y in Enumerable.Range(3, glyph.Height - 6)
                    from x in Enumerable.Range(3, glyph.Width - 6)
                    where glyph.GetPixel(x, y).ToArgb() == projects.ForeColor.ToArgb()
                    select new Point(x, y)).ToArray();
                Require(ink.Length > 0 &&
                    Math.Abs(ink.Min(point => point.X) + ink.Max(point => point.X) + 1 - glyph.Width) <= 1 &&
                    Math.Abs(ink.Min(point => point.Y) + ink.Max(point => point.Y) + 1 - glyph.Height) <= 1,
                    "The visible plus is centered in its button at the actual display scale.");
            }
            int accountHeight = auth.ClientSize.Height;
            foreach (int mode in new[] { 0, 1, 0 })
            {
                method.SelectedIndex = mode;
                auth.PerformLayout();
                bool bot = mode == 1;
                var button = auth.RectangleToClient(ScreenBounds(signIn));
                Require(signIn.Height <= auth.LogicalToDeviceUnits(44) &&
                    button.Bottom + signIn.Height / 4 <= auth.ClientSize.Height &&
                    botName.Visible == bot && (bot ? auth.ClientSize.Height > accountHeight : auth.ClientSize.Height == accountHeight),
                    $"Sign-in button overflow at {auth.DeviceDpi} DPI, mode {mode}: {signIn.Bounds} / {auth.ClientSize}");
            }
            auth.Close();
        }

        var createCode = typeof(AuthForm).GetMethod("CreateCodeDialog", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (string language in new[] { "ru", "uk", "en", "de" })
        {
            i18n.LoadLanguage(language);
            object[] arguments = { i18n.GetXml("Enter the verification code from your authenticator app."), null };
            using var codeDialog = (Form)createCode.Invoke(null, arguments);
            PrepareWindow(codeDialog);
            var code = (TextBox)arguments[1];
            var prompt = codeDialog.Controls[0].Controls.OfType<Label>().Single();
            var button = (Button)codeDialog.AcceptButton;
            Point buttonEnd = codeDialog.PointToClient(button.PointToScreen(new Point(button.Width, button.Height)));
            Require(prompt.Height >= prompt.GetPreferredSize(new Size(prompt.Width, 0)).Height &&
                !code.UseSystemPasswordChar && code.PasswordChar == '\0' &&
                ScreenBounds(prompt).Bottom < ScreenBounds(code).Top && ScreenBounds(code).Bottom < ScreenBounds(button).Top &&
                buttonEnd.X < codeDialog.ClientSize.Width && buttonEnd.Y < codeDialog.ClientSize.Height,
                $"Verification dialog layout failed at {codeDialog.DeviceDpi} DPI in {language}");
            codeDialog.Close();
        }

        i18n.LoadLanguage("ru");
        TestProjectPicker();
        TestContributionLayout();
        TestReviewedFeedHighlight();
        using (var stream = new StreamConf())
        {
            PrepareWindow(stream);
            TabControl modes = Field<TabControl>(stream, "modes");
            Require(modes.TabCount == 5 && modes.TabPages.Cast<TabPage>().All(page => page.Text.Length > 1) &&
                Enumerable.Range(0, modes.TabCount).All(i => modes.GetTabRect(i).Right <= modes.ClientSize.Width),
                $"Stream modes do not fit at {stream.DeviceDpi} DPI: {modes.Size}, parent {modes.Parent.Size}, window {stream.ClientSize}, tabs {string.Join(", ", Enumerable.Range(0, modes.TabCount).Select(i => modes.TabPages[i].Text + " " + modes.GetTabRect(i).Right))}");
            modes.SelectedIndex = 4;
            var contributor = Field<TextBox>(stream, "contributor");
            var picker = Field<ContributionPicker>(stream, "contributorPicker");
            var chips = Field<FlowLayoutPanel>(picker, "chips");
            contributor.Text = "Участница: Test_fixture";
            picker.Remember();
            var savedButtons = chips.Controls[0].Controls.OfType<Button>().ToArray();
            Require(contributor.Text == "Test fixture" && chips.Visible && savedButtons[0].Text == contributor.Text,
                "Remembered names appear without a prefix");
            Require(savedButtons[1].Width <= stream.LogicalToDeviceUnits(20) &&
                savedButtons[0].Right == savedButtons[1].Left && chips.Height == chips.Controls[0].Height,
                "The thin remove glyph shares the outer chip and a single row needs no reserved scrollbar gap.");
            contributor.Clear();
            savedButtons[0].PerformClick();
            Require(contributor.Text == "Test fixture", "Clicking the saved name fills the contribution field");
            savedButtons[1].PerformClick();
            Require(chips.Controls.Count == 0, "The cross removes the saved name");
            modes.SelectedIndex = 1;
            var pending = Field<Dictionary<int, RadioButton>>(stream, "pendingChoices");
            var markup = pending[StreamConfig.PendingMarkupAddition];
            markup.PerformClick();
            Require(modes.SelectedTab.ClientRectangle.Contains(modes.SelectedTab.PointToClient(
                markup.PointToScreen(new Point(markup.Width - 1, markup.Height - 1)))),
                "The third group is visible without scrolling at the default dialog size.");
            pending[2].PerformClick();
            Require(Field<TableLayoutPanel>(stream, "pendingDateField").Visible &&
                !Field<TableLayoutPanel>(stream, "categoryField").Visible, "Date field should follow the pending source");
            pending[5].PerformClick();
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
        using (var stream = new StreamConf())
        {
            PrepareWindow(stream);
            TabControl tabs = Field<TabControl>(stream, "modes");
            tabs.SelectedIndex = (int)WorkMode.List;
            string[] titles = ["Статья", "Шаблон:Пример", "Категория:Пример", "Файл:Пример.jpg"];
            Field<TextBox>(stream, "pages").Lines = titles;
            Require(tabs.SelectedTab.Controls[0].Controls.OfType<Label>().Any(label =>
                label.Text == "Введите страницы по одной в строке."), "The help text refers to pages.");
            typeof(StreamConf).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stream, null);
            Require(StreamConfig.GetMode() == (int)WorkMode.List && StreamConfig.list.SequenceEqual(titles),
                "The page list preserves template, category and file titles.");
        }
        using (var lookup = TextInputForm.ForPageReview())
            RequireEscapeCloses(lookup);
        using (var about = new AboutForm())
            RequireEscapeCloses(about);
        using (var projects = new SiteManager())
            RequireEscapeCloses(projects);
        using (var stream = new StreamConf())
            RequireEscapeCloses(stream);
        using (var code = AuthForm.CreateCodeDialog("Enter a code", out _))
            RequireEscapeCloses(code);
        using (var auth = new AuthForm(restoreSignIn: false))
            RequireEscapeCloses(auth);
        StreamConfig.SetOption("user_time", "23.11.2026 14:30:25");
        Require(StreamConfig.GetDateFromMode4() == new DateTime(2026, 11, 23, 14, 30, 25), "Contribution date");
        Console.WriteLine($"Dialog layouts passed at {dpi} DPI ({dpi / 96d:P0}).");
    }

    private static void TestDarkDialogs()
    {
        if (SystemInformation.HighContrast)
            return;

        DesktopTheme.SetDarkMode(true);
        try
        {
            using var settings = new SettingsForm();
            PrepareWindow(settings);
            var tabs = Field<TabControl>(settings, "tabControl1");
            CheckTabs(tabs);
            var diff = Field<ComboBox>(settings, "diff_style");
            Require(Pixel(diff, 6, 4) == DesktopTheme.Field, "The diff style selector does not draw a white background.");
            diff.DroppedDown = true;
            Require(diff.DroppedDown, "The themed selector still opens the native list.");
            diff.DroppedDown = false;
            tabs.SelectedIndex = 1;
            Require(Field<TextBox>(settings, "rj_comm").Visible && Field<TextBox>(settings, "buff3").Visible,
                "Review and buffer settings remain on the detailed tab.");

            using var stream = new StreamConf();
            PrepareWindow(stream);
            var modes = Field<TabControl>(stream, "modes");
            modes.SelectedIndex = 3;
            CheckTabs(modes);
            var pages = Field<TextBox>(stream, "pages");
            Require(pages.Visible && pages.BackColor == DesktopTheme.Field && pages.BorderStyle == BorderStyle.FixedSingle &&
                pages.Height > pages.Font.Height * 6, "The stream page list has a tall, dark editing area.");

            using var auth = new AuthForm(restoreSignIn: false);
            PrepareWindow(auth);
            var username = Field<TextBox>(auth, "username");
            var password = Field<TextBox>(auth, "password");
            var passwordLabel = Field<Label>(auth, "passwordLabel");
            username.Text = "Test account";
            var project = Field<ComboBox>(auth, "project");
            var signIn = Field<Button>(auth, "signIn");
            var remember = Field<CheckBox>(auth, "remember");
            var setEnabled = typeof(AuthForm).GetMethod("SetInputsEnabled", BindingFlags.Instance | BindingFlags.NonPublic);
            var originalBounds = (ScreenBounds(passwordLabel), ScreenBounds(password), ScreenBounds(remember));
            setEnabled.Invoke(auth, [false]);
            Application.DoEvents();
            Require(username.ReadOnly && username.ForeColor == DesktopTheme.Muted && username.BackColor == DesktopTheme.InactiveField &&
                !project.Enabled && Pixel(project, 6, 4) == DesktopTheme.InactiveField &&
                !signIn.Enabled && Pixel(signIn, 6, 4) == DesktopTheme.InactiveField &&
                ContainsInk(signIn, DesktopTheme.Muted) && ContainsInk(remember, DesktopTheme.Muted),
                "The busy sign-in form keeps its locked fields and buttons readable.");
            Require(originalBounds == (ScreenBounds(passwordLabel), ScreenBounds(password), ScreenBounds(remember)) &&
                ScreenBounds(passwordLabel).Bottom <= ScreenBounds(password).Top && ScreenBounds(password).Bottom < ScreenBounds(remember).Top &&
                Pixel(remember, remember.Width - 4, remember.Height / 2) == auth.BackColor,
                "Restoring a session keeps the password and checkbox rows separate and repaints the checkbox background.");
            setEnabled.Invoke(auth, [true]);
            Require(!username.ReadOnly && project.Enabled && signIn.Enabled && remember.Enabled,
                "The auth form re-enables its fields after a request finishes.");
        }
        finally { DesktopTheme.SetDarkMode(false); }
        Console.WriteLine("Dark dialogs passed: tab headers, inputs, native choice interaction, and busy sign-in state.");

        static void CheckTabs(TabControl tabs)
        {
            var header = tabs.GetTabRect(tabs.SelectedIndex);
            Require(tabs is DialogTabs && tabs.SelectedTab.Visible && tabs.DisplayRectangle.Top >= header.Bottom - 2 &&
                Enumerable.Range(0, tabs.TabCount).All(index => tabs.GetTabRect(index).Right <= tabs.Width) &&
                Pixel(tabs, header.Left + header.Width / 2, header.Bottom - 3) == DesktopTheme.Accent,
                $"The tab row is separate and the selected tab is marked. Header {header}, page {tabs.DisplayRectangle}.");
        }

        static Color Pixel(Control control, int x, int y)
        {
            using var image = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(image, new Rectangle(Point.Empty, control.Size));
            return image.GetPixel(x, y);
        }

        static bool ContainsInk(Control control, Color color)
        {
            using var image = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(image, new Rectangle(Point.Empty, control.Size));
            return Enumerable.Range(0, image.Height).Any(y => Enumerable.Range(image.Width / 4, image.Width / 2)
                .Any(x => image.GetPixel(x, y).ToArgb() == color.ToArgb()));
        }
    }

    private static void TestAllTabs()
    {
        try
        {
            foreach (bool dark in new[] { false, true })
            {
                DesktopTheme.SetDarkMode(dark);
                foreach (string language in new[] { "ru", "uk", "en", "de" })
                {
                    i18n.LoadLanguage(language);
                    using var settings = new SettingsForm();
                    PrepareWindow(settings);
                    CheckTabsAtBothSizes(settings, Field<TabControl>(settings, "tabControl1"), 4);
                    Require(settings.SelectedLanguage == language && Field<ComboBox>(settings, "language").Items.Count == 4 &&
                        Field<ComboBox>(settings, "project").Items.Contains("uk.wiki"),
                        "General settings offer both language and project selection");
                    using var stream = new StreamConf(hasDisambiguation: true);
                    PrepareWindow(stream);
                    var modes = Field<TabControl>(stream, "modes");
                    modes.SelectedIndex = (int)WorkMode.DatedArticles;
                    stream.PerformLayout();
                    var filterArea = (Panel)Field<TextBox>(stream, "maxDiff").Parent.Parent.Parent;
                    Require(!filterArea.VerticalScroll.Visible || stream.Height >= Screen.FromControl(stream).WorkingArea.Height - 20,
                        $"Default filter layout fits: {filterArea.Size}, content {filterArea.Controls[0].Size}, window {stream.Size}.");
                    CheckTabsAtBothSizes(stream, modes, 5);
                    var sizeFilter = (TableLayoutPanel)Field<TextBox>(stream, "maxDiff").Parent;
                    var revisionsFilter = (TableLayoutPanel)Field<TextBox>(stream, "minPending").Parent.Parent.Parent;
                    CheckLimitHint(sizeFilter, "0 means no limit.");
                    Require(sizeFilter.ColumnCount == 2, "Diff size and its label share a row.");
                    CheckLimitHint(revisionsFilter, "0 means no limit for that bound.");
                    var pendingChoices = Field<Dictionary<int, RadioButton>>(stream, "pendingChoices");
                    Require(pendingChoices.Count == 10 && pendingChoices.Values.Select(button => button.Parent).Distinct().Count() == 3,
                        "Russian Wikipedia has ten pending-review choices grouped in three sections.");
                    var sourceHints = Field<ToolTip>(stream, "sourceHints");
                    Require(pendingChoices.Values.Select(button => button.Width).Distinct().Count() == 1 &&
                        pendingChoices.Values.All(button => sourceHints.GetToolTip(button).Length > 0) &&
                        pendingChoices.Values.GroupBy(button => button.Parent).All(group =>
                            group.Select(button => button.Width).Distinct().Count() == 1 &&
                            group.Key.Parent.Controls.OfType<Label>().Single().Font.Bold),
                        "Each compact choice group has a bold heading, equal button widths and individual hints.");

                    void CheckLimitHint(TableLayoutPanel filter, string text)
                    {
                        var header = (FlowLayoutPanel)filter.GetControlFromPosition(0, 0);
                        var info = header.Controls.OfType<Button>().Single();
                        Require(filter.Controls.Count == 2 && info is DialogInfoButton && info.TabStop &&
                            Field<ToolTip>(stream, "sourceHints").GetToolTip(info) == text.T() &&
                            info.AccessibleDescription == text.T() && header.Right <= filter.ClientSize.Width &&
                            (filter.ColumnCount == 2 ? filter.GetControlFromPosition(1, 0).Left >= header.Right :
                                filter.GetControlFromPosition(0, 1).Top >= header.Bottom),
                            "Each compact filter has an accessible, localized hint beside the heading and no extra text row.");
                    }
                    Field<TabControl>(stream, "modes").SelectedIndex = (int)WorkMode.DatedArticles;
                    pendingChoices[2].PerformClick();
                    Require(pendingChoices[2].Checked && Field<TableLayoutPanel>(stream, "pendingDateField").Visible &&
                        !Field<TableLayoutPanel>(stream, "categoryField").Visible, "Date selection opens its input only.");
                    pendingChoices[5].PerformClick();
                    Require(pendingChoices[5].Checked && !Field<TableLayoutPanel>(stream, "pendingDateField").Visible &&
                        Field<TableLayoutPanel>(stream, "categoryField").Visible, "Category selection opens its input only.");
                    var direction = Field<ComboBox>(stream, "direction");
                    pendingChoices[0].PerformClick();
                    Require(direction.Visible && direction.SelectedIndex == 0 && direction.Items.Count == 2,
                        "Newest first shows the direction toward older changes.");
                    direction.SelectedIndex = 1;
                    Require(pendingChoices[1].Checked, "Changing direction updates the order button.");
                    pendingChoices[2].PerformClick();
                    Require(direction.Items[2].Equals("Longer time span".T()), "Date searches explain the automatic direction.");
                    foreach (int source in new[] { StreamConfig.PendingDisambiguation, StreamConfig.PendingWikiProject,
                        StreamConfig.PendingStabilized })
                    {
                        pendingChoices[source].PerformClick();
                        CheckLimitHint(Field<TableLayoutPanel>(stream, "sortDirection"), direction.AccessibleDescription);
                        if (source == StreamConfig.PendingWikiProject)
                        {
                            int labelWidth = TextRenderer.MeasureText(direction.Items[2].ToString(), direction.Font).Width;
                            Require(labelWidth + SystemInformation.VerticalScrollBarWidth <= direction.Width,
                                $"The category order fits the selector: text {labelWidth}, width {direction.Width}.");
                        }
                        Require(direction.Visible && direction.Items.Cast<string>().SequenceEqual(
                            source == StreamConfig.PendingDisambiguation ? new[] { "Older".T(), "Newer".T() } :
                            new[] { "Older".T(), "Newer".T(), (source == StreamConfig.PendingWikiProject ? "Article category order" : "Stabilization list order").T() }),
                            "All three page selections offer the same chronological directions.");
                    }
                    pendingChoices[StreamConfig.PendingMarkupAddition].PerformClick();
                    Require(Field<ComboBox>(stream, "direction").Items.Cast<string>().SequenceEqual(
                        new[] { "Oldest first".T(), "Newest first".T() }),
                        "The technical feed labels the direction by the age of the first results.");
                    Require(pendingChoices.Values.Single(button => button.Checked) == pendingChoices[StreamConfig.PendingMarkupAddition] &&
                        !Field<TableLayoutPanel>(stream, "categoryField").Visible, "Only one source is selected across the three groups.");
                    var gear = Field<Button>(stream, "technicalSettings");
                    var technicalChoice = pendingChoices[StreamConfig.PendingMarkupAddition];
                    Require(gear.Visible && gear.Left == technicalChoice.Right && gear.Height == technicalChoice.Height &&
                        sourceHints.GetToolTip(gear).Length > 0, "The filter settings gear sits beside the source and has a tooltip.");
                    Field<TabControl>(stream, "modes").SelectedIndex = (int)WorkMode.UnreviewedArticles;
                    var starts = Field<Dictionary<int, RadioButton>>(stream, "unreviewedChoices");
                    var startField = Field<TableLayoutPanel>(stream, "startPageField");
                    starts[1].PerformClick();
                    Require(starts[1].Checked && !starts[0].Checked && startField.Visible, "The starting-page button reveals its input.");
                    starts[0].PerformClick();
                    Require(starts[0].Checked && !starts[1].Checked && !startField.Visible, "The alphabetic button hides the starting-page input.");
                    using var technical = new TechnicalEditSettingsForm(TechnicalEditOptions.Default);
                    PrepareWindow(technical);
                    var technicalBody = technical.Controls.OfType<TableLayoutPanel>().Single();
                    var grid = technicalBody.Controls.OfType<TableLayoutPanel>().Single();
                    var criteria = grid.Controls.OfType<CheckBox>().ToArray();
                    var counts = grid.Controls.OfType<ComboBox>().ToArray();
                    var symbols = Field<NumericUpDown>(technical, "maxSymbols");
                    var revisions = Field<NumericUpDown>(technical, "revisions");
                    Require(criteria.Length == 12 && criteria.All(box => box.Checked) &&
                        counts.Length == 3 && counts.All(c => c.DropDownStyle == ComboBoxStyle.DropDownList &&
                            c.Items.Cast<int>().SequenceEqual(Enumerable.Range(1, 5)) && c.SelectedIndex == 0) &&
                        criteria[10].Top - criteria[8].Top == criteria[8].Top - criteria[6].Top &&
                        grid.GetRowHeights().All(height => height <= criteria[8].Height * 2) &&
                        symbols.Left == revisions.Left && symbols.Width == revisions.Width &&
                        grid.Controls.OfType<FlowLayoutPanel>().All(panel => panel.Width >= panel.GetPreferredSize(Size.Empty).Width) &&
                        grid.Controls.OfType<Label>().All(label => label.Width >= label.GetPreferredSize(Size.Empty).Width) &&
                        grid.Controls.Cast<Control>().All(c => c.Right <= grid.ClientSize.Width) && symbols.Value == 1 && revisions.Value == 1 &&
                        technicalBody.Controls.Cast<Control>().All(control => control.Right <= technical.ClientSize.Width &&
                            control.Bottom <= technical.ClientSize.Height),
                        $"All twelve technical criteria and the one-character default fit in {language}, dark={dark}. " +
                        $"Window {technical.ClientSize}, controls {string.Join(", ", technicalBody.Controls.Cast<Control>().Select(control => control.Bounds))}.");
                    criteria[0].Checked = false;
                    symbols.Value = 3;
                    revisions.Value = 2;
                    Require(technical.Options == new TechnicalEditOptions(TechnicalChange.All & ~TechnicalChange.Template, 3, 2),
                        "A technical criterion can be turned off independently of the character limit.");
                    foreach (var box in criteria.TakeLast(4)) box.Checked = false;
                    criteria[1].Checked = false;
                    counts[1].SelectedItem = 4;
                    Require(!counts[0].Enabled && technical.Options.MaxCategories == 4, "Independent markup limits.");
                    Require(!symbols.Enabled, "The character limit is disabled when neither character criterion is selected.");
                    var created = DateTimeOffset.Parse("2026-11-23T23:30:00Z");
                    using var details = new LinkDetailsForm(new WikiLinkDetails(
                        "A title long enough to wrap across the page information card " + new string('x', 90),
                        false, true, created, "Creator"));
                    PrepareWindow(details);
                    var layout = details.Controls.OfType<TableLayoutPanel>().Single();
                    var card = layout.Controls.OfType<TableLayoutPanel>().Single();
                    var commands = layout.Controls.OfType<FlowLayoutPanel>().Single();
                    string patrol = language switch
                    {
                        "ru" => "Патрулировать", "uk" => "Патрулювати", "de" => "Sichten", _ => "Patrol"
                    };
                    Require(card.Controls.OfType<Label>().Any(label =>
                            label.Text == created.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss zzz",
                                System.Globalization.CultureInfo.InvariantCulture)) &&
                        commands.Controls.OfType<Button>().Select(button => button.DialogResult)
                            .SequenceEqual([DialogResult.OK, DialogResult.Yes, DialogResult.Cancel]) &&
                        details.AcceptButton is Button { Text: var caption } && caption == patrol &&
                        commands.Bottom <= details.ClientSize.Height &&
                        card.Controls.Cast<Control>().All(control => control.Right <= card.ClientSize.Width),
                        $"The page card fits the first revision details and all three actions. Window {details.ClientSize}, " +
                        $"layout {layout.Bounds}, card {card.Bounds}, actions {commands.Bounds}. " +
                        string.Join(", ", card.Controls.Cast<Control>().Select(control => $"{control.Text} {control.Bounds}")));
                }
            }
        }
        finally
        {
            DesktopTheme.SetDarkMode(false);
            i18n.LoadLanguage("ru");
        }
        Console.WriteLine("All program and feed tabs passed at default and minimum sizes in both themes and all four languages.");

        static void CheckTabsAtBothSizes(Form form, TabControl tabs, int count)
        {
            Require(tabs.TabCount == count, $"{form.Text} has all {count} tabs.");
            foreach (Size size in new[] { form.Size, form.MinimumSize })
            {
                form.Size = size;
                for (int index = 0; index < count; index++)
                {
                    tabs.SelectedIndex = index;
                    form.PerformLayout();
                    TabPage tab = tabs.SelectedTab;
                    Rectangle header = tabs.GetTabRect(index);
                    Require(tab.Visible && tab.Width > 0 && tab.Height > 0 &&
                        header.Left >= 0 && header.Right <= tabs.ClientSize.Width &&
                        header.Height >= tabs.Font.Height &&
                        TextRenderer.MeasureText(tab.Text, tabs.Font).Width <= header.Width,
                        $"The {tab.Text} tab and its contents fit in {form.Text} at {form.Size}.");
                    int tabRight = tab.PointToScreen(new Point(tab.ClientSize.Width, 0)).X;
                    CheckRightEdge(tab, tabRight);
                }
            }
        }

        static void CheckRightEdge(Control parent, int tabRight)
        {
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible)
                    continue;
                Require(child.PointToScreen(new Point(child.Width, 0)).X <= tabRight + 1,
                    $"The {child.GetType().Name} '{child.Text}' extends beyond the tab {parent.Text}.");
                CheckRightEdge(child, tabRight);
            }
        }
    }

    private static void TestEditorDialog()
    {
        using var site = new MediaWikiSite("https://test.invalid/wiki/w/api.php", new UndoCommentFixture());
        site.Discover();
        var core = new CoreOperations { mysite = site, domain = site.SiteRoot };
        using var editor = new Editor(new WikiPageEditor(site, "Undo fixture"), core, null);
        PrepareWindow(editor);
        var source = Field<RichTextBox>(editor, "text");
        var lineNumbers = Field<EditorLineNumbers>(editor, "lineNumbers");
        var summary = Field<TextBox>(editor, "comm");
        var minor = Field<CheckBox>(editor, "minor");
        var review = Field<CheckBox>(editor, "review");
        var save = Field<Button>(editor, "savebutton");
        var close = Field<Button>(editor, "closebutton");
        for (int retry = 0; retry < 50 && !save.Enabled; retry++)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Require(save.Enabled && !source.ReadOnly && source.Text == "Original" && editor.Text.Contains("Undo fixture"),
            "The editor displays the opened page and enables editing after the API request.");
        var quick = summary.Parent.Controls.OfType<FlowLayoutPanel>().Single();
        summary.Text = "Ручной комментарий";
        quick.Controls.OfType<Button>().Single(button => button.Text == "Орфография").PerformClick();
        Require(quick.Controls.Count == 15 && quick.Font.SizeInPoints < summary.Font.SizeInPoints &&
            summary.Text == "Ручной комментарий, орфография",
            "The editing presets append their descriptions without overwriting the user's text.");
        source.Text = "First\nSecond";
        Field<TextBox>(editor, "textBox1").Text = "2";
        typeof(Editor).GetMethod("GoToLine", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, [editor, EventArgs.Empty]);
        Require(source.SelectionStart == "First\n".Length, "The editor jumps to a logical source line.");
        source.Text = new string('x', 300) + "\nSecond\n";
        var wrapped = lineNumbers.VisibleLines().ToArray();
        Require(wrapped.Select(line => line.Number).SequenceEqual([1, 2, 3]) &&
            wrapped[1].Y - wrapped[0].Y >= 2 * source.Font.Height,
            $"Line numbers include trailing blank lines and skip wrapped continuations. " +
                $"Editor {editor.ClientSize}, text {source.Size}, presets {quick.Size}, " +
                $"rows {string.Join(", ", ((TableLayoutPanel)editor.Controls[0]).GetRowHeights())}, lines {string.Join(", ", wrapped)}.");
        source.Text = string.Join('\n', Enumerable.Range(1, 150).Select(number => $"Line {number}"));
        Field<TextBox>(editor, "textBox1").Text = "140";
        typeof(Editor).GetMethod("GoToLine", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, [editor, EventArgs.Empty]);
        var scrolled = lineNumbers.VisibleLines().ToArray();
        Require(scrolled.Length > 1 && scrolled[0].Number > 1 && scrolled.Any(line => line.Number == 140) &&
            source.SelectionStart == lineNumbers.StartOfLine(140),
            "Scrolling and jumping use the same logical line numbers.");
        foreach (Size size in new[] { editor.Size, editor.MinimumSize })
        {
            editor.Size = size;
            editor.PerformLayout();
            CheckResizeBorders(editor);
            Rectangle minorBounds = minor.RectangleToScreen(minor.ClientRectangle);
            Rectangle reviewBounds = review.RectangleToScreen(review.ClientRectangle);
            Rectangle saveBounds = save.RectangleToScreen(save.ClientRectangle);
            Rectangle closeBounds = close.RectangleToScreen(close.ClientRectangle);
            Require(minorBounds.Top == reviewBounds.Top && minorBounds.Height == reviewBounds.Height &&
                minorBounds.Right < reviewBounds.Left && reviewBounds.Right < saveBounds.Left &&
                Math.Abs((minorBounds.Top + minorBounds.Bottom) - (saveBounds.Top + saveBounds.Bottom)) <= 2 &&
                saveBounds.Top == closeBounds.Top && saveBounds.Right < closeBounds.Left,
                $"The editor actions share an aligned row at {editor.Size}: {minorBounds}, {reviewBounds}, {saveBounds}, {closeBounds}.");
            Rectangle sourceBounds = source.RectangleToScreen(source.ClientRectangle);
            Rectangle summaryBounds = summary.RectangleToScreen(summary.ClientRectangle);
            Rectangle quickBounds = quick.RectangleToScreen(quick.ClientRectangle);
            Require(lineNumbers.Right == source.Left && lineNumbers.Height == source.Height &&
                sourceBounds.Top < sourceBounds.Bottom && sourceBounds.Bottom < summaryBounds.Top &&
                summaryBounds.Bottom <= quickBounds.Top && quickBounds.Bottom <= minorBounds.Top && summaryBounds.Width >= sourceBounds.Width &&
                quick.Controls.OfType<Button>().All(button => button.Right <= quick.ClientSize.Width),
                "The editing area, summary and actions stay separate at both sizes.");
        }

        using var projects = new SiteManager();
        PrepareWindow(projects);
        var grid = Field<DataGridView>(projects, "projectGrid");
        var closeProjects = Field<Button>(projects, "cancelbutton");
        var add = Field<Button>(projects, "addProjectButton");
        foreach (Size size in new[] { projects.Size, projects.MinimumSize })
        {
            projects.Size = size;
            projects.PerformLayout();
            CheckResizeBorders(projects);
            Require(grid.Columns.Count == 2 && grid.Dock == DockStyle.Fill &&
                !grid.RowHeadersVisible && grid.CellBorderStyle == DataGridViewCellBorderStyle.SingleHorizontal &&
                ScreenBounds(add).Bottom < ScreenBounds(grid).Top && ScreenBounds(grid).Bottom < ScreenBounds(closeProjects).Top,
                "The project table fills the space between the list and dialog actions.");
        }
        TestProjectGridEditing();
        Console.WriteLine($"Editor and project manager layout passed at {editor.DeviceDpi} DPI, with native resizing on all sides.");
    }

    private static void TestProjectGridEditing()
    {
        var savedProjects = SiteManagerClass.table;
        bool singleInstance = sweepnet.Version.single;
        try
        {
            sweepnet.Version.single = false;
            SiteManagerClass.table = new()
            {
                ["uk.wiki"] = "https://uk.wikipedia.org/",
                ["ru.wiki"] = "https://ru.wikipedia.org/"
            };
            foreach (bool dark in new[] { false, true })
            {
                DesktopTheme.SetDarkMode(dark);
                using var manager = new SiteManager("uk.wiki");
                PrepareWindow(manager);
                var grid = Field<DataGridView>(manager, "projectGrid");
                Require((string)grid[0, 0].Value == "ru.wiki" && (string)grid.CurrentRow.Cells[0].Value == "uk.wiki",
                    "Projects are sorted by name and the current wiki is selected.");
                Field<Button>(manager, "addProjectButton").PerformClick();
                Require(grid.Rows.Count == 3 && grid.CurrentCell.ColumnIndex == 0 &&
                    grid.EditingControl is TextBox && grid.IsCurrentCellInEditMode,
                    "Adding a project opens the name cell for editing.");
                ((TextBox)grid.EditingControl).Text = "test.wiki";
                Require(grid.EndEdit(), "The inline project name is committed to the row.");
                grid.CurrentCell = grid[1, 2];
                grid.BeginEdit(selectAll: false);
                ((TextBox)grid.EditingControl).Text = "https://wiki.example.test/custom/api.php";
                if (!SystemInformation.HighContrast)
                    Require(grid.EditingControl.BackColor == DesktopTheme.Field &&
                        grid.AlternatingRowsDefaultCellStyle.BackColor != grid.DefaultCellStyle.BackColor,
                        $"The grid and the active editor use the current theme ({dark}): " +
                        $"{grid.EditingControl.BackColor}/{DesktopTheme.Field}, " +
                        $"{grid.AlternatingRowsDefaultCellStyle.BackColor}/{grid.DefaultCellStyle.BackColor}.");
                if (dark)
                {
                    Field<Button>(manager, "savebutton").PerformClick();
                    Require(manager.DialogResult == DialogResult.OK && SiteManagerClass.table.Count == 3 &&
                        (string)SiteManagerClass.table["test.wiki"] == "https://wiki.example.test/custom/api.php",
                        "Saving applies the edited row and keeps the existing project URLs.");
                }
                else
                {
                    manager.Close();
                    Require(SiteManagerClass.table.Count == 2, "Closing leaves edits out of the project list.");
                }
            }
        }
        finally
        {
            SiteManagerClass.table = savedProjects;
            sweepnet.Version.single = singleInstance;
            DesktopTheme.SetDarkMode(false);
        }
    }

    private static void TestUi(MediaWikiSite site)
    {
        var flags = BindingFlags.Static | BindingFlags.Public;
        Assembly app = typeof(MainForm).Assembly;
        Type options = app.GetType("sweepnet.Options");
        options.GetMethod("LoadOptions", flags).Invoke(null, null);
        i18n.LoadLanguage("ru");

        site.HasReviewRight = true; // Exercise the toolbar for a patroller while live API access stays read-only.
        using var form = new MainForm(new CoreOperations { mysite = site, domain = site.SiteRoot });
        form.Shown += (_, _) =>
        {
            Require(form.Text == "Sweep-Net " + sweepnet.Version.GetVersion(), "The main window displays the release version");
            var lookup = Field<PageLookupButton>(form, "open_page_button");
            var feedSettings = Field<Button>(form, "feedSettings");
            var pixels = new Rectangle(Point.Empty, feedSettings.Size);
            using var guided = new Bitmap(pixels.Width, pixels.Height);
            using var ordinary = new Bitmap(pixels.Width, pixels.Height);
            feedSettings.DrawToBitmap(guided, pixels);
            Require(lookup.Guided, "The empty workspace guides to both ways of opening a page.");
            form.SwitchListbox(false);
            Require(lookup.Guided, "When the feed is hidden, the empty workspace guides to opening a page.");
            form.current_revision = new Element();
            form.ActivateAll();
            Require(!lookup.Guided, "The empty-state guidance disappears after opening an article.");
            form.current_revision = null;
            form.SwitchListbox(true);
            form.current_revision = new Element();
            feedSettings.DrawToBitmap(ordinary, pixels);
            form.current_revision = null;
            Require(guided.GetPixel(1, pixels.Height / 2) != ordinary.GetPixel(1, pixels.Height / 2) &&
                guided.GetPixel(pixels.Width / 4, pixels.Height / 2) == ordinary.GetPixel(pixels.Width / 4, pixels.Height / 2),
                "Feed guidance adds an external glow while keeping the button fill.");
            var menus = Field<MenuStrip>(form, "main_menu").Items.OfType<ToolStripMenuItem>().ToArray();
            Require(menus.Select(menu => menu.Text).SequenceEqual(["Программа", "Информация"]) &&
                menus[0].DropDownItems.OfType<ToolStripMenuItem>().Select(item => item.Text)
                    .SequenceEqual(["Настройки", "Сменить учётную запись", "Выход"]) &&
                menus[1].DropDownItems.OfType<ToolStripMenuItem>().Select(item => item.Text)
                    .SequenceEqual(["Проверить новую версию", "Правки с меткой Sweep-Net", "Журнал патрулирования", "О программе"]),
                "The Russian Wikipedia workspace groups settings and information in separate menus.");
        };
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
                var feedStatus = Field<Label>(form, "feedStatus");
                Control footer = feedStatus.Parent;
                Require(surface.Height >= workspace.Height * 0.72 && surface.Bottom == surface.Parent.ClientSize.Height &&
                    sidebar.Bottom == footer.Top && footer.Bottom == sidebar.Parent.ClientSize.Height &&
                    Field<Label>(form, "feedOverview").Bottom == footer.ClientSize.Height &&
                    toolbar.Parent.Parent.RectangleToScreen(toolbar.Parent.Parent.ClientRectangle).Bottom ==
                        surface.PointToScreen(Point.Empty).Y &&
                    review.Width >= 37 && review.Height >= 34 &&
                    toolbar.Items.OfType<ToolStripLabel>().Count() == 0 &&
                    !Field<ToolStrip>(form, "revs_tool_panel").Visible,
                    $"Workspace is compressed at {form.DeviceDpi} DPI: diff {surface.Size}, list {sidebar.Size}, workspace {workspace.Size}, button {review.Size}.");
                CheckCommandLayout(form, toolbar, sidebar);
                Point reviewPosition = review.Bounds.Location;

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
                var menu = Field<MenuStrip>(form, "main_menu").Items.OfType<ToolStripMenuItem>().First();
                menu.ShowDropDown();
                Require(menu.DropDown.Visible, "The application menu opens before testing a click on the viewer.");
                await (Task<string>)evaluate.Invoke(viewer, ["document.body.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }))"]);
                for (int attempt = 0; menu.DropDown.Visible && attempt < 20; attempt++)
                    await Task.Delay(25);
                Require(!menu.DropDown.Visible, "Clicking in the WebView2 workspace closes the open menu.");
                Require(contentHeight >= 250, $"WebView2 viewport is only {contentHeight} CSS pixels tall");
                Require(await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                    Boolean(document.querySelector('.sweep-summary h1')?.textContent.trim() &&
                        document.querySelector('.sweep-summary .sweep-size')?.textContent.includes('байт') &&
                        getComputedStyle(document.body).paddingTop === '2px' &&
                        !document.querySelector('.sweep-summary').textContent.includes('О правках'))
                    """ }) == "true", "The summary contains the title and size without a redundant heading");
                await CheckEditorTableAsync(form, surface, viewer, evaluate);
                Require(reviewPosition == review.Bounds.Location, "Editor details never move the actions");
                int summaryGap = surface.PointToScreen(Point.Empty).Y - toolbar.PointToScreen(new Point(0, toolbar.Height - 2)).Y +
                    surface.LogicalToDeviceUnits(2);
                var actionGrip = toolbar.Parent.Parent.Controls["actionGrip"];
                int gripHeight = actionGrip.Height;
                int actionCenter = actionGrip.PointToScreen(new Point(actionGrip.Width / 2, 0)).X;
                string offset = await (Task<string>)evaluate.Invoke(viewer, ["""
                    (() => {
                        const rect = document.querySelector('.sweep-comments-grip').getBoundingClientRect();
                        return Math.round((rect.left + rect.width / 2) * devicePixelRatio);
                    })()
                    """]);
                Require(Math.Abs(surface.PointToScreen(Point.Empty).X + int.Parse(offset) - actionCenter) <= 2,
                    $"Both grips share the same axis: action {actionCenter}, summary offset {offset}.");

                Require(summaryGap - gripHeight >= 3 && summaryGap - gripHeight <= 7, $"The title card has a small gap below review actions ({summaryGap}px).");
                await CheckThemeAsync(form, sidebar, viewer, evaluate);
                await CheckDiffViewButtonsAsync(form, viewer, evaluate);
                await CheckMainDraftNavigationAsync(form, surface, viewer, evaluate);
                await CheckRevisionModeAsync(form, site, viewer, evaluate);
                await CheckFeedSelectionAsync(form, viewer, evaluate);
                await CheckManualPageAsync(form);
                await CheckMovedParagraphAsync(site, surface, viewer, evaluate);
                await CheckPreviewImageAsync(site, surface, viewer, evaluate);
                await CheckDarkPreviewAsync(surface, viewer, evaluate);
                CheckCompactLayout(form, toolbar, sidebar);
                string originalBuffer = Options.GetOption("buff1");
                using (var settings = new SettingsForm())
                    RequireEscapeCloses(settings, form, () => Field<TextBox>(settings, "buff1").Text = "9999");
                Require(Options.GetOption("buff1") == originalBuffer, "Escape leaves unapplied settings unsaved");
                Console.WriteLine($"UI passed at {form.DeviceDpi} DPI: {contentHeight} CSS-pixel viewport, {summaryGap}px summary gap, centered feed icons, metadata toggles, row hover and click stability, revision mode, thumbnails and diff markup.");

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
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void TestReadOnlyWorkspace()
    {
        using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", new UndoCommentFixture());
        site.Discover();
        using var form = new MainForm(new CoreOperations { mysite = site, domain = site.SiteRoot });
        try
        {
            form.ActivateAll();
            Require(new[] { "review_button", "cancel_button", "reject_button", "p_review", "edit_page_button", "edit_inside_wikipedia" }
                    .All(name => !Field<ToolStripButton>(form, name).Enabled) &&
                new[] { "d_diff", "d_view", "next_article_button", "open_page_button" }
                    .All(name => Field<ToolStripButton>(form, name).Enabled) && Field<Button>(form, "feedRestart").Enabled,
                "The read-only workspace keeps browsing and feed controls enabled and disables write commands.");
            Require(Field<MenuStrip>(form, "main_menu").Items.OfType<ToolbarBadge>()
                .Any(label => label.Available && label.Text == "Только чтение · нет прав патрулирования" &&
                    label.ToolTipText == Field<ToolStripButton>(form, "review_button").ToolTipText && label.ToolTipText.Length > 0),
                "The workspace explains why write actions are disabled.");
            var page = new Element { title = "Read-only fixture", curr_id = 101, stable_id = 91 };
            form.current_revision = page;
            form.DoReviewArticle(true);
            form.DoRevertArticle();
            form.DoCancelInArticle();
            form.DoEditArticle();
            Require(ReferenceEquals(form.current_revision, page), "Write commands do not act or advance the read-only workspace.");
        }
        finally
        {
            form.ClosingForm();
        }
        Console.WriteLine("Read-only workspace passed: keep browsing enabled, explain disabled actions, and guard write commands.");
    }

    private static void TestUndoCommentUi()
    {
        var fixture = new UndoCommentFixture();
        using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", fixture);
        site.Discover();
        site.HasReviewRight = true;
        var core = new CoreOperations { mysite = site, domain = site.SiteRoot };
        using var form = new MainForm(core);
        typeof(MainForm).GetField("startc_showed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(form, true);
        StreamConfig.SetOption("mode", 3);
        PrepareWindow(form);
        foreach (Size size in new[] { new Size(1440, 790), form.MinimumSize })
        {
            form.Size = size;
            form.PerformLayout();
            RequireClickableDiffButtons(form);
        }
        form.current_revision = new Element { title = "Undo fixture", curr_id = 101, stable_id = 91 };
        using var submit = new System.Windows.Forms.Timer { Interval = 40 };
        bool multilineLayout = false;
        string dimensions = "";
        submit.Tick += (_, _) =>
        {
            if (Application.OpenForms.OfType<TextInputForm>().FirstOrDefault() is not { } dialog)
                return;
            submit.Stop();
            TextBox field = Field<TextBox>(dialog, "textBox1");
            multilineLayout = field.Multiline && field.WordWrap && field.Height >= dialog.LogicalToDeviceUnits(100) &&
                field.Text.Length == 0 && field.AccessibleName == "Возвращение к версии 91" &&
                ((Button)dialog.AcceptButton).Enabled && dialog.ClientSize.Width >= dialog.LogicalToDeviceUnits(520);
            dimensions = $"DPI {dialog.DeviceDpi}, client {dialog.ClientSize}, field {field.Size}, initial '{field.Text}'";
            field.Text = "Проверка\r\nкомментария";
            var quick = field.Parent.Controls.OfType<FlowLayoutPanel>().Single(row => row.AccessibleName == "Быстрые описания");
            quick.Controls.OfType<Button>().Single(button => button.Text == "Без источника").PerformClick();
            multilineLayout &= quick.Controls.Count == 12 && quick.Bottom < ((Control)dialog.AcceptButton).Parent.Top;
            dialog.DialogResult = DialogResult.OK;
        };
        submit.Start();
        form.DoCancelInArticle();
        bool received = fixture.Summary.Task.Wait(TimeSpan.FromSeconds(5));
        Require(received && multilineLayout &&
            fixture.Summary.Task.Result == "Возвращение к версии 91: Проверка комментария, изменения без источников",
            $"The undo dialog sends the typed summary with a separate change tag. Layout: {dimensions}. " +
            $"Summary: {(received ? fixture.Summary.Task.Result : "(no request)")}");
        Require(fixture.Reviewed.Task.Wait(TimeSpan.FromSeconds(5)) && fixture.Reviewed.Task.Result,
            "The successful mock undo is reviewed");
        form.Close();
        Console.WriteLine("Undo comment passed in the workspace: multiline input, correct target, and the separate change tag through the test API.");
    }

    private static void TestTechnicalFeedTimeout()
    {
        int mode = StreamConfig.GetMode();
        int source = StreamConfig.GetSubmode_1();
        string direction = StreamConfig.GetOption("dir");
        var rules = StreamConfig.TechnicalEditFilter;
        var fixture = new BatchMarkupFixture(timeOutOnFirstHistory: true);
        using var site = new MediaWikiSite("https://test.invalid/w/api.php", fixture);
        site.Discover();
        var core = new CoreOperations { mysite = site, domain = site.SiteRoot };
        using var form = new MainForm(core);
        typeof(MainForm).GetField("startc_showed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(form, true);
        PrepareWindow(form);
        try
        {
            StreamConfig.SetOption("mode", (int)WorkMode.DatedArticles);
            StreamConfig.SetOption("smode_1", StreamConfig.PendingMarkupAddition);
            StreamConfig.SetOption("dir", 1);
            StreamConfig.TechnicalEditFilter = new(TechnicalChange.Symbols, 1, 2);
            form.Start_Work();
            WaitForFeedRequest();
            Require(!core.Update(), "The stalled feed waits for a retry instead of making automatic repeat requests.");
            form.CheckEvents();
            var status = Field<Label>(form, "feedStatus");
            Require(!Field<SplitContainer>(form, "splitContainer2").Panel2Collapsed &&
                status.Text.StartsWith("Вики не ответила", StringComparison.Ordinal) &&
                Field<ToolTip>(form, "feedHints").GetToolTip(status).Contains("не ответила вовремя") &&
                Field<Button>(form, "feedSettings").Enabled && Field<Button>(form, "feedRestart").Enabled,
                "A real filter timeout keeps the sidebar and its settings and retry controls visible.");
            Field<Button>(form, "feedRestart").PerformClick();
            WaitForFeedRequest();
            form.CheckEvents();
            Require(fixture.FeedCalls == 2 && fixture.Order == "older" &&
                !Field<SplitContainer>(form, "splitContainer2").Panel2Collapsed &&
                !status.Text.StartsWith("Вики не ответила", StringComparison.Ordinal),
                "Retry reads the failed feed batch again and clears the error status.");
            Console.WriteLine("Technical feed timeout passed: Russian error status, sidebar kept open, failed request retried.");
        }
        finally
        {
            form.ClosingForm();
            StreamConfig.SetOption("mode", mode);
            StreamConfig.SetOption("smode_1", source);
            StreamConfig.SetOption("dir", direction);
            StreamConfig.TechnicalEditFilter = rules;
        }

        void WaitForFeedRequest()
        {
            Require(SpinWait.SpinUntil(() => !core.updating, TimeSpan.FromSeconds(4)), "The synthetic feed request finished.");
        }
    }

    private static void TestTechnicalFeedProgress()
    {
        int mode = StreamConfig.GetMode();
        int source = StreamConfig.GetSubmode_1();
        string direction = StreamConfig.GetOption("dir");
        var fixture = new TechnicalSearchFixture();
        using var site = new MediaWikiSite("https://test.invalid/w/api.php", fixture);
        site.Discover();
        var core = new CoreOperations { mysite = site, domain = site.SiteRoot };
        using var form = new MainForm(core);
        typeof(MainForm).GetField("startc_showed", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(form, true);
        PrepareWindow(form);
        try
        {
            StreamConfig.SetOption("mode", (int)WorkMode.DatedArticles);
            StreamConfig.SetOption("smode_1", StreamConfig.PendingMarkupAddition);
            StreamConfig.SetOption("dir", 0);
            form.Start_Work();
            WaitUntil(() => fixture.Entered.Task.IsCompleted);
            form.CheckEvents();
            var status = Field<Label>(form, "feedStatus");
            var more = Field<Button>(form, "reload");
            var overview = Field<Label>(form, "feedOverview");
            Require(status.Text.Contains("Проверяем страницы") && status.Text.Contains("обработано 0") &&
                overview.Text.Contains("Загружено 0 из 0") && !more.Enabled,
                "The empty sidebar shows a batch being checked before any results arrive.");

            fixture.Release.TrySetResult();
            WaitUntil(() => !core.updating);
            form.CheckEvents();
            int limit = CoreOperations.TechnicalSearchBatchLimit;
            var sidebar = Field<FeedListBox>(form, "listbox");
            Require(core.FeedScan is { Stage: FeedScanStage.Paused } scan && scan.Examined == limit &&
                status.Text.Contains("новых совпадений нет") && more.Enabled && !core.Update() &&
                sidebar.Items.Count == 0 && sidebar.Bottom == status.Parent.Top &&
                overview.Top >= status.Bottom && Field<ToolTip>(form, "feedHints").GetToolTip(more).Contains("35"),
                "The empty search pauses after a bounded scan and offers to continue.");

            var progress = typeof(CoreOperations).GetField("feedScan", BindingFlags.Instance | BindingFlags.NonPublic);
            progress.SetValue(core, core.FeedScan with { Stage = FeedScanStage.Found });
            core.list.list.AddRange(Enumerable.Range(0, 8).Select(i => new Element { title = $"Ready {i}", loaded = true }));
            form.CheckEvents();
            Require(!core.updating && more.Enabled && status.Text.Contains("Запас пополнен"),
                "A full technical queue allows manual continuation.");
            core.list.list.RemoveRange(3, 5);
            form.CheckEvents();
            WaitUntil(() => !core.updating);
            form.CheckEvents();
            Require(core.FeedScan.Stage == FeedScanStage.Exhausted && fixture.Cursors.Count == limit + 1,
                "Three remaining results trigger automatic continuation without navigation.");
            core.list.list.Clear();
            form.Stop_Work();
            fixture.Cursors.Clear();
            form.Start_Work();
            WaitUntil(() => !core.updating);
            form.CheckEvents();
            more.PerformClick();
            WaitUntil(() => !core.updating);
            form.CheckEvents();
            Require(core.FeedScan is { Stage: FeedScanStage.Exhausted } end && end.Examined == limit + 1 &&
                status.Text.Contains("Поиск завершён") && status.Text.Contains($"{limit + 1} из {limit + 1}") && !more.Enabled &&
                fixture.Cursors.SequenceEqual(Enumerable.Range(0, limit + 1)),
                "Continuing preserves the cursor and count, then distinguishes a fully exhausted source.");
            core.list.list.AddRange([new Element { title = "Проверенная", reviewed = true, showed = true, loaded = true },
                new Element { title = "Непроверенная", loaded = true }]);
            form.DoListTick();
            Require(overview.Text.Contains("Загружено 2 из 2") && !overview.Text.Contains("Отпатрулировано") &&
                Field<ToolStripLabel>(form, "reviewedCount").ToolTipText.Contains("Просмотрено 1 · Отпатрулировано 1") &&
                overview.Bottom == status.Parent.ClientSize.Height && sidebar.Bottom == status.Parent.Top,
                "The footer shows current feed totals beneath the scan status without overlap.");
            core.list.list.Clear();
            core.list.list.AddRange(Enumerable.Range(0, 20).Select(i =>
                new Element { title = $"Page {i}", loaded = i < 6, showed = i == 0 }));
            typeof(CoreOperations).GetField("feedScan", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(core, new FeedScanProgress(FeedScanStage.Found, 400));
            form.DoListTick();
            Require(status.Text.Contains("обработано 400") && overview.Text.Contains("Загружено 6 из 20 · В очереди 14") &&
                status.Height <= status.Font.Height + 6 && overview.Height <= overview.Font.Height * 2 + 10,
                $"Compact footer at {form.DeviceDpi} DPI, width {status.Width}: {status.Height} {status.Text}, {overview.Height} {overview.Text}");
            core.list.list[6].loaded = true;
            form.DoListTick();
            Require(overview.Text.Contains("Загружено 7 из 20 · В очереди 13") &&
                Field<ToolStripLabel>(form, "viewedCount").ToolTipText.Contains("Просмотрено 1 · Отпатрулировано 0"),
                "Loading advances independently of viewing and reviewing.");
            Console.WriteLine("Technical feed progress passed: candidate counts, pause, cursor continuation and exhaustion.");
        }
        finally
        {
            fixture.Release.TrySetResult();
            form.ClosingForm();
            StreamConfig.SetOption("mode", mode);
            StreamConfig.SetOption("smode_1", source);
            StreamConfig.SetOption("dir", direction);
        }

        static void WaitUntil(Func<bool> ready) =>
            Require(SpinWait.SpinUntil(ready, TimeSpan.FromSeconds(4)), "The synthetic search did not reach the expected stage.");
    }

    private sealed class TechnicalSearchFixture : HttpMessageHandler
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly List<int> Cursors = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var data = HttpUtility.ParseQueryString(request.RequestUri.Query);
            string response;
            if (data["meta"] == "siteinfo")
                response = "<query><general/></query>";
            else if (data["list"] == "oldreviewedpages")
            {
                Require(data["ordir"] == "newer", "The oldest-first filter starts at the old end of the source.");
                int cursor = int.TryParse(data["orcontinue"], out int page) ? page : 0;
                Cursors.Add(cursor);
                string continuation = cursor < CoreOperations.TechnicalSearchBatchLimit
                    ? $"<continue orcontinue='{cursor + 1}'/>" : "";
                response = continuation + "<query><oldreviewedpages><p pageid='10' title='Fixture' ns='0' " +
                    "revid='300' stable_revid='100'/></oldreviewedpages></query>";
            }
            else if (data["revids"] == "300" && data["rvprop"] == "ids")
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(cancellation);
                response = "<query><pages><page><revisions><rev revid='300' parentid='200'/></revisions></page></pages></query>";
            }
            else throw new InvalidOperationException("Unexpected technical search fixture request.");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") };
        }
    }


    private sealed class UndoCommentFixture : HttpMessageHandler
    {
        public readonly TaskCompletionSource<string> Summary = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<bool> Reviewed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var data = HttpUtility.ParseQueryString(request.Method == HttpMethod.Post
                ? await request.Content.ReadAsStringAsync(cancellation) : request.RequestUri.Query);
            string response = data["action"] switch
            {
                "edit" => SaveUndo(data),
                "review" => ReviewUndo(data),
                "query" when data["meta"] == "siteinfo" => "<query><general/></query>",
                "query" when data["meta"] == "tokens" => "<query><tokens csrftoken='test'/></query>",
                _ => "<query><pages><page title='Undo fixture'><revisions><rev revid='101'>" +
                    "<slots><slot role='main'>Original</slot></slots></rev></revisions></page></pages></query>"
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<api>" + response + "</api>") };
        }

        private string SaveUndo(NameValueCollection data)
        {
            Summary.SetResult(data["baserevid"] == "101" && data["undo"] == "101" && data["undoafter"] == "91" &&
                data["tags"] == "sweep-net"
                ? data["summary"] : null);
            return "<edit result='Success' newrevid='102'/>";
        }

        private string ReviewUndo(NameValueCollection data)
        {
            Reviewed.SetResult(data["revid"] == "102");
            return "<review result='Success'/>";
        }
    }

    private static void TestDiffEditingUi()
    {
        const string title = "Line edit fixture";
        string[] lines = Enumerable.Range(1, 84).Select(number => "Line " + number).ToArray();
        lines[^1] += " https://example.invalid/" + string.Concat(Enumerable.Repeat("%D0%90", 90)) + "?x=1&y=2";
        string[] firstSave = (string[])lines.Clone();
        firstSave[0] = "Edited start\nExtra line";
        string[] groupedSave = (string[])firstSave.Clone();
        groupedSave[39] = "Edited middle";
        groupedSave[^1] = "Deep & improved";
        var fixture = new LineEditFixture(title, string.Join("\n", lines),
            string.Join("\n", firstSave), string.Join("\n", groupedSave));
        using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php", fixture);
        site.Discover();
        site.HasReviewRight = true;
        var core = new CoreOperations { mysite = site };
        var article = new Element { title = title };
        article.FinishStart(site);
        article.curr_id = 101;
        using var form = new Form { ClientSize = new Size(620, 440), Opacity = 0, ShowInTaskbar = false };
        var surface = new DiffSurface { Dock = DockStyle.Fill };
        form.Controls.Add(surface);
        var diffEditor = new DiffEditor(core);
        string html = "<tr><td class='diff-lineno' colspan='2'>Line 1:</td><td class='diff-lineno' colspan='2'>Line 1:</td></tr>" +
            string.Concat(lines.Select((line, index) =>
                (index == 0 ? "<tr><td></td><td class='diff-deletedline diff-side-deleted'><div>Other <del>side</del></div></td><td></td>"
                    : "<tr><td></td><td class='diff-context diff-side-deleted'><div>Other side</div></td><td></td>") +
                $"<td class='{(index == 0 || index == 39 || index == lines.Length - 1 ? "diff-addedline" : "diff-context")} diff-side-added'>" +
                (index == 0 ? "<div><ins class='diffchange'>Line</ins><ins class='diffchange'> </ins>1</div>"
                    : $"<div>{HttpUtility.HtmlEncode(line)}</div>") +
                "</td></tr>"));
        diffEditor.Initialize(DiffEditor.SplitIntoPieces(ref html), article, surface);
        surface.DocumentText = "<html><head><style>div{float:left;word-wrap:break-word}</style></head><body>" +
            "<table class='sweep-diff'><colgroup><col class='sweep-marker'><col><col class='sweep-marker'><col></colgroup>" +
            html + "</table></body></html>";
        surface.DocumentReady += (_, _) => diffEditor.OnDocumentReady();
        surface.EditRequested += diffEditor.Apply;
        var browser = surface.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().Single();
        using var accept = new System.Windows.Forms.Timer { Interval = 40 };
        DialogResult summaryOutcome = DialogResult.Cancel;
        int summaries = 0;
        bool localizedSummary = true;
        accept.Tick += (_, _) =>
        {
            if (Application.OpenForms.OfType<TextInputForm>().FirstOrDefault() is not { } summary)
                return;
            summaries++;
            var field = Field<TextBox>(summary, "textBox1");
            localizedSummary &= summary.Text == "Введите описание правки" &&
                ((Button)summary.AcceptButton).Text == "Сохранить страницу" &&
                ((Button)summary.AcceptButton).Enabled && field.Text.Length == 0;
            field.Text = "Test summary";
            summary.DialogResult = summaryOutcome;
        };
        Exception failure = null;
        form.Shown += async (_, _) =>
        {
            try
            {
                await surface.InitializeAsync();
                await WaitFor("document.documentElement.classList.contains('sweep-editable')");
                await browser.ExecuteScriptAsync("""
                    window.pencil = id => document.querySelector('[data-sweep-edit="' + id + '"]');
                    window.editor = id => document.querySelector('[data-sweep-piece="' + id + '"]');
                    window.text = (id, value) => {
                        editor(id).value = value;
                        editor(id).dispatchEvent(new Event('input'));
                    };
                    window.save = () => document.querySelector('.sweep-draft-save');
                    window.minor = () => document.querySelector('.sweep-draft-actions input');
                    window.rowButton = (id, kind) => editor(id).parentElement.querySelector('.sweep-line-' + kind);
                    """);
                surface.SetDiffView(DiffView.Wiki);
                await WaitFor("""
                    getComputedStyle(document.querySelector('.diff-addedline')).backgroundColor === 'rgba(0, 0, 0, 0)' &&
                    getComputedStyle(document.querySelector('.diff-addedline ins')).backgroundColor !== 'rgba(0, 0, 0, 0)'
                    """);
                surface.SetDiffView(DiffView.Inline);
                await WaitFor("""
                    pencil(1).closest('td').getBoundingClientRect().top >=
                        document.querySelector('.diff-deletedline').getBoundingClientRect().bottom
                    """);
                surface.SetDiffView(DiffView.Color);
                await WaitFor("""
                    document.documentElement.dataset.sweepDiff === 'color' && ['ins', 'del'].every(tag => {
                        const style = getComputedStyle(document.querySelector('.sweep-diff ' + tag));
                        return style.textDecorationLine === 'none' && style.backgroundImage === 'none' &&
                            style.boxShadow === 'none' && style.backgroundColor !== 'rgba(0, 0, 0, 0)';
                    })
                    """);
                Require(await browser.ExecuteScriptAsync("""
                    (() => {
                        const right = pencil(3).closest('td');
                        const left = right.parentElement.children[1];
                        const range = document.createRange();
                        range.selectNodeContents(right.querySelector('.sweep-line-source > div'));
                        const fragments = [...range.getClientRects()];
                        return Math.abs(left.clientWidth - right.clientWidth) <= 1 &&
                            right.getBoundingClientRect().right <= innerWidth && fragments.length > 3 &&
                            fragments.every(part => part.right <= right.getBoundingClientRect().right);
                    })()
                    """) == "true", "Long encoded URLs wrap inside their diff column");
                await browser.ExecuteScriptAsync("""
                    pencil(3).scrollIntoView({block: 'end'});
                    window.originalHeight = pencil(3).closest('td').querySelector('.sweep-line-source').offsetHeight;
                    pencil(3).click();
                    """);
                string originalLine = System.Text.Json.JsonSerializer.Serialize(lines[^1]);
                await WaitFor($$"""
                    pencil(3).title === 'Редактировать строку' && editor(3).value === {{originalLine}} &&
                    save().disabled && rowButton(3, 'save').disabled &&
                    getComputedStyle(editor(3)).paddingTop === '5px' &&
                    editor(3).getBoundingClientRect().right <= rowButton(3, 'stage').getBoundingClientRect().left &&
                    Math.abs(editor(3).offsetHeight - originalHeight) <= 10 &&
                    rowButton(3, 'save').getBoundingClientRect().bottom <= innerHeight + 1 && scrollY > innerHeight
                    """);
                await browser.ExecuteScriptAsync("""
                    text(3, 'discard this');
                    editor(3).dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
                    """);
                await WaitFor("!editor(3) && pencil(3).offsetWidth > 0 && save().disabled");
                await browser.ExecuteScriptAsync("""
                    pencil(2).click();
                    text(2, 'Edited middle');
                    rowButton(2, 'stage').click();
                    pencil(3).click();
                    text(3, 'Deep & improved');
                    rowButton(3, 'stage').click();
                    window.scrollTo(0, document.body.scrollHeight);
                    save().click();
                    """);
                accept.Start();
                await WaitFor("!save().disabled && pencil(3).closest('td').classList.contains('sweep-line-staged')", () => summaries == 1);
                Size compactSize = form.ClientSize;
                form.ClientSize = form.LogicalToDeviceUnits(new Size(960, 440));
                await WaitFor("innerWidth > 850");
                Require(await browser.ExecuteScriptAsync("""
                    (() => {
                        const actions = document.querySelector('.sweep-draft-actions');
                        const diff = document.querySelector('.sweep-diff').getBoundingClientRect();
                        const bounds = actions.getBoundingClientRect();
                        return bounds.width < diff.width - 100 &&
                            Math.abs((bounds.left + bounds.right) / 2 - (diff.left + diff.right) / 2) < 2;
                    })()
                    """) == "true", "The bulk draft actions stay centered on a wide diff with legacy floating styles.");
                form.ClientSize = compactSize;
                Require(fixture.Submissions == 0, "Cancelling the summary keeps the draft and sends no edit");
                surface.SetDiffView(DiffView.Inline);
                await WaitFor("document.documentElement.dataset.sweepDiff === 'inline' && !save().disabled");
                surface.SetDiffView(DiffView.Color);
                await WaitFor("document.documentElement.dataset.sweepDiff === 'color' && !save().disabled");
                Require(!diffEditor.CanLeave(), "Navigation is blocked by the draft");
                await WaitFor("document.activeElement === save() && save().getBoundingClientRect().top >= 0");
                DesktopTheme.IsDark = true;
                surface.ApplyTheme();
                await WaitFor("document.documentElement.dataset.sweepTheme === 'dark' && !save().disabled");
                Require(await browser.ExecuteScriptAsync("""
                    (() => {
                        const row = document.querySelector('.diff-deletedline');
                        const marks = [row.querySelector('del'), document.querySelector('ins:not(.sweep-whitespace)'),
                            document.querySelector('ins.sweep-whitespace')].map(node => getComputedStyle(node));
                        return getComputedStyle(row).backgroundColor === 'rgb(64, 42, 54)' &&
                            marks[0].backgroundColor === 'rgb(121, 61, 80)' &&
                            marks[1].backgroundColor === 'rgb(64, 115, 84)' &&
                            marks[2].backgroundColor === 'rgb(146, 213, 167)' &&
                            marks.every(style => style.textDecorationLine === 'none' &&
                                style.backgroundImage === 'none' && style.boxShadow === 'none');
                    })()
                    """) == "true", "The dark colored diff uses distinct solid fills for deletions, additions and whitespace");
                DesktopTheme.IsDark = false;
                surface.ApplyTheme();
                summaryOutcome = DialogResult.OK;
                await browser.ExecuteScriptAsync("""
                    pencil(1).click();
                    text(1, 'Edited start\nExtra line');
                    rowButton(1, 'save').click();
                    """);
                await WaitFor("!editor(1) && !save().disabled", () => fixture.Submissions == 1 && article.curr_id == 102);
                Require(article.RetainAfterEditOrReview && !article.reviewed,
                    "Saving a diff edit keeps the opened page and clears its previous review state.");
                Require(!diffEditor.CanLeave(showDraft: false) && summaries == 2, "A single save leaves the other drafts intact");
                await browser.ExecuteScriptAsync("minor().checked = true;");
                await browser.ExecuteScriptAsync("save().click(); save().click();");
                await WaitFor("!save().disabled && document.querySelector('.sweep-line-status').textContent.includes('Test conflict')");
                Require(fixture.Submissions == 2 && summaries == 3, "A conflict leaves both changed lines ready to retry");
                await browser.ExecuteScriptAsync("save().click()");
                await WaitFor("save().disabled && document.querySelector('.sweep-line-status').textContent.includes('успешно')",
                    () => diffEditor.CanLeave(showDraft: false));
                Require(fixture.Submissions == 3 && summaries == 4 && localizedSummary && article.curr_id == 103,
                    "Bulk save sends both remaining lines with one summary after rebasing their line numbers");
                await browser.ExecuteScriptAsync("""
                    pencil(3).click();
                    text(3, 'Discard a fresh draft');
                    document.querySelector('.sweep-draft-cancel').click();
                    """);
                await WaitFor("!editor(3) && pencil(3).closest('td').textContent.includes('Deep & improved')",
                    () => diffEditor.CanLeave(showDraft: false));
                Console.WriteLine("Inline editing passed in WebView2: line height, local draft, single save, bulk save, conflict retry, and navigation guard.");
            }
            catch (Exception error)
            {
                failure = error;
            }
            finally
            {
                accept.Stop();
                form.Close();
            }
        };
        Application.Run(form);
        core.dc.Stop();
        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();

        async Task WaitFor(string condition, Func<bool> ready = null)
        {
            for (int attempt = 0; attempt < 80; attempt++)
            {
                if ((ready == null || ready()) && await browser.ExecuteScriptAsync("Boolean(" + condition + ")") == "true")
                    return;
                await Task.Delay(50);
            }
            string state = await browser.ExecuteScriptAsync("""
                ({ title: window.pencil?.(2)?.title, line: window.editor?.(2)?.value,
                   save: window.save?.()?.disabled, bottom: window.save?.()?.getBoundingClientRect().bottom,
                   scroll: scrollY, height: innerHeight, status: document.querySelector('.sweep-line-status')?.textContent })
                """);
            throw new Exception("Inline editor check failed: " + condition + "\n" + state);
        }
    }

    private sealed class LineEditFixture(string title, string original, string single, string grouped) : HttpMessageHandler
    {
        private int submissions;
        public int Submissions => Volatile.Read(ref submissions);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            NameValueCollection data = HttpUtility.ParseQueryString(request.Method == HttpMethod.Post
                ? await request.Content.ReadAsStringAsync(cancellation) : request.RequestUri.Query);
            XElement response;
            if (data["action"] == "edit")
            {
                bool firstEdit = submissions == 0;
                Require(data["title"] == title && data["baserevid"] == (firstEdit ? "101" : "102") &&
                    data["text"] == (firstEdit ? single : grouped) &&
                    data["summary"] == "Test summary" && data["tags"] == "sweep-net" &&
                    (data["minor"] == "1") != firstEdit,
                    $"Inline edit request mismatch: title={data["title"]}, base={data["baserevid"]}, minor={data["minor"]}, " +
                    $"summary={data["summary"]}, text matches={data["text"] == (firstEdit ? single : grouped)}.");
                response = Interlocked.Increment(ref submissions) switch
                {
                    1 => XElement.Parse("<edit result='Success' newrevid='102'/>"),
                    2 => XElement.Parse("<error code='editconflict' info='Test conflict'/>"),
                    _ => XElement.Parse("<edit result='Success' newrevid='103'/>")
                };
            }
            else if (data["meta"] == "tokens")
                response = XElement.Parse("<query><tokens csrftoken='test'/></query>");
            else if (data["meta"] == "siteinfo")
                response = XElement.Parse("<query><general/></query>");
            else
            {
                var revision = new XElement("rev", new XAttribute("revid", submissions == 0 ? 101 : 102),
                    new XElement("slots", new XElement("slot", new XAttribute("role", "main"), submissions == 0 ? original : single)));
                response = new XElement("query", new XElement("pages", new XElement("page", new XAttribute("title", title),
                    new XElement("revisions", revision))));
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new XElement("api", response).ToString()) };
        }
    }

    private static async Task CheckThemeAsync(MainForm form, Control sidebar, object viewer, MethodInfo evaluate)
    {
        var toggle = Field<ToolStripButton>(form, "themeToggle");
        var reviewed = Field<ToolbarBadge>(form, "reviewedCount");
        var viewed = Field<ToolbarBadge>(form, "viewedCount");
        var status = Field<Label>(form, "feedStatus");
        var sidebarButton = Field<ToolStripButton>(form, "feedVisibility");
        Require(reviewed.Text.StartsWith("Проверено ") && viewed.Text.StartsWith("Просмотрено ") &&
            status.Parent.Parent == sidebar.Parent && status.Parent.Top == sidebar.Bottom && status.Text == "Поток обновлён" &&
            !Field<Label>(form, "feedOverview").Text.Contains("Отпатрулировано") &&
            reviewed.ToolTipText.Contains("Отпатрулировано 0") &&
            !form.Controls.OfType<StatusStrip>().Any() &&
            reviewed.ToolTipText.Contains("Трафик"), "The counters have traffic hints and refresh status is under the page list.");
        CheckProgressBadges(form);
        Require(toggle.Owner == sidebarButton.Owner && toggle.Visible && sidebarButton.Visible &&
            sidebarButton.Bounds.Left - toggle.Bounds.Right is >= 0 and <= 5,
            $"The theme toggle is immediately to the left of the page list icon: {toggle.Bounds}, {sidebarButton.Bounds}.");
        if (SystemInformation.HighContrast)
            return;

        using var probeHost = new Form { Opacity = 0, ShowInTaskbar = false, ClientSize = new Size(460, 185) };
        using var scrollProbe = new FeedListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        using var revisionsProbe = new MyRevBox { Dock = DockStyle.Right, Width = 190, BorderStyle = BorderStyle.None,
            IntegralHeight = false };
        probeHost.Controls.Add(scrollProbe);
        probeHost.Controls.Add(revisionsProbe);
        scrollProbe.SetRows(Enumerable.Range(1, 30).Select(index =>
            new FeedRow(new Element { title = "Страница " + index }, new FeedState(), DateTimeOffset.UtcNow)).ToArray());
        revisionsProbe.Items.AddRange(Enumerable.Range(1, 30).Select(index => "Версия " + index).ToArray());
        probeHost.Show(form);
        foreach (ThemedListBox list in new ThemedListBox[] { scrollProbe, revisionsProbe })
        {
            list.SelectedIndex = 12;
            list.TopIndex = 10;
        }
        scrollProbe.DisplayedArticle = scrollProbe.Rows[12].Article;
        string title = await Read("document.querySelector('#sweep-title').textContent");
        toggle.PerformClick();
        try
        {
            await WaitForColor("dark", "rgb(27, 36, 50)");
            CheckProgressBadges(form);
            CheckToolStripIcons(Field<ToolStrip>(form, "pages_tool_panel"));
            Require(sidebar.BackColor == DesktopTheme.Surface &&
                Field<TableLayoutPanel>(form, "feedCard").BackColor == DesktopTheme.FeedControls &&
                toggle.AccessibleName == "Включить светлую тему" &&
                Options.GetOptionInt(Options.DarkTheme) == 1 &&
                await Read("document.querySelector('#sweep-title').textContent") == title,
                "Dark mode updates the workspace without replacing the open diff");
            using var preview = new Bitmap(scrollProbe.Width, scrollProbe.Height);
            DesktopTheme.Apply(probeHost, recolor: true);
            CheckListScrollbars(dark: true);
            scrollProbe.DrawToBitmap(preview, new Rectangle(Point.Empty, scrollProbe.Size));
            Rectangle selected = scrollProbe.GetItemRectangle(scrollProbe.SelectedIndex);
            int sample = selected.Width - scrollProbe.LogicalToDeviceUnits(18);
            Require(preview.GetPixel(sample, selected.Y + 4) != preview.GetPixel(sample, selected.Y + selected.Height - 5) &&
                preview.GetPixel(sample, selected.Y + selected.Height / 2) != DesktopTheme.Surface,
                "The selected dark feed row has a subtle gradient and stands apart from its background");
        }
        finally
        {
            toggle.PerformClick();
        }
        await WaitForColor("light", "rgb(255, 255, 255)");
        DesktopTheme.Apply(probeHost, recolor: true);
        CheckListScrollbars(dark: false);
        Require(Options.GetOptionInt(Options.DarkTheme) == 0, "Switching back saves the light preference");

        void CheckListScrollbars(bool dark)
        {
            foreach (ThemedListBox list in new ThemedListBox[] { scrollProbe, revisionsProbe })
            {
                Require(list.SelectedIndex == 12 && list.TopIndex == 10, "Theme changes preserve list selection and position.");
                int scrollWidth = list.Width - list.ClientSize.Width;
                Require(scrollWidth > 0, "The test list has a native scrollbar.");
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                    continue;
                using var image = new Bitmap(list.Width, list.Height);
                list.DrawToBitmap(image, new Rectangle(Point.Empty, list.Size));
                Color track = image.GetPixel(list.Width - scrollWidth / 2, image.Height * 3 / 4);
                Require(track.A == 255 && (dark ? track.GetBrightness() < .65f : track.GetBrightness() > .75f),
                    $"The {list.GetType().Name} scrollbar follows {(dark ? "dark" : "light")} mode ({track}).");
            }
        }

        Task<string> Read(string script) => (Task<string>)evaluate.Invoke(viewer, [script]);

        async Task WaitForColor(string mode, string color)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                if (await Read($"document.documentElement.dataset.sweepTheme === '{mode}' && " +
                    $"getComputedStyle(document.body).backgroundColor === '{color}' && " +
                    $"getComputedStyle(document.documentElement, '::-webkit-scrollbar').backgroundColor === " +
                    $"'rgb({DesktopTheme.ScrollTrack.R}, {DesktopTheme.ScrollTrack.G}, {DesktopTheme.ScrollTrack.B})'") == "true")
                    return;
                await Task.Delay(30);
            }
            throw new Exception($"The document did not switch to {mode}.");
        }
    }

    private static async Task CheckMainDraftNavigationAsync(MainForm form, DiffSurface surface, object viewer, MethodInfo evaluate)
    {
        Task<string> Read(string script) => (Task<string>)evaluate.Invoke(viewer, [script]);
        Require(await Read("""
            (() => {
                const pencil = document.querySelector('.sweep-editable [data-sweep-edit]');
                if (!pencil) return false;
                pencil.click();
                const editor = document.querySelector('.sweep-line-editor textarea');
                editor.value += ' Draft only';
                editor.dispatchEvent(new Event('input'));
                return true;
            })()
            """) == "true", "Open an inline draft in the actual workspace");
        for (int attempt = 0; attempt < 25 && !surface.HasDraft; attempt++)
            await Task.Delay(25);
        Require(surface.HasDraft, "The workspace learned about the draft");
        Element page = form.current_revision;
        form.DoNextArticle();
        form.DoViewClick();
        form.Close();
        Require(!form.IsDisposed && form.current_revision == page && Field<ToolStripButton>(form, "d_diff").Checked,
            "Next, preview and close leave the current diff and draft in place");
        await Read("document.querySelector('.sweep-draft-cancel').click()");
        for (int attempt = 0; attempt < 25 && surface.HasDraft; attempt++)
            await Task.Delay(25);
        Require(!surface.HasDraft, "Discarding the draft unlocks workspace navigation");
    }

    private static void CheckCommandLayout(MainForm form, ToolStrip toolbar, Control sidebar)
    {
        var card = Field<TableLayoutPanel>(form, "feedCard");
        var panel = Field<Control>(form, "control_box");
        var settings = Field<Button>(form, "feedSettings");
        var restart = Field<Button>(form, "feedRestart");
        var reload = Field<Button>(form, "reload");
        var start = Field<Button>(form, "start");
        var pause = Field<Button>(form, "pause");
        var countToggle = Field<CheckBox>(form, "feedCountVisibility");
        var pendingAge = Field<CheckBox>(form, "feedPendingVisibility");
        var age = Field<CheckBox>(form, "feedAgeVisibility");
        var size = Field<CheckBox>(form, "feedSizeVisibility");
        var heading = card.Parent.Controls.OfType<Label>().Single(label => label.Dock == DockStyle.Top);
        var lookup = Field<ToolStripButton>(form, "open_page_button");
        var comparison = Field<ToolStripButton>(form, "d_diff");
        var versions = Field<ToolStripButton>(form, "pro_mode");
        var lookupCaption = Field<ToolStripLabel>(form, "openPageCaption");
        Require(lookupCaption.Text == "Открыть страницу" && lookup.ToolTipText == "Открыть страницу для патрулирования" &&
            lookup.Size.Width == lookup.Size.Height && lookupCaption.Bounds.Right <= lookup.Bounds.Left,
            "The square open-page button has a separate label on the left and a localized hint.");
        const int wmSetIcon = 0x80, wmGetIcon = 0x7f;
        SendMessage(form.Handle, wmSetIcon, 0, 0);
        SendMessage(form.Handle, wmSetIcon, 1, 0);
        SendMessage(form.Handle, AppIdentity.TaskbarButtonCreated, 0, 0);
        Require(SendMessage(form.Handle, wmGetIcon, 0, 0) != 0 && SendMessage(form.Handle, wmGetIcon, 1, 0) != 0,
            "Explorer taskbar creation restores both window icons.");
        Require(card.Parent.Parent == toolbar.Parent.Parent && card.Top == heading.Bottom && sidebar.Top == 0 &&
            Math.Abs(card.Parent.RectangleToScreen(card.Bounds).Bottom - sidebar.PointToScreen(Point.Empty).Y) <= 2 &&
            Math.Abs(card.PointToScreen(Point.Empty).X - sidebar.PointToScreen(Point.Empty).X) <= 2 &&
            SendMessage(form.Handle, 0x7f, 1, 0) != 0 &&
            card.Controls.Count == 1 && card.Contains(panel) && reload.Visible,
            $"Feed controls share a card under their heading: heading {heading.Bounds}, card {card.Bounds}, list {sidebar.Bounds}.");
        RequireFeedRow(settings, reload, restart, countToggle, pendingAge, age, size);
        var sort = Field<Button>(form, "feedSort");
        Require(sort.Parent == heading && heading.ClientRectangle.Contains(sort.Bounds) &&
            sort.Right >= heading.Width - 2, $"Feed sort fits the heading: {sort.Bounds} in {heading.ClientRectangle}");
        sort.PerformClick();
        var choices = sort.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().ToArray();
        Require(sort.ContextMenuStrip.Visible && choices.Length == 8, "Open feed sorting menu.");
        choices[1].PerformClick();
        Require(form.wl.Sort == FeedSort.Title && choices.Single(c => c.Checked) == choices[1], "Sort by title.");
        choices[0].PerformClick();
        sort.ContextMenuStrip.Close();
        bool firstVisible = pendingAge.Checked;
        bool latestVisible = age.Checked;
        pendingAge.Checked = age.Checked = false;
        Require(!CheckCenteredFeedIcon(pendingAge).SequenceEqual(CheckCenteredFeedIcon(age)),
            "First and latest edit clocks have distinct centered markers.");
        pendingAge.Checked = firstVisible;
        age.Checked = latestVisible;
        bool counts = countToggle.Checked;
        countToggle.Checked = !counts;
        Require(Options.GetOptionInt(Options.ShowPendingCounts) == (counts ? 0 : 1),
            "Pending counts can be hidden independently.");
        countToggle.Checked = counts;
        var heart = Field<ToolStripButton>(form, "thankButton");
        var reject = Field<ToolStripButton>(form, "reject_button");
        Require(heart.Size == toolbar.LogicalToDeviceUnits(DesktopTheme.DisplayButtonSize) &&
            heart.Bounds.Left - reject.Bounds.Right >= toolbar.LogicalToDeviceUnits(12) &&
            Math.Abs(heart.Bounds.Top + heart.Bounds.Bottom - reject.Bounds.Top - reject.Bounds.Bottom) <= 2,
            $"Thanks is the size of a display button and spaced from reject on the same centerline: {heart.Bounds}, {reject.Bounds}.");
        Control grip = toolbar.Parent.Parent.Controls["actionGrip"];
        void Drag(string method, int y, int clicks = 1) =>
            typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(grip, [new MouseEventArgs(MouseButtons.Left, clicks, 5, y, 0)]);
        void CheckActionSizes()
        {
            var items = toolbar.Items.OfType<ToolStripButton>().ToArray();
            Require(items.Take(5).All(item => item.Size == reject.Size && item.Bounds.Top == reject.Bounds.Top) &&
                items.Zip(items.Skip(1)).All(pair => pair.First.Bounds.Right < pair.Second.Bounds.Left),
                "Actions stay aligned and separated: " + string.Join(", ", items.Select(item => item.Bounds)));
        }
        Size normal = reject.Size;
        Drag("OnMouseDown", 2);
        Drag("OnMouseMove", 16);
        Drag("OnMouseUp", 2);
        Require(reject.Height > normal.Height && heart.Height > toolbar.LogicalToDeviceUnits(30) &&
            Math.Abs(reject.Width - reject.Height * 43.0 / 38) < 2, "Dragging scales the action buttons proportionally.");
        RequireSeparateActionRows(form, toolbar);
        Drag("OnMouseDown", 2);
        Drag("OnMouseMove", 120);
        Drag("OnMouseUp", 2);
        Require(Field<int>(form, "actionHeight") == 96, "The action grip supports larger buttons.");
        CheckActionSizes();
        Drag("OnMouseDown", 2);
        Drag("OnMouseMove", -120);
        Drag("OnMouseUp", 2);
        CheckActionSizes();
        Drag("OnMouseDown", 2);
        Drag("OnMouseUp", 2);
        grip.Capture = true;
        Drag("OnMouseDown", 2, 2);
        Drag("OnMouseMove", 3);
        Drag("OnMouseUp", 3);
        CheckActionSizes();
        Require(reject.Size == normal, "Double-click restores the default action size.");
        Require(toolbar.Items.Count == 6 && heart.Owner == toolbar && heart.Margin.Left > toolbar.Items[4].Margin.Left &&
            comparison.Owner != toolbar &&
            comparison.Available && comparison.Visible, "Only the review group is centered, with the diff control separate");
        Require(versions.Height == comparison.Height && versions.Bounds.Top == comparison.Bounds.Top,
            "Versions matches the height and alignment of the adjacent buttons");
        RequireCenteredReview(toolbar);
        RequireSeparateActionRows(form, toolbar);
        CheckToolStripIcons(toolbar);
        CheckToolStripIcons(comparison.Owner);
        if (!SystemInformation.HighContrast)
        {
            RequireNoSharedFrame(toolbar);
            CheckButtonFeedback(toolbar);
        }

        var split = Field<SplitContainer>(form, "splitContainer2");
        int availableWidth = split.ClientSize.Width - split.SplitterWidth;
        Require(split.Panel2.Width == Math.Max(split.Panel2MinSize, (int)Math.Round(availableWidth * .15)),
            $"Default feed width follows 15% or the button minimum: {split.Panel2.Width}, {availableWidth}, {split.Panel2MinSize}.");
        using (var redraw = new FeedDrawProbe((FeedListBox)sidebar))
        {
            CheckLiveDivider((LiveSplitContainer)split, redraw);
        }
        var revisionsSplit = (LiveSplitContainer)Field<SplitContainer>(form, "splitContainer1");
        revisionsSplit.Panel1Collapsed = false;
        try { CheckLiveDivider(revisionsSplit); }
        finally { revisionsSplit.Panel1Collapsed = true; }
        int originalDistance = split.SplitterDistance;
        form.SwitchNewMode(true);
        try
        {
            split.SplitterDistance = split.Width - split.SplitterWidth - split.Panel2MinSize;
            Require(!start.Visible, "A live feed starts with pause visible");
            var status = Field<Label>(form, "feedStatus");
            var timer = Field<System.Windows.Forms.Timer>(form, "timer2");
            string refresh = $"Автообновление каждые {TimeSpan.FromMilliseconds(timer.Interval).TotalSeconds} с";
            Require(status.Text == refresh && status.TextAlign == ContentAlignment.MiddleCenter &&
                TextRenderer.MeasureText(status.Text, status.Font).Width <= status.ClientSize.Width,
                $"The live feed centers its refresh interval at the minimum sidebar width, got '{status.Text}'.");
            RequireFeedRow(settings, reload, restart, pause, countToggle, pendingAge, age, size);
            Point[] pausePixels = CheckCenteredFeedIcon(pause);
            form.DoNewPause();
            Require(!pause.Visible, "Pause and resume occupy the same control slot");
            Require(status.Text == "Автообновление на паузе", "Pausing the live feed updates its status.");
            RequireFeedRow(settings, reload, restart, start, countToggle, pendingAge, age, size);
            Require(reload.Enabled, "Live refresh is available when idle.");
            Point[] refreshPixels = CheckCenteredFeedIcon(reload);
            Point[] restartPixels = CheckCenteredFeedIcon(restart);
            Require(!refreshPixels.SequenceEqual(restartPixels), "Refresh and restart have distinct symbols");
            Require(!pausePixels.SequenceEqual(CheckCenteredFeedIcon(start)) &&
                !CheckCenteredFeedIcon(settings).SequenceEqual(refreshPixels) &&
                new[] { settings, restart, reload, start }.Select(button => button.Size).Distinct().Count() == 1,
                "Settings and playback symbols are distinct, and the buttons have equal sizes.");
            form.DoNewStart();
            Require(status.Text == refresh, "Resuming the live feed restores its refresh interval.");
        }
        finally
        {
            form.SwitchNewMode(false);
            split.SplitterDistance = originalDistance;
        }

        void RequireFeedRow(params Control[] buttons)
        {
            var visible = panel.Controls.Cast<Control>().Where(control => control.Visible).ToArray();
            Require(visible.SequenceEqual(buttons) &&
                buttons.All(control => Math.Abs(2 * (control.Top - age.Top) + control.Height - age.Height) <= 2 &&
                    control.Size == control.LogicalToDeviceUnits(control is FeedOptionButton ? DesktopTheme.DisplayButtonSize : new Size(39, 34))),
                "Feed controls and metadata toggles share one aligned row. " +
                $"Visible: {string.Join(", ", visible.Select(control => $"{control.AccessibleName} {control.Bounds}"))}. " +
                $"Expected: {string.Join(", ", buttons.Select(control => control.AccessibleName))}.");
            int groupGap = countToggle.Left - buttons[^5].Right;
            int buttonGap = size.Left - age.Right;
            Require(groupGap > buttonGap && groupGap <= panel.LogicalToDeviceUnits(14) &&
                Math.Abs(panel.Left * 2 + panel.Width - card.ClientSize.Width) <= 2 &&
                panel.Left >= 0 && panel.Right <= card.ClientSize.Width,
                $"The centered feed row fits with a small gap between groups: {panel.Bounds} inside {card.ClientSize}, gaps {groupGap}/{buttonGap}.");
        }
    }

    private static Point[] CheckCenteredFeedIcon(ButtonBase button)
    {
        using var image = new Bitmap(button.Width, button.Height);
        button.DrawToBitmap(image, button.ClientRectangle);
        Color ink = button is FeedOptionButton ? FeedOptionButton.MetadataAccent : DesktopTheme.Accent;
        var pixels = (from y in Enumerable.Range(0, image.Height)
                      from x in Enumerable.Range(0, image.Width)
                      where image.GetPixel(x, y).ToArgb() == ink.ToArgb()
                      select new Point(x, y)).ToArray();
        Require(pixels.Length > 4 &&
            Math.Abs(pixels.Min(p => p.X) + pixels.Max(p => p.X) + 1 - image.Width) <= 3 &&
            Math.Abs(pixels.Min(p => p.Y) + pixels.Max(p => p.Y) + 1 - image.Height) <= 3,
            $"The {button.AccessibleName} symbol is centered");
        return pixels;
    }

    private static void CheckLiveDivider(LiveSplitContainer split, FeedDrawProbe redraw = null)
    {
        int initial = split.SplitterDistance;
        var handle = split.SplitterRectangle;
        var start = new Point(handle.Left + handle.Width / 2, handle.Top + 22);
        int delta = initial - split.Panel1MinSize >= 24 ? -24 : 24;
        var moved = new Point(start.X + delta, start.Y);
        try
        {
            Send("OnMouseDown", start);
            if (redraw != null)
            {
                for (int step = 1; step <= 4; step++)
                {
                    int previous = redraw.Count;
                    Send("OnMouseMove", new Point(start.X + delta * step / 4, start.Y));
                    Require(redraw.Count > previous, "Feed rows repaint at each drag step before mouse-up.");
                }
            }
            else
                Send("OnMouseMove", moved);
            Require(split.SplitterDistance == initial + delta && split.Panel1.Width == initial + delta,
                "Both pane contents resize during the drag, before mouse-up.");
            Send("OnMouseUp", moved);
            Require(!split.Capture && split.SplitterDistance == initial + delta, "The divider stays at the live position.");
        }
        finally
        {
            split.Capture = false;
            split.SplitterDistance = initial;
        }

        void Send(string method, Point point) => typeof(LiveSplitContainer).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(split, [new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)]);
    }

    private static void RequireCenteredReview(ToolStrip toolbar)
    {
        var buttons = toolbar.Items.Cast<ToolStripItem>().Where(item => item.Visible).ToArray();
        int left = buttons.Min(item => item.Bounds.Left) + toolbar.Left;
        int right = buttons.Max(item => item.Bounds.Right) + toolbar.Left;
        Require(buttons.Count(item => item is ToolStripButton) == 6 && !toolbar.OverflowButton.Visible &&
            Math.Abs(left + right - toolbar.Parent.ClientSize.Width) <= 7,
            $"The review group is centered: [{left}, {right}] in {toolbar.Parent.ClientSize.Width}.");
    }

    private static void RequireNoSharedFrame(ToolStrip toolbar)
    {
        using var image = new Bitmap(toolbar.Width, toolbar.Height);
        toolbar.DrawToBitmap(image, toolbar.ClientRectangle);
        int background = toolbar.Parent.BackColor.ToArgb();
        Require(image.GetPixel(0, image.Height / 2).ToArgb() == background &&
            image.GetPixel(image.Width / 2, 0).ToArgb() == background &&
            image.GetPixel(image.Width / 2, image.Height - 1).ToArgb() == background,
            $"The {toolbar.Name} row blends into its panel without a shared frame.");
    }

    private static void CheckToolStripIcons(ToolStrip toolbar)
    {
        if (SystemInformation.HighContrast)
            return;
        foreach (var button in toolbar.Items.OfType<ToolStripButton>().Where(button => button.Visible && !button.IsOnOverflow))
        {
            using var bitmap = new Bitmap(button.Width, button.Height);
            bitmap.SetResolution(toolbar.DeviceDpi, toolbar.DeviceDpi);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Magenta);
            var bounds = new Rectangle(Point.Empty, bitmap.Size);
            toolbar.Renderer.DrawItemText(new ToolStripItemTextRenderEventArgs(
                graphics, button, button.Text, bounds, Color.Magenta, toolbar.Font, TextFormatFlags.Default));
            Point[] pixels = (from y in Enumerable.Range(0, bitmap.Height)
                              from x in Enumerable.Range(0, bitmap.Width)
                              let color = bitmap.GetPixel(x, y)
                              where Math.Abs(color.R - 255) + color.G + Math.Abs(color.B - 255) > 85
                              select new Point(x, y)).ToArray();
            Require(pixels.Length > 4 && Math.Abs(pixels.Min(p => p.X) + pixels.Max(p => p.X) + 1 - bitmap.Width) <= 4 &&
                Math.Abs(pixels.Min(p => p.Y) + pixels.Max(p => p.Y) + 1 - bitmap.Height) <= 4,
                $"{button.Name} has centered ink within {bitmap.Size} at {toolbar.DeviceDpi} DPI.");
            if (button.Name == "reject_button")
            {
                int width = pixels.Max(p => p.X) - pixels.Min(p => p.X) + 1;
                int height = pixels.Max(p => p.Y) - pixels.Min(p => p.Y) + 1;
                Require(width >= toolbar.LogicalToDeviceUnits(10) && Math.Abs(width - height) <= 1,
                    $"The cross fills a centered square of {width}×{height}px at {toolbar.DeviceDpi} DPI.");
            }
        }
    }

    private sealed class PressableToolButton : ToolStripButton
    {
        internal bool TestHover;
        internal bool TestPress;
        public override bool Selected => TestHover;
        public override bool Pressed => TestPress;
    }

    private static void CheckButtonFeedback(ToolStrip toolbar)
    {
        bool wasDark = DesktopTheme.IsDark;
        using var button = new PressableToolButton { Name = "reject_button", Size = toolbar.Items[0].Size, AutoSize = false };
        using var image = new Bitmap(button.Width, button.Height);
        using var graphics = Graphics.FromImage(image);
        try
        {
            foreach (bool dark in new[] { false, true })
            {
                DesktopTheme.IsDark = dark;
                button.TestHover = button.TestPress = false;
                Color rest = Render();
                Require(rest != image.GetPixel(image.Width / 2, image.Height - 5), "Glass fill has subtle depth");
                button.TestHover = true;
                Color hover = Render();
                button.TestPress = true;
                Color pressed = Render();
                Require(rest != hover && hover != pressed && rest != pressed,
                    $"Hover and press use separate colors in the {(dark ? "dark" : "light")} theme.");
            }
        }
        finally { DesktopTheme.IsDark = wasDark; }

        Color Render()
        {
            graphics.Clear(DesktopTheme.Surface);
            toolbar.Renderer.DrawButtonBackground(new ToolStripItemRenderEventArgs(graphics, button));
            return image.GetPixel(image.Width / 2, 6);
        }
    }

    private static void CheckCompactLayout(MainForm form, ToolStrip toolbar, Control sidebar)
    {
        form.WindowState = FormWindowState.Normal;
        form.Size = new Size(1420, 1000);
        form.PerformLayout();
        RequireCenteredReview(toolbar);
        RequireSeparateActionRows(form, toolbar);
        var articleCaption = Field<ToolStripLabel>(form, "articleCaption");
        var infoCaption = Field<ToolStripLabel>(form, "infoCaption");
        Require(articleCaption.Text == "Обзор" && articleCaption.Visible && infoCaption.Text == "Инфо" && infoCaption.Visible,
            "The upper controls are grouped into Overview and Info");

        form.Size = form.MinimumSize;
        form.PerformLayout();
        CheckResizeBorders(form);
        CheckProgressBadges(form);
        RequireCenteredReview(toolbar);
        RequireSeparateActionRows(form, toolbar);
        CheckToolStripIcons(toolbar);
        CheckToolStripIcons(Field<ToolStrip>(form, "viewTools"));

        var visibility = Field<ToolStripButton>(form, "feedVisibility");
        var ageVisibility = Field<CheckBox>(form, "feedAgeVisibility");
        var sizeVisibility = Field<CheckBox>(form, "feedSizeVisibility");
        var card = Field<TableLayoutPanel>(form, "feedCard");
        var format = Field<ToolStrip>(form, "diffViewButtons").Items.OfType<ToolStripButton>().First();
        Require(visibility.Alignment == ToolStripItemAlignment.Right &&
            visibility.Owner.ClientSize.Width - visibility.Bounds.Right < 8 && visibility.Visible,
            "The sidebar toggle is a visible icon at the right edge of the main toolbar");
        Require(card.Contains(ageVisibility) && card.Contains(sizeVisibility) &&
            ageVisibility.Text.Length == 0 && sizeVisibility.Text.Length == 0 &&
            ageVisibility.AccessibleName == "Возраст последней правки" &&
            sizeVisibility.AccessibleName == "Изменение размера в последней правке",
            "Both row display options are icons with accessible names beneath the feed heading");
        Require(ageVisibility.Size == format.Size && sizeVisibility.Size == format.Size,
            "The feed display toggles match the diff-format button size at minimum window width.");
        ageVisibility.Checked = sizeVisibility.Checked = false;
        Require(!CheckCenteredFeedIcon(ageVisibility).SequenceEqual(CheckCenteredFeedIcon(sizeVisibility)),
            "Age and size toggles have distinct centered icons");
        foreach (var (ages, sizes) in new[] { (true, true), (false, true), (false, false), (true, false) })
        {
            ageVisibility.Checked = ages;
            sizeVisibility.Checked = sizes;
            Require(Options.GetOptionInt(Options.ShowEditAges) == (ages ? 1 : 0) &&
                Options.GetOptionInt(Options.ShowEditSizes) == (sizes ? 1 : 0), "The options toggle independently");
        }
        if (!SystemInformation.HighContrast)
        {
            foreach (CheckBox toggle in new[] { ageVisibility, sizeVisibility })
            {
                toggle.Checked = false;
                Require(toggle.FlatAppearance.MouseOverBackColor == DesktopTheme.Hover, "Unchecked metadata toggle uses the light hover");
                toggle.Checked = true;
                CheckToggleHover(toggle);
            }
            sizeVisibility.Checked = false;
        }
        visibility.PerformClick();
        Require(!sidebar.Visible && !visibility.Checked, "The menu hides the page list");
        visibility.PerformClick();
        Require(sidebar.Visible && visibility.Checked, "The menu returns the list and feed controls");
    }

    private static void CheckProgressBadges(MainForm form)
    {
        var toolbar = Field<ToolStrip>(form, "viewTools");
        var reviewed = Field<ToolbarBadge>(form, "reviewedCount");
        var viewed = Field<ToolbarBadge>(form, "viewedCount");
        var theme = Field<ToolStripButton>(form, "themeToggle");
        var sidebar = Field<ToolStripButton>(form, "feedVisibility");
        Require(reviewed.Owner == toolbar && viewed.Owner == toolbar && reviewed.Visible && viewed.Visible &&
            !reviewed.IsOnOverflow && !viewed.IsOnOverflow && reviewed.Bounds.Right <= viewed.Bounds.Left &&
            theme.Bounds.Left - viewed.Bounds.Right is >= 8 and <= 14 && sidebar.Bounds.Left >= theme.Bounds.Right &&
            toolbar.ClientSize.Width - sidebar.Bounds.Right <= 8 &&
            Math.Abs((reviewed.Bounds.Top + reviewed.Height / 2) - (theme.Bounds.Top + theme.Height / 2)) <= 2,
            $"Both badges fit to the left of the theme toggle with a small gap at {form.Width}px: {reviewed.Bounds}, {viewed.Bounds}, {theme.Bounds}.");
        if (SystemInformation.HighContrast)
            return;
        Require(form.BackColor == toolbar.BackColor && form.MainMenuStrip.BackColor == toolbar.BackColor &&
            Field<Panel>(form, "main_panel").BackColor == toolbar.BackColor &&
            Field<ToolStrip>(form, "diffViewButtons").Parent.Controls["actionGrip"].BackColor == toolbar.BackColor,
            "The window edges match the menu and toolbar in both themes.");
        Require(theme.Size == toolbar.LogicalToDeviceUnits(DesktopTheme.DisplayButtonSize) && sidebar.Size == theme.Size &&
            Math.Abs((theme.Bounds.Top + theme.Bounds.Bottom) - (sidebar.Bounds.Top + sidebar.Bounds.Bottom)) <= 2,
            "Theme and sidebar toggles match the compact diff-format buttons.");
        using var image = new Bitmap(toolbar.Width, toolbar.Height);
        toolbar.DrawToBitmap(image, toolbar.ClientRectangle);
        int y = reviewed.Bounds.Top + reviewed.Height / 2;
        Color checkColor = image.GetPixel(reviewed.Bounds.Left + 7, y);
        Color viewColor = image.GetPixel(viewed.Bounds.Left + 7, y);
        Require(checkColor.G > checkColor.B && viewColor.B > viewColor.G,
            $"The review and view badges have green and blue fills, got {checkColor} and {viewColor}.");
    }

    private static void CheckToggleHover(CheckBox toggle)
    {
        void Send(string name) => typeof(Control).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(toggle, [EventArgs.Empty]);
        using var image = new Bitmap(toggle.Width, toggle.Height);
        Send("OnMouseLeave");
        toggle.DrawToBitmap(image, toggle.ClientRectangle);
        Color fill = image.GetPixel(4, toggle.Height / 2);
        Require(fill.B > fill.G && fill.G > fill.R && image.GetPixel(0, 0) == DesktopTheme.FeedControls,
            $"The enabled {toggle.AccessibleName} toggle has slate-blue fill and rounded corners.");
        Send("OnMouseEnter");
        toggle.DrawToBitmap(image, toggle.ClientRectangle);
        Send("OnMouseLeave");
        Require(image.GetPixel(4, toggle.Height / 2).GetBrightness() < fill.GetBrightness(),
            $"The enabled {toggle.AccessibleName} toggle darkens on hover.");
    }

    private static void RequireSeparateActionRows(MainForm form, ToolStrip review)
    {
        var top = Field<ToolStrip>(form, "viewTools");
        var visibleButtons = top.Items.OfType<ToolStripButton>().Where(button => button.Visible && !button.IsOnOverflow)
            .Select(button => button.Name).Where(name => name is not (DesktopTheme.SidebarButton or DesktopTheme.ThemeButton));
        string[] expected = ["d_diff", "d_view", "edit_page_button",
            "show_user_info_button", "pro_mode", "button_show_in_browser", "button_show_stable_version_in_browser", "diff_button",
            "show_history_in_browser", "edit_inside_wikipedia", "open_page_button"];
        Require(top.RectangleToScreen(top.ClientRectangle).Bottom <= review.PointToScreen(Point.Empty).Y &&
            visibleButtons.SequenceEqual(expected),
            $"All eleven view and browser buttons are in the row above review at width {form.Width}. " +
            $"Top: {top.RectangleToScreen(top.ClientRectangle)}, review: {review.PointToScreen(Point.Empty)}. " +
            $"Items: {string.Join(", ", top.Items.Cast<ToolStripItem>().Select(item =>
                $"{item.Name}/{item.Width}/{item.Available}/{item.Visible}/{item.IsOnOverflow}"))}");
        var modes = Field<ToolStrip>(form, "diffViewButtons");
        Rectangle pickers = modes.RectangleToScreen(modes.ClientRectangle);
        Rectangle actions = review.RectangleToScreen(review.ClientRectangle);
        var diff = Field<DiffSurface>(form, "diff_browser");
        var viewport = diff.RectangleToScreen(diff.ClientRectangle);
        Require(modes.Items.OfType<ToolStripButton>().Count(item => item.Visible && !item.IsOnOverflow) == 3 &&
            !pickers.IntersectsWith(actions) && Math.Abs(actions.Left + actions.Right - viewport.Left - viewport.Right) <= 5,
            $"Diff choices and centered actions fit independently. Choices {pickers}, actions {actions}, viewport {viewport}.");
        RequireClickableDiffButtons(form);
    }

    private static void RequireClickableDiffButtons(MainForm form)
    {
        var modes = Field<ToolStrip>(form, "diffViewButtons");
        Control row = modes.Parent;
        var caption = (ToolStripLabel)modes.Items[0];
        Require(modes.Left == 0 && caption.Visible && caption.Text == "Отображение" && !caption.IsOnOverflow,
            "The Display group is aligned with the left edge of the action row.");
        var buttons = modes.Items.OfType<ToolStripButton>().ToArray();
        Require(buttons.Count(button => button.Checked) == 1, "Exactly one diff mode is selected.");
        var fills = new Dictionary<bool, int>();
        foreach (var button in buttons)
        {
            var center = new Point(button.Bounds.Left + button.Width / 2, button.Bounds.Top + button.Height / 2);
            var position = new Point(modes.Left + center.X, modes.Top + center.Y);
            Control hit = row.GetChildAtPoint(position, GetChildAtPointSkip.Invisible);
            Require(caption.Bounds.Right <= button.Bounds.Left && row.ClientRectangle.Contains(position) &&
                hit == modes && modes.GetItemAt(center) == button,
                $"The '{button.AccessibleName}' switch must be reachable at {form.Width} × {form.Height}, " +
                $"but {hit?.GetType().Name ?? "nothing"} is over the pointer at {position}.");
            if (!SystemInformation.HighContrast)
            {
                using var sample = new PressableToolButton { Name = button.Name, Size = button.Size, Checked = button.Checked };
                using var image = new Bitmap(button.Width, button.Height);
                using var graphics = Graphics.FromImage(image);
                modes.Renderer.DrawButtonBackground(new ToolStripItemRenderEventArgs(graphics, sample));
                int fill = image.GetPixel(button.Width / 2, 6).ToArgb();
                if (!fills.TryAdd(button.Checked, fill))
                    Require(fills[button.Checked] == fill, "Inactive diff buttons use the same fill color.");
            }
        }
        Require(SystemInformation.HighContrast || fills[true] != fills[false], "The selected diff button has a distinct fill.");
    }

    private static async Task CheckDiffViewButtonsAsync(MainForm form, object viewer, MethodInfo evaluate)
    {
        var modes = Field<ToolStrip>(form, "diffViewButtons");
        var buttons = modes.Items.OfType<ToolStripButton>().ToArray();
        var review = Field<ToolStrip>(form, "pages_tool_panel");
        Rectangle original = review.RectangleToScreen(review.ClientRectangle);
        buttons[1].PerformClick();
        await WaitFor("document.documentElement.dataset.sweepDiff === 'wiki' && " +
            "[...document.querySelectorAll('.sweep-diff :is(ins,del)')].every(node => getComputedStyle(node).textDecorationLine === 'none')");
        buttons[2].PerformClick();
        await WaitFor("document.documentElement.dataset.sweepDiff === 'inline' && " +
            "Boolean(document.querySelector('.sweep-inline-diff .mw-diff-inline-header')) && " +
            "getComputedStyle(document.querySelector('.sweep-diff')).display === 'none'");
        form.DoViewClick();
        Require(!modes.Visible && review.Visible && buttons[2].Checked,
            "The preview hides the entire Display group and keeps the selected format.");
        await WaitFor("Boolean(document.querySelector('.sweep-preview'))");
        form.DoDiffClick();
        Require(modes.Visible && buttons[2].Checked, "Returning to the diff restores the same format controls.");
        await WaitFor("Boolean(document.querySelector('.sweep-inline-diff .mw-diff-inline-header'))");
        buttons[0].PerformClick();
        await WaitFor("document.documentElement.dataset.sweepDiff === 'color' && " +
            "getComputedStyle(document.querySelector('.sweep-diff')).display === 'table'");
        Require(original == review.RectangleToScreen(review.ClientRectangle),
            "Changing the diff format keeps the review controls in place.");

        async Task WaitFor(string expression)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                if (await (Task<string>)evaluate.Invoke(viewer, [expression]) == "true")
                    return;
                await Task.Delay(100);
            }
            string state = await (Task<string>)evaluate.Invoke(viewer, ["""
                ({ mode: document.documentElement.dataset.sweepDiff, pair: document.body.dataset.sweepComparison,
                   hasHandler: typeof sweepNetInline, hasInline: !!document.querySelector('.sweep-inline-diff'),
                   inlineClasses: [...document.querySelectorAll('.sweep-inline-diff [class]')].slice(0, 4).map(n => n.className),
                   tableDisplay: getComputedStyle(document.querySelector('.sweep-diff')).display })
                """]);
            throw new Exception("Diff format failed to render: " + expression + " " + state);
        }
    }

    private static void CheckResizeBorders(ResizableWindow form)
    {
        int width = form.ClientSize.Width, height = form.ClientSize.Height;
        CheckAt(new Point(2, height / 2), 10);
        CheckAt(new Point(width - 3, height / 2), 11);
        CheckAt(new Point(width / 2, height - 3), 15);
        CheckAt(new Point(2, height - 3), 16);
        CheckAt(new Point(width - 3, height - 3), 17);
        CheckAt(new Point(width / 2, height / 2), 1, exposed: false);
        Require(DwmGetWindowAttribute(form.Handle, 9, out FrameRect frame, Marshal.SizeOf<FrameRect>()) == 0,
            "Windows provides the visible frame bounds.");
        Hit(new Point((frame.Left + frame.Right) / 2, frame.Top + 2), 12);

        void CheckAt(Point client, int expected, bool exposed = true)
        {
            if (exposed)
                Require(form.GetChildAtPoint(client) == null, $"The {form.Text} resize edge is exposed at {client}.");
            Hit(form.PointToScreen(client), expected);
        }

        void Hit(Point screen, int expected)
        {
            nint coordinates = (screen.X & 0xffff) | (screen.Y << 16);
            int actual = (int)SendMessage(form.Handle, 0x84, 0, coordinates);
            Require(actual == expected, $"Windows hit test for {form.Text} at {screen}: expected {expected}, got {actual}.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameRect { public int Left, Top, Right, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out FrameRect value, int size);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    private static async Task CheckEditorTableAsync(MainForm form, DiffSurface surface, object viewer, MethodInfo evaluate)
    {
        var toggle = Field<ToolStripButton>(form, "show_user_info_button");
        toggle.PerformClick();
        for (int i = 0; i < 60; i++)
        {
            string table = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                Boolean(document.querySelector('.sweep-authors thead th') &&
                    document.querySelector('.sweep-authors tbody tr') &&
                    document.querySelector('.sweep-summary .sweep-user-link') &&
                    document.querySelector('.sweep-authors tbody a[data-sweep-user]') &&
                    getComputedStyle(document.querySelector('.sweep-authors thead th')).fontWeight === '700' &&
                    getComputedStyle(document.querySelector('.sweep-author-name')).whiteSpace === 'nowrap' &&
                    ['count', 'date', 'block'].every(column => ['th', 'td'].every(tag => {
                        const cell = document.querySelector('.sweep-authors ' + tag + '.sweep-author-' + column);
                        return cell && getComputedStyle(cell).textAlign === (column === 'block' ? 'center' : 'right');
                    })))
                """ });
            if (table == "true")
            {
                var toolbar = toggle.Owner;
                using var bitmap = new Bitmap(toggle.Width, toggle.Height);
                using var graphics = Graphics.FromImage(bitmap);
                toolbar.Renderer.DrawButtonBackground(new ToolStripItemRenderEventArgs(graphics, toggle));
                Require(bitmap.GetPixel(bitmap.Width / 2, 6).A == 255, "Active button uses a solid glass fill");
                var roleFixture = new AuthorsRequestResult
                {
                    page = form.current_revision.page,
                    items = [
                        new AuthorsRequestResultItem { user = "Example bot", groups = ["user", "bot", "autoreview", "engineer",
                            "suppressredirect", "filemover", "temporary-account-viewer", "closer", "suppress"] },
                        new AuthorsRequestResultItem { user = "~2026-1", groups = ["temp"] }
                    ]
                };
                string html = System.Text.Json.JsonSerializer.Serialize(AuthorsRequests.MakeUpTable(roleFixture));
                await (Task<string>)evaluate.Invoke(viewer, new object[] { "sweepNetAuthors(" + html + ", false)" });
                string darkRoleColors = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                    (() => {
                        const root = document.documentElement;
                        const previousTheme = root.dataset.sweepTheme;
                        const expected = [
                            ['.sweep-bot-groups .sweep-user-group:not([class*="sweep-group-"])', 'rgb(43, 65, 96)'],
                            ['.sweep-group-bot', 'rgb(56, 67, 83)'],
                            ['.sweep-group-temp', 'rgb(77, 49, 60)'],
                            ['.sweep-group-review', 'rgb(68, 53, 85)'],
                            ['.sweep-group-admin', 'rgb(76, 64, 48)']
                        ];
                        try {
                            root.dataset.sweepTheme = 'dark';
                            return expected.every(([selector, color]) => {
                                const badges = document.querySelectorAll('.sweep-authors ' + selector);
                                return badges.length > 0 && [...badges].every(badge => getComputedStyle(badge).backgroundColor === color);
                            });
                        } finally {
                            root.dataset.sweepTheme = previousTheme;
                        }
                    })()
                    """ });
                Require(darkRoleColors == "true", "Dark mode uses the five distinct backgrounds for the actual editor badges.");
                string folded = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                    (() => {
                        const root = document.querySelector('.sweep-summary');
                        const authors = root.querySelector('.sweep-authors');
                        const comments = root.querySelector('.sweep-comments');
                        const colors = new Set([...authors.querySelectorAll('.sweep-user-group')]
                            .map(badge => getComputedStyle(badge).backgroundColor));
                        const toggle = details => details.querySelector(':scope > summary').click();
                        const otherGroups = authors.querySelector('.sweep-bot-groups');
                        const bot = otherGroups.closest('td').querySelectorAll('.sweep-user-groups > .sweep-group-bot');
                        const badges = [...otherGroups.querySelectorAll('.sweep-user-group')];
                        if (otherGroups.open || bot.length !== 1 || badges.length !== 8 ||
                            otherGroups.querySelectorAll('.sweep-group-review').length !== 3 ||
                            otherGroups.querySelectorAll('.sweep-group-admin').length !== 4 ||
                            authors.querySelector('.sweep-group-temp')?.textContent !== 'Временная учётная запись') return false;
                        const table = authors.querySelector('table');
                        table.style.minWidth = '1500px';
                        toggle(otherGroups);
                        const badgeTop = bot[0].getBoundingClientRect().top;
                        const singleRow = [otherGroups.querySelector('summary'), ...badges].every(
                            badge => Math.abs(badge.getBoundingClientRect().top - badgeTop) < 1);
                        table.style.removeProperty('min-width');
                        if (!otherGroups.open || !authors.open || !singleRow) return false;
                        toggle(otherGroups);
                        if (comments) toggle(comments);
                        if (!authors.open || !root.open || comments?.open) return false;
                        toggle(authors);
                        if (authors.open || !root.open) return false;
                        toggle(root);
                        if (root.open) return false;
                        toggle(root);
                        return root.open && !authors.open && !comments?.open && colors.size === 5;
                    })()
                    """ });
                Require(folded == "true", "Summary sections, inline bot groups and the five role colors work");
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
        RequireSeparateActionRows(form, Field<ToolStrip>(form, "pages_tool_panel"));
        CheckRevisionHint(list, Field<ToolTip>(Field<RevList>(form, "rl"), "tooltip"));
        CheckToolStripIcons(group.Owner);
        if (!SystemInformation.HighContrast)
        {
            RequireNoSharedFrame(group.Owner);
            var themeToggle = Field<ToolStripButton>(form, "themeToggle");
            themeToggle.PerformClick();
            try { RequireNoSharedFrame(group.Owner); }
            finally { themeToggle.PerformClick(); }
        }

        var preview = Field<ToolStripButton>(form, "d_view");
        var compare = Field<ToolStripButton>(form, "d_diff");
        preview.PerformClick();
        await WaitForRevisionDocument(viewer, evaluate, latest.revid, preview: true);
        Require(toolbarButton.Checked && !leftPanel.Panel1Collapsed && form.curr2a.revision == earlier &&
            form.curr2b.revision == latest && preview.Checked, "Preview preserves the revision pair and visible list");
        ClickRow(1);
        await WaitForRevisionDocument(viewer, evaluate, middle.revid, preview: true);
        Require(ReferenceEquals(form.RevisionForThanks, middle) &&
            Field<ToolStripButton>(form, "thankButton").Enabled,
            "The heart targets the selected revision, even when it is not the latest one.");
        compare.PerformClick();
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, middle.revid);
        Require(toolbarButton.Checked && compare.Checked, "Diff mode preserves the version selection");

        ClickRow(2);
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid);
        pick.Invoke(form, new[] { list.Items[0], (object)true });
        await WaitForRevisionDocument(viewer, evaluate, earlier.revid, latest.revid);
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

    private static void CheckRevisionHint(MyRevBox list, ToolTip tooltip)
    {
        const int mouseMove = 0x0200;
        const int mouseLeave = 0x02a3;
        Rectangle row = list.GetItemRectangle(0);
        nint inRow = (row.Right - 8) | ((row.Top + row.Height / 2) << 16);

        SendMessage(list.Handle, mouseMove, 0, inRow);
        Require(tooltip.GetToolTip(list).Contains("Same author"), "The revision row registers its hover hint.");

        // The pointer jumps directly into the diff, so there is no final move within the list.
        SendMessage(list.Handle, mouseLeave, 0, 0);
        Require(string.IsNullOrEmpty(tooltip.GetToolTip(list)), "Leaving the revision list clears its hover hint.");

        SendMessage(list.Handle, mouseMove, 0, inRow);
        Require(tooltip.GetToolTip(list).Contains("Same author"), "The same row offers its hover hint on re-entry.");
        SendMessage(list.Handle, mouseLeave, 0, 0);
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

    private static async Task CheckFeedSelectionAsync(MainForm form, object viewer, MethodInfo evaluate)
    {
        CoreOperations core = form.aw;
        Element vanished = form.current_revision;
        vanished.delete_me = vanished.skip_me = true;
        core.NewEvent("skip" + vanished.rand);
        for (int i = 0; i < 30 && form.current_revision != null; i++)
            await Task.Delay(100);

        var sidebar = Field<FeedListBox>(form, "listbox");
        Require(form.current_revision == null && sidebar.Enabled,
            "Skipping an unavailable page leaves the sidebar enabled");

        var stale = new Element { title = "Vanishing fixture page" };
        stale.FinishStart(core.mysite);
        var available = new Element { title = vanished.title };
        available.FinishStart(core.mysite);
        available.PendingSince = "2026-11-22T06:11:45Z";
        available.FeedEdit = new FeedEditDetails(1, "2026-11-23T07:12:00Z", 138);
        var rows = Enumerable.Range(0, sidebar.ClientSize.Height / sidebar.ItemHeight + 18)
            .Select(index =>
            {
                var article = new Element { title = "Test row " + index };
                article.FinishStart(core.mysite);
                return article;
            }).ToList();
        rows.Insert(10, stale);
        rows.Insert(11, available);
        rows[12].FeedEdit = new FeedEditDetails(2, "2026-11-23T07:13:00Z", -25);
        rows[12].showed = true;
        lock (core.list.list)
        {
            core.list.list.AddRange(rows);
        }
        form.wl.UpdateItems(core, form.current_revision);
        int IndexOf(Element article) => Enumerable.Range(0, sidebar.Rows.Count)
            .Single(index => sidebar.Rows[index].Article == article);
        sidebar.TopIndex = 8;
        var showSizes = Field<CheckBox>(form, "feedSizeVisibility");
        bool previousShowSizes = showSizes.Checked;
        showSizes.Checked = true;
        using (var image = new Bitmap(sidebar.Width, sidebar.Height))
        {
            sidebar.DrawToBitmap(image, sidebar.ClientRectangle);
            int lastVisible = Math.Min(sidebar.Rows.Count, sidebar.TopIndex + sidebar.ClientSize.Height / sidebar.ItemHeight);
            for (int index = sidebar.TopIndex; index < lastVisible; index++)
            {
                Rectangle row = sidebar.GetItemRectangle(index);
                int y = row.Top + row.Height / 2;
                int badgeX = row.Left + sidebar.LogicalToDeviceUnits(9);
                Require(!row.IsEmpty && Enumerable.Range(badgeX, sidebar.LogicalToDeviceUnits(19))
                    .Any(x => image.GetPixel(x, y).ToArgb() != DesktopTheme.Surface.ToArgb()),
                    $"Visible feed row {index} renders before the pointer enters it. " +
                    $"Row: {row}, top index: {sidebar.TopIndex}, viewport: {sidebar.ClientSize}.");
            }
            if (!SystemInformation.HighContrast)
            {
                Require(SizeBadgeVisible(available, 138) && SizeBadgeVisible(rows[12], -25), "Added and removed bytes have different colored badges");
                Rectangle row = sidebar.GetItemRectangle(IndexOf(rows[12]));
                int badgeSize = sidebar.LogicalToDeviceUnits(19);
                int badgeX = row.Left + sidebar.LogicalToDeviceUnits(9);
                int badgeY = row.Top + (row.Height - badgeSize) / 2;
                Color ink = DesktopTheme.Muted;
                Point[] pixels = (from x in Enumerable.Range(0, badgeSize)
                                  from y in Enumerable.Range(0, badgeSize)
                                  let pixel = image.GetPixel(badgeX + x, badgeY + y)
                                  where Math.Abs(ink.R - pixel.R) + Math.Abs(ink.G - pixel.G) + Math.Abs(ink.B - pixel.B) < 140
                                  select new Point(x, y)).ToArray();
                Require(pixels.Length > 4 && Math.Abs(pixels.Min(p => p.X) + pixels.Max(p => p.X) + 1 - badgeSize) <= 3 &&
                    Math.Abs(pixels.Min(p => p.Y) + pixels.Max(p => p.Y) + 1 - badgeSize) <= 3,
                    "The visited status arrow is centered within its badge.");
            }

            bool SizeBadgeVisible(Element article, int size)
            {
                Rectangle row = sidebar.GetItemRectangle(IndexOf(article));
                int background = DesktopTheme.SizeColors(size).Background.ToArgb();
                int y = row.Top + row.Height / 2;
                return Enumerable.Range(row.Left, row.Width).Any(x => image.GetPixel(x, y).ToArgb() == background);
            }
        }
        showSizes.Checked = previousShowSizes;
        var firstVisible = sidebar.Rows[sidebar.TopIndex];
        var existingRows = sidebar.Rows.ToArray();
        rows[4].loaded = true;
        form.wl.UpdateItems(core, null);
        Require(sidebar.TopIndex == 8 && existingRows.SequenceEqual(sidebar.Rows) &&
            sidebar.Rows[IndexOf(rows[4])].State.Loaded,
            "Status changes update existing rows without scrolling or replacing them");

        rows[0].delete_me = true;
        form.wl.UpdateItems(core, null);
        Require(ReferenceEquals(sidebar.Rows[sidebar.TopIndex], firstVisible),
            "Removing a row above the viewport preserves its scroll anchor");

        int staleIndex = IndexOf(stale);
        stale.delete_me = true;
        sidebar.SelectedIndex = staleIndex;
        Require(form.current_revision == null && sidebar.Enabled && ReferenceEquals(sidebar.Rows[sidebar.TopIndex], firstVisible),
            "Clicking a stale row leaves other rows selectable without scrolling");

        int availableIndex = IndexOf(available);
        int rowY = sidebar.GetItemRectangle(availableIndex).Y;
        var hoverPoint = new Point(sidebar.ClientSize.Width - 8, rowY + sidebar.ItemHeight / 2);
        SendListMouse(sidebar, "OnMouseMove", hoverPoint);
        Require(sidebar.HoverHint().Contains(available.title) && sidebar.HoverHint().Contains("Последняя правка") &&
            sidebar.HoverHint().Contains(sidebar.Rows[availableIndex].FirstPending.Value.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss zzz")) &&
            sidebar.HoverHint().Contains(sidebar.Rows[availableIndex].LastEdit.Value.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss zzz")) &&
            sidebar.HoverHint().Contains("+138 Б"), "Hovering on the trailing edge exposes the full row hint");
        using (var image = new Bitmap(sidebar.Width, sidebar.Height))
        {
            sidebar.DrawToBitmap(image, new Rectangle(Point.Empty, sidebar.Size));
            int sampleX = sidebar.ClientSize.Width - sidebar.LogicalToDeviceUnits(7);
            int middle = rowY + sidebar.ItemHeight / 2;
            Require(image.GetPixel(1, middle).ToArgb() == DesktopTheme.Surface.ToArgb() &&
                image.GetPixel(sampleX, middle).ToArgb() != DesktopTheme.Surface.ToArgb() &&
                image.GetPixel(sampleX, middle).ToArgb() != DesktopTheme.Hover.ToArgb(),
                "Hovering gives an unselected row a subtle inset highlight.");
        }
        var press = new Point(30, rowY + sidebar.ItemHeight / 2);
        typeof(FeedListBox).GetMethod("BeginRowPress", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(sidebar, [press]);
        rows[1].delete_me = true;
        form.wl.UpdateItems(core, form.current_revision);
        Require(sidebar.IsRowPressed && IndexOf(available) == availableIndex && form.current_revision == null,
            "Background changes defer while the pointer is pressed on a row");
        SendListMouse(sidebar, "OnMouseUp", press);
        for (int i = 0; i < 20 && form.current_revision != available; i++)
            await Task.Delay(25);
        availableIndex = IndexOf(available);
        Require(form.current_revision == available && sidebar.Enabled &&
            sidebar.SelectedIndex == availableIndex &&
            sidebar.GetItemRectangle(availableIndex).Y == rowY,
            $"Opening a page leaves its row selected in the same position. Page '{form.current_revision?.title}', " +
            $"selected {sidebar.SelectedIndex}, wanted {availableIndex}, top {sidebar.TopIndex}, " +
            $"row Y {sidebar.GetItemRectangle(availableIndex).Y} vs {rowY}, pressed {sidebar.IsRowPressed}.");
        using (var image = new Bitmap(sidebar.Width, sidebar.Height))
        {
            sidebar.DrawToBitmap(image, new Rectangle(Point.Empty, sidebar.Size));
            int middle = rowY + sidebar.ItemHeight / 2;
            int edge = sidebar.LogicalToDeviceUnits(3);
            Require(image.GetPixel(1, middle).ToArgb() == DesktopTheme.Surface.ToArgb() &&
                image.GetPixel(edge, middle).ToArgb() != image.GetPixel(edge + 4, middle).ToArgb() &&
                image.GetPixel(edge, rowY).ToArgb() == DesktopTheme.Surface.ToArgb(),
                "Selection uses a rounded inset row without an edge-to-edge focus stripe.");

            int badgeSize = sidebar.LogicalToDeviceUnits(19);
            int badgeX = sidebar.LogicalToDeviceUnits(9);
            int badgeY = rowY + (sidebar.ItemHeight - badgeSize) / 2;
            int playColor = DesktopTheme.Accent.ToArgb();
            var playPixels = (from x in Enumerable.Range(0, badgeSize)
                              from y in Enumerable.Range(0, badgeSize)
                              where image.GetPixel(badgeX + x, badgeY + y).ToArgb() == playColor
                              select new Point(x, y)).ToArray();
            Require(playPixels.Length > 0, "The open page has a play icon in its status badge.");
            int left = playPixels.Min(point => point.X);
            int right = playPixels.Max(point => point.X);
            int top = playPixels.Min(point => point.Y);
            int bottom = playPixels.Max(point => point.Y);
            Require(Math.Abs(left + right + 1 - badgeSize) <= 3 && Math.Abs(top + bottom + 1 - badgeSize) <= 2 &&
                right - left + 1 <= badgeSize / 2 && bottom - top + 1 <= badgeSize / 2,
                $"The play icon is small and centered. Mark bounds: {left},{top}–{right},{bottom}, badge: {badgeSize}px.");
        }
        for (int i = 0; i < 60 && form.current_diff?.element != available; i++)
            await Task.Delay(150);
        Require(form.current_diff?.element == available, "Diff for the newly selected row is loaded");
        await Task.Delay(300);
        Require(sidebar.SelectedIndex == availableIndex && sidebar.GetItemRectangle(availableIndex).Y == rowY,
            "Loading the selected diff leaves the selection and scroll position intact");
        sidebar.Update();
        using (var draws = new FeedDrawProbe(sidebar))
        {
            form.DoListTick();
            sidebar.Update();
            Require(draws.Count == 0, $"An unchanged feed tick repainted {draws.Count} rows.");
            int newSize = (sidebar.Rows[availableIndex].State.SizeChange ?? 0) + 1;
            available.FeedEdit = new FeedEditDetails(available.page.curr.revid, available.page.curr.timestamp, newSize);
            form.DoListTick();
            sidebar.Update();
            int? displayedSize = sidebar.Rows[availableIndex].State.SizeChange;
            Require(draws.Count > 0 && displayedSize == newSize,
                $"Changed feed data repaints the selected row. Draws: {draws.Count}, size: {displayedSize}, expected {newSize}.");
            const uint mouseMove = 0x0200;
            const uint mouseLeave = 0x02A3;
            int painted = draws.Count;
            foreach (Element article in new[] { rows[12], rows[13], rows[12] })
            {
                Rectangle row = sidebar.GetItemRectangle(IndexOf(article));
                int y = row.Top + row.Height / 2;
                SendMessage(sidebar.Handle, mouseMove, 0, (y << 16) | 30);
                sidebar.Update();
                Require(sidebar.HoverHint().StartsWith(article.title + Environment.NewLine) && draws.Count > painted,
                    "Moving between neighboring rows repaints their highlights and updates the hint.");
                painted = draws.Count;
                SendMessage(sidebar.Handle, mouseMove, 0, (y << 16) | 40);
                sidebar.Update();
                Require(draws.Count == painted, "Mouse movement within one row does not repaint it.");
            }
            SendMessage(sidebar.Handle, mouseLeave, 0, 0);
            sidebar.Update();
            Require(draws.EraseCount == 0 && sidebar.HoverHint() == "" && sidebar.SelectedIndex == availableIndex,
                $"Hover transitions preserve selection and never erase the list background. Erasures: {draws.EraseCount}.");
        }

        var versions = Field<ToolStripButton>(form, "pro_mode");
        var authorsButton = Field<ToolStripButton>(form, "show_user_info_button");
        var shortcut = typeof(MainForm).GetMethod("HandleShortcut", BindingFlags.Instance | BindingFlags.NonPublic);
        Require((bool)shortcut.Invoke(form, [Keys.F]) && authorsButton.Checked, "F enables the editor table");
        versions.PerformClick();
        Require(versions.Checked, "Enable revisions before navigation");

        var next = new Element { title = "New arrival" };
        next.FinishStart(core.mysite);
        lock (core.list.list)
            core.list.list.Insert(0, next);
        form.wl.UpdateItems(core, form.current_revision);
        Require(IndexOf(available) == availableIndex, "Feed arrivals leave the currently open article in place");
        Element second = rows[14];
        var baseline = available.page.stable;
        var latest = new WikiRevision
        {
            revid = available.page.curr.revid,
            timestamp = available.page.curr.timestamp,
            size = available.page.curr.size,
            user = "Haffman",
            rand = Tools.FullRandom()
        };
        second.page = new SweepNetPage(core.mysite, second.title)
        {
            list = [baseline, latest], stable = baseline, curr = latest, maxid = latest.revid, is_flagged = true
        };
        second.curr_id = available.curr_id;
        second.stable_id = available.stable_id;
        second.MakeRevisions();
        int nextIndex = IndexOf(second);
        int nextY = sidebar.GetItemRectangle(nextIndex).Y;
        sidebar.SelectedIndex = nextIndex;
        Require(IndexOf(available) == sidebar.Rows.Count - 1 &&
            sidebar.Rows[sidebar.SelectedIndex].Article == second &&
            sidebar.GetItemRectangle(sidebar.SelectedIndex).Y == nextY,
            "Switching articles moves the one just left to the bottom and keeps the new selection in place");
        Require(authorsButton.Checked && versions.Checked, "View toggles stay active through navigation");
        for (int i = 0; i < 60 && form.current_diff?.element != second; i++)
            await Task.Delay(150);
        Require(form.current_diff?.element == second, "Load the second selection before testing paragraph navigation");
        await WaitForRevisionDocument(viewer, evaluate, baseline.revid, latest.revid);
        bool newAuthorShown = false;
        for (int i = 0; i < 50 && !newAuthorShown; i++)
        {
            newAuthorShown = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                Boolean(document.querySelector('.sweep-authors tbody')?.textContent.includes('Haffman'))
                """ }) == "true";
            if (!newAuthorShown)
                await Task.Delay(150);
        }
        Require(newAuthorShown, "The active editor table automatically shows the new article's editors");
        shortcut.Invoke(form, [Keys.F]);
        versions.PerformClick();
        FeedRow[] visitedOrder = sidebar.Rows.ToArray();
        foreach (Element article in new[] { available, second, available, second })
        {
            sidebar.SelectedIndex = IndexOf(article);
            Require(form.current_revision == article && visitedOrder.SequenceEqual(sidebar.Rows),
                "Switching back and forth among visited pages keeps every row in place.");
        }
        await Task.Delay(300);
    }

    private static void SendListMouse(FeedListBox list, string method, Point point)
    {
        typeof(FeedListBox).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(list, [new MouseEventArgs(method == "OnMouseMove" ? MouseButtons.None : MouseButtons.Left, 1, point.X, point.Y, 0)]);
    }

    private sealed class FeedDrawProbe : NativeWindow, IDisposable
    {
        internal int Count { get; private set; }
        internal int EraseCount { get; private set; }
        internal HashSet<int> DrawnRows { get; } = [];

        internal FeedDrawProbe(FeedListBox list) => AssignHandle(list.Handle);

        protected override void WndProc(ref Message message)
        {
            const int reflectedDrawItem = 0x202B;
            const int eraseBackground = 0x0014;
            if (message.Msg == reflectedDrawItem)
            {
                Count++;
                DrawnRows.Add(Marshal.ReadInt32(message.LParam, 8));
            }
            else if (message.Msg == eraseBackground)
                EraseCount++;
            base.WndProc(ref message);
        }

        public void Dispose() => ReleaseHandle();
    }

    private static void TestPendingCounts()
    {
        using var handler = new PendingCountFixture();
        using var site = new MediaWikiSite("https://test.invalid/w/api.php", handler);
        site.Discover();
        var articles = Enumerable.Range(1, 12).Select(i => new Element { title = "Page " + i }).ToArray();
        PendingCountLoader.Load(site, articles, CancellationToken.None);
        var rows = articles.Append(new Element()).Select(a => new FeedRow(a, new FeedState(a), DateTimeOffset.UtcNow)).ToArray();
        Require(WorkList.Ordered(rows, FeedSort.MostPending).First() == rows[11] &&
            WorkList.Ordered(rows, FeedSort.FirstOldest).First() == rows[11] &&
            WorkList.Ordered(rows, FeedSort.LatestOldest).Last() == rows[12] &&
            WorkList.Ordered(rows, FeedSort.FewestPending).Last() == rows[12], "Sort loaded metadata before unknown values.");
        Require(articles.Take(11).All(a => a.PendingCount == 1 && !a.loaded) &&
            articles[11].PendingCount == 2 && articles[11].FirstPendingTimestamp == "2026-03-01T00:00:00Z" &&
            articles[11].LatestEditTimestamp == "2026-04-01T00:00:00Z" && handler.Requests == 2, "The count reaches beyond the seven cached diffs without fetching page text.");
        var cached = articles.Select(a => new Element { title = a.title }).ToArray();
        new CoreOperations { mysite = site }.LoadFeedEditDetails(cached, CancellationToken.None);
        PendingCountLoader.Load(site, cached, CancellationToken.None);
        Require(handler.Requests == 4 && cached.Select(a => a.PendingCount).SequenceEqual(articles.Select(a => a.PendingCount)),
            "One and two pending revisions require no extra requests after loading byte changes.");
        var deep = new Element { title = "Deep", PendingTail = new PendingTail(200, 206) };
        PendingCountLoader.Load(site, [deep], CancellationToken.None);
        Require(deep.PendingCount == 8 && handler.Requests == 9, "Count the cached pair, four batched parents and two older edits.");
    }

    private sealed class PendingCountFixture : HttpMessageHandler
    {
        internal int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
            if (query["meta"] == "siteinfo")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("<api><query><general/></query></api>") });
            Require(query["rvprop"] is "ids|timestamp" or "ids|timestamp|size", "Only revision metadata is requested.");
            Requests++;
            if (query["titles"] == "Deep" || int.TryParse(query["revids"], out int n) && n > 200)
            {
                bool history = query["titles"] == "Deep";
                Require(!history || query["rvstartid"] == "202" && query["rvendid"] == "200", "Bound history by the stable revision.");
                int[] ids = history ? [202, 201] : [int.Parse(query["revids"])];
                string revisions = string.Concat(ids.Select(id => $"<rev revid='{id}' parentid='{id - 1}' timestamp='2026-02-01T00:00:00Z'/>"));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent($"<api><query><pages><page><revisions>{revisions}</revisions></page></pages></query></api>") });
            }
            string xml = query["revids"]?.Contains('|') == true
                ? "<page><revisions><rev revid='121' parentid='120' size='11' timestamp='2026-03-01T00:00:00Z'/></revisions></page>"
                : query["revids"] == "121"
                ? "<page><revisions><rev revid='121' parentid='120' timestamp='2026-03-01T00:00:00Z'/></revisions></page>"
                : string.Concat(Enumerable.Range(1, 12).Select(i =>
                    $"<page title='Page {i}'><flagged stable_revid='{i * 10}'/><revisions><rev size='12' revid='{i * 10 + 2}' " +
                    $"parentid='{i * 10 + (i == 12 ? 1 : 0)}' timestamp='2026-04-01T00:00:00Z'/></revisions></page>"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("<api><query><pages>" + xml + "</pages></query></api>") });
        }
    }

    private static void TestFeedOverview()
    {
        var core = new CoreOperations();
        var reviewed = new Element { reviewed = true, showed = true, loaded = true };
        var reverted = new Element { reviewed = true, rejected = true, showed = true, loaded = true };
        var viewed = new Element { showed = true, loaded = true };
        var loading = new Element();
        var error = new Element { error = true, loaded = true };
        core.list.list.AddRange([viewed, loading, error, new Element { delete_me = true }, new Element { skip_me = true }]);
        core.skipped.items.AddRange([reviewed, reverted, viewed]);
        Require(core.GetFeedOverview() == new FeedOverview(5, 1, 1, 3, 1, 1) && core.GetFeedOverview() is { Remaining: 3, Loaded: 3 },
            "Feed counters distinguish reviewed, reverted, viewed, loading and failed pages, excluding filtered and duplicate rows.");
        reviewed.reviewed = false;
        Require(core.GetFeedOverview().Remaining == 4, "Removing a review mark restores the page to the remaining count.");
        core.Clear();
        Require(core.GetFeedOverview() == default, "Starting a new feed clears its counts.");
    }

    private static void TestReviewedFeedHighlight()
    {
        using var form = new Form { ClientSize = new Size(260, 120) };
        var sidebar = new FeedListBox { Dock = DockStyle.Fill };
        form.Controls.Add(sidebar);
        PrepareWindow(form);
        var core = new CoreOperations();
        var first = new Element { title = "Reviewed one", reviewed = true, showed = true, loaded = true };
        var second = new Element { title = "Reviewed two", reviewed = true, showed = true, loaded = true };
        core.list.list.AddRange([first, second]);
        var list = new WorkList(sidebar);
        list.UpdateItems(core, first);
        sidebar.Update();
        using var draws = new FeedDrawProbe(sidebar);
        list.UpdateItems(core, second);
        sidebar.Update();
        Require(sidebar.DisplayedArticle == second && sidebar.Rows.All(row => row.State.Reviewed) &&
            draws.DrawnRows.Contains(0) && draws.DrawnRows.Contains(1),
            "Switching between reviewed pages repaints both rows and keeps both checkmarks.");

        list.Clear();
        core.Clear();
        typeof(CoreOperations).GetField("wikiProjectFeed", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(core, new WikiProjectFeed("Пример", "0", "all", 0, direction: "older"));
        var older = new Element { title = "Older", PendingSince = "2026-01-01T00:00:00Z", loaded = true };
        var current = new Element { title = "Current", PendingSince = "2026-02-01T00:00:00Z", loaded = true, showed = true };
        var newest = new Element { title = "Newest", PendingSince = "2026-03-01T00:00:00Z", loaded = true };
        core.list.list.AddRange([older, current]);
        list.UpdateItems(core, current);
        core.list.Add(newest);
        list.UpdateItems(core, current);
        Require(sidebar.Rows.Select(row => row.Article).SequenceEqual([newest, current, older]) &&
            sidebar.DisplayedArticle == current && sidebar.SelectedIndex == 1,
            "Newly loaded project matches are inserted by date without changing the selected article.");
        list.UpdateItems(core, older);
        Require(sidebar.Rows.Select(row => row.Article).SequenceEqual([newest, current, older]),
            "Opening another project page preserves the chronological order.");
        Require(sidebar.Rows[0].State.FirstTimestamp == newest.PendingSince && sidebar.Rows[0].PendingAge.Length > 0,
            "The visible age uses the chronological project sort key.");
        older.reviewed = true;
        list.UpdateItems(core, newest);
        Require(sidebar.Rows.Count == 2 && core.GetFeedOverview().Reviewed == 1,
            "Completed project pages leave the queue but remain counted.");
        list.UpdateItems(core, older);
        Require(sidebar.DisplayedArticle == older && sidebar.Rows.Count == 3, "History can reopen a reviewed project page.");
        list.Clear();
        core.Clear();
        typeof(CoreOperations).GetField("wikiProjectFeed", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(core, new WikiProjectFeed("Пример", "0", "all", 0));
        older.reviewed = false;
        core.list.list.AddRange([older, current]);
        list.UpdateItems(core, older);
        older.showed = true;
        core.list.Add(newest);
        list.UpdateItems(core, current);
        Require(sidebar.Rows.Select(row => row.Article).SequenceEqual([older, current, newest]),
            "In category order, visiting a page does not interleave it with newly appended pages.");
    }

    private static async Task CheckManualPageAsync(MainForm form)
    {
        await form.OpenPageForReviewAsync("Уго 24");
        var article = form.current_revision;
        Require(article is { OpenedManually: true, title: "Уго 24" } && article.curr_id > 0 &&
            article.LatestEditTimestamp != null, "Opening a named page selects it outside the configured feed");
        for (int i = 0; i < 60 && form.current_diff?.element != article; i++)
            await Task.Delay(150);
        Require(form.current_diff?.element == article && !article.error && !article.skip_me,
            "The manual page loads in the review viewer");
        await Task.Delay(300);
    }

    private static async Task CheckPreviewImageAsync(MediaWikiSite site, DiffSurface surface, object viewer, MethodInfo evaluate)
    {
        const string title = "Чемпионат СССР по футболу 1963 (класс «Б»)";
        var page = new SweepNetPage(site, title);
        Require(page.LoadRevision(-1), "Read the history of the article from the preview screenshot");
        var article = new Element { title = title, page = page };
        surface.DocumentText = DiffBase.__GetView(new CoreOperations { mysite = site }, page.curr, article, true);
        for (int attempt = 0; attempt < 80; attempt++)
        {
            string state = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                (() => {
                    const image = document.querySelector('.sweep-preview img[src*="thumb.wikimedia.org"][src*="Soccerball.svg"]');
                    if (!image) return false;
                    image.loading = 'eager';
                    return image.complete && image.naturalWidth > 0;
                })()
                """ });
            if (state == "true")
                return;
            await Task.Delay(150);
        }
        throw new Exception("The Wikimedia thumbnail did not load in the real article preview");
    }

    private static async Task CheckDarkPreviewAsync(DiffSurface surface, object viewer, MethodInfo evaluate)
    {
        var ready = new TaskCompletionSource();
        EventHandler loaded = (_, _) => ready.TrySetResult();
        surface.DocumentReady += loaded;
        try
        {
            DesktopTheme.IsDark = true;
            surface.DocumentText = "<html><head>" + sweepnet.Properties.Resources.view_css_style + "</head><body>" +
                """
                <main class="sweep-preview"><div class="mw-parser-output">
                    <style>.mw-parser-output .ambox-delete { background: #f6f7f8; }</style>
                    <div class="ambox ambox-delete" id="notice"><a href="#toc">Deletion notice</a></div>
                    <div id="toc" class="toc"><div class="toctitle"><h2>Contents</h2></div></div>
                    <details class="sweep-summary" open><summary>Title</summary><div>Authors</div>
                    <details class="sweep-comments" open><summary>Notes</summary><ul><li style="height:500px">Long list</li></ul></details></details>
                    <h2 id="section">Section</h2>
                    <a id="internal" href="/wiki/Blue_Moon">Moon</a>
                    <a id="outside" href="https://example.org/">Outside</a>
                </div></main></body></html>
                """;
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
            const string script = """
                (() => {
                    const style = (selector) => getComputedStyle(document.querySelector(selector));
                    return style('#toc').backgroundColor === 'rgb(35, 51, 74)' &&
                        style('#notice').backgroundColor === 'rgb(56, 38, 48)' &&
                        style('#notice a').color === 'rgb(164, 201, 255)' &&
                        ['#section', '#toc h2', '#notice'].every(node => style(node).color === 'rgb(230, 237, 247)');
                })()
                """;
            Require(await (Task<string>)evaluate.Invoke(viewer, [script]) == "true",
                "A dark preview overrides legacy white TOC/notice surfaces and black heading text.");
            Require(surface.FindInPreview(), "Ctrl+F is available on a preview.");
            const string check = """
                (() => {
                    const list = document.querySelector('.sweep-comments ul');
                    const grip = document.querySelector('.sweep-comments-grip');
                    const before = list.clientHeight;
                    grip.setPointerCapture = () => {};
                    grip.onpointerdown({ button: 0, clientY: 10 });
                    grip.onpointermove({ clientY: 60 });
                    grip.onlostpointercapture();
                    if (list.clientHeight !== before + 50) return 'comment drag failed';
                    grip.ondblclick();
                    if (list.clientHeight !== before) return 'comment reset failed';
                    const summary = list.closest('.sweep-summary');
                    const centered = () => {
                        const handle = grip.getBoundingClientRect();
                        return Math.abs(handle.left + handle.width / 2 - innerWidth / 2) < 1;
                    };
                    list.firstElementChild.style.height = '22px';
                    const start = grip.getBoundingClientRect().top;
                    const distance = summary.querySelector('.sweep-summary-body').getBoundingClientRect().height;
                    grip.onpointerdown({ button: 0, clientY: distance });
                    for (let y = distance; y > 0; y -= 3) {
                        grip.onpointermove({ clientY: y });
                        if (!centered() || Math.abs(grip.getBoundingClientRect().top - start + distance - y) > 1)
                            return 'summary grip drift';
                    }
                    grip.onpointermove({ clientY: 0 });
                    grip.onlostpointercapture();
                    if (summary.open || !grip.offsetHeight || !centered()) return 'summary collapse failed';
                    grip.onpointerdown({ button: 0, clientY: 0 });
                    grip.onpointermove({ clientY: 40 });
                    grip.onlostpointercapture();
                    if (!summary.open) return 'summary reopen failed';
                    grip.ondblclick();
                    const input = document.querySelector('input[type=search]');
                    input.value = 'Contents';
                    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
                    const found = getSelection().toString() === 'Contents';
                    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
                    const messages = [];
                    const original = chrome.webview.postMessage;
                    chrome.webview.postMessage = data => messages.push(data);
                    try {
                        document.querySelector('#internal').click();
                        document.querySelector('#outside').click();
                    } finally { chrome.webview.postMessage = original; }
                    return [found, input.parentNode.hidden, messages];
                })()
                """;
            string actual = await (Task<string>)evaluate.Invoke(viewer, [check]);
            Require(actual.StartsWith("[true,true,") && actual.Contains("Blue Moon") && actual.Contains("https://example.org/"),
                "Preview find, close and link targets: " + actual);
        }
        finally
        {
            surface.DocumentReady -= loaded;
            DesktopTheme.IsDark = false;
            surface.ApplyTheme();
        }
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
                "<tr><td class=\"diff-deletedline\"><del id=\"deleted-space\" class=\"diffchange\"> </del></td>" +
                "<td class=\"diff-addedline\"><ins id=\"added-space\" class=\"diffchange\"> </ins></td></tr></table></body></html>";
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10));
            string check = await (Task<string>)evaluate.Invoke(viewer, new object[] { """
                (() => {
                    const buttons = Array.from(document.querySelectorAll('button[data-sweep-move]'));
                    return buttons.length === 2 && buttons[0].textContent === '↪' && buttons[1].textContent === '↩' &&
                        buttons.every(button => {
                            button.click();
                            const name = button.dataset.sweepMove.slice(1);
                            const cell = document.getElementsByName(name)[0].closest('td');
                            return cell.classList.contains('sweep-move-target') &&
                                !cell.closest('tr').classList.contains('sweep-move-target');
                        }) &&
                        ['deleted-space', 'added-space'].every(id => {
                            const space = document.getElementById(id);
                            return space.textContent === ' ' && space.classList.contains('sweep-whitespace') &&
                                space.getBoundingClientRect().width > 0 && getComputedStyle(space, '::after').content === 'none';
                        }) &&
                        getComputedStyle(document.getElementById('deleted-space')).backgroundColor !== 'rgba(0, 0, 0, 0)' &&
                        getComputedStyle(document.getElementById('deleted-space')).backgroundImage === 'none';
                })()
                """ });
            Require(check == "true", "Moved-paragraph controls and whitespace marking in WebView2");
        }
        finally
        {
            surface.DocumentReady -= loaded;
        }
    }

}
