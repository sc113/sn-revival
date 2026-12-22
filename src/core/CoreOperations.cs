using System;
using System.Collections.Generic;
using System.Text;
using System.Collections;
using System.Collections.Concurrent;
using System.Linq;
using System.Xml.Linq;
using System.Xml;
using System.Web;
using System.Diagnostics;
using System.Net;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;


namespace sweepnet
{
    internal enum FeedScanStage { Requesting, Checking, Found, Paused, Exhausted }
    internal sealed record FeedScanProgress(FeedScanStage Stage, int Examined, int BatchSize = 0, int? Total = null);

    internal readonly record struct FeedOverview(int Total, int Reviewed, int Reverted, int Viewed, int Loading, int Errors)
    {
        internal int Loaded => Total - Loading - Errors;
        internal int Remaining => Total - Reviewed - Reverted;
    }

    public class CoreOperations
    {
        public MediaWikiSite mysite;
        internal string ProjectKey { get; set; }
        internal string SignedInUser { get; private set; }
        public ConcurrentStack<string> events = new ConcurrentStack<string>();
        public ElementSet list;
        private CancellationTokenSource feedCancellation;
        private string continuation;
        private string feedQuery;
        private UnreviewedFeed unreviewedFeed;
        private WikiProjectFeed wikiProjectFeed;
        private StabilizedFeed stabilizedFeed;
        private string[] wikiProjects;
        internal ContributionRankings.PersonalHistory PersonalPatrols { get; } = new();
        private bool feedFinished;
        private volatile bool feedPausedByError;
        private volatile FeedScanProgress feedScan;
        internal FeedScanProgress FeedScan => feedScan;
        internal bool IsProjectFeed => wikiProjectFeed != null;
        internal bool ChronologicalProjectFeed => wikiProjectFeed?.Chronological == true;

        internal int CompareProjectArticles(Element left, Element right)
        {
            int date = wikiProjectFeed?.CompareDates(left.PendingSince, right.PendingSince) ?? 0;
            return date != 0 ? date : string.CompareOrdinal(left.title, right.title);
        }
        internal const int TechnicalSearchBatchLimit = 8;
        internal static readonly TimeSpan TechnicalSearchTimeSlice = TimeSpan.FromSeconds(20);
        public volatile bool updating;
        public DiffCache dc;
        public RevCache rrc;

        public String tmp_dir = "";

        public int wc=0, pc=0, rc=0;// для статистики

        public MyStack<Element> skipped = new MyStack<Element>();

        public int count_p = 35;

        public String domain = "";

        public CoreOperations()
        {
            list = new ElementSet();
            dc = new DiffCache(this);
            rrc = new RevCache(this);
        }

        public int GetCountOfAlailableData()
        {
            return list.Count;
        }

        internal Element[] GetFeedArticles()
        {
            lock (list.list)
            lock (skipped)
                return list.list.Concat(skipped.items.AsEnumerable().Reverse())
                    .Where(article => !article.skip_me && !article.delete_me).Distinct().ToArray();
        }

        internal FeedOverview GetFeedOverview()
        {
            Element[] articles = GetFeedArticles();
            int reviewed = 0, reverted = 0, viewed = 0, loading = 0, errors = 0;
            foreach (Element article in articles)
            {
                if (article.showed) viewed++;
                if (article.rejected) reverted++;
                else if (article.reviewed) reviewed++;
                else if (article.error) errors++;
                else if (!article.loaded) loading++;
            }
            return new FeedOverview(articles.Length, reviewed, reverted, viewed, loading, errors);
        }

        public Element GetRevision()
        {
            Element revision = null;
            lock (list.list)
            {
                list.Check();
                if (list.Count > 0)
                {
                    revision = list[0];
                    list.Remove2(0);
                }
            }

            int mode = StreamConfig.GetMode();
            if (revision == null)
            {
                if (mode == 3)
                    NewEvent("nodata_fin");
                else if (mode != 0)
                    Update(false, true);
                return null;
            }

            if (list.Count < count_p / 4 && list.Count > 0 && (mode == 1 || mode == 2 || mode == 4))
                Update(true, false, true);

            lock (skipped)
                RememberRevision(revision);
            return revision;
        }

        private void RememberRevision(Element revision)
        {
            skipped.items.RemoveAll(item => item.title == revision.title);
            skipped.Push(revision);
            wc++;
        }

        public Element GoBack()
        {
            lock (list.list)
            lock (skipped)
                return TakePreviousRevision();
        }

