using System;
using System.Collections.Generic;
using System.Collections;
using System.Text;
using System.Globalization;
using System.Xml.Linq;
using System.Linq;

namespace sweepnet
{
    public class AuthorsRequestResult
    {
        public List<AuthorsRequestResultItem> items { get; set; }
        public SweepNetPage page { get; set; }
        public long start { get; set; }
        public long end { get; set; }
        public bool ready { get; set; }
        public bool error { get; set; }
    }

    public class AuthorsRequestResultItem
    {
        public string user { get; set; }
        public string timestamp { get; set; }
        public int edits { get; set; }
        public bool banned { get; set; }
        public List<string> groups { get; set; }
    }

    public class AuthorsRequests
    {
        private CoreOperations aw = null;
        public AuthorsRequestResult result = null;

        public AuthorsRequests(CoreOperations aw_)
        {
            aw = aw_;
        }

        public void RequestAuthors(SweepNetPage page, long start, long end)
        {
            if (aw == null) return;

            if (result != null && result.page == page && start == result.start && end == result.end)
            {
                if (result.ready)
                    aw.events.Push("AuthorsReady" + start + "_" + end);
                return;
            }
            var request = new AuthorsRequestResult { page = page, start = start, end = end };
            result = request;
            _ = System.Threading.Tasks.Task.Run(() => LoadAuthors(request));
        }

        public List<AuthorsRequestResultItem> _Work(SweepNetPage page, long start_id, long end_id)
        {
            try
            {
                List<AuthorsRequestResultItem> result = new List<AuthorsRequestResultItem>();

                string[] names = page.GetHashtableofcontributors(start_id + 1, end_id).Keys.Cast<string>()
                    .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToArray();
                for (int offset = 0; offset < names.Length; offset += 50)
                {
                    string users = string.Join("|", names.Skip(offset).Take(50).Select(MediaWikiSite.Encode));
                    XElement list = aw.mysite.Query("action=query&list=users&ususers=" + users +
                        "&usprop=groups|editcount|registration|blockinfo").Element("query")?.Element("users");
                    if (list == null)
                        return null;

                    foreach (XElement user in list.Elements("user"))
                    {
                        if (user.Attribute("missing") != null || user.Attribute("invalid") != null)
                            continue;
                        result.Add(new AuthorsRequestResultItem
                        {
                            user = (string)user.Attribute("name"),
                            edits = (int?)user.Attribute("editcount") ?? 0,
                            timestamp = (string)user.Attribute("registration") ?? "",
                            banned = user.Attribute("blockid") != null,
                            groups = user.Element("groups")?.Elements("g")
                                .Select(group => group.Value).Where(group => group != "*").ToList() ?? new List<string>()
                        });
                    }
                }
                return result;

            }
            catch
            {
                return null;
            }
        }

        private void LoadAuthors(AuthorsRequestResult request)
        {
            request.items = _Work(request.page, request.start, request.end);
            if (result != request)
                return;
            request.error = request.items == null;
            request.ready = true;
            aw.events.Push("AuthorsReady" + request.start + "_" + request.end);
        }

