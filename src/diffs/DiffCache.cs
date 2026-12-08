using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace sweepnet
{
    public sealed class DiffDataResult
    {
        public string data { get; }
        public List<DiffPiece> pieces { get; }
        public Element element { get; }

        public DiffDataResult(string data, List<DiffPiece> pieces, Element element)
        {
            this.data = data;
            this.pieces = pieces;
            this.element = element;
        }
    }

    public sealed class DiffCache
    {
        private sealed class Entry
        {
            public Element Element { get; }
            public bool Requested { get; set; }
            public bool Published { get; set; }
            public bool Skip { get; set; }
            public bool ReloadHistory { get; }
            public DiffDataResult Result { get; set; }

            public Entry(Element element, bool requested = false, bool reloadHistory = false)
            {
                Element = element;
                Requested = requested;
                ReloadHistory = reloadHistory;
            }
        }

        private readonly CoreOperations core;
        private readonly object gate = new();
        private readonly List<Entry> entries = new();
        private bool workerRunning;
        private bool shouldRun;
        private bool preview;
        private int generation;

        public DiffCache(CoreOperations core)
        {
            this.core = core;
        }

        public void AddRev_last(Element element, bool restart = true)
        {
            lock (gate)
            {
                if (!entries.Any(entry => entry.Element == element))
                    entries.Add(new Entry(element));
            }
            if (restart)
                RunThread();
        }

        public void AddRev_first(Element element, bool restart = true, bool sworq = false, bool reloadHistory = false)
        {
            lock (gate)
            {
                entries.RemoveAll(entry => entry.Element == element);
                if (sworq)
                {
                    foreach (Entry entry in entries)
                        entry.Requested = false;
                }
                entries.Insert(0, new Entry(element, sworq, reloadHistory));
            }
            if (restart)
                RunThread();
        }

        public void RunThread()
        {
            lock (gate)
            {
                shouldRun = true;
                if (workerRunning)
                    return;
                workerRunning = true;
            }
            _ = Task.Run(LoadEntries);
        }

        private void LoadEntries()
        {
            while (true)
            {
                Entry entry;
                bool renderPage;
                int version;
                lock (gate)
                {
                    entry = shouldRun
                        ? entries.FirstOrDefault(item => item.Requested && item.Result == null) ??
                            entries.Take(Math.Max(1, Options.GetOptionInt("buff3"))).FirstOrDefault(item => item.Result == null)
                        : null;
                    if (entry == null)
                    {
                        workerRunning = false;
                        return;
                    }
                    renderPage = preview;
                    version = generation;
                }

                bool skip = false;
                DiffDataResult result;
                try
                {
                    result = Load(entry.Element, renderPage, entry.ReloadHistory, out skip);
                }
                catch (Exception error)
                {
                    result = Error(entry.Element, error.Message);
                }

                lock (gate)
                {
                    if (generation != version || !entries.Contains(entry))
                        continue;
                    entry.Result = result;
                    entry.Skip = skip;
                    entry.Element.loaded = true;
                    Publish(entry);
                }
            }
        }

        private DiffDataResult Load(Element element, bool renderPage, bool reloadHistory, out bool skip)
        {
            skip = false;
            if (reloadHistory || element.page.list.Count == 0 || element.page.maxid != element.curr_id)
            {
                if (!element.page.LoadRevision(-1))
                    return Error(element, "Error while loading!".T());
                element.Check();
                element.MakeRevisions();
            }

            if (element.skip_me || element.delete_me)
            {
                skip = true;
                return new DiffDataResult("", new List<DiffPiece>(), element);
            }

            if (renderPage)
            {
                string html = DiffBase._GetView(core, element);
                return string.IsNullOrEmpty(html) ? Error(element, "Error while loading!".T())
                    : new DiffDataResult(html, new List<DiffPiece>(), element);
            }

            DiffTemporaryResult diff = DiffBase._GetDiff(core, element);
            if (diff == null)
                return Error(element, "Error while loading!".T());

            skip = !element.OpenedManually && !element.RetainAfterEditOrReview &&
                Options.GetOptionInt("skip_null") == 1 && diff.data.Contains("<!--diff_is_empty-->");
            return new DiffDataResult(diff.data, diff.pieces, element);
        }

        private static DiffDataResult Error(Element element, string message)
        {
            element.error = true;
            return new DiffDataResult(DiffBase.PageMessage(element.title, message),
                new List<DiffPiece>(), element);
        }

        private void Publish(Entry entry)
        {
            if (!entry.Requested || entry.Published || entry.Result == null)
                return;
            entry.Published = true;
            core.NewEvent((entry.Skip ? "skip" : "diff") + entry.Element.rand);
        }

        public bool RequestData(Element element)
        {
            bool ready;
            lock (gate)
            {
                foreach (Entry item in entries)
                    item.Requested = false;
                Entry entry = entries.FirstOrDefault(item => item.Element == element);
                if (entry == null)
                {
                    entry = new Entry(element);
                    entries.Insert(0, entry);
                }
                entry.Requested = true;
                entry.Published = false;
                Publish(entry);
                ready = entry.Result != null;
            }
            RunThread();
            return ready;
        }

        public DiffDataResult GetRevDiff(Element element)
        {
            lock (gate)
            {
                DiffDataResult result = entries.FirstOrDefault(item => item.Element == element)?.Result;
                if (result == null)
                    return null;
                var editable = result.pieces.Select(piece => new DiffPiece { starting = piece.starting, text = piece.text }).ToList();
                return new DiffDataResult(result.data, editable, element);
            }
        }

        public void Skip(Element element)
        {
            lock (gate)
                entries.RemoveAll(entry => entry.Element == element);
            RunThread();
        }

        public void ClearList()
        {
            lock (gate)
            {
                generation++;
                entries.Clear();
                shouldRun = false;
            }
        }

        public void Stop()
        {
            lock (gate)
            {
                generation++;
                shouldRun = false;
            }
        }

        public void FullReset()
        {
            lock (gate)
            {
                generation++;
                foreach (Entry entry in entries)
                {
                    entry.Result = null;
                    entry.Published = false;
                }
            }
            RunThread();
        }

        public void SwitchToDiffs() => SelectView(false);
        public void SwitchToView() => SelectView(true);

        private void SelectView(bool showPreview)
        {
            lock (gate)
            {
                if (preview == showPreview)
                    return;
                preview = showPreview;
            }
            FullReset();
        }
    }
}
