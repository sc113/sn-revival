using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Web;
using System.Xml.Linq;



namespace sweepnet
{
    static class WBcallback
    {
        static Regex _htmlRegex = new Regex("<.*?>", RegexOptions.Compiled);
        static Regex _linkRegex = new Regex(@"\[\[([^][<>|]+)(?=\||\]\])", RegexOptions.Compiled);

        internal static string UserPage(string name) => Tools.IsAnonymousEditor(name)
            ? "Special:Contributions/" + name
            : "User:" + name;

        internal static string UserLink(MediaWikiSite site, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return HttpUtility.HtmlEncode("Hidden author".T());

            return "<a class=\"sweep-user-link\" data-sweep-user=\"true\" href=\"" +
                HttpUtility.HtmlAttributeEncode(site.PageUrl(UserPage(name))) + "\">" + HttpUtility.HtmlEncode(name) + "</a>";
        }

        public static string ProcessPage(string html, MediaWikiSite site)
        {
            int id = 0;
            return _linkRegex.Replace(html, match =>
            {
                string title = HttpUtility.HtmlDecode(match.Groups[1].Value);
                int colon = title.IndexOf(':');
                if (colon >= 0 && colon < 4 &&
                    site.NamespaceId(title[..colon]) == null)
                    return match.Value;

                id++;
                return "[[<a id=\"id" + id + "\" style=\"text-decoration:none;font-weight:normal;color:#0645AD\" " +
                    "href=\"" + HttpUtility.HtmlAttributeEncode(site.PageUrl(title)) + "\" data-sweep-link=\"true\" title=\"" +
                    HttpUtility.HtmlAttributeEncode("Check the page. Ctrl+click to open it in your browser.".T()) + "\">" +
                    HttpUtility.HtmlEncode(title) + "</a>";
            });
        }

        public static bool CheckVisbleChanges(String data)
        {
            return Regex.IsMatch(data, @"class=""diff-(?:addedline|deletedline)(?:\s|"")");
        }

        public static string StripTags(string source)
        {
            return _htmlRegex.Replace(source, string.Empty);
        }

        internal static (bool Exists, string Text) CheckLink(MediaWikiSite site, string title)
        {
            int colon = title.IndexOf(':');
            bool file = colon >= 0 && site.NamespaceId(title[..colon]) == "6";

            XElement page = site.Query("action=query&prop=" + (file ? "imageinfo" : "info|revisions&rvdir=newer&rvlimit=1&rvprop=user|timestamp") +
                "&titles=" + MediaWikiSite.Encode(title.Replace(' ', '_'))).Element("query")?.Element("pages")?.Element("page");
            bool exists = page != null && (file
                ? page.Element("imageinfo")?.Element("ii") != null
                : page.Attribute("missing") == null && page.Attribute("invalid") == null);

            string message = file ? (exists ? "file \"{0}\" exists" : "file \"{0}\" does not exist")
                : (exists ? "page \"{0}\" exists" : "page \"{0}\" does not exist");
            string text = string.Format(message.T(), title);
            XElement first = page?.Element("revisions")?.Element("rev");
            if (!file && exists && DateTimeOffset.TryParse((string)first?.Attribute("timestamp"),
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created))
            {
                string date = created.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss zzz", CultureInfo.InvariantCulture);
                text += Environment.NewLine + Environment.NewLine + string.Format("Created: {0}".T(), date) +
                    Environment.NewLine + string.Format("Creator: {0}".T(), (string)first?.Attribute("user") ?? "Hidden author".T());
            }
            return (exists, text);
        }

        internal static async Task ShowLink(CoreOperations aw, string title, string id, DiffSurface view)
        {
            try
            {
                var status = await Task.Run(() => CheckLink(aw.mysite, title));
                if (view?.IsDisposed == true)
                    return;
                if (!string.IsNullOrEmpty(id))
                    view?.SetLinkStatus(id, status.Exists);
                MessageBox.Show(view?.FindForm(), status.Text, "Result".T());
            }
            catch (Exception error)
            {
                if (view?.IsDisposed != true)
                    MessageBox.Show(view?.FindForm(), error.Message, "Error".T());
            }
        }
    }
}
