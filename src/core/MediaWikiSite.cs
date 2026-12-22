using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Xml.Linq;

namespace sweepnet
{
    public sealed class MediaWikiSite : IDisposable
    {
        public static readonly string UserAgent = $"{Version.GetName()}/{Version.GetVersion()} ({Version.RepositoryUrl})";
        internal const string EditTag = "sweep-net";
        private readonly HttpClient client;
        private readonly CookieContainer cookies;
        private readonly Uri configuredUrl;
        private readonly Dictionary<string, string> namespaces = new(StringComparer.OrdinalIgnoreCase);
        private Uri apiUrl;
        private MediaWikiSite wikipediaSessionSource;
        private long received;
        private long sent;

        public string SiteRoot { get { return apiUrl.GetLeftPart(UriPartial.Authority); } }
        internal bool IsRussianWikipedia => apiUrl.IdnHost == "ru.wikipedia.org";
        internal bool IsUkrainianWikipedia => apiUrl.IdnHost == "uk.wikipedia.org";
        internal string PatrolLogUrl => PageUrl("Special:Log") + "&type=review";
        // Q9700479 links these maintenance categories. German Wikipedia uses its local category.
        internal string DisambiguationCategory => apiUrl.IdnHost switch
        {
            "ru.wikipedia.org" => "Страницы значений по алфавиту",
            "uk.wikipedia.org" => "Усі сторінки неоднозначності",
            "en.wikipedia.org" => "All disambiguation pages",
            "de.wikipedia.org" => "Begriffsklärung",
            _ => null
        };
        internal bool HasReviewRight { get; set; }
        internal string AccountName { get; private set; }
        public string ScriptPath { get { return new Uri(apiUrl, ".").AbsolutePath; } }
        public long BytesReceived { get { return Interlocked.Read(ref received); } }
        public long BytesSent { get { return Interlocked.Read(ref sent); } }
        internal string NamespaceId(string prefix) => namespaces.GetValueOrDefault(prefix);

        internal bool CanUseWikipediaSession => IsWikipediaApi(apiUrl);

        private static bool IsWikipediaApi(Uri address) => address != null && address.Scheme == Uri.UriSchemeHttps &&
            address.IsDefaultPort && address.AbsolutePath == "/w/api.php" &&
            address.IdnHost.EndsWith(".wikipedia.org", StringComparison.Ordinal);

        public MediaWikiSite(string address) : this(address, new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            CookieContainer = new CookieContainer(),
            UseCookies = true
        })
        {
        }

        public MediaWikiSite(string address, HttpMessageHandler handler)
        {
            address = address.Trim();
            if (!address.Contains("://"))
                address = "https://" + address;

            Uri url;
            if (!Uri.TryCreate(address, UriKind.Absolute, out url) ||
                (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp) ||
                !string.IsNullOrEmpty(url.UserInfo))
                throw new ArgumentException("Enter a valid HTTPS URL for the wiki.".T());

            if (url.Host == "als.wikipedia.org")
                url = new UriBuilder(url) { Host = "gsw.wikipedia.org" }.Uri;

            configuredUrl = new UriBuilder(url) { Scheme = Uri.UriSchemeHttps, Port = url.IsDefaultPort ? -1 : url.Port }.Uri;
            cookies = (handler as HttpClientHandler)?.CookieContainer ?? new CookieContainer();
            client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        }

        public void Discover()
        {
            string path = configuredUrl.AbsolutePath;
            string directory = path.EndsWith(".php", StringComparison.OrdinalIgnoreCase)
                ? new Uri(configuredUrl, ".").AbsolutePath
                : path.TrimEnd('/') + "/";
            string[] candidates = path.EndsWith("api.php", StringComparison.OrdinalIgnoreCase)
                ? new[] { path }
                : new[] { directory == "/" ? "/w/api.php" : directory + "api.php", directory + "w/api.php", "/w/api.php", "/api.php" };

            foreach (string candidate in candidates.Distinct())
            {
                apiUrl = new UriBuilder(configuredUrl) { Path = candidate, Query = "", Fragment = "" }.Uri;
                try
                {
                    XElement result = Query("action=query&meta=siteinfo&siprop=general|namespaces|namespacealiases");
                    XElement query = result.Element("query");
                    if (query == null || query.Element("general") == null)
                        continue;

                    namespaces.Clear();
                    foreach (XElement ns in query.Elements().Where(node => node.Name == "namespaces" || node.Name == "namespacealiases").Elements("ns"))
                    {
                        string id = (string)ns.Attribute("id");
                        if (id == null)
                            continue;
                        namespaces[ns.Value] = id;
                        string canonical = (string)ns.Attribute("canonical");
                        if (!string.IsNullOrEmpty(canonical))
                            namespaces[canonical] = id;
                    }
                    return;
                }
                catch (HttpRequestException) { }
                catch (System.Xml.XmlException) { }
            }
            throw new InvalidOperationException("MediaWiki API not found. Specify the HTTPS address of api.php.".T());
        }

