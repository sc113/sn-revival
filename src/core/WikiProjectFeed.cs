using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace sweepnet
{
    internal sealed class WikiProjectFeed(string project, string namespaces, string redirects, int maxDiff,
        bool includeOtherNamespaces = false, string direction = "auto")
    {
        private const string BannerCategory = "Категория:Шаблоны проектов:Баннеры";
        private const string BannerPrefix = "Шаблон:Статья проекта ";
        private const string CategoryPrefix = "Статьи проекта ";
        internal const int CategoryBatchSize = 500;
        internal const int SubjectBatchSize = 50;

        private readonly HashSet<int> selectedNamespaces = namespaces.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToHashSet();
        private readonly HashSet<long> seen = new();
        private readonly Queue<long> pending = new();
        private long nextBatchAt;
        private string next;
        private bool sourceFinished;
        internal int Examined { get; private set; }
        internal int? Total { get; private set; }
        internal bool Chronological => direction is "older" or "newer";

        internal int CompareDates(string left, string right) => PendingFeedOrder.CompareDates(left, right, direction);

        internal static string[] LoadNames(MediaWikiSite site, CancellationToken token)
        {
            var names = ReadList(site, "categorymembers", "&cmnamespace=10&cmlimit=max&cmtitle=" +
                MediaWikiSite.Encode(BannerCategory), token).Select(template => (string)template.Attribute("title"))
                .Where(title => title != null && title.StartsWith(BannerPrefix, StringComparison.Ordinal))
                .Select(title => title[BannerPrefix.Length..]).ToHashSet(StringComparer.Ordinal);
            var categories = ReadList(site, "allcategories", "&aclimit=max&acprefix=" + MediaWikiSite.Encode(CategoryPrefix), token)
                .Select(category => category.Value)
                .Where(title => title.StartsWith(CategoryPrefix, StringComparison.Ordinal))
                .Select(title => title[CategoryPrefix.Length..]);
            names.IntersectWith(categories);
            return names.Order(StringComparer.Create(CultureInfo.GetCultureInfo("ru"), true)).ToArray();
        }

        private static IEnumerable<XElement> ReadList(MediaWikiSite site, string module, string parameters, CancellationToken token)
        {
            string continuation = null;
            do
            {
                var response = site.Query("action=query&list=" + module + parameters + continuation, token);
                var list = response.Element("query")?.Element(module)
                    ?? throw new InvalidOperationException("MediaWiki did not return the requested list.".T());
                foreach (XElement row in list.Elements())
                    yield return row;
                string following = MediaWikiSite.ContinueWith(response);
                if (following == continuation)
                    yield break;
                continuation = following;
            } while (continuation != null);
        }

        private readonly Queue<XElement> matchesInReserve = new();
        private bool scanComplete;

        internal (XElement[] Items, bool Finished) FillQueue(MediaWikiSite site, int slots, CancellationToken token,
            Action<int> progress)
        {
            if (matchesInReserve.Count == 0 && !scanComplete)
            {
                var batch = Read(site, SubjectBatchSize, token, progress);
                scanComplete = batch.Finished;
                foreach (var item in batch.Items)
                    matchesInReserve.Enqueue(item);
            }
            int count = Math.Min(matchesInReserve.Count, Math.Max(1, slots));
            var items = new XElement[count];
            for (int i = 0; i < count; i++)
                items[i] = matchesInReserve.Dequeue();
            return (items, scanComplete && matchesInReserve.Count == 0);
        }

        internal (XElement[] Items, bool Finished) Read(MediaWikiSite site, int limit, CancellationToken token,
            Action<int> progress = null)
        {
            // Limit sustained background scans while allowing the first batch immediately.
            long delay = nextBatchAt - Environment.TickCount64;
            if (delay > 0)
                token.WaitHandle.WaitOne((int)delay);
            token.ThrowIfCancellationRequested();
            nextBatchAt = Environment.TickCount64 + 300;
            if (pending.Count == 0 && !sourceFinished)
                FillCategory(site, token);

            long[] members = pending.Take(Math.Clamp(limit, 1, SubjectBatchSize)).ToArray();
            long[] ids = members.Where(id => id > 0 && !seen.Contains(id)).Distinct().ToArray();
            var matches = new List<XElement>();
            if (ids.Length > 0)
            {
                var response = site.Query("action=query&prop=info|flagged&maxlag=5&pageids=" + Numbers(ids), token);
                var subjects = response.Element("query")?.Element("pages")
                    ?? throw new InvalidOperationException("MediaWiki did not return the requested list.".T());
                var pages = subjects.Elements("page").Where(MatchesFilters).ToDictionary(page => (long)page.Attribute("pageid"));
                foreach (long id in ids)
                    if (pages.TryGetValue(id, out XElement page))
                        matches.Add(page);
            }

            XElement[] results = FormatPendingPages(site, matches, maxDiff, token);
            token.ThrowIfCancellationRequested();
            seen.UnionWith(ids);
            for (int i = 0; i < members.Length; i++)
                pending.Dequeue();
            Examined += members.Length;
            if (Chronological)
                Array.Sort(results, (left, right) => CompareDates((string)left.Attribute("pending_since"),
                    (string)right.Attribute("pending_since")));
            progress?.Invoke(Examined);
            return (results, sourceFinished && pending.Count == 0);
        }

        private void FillCategory(MediaWikiSite site, CancellationToken token)
        {
            string ns = includeOtherNamespaces ? "" : "&gcmnamespace=" +
                string.Join("|", selectedNamespaces.SelectMany(id => new[] { id, id + 1 }).Distinct());
            var response = site.Query("action=query&generator=categorymembers&gcmlimit=" + CategoryBatchSize
                + ns + "&gcmtitle=" + MediaWikiSite.Encode("Категория:" + CategoryPrefix + project) +
                "&prop=info&inprop=subjectid&maxlag=5" + next, token);
            token.ThrowIfCancellationRequested();
            foreach (XElement page in response.Descendants("page").OrderBy(page => (int?)page.Attribute("index") ?? 0))
                pending.Enqueue((long?)page.Attribute("subjectid") ??
                    ((int?)page.Attribute("ns") % 2 == 0 ? (long?)page.Attribute("pageid") ?? 0 : 0));
            string continuation = MediaWikiSite.ContinueWith(response);
            sourceFinished = continuation == null || continuation == next;
            next = continuation;
            if (sourceFinished)
                Total = Examined + pending.Count;
        }

        internal static XElement[] FormatPendingPages(MediaWikiSite site, IEnumerable<XElement> pages, int maxDiff, CancellationToken token)
        {
            var matches = pages.Where(page => StableId(page) is > 0 and var stable &&
                (long?)page.Attribute("lastrevid") is > 0 and var current && current != stable).ToArray();
            var sizes = new Dictionary<long, int>();
            if (maxDiff > 0 && matches.Length > 0)
            {
                foreach (long[] chunk in matches.Select(StableId).Distinct().Chunk(50))
                {
                    var revisions = site.Query("action=query&prop=revisions&rvprop=ids|size&maxlag=5&revids=" + Numbers(chunk), token).Descendants("rev");
                    foreach (XElement revision in revisions)
                        if ((int?)revision.Attribute("size") is int size)
                            sizes[(long)revision.Attribute("revid")] = size;
                }
            }

            var results = new List<XElement>();
            foreach (XElement page in matches)
            {
                long stable = StableId(page);
                int? sizeChange = (int?)page.Attribute("length") is int length && sizes.TryGetValue(stable, out int size)
                    ? length - size : null;
                if (maxDiff > 0 && (!sizeChange.HasValue || Math.Abs(sizeChange.Value) > maxDiff))
                    continue;
                page.SetAttributeValue("revid", (long)page.Attribute("lastrevid"));
                page.SetAttributeValue("stable_revid", stable);
                page.SetAttributeValue("pending_since", (string)page.Element("flagged")?.Attribute("pending_since"));
                page.SetAttributeValue("diff_size", sizeChange);
                results.Add(page);
            }
            return results.ToArray();
        }

        private bool MatchesFilters(XElement page)
        {
            int ns = (int?)page.Attribute("ns") ?? -1;
            bool redirect = page.Attribute("redirect") != null;
            bool matchesNamespace = selectedNamespaces.Contains(ns) ||
                (includeOtherNamespaces && ns >= 0 && ns % 2 == 0 && ns is not (0 or 6 or 10 or 14));
            return matchesNamespace && (redirects == "all" || redirect == (redirects == "redirects"));
        }

        private static long StableId(XElement page) => (long?)page.Element("flagged")?.Attribute("stable_revid") ?? 0;
        private static string Numbers(IEnumerable<long> values) => string.Join("|", values.Select(MediaWikiSite.Number));
    }
}
