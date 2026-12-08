using System;
using System.Collections.Generic;
using System.Web;
using System.Windows.Forms;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Threading.Tasks;

namespace sweepnet
{

    public class DiffPiece
    {
        public int starting { get; set; }
        public string text { get; set; }
    }

    public class DiffEditor
    {
        private readonly CoreOperations core;
        private DiffSurface view;
        private List<DiffPiece> pieces;
        private Element element;
        private List<DiffPiece> applyingPieces;
        private long baseRevision;
        private bool refreshNeeded;

        public DiffEditor(CoreOperations core)
        {
            this.core = core;
        }

        internal void Initialize(List<DiffPiece> pieces, Element element, DiffSurface view)
        {
            this.pieces = pieces?.Select(piece => new DiffPiece { starting = piece.starting, text = piece.text }).ToList();
            this.element = element;
            this.view = view;
            baseRevision = element?.curr_id ?? 0;
            refreshNeeded = false;
        }

        internal void OnDocumentReady()
        {
            if (core.mysite.HasReviewRight && pieces?.Count > 0)
                view.EnableEditing();
        }

        internal bool CanLeave(bool showDraft = true)
        {
            if (view?.HasDraft != true && applyingPieces == null)
                return true;
            if (showDraft)
                view.FocusDraft();
            return false;
        }

        internal void ReloadSavedDiff()
        {
            if (refreshNeeded && CanLeave(showDraft: false))
            {
                refreshNeeded = false;
                core.UpdateDiff(element);
            }
        }

        public void Stop()
        {
            pieces = null;
            element = null;
            refreshNeeded = false;
        }

        internal async void Apply(JsonElement request)
        {
            if (!core.mysite.HasReviewRight || pieces == null || element == null)
                return;
            if (applyingPieces != null)
            {
                if (applyingPieces != pieces)
                    view.EditStatus("Wait.. applying changes..".T());
                return;
            }
            Element target = element;
            List<DiffPiece> currentPieces = pieces;
            long expected = baseRevision;
            var pending = new SortedDictionary<int, string>();
            foreach (JsonElement change in request.GetProperty("pieces").EnumerateArray())
            {
                int id = change.GetProperty("id").GetInt32() - 1;
                if (id < 0 || id >= currentPieces.Count)
                {
                    view.EditStatus("");
                    return;
                }
                string text = change.GetProperty("text").GetString();
                if (text != null && text != currentPieces[id].text)
                    pending[id] = text;
            }
            if (pending.Count == 0)
            {
                view.EditStatus("");
                return;
            }

            bool minor = request.GetProperty("minor").GetBoolean();
            applyingPieces = currentPieces;
            string status = "";
            int[] saved = null;
            try
            {
                await Task.Yield();
                if (pieces != currentPieces || view.IsDisposed)
                    return;
                using var form = TextInputForm.ForEditSummary();
                form.ShowDialog(view.FindForm());
                if (!form.successfully || pieces != currentPieces)
                    return;
                string summary = form.SummaryText;
                view.EditStatus("Wait.. applying changes..".T(), busy: true);
                long edited = await Task.Run(() =>
                {
                    var edit = core.PageCreate(target.page.title);
                    edit.Load();
                    if (edit.Revision.Id != expected)
                        throw new InvalidOperationException("The page has changed. Reload the diff and try again.".T());

                    var lines = SplitLines(edit.Revision.Text).ToList();
                    foreach (var change in pending.Reverse())
                    {
                        DiffPiece piece = currentPieces[change.Key];
                        int index = piece.starting - 1;
                        string[] original = SplitLines(piece.text);
                        if (index < 0 || index + original.Length > lines.Count ||
                            !lines.GetRange(index, original.Length).SequenceEqual(original))
                            throw new InvalidOperationException("The page has changed. Reload the diff and try again.".T());
                        lines.RemoveRange(index, original.Length);
                        lines.InsertRange(index, SplitLines(change.Value));
                    }
                    return edit.Save(string.Join("\n", lines), summary, minor);
                });
                if (edited > 0)
                {
                    target.SetSavedRevision(edited);
                    if (pieces == currentPieces)
                    {
                        baseRevision = edited;
                        refreshNeeded = true;
                    }
                }
                // A single save can insert or remove lines above an open draft.
                int offset = 0;
                for (int index = 0; index < currentPieces.Count; index++)
                {
                    DiffPiece piece = currentPieces[index];
                    piece.starting += offset;
                    if (pending.TryGetValue(index, out string replacement))
                    {
                        offset += SplitLines(replacement).Length - SplitLines(piece.text).Length;
                        piece.text = replacement;
                    }
                }
                status = "The changes have been successfully applied! You can now review the page.".T();
                saved = pending.Keys.Select(index => index + 1).ToArray();
            }
            catch (Exception error)
            {
                status = error.Message;
            }
            finally
            {
                applyingPieces = null;
                if (pieces == currentPieces && !view.IsDisposed)
                    view.EditStatus(status, saved: saved);
            }
        }

        private static string[] SplitLines(string text) => text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

        private static readonly Regex DiffRows = new Regex(@"<tr\b[^>]*>[\s\S]*?</tr>", RegexOptions.Compiled);
        private static readonly Regex DiffCells = new Regex("<td\\b(?<attrs>[^>]*)>(?<body>[\\s\\S]*?)</td>", RegexOptions.Compiled);
        private static readonly Regex LineNumber = new Regex(@"\d+", RegexOptions.Compiled);

        public static List<DiffPiece> SplitIntoPieces(ref string data)
        {
            var pieces = new List<DiffPiece>();
            int line = 0;
            string editLabel = HttpUtility.HtmlAttributeEncode("Edit this line".T());
            data = DiffRows.Replace(data, row =>
            {
                MatchCollection cells = DiffCells.Matches(row.Value);
                if (cells.Count == 0)
                    return row.Value;

                Match cell = cells[cells.Count - 1];
                string attributes = cell.Groups["attrs"].Value;
                string body = cell.Groups["body"].Value;
                if (attributes.Contains("diff-lineno"))
                {
                    if (!int.TryParse(LineNumber.Match(body).Value, NumberStyles.None, CultureInfo.InvariantCulture, out line))
                        line = 0;
                }
                else if (line > 0 && (attributes.Contains("diff-addedline") ||
                    (attributes.Contains("diff-context") && !attributes.Contains("diff-side-deleted"))))
                {
                    int currentLine = line++;
                    if (!attributes.Contains("diff-addedline"))
                        return row.Value;

                    string content = HttpUtility.HtmlDecode(Tools.StripHtmlTags(body));
                    pieces.Add(new DiffPiece { starting = currentLine, text = content });
                    int id = pieces.Count;
                    string button = "<button type=\"button\" class=\"sweep-edit\" data-sweep-edit=\"" + id +
                        "\" title=\"" + editLabel + "\" aria-label=\"" + editLabel + "\">✎</button>";
                    return row.Value.Remove(cell.Groups["body"].Index, body.Length).Insert(
                        cell.Groups["body"].Index, button + "<div class=\"sweep-line-source\">" + body + "</div>");
                }
                return row.Value;
            });
            return pieces;
        }
    }
}
