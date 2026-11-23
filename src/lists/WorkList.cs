using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Drawing.Design;
using System.Drawing.Text;
using System.Threading;


using System.Collections;

namespace sweepnet
{
        public class MyListBox : ListBox
        {
            public Hashtable ht = new Hashtable();
            public List<TMyListBoxItem> items2_list = new List<TMyListBoxItem>();

            private readonly ToolTip tooltip = new() { InitialDelay = 240, ReshowDelay = 120, AutoPopDelay = 8000 };
            private Font selectedFont;
            private Font glyphFont;
            private string hovered;

            public MyListBox()
            {
                DrawMode = DrawMode.OwnerDrawFixed;
                IntegralHeight = false;
            }

            public void AddAssigned(String key, TMyListBoxItem value)
            {
                ht[key] = value;
                this.Items.Add(key);
                this.items2_list.Add(value);
            }

            public void Clear()
            {
                this.Items.Clear();
                ht.Clear();
                items2_list.Clear();
            }

            private static (string Glyph, string Description, Color Accent) Status(TMyListBoxItem item) => item.state1 switch
            {
                0 => ("✓", "Reviewed in this feed", Color.FromArgb(20, 112, 71)),
                1 => ("×", "Changes reverted", DesktopTheme.Error),
                2 when !item.was_ever_reviewed => ("!", "No reviewed revision", Color.FromArgb(154, 80, 14)),
                2 => ("◷", "Waiting for review", DesktopTheme.Accent),
                _ when item.selected => ("▶", "Open in the viewer", DesktopTheme.Accent),
                _ => ("↷", "Previously opened in this feed", DesktopTheme.Muted)
            };

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int index = IndexFromPoint(e.Location);
                string message = null;
                if (index >= 0 && GetItemRectangle(index).Contains(e.Location) && ht[Items[index]] is TMyListBoxItem item)
                {
                    message = item.name + Environment.NewLine + Status(item).Description.T();
                    if (item.state2 == 0)
                        message += Environment.NewLine + "Diff not loaded yet".T();
                }

                if (hovered != message)
                {
                    hovered = message;
                    tooltip.SetToolTip(this, message);
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                hovered = null;
                tooltip.SetToolTip(this, null);
            }

