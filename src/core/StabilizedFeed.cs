using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;

namespace sweepnet
{
    internal sealed class StabilizedFeed(string namespaces, string redirects, int maxDiff, string direction = "auto")
    {
        internal const string Source = "Википедия:Стабилизация/Неотпатрулированные страницы";
        private static readonly Regex TablePage = new(@"^[\t ]*\|[\t ]*\[\[([^|\]\r\n]+)(?:\|[^\]\r\n]+)?\]\]",
            RegexOptions.Multiline | RegexOptions.NonBacktracking);
        private readonly HashSet<string> allowed = namespaces.Split('|').ToHashSet(StringComparer.Ordinal);
        private readonly PendingFeedOrder order = new(direction);
        private string[] titles;
        private int offset;
        private string continuation;
        internal int Examined { get; private set; }
        internal int? Total => titles?.Length;

        internal static string[] ReadTitles(string wikitext) => TablePage.Matches(wikitext)
            .Select(match => match.Groups[1].Value.Trim().Replace('_', ' '))
            .Where(title => title.Length > 0 && !title.Contains('#'))
            .Distinct(StringComparer.Ordinal).ToArray();

        internal (XElement[] Items, bool Finished) Read(MediaWikiSite site, int limit, CancellationToken token,
            Action progress = null) => order.Read(limit, token, batchSize =>
            {
                var batch = ReadBatch(site, batchSize, token);
                progress?.Invoke();
                return batch;
            });

        private (XElement[] Items, bool Finished) ReadBatch(MediaWikiSite site, int limit, CancellationToken token)
        {
            if (site.IsUkrainianWikipedia)
                return ReadConfiguredPages(site, limit, token);

            if (titles == null)
            {
                XElement response = site.Query("action=query&prop=revisions&rvprop=content&rvslots=main&titles=" +
                    MediaWikiSite.Encode(Source), token);
                string text = (string)response.Descendants("slot").FirstOrDefault(slot => (string)slot.Attribute("role") == "main")
                    ?? throw new InvalidOperationException("Could not load the stabilization list.".T());
                titles = ReadTitles(text);
            }

            var pages = new List<XElement>();
            string[] requested = titles.Skip(offset).Take(limit).ToArray();
            foreach (string[] batch in requested.Chunk(5))
            {
                string query = "action=query&prop=info|flagged&titles=" + string.Join("|", batch.Select(MediaWikiSite.Encode));
                var response = site.Query(query, token);
                var byTitle = response.Descendants("page").Where(page => (string)page.Attribute("title") != null)
                    .ToDictionary(page => (string)page.Attribute("title"), StringComparer.Ordinal);
                var normalized = response.Element("query")?.Element("normalized")?.Elements("n")
                    .ToDictionary(item => (string)item.Attribute("from"), item => (string)item.Attribute("to"), StringComparer.Ordinal);
                foreach (string title in batch)
                {
                    if (byTitle.TryGetValue(normalized?.GetValueOrDefault(title) ?? title, out XElement page) &&
                        Matches(page))
                        pages.Add(page);
                }
            }
            XElement[] result = WikiProjectFeed.FormatPendingPages(site, pages, maxDiff, token);
            token.ThrowIfCancellationRequested();
            offset += requested.Length;
            Examined = offset;
            return (result, offset >= titles.Length);
        }

        private (XElement[] Items, bool Finished) ReadConfiguredPages(MediaWikiSite site, int limit, CancellationToken token)
        {
            XElement response = site.Query("action=query&generator=configuredpages&prop=info|flagged" +
                "&gcpnamespace=" + MediaWikiSite.Encode(namespaces) + "&gcplimit=" + Math.Clamp(limit, 1, 50) +
                continuation, token);
            XElement[] result = WikiProjectFeed.FormatPendingPages(site, response.Descendants("page").Where(Matches), maxDiff, token);
            token.ThrowIfCancellationRequested();
            Examined += response.Descendants("page").Count();
            string next = MediaWikiSite.ContinueWith(response);
            bool finished = next == null || next == continuation;
            continuation = next;
            return (result, finished);
        }

        private bool Matches(XElement page) => allowed.Contains((string)page.Attribute("ns") ?? "") &&
            (redirects == "all" || (page.Attribute("redirect") != null) == (redirects == "redirects")) &&
            HasActiveStabilization(page);

        private static bool HasActiveStabilization(XElement page)
        {
            string expiry = (string)page.Element("flagged")?.Attribute("protection_expiry");
            return expiry is "infinity" or "infinite" || DateTimeOffset.TryParse(expiry, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out DateTimeOffset time) && time > DateTimeOffset.UtcNow;
        }
    }
}
