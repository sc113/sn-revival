using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace sweepnet
{
    public sealed class FeedListBox : ThemedListBox
    {
        private readonly ToolTip tooltip = new() { ShowAlways = true };
        private readonly Timer hoverTimer = new() { Interval = 350 };
        private readonly BufferedGraphicsContext rowBuffer = new();
        private Font selectedFont;
        private Font glyphFont;
        private Font dateFont;
        private Font countFont;
        private bool showCounts = true;
        private Point? pointer;
        private int hoveredIndex = -1;
        private FeedRow hoveredRow;

        private FeedRow[] rows = [];
        private Element pressedArticle;
        private bool showPendingAges = true;
        private bool showEditAges = true;
        private bool showEditSizes;

        internal event Action<Element> RowClicked;
        internal IReadOnlyList<FeedRow> Rows => rows;
        internal bool IsRowPressed => pressedArticle != null;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Element DisplayedArticle { get; set; }
        public FeedListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            IntegralHeight = false;
            hoverTimer.Tick += (_, _) => ShowHoverHint();
            UpdateRowHeight();
        }

        internal void UpdateRowHeight() => ItemHeight = Math.Max(Font.Height + 6, LogicalToDeviceUnits(25));

        internal override void RefreshNativeTheme()
        {
            base.RefreshNativeTheme();
            RefreshHover();
        }

        internal void ShowEditDetails(bool ages, bool sizes, bool pending, bool counts)
        {
            showCounts = counts;
            showPendingAges = pending;
            showEditAges = ages;
            showEditSizes = sizes;
            Invalidate();
        }

        internal void SetRows(FeedRow[] next)
        {
            rows = next;
            Items.Clear();
            Items.AddRange(next);
        }

        internal void RedrawVisibleRows(HashSet<int> changed)
        {
            if (!IsHandleCreated || rows.Length == 0 || changed.Count == 0)
                return;
            int first = TopIndex;
            int last = Math.Min(rows.Length - 1, first + ClientSize.Height / ItemHeight);
            for (int index = first; index <= last; index++)
                if (changed.Contains(index))
                    InvalidateRow(index);
        }

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct NativeRect(Rectangle bounds)
        {
            public readonly int Left = bounds.Left;
            public readonly int Top = bounds.Top;
            public readonly int Right = bounds.Right;
            public readonly int Bottom = bounds.Bottom;
        }

        [DllImport("user32.dll")]
        private static extern int InvalidateRect(nint window, in NativeRect bounds, int erase);

        private void InvalidateRow(int index)
        {
            if (IsHandleCreated && index >= 0 && index < rows.Length)
                InvalidateRect(Handle, new NativeRect(GetItemRectangle(index)), erase: 0);
        }

        private int RowIndexAt(Point point)
        {
            int index = IndexFromPoint(point);
            return index >= 0 && index < rows.Length && GetItemRectangle(index).Contains(point) ? index : -1;
        }

        private Element ArticleAt(Point point)
        {
            int index = RowIndexAt(point);
            return index >= 0 ? rows[index].Article : null;
        }

        private void BeginRowPress(Point point) => pressedArticle = ArticleAt(point);

        protected override void WndProc(ref Message m)
        {
            const int leftButtonDown = 0x0201;
            const int leftButtonDoubleClick = 0x0203;
            const int cancelMode = 0x001f;
            if (m.Msg is leftButtonDown or leftButtonDoubleClick)
            {
                // ListBox may notify selection during its native mouse-down handler.
                long position = m.LParam.ToInt64();
                BeginRowPress(new Point(unchecked((short)position), unchecked((short)(position >> 16))));
            }
            else if (m.Msg == cancelMode)
                pressedArticle = null;
            base.WndProc(ref m);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && pressedArticle is { } pressed)
            {
                bool clicked = pressed == ArticleAt(e.Location);
                // Let the native list finish handling the click before changing its rows.
                BeginInvoke(() =>
                {
                    if (pressedArticle != pressed)
                        return;
                    pressedArticle = null;
                    if (clicked)
                        RowClicked?.Invoke(pressed);
                });
            }
            base.OnMouseUp(e);
        }

        private static (string Glyph, string Description, Color Accent) Status(FeedState state, bool selected) => state switch
        {
            { Reviewed: true } => ("✓", "Reviewed in this feed", DesktopTheme.Success),
            { Reverted: true } => ("×", "Changes reverted", DesktopTheme.Error),
            { Visited: false, HasReviewedVersion: false } => ("!", "No reviewed revision", DesktopTheme.Warning),
            { Visited: false } => ("◷", "Waiting for review", DesktopTheme.Accent),
            _ when selected => ("▶", "Open in the viewer", DesktopTheme.Accent),
            _ => ("↷", "Previously opened in this feed", DesktopTheme.Muted)
        };

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointer = e.Location;
            RefreshHover();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            RefreshHover();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            pointer = null;
            RefreshHover();
        }

        internal void RefreshHover()
        {
            int index = pointer is { } point ? RowIndexAt(point) : -1;
            FeedRow row = index >= 0 ? rows[index] : null;
            if (hoveredIndex == index && hoveredRow == row)
                return;

            int previous = hoveredIndex;
            hoveredIndex = index;
            hoveredRow = row;
            InvalidateRow(previous);
            hoverTimer.Stop();
            tooltip.Hide(this);
            if (index >= 0)
            {
                InvalidateRow(index);
                hoverTimer.Start();
            }
        }

        private void ShowHoverHint()
        {
            hoverTimer.Stop();
            if (pointer is not { } point || hoveredRow == null || IsRowPressed || !Visible || !Enabled)
                return;
            tooltip.Show(HoverHint(), this, new Point(point.X + 12, point.Y + 18), 6000);
        }

        internal string HoverHint()
        {
            if (hoveredRow is not { } item)
                return "";
            string hint = item.Article.title + Environment.NewLine + Status(item.State, item.Article == DisplayedArticle).Description.T();
            if (item.State.PendingCount is > 0)
                hint += Environment.NewLine + "Pending revisions".T() + " · " + item.State.PendingCount;
            if (item.FirstPending is { } pending)
                hint += Environment.NewLine + string.Format("Pending since: {0}".T(), pending.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss zzz"));
            if (item.LastEdit is { } lastEdit)
                hint += Environment.NewLine + string.Format("Last edit: {0}".T(), lastEdit.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss zzz"));
            if (item.State.SizeChange != null)
                hint += Environment.NewLine + "Latest edit size change".T() + " " + item.SizeLabel;
            if (!item.State.Loaded)
                hint += Environment.NewLine + "Diff not loaded yet".T();
            return hint;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            selectedFont?.Dispose();
            glyphFont?.Dispose();
            dateFont?.Dispose();
            countFont?.Dispose();
            selectedFont = glyphFont = dateFont = countFont = null;
            base.OnFontChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tooltip.Dispose();
                hoverTimer.Dispose();
                rowBuffer.Dispose();
                selectedFont?.Dispose();
                glyphFont?.Dispose();
                dateFont?.Dispose();
                countFont?.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= rows.Length || e.Bounds.Width <= 0 || e.Bounds.Height <= 0)
                return;

            // Compose the whole row before updating the native list, so no empty row flashes on hover.
            Size capacity = rowBuffer.MaximumBuffer;
            if (e.Bounds.Width > capacity.Width || e.Bounds.Height > capacity.Height)
                rowBuffer.MaximumBuffer = new Size(Math.Max(capacity.Width, e.Bounds.Width), Math.Max(capacity.Height, e.Bounds.Height));
            using var frame = rowBuffer.Allocate(e.Graphics, e.Bounds);
            Graphics graphics = frame.Graphics;
            graphics.ResetTransform();
            var bounds = new Rectangle(Point.Empty, e.Bounds.Size);
            FeedRow item = rows[e.Index];
            bool selected = item.Article == DisplayedArticle;
            bool hovered = e.Index == hoveredIndex && item == hoveredRow;
            bool contrast = SystemInformation.HighContrast;
            Color background = DesktopTheme.Surface;
            Color foreground = selected || item.State.Loaded ? DesktopTheme.Text : DesktopTheme.Muted;
            if (contrast)
            {
                background = selected || hovered ? SystemColors.Highlight : SystemColors.Window;
                foreground = selected || hovered ? SystemColors.HighlightText : SystemColors.WindowText;
            }

            graphics.Clear(background);
            if (!contrast && (selected || hovered))
                PaintRowHighlight(graphics, bounds, selected, Focused && ShowFocusCues && (e.State & DrawItemState.Focus) != 0);

            int padding = LogicalToDeviceUnits(9);
            int badgeSize = LogicalToDeviceUnits(19);
            var icon = new Rectangle(padding, (bounds.Height - badgeSize) / 2, badgeSize, badgeSize);
            var titleBounds = new Rectangle(icon.Right + padding, 0,
                Math.Max(0, bounds.Right - icon.Right - padding * 2), bounds.Height);
            var (glyph, _, color) = Status(item.State, selected);
            if (contrast)
                color = foreground;
            else
            {
                using var tint = new SolidBrush(Color.FromArgb(selected ? 40 : 26, color));
                graphics.FillEllipse(tint, icon);
            }
            selectedFont ??= new Font(Font, FontStyle.Bold);
            if (glyph is "▶" or "↷")
                DesktopTheme.DrawFeedIcon(graphics, icon, glyph == "▶" ? FeedIcon.Play : FeedIcon.Visited, color);
            else
            {
                glyphFont ??= new Font("Segoe UI Symbol", 11, FontStyle.Bold);
                TextRenderer.DrawText(graphics, glyph, glyphFont, icon, color,
                    TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            Font titleFont = selected ? selectedFont : Font;
            const TextFormatFlags textFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            dateFont ??= new Font(Font.FontFamily, Font.SizeInPoints * .72f);
            int gap = LogicalToDeviceUnits(3);
            int WidthOf(string text) => text.Length == 0 ? 0 :
                TextRenderer.MeasureText(graphics, text, dateFont, Size.Empty, TextFormatFlags.NoPadding).Width + 3 * gap;
            countFont ??= new Font(Font.FontFamily, Font.SizeInPoints * .85f, FontStyle.Bold);
            int countWidth = !showCounts || item.CountLabel.Length == 0 ? 0 :
                Math.Max(LogicalToDeviceUnits(24), TextRenderer.MeasureText(graphics, item.CountLabel, countFont,
                    Size.Empty, TextFormatFlags.NoPadding).Width + 5 * gap);
            int pendingWidth = showPendingAges ? WidthOf(item.PendingAge) : 0;
            int ageWidth = showEditAges ? WidthOf(item.Age) : 0;
            int sizeWidth = showEditSizes ? WidthOf(item.SizeLabel) : 0;
            int available = titleBounds.Width - LogicalToDeviceUnits(32);
            if (countWidth + pendingWidth + ageWidth + sizeWidth > available) sizeWidth = 0;
            if (countWidth + pendingWidth + ageWidth > available) ageWidth = 0;
            if (countWidth + pendingWidth > available) pendingWidth = 0;
            int width = countWidth + pendingWidth + ageWidth + sizeWidth;
            if (width > 0 && width <= available)
            {
                titleBounds.Width = Math.Min(titleBounds.Width - width, TextRenderer.MeasureText(graphics, item.Article.title, titleFont).Width);
                int x = titleBounds.Right;
                void Badge(string text, int space, Color ink, Color fill, Font font, bool outlined = false)
                {
                    if (space == 0) return;
                    int height = Math.Min(bounds.Height, font.Height + LogicalToDeviceUnits(outlined ? 4 : 2));
                    var box = new Rectangle(x + gap, (bounds.Height - height) / 2, space - gap, height);
                    if (!contrast)
                    {
                        using var brush = new SolidBrush(fill);
                        var state = graphics.Save();
                        graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        var radius = new Size(gap, gap);
                        graphics.FillRoundedRectangle(brush, box, radius);
                        if (outlined)
                        {
                            using var pen = new Pen(DesktopTheme.Mix(fill, ink, .45f));
                            graphics.DrawRoundedRectangle(pen, box, radius);
                        }
                        graphics.Restore(state);
                    }
                    TextRenderer.DrawText(graphics, text, font, box, contrast ? foreground : ink,
                        textFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                    x += space;
                }
                Color amber = DesktopTheme.IsDark ? Color.FromArgb(255, 208, 135) : Color.FromArgb(139, 76, 5);
                Color teal = DesktopTheme.IsDark ? Color.FromArgb(105, 226, 232) : Color.FromArgb(0, 93, 102);
                if (countWidth > 0)
                {
                    var (ink, fill) = PendingColors;
                    Badge(item.CountLabel, countWidth, ink, fill, countFont, outlined: true);
                }
                Badge(item.PendingAge, pendingWidth, amber, DesktopTheme.Mix(background, amber, .14f), dateFont);
                Badge(item.Age, ageWidth, teal, DesktopTheme.Mix(background, teal, .16f), dateFont);
                if (sizeWidth > 0)
                    DrawSize(graphics, item, new Rectangle(x + gap, 0, sizeWidth - gap, bounds.Height),
                        foreground, textFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            }
            TextRenderer.DrawText(graphics, item.Article.title, titleFont, titleBounds, foreground, textFlags);
            frame.Render();
            if (contrast)
                e.DrawFocusRectangle();
        }

        internal static (Color Ink, Color Fill) PendingColors => DesktopTheme.IsDark
            ? (Color.FromArgb(232, 215, 255), Color.FromArgb(53, 38, 80))
            : (Color.FromArgb(63, 20, 115), Color.FromArgb(227, 213, 248));

        private void PaintRowHighlight(Graphics graphics, Rectangle row, bool selected, bool keyboardFocus)
        {
            var bounds = Rectangle.Inflate(row, -LogicalToDeviceUnits(3), -1);
            if (bounds.Width < 8 || bounds.Height < 8)
                return;
            Color accent = DesktopTheme.Accent;
            Color top = DesktopTheme.Mix(DesktopTheme.Surface, accent, selected ? .24f : .10f);
            Color bottom = DesktopTheme.Mix(DesktopTheme.Surface, accent, selected ? .15f : .06f);
            Color border = DesktopTheme.Mix(DesktopTheme.Surface, accent, keyboardFocus ? .65f : selected ? .38f : .15f);
            var corner = LogicalToDeviceUnits(new Size(10, 10));
            GraphicsState state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var fill = new LinearGradientBrush(bounds, top, bottom, LinearGradientMode.Vertical);
            graphics.FillRoundedRectangle(fill, bounds, corner);
            using var line = new Pen(border);
            graphics.DrawRoundedRectangle(line, bounds, corner);
            graphics.Restore(state);
        }

        private void DrawSize(Graphics graphics, FeedRow item, Rectangle bounds, Color foreground, TextFormatFlags flags)
        {
            if (!SystemInformation.HighContrast)
            {
                var (text, background) = DesktopTheme.SizeColors(item.State.SizeChange ?? 0);
                int badgeHeight = Math.Min(bounds.Height, dateFont.Height + LogicalToDeviceUnits(2));
                var badge = new Rectangle(bounds.X, bounds.Y + (bounds.Height - badgeHeight) / 2,
                    bounds.Width, Math.Max(1, badgeHeight - 1));
                GraphicsState state = graphics.Save();
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var fill = new SolidBrush(background);
                var corner = LogicalToDeviceUnits(new Size(8, 8));
                graphics.FillRoundedRectangle(fill, badge, corner);
                graphics.Restore(state);
                foreground = text;
            }
            TextRenderer.DrawText(graphics, item.SizeLabel, dateFont, bounds, foreground, flags);
        }
    }

    internal readonly record struct FeedState(bool Reviewed, bool Reverted, bool Visited, bool Loaded,
        bool HasReviewedVersion, string Timestamp, int? SizeChange, string FirstTimestamp = null, int? PendingCount = null)
    {
        internal FeedState(Element article)
            : this(article.reviewed, article.rejected, article.showed, article.loaded, article.stable_id != -1,
                article.LatestEditTimestamp, article.LatestEditSizeChange, article.FirstPendingTimestamp, article.PendingCount)
        {
        }

        internal DateTimeOffset? LastEdit => DateTimeOffset.TryParse(Timestamp, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out DateTimeOffset date) ? date : null;
    }

    internal sealed class FeedRow
    {
        internal Element Article { get; }
        internal FeedState State { get; private set; }
        internal DateTimeOffset? LastEdit { get; private set; }
        internal DateTimeOffset? FirstPending { get; private set; }
        internal string PendingAge { get; private set; } = "";
        internal string CountLabel { get; private set; } = "";
        internal string Age { get; private set; } = "";
        internal string SizeLabel { get; private set; } = "";

        internal FeedRow(Element article, FeedState state, DateTimeOffset now)
        {
            Article = article;
            Update(state, now);
        }

        internal bool Update(FeedState state, DateTimeOffset now)
        {
            if (State.FirstTimestamp != state.FirstTimestamp)
                FirstPending = DateTimeOffset.TryParse(state.FirstTimestamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var first) ? first : null;
            if (State.PendingCount != state.PendingCount)
                CountLabel = state.PendingCount is > 0 ? state.PendingCount.Value.ToString() : "";
            if (State.Timestamp != state.Timestamp)
                LastEdit = state.LastEdit;
            if (State.SizeChange != state.SizeChange)
                SizeLabel = state.SizeChange is int size
                    ? "(" + string.Format("{0} B".T(), size.ToString("+#;-#;0")) + ")" : "";
            string age = LastEdit is { } edit ? FormatLastEdit(edit, now) : "";
            string pending = FirstPending is { } start ? FormatLastEdit(start, now) : "";
            bool changed = State != state || Age != age || PendingAge != pending;
            PendingAge = pending;
            State = state;
            Age = age;
            return changed;
        }

        internal static string FormatLastEdit(DateTimeOffset edit, DateTimeOffset now)
        {
            TimeSpan age = now - edit;
            if (age.TotalMinutes < 1)
                return "(" + "<1 min".T() + ")";
            if (age.TotalHours < 1)
                return "(" + string.Format("{0} min".T(), (int)age.TotalMinutes) + ")";
            if (age.TotalDays < 1)
                return "(" + string.Format("{0} h".T(), (int)age.TotalHours) + ")";
            return "(" + string.Format("{0} d".T(), (int)age.TotalDays) + ")";
        }
    }

    internal enum FeedSort { Stream, FirstNewest, FirstOldest, LatestNewest, LatestOldest, MostPending, FewestPending, Title }

    public class WorkList
    {
        private readonly FeedListBox control;
        internal FeedSort Sort { get; set; }
        private FeedSort appliedSort;
        private bool updating;
        private Element currentArticle;
        private bool firstVisitToCurrent;

        public WorkList(FeedListBox control) => this.control = control;

        internal Element SelectedArticle
        {
            get
            {
                int index = control.SelectedIndex;
                return !updating && !control.IsRowPressed && index >= 0 && index < control.Rows.Count
                    ? control.Rows[index].Article : null;
            }
        }

        public void UpdateItems(CoreOperations core, Element current, bool ensureVisible = false)
        {
            // The pointer must refer to the same row from button-down to button-up.
            if (control.IsRowPressed)
                return;

            var candidates = core.GetFeedArticles()
                .Where(article => !core.IsProjectFeed || article == current || (!article.reviewed && !article.rejected))
                .ToDictionary(article => article, article => new FeedState(article));

            bool sortChanged = Sort != appliedSort;
            var source = sortChanged && Sort == FeedSort.Stream ? candidates.Keys.ToArray() : null;
            var oldRows = control.Rows;
            int oldTop = control.TopIndex;
            int visibleRows = Math.Max(1, control.ClientSize.Height / control.ItemHeight);
            bool switched = current != null && current != currentArticle;
            bool revisiting = switched && oldRows.Any(row => row.Article == current && row.State.Visited);
            bool movePrevious = Sort == FeedSort.Stream && !core.IsProjectFeed && switched && firstVisitToCurrent && !revisiting;
            int clickedIndex = -1;
            var next = new List<FeedRow>(candidates.Count);
            var changed = new HashSet<int>();
            var now = DateTimeOffset.UtcNow;
            FeedRow previous = null;
            for (int i = 0; i < oldRows.Count; i++)
            {
                FeedRow row = oldRows[i];
                if (row.Article == current)
                    clickedIndex = i;
                if (!candidates.Remove(row.Article, out FeedState state))
                    continue;
                bool dirty = row.Update(state, now);
                if (movePrevious && row.Article == currentArticle)
                    previous = row;
                else
                {
                    if (dirty || (current != control.DisplayedArticle &&
                        (row.Article == current || row.Article == control.DisplayedArticle)))
                        changed.Add(next.Count);
                    next.Add(row);
                }
            }

            foreach (var (article, state) in candidates)
                next.Add(new FeedRow(article, state, now));
            if (previous != null)
                next.Add(previous);
            if (source != null)
            {
                var byArticle = next.ToDictionary(row => row.Article);
                next = source.Select(article => byArticle[article]).ToList();
            }
            if (Sort != FeedSort.Stream)
                next = Ordered(next, Sort).ToList();
            else if (core.ChronologicalProjectFeed && (sortChanged || candidates.Count > 0))
                next.Sort((left, right) => core.CompareProjectArticles(left.Article, right.Article));

            bool orderChanged = next.Count != oldRows.Count;
            for (int i = 0; i < next.Count; i++)
                if (i >= oldRows.Count || next[i] != oldRows[i])
                {
                    changed.Add(i);
                    orderChanged = true;
                }

            // Preserve the first surviving visible row when entries before it disappear.
            FeedRow anchor = oldRows.Skip(oldTop).FirstOrDefault(row => row != previous && next.Contains(row));
            int top = sortChanged ? 0 : anchor != null ? next.IndexOf(anchor) : oldTop;
            appliedSort = Sort;
            int selected = next.FindIndex(row => row.Article == current);
            if (selected >= 0)
            {
                if (ensureVisible)
                    top = Math.Clamp(top, Math.Max(0, selected - visibleRows + 1), selected);
                else if (previous != null && clickedIndex >= oldTop && clickedIndex < oldTop + visibleRows)
                    top = Math.Max(0, selected - (clickedIndex - oldTop));
            }

            updating = true;
            if (orderChanged)
                control.BeginUpdate();
            try
            {
                control.DisplayedArticle = current;
                if (orderChanged)
                    control.SetRows(next.ToArray());
                if (control.SelectedIndex != selected)
                    control.SelectedIndex = selected;
                if (switched)
                {
                    currentArticle = current;
                    firstVisitToCurrent = !revisiting;
                }
                if (next.Count > 0)
                {
                    top = Math.Clamp(top, 0, next.Count - 1);
                    // The native list redraws its selection even when TopIndex is set to the same value.
                    if (control.TopIndex != top)
                        control.TopIndex = top;
                }
                if (!orderChanged)
                    control.RedrawVisibleRows(changed);
                control.RefreshHover();
            }
            finally
            {
                if (orderChanged)
                    control.EndUpdate();
                updating = false;
            }
        }

        internal static IEnumerable<FeedRow> Ordered(IEnumerable<FeedRow> rows, FeedSort sort) => sort switch
        {
            FeedSort.FirstNewest => rows.OrderByDescending(r => r.FirstPending),
            FeedSort.FirstOldest => rows.OrderBy(r => r.FirstPending ?? DateTimeOffset.MaxValue),
            FeedSort.LatestNewest => rows.OrderByDescending(r => r.LastEdit),
            FeedSort.LatestOldest => rows.OrderBy(r => r.LastEdit ?? DateTimeOffset.MaxValue),
            FeedSort.MostPending => rows.OrderByDescending(r => r.State.PendingCount),
            FeedSort.FewestPending => rows.OrderBy(r => r.State.PendingCount ?? int.MaxValue),
            FeedSort.Title => rows.OrderBy(r => r.Article.title, StringComparer.CurrentCultureIgnoreCase),
            _ => rows
        };

        public void Clear()
        {
            updating = true;
            try
            {
                currentArticle = null;
                control.DisplayedArticle = null;
                firstVisitToCurrent = false;
                control.SetRows([]);
            }
            finally
            {
                updating = false;
            }
        }
    }
}
