using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace sweepnet
{
    class DiffTemporaryResult
    {
        public string data;
        public List<DiffPiece> pieces;

        public DiffTemporaryResult(string a, List<DiffPiece> b)
        {
            data = a; pieces = b;
        }
    }

    static class DiffBase
    {
        private static readonly Regex FirstDifference = new Regex("(<(?:span|ins|del))( class=\"diffchange)");
        private static readonly Regex ChangedLine = new Regex("(<td)( class=\"diff-(?:addedline|deletedline))");
        private static readonly Regex SectionComment = new Regex(@"^/\*(.*?)\*/\s*");
        private static string PreviewBase(CoreOperations aw)
        {
            return "<base href=\"" + HttpUtility.HtmlAttributeEncode(aw.mysite.SiteRoot + aw.mysite.ScriptPath) + "\">";
        }

        public static DiffTemporaryResult _GetDiff(CoreOperations aw, Element el)
        {
            var baseline = el.ComparisonBase;
            return baseline == null ? __GetDiff(aw, el.page.curr, null, el)
                : __GetDiff(aw, baseline, el.page.curr, el);
        }

        public static DiffTemporaryResult __GetDiff(CoreOperations aw, WikiRevision from, WikiRevision to, Element el, bool pro_info = false)
        {
            DiffTemporaryResult result = null;
            try
            {
                SweepNetPage page = el.page;
                if (page.list.Count == 0) { return result; }
                String data = "";
                long start_id, end_id;
                if (from == null) { from = to; to = null; }
                if (from == null) { return result; }

                bool fullText = to == null || from.revid == to.revid;
                if (fullText)
                {
                    data = aw.mysite.GetText(from.revid);
                    data = "<tr width=\"100%\"><td width=\"100%\" colspan=\"4\">" + HttpUtility.HtmlEncode(data).Replace("\n", "<br />") + "</td></tr>";
                    start_id = -1; end_id = from.revid;
                }
                else
                {
                    data = aw.mysite.Compare(from.revid, to.revid);

                    start_id = from.revid + 1; end_id = to.revid;
                }

                string comparison = fullText ? "" : $" data-sweep-comparison=\"{from.revid}:{to.revid}\"";
                String diffrez = "<html><head>" + i18n.GetText("diff_head" + Options.GetOption("diff_style")) +
                    "</head><body" + comparison + ">";

                diffrez += pro_info ? RevisionSummary(page, fullText ? "Revision text" : "Revision comparison", from, fullText ? null : to)
                    : PageSummary(page, start_id, end_id, fullText ? from.size : to.size - from.size, fullText);

                if (!fullText && !WBcallback.CheckVisbleChanges(data) && data.Length > 0) { diffrez += "<div align=\"center\"><b>" + "No noticeable changes".T() + "</b></div>"; }
                diffrez += "<table class=\"sweep-diff\">";
                diffrez += "<colgroup><col class=\"sweep-marker\"><col><col class=\"sweep-marker\"><col></colgroup><tbody>";
                List<DiffPiece> pieces=DiffEditor.SplitIntoPieces(ref data);
                diffrez += data.Length == 0 ? "<tr><td colspan=\"4\"><!--diff_is_empty-->" + "These revisions are the same".T() + "</td></tr>" : data;
                diffrez += "</tbody></table>";
                diffrez += "<br/></body></html>";
                if (FirstDifference.IsMatch(diffrez))
                    diffrez = FirstDifference.Replace(diffrez, "$1 id=\"first_difference\"$2", 1);
                else
                    diffrez = ChangedLine.Replace(diffrez, "$1 id=\"first_difference\"$2", 1);

                diffrez = (Options.GetOptionInt("check_links") == 1 ? WBcallback.ProcessPage(diffrez, aw.mysite) : diffrez);

                return new DiffTemporaryResult(diffrez, pieces);

            }
            catch (Exception) {
                return result;
            }
        }

        public static String _GetView(CoreOperations aw, Element el)
        {
            try
            {
                SweepNetPage page = el.page;
                if (page.list.Count == 0) { return ""; }
                var baseline = el.ComparisonBase;
                string data = aw.mysite.Render(page.curr.revid);

                String diffrez = "<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">" + PreviewBase(aw) + Properties.Resources.view_css_style+"</head><body>";
                diffrez += PageSummary(page, (baseline?.revid ?? -1) + 1, page.curr.revid, page.curr.size - (baseline?.size ?? 0));
                diffrez += "<main class=\"sweep-preview\">" + data + "</main></body></html>";

                return diffrez;

            }
            catch (Exception) { return ""; }
        }

        public static String __GetView(CoreOperations aw, WikiRevision rev, Element el, bool pro_info = false)
        {
            try
            {
                SweepNetPage page = el.page;
                if (page.list.Count == 0) { return ""; }
                string data = aw.mysite.Render(rev.revid);

                String diffrez = "<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">" + PreviewBase(aw) + Properties.Resources.view_css_style + "</head><body>";
                diffrez += pro_info ? RevisionSummary(page, "Revision preview", rev, null)
                    : PageSummary(page, page.flagged_rev + 1, page.curr.revid, page.curr.size - (page.stable?.size ?? 0));
                diffrez += "<main class=\"sweep-preview\">" + data + "</main></body></html>";

                return diffrez;

            }
            catch (Exception) { /*MessageBox.Show(e.Message+"\r\n\r\n"+e.StackTrace);*/ return ""; }
        }
        internal static string PageMessage(string title, string message) =>
            "<html><body>" + SummaryHeading(title, null) + "<p>" +
            HttpUtility.HtmlEncode(message) + "</p></details></body></html>";

        private static StringBuilder SummaryHeading(string title, int? size, bool isDelta = true)
        {
            var html = new StringBuilder("<details class=\"sweep-summary\" open>")
                .Append("<summary class=\"sweep-fold sweep-page-heading\"><h1><span id=\"sweep-title\">")
                .Append(HttpUtility.HtmlEncode(title.Replace('_', ' '))).Append("</span>");
            if (size is int bytes)
            {
                string badgeStyle = isDelta && bytes > 0 ? " added" : isDelta && bytes < 0 ? " removed" : "";
                string formatted = isDelta ? bytes.ToString("+#;-#;0") : bytes.ToString();
                html.Append("<span class=\"sweep-size").Append(badgeStyle).Append("\" title=\"")
                    .Append(HttpUtility.HtmlAttributeEncode((isDelta ? "Size change" : "Revision size").T()))
                    .Append("\">").Append(HttpUtility.HtmlEncode(string.Format("{0} bytes".T(), formatted)))
                    .Append("</span>");
            }
            return html.Append("</h1></summary>");
        }

        private static string PageSummary(SweepNetPage page, long first, long last, int sizeDelta, bool fullText = false)
        {
            string authors = Tools.GetColoredListOfUsers(page.Site, page.GetHashtableofcontributors(first, last));
            var result = SummaryHeading(page.title, sizeDelta, isDelta: !fullText);
            if (fullText && page.stable == null)
                result.Append("<div class=\"sweep-summary-mode\">")
                    .Append(HttpUtility.HtmlEncode((page.list.Count == 1 ? "Wikitext of the first revision" : "Revision text").T()))
                    .Append("</div>");
            result.Append("<div>").Append(string.Format("Edits — {0} · Editors — {1}".T(),
                    page.GeCountOfEdits(first, last), authors)).Append("</div>");

            result.Append("<div class=\"sweep-versions\">")
                .Append(VersionTime(page.is_flagged ? "Stable revision" : "First revision", page.list[0]))
                .Append(VersionTime("Current revision", page.curr))
                .Append("</div>");
            AppendEditComments(result, page, first, last);
            return result.Append("<div id=\"authors\"></div></details>").ToString();
        }

        private static string RevisionSummary(SweepNetPage page, string title, WikiRevision from, WikiRevision to)
        {
            var result = SummaryHeading(page.title, to != null ? to.size - from.size : from.size, isDelta: to != null)
                .Append("<div class=\"sweep-summary-mode\">").Append(HttpUtility.HtmlEncode(title.T()))
                .Append("</div><div class=\"sweep-versions\">")
                .Append(RevisionDetails(page.Site, to == null ? "Revision" : "Earlier revision", from));
            if (to != null)
                result.Append(RevisionDetails(page.Site, "Later revision", to));
            result.Append("</div>");
            AppendEditComments(result, page, to == null ? from.revid : from.revid + 1, to?.revid ?? from.revid);
            return result.Append("<div id=\"authors\"></div></details>").ToString();
        }

        private static void AppendEditComments(StringBuilder html, SweepNetPage page, long first, long last)
        {
            var comments = page.list.Where(revision => revision.revid >= first && revision.revid <= last)
                .Reverse().Select(revision => (Revision: revision, Text: EditComment(revision.comm)))
                .Where(comment => comment.Text.Length > 0 || comment.Revision.Tags.Length > 0).ToArray();
            if (comments.Length == 0)
                return;

            html.Append("<details class=\"sweep-comments\" open><summary class=\"sweep-fold\">")
                .Append(HttpUtility.HtmlEncode((comments.Length == 1 ? "Summary" : "Edit summaries").T()))
                .Append("</summary><ul>");
            foreach (var (revision, comment) in comments)
            {
                html.Append("<li class=\"sweep-comment\" data-comment-revision=\"").Append(revision.revid).Append("\">");
                if (DateTimeOffset.TryParse(revision.timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var timestamp))
                {
                    html.Append("<time class=\"sweep-comment-time\" datetime=\"")
                        .Append(timestamp.ToString("O", CultureInfo.InvariantCulture)).Append("\">")
                        .Append(timestamp.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)).Append("</time>");
                }
                html.Append("<span>");
                if (comments.Length > 1)
                    html.Append("<strong>").Append(WBcallback.UserLink(page.Site, revision.user)).Append("</strong> ");
                html.Append(HttpUtility.HtmlEncode(comment));
                foreach (string tag in revision.Tags)
                    html.Append(" <small class=\"sweep-edit-tag\">").Append(HttpUtility.HtmlEncode(tag)).Append("</small>");
                html.Append("</span></li>");
            }
            html.Append("</ul></details>");
        }

        private static string EditComment(string comment)
        {
            string value = comment?.Trim() ?? "";
            Match match = SectionComment.Match(value);
            if (!match.Success)
                return value;

            string section = match.Groups[1].Value.Trim();
            string summary = value[match.Length..];
            if (section.Length == 0)
                return summary;
            return summary.Length == 0 ? section : section + " → " + summary;
        }

        private static string RevisionDetails(MediaWikiSite site, string label, WikiRevision revision) =>
            "<div data-revision-id=\"" + revision.revid + "\">" + VersionTime(label, revision) + "<span>" +
            WBcallback.UserLink(site, revision.user) + "</span></div>";

        private static string VersionTime(string label, WikiRevision revision) =>
            "<span><strong>" + HttpUtility.HtmlEncode(label.T()) + "</strong> " +
            HttpUtility.HtmlEncode(Tools.ConvertTimestampToDate(revision.timestamp)) + "</span>";
    }
}