        private Element TakePreviousRevision()
        {
            if (skipped.Count < 2) { return null; }

            try
            {
                bool w = false;
                for (int a = skipped.Count-2; a >= 0; a--)
                {
                    if (skipped.items[a].skipped == false) { w = true; break; }
                }
                if (w == false) { return null; }

                Element rev2=null;
                Element rev=null;

                for (int a = skipped.Count - 1; a >= 0; a--)
                {
                    rev2 = skipped.Pop();
                    rev = skipped.Pop();
                    list.Insert(0, rev2);
                    skipped.Push(rev);

                    if (rev.skipped == false) { break; }
                }

                if (rev == null || rev2 == null) { return null; }

                //TElement rev2 = skipped.Pop();
               // TElement rev = skipped.Pop();
                //list.Insert(0, rev2);

               // skipped.Push(rev);

                this.dc.AddRev_first(rev2, false);
                this.dc.AddRev_first(rev, true);

                return rev;
            }
            catch (Exception e) { MessageBox.Show(e.Message); }
            return null;
        }

        public Element OpenRevision(Element selected)
        {
            lock (list.list)
            {
                lock (skipped)
                {
                    Element revision = list.list.Find(item => item == selected && !item.delete_me && !item.skip_me) ??
                        skipped.items.Find(item => item == selected && !item.delete_me && !item.skip_me) ??
                        list.list.Find(item => item.title == selected.title && !item.delete_me && !item.skip_me);
                    if (revision == null)
                        return null;

                    list.list.Remove(revision);
                    RememberRevision(revision);
                    return revision;
                }
            }
        }

        public bool CanBack()
        {
            if (skipped.Count < 2) { return false; }
            else { return true; }
        }

        internal Element OpenPageForReview(SweepNetPage page)
        {
            var article = new Element { title = page.title.Replace('_', ' '), OpenedManually = true };
            article.FinishStart(mysite);
            article.page = page;
            article.Check();
            article.MakeRevisions();
            _ = System.Threading.Tasks.Task.Run(() => LoadFeedEditDetails([article], CancellationToken.None));

            lock (list.list)
            lock (skipped)
            {
                foreach (var duplicate in list.list.Where(item => item.title == article.title).ToArray())
                {
                    list.list.Remove(duplicate);
                    dc.Skip(duplicate);
                }
                RememberRevision(article);
            }
            return article;
        }

        public void Connect(string address, string user, string password, Func<string, string> askForCode = null, bool remember = false)
        {
            var site = new MediaWikiSite(address);
            try
            {
                site.Discover();
                site.Login(user, password, askForCode, remember);
                if (!site.CheckSession())
                    throw new InvalidOperationException("The wiki did not confirm the sign-in.".T());

                mysite = site;
                domain = site.SiteRoot;
                SignedInUser = user;
            }
            catch
            {
                site.Dispose();
                throw;
            }
        }

        internal bool TryRestore(string address, SavedSignIn saved) => TryConnect(address, saved.User, site => site.RestoreSession(saved.Session));

        internal bool TryReuseWikipediaSession(string address, CoreOperations source) =>
            TryConnect(address, source.SignedInUser, site => site.ReuseWikipediaSession(source.mysite));

        private bool TryConnect(string address, string user, Func<MediaWikiSite, bool> authenticate)
        {
            var site = new MediaWikiSite(address);
            try
            {
                site.Discover();
                if (!authenticate(site))
                    return false;
                mysite = site;
                domain = site.SiteRoot;
                SignedInUser = user;
                return true;
            }
            finally
            {
                if (mysite != site)
                    site.Dispose();
            }
        }

        private readonly PendingCountLoader pendingCounts = new();

        // Give the batched byte-size lookup a head start before falling back to a separate count query.
        private const int MetadataHeadStartMs = 3000;
        internal void UpdatePendingCounts() => pendingCounts.Update(mysite, GetFeedArticles);
        internal void CancelPendingCounts() => pendingCounts.Cancel();

        public void CancelFeed()
        {
            CancelPendingCounts();
            CancellationTokenSource active = Interlocked.Exchange(ref feedCancellation, null);
            if (active != null)
            {
                active.Cancel();
                updating = false;
            }
        }

        public void Clear()
        {
            CancelPendingCounts();
            continuation = null;
            feedQuery = null;
            unreviewedFeed = null;
            wikiProjectFeed = null;
            stabilizedFeed = null;
            feedFinished = false;
            feedPausedByError = false;
            updating = false;
            events.Clear();
            lock (list.list)
            {
                list.ClearAll();
                feedScan = null;
            }
            skipped.items.Clear();
        }

        public void NewEvent(String v)
        {
            events.Push(v);
        }

        public String GetEvent()
        {
            list.Check(); //заодно
            string value;
            return events.TryPop(out value) ? value : null;
        }

        public bool CheckElement(Element el)
        {

            return true;
        }

