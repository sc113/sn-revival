using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace sweepnet
{
    public class ElementSet
    {
        public List<Element> list = new List<Element>(); // впереди
        public List<Element> waslist = new List<Element>(); // уже показанные
        public List<long> waslist_revid = new List<long>();

        public void Add(Element e)
        {
            list.Add(e);
        }

        public void Insert(int pos, Element e)
        {
            list.Insert(pos, e);
        }

        public void Check()
        {
            lock (list)
                list.RemoveAll(entry => entry.delete_me);
        }

        public void Remove(int id)
        {
            waslist.RemoveAt(id);
        }

        public void Remove2(int id)
        {
            list.RemoveAt(id);
        }

        public void ClearAll()
        {
            list.Clear();
            waslist.Clear();
            waslist_revid.Clear();
        }

        public int Count
        {
            get
            {
                return list.Count;
            }
        }

        public Element this[int index]
        {
            set { list[index] = value; }
            get { return list[index]; }
        }
    }

    internal sealed record FeedEditDetails(long RevisionId, string Timestamp, int? SizeChange);

    public class Element
    {
        public String title;
        public SweepNetPage page;
        public long stable_id, curr_id;
        public int diff_size;
        public int page_size;
        public int size;
        public int ns;
        public Thread main_thread = null;
        public bool delete_me = false; //если true, ElementSet удалит элемент при следующей проверке
        public bool skip_me = false;
        public bool check = false; //перепроверить соответствие списку после загрузки списка версий страницы

        public bool reviewed = false, rejected = false, showed = false, loaded = false;
        public bool skipped = false, error = false;
        internal bool OpenedManually;
        internal bool UnreviewedOnly;
        internal WikiRevision ComparisonBase => UnreviewedOnly ? page?.stable : page?.ComparisonBase;
        internal bool RetainAfterEditOrReview;
        internal (long Stable, long Current)? TechnicalMatch;

        internal void SetSavedRevision(long revision)
        {
            RetainAfterEditOrReview = true;
            reviewed = false;
            curr_id = revision;
        }
        internal FeedEditDetails FeedEdit;
        internal string PendingSince;
        internal volatile PendingDetails Pending;
        internal volatile PendingTail PendingTail;
        internal long NextCountAttempt;
        internal int? PendingCount => reviewed ? 0 : page?.curr != null && !error ? page.unflagged_count : Pending?.Count;
        internal string FirstPendingTimestamp
        {
            get
            {
                if (reviewed) return null;
                var history = page?.list;
                int count = page?.unflagged_count ?? 0;
                return history != null && count > 0 && count <= history.Count ? history[^count].timestamp : Pending?.FirstTimestamp ?? PendingSince;
            }
        }
        internal string QueryEditTimestamp;
        internal string LatestEditTimestamp => page?.curr?.timestamp ?? QueryEditTimestamp ?? FeedEdit?.Timestamp;

        internal int? LatestEditSizeChange
        {
            get
            {
                var latest = page?.curr;
                var details = FeedEdit;
                if (latest == null)
                    return details?.SizeChange;
                if (latest.revid == details?.RevisionId && details.SizeChange is { } sizeChange)
                    return sizeChange;
                if (latest.ParentId == 0)
                    return latest.size;

                var history = page.list;
                if (history.Count > 1 && history[^2].revid == latest.ParentId)
                    return latest.size - history[^2].size;
                return null;
            }
        }

        public double rand = -1;

        public TRevisionSet revisions;

        public Element() { }

        public void FinishStart(MediaWikiSite mysite)
        {
            if (!title.Equals("")) { page = new SweepNetPage(mysite, title); }
            rand = Tools.FullRandom();
        }

        internal void ApplyFeedFilters(PendingRevisionRange range, EditAgeLimits ages, DateTimeOffset now)
        {
            if (OpenedManually || RetainAfterEditOrReview || reviewed || rejected || showed || loaded)
                return;

            // A cached tail means at least three revisions are pending.
            var pending = Pending;
            bool outsideRange = pending != null ? !range.Includes(pending.Count)
                : PendingTail != null && range.Max is 1 or 2;
            var first = pending?.FirstTimestamp ?? PendingSince;
            var latest = QueryEditTimestamp ?? FeedEdit?.Timestamp;
            var knownAges = new EditAgeLimits(first == null ? 0 : ages.FirstDays, latest == null ? 0 : ages.LatestDays);
            if (outsideRange || !knownAges.Includes(first, latest, now))
                delete_me = skip_me = true;
        }

        public void Check() // Вызывается при необходимости после загрузки ревизий
        {
            if (!int.TryParse(page.ns, out ns))
            {
                error = true;
                return;
            }
            if (page.flagged_size != -1) { diff_size = page.last_size - page.flagged_size; } else { diff_size = -1; page_size = page.last_size; }
            stable_id = page.flagged_rev;
            curr_id = page.maxid;
            reviewed = curr_id == stable_id;
            if (OpenedManually || RetainAfterEditOrReview)
                return;

            if ((UnreviewedOnly && stable_id > 0) || (TechnicalMatch is { } match && match != (stable_id, curr_id)) ||
                !StreamConfig.PendingRevisions.Includes(page.unflagged_count) ||
                !StreamConfig.EditAges.Includes(FirstPendingTimestamp, LatestEditTimestamp, DateTimeOffset.UtcNow))
            {
                delete_me = skip_me = true;
                return;
            }

            String allowed_ns = StreamConfig.GetNamespaces();
            bool otherProjectNamespace = StreamConfig.GetWMode() == WorkMode.DatedArticles &&
                StreamConfig.GetSubmode_1() == StreamConfig.PendingWikiProject &&
                StreamConfig.GetOptionInt("wiki_project_other_ns") == 1 &&
                ns >= 0 && ns % 2 == 0 && ns is not (0 or 6 or 10 or 14);
            if (!otherProjectNamespace && !allowed_ns.Split('|').Contains(page.ns)) { delete_me = true; skip_me = true; return; }
            if (Math.Abs(diff_size) > StreamConfig.GetParamMax()) { delete_me = true; skip_me = true; return; }
            if (reviewed) { delete_me = true; skip_me = true; return; }

            if (stable_id < 1 && !StreamConfig.IsArticlesEnabled()) { delete_me = true; return; }
            if (stable_id > 0 && !StreamConfig.IsDiffsEnabled()) { delete_me = true; return; }
        }

        public void MakeRevisions()
        {
            revisions = new TRevisionSet(page);
        }
    }
}
