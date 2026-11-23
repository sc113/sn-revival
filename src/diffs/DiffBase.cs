using System;
using System.Collections.Generic;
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
        private static string PreviewBase(CoreOperations aw)
        {
            return "<base href=\"" + HttpUtility.HtmlAttributeEncode(aw.mysite.SiteRoot + aw.mysite.ScriptPath) + "\">";
        }

        public static DiffTemporaryResult _GetDiff(CoreOperations aw, Element el)
        {
            if (el.stable_id > 0) { return __GetDiff(aw, el.page.stable, el.page.curr, el); }
            else { return __GetDiff(aw, el.page.curr, null, el); }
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
                    start_id = -1; end_id = el.page.curr.revid;
                }
                else
                {
                    data = aw.mysite.Compare(from.revid, to.revid);

                    start_id = page.flagged_rev + 1; end_id = el.page.curr.revid;
                }

                String diffrez = "<html><head>" + i18n.GetText("diff_head" + Options.GetOption("diff_style")) + "</head><body width=\"100%\">";

                diffrez += pro_info ? RevisionSummary(fullText ? "Revision text" : "Revision comparison", from, to)
                    : PageSummary(page, start_id, end_id);

                if (!fullText && !WBcallback.CheckVisbleChanges(data) && data.Length > 0) { diffrez += "<div align=\"center\"><b>" + "No noticeable changes".T() + "</b></div>"; }
                diffrez += "<table class=\"sweep-diff\">";
                diffrez += "<colgroup><col class=\"sweep-marker\"><col><col class=\"sweep-marker\"><col></colgroup><tbody>";
                List<DiffPiece> pieces=DiffEditor.SplitIntoPieces(ref data);
                diffrez += data.Length == 0 ? "<tr><td colspan=\"4\"><!--diff_is_empty-->" + "These revisions are the same".T() + "</td></tr>" : data;
                diffrez += "</tbody></table>";
                diffrez += "<br/></body></html>";
                diffrez = FirstDifference.Replace(diffrez, "$1 id=\"first_difference\"$2", 1);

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
                long start_id = el.stable_id > 0 ? el.stable_id : -1;
                string data = aw.mysite.Render(start_id > 0 ? start_id : page.curr.revid);

                String diffrez = "<html><head><meta http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">" + PreviewBase(aw) + Properties.Resources.view_css_style+"</head><body>";
                diffrez += PageSummary(page, start_id + 1, page.curr.revid);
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
                diffrez += pro_info ? RevisionSummary("Revision preview", rev, null)
                    : PageSummary(page, page.flagged_rev + 1, page.curr.revid);
                diffrez += "<main class=\"sweep-preview\">" + data + "</main></body></html>";

                return diffrez;

            }
            catch (Exception) { /*MessageBox.Show(e.Message+"\r\n\r\n"+e.StackTrace);*/ return ""; }
        }
        private static string PageSummary(SweepNetPage page, long first, long last)
        {
            string authors = Tools.GetColoredListOfUsers(page.GetHashtableofcontributors(first, last));
            var result = new System.Text.StringBuilder("<section class=\"sweep-summary\" aria-label=\"")
                .Append(HttpUtility.HtmlAttributeEncode("Change summary".T())).Append("\">")
                .Append("<strong class=\"sweep-summary-title\">").Append(HttpUtility.HtmlEncode("Change summary".T()))
                .Append("</strong><div>").Append(string.Format("{0} edits have been made by: {1}".T(),
                    page.GeCountOfEdits(first, last), authors)).Append("</div>");

            string comment = page.unflagged_count == 1 ? page.GetLastRevision().comm : "";
            if (!string.IsNullOrWhiteSpace(comment))
                result.Append("<div class=\"sweep-comment\"><strong>").Append(HttpUtility.HtmlEncode("Summary".T()))
                    .Append("</strong> ").Append(HttpUtility.HtmlEncode(comment)).Append("</div>");

            return result.Append("<div class=\"sweep-versions\">")
                .Append(VersionTime(page.is_flagged ? "Stable revision" : "First revision", page.list[0]))
                .Append(VersionTime("Current revision", page.curr))
                .Append("</div><div id=\"authors\"></div></section>").ToString();
        }

        private static string RevisionSummary(string title, WikiRevision from, WikiRevision to) =>
            "<section class=\"sweep-summary\"><strong class=\"sweep-summary-title\">" +
            HttpUtility.HtmlEncode(title.T()) + "</strong><div class=\"sweep-versions\">" +
            RevisionDetails(to == null ? "Revision" : "Earlier revision", from) +
            (to == null ? "" : RevisionDetails("Later revision", to)) +
            "</div><div id=\"authors\"></div></section>";

        private static string RevisionDetails(string label, WikiRevision revision) =>
            "<div data-revision-id=\"" + revision.revid + "\">" + VersionTime(label, revision) + "<span>" +
            HttpUtility.HtmlEncode(string.IsNullOrWhiteSpace(revision.user) ? "Hidden author".T() : revision.user) +
            (string.IsNullOrWhiteSpace(revision.comm) ? "" : " · " + HttpUtility.HtmlEncode(revision.comm)) + "</span></div>";

        private static string VersionTime(string label, WikiRevision revision) =>
            "<span><strong>" + HttpUtility.HtmlEncode(label.T()) + "</strong> " +
            HttpUtility.HtmlEncode(Tools.ConvertTimestampToDate(revision.timestamp)) + "</span>";
    }
}
