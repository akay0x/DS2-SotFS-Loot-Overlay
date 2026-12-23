using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DS2LootOverlay
{
    public sealed record HudLootRow(int Id, string Name, string Subtext, Color Accent, bool Collected);

    public sealed class MiniHudForm : Form
    {
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HT_CAPTION = 0x2;

        private const int HudWidth = 248;

        private readonly Font _fontCounter = new("Consolas", 9.0f, FontStyle.Bold);
        private readonly Font _fontBoss = new("Georgia", 9.2f, FontStyle.Bold);
        private readonly Font _fontArea = new("Georgia", 8.2f, FontStyle.Bold);
        private readonly Font _fontWeak = new("Segoe UI", 7.4f, FontStyle.Bold);
        private readonly Font _fontHeader = new("Segoe UI", 7.7f, FontStyle.Bold);
        private readonly Font _fontItem = new("Segoe UI", 8.1f, FontStyle.Regular);
        private readonly Font _fontItemStrike = new("Segoe UI", 8.1f, FontStyle.Strikeout);

        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _miLock;
        private readonly ToolStripMenuItem _miTogglePins;

        private bool _locked = true;
        private bool _showCounters = true;
        private bool _showAreaCard = true;
        private bool _showPinned = true;
        private bool _pinsExpanded = true;

        private Rectangle _pinsHeaderRect = Rectangle.Empty;

        private string _areaName = "Majula";
        private string _areaWeakness = "Hub (Safe)";

        private bool _inBoss;
        private string _bossName = "";
        private int _bossAttempts;
        private int _bossHits;
        private TimeSpan _bossElapsed;

        private int _totalDeaths;
        private int _areaDeaths;
        private int _totalHits;
        private int _areaHits;

        private List<HudLootRow> _pinnedRows = new();
        private int _prevUncollectedPinCount = -1;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsHudLocked => _locked;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsPinsExpanded => _pinsExpanded;

        public event Action<bool>? LockStateChanged;
        public event Action<bool>? VisibilityStateChanged;
        public event Action<bool>? PinsExpandedChanged;
        public event Action? ClearCollectedPinsRequested;
        public event Action? ClearPinsRequested;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        public MiniHudForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.BackColor = Ds2Theme.BgSidebar;
            this.Opacity = 0.84;
            this.DoubleBuffered = true;
            this.Size = new Size(HudWidth, 58);

            _menu = new ContextMenuStrip
            {
                BackColor = Ds2Theme.BgSurface,
                ForeColor = Ds2Theme.TextPrimary
            };

            _miLock = new ToolStripMenuItem("Lock HUD (Click-Through)", null, (_, _) => SetLocked(!_locked)) { Checked = true };
            _miTogglePins = new ToolStripMenuItem("Expand / Collapse Pinned", null, (_, _) => TogglePinnedDrawer());
            var miHide = new ToolStripMenuItem("Hide Mini-HUD (F10)", null, (_, _) => this.Hide());
            var miClearDone = new ToolStripMenuItem("Clear Collected Pins", null, (_, _) => ClearCollectedPinsRequested?.Invoke());
            var miClearAll = new ToolStripMenuItem("Clear All Pins", null, (_, _) => ClearPinsRequested?.Invoke());

            _menu.Items.AddRange(new ToolStripItem[]
            {
                _miLock, _miTogglePins, miHide,
                new ToolStripSeparator(),
                miClearDone, miClearAll
            });

            this.MouseDown += OnHudMouseDown;
            this.VisibleChanged += (_, _) => VisibilityStateChanged?.Invoke(this.Visible);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyLockStyleToHandle();
        }

        public void ApplyConfig(OverlaySettings s)
        {
            _showCounters = s.HudShowCounters;
            _showAreaCard = s.HudShowAreaCard;
            _showPinned = s.HudShowPinned;
            _pinsExpanded = s.HudPinsExpanded;
            this.Opacity = Math.Clamp(s.HudOpacity, 40, 98) / 100.0;
            RecalcHeightAndRedraw();
        }

        public void RefreshTheme()
        {
            this.BackColor = Ds2Theme.BgSidebar;
            _menu.BackColor = Ds2Theme.BgSurface;
            this.Invalidate();
        }

        public void TogglePinnedDrawer()
        {
            _pinsExpanded = !_pinsExpanded;
            PinsExpandedChanged?.Invoke(_pinsExpanded);
            RecalcHeightAndRedraw();
        }

        public void SetLocked(bool locked)
        {
            _locked = locked;
            _miLock.Checked = locked;
            ApplyLockStyleToHandle();
            LockStateChanged?.Invoke(locked);
            this.Invalidate();
        }

        private void ApplyLockStyleToHandle()
        {
            if (!this.IsHandleCreated) return;
            int ex = GetWindowLong(this.Handle, GWL_EXSTYLE);
            if (_locked)
                SetWindowLong(this.Handle, GWL_EXSTYLE, ex | WS_EX_LAYERED | WS_EX_TRANSPARENT);
            else
                SetWindowLong(this.Handle, GWL_EXSTYLE, ex & ~WS_EX_TRANSPARENT);
        }

        public void UpdateNormal(string area, int totalDeaths, int areaDeaths, int totalHits, int areaHits)
        {
            bool changed = _inBoss || _areaName != area || _totalDeaths != totalDeaths ||
                           _areaDeaths != areaDeaths || _totalHits != totalHits || _areaHits != areaHits;

            _inBoss = false;
            _areaName = string.IsNullOrWhiteSpace(area) ? "Drangleic" : area;
            (_areaWeakness, _) = AreaWeaknessCatalog.Lookup(_areaName);
            _totalDeaths = totalDeaths;
            _areaDeaths = areaDeaths;
            _totalHits = totalHits;
            _areaHits = areaHits;

            if (changed) RecalcHeightAndRedraw();
        }

        public void UpdateBoss(string bossName, int attempts, int hits, TimeSpan elapsed)
        {
            _inBoss = true;
            _bossName = bossName;
            _bossAttempts = attempts;
            _bossHits = hits;
            _bossElapsed = elapsed;
            RecalcHeightAndRedraw();
        }

        public void UpdatePinnedList(List<HudLootRow> pinned)
        {
            _pinnedRows = pinned;
            int uncollected = pinned.Count(r => !r.Collected);

            if (pinned.Count == 0)
            {
                if (_pinsExpanded && _prevUncollectedPinCount != -1)
                {
                    _pinsExpanded = false;
                    PinsExpandedChanged?.Invoke(false);
                }
            }
            else if (_prevUncollectedPinCount != -1)
            {
                if (uncollected == 0 && _prevUncollectedPinCount > 0 && _pinsExpanded)
                {
                    _pinsExpanded = false;
                    PinsExpandedChanged?.Invoke(false);
                }
                else if (uncollected > _prevUncollectedPinCount && !_pinsExpanded)
                {
                    _pinsExpanded = true;
                    PinsExpandedChanged?.Invoke(true);
                }
            }

            _prevUncollectedPinCount = uncollected;
            RecalcHeightAndRedraw();
        }

        private void RecalcHeightAndRedraw()
        {
            int h = 4;
            if (_showCounters) h += _inBoss ? 44 : 28;

            bool hasLower = _showAreaCard || (_showPinned && _pinnedRows.Count > 0);
            if (_showCounters && hasLower) h += 4;

            if (hasLower)
            {
                int lowerH = 8;
                if (_showAreaCard) lowerH += 20;
                if (_showPinned && _pinnedRows.Count > 0)
                {
                    lowerH += 20;
                    if (_pinsExpanded) lowerH += _pinnedRows.Count * 18 + 3;
                }
                h += lowerH;
            }

            h = Math.Max(30, h + 2);
            if (this.Height != h || this.Width != HudWidth)
                this.Size = new Size(HudWidth, h);

            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var bg = new SolidBrush(Ds2Theme.BgTitleBar))
                g.FillRectangle(bg, this.ClientRectangle);

            int y = 2;
            const int pad = 2;
            int boxW = this.Width - pad * 2;
            _pinsHeaderRect = Rectangle.Empty;

            if (_showCounters)
            {
                int topH = _inBoss ? 42 : 26;
                var topRect = new Rectangle(pad, y, boxW, topH);

                using (var b = new LinearGradientBrush(topRect, Ds2Theme.BgSurface, Ds2Theme.BgSidebar, LinearGradientMode.Vertical))
                    g.FillRectangle(b, topRect);
                using (var p = new Pen(Ds2Theme.Border, 1))
                    g.DrawRectangle(p, topRect.X, topRect.Y, topRect.Width - 1, topRect.Height - 1);
                using (var gp = new Pen(Ds2Theme.BorderAccent, 1))
                    g.DrawLine(gp, topRect.X + 1, topRect.Y, topRect.Right - 2, topRect.Y);

                // Tiny green dot only when Move Mode (unlocked) is active
                if (!_locked)
                {
                    using var db = new SolidBrush(Ds2Theme.Success);
                    g.FillEllipse(db, topRect.Right - 11, topRect.Y + 5, 5, 5);
                }

                if (_inBoss)
                {
                    using (var strip = new SolidBrush(Ds2Theme.Accent))
                        g.FillRectangle(strip, topRect.X + 1, topRect.Y + 1, 3, topRect.Height - 2);

                    TextRenderer.DrawText(
                        g, _bossName, _fontBoss,
                        new Rectangle(topRect.X + 9, topRect.Y + 3, topRect.Width - 22, 17),
                        Ds2Theme.Gold,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                    string bStats = $"Att {_bossAttempts}  ·  Hits {_bossHits}  ·  {(int)_bossElapsed.TotalMinutes:00}:{_bossElapsed.Seconds:00}";
                    TextRenderer.DrawText(
                        g, bStats, _fontCounter,
                        new Rectangle(topRect.X + 9, topRect.Y + 21, topRect.Width - 16, 16),
                        Ds2Theme.TextPrimary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                else
                {
                    string line = $"Deaths {_totalDeaths} ({_areaDeaths})   ·   Hits {_totalHits} ({_areaHits})";
                    TextRenderer.DrawText(
                        g, line, _fontCounter,
                        new Rectangle(topRect.X + 8, topRect.Y, topRect.Width - 20, topRect.Height),
                        Ds2Theme.TextPrimary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }

                y += topH + 4;
            }

            bool hasPins = _showPinned && _pinnedRows.Count > 0;
            if (!_showAreaCard && !hasPins) return;

            int lowerH = this.Height - y - 2;
            var lowRect = new Rectangle(pad + 6, y, boxW - 12, Math.Max(22, lowerH));

            using (var lb = new SolidBrush(Ds2Theme.BgCanvas))
                g.FillRectangle(lb, lowRect);
            using (var lp = new Pen(Ds2Theme.Border, 1))
                g.DrawRectangle(lp, lowRect.X, lowRect.Y, lowRect.Width - 1, lowRect.Height - 1);
            using (var bp = new Pen(Ds2Theme.BorderAccent, 1))
                g.DrawLine(bp, lowRect.X + 1, lowRect.Bottom - 1, lowRect.Right - 2, lowRect.Bottom - 1);

            int cy = lowRect.Y + 4;
            int ix = lowRect.X + 8;
            int iw = lowRect.Width - 16;

            if (_showAreaCard)
            {
                string weakShort = _areaWeakness == "-" ? "" : _areaWeakness;
                int weakW = string.IsNullOrEmpty(weakShort) ? 0 : 86;

                TextRenderer.DrawText(
                    g, _areaName, _fontArea,
                    new Rectangle(ix, cy, iw - weakW, 17),
                    Ds2Theme.Accent,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                if (weakW > 0)
                {
                    TextRenderer.DrawText(
                        g, weakShort, _fontWeak,
                        new Rectangle(ix + iw - weakW, cy + 1, weakW, 16),
                        Ds2Theme.Info,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                cy += 19;
            }

            if (hasPins)
            {
                if (_showAreaCard)
                {
                    using var div = new Pen(Ds2Theme.Border, 1);
                    g.DrawLine(div, ix, cy, ix + iw, cy);
                    cy += 3;
                }

                int doneCount = _pinnedRows.Count(r => r.Collected);
                int totalCount = _pinnedRows.Count;
                string arrow = _pinsExpanded ? "▾" : "▸";
                string hdrText = $"{arrow} Pinned  ({doneCount}/{totalCount})";

                _pinsHeaderRect = new Rectangle(lowRect.X + 2, cy - 1, lowRect.Width - 4, 19);
                TextRenderer.DrawText(
                    g, hdrText, _fontHeader,
                    new Rectangle(ix, cy, iw, 17),
                    doneCount == totalCount ? Ds2Theme.Success : Ds2Theme.Gold,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                cy += 19;

                if (_pinsExpanded)
                {
                    foreach (var row in _pinnedRows)
                    {
                        string mark = row.Collected ? "✓" : "•";
                        Color markCol = row.Collected ? Ds2Theme.Success : row.Accent;
                        Color txtCol = row.Collected ? Ds2Theme.TextDim : Ds2Theme.TextPrimary;
                        Font fnt = row.Collected ? _fontItemStrike : _fontItem;

                        TextRenderer.DrawText(
                            g, mark, _fontHeader,
                            new Rectangle(ix, cy, 12, 17),
                            markCol,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                        string label = string.IsNullOrEmpty(row.Subtext) ? row.Name : $"{row.Name} ({row.Subtext})";
                        TextRenderer.DrawText(
                            g, label, fnt,
                            new Rectangle(ix + 13, cy, iw - 13, 17),
                            txtCol,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

                        cy += 18;
                    }
                }
            }
        }

        private void OnHudMouseDown(object? sender, MouseEventArgs e)
        {
            if (_locked) return;

            if (e.Button == MouseButtons.Right)
            {
                _menu.Show(this, e.Location);
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                if (_pinsHeaderRect != Rectangle.Empty && _pinsHeaderRect.Contains(e.Location))
                {
                    TogglePinnedDrawer();
                    return;
                }

                ReleaseCapture();
                SendMessage(this.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fontCounter.Dispose();
                _fontBoss.Dispose();
                _fontArea.Dispose();
                _fontWeak.Dispose();
                _fontHeader.Dispose();
                _fontItem.Dispose();
                _fontItemStrike.Dispose();
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}