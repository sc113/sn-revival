using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace sweepnet
{
    internal sealed record ContributorCount(string Name, int Count)
    {
        public override string ToString() => $"{Name} · {Count:N0}";
    }

    internal sealed record PersonalRanking(ContributorCount[] Editors, int EntriesRead, int Days, bool Limited);
    internal readonly record struct RankingProgress(int Entries, int? EntryLimit = null, TimeSpan Scanned = default, int Days = 0);

    internal static class ContributionRankings
    {
        internal const int PersonalDays = 90;
        internal const int PersonalEntries = 2500;
        internal static readonly TimeSpan PersonalTimeLimit = TimeSpan.FromSeconds(30);

        internal static string NormalizeUser(string value, MediaWikiSite site = null)
        {
            string name = value.Replace('_', ' ').Trim().TrimStart(':');
            int colon = name.IndexOf(':');
            if (colon > 0)
            {
                string prefix = name[..colon].Trim();
                if (prefix.Equals("u", StringComparison.OrdinalIgnoreCase) || prefix.Equals("user", StringComparison.OrdinalIgnoreCase) ||
                    prefix.Equals("участник", StringComparison.OrdinalIgnoreCase) || prefix.Equals("участница", StringComparison.OrdinalIgnoreCase) ||
                    site?.NamespaceId(prefix) == "2")
                    name = name[(colon + 1)..].Trim();
            }
            return name;
        }

        internal static ContributorCount[] ActiveEditors(MediaWikiSite site, int days, IProgress<RankingProgress> progress, CancellationToken token)
        {
            var excluded = new HashSet<long>();
            foreach (string right in new[] { "autoreview", "autopatrol" })
            foreach (var batch in Read(site, "allusers", "aulimit=max&aurights=" + right, token))
            foreach (var account in batch)
                if ((long?)account.Attribute("userid") is > 0 and var id)
                    excluded.Add(id);

            DateTimeOffset now = DateTimeOffset.UtcNow;
            DateTimeOffset end = now.AddDays(-days);
            string query = "rclimit=max&rctype=edit|new&rcshow=!anon|!bot&rcprop=user|userid|timestamp" +
                "&rcstart=" + Format(now) + "&rcend=" + Format(end);
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            int read = 0;
            TimeSpan coverage = TimeSpan.Zero;
            foreach (var batch in Read(site, "recentchanges", query, token))
            {
                foreach (var edit in batch)
                    if ((long?)edit.Attribute("userid") is > 0 and var id && !excluded.Contains(id))
                        Add(counts, (string)edit.Attribute("user"));
                read += batch.Length;
                if (DateTimeOffset.TryParse((string)batch.LastOrDefault()?.Attribute("timestamp"),
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset last))
                    coverage = TimeSpan.FromTicks(Math.Clamp((now - last).Ticks, coverage.Ticks, (now - end).Ticks));
                progress?.Report(new RankingProgress(read, Scanned: coverage, Days: days));
            }
            return Top(counts);
        }

        internal sealed class PersonalHistory
        {
            private readonly SemaphoreSlim load = new(1);
            private ReviewHistory history;
            private volatile PersonalRanking result;

            internal PersonalRanking Result => result;

            internal PersonalRanking ReadMore(MediaWikiSite site, string signedInUser, IProgress<RankingProgress> progress,
                CancellationToken token)
            {
                load.Wait(token);
                try
                {
                    history ??= new ReviewHistory(site.AccountName ?? signedInUser.Split('@')[0], DateTimeOffset.UtcNow);
                    return result = history.ReadMore(site, progress, token);
                }
                finally { load.Release(); }
            }
        }

        internal sealed class ReviewHistory(string reviewer, DateTimeOffset now)
        {
            private readonly HashSet<long> seen = [];
            private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);
            private int entriesRead;
            private int completedDays;
            private string continuation;

            internal PersonalRanking ReadMore(MediaWikiSite site, IProgress<RankingProgress> progress, CancellationToken token,
                int maxEntries = PersonalEntries, TimeSpan? timeLimit = null)
            {
                using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
                budget.CancelAfter(timeLimit ?? PersonalTimeLimit);
                int days = completedDays + PersonalDays;
                DateTimeOffset end = now.AddDays(-days);
                DateTimeOffset start = now.AddDays(-completedDays);
                if (completedDays != 0)
                    start = start.AddSeconds(-1);
                string query = "action=query&maxlag=5&list=logevents&letype=review&leprop=type|details&leuser=" +
                    MediaWikiSite.Encode(reviewer) + "&lestart=" + Format(start) + "&leend=" + Format(end);
                var idsRead = new HashSet<long>();
                var authorsRead = new Dictionary<string, int>(StringComparer.Ordinal);
                string next = continuation;
                int processed = 0;
                bool complete = false;
                try
                {
                    while (processed < maxEntries)
                    {
                        var response = site.Query(query + "&lelimit=" + Math.Min(100, maxEntries - processed) + next, budget.Token);
                        var log = response.Element("query")?.Element("logevents") ??
                            throw new InvalidOperationException("MediaWiki did not return the requested list.".T());
                        XElement[] entries = log.Elements().ToArray();
                        long[] ids = entries.Where(item => (string)item.Attribute("action") is "approve" or "approve-i")
                            .Select(item => (long?)item.Element("params")?.Elements("param")
                            .FirstOrDefault(param => (string)param.Attribute("_idx") == "0") ?? 0)
                            .Where(id => id > 0 && !seen.Contains(id) && !idsRead.Contains(id)).Distinct().ToArray();
                        string[] authors = ReadAuthors(site, reviewer, ids, budget.Token);
                        idsRead.UnionWith(ids);
                        foreach (string author in authors)
                            Add(authorsRead, author);
                        processed += entries.Length;
                        progress?.Report(new RankingProgress(processed, maxEntries));
                        string cursor = MediaWikiSite.ContinueWith(response);
                        if (cursor != null && cursor == next)
                            throw new InvalidOperationException("MediaWiki did not return the requested list.".T());
                        next = cursor;
                        if (next == null)
                        {
                            complete = true;
                            break;
                        }
                    }
                }
                catch (OperationCanceledException error) when (!token.IsCancellationRequested &&
                    (budget.IsCancellationRequested || error.InnerException is TimeoutException))
                {
                    // Retain completed API pages and resume at the first unread page.
                }
                token.ThrowIfCancellationRequested();
                seen.UnionWith(idsRead);
                foreach (var (author, count) in authorsRead)
                    counts[author] = counts.GetValueOrDefault(author) + count;
                entriesRead += processed;
                continuation = next;
                if (complete)
                    completedDays = days;
                return new PersonalRanking(Top(counts), entriesRead, days, Limited: !complete);
            }
        }

        private static string[] ReadAuthors(MediaWikiSite site, string reviewer, long[] ids, CancellationToken token)
        {
            var authors = new List<string>();
            foreach (long[] chunk in ids.Chunk(50))
            {
                var revisions = site.Query("action=query&prop=revisions&rvprop=ids|user|userid|flagged&revids=" +
                    string.Join("|", chunk.Select(MediaWikiSite.Number)), token).Descendants("rev");
                foreach (XElement revision in revisions)
                {
                    string author = (string)revision.Attribute("user");
                    if ((long?)revision.Attribute("userid") > 0 && author != reviewer &&
                        (string)revision.Element("flagged")?.Attribute("user") == reviewer)
                        authors.Add(author);
                }
            }
            return authors.ToArray();
        }

        private static IEnumerable<XElement[]> Read(MediaWikiSite site, string module, string query, CancellationToken token)
        {
            string next = null;
            do
            {
                token.ThrowIfCancellationRequested();
                XElement response = site.Query("action=query&maxlag=5&list=" + module + "&" + query + next, token);
                var list = response.Element("query")?.Element(module);
                if (list == null)
                    throw new InvalidOperationException("MediaWiki did not return the requested list.".T());
                yield return list.Elements().ToArray();

                string continuation = MediaWikiSite.ContinueWith(response);
                if (continuation == next)
                    yield break;
                next = continuation;
            } while (next != null);
        }

        private static string Format(DateTimeOffset date) => date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        private static void Add(Dictionary<string, int> counts, string user)
        {
            if (!string.IsNullOrEmpty(user) && !user.StartsWith('~'))
                counts[user] = counts.GetValueOrDefault(user) + 1;
        }

        private static ContributorCount[] Top(Dictionary<string, int> counts) => counts
            .OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.CurrentCultureIgnoreCase)
            .Take(100).Select(entry => new ContributorCount(entry.Key, entry.Value)).ToArray();
    }
}
