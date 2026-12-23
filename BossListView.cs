using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DS2LootOverlay
{
    public sealed record BossSpacerTag();
    public sealed record BossSectionHeaderTag(BossSection Section, int DoneCount, int TotalCount, bool Collapsed = false);
    public sealed record BossRowTag(BossDefinition Def, bool Defeated, bool HasTrades, bool Expanded);
    public sealed record BossTradeRowTag(LootItem? DbItem, BossTradeInfo Trade, bool Owned);

    public class DoubleBufferedListView : ListView
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string? pszSubIdList);

        private const int WM_SETREDRAW = 0x000B;
        private const int WM_HSCROLL = 0x0114;
        private const int LVM_GETTOPINDEX = 0x1027;
        private const int LVM_GETCOUNTPERPAGE = 0x1028;
        private const int LVM_SCROLL = 0x1014;

        public DoubleBufferedListView()
        {
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetWindowTheme(this.Handle, "DarkMode_Explorer", null);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            this.Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_HSCROLL)
                this.Invalidate();
        }

        public int GetTopIndex()
        {
            if (!this.IsHandleCreated || this.Items.Count == 0) return 0;
            return Math.Max(0, (int)SendMessage(this.Handle, LVM_GETTOPINDEX, IntPtr.Zero, IntPtr.Zero));
        }

        public int GetVisibleRowCount()
        {
            if (!this.IsHandleCreated) return 10;
            int cnt = (int)SendMessage(this.Handle, LVM_GETCOUNTPERPAGE, IntPtr.Zero, IntPtr.Zero);
            return Math.Max(1, cnt);
        }

        public int BeginScrollLock()
        {
            if (!this.IsHandleCreated) { this.BeginUpdate(); return 0; }
            int topIdx = GetTopIndex();
            SendMessage(this.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            return topIdx;
        }

        public void EndScrollLock(int targetTopIndex, bool preserveScroll)
        {
            if (!this.IsHandleCreated) { this.EndUpdate(); return; }

            int maxTop = Math.Max(0, this.Items.Count - GetVisibleRowCount());
            int clamped = preserveScroll && this.Items.Count > 0 && targetTopIndex > 0
                ? Math.Clamp(targetTopIndex, 0, maxTop)
                : 0;

            if (clamped > 0) ScrollToTopIndex(clamped);
            SendMessage(this.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);

            if (clamped > 0)
            {
                int curTop = GetTopIndex();
                if (curTop != clamped) ScrollToTopIndex(clamped);
            }
            this.Invalidate(true);
        }

        private void ScrollToTopIndex(int targetIndex)
        {
            if (this.Items.Count == 0) return;
            int itemH = this.Items[0].Bounds.Height;
            if (itemH <= 0) itemH = this.SmallImageList?.ImageSize.Height ?? 28;
            if (itemH <= 0) return;

            int curTop = GetTopIndex();
            int dy = (targetIndex - curTop) * itemH;
            if (dy != 0) SendMessage(this.Handle, LVM_SCROLL, IntPtr.Zero, (IntPtr)dy);
        }
    }

    public sealed class BossListView : DoubleBufferedListView
    {
        private readonly Font _headerFont = new("Segoe UI", 8.5f, FontStyle.Bold);
        private readonly Font _sectionFont = new("Georgia", 9.2f, FontStyle.Bold);
        private readonly Font _sectionStrikeFont = new("Georgia", 9.2f, FontStyle.Bold | FontStyle.Strikeout);
        private readonly Font _normalFont = new("Segoe UI", 9.3f, FontStyle.Regular);
        private readonly Font _boldFont = new("Segoe UI", 9.4f, FontStyle.Bold);
        private readonly Font _strikeFont = new("Segoe UI", 9.3f, FontStyle.Strikeout);
        private readonly Font _tradeFont = new("Segoe UI", 8.8f, FontStyle.Regular);
        private readonly Font _tradeStrikeFont = new("Segoe UI", 8.8f, FontStyle.Strikeout);
        private readonly ImageList _rowHeightSpacer;

        public event Action<BossSection, int>? SectionExpandToggled;
        public event Action<BossDefinition, bool>? BossDefeatedToggled;
        public event Action<BossDefinition, int>? BossExpandToggled;
        public event Action<LootItem, bool>? BossTradeToggled;

        public BossListView()
        {
            this.View = View.Details;
            this.OwnerDraw = true;
            this.CheckBoxes = false;
            this.FullRowSelect = true;
            this.HotTracking = false;
            this.HoverSelection = false;
            this.ShowItemToolTips = true;
            this.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            this.BackColor = Ds2Theme.BgCanvas;
            this.ForeColor = Ds2Theme.TextPrimary;
            this.BorderStyle = BorderStyle.None;

            _rowHeightSpacer = new ImageList { ImageSize = new Size(1, 29) };
            this.SmallImageList = _rowHeightSpacer;
        }

        public void RefreshTheme()
        {
            this.BackColor = Ds2Theme.BgCanvas;
            this.Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _headerFont.Dispose(); _sectionFont.Dispose(); _sectionStrikeFont.Dispose();
                _normalFont.Dispose(); _boldFont.Dispose(); _strikeFont.Dispose();
                _tradeFont.Dispose(); _tradeStrikeFont.Dispose(); _rowHeightSpacer.Dispose();
            }
            base.Dispose(disposing);
        }

        private static (Color Bg, Color Text) GetSectionPalette(BossSection sec) => sec switch
        {
            BossSection.SunkenKing => (Color.FromArgb(18, 34, 27), Color.FromArgb(111, 212, 164)),
            BossSection.OldIronKing => (Color.FromArgb(36, 23, 18), Color.FromArgb(232, 142, 84)),
            BossSection.IvoryKing => (Color.FromArgb(18, 33, 45), Color.FromArgb(134, 206, 242)),
            _ => (Ds2Theme.AccentBg, Ds2Theme.Accent)
        };

        private static (Color Bg, Color Text, Color Stripe, Color Border) GetBossPalette(BossDefinition boss)
        {
            string id = boss.Id ?? "";

            if (id.Equals("darklurker", StringComparison.OrdinalIgnoreCase))
                return (Color.FromArgb(13, 14, 22), Color.FromArgb(236, 240, 250), Color.FromArgb(218, 226, 244), Color.FromArgb(214, 222, 238));
            if (id.Equals("aldia", StringComparison.OrdinalIgnoreCase))
                return (Color.FromArgb(40, 24, 15), Color.FromArgb(248, 166, 86), Color.FromArgb(236, 118, 44), Color.FromArgb(138, 74, 34));
            if (id.Equals("burnt_ivory_king", StringComparison.OrdinalIgnoreCase))
                return (Color.FromArgb(18, 34, 48), Color.FromArgb(224, 242, 255), Color.FromArgb(234, 245, 255), Color.FromArgb(110, 178, 220));
            if (id.Equals("sir_alonne", StringComparison.OrdinalIgnoreCase))
                return (Color.FromArgb(38, 20, 24), Color.FromArgb(244, 212, 178), Color.FromArgb(216, 98, 92), Color.FromArgb(128, 66, 68));
            if (id.Equals("fume_knight", StringComparison.OrdinalIgnoreCase))
                return (Color.FromArgb(31, 22, 21), Color.FromArgb(245, 176, 138), Color.FromArgb(214, 92, 54), Color.FromArgb(118, 60, 44));
            if (id.Equals("sinh", StringComparison.OrdinalIgnoreCase))
                return (Color.FromArgb(19, 38, 29), Color.FromArgb(174, 242, 202), Color.FromArgb(98, 214, 146), Color.FromArgb(68, 142, 100));

            if (boss.Section == BossSection.SunkenKing)
                return (Color.FromArgb(19, 29, 25), Color.FromArgb(196, 222, 210), Color.Empty, Color.Empty);
            if (boss.Section == BossSection.OldIronKing)
                return (Color.FromArgb(30, 22, 19), Color.FromArgb(228, 212, 202), Color.Empty, Color.Empty);
            if (boss.Section == BossSection.IvoryKing)
                return (Color.FromArgb(19, 29, 38), Color.FromArgb(206, 226, 240), Color.Empty, Color.Empty);

            if (boss.IsMajor)
                return (Ds2Theme.AccentBg, Ds2Theme.Accent, Ds2Theme.Accent, Ds2Theme.BorderAccent);

            return (Ds2Theme.BgSurface, Ds2Theme.TextPrimary, Color.Empty, Color.Empty);
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using var bg = new SolidBrush(Ds2Theme.BgSurface);
            e.Graphics.FillRectangle(bg, e.Bounds);

            using var sep = new Pen(Ds2Theme.Border);
            e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Top + 3, e.Bounds.Right - 1, e.Bounds.Bottom - 4);

            var rect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", _headerFont, rect, Ds2Theme.TextMuted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            if (e.Item == null) return;
            int fullW = Math.Max(e.Bounds.Width, this.ClientSize.Width);
            var rowRect = new Rectangle(e.Bounds.X, e.Bounds.Y, fullW, e.Bounds.Height);

            if (e.Item.Tag is BossSpacerTag)
            {
                using var canvasBrush = new SolidBrush(Ds2Theme.BgCanvas);
                e.Graphics.FillRectangle(canvasBrush, rowRect);
                return;
            }

            PaintRowBackgroundAndFrame(e.Graphics, e.Item, rowRect);

            int colCount = Math.Min(this.Columns.Count, e.Item.SubItems.Count);
            int x = e.Bounds.X;
            for (int col = 0; col < colCount; col++)
            {
                int w = this.Columns[col].Width;
                if (col == colCount - 1 && x + w < this.ClientSize.Width) w = this.ClientSize.Width - x;
                DrawCell(e.Graphics, e.Item, col, new Rectangle(x, e.Bounds.Y, w, e.Bounds.Height));
                x += this.Columns[col].Width;
            }
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.Item == null || e.SubItem == null) return;
            if (e.Item.Tag is BossSpacerTag)
            {
                using var canvasBrush = new SolidBrush(Ds2Theme.BgCanvas);
                e.Graphics.FillRectangle(canvasBrush, e.Bounds);
                return;
            }

            Rectangle cellRect = e.ColumnIndex == 0
                ? new Rectangle(e.Bounds.X, e.Bounds.Y, this.Columns[0].Width, e.Bounds.Height)
                : e.Bounds;

            if (e.ColumnIndex == this.Columns.Count - 1 && cellRect.Right < this.ClientSize.Width)
                cellRect = new Rectangle(cellRect.X, cellRect.Y, this.ClientSize.Width - cellRect.X, cellRect.Height);

            Color rowBg = ResolveRowBg(e.Item);
            if (e.Item.Tag is BossRowTag bossTag)
            {
                using (var gutter = new SolidBrush(Ds2Theme.BgCanvas)) e.Graphics.FillRectangle(gutter, cellRect);

                int leftPad = e.ColumnIndex == 0 ? 1 : 0;
                int rightPad = e.ColumnIndex == this.Columns.Count - 1 ? 1 : 0;
                var inner = new Rectangle(cellRect.X + leftPad, cellRect.Y + 1, Math.Max(1, cellRect.Width - leftPad - rightPad), Math.Max(1, cellRect.Height - 2));

                using (var bgBrush = new SolidBrush(rowBg)) e.Graphics.FillRectangle(bgBrush, inner);

                var (_, _, stripe, customBorder) = GetBossPalette(bossTag.Def);
                if (e.ColumnIndex == 0 && !bossTag.Defeated && !stripe.IsEmpty)
                {
                    using var sb = new SolidBrush(stripe);
                    e.Graphics.FillRectangle(sb, inner.Left + 1, inner.Top + 1, 3, Math.Max(1, inner.Height - 2));
                }

                Color frameCol = ResolveBossFrameColor(rowBg, bossTag.Defeated, customBorder);
                using var framePen = new Pen(frameCol, 1);
                e.Graphics.DrawLine(framePen, inner.Left, inner.Top, inner.Right - 1, inner.Top);
                e.Graphics.DrawLine(framePen, inner.Left, inner.Bottom - 1, inner.Right - 1, inner.Bottom - 1);
                if (e.ColumnIndex == 0) e.Graphics.DrawLine(framePen, inner.Left, inner.Top, inner.Left, inner.Bottom - 1);
                if (e.ColumnIndex == this.Columns.Count - 1) e.Graphics.DrawLine(framePen, inner.Right - 1, inner.Top, inner.Right - 1, inner.Bottom - 1);
            }
            else
            {
                using var bgBrush = new SolidBrush(rowBg);
                e.Graphics.FillRectangle(bgBrush, cellRect);
            }

            DrawCell(e.Graphics, e.Item, e.ColumnIndex, cellRect);
        }

        private void PaintRowBackgroundAndFrame(Graphics g, ListViewItem item, Rectangle rowRect)
        {
            Color rowBg = ResolveRowBg(item);
            if (item.Tag is BossRowTag bossTag)
            {
                using (var gutter = new SolidBrush(Ds2Theme.BgCanvas)) g.FillRectangle(gutter, rowRect);

                var card = new Rectangle(rowRect.X + 1, rowRect.Y + 1, Math.Max(1, rowRect.Width - 2), Math.Max(1, rowRect.Height - 2));
                using (var bgBrush = new SolidBrush(rowBg)) g.FillRectangle(bgBrush, card);

                var (_, _, stripe, customBorder) = GetBossPalette(bossTag.Def);
                if (!bossTag.Defeated && !stripe.IsEmpty)
                {
                    using var sb = new SolidBrush(stripe);
                    g.FillRectangle(sb, card.X + 1, card.Y + 1, 3, Math.Max(1, card.Height - 2));
                }

                Color frameCol = ResolveBossFrameColor(rowBg, bossTag.Defeated, customBorder);
                using var pen = new Pen(frameCol, 1);
                g.DrawRectangle(pen, card.X, card.Y, Math.Max(0, card.Width - 1), Math.Max(0, card.Height - 1));
                return;
            }

            using var brush = new SolidBrush(rowBg);
            g.FillRectangle(brush, rowRect);
        }

        private static Color ResolveBossFrameColor(Color rowBg, bool defeated, Color customBorder)
        {
            if (defeated) return Color.FromArgb(32, 32, 38);
            if (!customBorder.IsEmpty) return customBorder;
            return Color.FromArgb(
                Math.Clamp(rowBg.R + 22, 42, 115),
                Math.Clamp(rowBg.G + 22, 42, 115),
                Math.Clamp(rowBg.B + 24, 46, 120));
        }

        private void DrawCell(Graphics g, ListViewItem item, int colIndex, Rectangle cellRect)
        {
            if (colIndex < 0 || colIndex >= item.SubItems.Count) return;
            string subText = item.SubItems[colIndex].Text;

            if (item.Tag is BossSectionHeaderTag secTag) { DrawSectionCell(g, colIndex, subText, cellRect, secTag); return; }
            if (item.Tag is BossRowTag bossTag) { DrawBossCell(g, colIndex, subText, cellRect, bossTag); return; }
            if (item.Tag is BossTradeRowTag tradeTag) DrawTradeCell(g, colIndex, subText, cellRect, tradeTag);
        }

        private Color ResolveRowBg(ListViewItem item)
        {
            if (item.Tag is BossSpacerTag) return Ds2Theme.BgCanvas;

            if (item.Tag is BossSectionHeaderTag secTag)
            {
                var (baseBg, _) = GetSectionPalette(secTag.Section);
                return secTag.DoneCount >= secTag.TotalCount && secTag.TotalCount > 0 ? Ds2Theme.BgSurface : baseBg;
            }

            if (item.Tag is BossRowTag bossTag)
            {
                if (bossTag.Defeated) return Ds2Theme.BgCanvas;
                var (bg, _, _, _) = GetBossPalette(bossTag.Def);
                return item.Selected ? Lighten(bg, 12) : bg;
            }

            return item.Selected ? Ds2Theme.BgSurfaceAlt : Ds2Theme.BgSidebar;
        }

        private void DrawSectionCell(Graphics g, int colIndex, string subText, Rectangle cellRect, BossSectionHeaderTag secTag)
        {
            var (_, secText) = GetSectionPalette(secTag.Section);
            bool allCleared = secTag.TotalCount > 0 && secTag.DoneCount >= secTag.TotalCount;
            Color accent = allCleared ? Color.FromArgb(115, 125, 115) : secText;

            using var linePen = new Pen(Color.FromArgb(85, accent.R, accent.G, accent.B));
            g.DrawLine(linePen, cellRect.Left, cellRect.Top, cellRect.Right, cellRect.Top);
            g.DrawLine(linePen, cellRect.Left, cellRect.Bottom - 1, cellRect.Right, cellRect.Bottom - 1);

            if (colIndex == 0)
            {
                string arrow = secTag.Collapsed ? "▸" : "▾";
                TextRenderer.DrawText(g, arrow, _normalFont,
                    new Rectangle(cellRect.X + 6, cellRect.Y, 16, cellRect.Height),
                    accent, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, subText, allCleared ? _sectionStrikeFont : _sectionFont,
                    new Rectangle(cellRect.X + 24, cellRect.Y, Math.Max(0, cellRect.Width - 28), cellRect.Height),
                    accent, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
            else if (colIndex == 1)
            {
                string statusText = allCleared ? $"CLEARED ({secTag.DoneCount}/{secTag.TotalCount})" : $"{secTag.DoneCount} / {secTag.TotalCount} Defeated";
                TextRenderer.DrawText(g, statusText, _headerFont,
                    new Rectangle(cellRect.X + 6, cellRect.Y, Math.Max(0, cellRect.Width - 10), cellRect.Height),
                    allCleared ? Ds2Theme.Success : Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
            else if (colIndex == 4 && secTag.Collapsed)
            {
                TextRenderer.DrawText(g, "Collapsed — click to expand", _tradeFont,
                    new Rectangle(cellRect.X + 6, cellRect.Y, Math.Max(0, cellRect.Width - 10), cellRect.Height),
                    Ds2Theme.TextDim, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }

        private void DrawBossCell(Graphics g, int colIndex, string subText, Rectangle cellRect, BossRowTag bossTag)
        {
            bool defeated = bossTag.Defeated;
            var (_, bossText, stripe, _) = GetBossPalette(bossTag.Def);

            if (colIndex == 0)
            {
                var cbRect = new Rectangle(cellRect.X + 10, cellRect.Y + (cellRect.Height - 13) / 2, 13, 13);
                DrawDarkCheckbox(g, cbRect, defeated, stripe.IsEmpty ? Ds2Theme.Accent : stripe);

                string arrow = bossTag.HasTrades ? (bossTag.Expanded ? "▾" : "▸") : "·";
                TextRenderer.DrawText(g, arrow, _normalFont, new Rectangle(cellRect.X + 27, cellRect.Y, 15, cellRect.Height),
                    defeated ? Ds2Theme.TextDim : Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);

                bool isSignatureOrMajor = !stripe.IsEmpty || bossTag.Def.IsMajor;
                TextRenderer.DrawText(g, bossTag.Def.Name, defeated ? _strikeFont : (isSignatureOrMajor ? _boldFont : _normalFont),
                    new Rectangle(cellRect.X + 44, cellRect.Y, Math.Max(0, cellRect.Width - 48), cellRect.Height),
                    defeated ? Ds2Theme.TextDim : bossText, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                return;
            }

            Color subColor = defeated ? Ds2Theme.TextDim : colIndex switch
            {
                1 => Color.FromArgb(186, 186, 200),
                2 => Color.FromArgb(226, 148, 148),
                3 => Color.FromArgb(242, 210, 128),
                _ => Color.FromArgb(174, 194, 212)
            };

            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            if (colIndex == 2 || colIndex == 3) flags |= TextFormatFlags.Right;

            TextRenderer.DrawText(g, subText, defeated ? _strikeFont : _normalFont,
                new Rectangle(cellRect.X + 6, cellRect.Y, Math.Max(0, cellRect.Width - 11), cellRect.Height), subColor, flags);
        }

        private void DrawTradeCell(Graphics g, int colIndex, string subText, Rectangle cellRect, BossTradeRowTag tradeTag)
        {
            bool owned = tradeTag.Owned;
            if (colIndex == 0)
            {
                var cbRect = new Rectangle(cellRect.X + 28, cellRect.Y + (cellRect.Height - 12) / 2, 12, 12);
                DrawDarkCheckbox(g, cbRect, owned, Ds2Theme.Info);

                string ngTag = tradeTag.Trade.IsNgPlusSoul ? "[NG+] " : "";
                Color textCol = owned ? Ds2Theme.TextDim : (tradeTag.Trade.IsNgPlusSoul ? Ds2Theme.Gold : Color.FromArgb(130, 198, 240));
                TextRenderer.DrawText(g, $"↳ {ngTag}{tradeTag.Trade.ItemName}", owned ? _tradeStrikeFont : _tradeFont,
                    new Rectangle(cellRect.X + 45, cellRect.Y, Math.Max(0, cellRect.Width - 48), cellRect.Height),
                    textCol, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                return;
            }

            TextRenderer.DrawText(g, subText, owned ? _tradeStrikeFont : _tradeFont,
                new Rectangle(cellRect.X + 6, cellRect.Y, Math.Max(0, cellRect.Width - 10), cellRect.Height),
                owned ? Ds2Theme.TextDim : Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        private static void DrawDarkCheckbox(Graphics g, Rectangle rect, bool isChecked, Color checkAccent)
        {
            using var bg = new SolidBrush(isChecked ? Ds2Theme.BgSurfaceAlt : Ds2Theme.BgCanvas);
            g.FillRectangle(bg, rect);
            using var border = new Pen(isChecked ? checkAccent : Color.FromArgb(95, 95, 112), 1);
            g.DrawRectangle(border, rect);
            if (isChecked)
            {
                using var checkPen = new Pen(checkAccent, 1.8f);
                g.DrawLine(checkPen, rect.X + 2, rect.Y + 6, rect.X + 5, rect.Y + 9);
                g.DrawLine(checkPen, rect.X + 5, rect.Y + 9, rect.X + 10, rect.Y + 3);
            }
        }

        private static Color Lighten(Color c, int amount) =>
            Color.FromArgb(Math.Min(255, c.R + amount), Math.Min(255, c.G + amount), Math.Min(255, c.B + amount));

        protected override void OnItemSelectionChanged(ListViewItemSelectionChangedEventArgs e)
        {
            if (e.IsSelected && (e.Item?.Tag is BossSpacerTag || e.Item?.Tag is BossSectionHeaderTag)) { e.Item.Selected = false; return; }
            base.OnItemSelectionChanged(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var info = this.HitTest(e.Location);
                if (info.Item != null)
                {
                    if (info.Item.Tag is BossSpacerTag)
                        return;

                    // Handle BEFORE base.OnMouseDown so native ListView focus/selection never triggers a scroll jump!
                    if (info.Item.Tag is BossSectionHeaderTag secTag)
                    {
                        SectionExpandToggled?.Invoke(secTag.Section, info.Item.Index);
                        return;
                    }

                    if (info.Item.Tag is BossRowTag bossTag)
                    {
                        if (e.X >= 5 && e.X <= 26)
                        {
                            BossDefeatedToggled?.Invoke(bossTag.Def, !bossTag.Defeated);
                            return;
                        }
                        if (bossTag.HasTrades)
                        {
                            BossExpandToggled?.Invoke(bossTag.Def, info.Item.Index);
                            return;
                        }
                    }

                    if (info.Item.Tag is BossTradeRowTag tradeTag && tradeTag.DbItem != null)
                    {
                        BossTradeToggled?.Invoke(tradeTag.DbItem, !tradeTag.Owned);
                        return;
                    }
                }
            }

            base.OnMouseDown(e);
        }
    }
}