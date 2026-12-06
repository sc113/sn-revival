using System;
using System.Collections.Generic;
using System.Text;
using System.Net;
using System.IO;
using System.Linq;
using System.Web;
using System.Xml.Linq;
using System.Collections;
using System.Xml;

namespace sweepnet
{
       public class WikiRevision
        {
            public long revid;
            internal long? ParentId;
            public String user = "";
            public bool flagged = false;
            public bool minor = false;
            public String comm = "";
            public string[] Tags = [];
            public String text = "";
            public String timestamp;
            public int size = 0;
            public int diffsize = 0; // to previous
            public double rand = -1;

            public WikiRevision()
            {

            }
        }

       class RevLoadOptions
       {
           public bool updated = false;
           public long start;
           public bool withstart = true;
           public bool loadtext = false;
       }

        public class SweepNetPage
        {
            public List<WikiRevision> list;

            public WikiRevision stable=null, curr=null;
            internal WikiRevision ComparisonBase => stable ?? (list.Count > 1 ? list[0] : null);

            private readonly MediaWikiSite mysite;
            internal MediaWikiSite Site => mysite;
            public String title { get; set; }

            public long maxid = 0;
            public bool is_flagged = false;
            public bool last_flagged = false;
            public long flagged_rev = -1;
            public String ns = "";
            public int flagged_size=-1, last_size=-1;
            public int unflagged_count = 0;

            private RevLoadOptions prev_opt=new RevLoadOptions();

            public SweepNetPage(MediaWikiSite s, String pagename)
            {
                title = pagename.Replace(' ', '_');
                mysite = s;
                list = new List<WikiRevision>();
            }
            public void ReloadRevision()
            {
                if (prev_opt.updated)
                {
                    LoadRevision(prev_opt.start, prev_opt.withstart, prev_opt.loadtext);
                }
            }

            public bool LoadRevision(long start, bool withstart = true, bool loadtext = false)
            {
                prev_opt.updated = true; prev_opt.start = start; prev_opt.withstart= withstart; prev_opt.loadtext = loadtext;

                var revisions = new List<WikiRevision>();
                long reviewedRevision = -1;
                string pageNamespace = "";
                string actualTitle = title;
                string continuation = "";
                string query = "action=query&prop=revisions|flagged&rvdir=older&rvlimit=" +
                    (loadtext ? "50&rvslots=main" : "500") +
                    "&rvprop=ids|timestamp|user|comment|flags|size|tags" + (loadtext ? "|content" : "") +
                    "&titles=" + MediaWikiSite.Encode(title);

                do
                {
                    XElement response = mysite.Query(query + continuation);
                    XElement page = response.Element("query")?.Element("pages")?.Element("page");
                    if (page == null || page.Attribute("missing") != null || page.Attribute("invalid") != null)
                        return false;

                    pageNamespace = (string)page.Attribute("ns");
                    actualTitle = (string)page.Attribute("title") ?? actualTitle;
                    reviewedRevision = (long?)page.Element("flagged")?.Attribute("stable_revid") ?? reviewedRevision;
                    XElement history = page.Element("revisions");
                    if (history != null)
                    {
                        foreach (XElement rev in history.Elements("rev"))
                        {
                            var revision = new WikiRevision
                            {
                                revid = (long)rev.Attribute("revid"),
                                ParentId = (long?)rev.Attribute("parentid"),
                                user = (string)rev.Attribute("user") ?? "",
                                comm = (string)rev.Attribute("comment") ?? "",
                                Tags = rev.Element("tags")?.Elements().Select(tag => tag.Value).ToArray() ?? [],
                                timestamp = (string)rev.Attribute("timestamp"),
                                minor = rev.Attribute("minor") != null,
                                size = (int?)rev.Attribute("size") ?? 0,
                                rand = Tools.FullRandom(),
                                text = (string)rev.Element("slots")?.Element("slot") ?? ""
                            };
                            if (revision.revid != start || withstart)
                                revisions.Add(revision);
                            if (revision.revid == reviewedRevision || (reviewedRevision < 1 && revision.revid == start))
                                break;
                        }
                    }

                    string next = MediaWikiSite.ContinueWith(response);
                    if (next == continuation || revisions.Exists(revision => revision.revid == reviewedRevision) ||
                        (revisions.Count > 0 && reviewedRevision < 1 && start > 0 && revisions[revisions.Count - 1].revid <= start))
                        break;
                    continuation = next;
                } while (continuation != null);

                if (revisions.Count == 0)
                    return false;

                revisions.Reverse();
                title = actualTitle;
                flagged_rev = reviewedRevision;
                is_flagged = reviewedRevision > 0;
                ns = pageNamespace;
                stable = revisions.Find(revision => revision.revid == reviewedRevision);
                curr = revisions[revisions.Count - 1];
                maxid = curr.revid;
                last_flagged = curr == stable;
                last_size = curr.size;
                flagged_size = stable?.size ?? -1;
                unflagged_count = stable == null ? revisions.Count : revisions.Count - revisions.IndexOf(stable) - 1;
                for (int i = 0; i < revisions.Count; i++)
                {
                    revisions[i].flagged = i < revisions.Count - unflagged_count;
                    if (i > 0)
                        revisions[i].diffsize = revisions[i].size - revisions[i - 1].size;
                }
                list = revisions;
                return true;
            }