            protected override void OnFontChanged(EventArgs e)
            {
                selectedFont?.Dispose();
                glyphFont?.Dispose();
                selectedFont = glyphFont = null;
                base.OnFontChanged(e);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    tooltip.Dispose();
                    selectedFont?.Dispose();
                    glyphFont?.Dispose();
                }
                base.Dispose(disposing);
            }

            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count || ht[Items[e.Index]] is not TMyListBoxItem item)
                    return;

                bool selected = item.selected || e.State.HasFlag(DrawItemState.Selected);
                Color background = selected ? DesktopTheme.Hover : DesktopTheme.Surface;
                Color foreground = selected || item.state2 == 1 ? DesktopTheme.Text : DesktopTheme.Muted;
                if (SystemInformation.HighContrast)
                {
                    background = selected ? SystemColors.Highlight : SystemColors.Window;
                    foreground = selected ? SystemColors.HighlightText : SystemColors.WindowText;
                }

                using var fill = new SolidBrush(background);
                e.Graphics.FillRectangle(fill, e.Bounds);

                int padding = LogicalToDeviceUnits(9);
                int badgeSize = LogicalToDeviceUnits(19);
                var icon = new Rectangle(e.Bounds.X + padding, e.Bounds.Y + (e.Bounds.Height - badgeSize) / 2, badgeSize, badgeSize);
                var titleBounds = new Rectangle(icon.Right + padding, e.Bounds.Y,
                    Math.Max(0, e.Bounds.Right - icon.Right - padding * 2), e.Bounds.Height);
                var (glyph, _, color) = Status(item);
                if (SystemInformation.HighContrast)
                    color = foreground;
                else
                {
                    using var tint = new SolidBrush(Color.FromArgb(26, color));
                    e.Graphics.FillEllipse(tint, icon);
                    if (selected)
                    {
                        using var rail = new SolidBrush(DesktopTheme.Accent);
                        e.Graphics.FillRectangle(rail, e.Bounds.X, e.Bounds.Y, LogicalToDeviceUnits(3), e.Bounds.Height);
                    }
                }
                glyphFont ??= new Font("Segoe UI Symbol", 11, FontStyle.Bold);
                selectedFont ??= new Font(Font, FontStyle.Bold);
                TextRenderer.DrawText(e.Graphics, glyph, glyphFont, icon, color,
                    TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(e.Graphics, item.name, selected ? selectedFont : Font, titleBounds, foreground,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                e.DrawFocusRectangle();
            }
        }

        public class TMyListBoxItem
        {
            public String name;
            public int state1;//0-reviewed,1-rejected,2-new,3-nothing
            public int state2;//0-new,1-loaded
            public bool was_ever_reviewed = true;

            public int pos = -1;
            public double rand = -1;
            public String rand_s = "";

            public bool selected = false;
        }

    public class WorkList
    {
        public MyListBox control;
        public String tmp_hash = "";

        public WorkList(MyListBox _w)
        {
            control = _w;
        }

        public string GetHash(CoreOperations aw)
        {
            String tt="";
            foreach (Element e in aw.list.list)
            {
                //if (e.skip_me) { continue; }
                tt += (1 + e.curr_id + e.rand + e.stable_id + e.size) + (e.loaded ? "y" : "n") + (e.showed ? "y" : "n") + (e.rejected ? "y" : "n") + (e.reviewed ? "y" : "n");
            }
            tt = Tools.GetMD5(tt) + "|";
            foreach (Element e in aw.skipped)
            {
                //if (e.skip_me) { continue; }
                tt += (1 + e.curr_id + e.rand + e.stable_id + e.size) + (e.loaded ? "y" : "n") + (e.showed ? "y" : "n") + (e.rejected ? "y" : "n") + (e.reviewed ? "y" : "n");
            }
            tt = Tools.GetMD5(tt);
            return tt;
        }

        public void UpdateItems(CoreOperations aw, bool check_hash = true)
        {
            lock (control)
            {
                lock (aw.list.list)
                {
                    String hash = "";
                    lock (aw.skipped)
                    {
                        bool updating = false;
                        try
                        {
                            //Point p_old = control.AutoScrollOffset;
                            if (control.Visible == false) { return; } // нет смысла
                            if (aw.skipped.Count == 0 && aw.list.Count == 0)
                            {
                                control.Clear();
                                return;
                            }

                            // Сначала проверим, можно ли обойтись без полного обновления

                            int wc = aw.list.Count;
                            int s1, s2;

                            if (control.items2_list.Count > 0 && check_hash)
                            {
                                hash = GetHash(aw);
                                if (tmp_hash.Equals(hash)) { return; }
                            }

                            Element tmp;
                            double sel_rand = -1;
                            //if (control.TopIndex > 0) { MessageBox.Show(control.TopIndex + ""); }
                            int top_index = control.TopIndex;
                            String top_rand_s = "";
                            double top_rand = -1;
                            try
                            {
                                top_rand_s = control.Items[top_index].ToString();
                                foreach (TMyListBoxItem i in control.items2_list)
                                {
                                    if (i.rand_s.Equals(top_rand_s)) { top_rand = i.rand; break; }
                                }
                            }
                            catch { }

                            int new_index = top_index;

                            foreach (TMyListBoxItem e in control.items2_list)
                            {
                                if (e.selected) { sel_rand = e.rand; break; }
                            }

                            int old_sel_id = control.SelectedIndex;

                            control.BeginUpdate();
                            updating = true;
                            control.Clear();


                            for (int a = aw.list.list.Count - 1; a >= 0; a--)
                            {
                                tmp = aw.list.list[a];
                                if (tmp.skip_me || tmp.delete_me) { continue; }
                                //s1 = -1; s2 = -1;
                                if (tmp.loaded) { s2 = 1; }
                                else { s2 = 0; }
                                if (tmp.reviewed) { s1 = 0; }
                                else if (tmp.rejected) { s1 = 1; }
                                else if (!tmp.showed) { s1 = 2; }
                                else { s1 = 3; }
                                TMyListBoxItem n = new TMyListBoxItem();
                                n.state1 = s1; n.state2 = s2; n.name = tmp.title; n.pos = a; n.rand = tmp.rand; n.was_ever_reviewed = (tmp.stable_id != -1); n.rand_s = tmp.rand + "";
                                control.AddAssigned(n.rand_s, n);

                                if (top_rand == n.rand) { new_index = control.Items.Count - 1; }
                                if (tmp.rand == sel_rand)
                                {
                                    n.selected = true;
                                }
                            }

                            for (int a = aw.skipped.Count - 1; a >= 0; a--)
                            {
                                if (a < 0) { break; }
                                tmp = aw.skipped.items[a];
                                if (tmp.skip_me || tmp.delete_me) { continue; }
                                //s1 = -1; s2 = -1;
                                if (tmp.reviewed) { s1 = 0; }
                                else if (tmp.rejected) { s1 = 1; }
                                else if (!tmp.showed) { s1 = 2; }
                                else { s1 = 3; }
                                if (tmp.loaded) { s2 = 1; }
                                else { s2 = 0; }
                                TMyListBoxItem n = new TMyListBoxItem();
                                n.state1 = s1; n.state2 = s2; n.name = tmp.title; n.pos = a; n.rand = tmp.rand; n.was_ever_reviewed = (tmp.stable_id != -1); n.rand_s = tmp.rand + "";
                                control.AddAssigned(n.rand_s, n);

                                if (top_rand == n.rand) { new_index = control.Items.Count - 1; }
                                if (tmp.rand == sel_rand)
                                {
                                    n.selected = true;
                                }
                            }


                            if (control.Items.Count > 0)
                                control.TopIndex = Math.Clamp(new_index, 0, control.Items.Count - 1);
                            tmp_hash = hash;
                            //control.AutoScrollOffset = new Point(p_old.X, p_old.Y);
                            //if (p_old.Y > 0) { MessageBox.Show(p_old.Y+""); }

                        }
                        catch (InvalidOperationException) { }
                        catch (Exception e)
                        {
                            Logging.AddLog(e.Message);
                        }
                        finally
                        {
                            if (updating) control.EndUpdate();
                        }
                    }
                }
            }
        }

        public void MakeCenter(int pos)
        {
            int onpage = control.Height / control.ItemHeight;
            if (pos < 0.5 * onpage) { control.TopIndex=0; return; }
            int total = control.items2_list.Count * control.ItemHeight;
            if (pos > (total - onpage)) { control.TopIndex = total - onpage; return; }
            control.TopIndex = pos - onpage/2;
        }

        public void ScrollTo(Element el)
        {
            try
            {
                foreach (TMyListBoxItem e in control.items2_list)
                {
                    e.selected = false;
                    if (e.rand == el.rand)
                    {
                        int pos = -1;
                        for (int a = 0; a < control.Items.Count; a++)
                        {
                            if (control.Items[a].Equals(e.rand + "")&&pos==-1)
                            {
                                pos = a; //break;
                            }
                        }
                        if (pos == -1) { return; }
                        e.selected = true;
                        control.SetSelected(pos, true);
                        MakeCenter(pos);
                        //e.selected = true;
                        control.Update();

                    }
                }
            }
            catch (Exception e)
            {
                MessageBox.Show("Исключение в движке списка2: " + e.Message);
            }
        }

        public void Select(Element el)
        {
            foreach (TMyListBoxItem e in control.items2_list)
            {
                e.selected = false;
                if (e.rand == el.rand) { 
                    e.selected = true; 
                }
            }
            control.Update();
        }

        public void Clear()
        {
            control.Clear();
        }

        public double? SelectedRevisionId
        {
            get
            {
                object key = control.SelectedItem;
                return key != null && control.ht[key] is TMyListBoxItem item ? item.rand : null;
            }
        }

        public void RefreshSelection(Element current)
        {
            control.ClearSelected();
            foreach (TMyListBoxItem item in control.items2_list)
                item.selected = item.rand == current?.rand;
            control.Invalidate();
        }
    }
}