        public static string MakeUpTable(AuthorsRequestResult result)
        {
            var table = new StringBuilder("<details class=\"sweep-authors\" open><summary class=\"sweep-fold\">")
                .Append(SafeLabel("Editor details")).Append("</summary>");
            if (result?.items == null || result.error)
                return table.Append("<p class=\"sweep-authors-note\">").Append(SafeLabel("Could not load editor details."))
                    .Append("</p></details>").ToString();
            if (result.items.Count == 0)
                return table.Append("<p class=\"sweep-authors-note\">").Append(SafeLabel("No registered editors to display."))
                    .Append("</p></details>").ToString();

            table.Append("<div class=\"sweep-authors-grid\"><table><thead><tr>");
            foreach (var (column, style) in new[]
            {
                ("User", "sweep-author-name"), ("Edit count", "sweep-author-count"), ("Registered", "sweep-author-date"),
                ("User groups", ""), ("Block status", "sweep-author-block")
            })
                table.Append("<th scope=\"col\" class=\"").Append(style).Append("\">").Append(SafeLabel(column)).Append("</th>");
            table.Append("</tr></thead><tbody>");

            foreach (AuthorsRequestResultItem item in result.items.OrderBy(item => Tools.IsAnonymousEditor(item.user))
                .ThenByDescending(item => item.edits).ThenBy(item => item.user, StringComparer.CurrentCultureIgnoreCase))
            {
                string date = DateTimeOffset.TryParse(item.timestamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out DateTimeOffset registered)
                    ? registered.UtcDateTime.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : "—";
                table.Append("<tr><th scope=\"row\" class=\"sweep-author-name\">").Append(WBcallback.UserLink(result.page.Site, item.user))
                    .Append("</th><td class=\"sweep-author-count\">").Append(item.edits.ToString("N0", CultureInfo.CurrentCulture))
                    .Append("</td><td class=\"sweep-author-date\">").Append(date)
                    .Append("</td><td>");
                AppendGroups(table, item.groups);
                table.Append("</td><td class=\"sweep-author-block\"><span class=\"")
                    .Append(item.banned ? "sweep-user-blocked" : "sweep-user-clear").Append("\">")
                    .Append(SafeLabel(item.banned ? "Blocked" : "Clear of blocks"))
                    .Append("</span></td></tr>");
            }
            return table.Append("</tbody></table></div></details>").ToString();
        }

        private static string SafeLabel(string text) => Tools.HtmlEncode(text.T());

        private static void AppendGroups(StringBuilder table, List<string> groups)
        {
            table.Append("<div class=\"sweep-user-groups\">");
            if (groups.Count == 0)
                table.Append("<span class=\"sweep-author-empty\">—</span>");
            else if (groups.Contains("bot") && groups.Any(group => group != "bot"))
            {
                AppendGroup(table, "bot");
                string label = System.Web.HttpUtility.HtmlAttributeEncode("Other groups".T());
                table.Append("<details class=\"sweep-bot-groups\"><summary title=\"").Append(label)
                    .Append("\" aria-label=\"").Append(label).Append("\"></summary><div class=\"sweep-user-groups\">");
                foreach (string group in groups.Where(group => group != "bot"))
                    AppendGroup(table, group);
                table.Append("</div></details>");
            }
            else
            {
                foreach (string group in groups)
                    AppendGroup(table, group);
            }
            table.Append("</div>");
        }

        private static void AppendGroup(StringBuilder table, string group) =>
            table.Append("<span class=\"sweep-user-group").Append(GroupStyle(group)).Append("\">")
                .Append(SafeLabel(GroupLabel(group))).Append("</span>");

        private static string GroupStyle(string group) => group switch
        {
            "bot" or "flood" => " sweep-group-bot",
            "temp" => " sweep-group-temp",
            "editor" or "patroller" or "autoreview" or "autopatrolled" or "reviewer" or "rollbacker" or
                "suppressredirect" or "filemover" => " sweep-group-review",
            "sysop" or "bureaucrat" or "engineer" or "interface-admin" or "checkuser" or "oversight" or "steward" or
                "temporary-account-viewer" or "closer" or "suppress" =>
                " sweep-group-admin",
            _ => ""
        };

        private static string GroupLabel(string group) => group switch
        {
            "sysop" => "Administrator",
            "editor" or "patroller" => "Patroller",
            "autoreview" or "autopatrolled" => "Autopatrolled",
            "bot" => "Bot",
            "bureaucrat" => "Bureaucrat",
            "engineer" => "Engineer",
            "interface-admin" => "Interface administrator",
            "rollbacker" => "Rollbacker",
            "temp" => "Temporary account",
            "uploader" => "File uploader",
            "autoconfirmed" or "confirmed" => "Confirmed",
            "user" => "Registered user",
            _ => group
        };
    }
}
