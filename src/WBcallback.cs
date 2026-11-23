using System;
using System.Collections.Generic;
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

        internal static string UserPage(string name) => Tools.IsValidIPAddress(name) || name.StartsWith("~", StringComparison.Ordinal)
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
                    !Tools.name_to_namespace.ContainsKey(title.Substring(0, colon).ToLowerInvariant()))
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

        private static (bool IsFile, bool Exists) CheckLink(CoreOperations aw, string title)
        {
            String text = title;//StripTags(he.InnerText).Trim();

            bool file = false;
            if (title.Contains(":"))
            {
                string j = title.Substring(0, title.IndexOf(":")).ToLowerInvariant();
                if (Tools.name_to_namespace.ContainsKey(j) && Tools.name_to_namespace[j].Equals("6"))
                {
                    file = true;
                }
            }

            XElement page = aw.mysite.Query("action=query&prop=" + (file ? "imageinfo" : "info") +
                "&titles=" + MediaWikiSite.Encode(text.Replace(' ', '_'))).Element("query")?.Element("pages")?.Element("page");
            bool ok = page != null && (file
                ? page.Element("imageinfo")?.Element("ii") != null
                : page.Attribute("missing") == null && page.Attribute("invalid") == null);

            return (file, ok);
        }

        internal static async Task ShowLink(CoreOperations aw, string title, string id, DiffSurface view)
        {
            try
            {
                var status = await Task.Run(() => CheckLink(aw, title));
                if (view?.IsDisposed == true)
                    return;
                if (!string.IsNullOrEmpty(id))
                    view?.SetLinkStatus(id, status.Exists);
                string message = status.IsFile
                    ? (status.Exists ? "file \"{0}\" exists" : "file \"{0}\" does not exist")
                    : (status.Exists ? "page \"{0}\" exists" : "page \"{0}\" does not exist");
                MessageBox.Show(view?.FindForm(), string.Format(message.T(), title), "Result".T());
            }
            catch (Exception error)
            {
                if (view?.IsDisposed != true)
                    MessageBox.Show(view?.FindForm(), error.Message, "Error".T());
            }
        }
    }
}
