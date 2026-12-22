using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace sweepnet
{
    internal sealed class PendingFeedOrder(string direction)
    {
        private readonly List<XElement> pages = [];
        private bool loaded;
        private int offset;

        internal (XElement[] Items, bool Finished) Read(int limit, CancellationToken token,
            Func<int, (XElement[] Items, bool Finished)> readBatch)
        {
            if (direction == "auto")
                return readBatch(limit);

            while (!loaded)
            {
                token.ThrowIfCancellationRequested();
                var (items, finished) = readBatch(50);
                pages.AddRange(items);
                if (!finished)
                    continue;

                pages.Sort(ComparePendingSince);
                loaded = true;
            }

            token.ThrowIfCancellationRequested();
            XElement[] result = pages.Skip(offset).Take(limit).ToArray();
            offset += result.Length;
            return (result, offset == pages.Count);
        }

        private int ComparePendingSince(XElement left, XElement right) =>
            CompareDates((string)left.Attribute("pending_since"), (string)right.Attribute("pending_since"), direction);

        internal static int CompareDates(string leftDate, string rightDate, string direction)
        {
            if (leftDate == null || rightDate == null)
                return leftDate == rightDate ? 0 : leftDate == null ? 1 : -1;
            int order = string.CompareOrdinal(leftDate, rightDate);
            return direction == "newer" ? order : -order;
        }
    }
}