        public void Login(string user, string password, Func<string, string> askForCode = null, bool remember = false)
        {
            string token = GetToken("login");
            if (!user.Contains('@'))
            {
                LoginAccount(user, password, token, askForCode, remember);
                return;
            }

            XElement login = Post("action=login&lgname=" + Encode(user) +
                "&lgpassword=" + Encode(password) + "&lgtoken=" + Encode(token)).Element("login");
            if ((string)login?.Attribute("result") != "Success")
                throw new InvalidOperationException((string)login?.Attribute("reason") ??
                    (string)login?.Attribute("result") ?? "Wrong login or password!".T());
        }

        private void LoginAccount(string user, string password, string token, Func<string, string> askForCode, bool remember)
        {
            string action = "action=clientlogin&logintoken=" + Encode(token) + "&loginmessageformat=raw";
            XElement login = Post(action + "&username=" + Encode(user) + "&password=" + Encode(password) +
                "&loginreturnurl=" + Encode(SiteRoot + ScriptPath + "index.php") +
                (remember ? "&rememberMe=1" : "")).Element("clientlogin");

            for (int attempt = 0; attempt < 5; attempt++)
            {
                string status = (string)login?.Attribute("status");
                if (status == "PASS")
                    return;
                string message = (string)login?.Attribute("message");
                if (status != "UI")
                    throw new InvalidOperationException(status is "REDIRECT" or "RESTART"
                        ? "This sign-in method requires a browser. Try a bot password.".T()
                        : message ?? "Wrong login or password!".T());

                XElement fields = login.Descendants("fields").FirstOrDefault(node => node.HasElements);
                string field = fields?.Elements().Select(node => (string)node.Attribute("name") ?? node.Name.LocalName)
                    .FirstOrDefault(name => name is "OATHToken" or "EmailAuthToken" or "code" or "token");
                if (field == null || askForCode == null)
                    throw new InvalidOperationException("This verification method is unavailable. Try a bot password.".T());

                string code = askForCode((string)login.Attribute("messagecode") == "oathauth-auth-ui" || field == "OATHToken"
                    ? "Enter the verification code from your authenticator app.".T()
                    : "Enter the verification code requested by the wiki.".T());
                if (string.IsNullOrWhiteSpace(code))
                    throw new OperationCanceledException();

                login = Post(action + "&logincontinue=1&" + field + "=" + Encode(code.Trim())).Element("clientlogin");
            }

            throw new InvalidOperationException("The wiki did not accept the verification code.".T());
        }

        internal WikiSession ExportSession() => new(apiUrl.AbsoluteUri,
            cookies.GetCookies(apiUrl).Cast<Cookie>()
                .Where(cookie => !cookie.Expired)
                .Select(cookie => new WikiCookie(cookie.Name, cookie.Value, cookie.Path, cookie.Expires, cookie.HttpOnly))
                .ToArray());

        internal bool RestoreSession(WikiSession saved)
        {
            if (saved?.Endpoint != apiUrl.AbsoluteUri || saved.Cookies == null)
                return false;

            foreach (WikiCookie item in saved.Cookies)
            {
                if (item.Expires != DateTime.MinValue && item.Expires.ToUniversalTime() <= DateTime.UtcNow)
                    continue;
                try
                {
                    cookies.Add(apiUrl, new Cookie(item.Name, item.Value, item.Path)
                    {
                        Expires = item.Expires,
                        HttpOnly = item.HttpOnly,
                        Secure = true
                    });
                }
                catch (CookieException) { }
            }

            if (cookies.GetCookies(apiUrl).Count == 0)
                return false;
            try { return CheckSession(); }
            catch (MediaWikiException error) when (error.Code == "assertuserfailed") { return false; }
        }