            public List<String> GetContributors(long start_id)
            {
                List<String> cl = new List<string>();
                for (int a = 0; a < list.Count; a++)
                {
                    if (list[a].revid < start_id) { continue; }
                    if (!cl.Contains(list[a].user)) { cl.Add(list[a].user); }
                }
                return cl;
            }

            public Hashtable GetHashtableofcontributors(long start_id, long end_id=-1)
            {
                Hashtable h = new Hashtable();
                for (int a = 0; a < list.Count; a++)
                {
                    if (list[a].revid < start_id) { continue; }
                    if (end_id != -1 && list[a].revid > end_id) { break; }
                    if (h.Contains(list[a].user))
                    {
                        h[list[a].user] = (Convert.ToInt32(h[list[a].user]) + 1) + "";
                    }
                    else { h[list[a].user] = "1"; }
                }
                return h;
            }

            public int GeCountOfEdits(long start_id, long end_id = -1)
            {
                int res = 0;
                for (int a = 0; a < list.Count; a++)
                {
                    if (list[a].revid < start_id) { continue; }
                    if (list[a].revid > end_id) { break; }
                    res++;
                }
                return res;
            }

            public WikiRevision GetLastRevision()
            {
                return list[list.Count - 1];
            }

            public void SetReviewed(long revid)
            {
                for (int a = 0; a < list.Count; a++)
                {
                    if (list[a].revid == revid)
                    {
                        if (stable != null && stable.revid < revid)
                        {
                            stable = list[a];
                            flagged_rev = revid;
                        }

                        is_flagged = true;
                        list[a].flagged = true;
                        
                        if (a == list.Count - 1) { last_flagged = true; }
                        
                        break;
                    }
                }
            }

            public void UpdateRwStatus()
            {
                stable = null;
                for (int a = 0; a < list.Count; a++)
                {
                    if (list[a].flagged)
                    {
                        if (stable == null) { stable = list[a]; }
                        else if (stable.revid < list[a].revid) { stable = list[a]; }
                    }
                }
                if (stable != null) { flagged_rev = stable.revid; is_flagged = true; }
                else { is_flagged = false; last_flagged = false; }

                if (stable != null)
                {
                    for (int a = 0; a < list.Count; a++)
                    {
                        if (list[a].revid <= stable.revid) { list[a].flagged = true; }
                        else { list[a].flagged = false; }
                    }
                }
            }

            public void AddRevision(WikiRevision rev)
            {
                list.Add(rev);
                curr = rev;
                last_flagged = rev.flagged;
                if (!is_flagged && rev.flagged) { is_flagged = true; }
            }

            public bool CheckAuthors()
            {
                if (list.Count == 0) return true;
                long startid = -1;
                if (stable != null) { startid = stable.revid + 1; }
                for (int a = 0; a < list.Count; a++)
                {
                    if (list[a].revid < startid) { continue; }
                    if (!Tools.IsValidIPAddress(list[a].user)) return true;
                }
                return false;
            }

        }
}