        internal bool ResumeFeed(bool append = false)
        {
            if (updating)
                return false;
            feedPausedByError = false;
            if (feedScan is { Stage: FeedScanStage.Paused } paused)
                feedScan = paused with { Stage = FeedScanStage.Requesting };
            return Update(backgr: append, append: append);
        }

        internal bool IsTechnicalFeed => StreamConfig.GetWMode() == WorkMode.DatedArticles &&
            StreamConfig.GetSubmode_1() == StreamConfig.PendingMarkupAddition;

        internal void RefillFeed()
        {
            if (updating || feedFinished || feedPausedByError || StreamConfig.GetWMode() != WorkMode.DatedArticles)
                return;

            if (IsTechnicalFeed)
            {
                if (feedScan?.Stage == FeedScanStage.Found && PendingQueueCount() < Math.Max(1, count_p / 4))
                    Update(backgr: true);
                return;
            }

            if (mysite.IsRussianWikipedia && StreamConfig.GetSubmode_1() == StreamConfig.PendingWikiProject && ProjectSlots() > 0)
                Update(backgr: true);
        }

        private int ProjectSlots() => count_p - PendingQueueCount();

        private int PendingQueueCount()
        {
            lock (list.list)
                return list.list.Count(item => !item.delete_me && !item.skip_me && !item.reviewed && !item.rejected);
        }

        public bool Update(bool backgr = false, bool fin = false, bool thr = true, bool append = false)
        {
            if (updating || feedPausedByError || feedScan is { Stage: FeedScanStage.Paused })
                return false;

            string ns = MediaWikiSite.Encode(StreamConfig.GetNamespaces());
            string redir = StreamConfig.GetParamRedir();
            string direction = StreamConfig.GetDirection();
            switch (StreamConfig.GetWMode())
            {
                case WorkMode.RecentChanges:
                    UpdateFromRecentChanges(ns);
                    return true;
                case WorkMode.List:
                    AddFromList(StreamConfig.list);
                    return true;
                case WorkMode.DatedArticles:
                    if (StreamConfig.GetSubmode_1() == StreamConfig.PendingStabilized &&
                        (mysite.IsRussianWikipedia || mysite.IsUkrainianWikipedia))
                    {
                        var stabilized = stabilizedFeed ??= new StabilizedFeed(StreamConfig.GetNamespaces(), redir,
                            StreamConfig.GetOptionInt("max_diff"), direction);
                        UpdateFeed(token =>
                        {
                            ReportScan(FeedScanStage.Requesting, stabilized.Examined, token, stabilized.Total);
                            var batch = stabilized.Read(mysite, count_p, token,
                                () => ReportScan(FeedScanStage.Requesting, stabilized.Examined, token, stabilized.Total));
                            ReportScan(batch.Finished ? FeedScanStage.Exhausted : FeedScanStage.Found,
                                stabilized.Examined, token, stabilized.Total);
                            return batch;
                        }, backgr, fin, thr);
                        return true;
                    }
                    if (StreamConfig.GetSubmode_1() == StreamConfig.PendingWikiProject && mysite.IsRussianWikipedia)
                    {
                        var project = wikiProjectFeed ??= new WikiProjectFeed(StreamConfig.GetOption("wiki_project"),
                            StreamConfig.GetNamespaces(), redir, StreamConfig.GetOptionInt("max_diff"),
                            StreamConfig.GetOptionInt("wiki_project_other_ns") == 1, direction);
                        UpdateFeed(token =>
                        {
                            ReportScan(FeedScanStage.Requesting, project.Examined, token, project.Total);
                            var batch = project.FillQueue(mysite, append ? count_p : ProjectSlots(), token,
                                examined => ReportScan(FeedScanStage.Requesting, examined, token, project.Total));
                            ReportScan(batch.Finished ? FeedScanStage.Exhausted :
                                batch.Items.Length > 0 ? FeedScanStage.Found : FeedScanStage.Requesting,
                                project.Examined, token, project.Total);
                            return batch;
                        }, backgr, fin, thr);
                        return true;
                    }
                    bool onlyMarkup = StreamConfig.GetSubmode_1() == StreamConfig.PendingMarkupAddition;
                    TechnicalEditOptions technicalRules = StreamConfig.TechnicalEditFilter;
                    UpdateFeed("oldreviewedpages", "p", token => BuildPendingQuery(ns, redir, direction, token),
                        backgr, fin, thr, onlyMarkup ? (items, token) => MarkupAddition.FindPendingChanges(mysite, items, token, technicalRules) : null);
                    return true;
                case WorkMode.UnreviewedArticles:
                    var feed = unreviewedFeed ??= new UnreviewedFeed(StreamConfig.GetNamespaces(), redir,
                        StreamConfig.GetSubmode_2() == 1 ? StreamConfig.GetStart_2() : null);
                    UpdateFeed(token =>
                    {
                        ReportScan(FeedScanStage.Requesting, feed.Examined, token);
                        var batch = feed.Read(mysite, count_p, token,
                            () => ReportScan(FeedScanStage.Requesting, feed.Examined, token));
                        ReportScan(batch.Finished ? FeedScanStage.Exhausted : FeedScanStage.Found, feed.Examined, token);
                        return batch;
                    }, backgr, fin, thr);
                    return true;
                case WorkMode.Contribution:
                    UpdateFeed("usercontribs", "item", _ => "&ucuser=" + MediaWikiSite.Encode(StreamConfig.GetUser()) +
                        "&ucnamespace=" + ns + "&ucdir=" + (direction == "auto" ? "older" : direction) +
                        "&ucprop=ids|title&maxlag=5&uclimit=" + Math.Min(count_p, 50) + (StreamConfig.GetSubmode_4() == 1
                        ? "&ucstart=" + FormatDate(StreamConfig.GetDateFromMode4()) : ""),
                        backgr, fin, thr, (items, token) => PendingContributions(mysite, items,
                            StreamConfig.IsArticlesEnabled(), StreamConfig.IsDiffsEnabled(), token));
                    return true;
                default:
                    return false;
            }
        }

