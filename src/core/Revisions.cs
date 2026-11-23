using System;
using System.Collections.Generic;
using System.Text;

namespace sweepnet
{
    public class RevisionNode
    {
        public int type = 0;//0-tls,1-revision
        public List<RevisionNode> children = new List<RevisionNode>();
        public RevisionNode last = null;
        public WikiRevision revision = null;

        public bool skip = false;
        public bool hidden = true;
        public int count = 0;

        public String user = "";

        public RevisionNode diffto = null; // 2
        public bool diff = false; // 1

        public double rand = -1;


        public RevisionNode next = null, prev = null;
        public bool rootflag = false;
        public RevisionNode parent = null;
    }

    public class TRevisionSet
    {
        public RevisionNode root = new RevisionNode();

        public TRevisionSet(SweepNetPage pg)
        {
            List<RevisionNode> l = new List<RevisionNode>();
            foreach (WikiRevision rev in pg.list)
            {
                RevisionNode curr = new RevisionNode();
                curr.count = 1;
                curr.type = 1;
                curr.hidden = false;
                curr.revision = rev;
                curr.rand = Tools.FullRandom();
                curr.user = rev.user;
                l.Add(curr);
            }
            RevisionGroup(l);
        }

        private void RevisionGroup(List<RevisionNode> list)
        {
            root.children.Clear();
            root.count = 0;
            root.type = 1;
            root.rootflag = true;
            String tmp = "";
            RevisionNode curr = new RevisionNode();
            curr.type = 0;
            curr.count = 0;

            RevisionNode prev_a = null; // group
            RevisionNode prev_b = null; // other
            RevisionNode prev_prev_a = null;

            foreach (RevisionNode t in list)
            {
                if (curr.count == 0 || !t.user.Equals(tmp) || (curr.last != null && t.revision.flagged != curr.last.revision.flagged))
                {
                    if (curr.count > 0) { curr.parent = root; root.children.Add(curr); root.count++; }
                    curr = new RevisionNode();
                    curr.type = 0;
                    curr.rand = Tools.FullRandom();
                    curr.count = 0;
                    curr.prev = prev_a;
                    if (prev_a != null) { prev_a.next = curr; }
                    prev_b = null;
                    prev_prev_a = prev_a;
                    prev_a = curr;
                }
                if (prev_b != null) { prev_b.next = t; }
                t.prev = prev_b == null ? prev_prev_a : prev_b;
                prev_b = t;
                t.parent = curr;
                curr.children.Add(t);
                tmp = t.user;
                curr.user = tmp;
                curr.count++;
                curr.revision = t.revision; //последняя ревизия = группа
                curr.last = t;
            }
            if (curr.count > 0) { curr.parent = root; root.children.Add(curr); root.count++; }
        }

        public void AddRevision(WikiRevision rev)
        {
            RevisionNode curr = null;
            if (root.children.Count == 0)
            {
                List<RevisionNode> l = new List<RevisionNode>();
                RevisionNode t = new RevisionNode();
                t.type = 0;
                t.count = 1;
                t.rand = Tools.FullRandom();
                t.revision = rev;
                l.Add(t);
                RevisionGroup(l);
            }
            else
            {
                curr = root.children[root.children.Count - 1];
                if (!curr.user.Equals(rev.user))
                {
                    curr = new RevisionNode();
                    curr.type = 0;
                }
                RevisionNode t = new RevisionNode();
                t.type = 1;
                t.revision = rev;
                t.rand = Tools.FullRandom();
                curr.children.Add(t);
                curr.count++;
            }

        }

        public RevisionNode Get(long revid, RevisionNode z = null)
        {
            if (z == null) { z = root; }
            RevisionNode r;
            foreach (RevisionNode tmp in z.children)
            {
                if (tmp.type == 0) { r = Get(revid, tmp); if (r != null) { return r; } }
                else { if (tmp.revision.revid == revid) { return tmp; } }
            }
            return null;
        }

        public RevisionNode this[int key]
        {
            get
            {
                return root.children[key];
            }
            set
            {
                root.children[key] = value;
            }
        }
    }
}
