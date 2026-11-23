using System;
using System.Threading.Tasks;
using System.Web;

namespace sweepnet
{
    public sealed class RevCache
    {
        private readonly CoreOperations core;
        private readonly object gate = new();
        private string readyRequest;
        private string result;
        private int generation;

        public RevCache(CoreOperations core)
        {
            this.core = core;
        }

        internal string Request(RevisionNode earlier, RevisionNode later, Element element, bool preview)
        {
            WikiRevision first = earlier.revision;
            WikiRevision second = later?.revision;
            int version;
            lock (gate)
            {
                version = ++generation;
                readyRequest = result = null;
            }
            string request = "revision-view:" + version;

            _ = Task.Run(() =>
            {
                string html = preview ? DiffBase.__GetView(core, first, element, true)
                    : DiffBase.__GetDiff(core, first, second, element, true)?.data;
                lock (gate)
                {
                    if (version != generation)
                        return;
                    result = string.IsNullOrEmpty(html)
                        ? "<html><body><p>" + HttpUtility.HtmlEncode("Error while loading!".T()) + "</p></body></html>"
                        : html;
                    readyRequest = request;
                    core.NewEvent(request);
                }
            });
            return request;
        }

        internal string GetRevDiff(string request)
        {
            lock (gate)
                return request == readyRequest ? result : null;
        }

        public void ClearList()
        {
            lock (gate)
            {
                generation++;
                readyRequest = result = null;
            }
        }

        public void Stop() => ClearList();
    }
}