        private void ReportScan(FeedScanStage stage, int examined, CancellationToken token, int? total = null)
        {
            lock (list.list)
            {
                token.ThrowIfCancellationRequested();
                feedScan = new FeedScanProgress(stage, examined, Total: total);
            }
        }

        private string BuildPendingQuery(string ns, string redir, string direction, CancellationToken cancellation)
        {
            string filters = "&ornamespace=" + ns + "&ormaxsize=" + StreamConfig.GetParamMax() + "&orfilterredir=" + redir;
            int mode = StreamConfig.GetSubmode_1();
            if (mode == 0)
                direction = "older";
            else if (mode == 1)
                direction = "newer";
            else if (mode == StreamConfig.PendingMarkupAddition)
                // This source shows a starting order, while the API names the direction of traversal.
                direction = direction == "older" ? "newer" : "older";

            string options = "";
            if (mode == 2 || mode == 4)
            {
                DateTime date = StreamConfig.GetDateFromMode1();
                if (direction == "auto" || mode == 4)
                {
                    DateTime? min = PendingBoundary(filters, "newer", cancellation);
                    DateTime? max = PendingBoundary(filters, "older", cancellation);
                    if (min.HasValue && max.HasValue && min.Value <= max.Value)
                    {
                        if (mode == 4)
                            date = Tools.GetRandomDate(min.Value, max.Value);
                        if (direction == "auto")
                            direction = (date - min.Value) <= (max.Value - date) ? "newer" : "older";
                    }
                }
                options = "&orstart=" + FormatDate(date);
            }
            if (mode == 3)
                options = "&orfilterwatched=watched";
            if (mode == 5)
                options = "&orcategory=" + MediaWikiSite.Encode(StreamConfig.GetParamCategory().Trim().Replace(' ', '_'));
            if (mode == StreamConfig.PendingDisambiguation)
            {
                string category = mysite.DisambiguationCategory ??
                    throw new InvalidOperationException("Error while loading!".T());
                options = "&orcategory=" + MediaWikiSite.Encode(category.Replace(' ', '_'));
            }

            return filters + "&orlimit=" + count_p + "&ordir=" + (direction == "auto" ? "older" : direction) + options;
        }

        internal string[] LoadWikiProjects(CancellationToken token) =>
            wikiProjects ??= WikiProjectFeed.LoadNames(mysite, token);

        private DateTime? PendingBoundary(string filters, string direction, CancellationToken cancellation)
        {
            string timestamp = (string)mysite.Query("action=query&list=oldreviewedpages&orlimit=1&ordir=" + direction + filters, cancellation)
                .Element("query")?.Element("oldreviewedpages")?.Element("p")?.Attribute("pending_since");
            DateTime value;
            return DateTime.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value)
                ? (DateTime?)value : null;
        }

