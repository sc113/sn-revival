using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace sweepnet
{
    internal sealed class UnreviewedFeed
    {
        internal int Examined { get; private set; }
        private sealed class NamespaceCursor(string ns)
        {
            internal string Namespace { get; } = ns;
            internal Queue<XElement> Pages { get; } = new();
            internal string Continuation;
            internal bool Finished;

            // FlaggedRevs sorts on page_title, without the namespace prefix.
            internal string NextTitle => SortTitle(Pages.Peek());

            internal string SortTitle(XElement page)
            {
                string title = (string)page.Attribute("title") ?? "";
                return (Namespace == "0" ? title : title[(title.IndexOf(':') + 1)..]).Replace(' ', '_');
            }
        }

        private readonly NamespaceCursor[] namespaces;
        private readonly string redirectFilter;
        private readonly string start;
        private readonly List<XElement> pending = new();

        internal UnreviewedFeed(string namespaces, string redirectFilter, string start)
        {
            this.namespaces = namespaces.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Distinct().Select(ns => new NamespaceCursor(ns)).ToArray();
            this.redirectFilter = redirectFilter;
            this.start = string.IsNullOrEmpty(start) ? "" : "&gurstart=" + MediaWikiSite.Encode(start.Trim().Replace(' ', '_'));
        }

        internal (XElement[] Items, bool Finished) Read(MediaWikiSite site, int limit, CancellationToken cancellation,
            Action progress = null)
        {
            while (pending.Count < limit)
            {
                foreach (NamespaceCursor cursor in namespaces)
                {
                    // The combined namespace query sorts a much larger set on Wikimedia.
                    // Fetch each namespace separately and merge the already sorted pages.
                    while (cursor.Pages.Count == 0 && !cursor.Finished)
                    {
                        Fill(site, limit, cursor, cancellation);
                        progress?.Invoke();
                    }
                }

                NamespaceCursor next = namespaces.Where(cursor => cursor.Pages.Count > 0)
                    .MinBy(cursor => cursor.NextTitle, StringComparer.Ordinal);
                if (next == null)
                    break;
                pending.Add(next.Pages.Dequeue());
            }

            cancellation.ThrowIfCancellationRequested();
            var items = pending.ToArray();
            pending.Clear();
            return (items, namespaces.All(cursor => cursor.Finished && cursor.Pages.Count == 0));
        }

        private void Fill(MediaWikiSite site, int limit, NamespaceCursor cursor, CancellationToken cancellation)
        {
            XElement response = site.Query("action=query&generator=unreviewedpages&prop=info|flagged&gurnamespace=" + cursor.Namespace +
                "&gurfilterlevel=0&gurfilterredir=" + redirectFilter + "&gurlimit=" + limit +
                (cursor.Continuation ?? start), cancellation);

            cancellation.ThrowIfCancellationRequested();
            string next = MediaWikiSite.ContinueWith(response);
            cursor.Finished = next == null || next == cursor.Continuation;
            cursor.Continuation = next;
            var pages = response.Element("query")?.Element("pages")?.Elements("page").ToArray() ?? [];
            Examined += pages.Length;
            foreach (XElement page in pages.Where(page => page.Element("flagged")?.Attribute("stable_revid") == null &&
                (long?)page.Attribute("lastrevid") > 0).OrderBy(cursor.SortTitle, StringComparer.Ordinal))
            {
                page.SetAttributeValue("revid", (long)page.Attribute("lastrevid"));
                cursor.Pages.Enqueue(page);
            }
        }
    }
}