        internal bool ReuseWikipediaSession(MediaWikiSite source)
        {
            if (!CanUseWikipediaSession || !source.CanUseWikipediaSession || apiUrl == source.apiUrl)
                return false;

            wikipediaSessionSource = source.wikipediaSessionSource ?? source;
            try
            {
                if (CheckSession())
                    return true;
            }
            catch (MediaWikiException error) when (error.Code is "assertuserfailed" or "badtoken" or "badcentralauth" or
                "badsession" or "notattached" or "notloggedin" or "unknown_action")
            {
            }
            wikipediaSessionSource = null;
            return false;
        }

        internal string PageUrl(string title) => SiteRoot + ScriptPath + "index.php?title=" +
            Uri.EscapeDataString(title.Trim().Replace(' ', '_'));

        public bool CanReview() => CheckSession() && HasReviewRight;

        internal bool CheckSession()
        {
            HasReviewRight = false;
            AccountName = null;
            XElement user = Query("action=query&meta=userinfo&uiprop=rights&assert=user")
                .Element("query")?.Element("userinfo");
            if (user == null || user.Attribute("anon") != null)
                return false;

            AccountName = (string)user.Attribute("name");
            HasReviewRight = user.Element("rights")?.Elements("r").Any(right => right.Value == "review") == true;
            return true;
        }

        public XElement Query(string query, CancellationToken cancellation = default)
        {
            return ReadApi(new Uri(apiUrl.AbsoluteUri + "?format=xml&" + query), cancellation: cancellation);
        }

        public static string ContinueWith(XElement response)
        {
            XElement continuation = response.Element("continue");
            return continuation == null
                ? null
                : string.Concat(continuation.Attributes().Select(attribute =>
                    "&" + attribute.Name.LocalName + "=" + Encode(attribute.Value)));
        }

        public static string Encode(string value)
        {
            return HttpUtility.UrlEncode(value);
        }