        internal static XElement[] PendingContributions(MediaWikiSite site, XElement[] edits,
            bool includeNew, bool includeChanges, CancellationToken token)
        {
            var ids = edits.Select(edit => (long?)edit.Attribute("pageid") ?? 0).Where(id => id > 0).Distinct().ToArray();
            if (ids.Length == 0) return [];

            var response = site.Query("action=query&prop=info|flagged&maxlag=5&pageids=" +
                string.Join("|", ids.Select(MediaWikiSite.Number)), token);
            var pages = response.Element("query")?.Element("pages") ??
                throw new InvalidOperationException("MediaWiki did not return the requested list.".T());
            var byId = pages.Elements("page").Where(p => p.Attribute("lastrevid") != null && p.Attribute("pageid") != null)
                .ToDictionary(p => (long)p.Attribute("pageid"));
            var result = new List<XElement>();
            foreach (var edit in edits)
            {
                long id = (long?)edit.Attribute("pageid") ?? 0;
                if (!byId.TryGetValue(id, out var page)) continue;
                var flagged = page.Element("flagged");
                long stable = (long?)flagged?.Attribute("stable_revid") ?? 0;
                long current = (long)page.Attribute("lastrevid");
                long revision = (long?)edit.Attribute("revid") ?? 0;
                if (revision <= stable || revision > current || !(stable > 0 ? includeChanges : includeNew))
                    continue;

                byId.Remove(id);
                page.SetAttributeValue("revid", current);
                page.SetAttributeValue("stable_revid", stable > 0 ? stable : null);
                page.SetAttributeValue("pending_since", (string)flagged?.Attribute("pending_since"));
                result.Add(page);
            }
            return result.ToArray();
        }

