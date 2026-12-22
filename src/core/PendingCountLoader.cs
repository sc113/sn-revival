using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace sweepnet
{
    internal sealed record PendingDetails(int Count, string FirstTimestamp);

    internal sealed record PendingTail(long Stable, long Parent);

    internal sealed class PendingCountLoader
    {
        private CancellationTokenSource active;
        private Task worker = Task.CompletedTask;

        internal void Cancel() => active?.Cancel();

        // Called by the sidebar timer. Keep one metadata reader independent of the diff cache.
        internal void Update(MediaWikiSite site, Func<Element[]> articles)
        {
            if (site == null || !worker.IsCompleted)
                return;
            long now = Environment.TickCount64;
            var batch = articles().Where(a => a.PendingCount == null && !a.error && a.NextCountAttempt <= now)
                .Take(50).ToArray();
            if (batch.Length == 0)
                return;

            active?.Dispose();
            active = new CancellationTokenSource();
            var token = active.Token;
            worker = Task.Run(() =>
            {
                try { Load(site, batch, token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception error) { Logging.AddLog(error.Message); }
                finally
                {
                    if (!token.IsCancellationRequested)
                        foreach (var article in batch)
                            article.NextCountAttempt = Environment.TickCount64 + 60000;
                }
            });
        }

        internal static void Load(MediaWikiSite site, Element[] batch, CancellationToken token)
        {
            var remaining = new List<(Element Article, long Stable, long Parent, int Count)>();
            var missing = new List<Element>();
            foreach (var article in batch)
            {
                if (article.PendingCount != null) continue;
                if (article.PendingTail is { } tail)
                    remaining.Add((article, tail.Stable, tail.Parent, 2));
                else
                    missing.Add(article);
            }
            if (missing.Count > 0)
            {
                var titles = missing.ToLookup(a => a.title.Replace('_', ' '), StringComparer.Ordinal);
                string names = string.Join("|", titles.Select(g => MediaWikiSite.Encode(g.Key)));
                var result = site.Query("action=query&prop=flagged|revisions&rvprop=ids|timestamp&maxlag=5&titles=" + names, token);
                var normalized = result.Descendants("n").ToLookup(n => (string)n.Attribute("to"), n => (string)n.Attribute("from"));
                foreach (var page in result.Descendants("page"))
                {
                    string title = (string)page.Attribute("title");
                    if (title == null || page.Descendants("rev").FirstOrDefault() is not XElement revision)
                        continue;
                    long stable = (long?)page.Element("flagged")?.Attribute("stable_revid") ?? 0;
                    foreach (var name in normalized[title].Append(title))
                        foreach (var article in titles[name])
                        {
                            article.QueryEditTimestamp = (string)revision.Attribute("timestamp");
                            if ((long?)revision.Attribute("revid") == stable)
                                article.Pending = new PendingDetails(0, null);
                            else
                                Advance(article, stable, revision, 1);
                        }
                }
            }

            // Follow parent IDs in batches before switching to individual long histories.
            for (int round = 0; round < 4 && remaining.Count > 0; round++)
            {
                Pause();
                var parents = remaining.ToArray();
                remaining.Clear();
                string ids = string.Join("|", parents.Select(p => p.Parent).Distinct());
                var revisions = site.Query("action=query&prop=revisions&rvprop=ids|timestamp&maxlag=5&revids=" + ids, token)
                    .Descendants("rev").ToDictionary(r => (long)r.Attribute("revid"));
                foreach (var (article, stable, parent, count) in parents)
                    if (revisions.TryGetValue(parent, out var revision))
                        Advance(article, stable, revision, count + 1);
            }

            foreach (var (article, stable, parent, scanned) in remaining)
            {
                string query = "action=query&prop=revisions&rvprop=ids|timestamp&rvlimit=500&maxlag=5&rvstartid=" +
                    parent + (stable > 0 ? "&rvendid=" + stable : "") + "&titles=" + MediaWikiSite.Encode(article.title);
                int count = scanned;
                long expected = parent;
                string next = "";
                while (expected > stable && next != null && article.PendingCount == null)
                {
                    Pause();
                    var response = site.Query(query + next, token);
                    foreach (var revision in response.Descendants("rev"))
                    {
                        if ((long?)revision.Attribute("revid") != expected)
                            break;
                        count++;
                        expected = (long?)revision.Attribute("parentid") ?? -1;
                        if (expected == stable)
                        {
                            article.Pending = new PendingDetails(count, (string)revision.Attribute("timestamp"));
                            break;
                        }
                    }
                    string continuation = MediaWikiSite.ContinueWith(response);
                    if (continuation == next) break;
                    next = continuation;
                }
            }

            void Advance(Element article, long stable, XElement revision, int count)
            {
                if (article.PendingCount != null || (long?)revision.Attribute("parentid") is not long parent)
                    return;
                if (parent == stable)
                    article.Pending = new PendingDetails(count, (string)revision.Attribute("timestamp"));
                else if (parent > stable)
                    remaining.Add((article, stable, parent, count));
            }

            void Pause()
            {
                if (token.WaitHandle.WaitOne(300))
                    token.ThrowIfCancellationRequested();
            }
        }
    }
}