        public static string Number(long value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public string GetText(long revision)
        {
            return ReadRevision("revids=" + Number(revision)).Text;
        }

        public string Compare(long from, long to, bool inline = false, CancellationToken cancellation = default)
        {
            XElement comparison = Query("action=compare&prop=diff&fromrev=" + Number(from) + "&torev=" + Number(to) +
                (inline ? "&difftype=inline" : "") + "&uselang=" + i18n.CurrentLanguage, cancellation).Element("compare");
            if (comparison == null)
                throw new InvalidOperationException("MediaWiki did not return a diff.".T());
            return comparison.Value;
        }

        public string Render(long revision)
        {
            XElement text = Query("action=parse&prop=text&disableeditsection&disablelimitreport&oldid=" + Number(revision) +
                "&uselang=" + i18n.CurrentLanguage)
                .Element("parse")?.Element("text");
            if (text == null)
                throw new InvalidOperationException("MediaWiki did not return a page preview.".T());
            return text.Value;
        }

        public WikiPageRevision ReadRevision(string selector)
        {
            XElement page = Query("action=query&prop=revisions&rvslots=main&rvprop=ids|content&" + selector)
                .Element("query")?.Element("pages")?.Element("page");
            XElement revision = page?.Element("revisions")?.Element("rev");
            XElement slot = revision?.Element("slots")?.Elements("slot")
                .FirstOrDefault(item => (string)item.Attribute("role") == "main");

            if (slot == null || revision.Attribute("texthidden") != null || slot.Attribute("texthidden") != null)
                throw new InvalidOperationException("Error while loading!".T());

            return new WikiPageRevision((string)page.Attribute("title"), (long)revision.Attribute("revid"), slot.Value);
        }

        internal void Thank(long revision)
        {
            XElement result = Write("action=thank&rev=" + Number(revision) + "&source=sweep-net").Element("result");
            if ((int?)result?.Attribute("success") != 1)
                throw new InvalidOperationException("The wiki did not confirm the thanks.".T());
        }

        public void Review(long revision, bool unapprove, string summary)
        {
            if (unapprove && !HasReviewMark(revision))
                throw new InvalidOperationException("This revision has no review mark to remove.".T());
            string comment = ReviewComment(apiUrl.IdnHost, summary, unapprove);
            XElement result = Write("action=review&revid=" + Number(revision) + "&comment=" + Encode(comment) +
                (unapprove ? "&unapprove=1" : "")).Element("review");
            if ((string)result?.Attribute("result") != "Success")
                throw new InvalidOperationException("MediaWiki did not confirm the review change.".T());
            if (unapprove && HasReviewMark(revision))
                throw new InvalidOperationException("The wiki still reports a review mark on this revision.".T());
        }

        private bool HasReviewMark(long revision)
        {
            XElement result = Query("action=query&prop=revisions&rvprop=ids|flagged&revids=" + Number(revision))
                .Descendants("rev").FirstOrDefault(row => (long?)row.Attribute("revid") == revision);
            if (result == null)
                throw new InvalidOperationException("The revision is no longer available.".T());
            return result.Element("flagged") != null;
        }

        internal static string ReviewComment(string host, string summary, bool unapprove = false)
        {
            string plain = (host, unapprove) switch
            {
                ("ru.wikipedia.org", false) => "проверено через Sweep-Net",
                ("ru.wikipedia.org", true) => "отметка снята через Sweep-Net",
                ("uk.wikipedia.org", false) => "перевірено через Sweep-Net",
                ("uk.wikipedia.org", true) => "позначку знято через Sweep-Net",
                (_, false) => "reviewed via Sweep-Net",
                _ => "unreviewed via Sweep-Net"
            };
            string link = host switch
            {
                "ru.wikipedia.org" => "[[Википедия:Sweep-Net|Sweep-Net]]",
                "uk.wikipedia.org" => "[[Вікіпедія:Sweep-Net|Sweep-Net]]",
                _ => "[[:ru:Википедия:Sweep-Net|Sweep-Net]]"
            };
            string credit = plain.Replace("Sweep-Net", link, StringComparison.Ordinal);
            string comment = summary?.Trim() ?? "";
            if (comment.Length == 0 || comment.Equals(plain, StringComparison.OrdinalIgnoreCase))
                return credit;

            string suffix = " (" + credit + ")";
            string oldSuffix = " (" + plain + ")";
            if (comment.EndsWith(oldSuffix, StringComparison.OrdinalIgnoreCase))
                return comment[..^oldSuffix.Length] + suffix;
            return comment.Equals(credit, StringComparison.OrdinalIgnoreCase) ||
                comment.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? comment : comment + suffix;
        }

        public long Edit(string title, long baseRevision, string summary, bool minor, string changes)
        {
            string parameters = "action=edit&title=" + Encode(title) + "&baserevid=" + Number(baseRevision) +
                "&nocreate=1&watchlist=nochange&summary=" + Encode(summary?.Trim()) +
                (minor ? "&minor=1" : "&notminor=1") + changes;
            bool withTag = IsRussianWikipedia;
            XElement result;
            try
            {
                result = Write(withTag ? parameters + "&tags=" + EditTag : parameters);
            }
            catch (MediaWikiException error) when (withTag && error.Code is
                ("badtags" or "taggingnotallowed" or "tags-apply-not-allowed-one" or "tags-apply-no-permission"))
            {
                // The API rejects the tag before saving the edit.
                result = Write(parameters);
            }

            XElement edit = result.Element("edit");
            if ((string)edit?.Attribute("result") != "Success")
                throw new InvalidOperationException("MediaWiki did not confirm the edit.".T());
            if (edit.Attribute("nochange") != null)
                return 0;

            return (long)edit.Attribute("newrevid");
        }

        private XElement Write(string parameters)
        {
            string token = GetToken("csrf");
            try
            {
                return Post(parameters + "&assert=user&maxlag=5&token=" + Encode(token));
            }
            catch (MediaWikiException error) when (error.Code == "badtoken")
            {
                return Post(parameters + "&assert=user&maxlag=5&token=" + Encode(GetToken("csrf")));
            }
        }

        private string GetToken(string type)
        {
            string token = (string)Query("action=query&meta=tokens&type=" + type +
                (type == "csrf" ? "&assert=user" : "")).Element("query")?.Element("tokens")?.Attribute(type + "token");
            if (string.IsNullOrEmpty(token) || (type == "csrf" && token == "+\\"))
                throw new InvalidOperationException("MediaWiki did not return a session token.".T());
            return token;
        }

        private XElement Post(string parameters)
        {
            return ReadApi(apiUrl, "format=xml&" + parameters);
        }

        private XElement ReadApi(Uri target, string parameters = null, CancellationToken cancellation = default)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    Uri requestUrl = target;
                    if (wikipediaSessionSource != null)
                    {
                        // CentralAuth tokens are single-use, including on retries and POST requests.
                        var token = (string)wikipediaSessionSource.Query("action=centralauthtoken&assert=user", cancellation)
                            .Element("centralauthtoken")?.Attribute("centralauthtoken");
                        if (string.IsNullOrEmpty(token))
                            throw new MediaWikiException("badcentralauth", "Could not reuse your Wikipedia session.".T());
                        requestUrl = new Uri(target.AbsoluteUri + (target.Query.Length == 0 ? "?" : "&") +
                            "centralauthtoken=" + Encode(token));
                    }
                    return ParseApi(Request(requestUrl, parameters, cancellation));
                }
                catch (HttpRequestException error) when (attempt == 0 && parameters == null &&
                    error.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or
                        HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
                {
                    TimeSpan delay = error.Data["RetryAfter"] is TimeSpan retryAfter ? retryAfter : TimeSpan.FromSeconds(2);
                    if (delay > TimeSpan.FromSeconds(10))
                        throw;
                    Task.Delay(delay > TimeSpan.Zero ? delay : TimeSpan.Zero, cancellation).GetAwaiter().GetResult();
                }
                catch (MediaWikiException error) when (attempt == 0 && parameters == null && error.Code == "maxlag")
                {
                    Task.Delay(TimeSpan.FromSeconds(5), cancellation).GetAwaiter().GetResult();
                }
                catch (OperationCanceledException error) when (!cancellation.IsCancellationRequested &&
                    error.InnerException is TimeoutException)
                {
                    throw new TimeoutException(WindowsNetworkError.Timeout(client.Timeout, error), error);
                }
                catch (HttpRequestException error) when (error.StatusCode == null)
                {
                    throw new InvalidOperationException(WindowsNetworkError.Describe(error), error);
                }
            }
        }

        private static XElement ParseApi(string data)
        {
            XElement result = XElement.Parse(data, LoadOptions.PreserveWhitespace);
            if (result.Name != "api")
                throw new InvalidOperationException("Unexpected MediaWiki API response.".T());

            XElement error = result.Element("error");
            if (error != null)
                throw new MediaWikiException((string)error.Attribute("code"), (string)error.Attribute("info"));
            return result;
        }

        private string Request(Uri target, string parameters, CancellationToken cancellation)
        {
            using (var request = new HttpRequestMessage(parameters == null ? HttpMethod.Get : HttpMethod.Post, target))
            {
                if (parameters != null)
                {
                    request.Content = new StringContent(parameters, Encoding.UTF8, "application/x-www-form-urlencoded");
                    Interlocked.Add(ref sent, Encoding.UTF8.GetByteCount(parameters));
                }

                using (HttpResponseMessage response = client.SendAsync(request, cancellation).ConfigureAwait(false).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        var error = new HttpRequestException("HTTP " + (int)response.StatusCode + " (" + target.Host + ")", null, response.StatusCode);
                        var retry = response.Headers.RetryAfter;
                        if (retry?.Delta is TimeSpan delta)
                            error.Data["RetryAfter"] = delta;
                        else if (retry?.Date is DateTimeOffset date)
                            error.Data["RetryAfter"] = date - DateTimeOffset.UtcNow;
                        throw error;
                    }

                    byte[] bytes = response.Content.ReadAsByteArrayAsync().ConfigureAwait(false).GetAwaiter().GetResult();
                    Interlocked.Add(ref received, bytes.Length);
                    return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
                }
            }
        }

        public void Dispose()
        {
            client.Dispose();
        }
    }

    public sealed class MediaWikiException : InvalidOperationException
    {
        public string Code { get; }

        public MediaWikiException(string code, string info) : base(code + ": " + info)
        {
            Code = code;
        }
    }

    public sealed class WikiPageRevision
    {
        public string Title { get; }
        public long Id { get; }
        public string Text { get; }

        public WikiPageRevision(string title, long id, string text)
        {
            Title = title;
            Id = id;
            Text = text;
        }
    }

    public sealed class WikiPageEditor
    {
        private readonly MediaWikiSite site;
        public WikiPageRevision Revision { get; private set; }
        private readonly string title;

        public WikiPageEditor(MediaWikiSite site, string title)
        {
            this.site = site;
            this.title = title;
        }

        public void Load()
        {
            Revision = site.ReadRevision("titles=" + MediaWikiSite.Encode(title) + "&rvlimit=1");
        }

        public long Save(string text, string summary, bool minor)
        {
            return site.Edit(Revision.Title, Revision.Id, summary, minor, "&text=" + MediaWikiSite.Encode(text));
        }
    }
}