        private static string FormatDate(DateTime value)
        {
            return value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        private void UpdateFeed(string module, string itemName, Func<CancellationToken, string> query,
            bool background, bool finish, bool threaded, Func<XElement[], CancellationToken, XElement[]> filter = null)
        {
            UpdateFeed(token =>
            {
                string baseQuery = feedQuery ?? query(token);
                string parameters = baseQuery;
                if (module == "oldreviewedpages" && continuation != null)
                {
                    // FlaggedRevs sends orstart in its continuation parameters.
                    int from = parameters.IndexOf("&orstart=", StringComparison.Ordinal);
                    if (from >= 0)
                    {
                        int next = parameters.IndexOf('&', from + 1);
                        parameters = next < 0 ? parameters[..from] : parameters.Remove(from, next - from);
                    }
                }
                XElement response = mysite.Query("action=query&list=" + module + parameters + continuation, token);
                XElement items = response.Element("query")?.Element(module);
                if (items == null)
                    throw new InvalidOperationException("MediaWiki did not return the requested list.".T());
                XElement[] matches = items.Elements(itemName).ToArray();
                int examined = matches.Length;
                if (filter != null)
                {
                    lock (list.list)
                    {
                        token.ThrowIfCancellationRequested();
                        feedScan = feedScan with { Stage = FeedScanStage.Checking, BatchSize = examined };
                    }
                    matches = filter(matches, token);
                }
                lock (list.list)
                {
                    token.ThrowIfCancellationRequested();
                    feedScan = feedScan with { Examined = feedScan.Examined + examined, BatchSize = 0 };
                    feedQuery = baseQuery;
                    string next = MediaWikiSite.ContinueWith(response);
                    bool finished = next == null || next == continuation;
                    continuation = next;
                    return (matches, finished);
                }
            }, background, finish, threaded, boundedSearch: filter != null, technical: filter != null && module == "oldreviewedpages");
        }

        private void UpdateFeed(Func<CancellationToken, (XElement[] Items, bool Finished)> read,
            bool background, bool finish, bool threaded, bool boundedSearch = false, bool technical = false)
        {
            bool unreviewedOnly = StreamConfig.GetWMode() == WorkMode.UnreviewedArticles;
            updating = true;
            var cancellation = new CancellationTokenSource();
            feedCancellation = cancellation;
            var worker = new Thread(() =>
            {
                try
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    var added = new List<Element>();
                    int batchesRead = 0;
                    var searchTime = Stopwatch.StartNew();
                    while (!feedFinished && added.Count == 0)
                    {
                        SetFeedScanStage(FeedScanStage.Requesting);
                        var (items, finished) = read(cancellation.Token);
                        lock (list.list)
                        {
                            cancellation.Token.ThrowIfCancellationRequested();
                            feedFinished = finished;

                            foreach (XElement item in items)
                            {
                                string title = (string)item.Attribute("title");
                                long revision = (long?)item.Attribute("revid") ?? 0;
                                if (revision < 1 || string.IsNullOrWhiteSpace(title) ||
                                    list.waslist_revid.Contains(revision) ||
                                    list.list.Any(entry => entry.title == title) ||
                                    skipped.items.ToArray().Any(entry => entry != null && entry.title == title))
                                    continue;

                                var element = new Element
                                {
                                    title = title,
                                    ns = (int)item.Attribute("ns"),
                                    curr_id = revision,
                                    stable_id = (long?)item.Attribute("stable_revid") ?? -1,
                                    PendingSince = (string)item.Attribute("pending_since"),
                                    UnreviewedOnly = unreviewedOnly,
                                    diff_size = (int?)item.Attribute("diff_size") ?? -1,
                                    check = true
                                };
                                if (technical)
                                    element.TechnicalMatch = (element.stable_id, element.curr_id);
                                element.FinishStart(mysite);
                                element.NextCountAttempt = Environment.TickCount64 + MetadataHeadStartMs;
                                list.Add(element);
                                dc.AddRev_last(element, false);
                                added.Add(element);
                            }
                            if (ChronologicalProjectFeed && added.Count > 0)
                                list.list.Sort(CompareProjectArticles);
                        }
                        if (boundedSearch && added.Count == 0 && !finished &&
                            (++batchesRead >= TechnicalSearchBatchLimit || searchTime.Elapsed >= TechnicalSearchTimeSlice))
                        {
                            SetFeedScanStage(FeedScanStage.Paused);
                            return;
                        }
                    }

                    cancellation.Token.ThrowIfCancellationRequested();
                    SetFeedScanStage(feedFinished ? FeedScanStage.Exhausted : FeedScanStage.Found);
                    if (added.Count > 0)
                    {
                        dc.RunThread();
                        NewEvent("endupdating");
                        LoadFeedEditDetails(added, cancellation.Token);
                    }
                    else if (!background || finish)
                    {
                        NewEvent(finish ? "nodata_fin" : "nodata");
                    }
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                catch (Exception error)
                {
                    if (!cancellation.IsCancellationRequested)
                        ReportFeedError(error);
                }
                finally
                {
                    if (Interlocked.CompareExchange(ref feedCancellation, null, cancellation) == cancellation)
                        updating = false;
                }

                void SetFeedScanStage(FeedScanStage stage)
                {
                    lock (list.list)
                    {
                        cancellation.Token.ThrowIfCancellationRequested();
                        feedScan = new FeedScanProgress(stage, feedScan?.Examined ?? 0, Total: feedScan?.Total);
                    }
                }
            }) { IsBackground = true };
            worker.Start();
            if (!threaded)
                worker.Join();
        }

        public void AddFromList(List<String> pages)
        {
            var added = new List<Element>();
            foreach (String s in pages)
            {
                String j = s.Trim();
                if (j.Equals("")) { continue; }
                Element tr = new Element();
                tr.title=j;
                tr.check = true;
                tr.FinishStart(mysite);
                tr.NextCountAttempt = Environment.TickCount64 + MetadataHeadStartMs;
                list.Add(tr);
                added.Add(tr);
                dc.AddRev_last(tr, false);
            }
            dc.RunThread();
            events.Push("endupdating");
            _ = System.Threading.Tasks.Task.Run(() => LoadFeedEditDetails(added, CancellationToken.None));
        }

        internal void LoadFeedEditDetails(IEnumerable<Element> articles, CancellationToken cancellation)
        {
            try
            {
                foreach (var batch in articles.Where(article => article.LatestEditTimestamp == null || article.LatestEditSizeChange == null)
                    .GroupBy(article => article.title.Replace('_', ' '), StringComparer.Ordinal).Chunk(50))
                {
                    string titles = string.Join("|", batch.Select(group => MediaWikiSite.Encode(group.Key)));
                    XElement query = mysite.Query("action=query&prop=flagged|revisions&rvprop=ids|timestamp|size&maxlag=5&titles=" + titles, cancellation)
                        .Element("query");
                    if (query == null)
                        continue;

                    var normalized = query.Element("normalized")?.Elements("n").ToDictionary(
                        node => (string)node.Attribute("from"), node => (string)node.Attribute("to"));
                    var latest = query.Element("pages")?.Elements("page").Where(node => node.Attribute("title") != null)
                        .ToDictionary(node => (string)node.Attribute("title"),
                            node => node.Element("revisions")?.Element("rev"));
                    if (latest == null)
                        continue;

                    var pendingSizes = new List<(Element Article, FeedEditDetails Edit, long ParentId, int Size, long Stable)>();
                    foreach (var group in batch)
                    {
                        string title = normalized != null && normalized.TryGetValue(group.Key, out string actual) ? actual : group.Key;
                        if (!latest.TryGetValue(title, out XElement revision) || (long?)revision?.Attribute("revid") is not long id)
                            continue;
                        long? parentId = (long?)revision.Attribute("parentid");
                        int? size = (int?)revision.Attribute("size");
                        long stable = (long?)revision.Parent?.Parent?.Element("flagged")?.Attribute("stable_revid") ?? 0;
                        var edit = new FeedEditDetails(id, (string)revision.Attribute("timestamp"), parentId == 0 ? size : null);
                        foreach (var article in group)
                        {
                            article.FeedEdit = edit;
                            if (id == stable)
                                article.Pending = new PendingDetails(0, null);
                            else if (parentId == stable)
                                article.Pending = new PendingDetails(1, edit.Timestamp);
                            if (parentId is > 0 && size.HasValue)
                                pendingSizes.Add((article, edit, parentId.Value, size.Value, stable));
                        }
                    }

                    if (pendingSizes.Count == 0)
                        continue;
                    string parents = string.Join("|", pendingSizes.Select(item => item.ParentId).Distinct());
                    var previous = mysite.Query("action=query&prop=revisions&rvprop=ids|timestamp|size&maxlag=5&revids=" + parents, cancellation)
                        .Descendants("rev").ToDictionary(revision => (long)revision.Attribute("revid"));
                    foreach (var (article, edit, parentId, size, stable) in pendingSizes)
                    {
                        if (!previous.TryGetValue(parentId, out var revision)) continue;
                        if ((int?)revision.Attribute("size") is int earlierSize)
                            article.FeedEdit = edit with { SizeChange = size - earlierSize };
                        if (parentId > stable && (long?)revision.Attribute("parentid") is long ancestor)
                        {
                            if (ancestor == stable)
                                article.Pending = new PendingDetails(2, (string)revision.Attribute("timestamp"));
                            else if (ancestor > stable)
                            {
                                article.PendingTail = new PendingTail(stable, ancestor);
                                article.NextCountAttempt = 0;
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error) { Logging.AddLog(error.Message); }
        }

        private void UpdateFromRecentChanges(string ns)
        {
            updating = true;
            var cancellation = new CancellationTokenSource();
            feedCancellation = cancellation;
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    XElement items = mysite.Query("action=query&list=recentchanges&rctype=edit|new&rcnamespace=" + ns +
                        "&rcprop=title|ids|timestamp|sizes&rclimit=" + Options.GetOption("recent_count"), cancellation.Token)
                        .Element("query")?.Element("recentchanges");
                    if (items == null)
                        throw new InvalidOperationException("MediaWiki did not return the requested list.".T());

                    List<XElement> revisions = items.Elements("rc").Where(item => (long?)item.Attribute("revid") > 0).ToList();
                    var recentIds = revisions.Select(item => (long)item.Attribute("revid")).ToHashSet();
                    lock (list.list)
                    {
                        cancellation.Token.ThrowIfCancellationRequested();
                        var displayed = skipped.items.ToArray().Where(item => item != null).Select(item => item.curr_id).ToHashSet();
                        foreach (Element outdated in list.list.Where(item => !recentIds.Contains(item.curr_id)).ToArray())
                        {
                            list.list.Remove(outdated);
                            dc.Skip(outdated);
                        }
                        foreach (XElement revision in revisions.AsEnumerable().Reverse())
                        {
                            string title = (string)revision.Attribute("title");
                            long id = (long)revision.Attribute("revid");
                            if (string.IsNullOrWhiteSpace(title) || displayed.Contains(id))
                                continue;
                            Element existing = list.list.Find(item => item.title == title);
                            if (existing != null)
                            {
                                if (existing.curr_id >= id)
                                    continue;
                                dc.Skip(existing);
                                list.list.Remove(existing);
                            }
                            var element = new Element { title = title, curr_id = id, ns = (int)revision.Attribute("ns"),
                                FeedEdit = new FeedEditDetails(id, (string)revision.Attribute("timestamp"),
                                    (int?)revision.Attribute("newlen") - (int?)revision.Attribute("oldlen")), check = true };
                            element.FinishStart(mysite);
                            list.Insert(0, element);
                            dc.AddRev_first(element, false);
                        }
                    }

                    cancellation.Token.ThrowIfCancellationRequested();
                    dc.RunThread();
                    NewEvent("endupdating");
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                catch (Exception error)
                {
                    if (!cancellation.IsCancellationRequested)
                        ReportFeedError(error);
                }
                finally
                {
                    if (Interlocked.CompareExchange(ref feedCancellation, null, cancellation) == cancellation)
                        updating = false;
                }
            });
        }

        private void ReportFeedError(Exception error)
        {
            if (error is AggregateException aggregate)
                error = aggregate.Flatten().InnerExceptions.First();
            feedPausedByError = true;
            NewEvent(error is OperationCanceledException or TimeoutException ? "feed-timeout" : "feed-error:" + error.Message);
        }

        public SweepNetPage SweepNetPageCreate(String title)
        {
            return new SweepNetPage(mysite, title);
        }

        public WikiPageEditor PageCreate(String title)
        {
            return new WikiPageEditor(mysite, title);
        }

        public void UpdateDiff(Element el)
        {
            dc.AddRev_first(el, restart: true, sworq: true, reloadHistory: true);
        }

        /* Запустить патрулирование в фоне */

        public void Review(long rev)
        {
            Thread myThread = new System.Threading.Thread(new System.Threading.ThreadStart(delegate()
            {
                Review_(rev);
            }));

            myThread.Start();
        }

        public void ReviewL(List<long> list)
        {
            Thread myThread = new System.Threading.Thread(new System.Threading.ThreadStart(delegate()
            {
                for (int a = 0; a < list.Count; a++) { Review_(list[a]); }
            }));

            myThread.Start();
        }

        /* Запустить снятие отметки со статьи в фоне */

        public void Unreview(long rev)
        {
            Thread myThread = new System.Threading.Thread(new System.Threading.ThreadStart(delegate()
            {
                Review_(rev, 1);
            }));

            myThread.Start();
        }

        public void UnreviewL(List<long> list)
        {
            Thread myThread = new System.Threading.Thread(new System.Threading.ThreadStart(delegate()
            {
                for (int a = 0; a < list.Count; a++) { Review_(list[a],1); }
            }));

            myThread.Start();
        }

        public bool Review_(long revision, int cancel = 0)
        {
            Element element;
            lock (skipped)
                element = skipped.items.FirstOrDefault(entry => entry != null && entry.curr_id == revision);
            string title = element?.title ?? MediaWikiSite.Number(revision);
            try
            {
                string summary = SiteManagerClass.review_summaries[ProjectKey ?? SiteManagerClass.current] as string;
                if (string.IsNullOrWhiteSpace(summary))
                    summary = Options.GetOption("rw_comm");

                mysite.Review(revision, cancel != 0, summary);
                if (element != null && element.curr_id == revision)
                    element.reviewed = cancel == 0;
                if (cancel == 0)
                {
                    Interlocked.Increment(ref pc);
                    NewEvent("reviewed");
                    NewEvent("reviewed" + revision);
                }
                else
                {
                    Interlocked.Decrement(ref pc);
                    NewEvent("unreviewed" + revision);
                }
                return true;
            }
            catch (Exception error)
            {
                string message = cancel == 0 ? "Could not mark revision {0} as reviewed.".T()
                    : "Could not remove the review mark from revision {0}.".T();
                NewEvent("review-error:" + string.Format(message, revision) + Environment.NewLine + title +
                    Environment.NewLine + error.Message);
                return false;
            }
        }

        public void Revert_(long current, long stable, string summary)
        {
            WikiPageRevision currentRevision = mysite.ReadRevision("revids=" + MediaWikiSite.Number(current));
            long newRevision = mysite.Edit(currentRevision.Title, current, summary, false,
                "&undo=" + MediaWikiSite.Number(current) + "&undoafter=" + MediaWikiSite.Number(stable));
            Interlocked.Increment(ref rc);
            Review_(newRevision > 0 ? newRevision : current);

            foreach (Element entry in skipped.items.ToArray())
            {
                if (entry != null && entry.curr_id == current)
                    entry.rejected = true;
            }
            NewEvent("reverted");
        }

        internal static string FormatUndoSummary(long revision, string reason = "")
        {
            string format = i18n.GetXmlEntry("ROLLBACK_SUMMARY");
            string title = string.Format(format.Length > 0 ? format : "Restoring revision {0}", MediaWikiSite.Number(revision));
            return string.IsNullOrWhiteSpace(reason) ? title : title + ": " + reason;
        }

        public void Revert(long curr, long stab)
        {
            Thread myThread = new System.Threading.Thread(new System.Threading.ThreadStart(delegate()
            {
                try
                {
                    string summary = Options.GetOption("rj_comm");
                    if (SiteManagerClass.rollback_summaries[ProjectKey ?? SiteManagerClass.current] is string projectSummary &&
                        !string.IsNullOrWhiteSpace(projectSummary))
                        summary = projectSummary;
                    Revert_(curr, stab, string.IsNullOrWhiteSpace(summary) ? FormatUndoSummary(stab)
                        : summary.Replace("{0}", MediaWikiSite.Number(stab)));
                }
                catch (Exception e) { MessageBox.Show(e.Message); }
            }));

            myThread.Start();
        }

        public void Cancel(long curr, long stab, String comm)
        {
            Thread myThread = new System.Threading.Thread(new System.Threading.ThreadStart(delegate()
            {
                try { Revert_(curr, stab, FormatUndoSummary(stab, comm)); }
                catch (Exception error) { MessageBox.Show(error.Message); }
            }));

            myThread.Start();
        }

    }
}
