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

    internal static class ContributionRankings
    {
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

        internal static ContributorCount[] MyReviewedAuthors(MediaWikiSite site, string user, IProgress<int> progress, CancellationToken token)
        {
            // Read the account name as spelled by this wiki, including when a bot password was used.
            string reviewer = (string)site.Query("action=query&meta=userinfo&assert=user", token)
                .Element("query")?.Element("userinfo")?.Attribute("name") ?? user;
            var seen = new HashSet<long>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var batch in Read(site, "logevents", "letype=review&leprop=type|details&lelimit=max&leuser=" +
                MediaWikiSite.Encode(reviewer), token))
            {
                var ids = batch.Where(item => (string)item.Attribute("action") is "approve" or "approve-i")
                    .Select(item => (long?)item.Element("params")?.Elements("param")
                    .FirstOrDefault(param => (string)param.Attribute("_idx") == "0") ?? 0)
                    .Where(id => id > 0 && seen.Add(id));
                foreach (long[] chunk in ids.Chunk(50))
                {
                    var revisions = site.Query("action=query&prop=revisions&rvprop=ids|user|userid|flagged&revids=" +
                        string.Join("|", chunk.Select(MediaWikiSite.Number)), token).Descendants("rev");
                    foreach (var revision in revisions)
                    {
                        string author = (string)revision.Attribute("user");
                        if ((long?)revision.Attribute("userid") > 0 && author != reviewer &&
                            (string)revision.Element("flagged")?.Attribute("user") == reviewer)
                            Add(counts, author);
                    }
                }
                progress?.Report(seen.Count);
            }
            return Top(counts);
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
