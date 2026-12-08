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

    internal readonly record struct PersonalRanking(ContributorCount[] Editors, int EntriesRead, bool Limited);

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

        internal static ContributorCount[] ActiveEditors(MediaWikiSite site, int days, IProgress<int> progress, CancellationToken token)
        {
            var excluded = new HashSet<long>();
            foreach (string right in new[] { "autoreview", "autopatrol" })
            foreach (var batch in Read(site, "allusers", "aulimit=max&aurights=" + right, token))
            foreach (var account in batch)
                if ((long?)account.Attribute("userid") is > 0 and var id)
                    excluded.Add(id);

            DateTimeOffset now = DateTimeOffset.UtcNow;
            string query = "rclimit=max&rctype=edit|new&rcshow=!anon|!bot&rcprop=user|userid" +
                "&rcstart=" + Format(now) + "&rcend=" + Format(now.AddDays(-days));
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            int read = 0;
            foreach (var batch in Read(site, "recentchanges", query, token))
            {
                foreach (var edit in batch)
                    if ((long?)edit.Attribute("userid") is > 0 and var id && !excluded.Contains(id))
                        Add(counts, (string)edit.Attribute("user"));
                progress?.Report(read += batch.Length);
            }
            return Top(counts);
        }

        internal static PersonalRanking ReviewedAuthors(MediaWikiSite site, string reviewer, IProgress<int> progress,
            CancellationToken token, int maxEntries = PersonalEntries, TimeSpan? timeLimit = null)
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(timeLimit ?? PersonalTimeLimit);
            var seen = new HashSet<long>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            int processed = 0;
            try
            {
                string query = "letype=review&leprop=type|details&lelimit=100&leuser=" +
                    MediaWikiSite.Encode(reviewer) + "&leend=" + Format(DateTimeOffset.UtcNow.AddDays(-PersonalDays));
                foreach (XElement[] batch in Read(site, "logevents", query, budget.Token))
                {
                    var entries = batch.Take(maxEntries - processed).ToArray();
                    var ids = entries.Where(item => (string)item.Attribute("action") is "approve" or "approve-i")
                        .Select(item => (long?)item.Element("params")?.Elements("param")
                        .FirstOrDefault(param => (string)param.Attribute("_idx") == "0") ?? 0)
                        .Where(id => id > 0 && seen.Add(id));
                    var authors = new List<string>();
                    foreach (long[] chunk in ids.Chunk(50))
                    {
                        var revisions = site.Query("action=query&prop=revisions&rvprop=ids|user|userid|flagged&revids=" +
                            string.Join("|", chunk.Select(MediaWikiSite.Number)), budget.Token).Descendants("rev");
                        foreach (XElement revision in revisions)
                        {
                            string author = (string)revision.Attribute("user");
                            if ((long?)revision.Attribute("userid") > 0 && author != reviewer &&
                                (string)revision.Element("flagged")?.Attribute("user") == reviewer)
                                authors.Add(author);
                        }
                    }
                    foreach (string author in authors)
                        Add(counts, author);
                    processed += entries.Length;
                    progress?.Report(processed);
                    if (processed >= maxEntries)
                        return new PersonalRanking(Top(counts), processed, Limited: true);
                }
            }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested &&
                (budget.IsCancellationRequested || error.InnerException is TimeoutException))
            {
                return new PersonalRanking(Top(counts), processed, Limited: true);
            }
            return new PersonalRanking(Top(counts), processed, Limited: false);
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
