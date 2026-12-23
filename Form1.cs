using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;

namespace DS2LootOverlay
{
    public partial class Form1 : Form
    {
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        private const int WM_HOTKEY = 0x0312;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HT_CAPTION = 0x2;
        private const int HTCLIENT = 1;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        // Clean 2-key setup (side by side)
        private const int HOTKEY_TOGGLE_VISIBILITY = 1; // F9
        private const int HOTKEY_TOGGLE_HUD = 2;        // F10

        private enum BrowseMode { Area, NPC, Cov }
        private enum MainTab { Checklist, Bosses, Weapons, Spells, Character, MiniHud, Settings }
        private enum BossFilterMode { All, Base, Dlc }

        internal sealed record NpcFolderTag(string VendorKey, string VendorName, string CurrentArea, bool IsExpanded, bool HasVisibleChildren);
        internal sealed record MultiFolderTag(string FolderKey, string ItemName, Color AccentColor, bool IsExpanded, bool HasVisibleChildren);
        internal sealed record InfoBannerTag(string Key);
        internal sealed record LootRowMeta(LootItem Item, string Tag, string DisplayName, string SourceText, Color Accent, Color RowBg, bool IsImportant, bool IsBossSoul, bool OwnedElsewhere = false, Color? FolderFrameColor = null, bool IsLastInFolder = false);

        private sealed record VendorOption(string Key, string Label) { public override string ToString() => Label; }
        private sealed record PinnedListEntry(int Id, string Display) { public override string ToString() => Display; }
        private sealed record Sl2SlotOption(string EntryName, string Label) { public override string ToString() => Label; }

        private readonly DatabaseHelper _db = new();
        private readonly RunStatsStore _runStats = new();
        private readonly OverlaySettings _settings = OverlaySettings.Load();
        private readonly HashSet<string> _expandedNpcFolders = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _expandedMultiFolders = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _expandedBossIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<BossSection> _collapsedBossSections = new();

        private BrowseMode _mode = BrowseMode.Area;
        private MainTab _activeTab = MainTab.Checklist;
        private BossFilterMode _bossFilter = BossFilterMode.All;

        private bool _isResizingColumns = false;
        private bool _isResizingStatsColumns = false;
        private bool _isResizingBossColumns = false;
        private bool _statsSplitInitialized = false;
        private bool _isAutoSwitchingArea = false;
        private bool _isLoadingVendorDropdown = false;
        private bool _loadingHudSettingsUi = false;
        private bool _loadingSl2Slots = false;
        private bool _showingMissingAll = false;

        private string _activeProfileName = "";
        private int _activeProfileClassId = 0;
        private IntPtr _lastExternalHwnd = IntPtr.Zero;

        private static readonly string[] MultiCollectibleOrder =
        {
            "Estus Flask Shard",
            "Sublime Bone Dust",
            "Fire Seed",
            "Brightbug",
            "Soul of a Giant",
            "Fragrant Branch of Yore",
            "Pharros' Lockstone",
            "Soul Vessel",
            "Bonfire Ascetic",
            "Simpleton's Spice",
            "Skeptic's Spice",
            "Titanite Slab",
            "Petrified Dragon Bone",
            "Twinkling Titanite"
        };

        private static readonly HashSet<string> MultiCollectibleSet =
            new(MultiCollectibleOrder, StringComparer.OrdinalIgnoreCase);

        private int _lastSoulThreshold = 5_000;
        private FarmTokenCounts _lastTokens;
        private CovenantLiveProgress? _lastCovenants;
        private RamSnapshot? _lastRamSnap;
        private SaveSyncStatus? _lastSaveStatus;

        // Custom borderless title bar
        private AmbientPanel _titleBar = null!;
        private Label _lblTitleBrand = null!;
        private Button _btnWinMax = null!;

        // Sidebar navigation + progress ring
        private AmbientPanel _sidebar = null!;
        private Panel _statusCard = null!;
        private Label _lblBrand = null!;
        private Panel _goldRule = null!;
        private Label _lblSyncBadge = null!;
        private Label _lblSideChar = null!;
        private Label _lblSideArea = null!;
        private Label _lblSideWeak = null!;
        private readonly Dictionary<MainTab, Button> _navButtons = new();
        private CompletionRingWidget _progressRing = null!;
        private Button _btnQuickHud = null!;
        private Button _btnQuickPins = null!;

        // Main content pages & themeable cards
        private Panel _contentHost = null!;
        private Panel _tabChecklistPanel = null!;
        private Panel _tabBossesPanel = null!;
        private Panel _bossTopBar = null!;
        private ArCalcPanel _tabArCalcPanel = null!;
        private Panel _tabStatsPanel = null!;
        private Panel _statsTopCard = null!;
        private Panel _statsSpacer = null!;
        private Panel _tabHudConfigPanel = null!;
        private Panel _tabSettingsPanel = null!;
        private readonly List<Panel> _surfaceCards = new();

        // Checklist controls
        private Panel _controlPanel = null!;
        private ComboBox _cmbArea = null!;
        private ComboBox _cmbVendor = null!;
        private Label _lblAreaWeakChip = null!;
        private Button _btnModeArea = null!;
        private Button _btnModeNpc = null!;
        private Button _btnModeCov = null!;
        private Panel _modeDivider = null!;
        private Button _btnUndo = null!;
        private Button _btnReset = null!;

        private Button _btnCatImp = null!;
        private Button _btnCatKey = null!;
        private Button _btnCatSpells = null!;
        private Button _btnCatRings = null!;
        private Button _btnCatWeapons = null!;
        private Button _btnCatArmor = null!;
        private Button _btnCatUpgrades = null!;
        private Button _btnCatCons = null!;
        private Button _btnSources = null!;
        private ContextMenuStrip _sourcesMenu = null!;
        private ToolStripMenuItem _miSrcWorld = null!;
        private ToolStripMenuItem _miSrcNpc = null!;
        private ToolStripMenuItem _miSrcDrop = null!;
        private ToolStripMenuItem _miSrcBoss = null!;
        private ToolStripMenuItem _miSrcCov = null!;
        private Button _btnNgPlus = null!;
        private Button _btnHideDone = null!;

        private Label _lblSearch = null!;
        private TextBox _txtSearch = null!;
        private Button _btnClearSearch = null!;
        private Label _lblSearchCount = null!;
        private LootListView _lvLoot = null!;

        // Bosses tab controls
        private Button _btnBossAll = null!;
        private Button _btnBossBase = null!;
        private Button _btnBossDlc = null!;
        private CheckBox _chkHideKilled = null!;
        private Label _lblBossProgress = null!;
        private BossListView _lvBosses = null!;

        // Character / Stats tab controls
        private Label _lblCharSummary = null!;
        private Label _lblBuildStats = null!;
        private Label _lblMapTelemetry = null!;
        private Label _lblCounters = null!;
        private TextBox _txtBossName = null!;
        private Button _btnBossStart = null!;
        private Button _btnBossKill = null!;
        private Button _btnBossCancel = null!;
        private Label _lblBossLive = null!;
        private SplitContainer _statsSplit = null!;
        private DarkDetailsListView _lvAreaStats = null!;
        private DarkDetailsListView _lvBossLog = null!;

        // Mini-HUD Config tab controls
        private CheckBox _chkHudVisible = null!;
        private CheckBox _chkHudMoveMode = null!;
        private CheckBox _chkHudPinsExpanded = null!;
        private TrackBar _trkHudOpacity = null!;
        private Label _lblHudOpacityVal = null!;
        private CheckBox _chkHudCounters = null!;
        private CheckBox _chkHudAreaCard = null!;
        private CheckBox _chkHudPinned = null!;
        private CheckBox _chkHudAutoRemove = null!;
        private ListBox _lstPinnedItems = null!;

        // Settings tab controls
        private ComboBox _cmbTheme = null!;
        private CheckBox _chkLiveSync = null!;
        private CheckBox _chkTopMost = null!;
        private ComboBox _cmbGamepad = null!;
        private ComboBox _cmbSl2Slot = null!;
        private Label _lblSl2Path = null!;

        // Bottom bar & watchers
        private Panel _footerPanel = null!;
        private Label _lblFooterBar = null!;
        private SaveWatcher _saveWatcher = null!;
        private RamWatcher _ramWatcher = null!;
        private GamepadWatcher _gamepadWatcher = null!;
        private MiniHudForm _miniHud = null!;
        private System.Windows.Forms.Timer _uiTickTimer = null!;
        private ToolTip _toolTip = null!;

        private Font _normalFont = null!;
        private Font _filterFont = null!;
        private Font _pillFont = null!;

        public Form1()
        {
            InitializeComponent();
            Ds2Theme.ApplyTheme(_settings.Theme);
            _db.InitializeDatabase();
            ApplyCustomTierOverrides();
            SetupUI();
            this.Load += Form1_Load;
            this.FormClosing += Form1_FormClosing;
            this.MinimumSize = new Size(1050, 650);
        }

        private void ApplyCustomTierOverrides()
        {
            if (!File.Exists(_db.DbPath)) return;
            try
            {
                using var conn = new SqliteConnection($"Data Source={_db.DbPath}");
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    UPDATE LootItems SET Tier = 2 WHERE Name IN ('Human Effigy', 'Fire Seed') COLLATE NOCASE AND Tier < 2;
                    UPDATE LootItems SET Tier = 4 WHERE (Name IN ('Brightbug', 'Scorching Iron Scepter', 'Smelter Wedge', 'Dull Ember', 'Dragon Talon', 'Heavy Iron Key', 'Frozen Flower', 'King''s Ring', 'Ashen Mist Heart') COLLATE NOCASE OR Name LIKE '% Key' OR Name LIKE 'Key to %') AND Tier < 4;";
                cmd.ExecuteNonQuery();
            }
            catch { }
        }

        private void SetupUI()
        {
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.Text = "Dark Souls II — Scholar Companion";
            this.FormBorderStyle = FormBorderStyle.None;
            this.TopMost = _settings.TopMostPin;
            this.Opacity = 1.0;
            this.BackColor = Ds2Theme.BgCanvas;
            this.ForeColor = Ds2Theme.TextPrimary;
            this.Padding = new Padding(1);
            this.MinimumSize = new Size(940, 620);
            this.Size = new Size(Math.Max(940, _settings.MainWidth), Math.Max(620, _settings.MainHeight));
            this.StartPosition = FormStartPosition.Manual;
            this.Location = ClampToVirtualScreen(_settings.MainX ?? 80, _settings.MainY ?? 50, this.Width, this.Height);
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;

            _normalFont = new Font("Segoe UI", 9.3f, FontStyle.Regular);
            _filterFont = new Font("Segoe UI", 8.4f, FontStyle.Regular);
            _pillFont = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            _toolTip = new ToolTip();

            BuildTitleBar();
            BuildSidebar();

            _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas };

            _tabChecklistPanel = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas };
            BuildChecklistTab();

            _tabBossesPanel = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas, Visible = false };
            BuildBossesTab();

            _tabArCalcPanel = new ArCalcPanel(_db) { Dock = DockStyle.Fill, Visible = false };
            _tabArCalcPanel.SetRamEnabled(_settings.RamEnabled);

            _tabStatsPanel = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas, Visible = false, Padding = new Padding(12) };
            BuildStatsTab();

            _tabHudConfigPanel = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas, Visible = false, AutoScroll = true, Padding = new Padding(18) };
            BuildMiniHudTab();

            _tabSettingsPanel = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas, Visible = false, AutoScroll = true, Padding = new Padding(18) };
            BuildSettingsTab();

            _contentHost.Controls.Add(_tabChecklistPanel);
            _contentHost.Controls.Add(_tabBossesPanel);
            _contentHost.Controls.Add(_tabArCalcPanel);
            _contentHost.Controls.Add(_tabStatsPanel);
            _contentHost.Controls.Add(_tabHudConfigPanel);
            _contentHost.Controls.Add(_tabSettingsPanel);

            _footerPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 25,
                BackColor = Ds2Theme.BgSidebar
            };
            _footerPanel.Paint += (_, pe) =>
            {
                using var p = new Pen(Ds2Theme.Border, 1);
                pe.Graphics.DrawLine(p, 0, 0, _footerPanel.Width, 0);
            };

            _lblFooterBar = new Label
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ForeColor = Ds2Theme.TextMuted,
                Font = new Font("Segoe UI", 8.2f),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 8, 0),
                Text = _settings.RamEnabled ? "Waiting for DarkSoulsII.exe..." : "Save File Mode (.sl2) — Live Sync is OFF"
            };

            var lblSig = new Label
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = Ds2Theme.TextDim,
                Font = new Font("Segoe UI", 7.8f, FontStyle.Italic),
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(8, 5, 12, 0),
                Text = "v1.1  ·  by LizardSlex"
            };

            _footerPanel.Controls.Add(_lblFooterBar);
            _footerPanel.Controls.Add(lblSig);

            this.Controls.Add(_contentHost);
            this.Controls.Add(_sidebar);
            this.Controls.Add(_footerPanel);
            this.Controls.Add(_titleBar);

            LayoutControlPanel();
            ResizeLootColumns();
            LoadAreasDropdown();
            UpdateModeButtons();
            UpdateMainTabButtons();
            UpdateFilterPillsVisual();
            UpdateUndoButtonState();
            RefreshBossesTab();
            RefreshStatsTab();
            UpdateProgressRing();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Ds2Theme.BorderAccent, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, this.Width - 1, this.Height - 1);
        }

        private void BuildTitleBar()
        {
            _titleBar = new AmbientPanel(isSidebar: false) { Dock = DockStyle.Top, Height = 32 };
            _titleBar.MouseDown += TitleBar_MouseDown;
            _titleBar.DoubleClick += (_, _) => ToggleMaximizeWindow();
            _titleBar.Paint += (_, e) =>
            {
                using var p = new Pen(Ds2Theme.Border, 1);
                e.Graphics.DrawLine(p, 0, _titleBar.Height - 1, _titleBar.Width, _titleBar.Height - 1);
                using var ap = new Pen(Ds2Theme.BorderAccent, 1);
                e.Graphics.DrawLine(ap, 0, 0, _titleBar.Width, 0);
            };

            _lblTitleBrand = new Label
            {
                Text = "✦  DARK SOULS II  ·  SCHOLAR COMPANION",
                ForeColor = Ds2Theme.Accent,
                BackColor = Color.Transparent,
                Font = new Font("Georgia", 8.9f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(12, 8)
            };
            _lblTitleBrand.MouseDown += TitleBar_MouseDown;
            _lblTitleBrand.DoubleClick += (_, _) => ToggleMaximizeWindow();

            var btnClose = MakeWindowBtn("×", Color.FromArgb(175, 48, 56), Ds2Theme.Danger, (_, _) => this.Close());
            _btnWinMax = MakeWindowBtn("□", Ds2Theme.BgSurfaceAlt, Ds2Theme.TextMuted, (_, _) => ToggleMaximizeWindow());
            var btnMin = MakeWindowBtn("—", Ds2Theme.BgSurfaceAlt, Ds2Theme.TextMuted, (_, _) => this.WindowState = FormWindowState.Minimized);

            _titleBar.Controls.Add(_lblTitleBrand);
            _titleBar.Controls.Add(btnMin);
            _titleBar.Controls.Add(_btnWinMax);
            _titleBar.Controls.Add(btnClose);
        }

        private static Button MakeWindowBtn(string text, Color hoverBg, Color fore, EventHandler onClick)
        {
            var b = new Button
            {
                Text = text,
                Dock = DockStyle.Right,
                Width = 40,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = fore,
                Font = new Font("Segoe UI", 9.6f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = hoverBg;
            b.Click += onClick;
            return b;
        }

        private void TitleBar_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Clicks == 1)
            {
                if (this.WindowState == FormWindowState.Maximized) ToggleMaximizeWindow();
                ReleaseCapture();
                SendMessage(this.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        private void ToggleMaximizeWindow()
        {
            if (this.WindowState == FormWindowState.Maximized)
            {
                this.WindowState = FormWindowState.Normal;
                _btnWinMax.Text = "□";
            }
            else
            {
                this.MaximizedBounds = Screen.FromHandle(this.Handle).WorkingArea;
                this.WindowState = FormWindowState.Maximized;
                _btnWinMax.Text = "❐";
            }
        }

        private void BuildSidebar()
        {
            _sidebar = new AmbientPanel(isSidebar: true) { Dock = DockStyle.Left, Width = 192 };
            _sidebar.Paint += (_, e) =>
            {
                using var borderPen = new Pen(Ds2Theme.Border, 1);
                e.Graphics.DrawLine(borderPen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
            };

            _lblBrand = new Label
            {
                Text = "DARK SOULS II",
                ForeColor = Ds2Theme.Accent,
                BackColor = Color.Transparent,
                Font = new Font("Georgia", 10.6f, FontStyle.Bold),
                Location = new Point(14, 12),
                AutoSize = true
            };

            _goldRule = new Panel { Location = new Point(14, 35), Size = new Size(162, 1), BackColor = Ds2Theme.BorderAccent };

            _statusCard = new Panel { Location = new Point(12, 44), Size = new Size(168, 82), BackColor = Color.FromArgb(185, Ds2Theme.BgSurface) };
            _statusCard.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, _statusCard.Width - 1, _statusCard.Height - 1); };

            _lblSyncBadge = new Label { Text = "○ Waiting for Game", ForeColor = Ds2Theme.TextMuted, BackColor = Color.Transparent, Font = new Font("Segoe UI", 7.6f, FontStyle.Bold), Location = new Point(8, 6), Size = new Size(152, 15) };
            _lblSideChar = new Label { Text = "No character loaded", ForeColor = Ds2Theme.TextPrimary, BackColor = Color.Transparent, Font = new Font("Segoe UI", 8.4f, FontStyle.Bold), Location = new Point(8, 23), Size = new Size(152, 17) };
            _lblSideArea = new Label { Text = "Area: -", ForeColor = Ds2Theme.Accent, BackColor = Color.Transparent, Font = new Font("Segoe UI", 7.9f), Location = new Point(8, 42), Size = new Size(152, 16) };
            _lblSideWeak = new Label { Text = "", ForeColor = Ds2Theme.Info, BackColor = Color.Transparent, Font = new Font("Segoe UI", 7.4f, FontStyle.Bold), Location = new Point(8, 60), Size = new Size(152, 15) };
            _statusCard.Controls.AddRange(new Control[] { _lblSyncBadge, _lblSideChar, _lblSideArea, _lblSideWeak });
            _sidebar.Controls.AddRange(new Control[] { _lblBrand, _goldRule, _statusCard });

            int navY = 138;
            void AddNav(MainTab tab, string label)
            {
                var btn = new Button
                {
                    Text = "   " + label,
                    Location = new Point(0, navY),
                    Size = new Size(191, 33),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Cursor = Cursors.Hand,
                    BackColor = Color.Transparent,
                    ForeColor = Ds2Theme.TextMuted
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(46, 255, 255, 255);
                btn.Paint += (_, pe) =>
                {
                    if (_activeTab == tab)
                    {
                        using var b = new SolidBrush(Ds2Theme.Accent);
                        pe.Graphics.FillRectangle(b, 0, 5, 3, btn.Height - 10);
                    }
                };
                btn.Click += (_, _) => SetMainTab(tab);
                _navButtons[tab] = btn;
                _sidebar.Controls.Add(btn);
                navY += 35;
            }

            AddNav(MainTab.Checklist, "Checklist");
            AddNav(MainTab.Bosses, "Bosses");
            AddNav(MainTab.Weapons, "Weapons");
            AddNav(MainTab.Spells, "Spells");
            AddNav(MainTab.Character, "Character");

            _sidebar.Controls.Add(new Panel { Location = new Point(14, navY + 4), Size = new Size(162, 1), BackColor = Ds2Theme.Border });
            navY += 13;

            AddNav(MainTab.MiniHud, "Mini-HUD");
            AddNav(MainTab.Settings, "Settings");

            var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 166, BackColor = Color.Transparent };

            _progressRing = new CompletionRingWidget
            {
                Location = new Point(36, 4),
                Size = new Size(118, 98),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            _toolTip.SetToolTip(_progressRing, "Click to show all missing 100% unique items across all areas");
            _progressRing.Click += (_, _) => ToggleMissingAllView();

            _btnQuickHud = new Button
            {
                Text = _settings.HudVisible ? "HUD: ON" : "HUD: OFF",
                Location = new Point(12, 108),
                Size = new Size(98, 27),
                Font = new Font("Segoe UI", 8.0f, FontStyle.Bold)
            };
            Ds2Theme.StylePrimaryButton(_btnQuickHud, _settings.HudVisible);
            _btnQuickHud.Click += (_, _) => ToggleMiniHud();

            _btnQuickPins = new Button
            {
                Text = _settings.HudPinsExpanded ? "Pins ▾" : "Pins ▸",
                Location = new Point(114, 108),
                Size = new Size(66, 27),
                Font = new Font("Segoe UI", 8.0f, FontStyle.Bold)
            };
            Ds2Theme.StylePrimaryButton(_btnQuickPins, _settings.HudPinsExpanded);
            _toolTip.SetToolTip(_btnQuickPins, "Expand or collapse Pinned items on Mini-HUD");
            _btnQuickPins.Click += (_, _) => _miniHud?.TogglePinnedDrawer();

            var lblKeys = new Label
            {
                Text = "F9 App  ·  F10 HUD  ·  L3+R3",
                ForeColor = Ds2Theme.TextDim,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 7.1f),
                Location = new Point(4, 141),
                Size = new Size(184, 18),
                TextAlign = ContentAlignment.MiddleCenter
            };

            bottomPanel.Controls.AddRange(new Control[] { _progressRing, _btnQuickHud, _btnQuickPins, lblKeys });
            _sidebar.Controls.Add(bottomPanel);
        }

        // =====================================================================
        // PROFILES & STARTER EQUIPMENT HELPERS
        // =====================================================================
        private int GetActiveStartingClassId()
        {
            if (_settings.RamEnabled && _lastRamSnap?.InGame == true && _lastRamSnap.StartingClassId > 0)
                return _lastRamSnap.StartingClassId;
            return _activeProfileClassId;
        }

        private int ResolveClassIdForSave(string charName)
        {
            if (!string.IsNullOrWhiteSpace(charName) &&
                charName.Equals(_activeProfileName, StringComparison.OrdinalIgnoreCase))
                return GetActiveStartingClassId();
            return ProfileStore.GetSavedStartingClassId(charName);
        }

        private HashSet<string> BuildStarterNormalizedKeys()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string sName in RamWatcher.GetStarterEquipmentNames(GetActiveStartingClassId()))
                keys.Add(NormalizeUniqueItemKey(sName));
            return keys;
        }

        private HashSet<string> BuildOwnedUniqueKeys(List<LootItem> allLoot)
        {
            var set = BuildStarterNormalizedKeys();
            foreach (var x in allLoot)
            {
                if (x.Collected && IsUniqueCollectible(x))
                    set.Add(NormalizeUniqueItemKey(x.Name));
            }
            return set;
        }

        private static bool IsOptionalItem(LootItem x) =>
            !string.IsNullOrEmpty(x.Source) &&
            x.Source.StartsWith("[OPTIONAL]", StringComparison.OrdinalIgnoreCase);

        private static bool IsNgPlusItem(LootItem x) =>
            x.Source.Contains("NG+", StringComparison.OrdinalIgnoreCase) ||
            x.Name.Contains("NG+", StringComparison.OrdinalIgnoreCase);

        private static bool IsMultiCollectible(LootItem x) =>
            MultiCollectibleSet.Contains((x.Name ?? "").Trim());

        private static bool IsMultiCollectibleTrackedRow(LootItem x) =>
            IsMultiCollectible(x) &&
            !IsNgPlusItem(x) &&
            !x.SourceType.Equals("Drop", StringComparison.OrdinalIgnoreCase);

        private static bool IsUniqueCollectible(LootItem x)
        {
            if (IsOptionalItem(x) || IsMultiCollectible(x)) return false;
            var cls = ItemClassifier.Classify(x.GameItemId, x.Name, x.SourceType, x.Tier);
            return cls.Category == LootCategory.Key ||
                   cls.Category == LootCategory.Rings ||
                   cls.Category == LootCategory.Spells ||
                   cls.Category == LootCategory.Weapons ||
                   cls.Category == LootCategory.Armor;
        }

        private static bool IsOwnedElsewhere(LootItem loot, HashSet<string> ownedUniqueKeys) =>
            !loot.Collected &&
            IsUniqueCollectible(loot) &&
            ownedUniqueKeys.Contains(NormalizeUniqueItemKey(loot.Name));

        private static bool IsEffectivelyDone(LootItem loot, HashSet<string> ownedUniqueKeys) =>
            loot.Collected || IsOwnedElsewhere(loot, ownedUniqueKeys);

        private void SaveCurrentProfile()
        {
            if (string.IsNullOrWhiteSpace(_activeProfileName)) return;
            ProfileStore.Save(new CharacterProfileData
            {
                CharacterName = _activeProfileName,
                StartingClassId = GetActiveStartingClassId(),
                CollectedKeys = _db.GetCollectedKeys(),
                DefeatedBossIds = new HashSet<string>(_settings.DefeatedBossIds, StringComparer.OrdinalIgnoreCase),
                MovedNpcs = new Dictionary<string, string>(_settings.MovedNpcs, StringComparer.OrdinalIgnoreCase),
                PinnedLootIds = new List<int>(_settings.PinnedLootIds),
                RunStats = _runStats.Data
            });
        }

        private void SwitchToCharacterProfile(string charName, int knownClassId = 0)
        {
            if (string.IsNullOrWhiteSpace(charName) ||
                charName.Equals("-", StringComparison.Ordinal) ||
                charName.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                return;

            if (charName.Equals(_activeProfileName, StringComparison.OrdinalIgnoreCase))
            {
                if (knownClassId > 0 && _activeProfileClassId != knownClassId)
                {
                    _activeProfileClassId = knownClassId;
                    SaveCurrentProfile();
                    UpdateProgressRing();
                    RefreshList(true);
                }
                return;
            }

            if (!string.IsNullOrWhiteSpace(_activeProfileName))
                SaveCurrentProfile();

            _runStats.UseStandaloneFile = false;

            var profile = ProfileStore.Load(charName);
            if (profile != null)
            {
                _db.ApplyCollectedKeys(profile.CollectedKeys);
                _settings.DefeatedBossIds = new HashSet<string>(profile.DefeatedBossIds, StringComparer.OrdinalIgnoreCase);
                _settings.MovedNpcs = new Dictionary<string, string>(profile.MovedNpcs, StringComparer.OrdinalIgnoreCase);
                _settings.PinnedLootIds = new List<int>(profile.PinnedLootIds);
                _activeProfileClassId = knownClassId > 0 ? knownClassId : profile.StartingClassId;
                _runStats.LoadFromData(profile.RunStats);
            }
            else
            {
                _db.ApplyCollectedKeys(Array.Empty<string>());
                _settings.DefeatedBossIds.Clear();
                _settings.MovedNpcs.Clear();
                _settings.PinnedLootIds.Clear();
                _activeProfileClassId = knownClassId;
                _runStats.LoadFromData(new RunStatsData());
            }

            _settings.BackupDefeatedBossIds.Clear();
            _settings.BackupMovedNpcs.Clear();
            _activeProfileName = charName;
            _settings.Save();
            SaveCurrentProfile();

            UpdateUndoButtonState();
            if (_mode != BrowseMode.Area)
                LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov", (_cmbVendor.SelectedItem as VendorOption)?.Key);
            RefreshList(false);
            RefreshBossesTab(false);
            RefreshStatsTab();
            RefreshMiniHudLoot();
            UpdateMiniHudDisplay();
            UpdateProgressRing();
        }

        private void OnRamCharacterChanged(string charName)
        {
            if (this.IsDisposed) return;
            SwitchToCharacterProfile(charName);
        }

        private void OnSaveCharacterChanged(string charName)
        {
            if (this.IsDisposed) return;
            if (_settings.RamEnabled) return;
            SwitchToCharacterProfile(charName);
        }

        private void OnSl2SlotsDiscovered(IReadOnlyList<Sl2SlotInfo> slots)
        {
            if (this.IsDisposed || _cmbSl2Slot == null) return;
            _loadingSl2Slots = true;
            try
            {
                _cmbSl2Slot.Items.Clear();
                _cmbSl2Slot.Items.Add(new Sl2SlotOption("", "Auto (First Active Slot)"));
                int selIdx = 0;
                for (int i = 0; i < slots.Count; i++)
                {
                    var sl = slots[i];
                    _cmbSl2Slot.Items.Add(new Sl2SlotOption(sl.EntryName, $"{sl.CharName} ({sl.EntryName})"));
                    if (!string.IsNullOrWhiteSpace(_settings.Sl2PreferredSlot) &&
                        sl.EntryName.Equals(_settings.Sl2PreferredSlot, StringComparison.OrdinalIgnoreCase))
                        selIdx = i + 1;
                }
                _cmbSl2Slot.SelectedIndex = selIdx;
            }
            finally { _loadingSl2Slots = false; }
        }

        private static string NormalizeUniqueItemKey(string? name)
        {
            string s = (name ?? "").Trim().ToLowerInvariant().Replace('’', '\'');
            s = Regex.Replace(s, @"\s*\+\s*(\d+)", "+$1");
            s = Regex.Replace(s, @"\s*\(?x\d+\)?$", "");
            return s.Trim();
        }

        private static bool IsRingTrackedItem(LootItem x) =>
            IsUniqueCollectible(x) || IsMultiCollectibleTrackedRow(x);

        private void ToggleMissingAllView()
        {
            if (_activeTab != MainTab.Checklist)
            {
                _showingMissingAll = true;
                _progressRing.SetFilterActive(true);
                if (!string.IsNullOrEmpty(_txtSearch.Text)) _txtSearch.Text = "";
                SetMainTab(MainTab.Checklist);
                return;
            }
            _showingMissingAll = !_showingMissingAll;
            _progressRing.SetFilterActive(_showingMissingAll);
            if (_showingMissingAll && !string.IsNullOrEmpty(_txtSearch.Text)) _txtSearch.Text = "";
            RefreshList(false);
        }

        private void ExitMissingAllIfActive()
        {
            if (!_showingMissingAll) return;
            _showingMissingAll = false;
            _progressRing?.SetFilterActive(false);
        }

        private void UpdateProgressRing()
        {
            if (_progressRing == null) return;
            try
            {
                var allLoot = _db.GetAllLoot();
                var starterKeys = BuildStarterNormalizedKeys();

                var uniqueGroups = allLoot
                    .Where(IsUniqueCollectible)
                    .GroupBy(x => NormalizeUniqueItemKey(x.Name), StringComparer.OrdinalIgnoreCase)
                    .ToList();

                int uniqueDone = uniqueGroups.Count(g => g.Any(x => x.Collected) || starterKeys.Contains(g.Key));
                int uniqueTotal = uniqueGroups.Count;

                var multiRows = allLoot.Where(IsMultiCollectibleTrackedRow).ToList();
                int multiDone = multiRows.Count(x => x.Collected);
                int multiTotal = multiRows.Count;

                int done = uniqueDone + multiDone;
                int total = Math.Max(1, uniqueTotal + multiTotal);
                int bossesDone = BossCatalog.All.Count(b => _settings.DefeatedBossIds.Contains(b.Id));
                _progressRing.SetProgress(done, total, bossesDone, BossCatalog.All.Count);
            }
            catch { }
        }

        private void ApplyThemeToUi()
        {
            this.BackColor = Ds2Theme.BgCanvas;
            _contentHost.BackColor = Ds2Theme.BgCanvas;
            _tabChecklistPanel.BackColor = Ds2Theme.BgCanvas;
            _tabBossesPanel.BackColor = Ds2Theme.BgCanvas;
            _tabStatsPanel.BackColor = Ds2Theme.BgCanvas;
            _tabHudConfigPanel.BackColor = Ds2Theme.BgCanvas;
            _tabSettingsPanel.BackColor = Ds2Theme.BgCanvas;
            _statsSpacer.BackColor = Ds2Theme.BgCanvas;
            _statsSplit.BackColor = Ds2Theme.Border;

            _controlPanel.BackColor = Ds2Theme.BgSurface;
            _bossTopBar.BackColor = Ds2Theme.BgSurface;
            _statsTopCard.BackColor = Ds2Theme.BgSurface;
            _statusCard.BackColor = Color.FromArgb(190, Ds2Theme.BgSurface);
            _footerPanel.BackColor = Ds2Theme.BgSidebar;
            _lstPinnedItems.BackColor = Ds2Theme.BgCanvas;
            _trkHudOpacity.BackColor = Ds2Theme.BgSurface;

            foreach (var card in _surfaceCards) card.BackColor = Ds2Theme.BgSurface;

            _cmbArea.BackColor = Ds2Theme.BgInput;
            _cmbVendor.BackColor = Ds2Theme.BgInput;
            _txtSearch.BackColor = Ds2Theme.BgInput;
            _txtBossName.BackColor = Ds2Theme.BgInput;
            _cmbTheme.BackColor = Ds2Theme.BgInput;
            _cmbGamepad.BackColor = Ds2Theme.BgInput;
            _cmbSl2Slot.BackColor = Ds2Theme.BgInput;
            _btnSources.BackColor = Ds2Theme.BgInput;

            _lblTitleBrand.ForeColor = Ds2Theme.Accent;
            _lblBrand.ForeColor = Ds2Theme.Accent;
            _goldRule.BackColor = Ds2Theme.BorderAccent;
            _lblSideArea.ForeColor = Ds2Theme.Accent;

            Ds2Theme.StylePrimaryButton(_btnQuickHud, _miniHud?.Visible ?? _settings.HudVisible);
            Ds2Theme.StylePrimaryButton(_btnQuickPins, _miniHud?.IsPinsExpanded ?? _settings.HudPinsExpanded);
            UpdateMainTabButtons();
            UpdateModeButtons();
            UpdateBossFilterButtons();
            UpdateFilterPillsVisual();

            _lvLoot.RefreshTheme();
            _lvBosses.RefreshTheme();
            _lvAreaStats.RefreshTheme();
            _lvBossLog.RefreshTheme();
            _tabArCalcPanel?.RefreshTheme();
            _miniHud?.RefreshTheme();

            _titleBar.Invalidate(true);
            _sidebar.Invalidate(true);
            this.Invalidate(true);
        }

        private void SetMainTab(MainTab tab)
        {
            _activeTab = tab;
            _tabChecklistPanel.Visible = tab == MainTab.Checklist;
            _tabBossesPanel.Visible = tab == MainTab.Bosses;
            _tabArCalcPanel.Visible = tab == MainTab.Weapons || tab == MainTab.Spells;
            _tabStatsPanel.Visible = tab == MainTab.Character;
            _tabHudConfigPanel.Visible = tab == MainTab.MiniHud;
            _tabSettingsPanel.Visible = tab == MainTab.Settings;

            UpdateMainTabButtons();

            if (tab == MainTab.Bosses) RefreshBossesTab(true);
            else if (tab == MainTab.Weapons) { _tabArCalcPanel.SetSpellsMode(false); _tabArCalcPanel.RefreshView(); }
            else if (tab == MainTab.Spells) { _tabArCalcPanel.SetSpellsMode(true); _tabArCalcPanel.RefreshView(); }
            else if (tab == MainTab.Character) { EnsureStatsSplitAndColumns(); RefreshStatsTab(); }
            else if (tab == MainTab.MiniHud) RefreshHudConfigTab();
            else if (tab == MainTab.Settings) RefreshSettingsTab();
            else RefreshList(true);
        }

        private void UpdateMainTabButtons()
        {
            foreach (var kv in _navButtons)
            {
                bool active = kv.Key == _activeTab;
                kv.Value.BackColor = active ? Color.FromArgb(195, Ds2Theme.BgSurface) : Color.Transparent;
                kv.Value.ForeColor = active ? Ds2Theme.Accent : Ds2Theme.TextMuted;
                kv.Value.Invalidate();
            }
        }

        // =====================================================================
        // CHECKLIST TAB
        // =====================================================================
        private void BuildChecklistTab()
        {
            _controlPanel = new Panel { Dock = DockStyle.Top, Height = 108, BackColor = Ds2Theme.BgSurface };
            _controlPanel.Resize += (_, _) => LayoutControlPanel();
            _controlPanel.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _controlPanel.Height - 1, _controlPanel.Width, _controlPanel.Height - 1); };

            _cmbArea = new ComboBox { Font = _normalFont };
            Ds2Theme.StyleCombo(_cmbArea, Ds2Theme.TextPrimary);
            _cmbArea.SelectedIndexChanged += (_, _) =>
            {
                if (_mode == BrowseMode.Area && !_isAutoSwitchingArea)
                {
                    ExitMissingAllIfActive();
                    UpdateChecklistAreaWeakness();
                    RefreshList(false);
                }
            };

            _cmbVendor = new ComboBox { Font = _normalFont, Visible = false };
            Ds2Theme.StyleCombo(_cmbVendor, Ds2Theme.Gold);
            _cmbVendor.SelectedIndexChanged += (_, _) =>
            {
                if (_mode != BrowseMode.Area && !_isLoadingVendorDropdown)
                {
                    ExitMissingAllIfActive();
                    RefreshList(false);
                }
            };

            _lblAreaWeakChip = new Label
            {
                AutoSize = false,
                ForeColor = Ds2Theme.Info,
                BackColor = Color.FromArgb(22, 30, 44),
                Font = new Font("Segoe UI", 7.9f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Height = 25,
                Width = 152,
                Text = ""
            };

            _btnModeArea = CreateModeButton("Area", () => SetBrowseMode(BrowseMode.Area));
            _btnModeNpc = CreateModeButton("NPC", () => SetBrowseMode(BrowseMode.NPC));
            _btnModeCov = CreateModeButton("Cov", () => SetBrowseMode(BrowseMode.Cov));
            _modeDivider = new Panel { Size = new Size(1, 20), BackColor = Ds2Theme.Border };

            _btnUndo = new Button { Text = "Undo", Font = new Font("Segoe UI", 8.0f, FontStyle.Bold), Size = new Size(48, 25) };
            Ds2Theme.StyleActionButton(_btnUndo, Ds2Theme.Info, subtle: true);
            _btnUndo.Click += BtnUndo_Click;

            _btnReset = new Button { Text = "Reset", Font = new Font("Segoe UI", 8.0f, FontStyle.Bold), Size = new Size(52, 25) };
            Ds2Theme.StyleActionButton(_btnReset, Ds2Theme.Danger, subtle: true);
            _btnReset.Click += BtnReset_Click;

            string pillTip = "Left-click: Toggle  |  Right-click: Show ONLY this category";
            _btnCatImp = CreatePillButton("★ Imp", 52, "Show ONLY Important items", () => { _settings.ImportantOnly = !_settings.ImportantOnly; _settings.Save(); UpdateFilterPillsVisual(); RefreshList(false); }, null);
            _btnCatKey = CreatePillButton("Key", 44, pillTip, () => ToggleCategory(LootCategory.Key), () => IsolateCategory(LootCategory.Key));
            _btnCatSpells = CreatePillButton("Spells", 54, pillTip, () => ToggleCategory(LootCategory.Spells), () => IsolateCategory(LootCategory.Spells));
            _btnCatRings = CreatePillButton("Rings", 50, pillTip, () => ToggleCategory(LootCategory.Rings), () => IsolateCategory(LootCategory.Rings));
            _btnCatWeapons = CreatePillButton("Weapons", 66, pillTip, () => ToggleCategory(LootCategory.Weapons), () => IsolateCategory(LootCategory.Weapons));
            _btnCatArmor = CreatePillButton("Armor", 52, pillTip, () => ToggleCategory(LootCategory.Armor), () => IsolateCategory(LootCategory.Armor));
            _btnCatUpgrades = CreatePillButton("Upgrades", 68, pillTip, () => ToggleCategory(LootCategory.Upgrades), () => IsolateCategory(LootCategory.Upgrades));
            _btnCatCons = CreatePillButton("Cons", 48, pillTip, () => ToggleCategory(LootCategory.Cons), () => IsolateCategory(LootCategory.Cons));

            BuildSourcesMenu();
            _btnSources = new Button { Text = "Src 5/5 ▾", ForeColor = Ds2Theme.TextPrimary, BackColor = Ds2Theme.BgInput, FlatStyle = FlatStyle.Flat, Font = _pillFont, Size = new Size(76, 24), Cursor = Cursors.Hand };
            _btnSources.FlatAppearance.BorderColor = Ds2Theme.Border;
            _btnSources.Click += (_, _) => _sourcesMenu.Show(_btnSources, new Point(0, _btnSources.Height));

            _btnNgPlus = CreatePillButton("NG+", 52, "Show or hide NG+ items", () => { _settings.ShowNgPlus = !_settings.ShowNgPlus; _settings.Save(); UpdateFilterPillsVisual(); RefreshList(true); }, null);
            _btnHideDone = CreatePillButton("Hide Done", 82, "Hide collected and already-owned items", () => { _settings.HideDone = !_settings.HideDone; _settings.Save(); UpdateFilterPillsVisual(); RefreshList(true); }, null);

            _lblSearch = new Label { Text = "Search:", ForeColor = Ds2Theme.TextMuted, Font = _filterFont, AutoSize = true };
            _txtSearch = new TextBox { Font = _normalFont, PlaceholderText = "Search all areas (e.g. zweihander, flynn, dark orb)..." };
            Ds2Theme.StyleTextBox(_txtSearch);
            _txtSearch.TextChanged += (_, _) => { if (!string.IsNullOrWhiteSpace(_txtSearch.Text)) ExitMissingAllIfActive(); RefreshList(false); };
            _txtSearch.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; _txtSearch.Clear(); } };

            _btnClearSearch = new Button { Text = "Clear", Font = new Font("Segoe UI", 8.2f), Size = new Size(52, 24) };
            Ds2Theme.StyleActionButton(_btnClearSearch, Ds2Theme.TextMuted, subtle: true);
            _btnClearSearch.Click += (_, _) => _txtSearch.Clear();

            _lblSearchCount = new Label { Text = "", ForeColor = Ds2Theme.Gold, Font = new Font("Segoe UI", 8.2f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, Size = new Size(76, 22) };

            _controlPanel.Controls.AddRange(new Control[]
            {
                _cmbArea, _cmbVendor, _lblAreaWeakChip, _btnModeArea, _btnModeNpc, _btnModeCov, _modeDivider, _btnUndo, _btnReset,
                _btnCatImp, _btnCatKey, _btnCatSpells, _btnCatRings, _btnCatWeapons, _btnCatArmor, _btnCatUpgrades, _btnCatCons,
                _btnSources, _btnNgPlus, _btnHideDone,
                _lblSearch, _txtSearch, _btnClearSearch, _lblSearchCount
            });

            _lvLoot = new LootListView { Dock = DockStyle.Fill };
            _lvLoot.Columns.Add("Cat", 88);
            _lvLoot.Columns.Add("Item", 300);
            _lvLoot.Columns.Add("Location / Source", 460);
            _lvLoot.SizeChanged += (_, _) => ResizeLootColumns();
            _lvLoot.LootCheckToggled += OnLootCheckToggled;
            _lvLoot.FolderToggled += OnLootFolderToggled;
            _lvLoot.ItemRightClicked += OnLootRightClicked;

            _tabChecklistPanel.Controls.Add(_lvLoot);
            _tabChecklistPanel.Controls.Add(_controlPanel);
        }

        private void OnLootCheckToggled(LootItem loot, bool isCollected)
        {
            loot.Collected = isCollected;
            _db.SetCollected(loot.Id, isCollected);
            SaveCurrentProfile();
            RefreshMiniHudLoot();
            UpdateProgressRing();
            if (_mode != BrowseMode.Area) LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov", (_cmbVendor.SelectedItem as VendorOption)?.Key);
            RefreshList(true);
        }

        private void OnLootFolderToggled(object tag)
        {
            if (tag is NpcFolderTag npcFolder) { if (!_expandedNpcFolders.Add(npcFolder.VendorKey)) _expandedNpcFolders.Remove(npcFolder.VendorKey); RefreshList(true); }
            else if (tag is MultiFolderTag multiFolder) { if (!_expandedMultiFolders.Add(multiFolder.FolderKey)) _expandedMultiFolders.Remove(multiFolder.FolderKey); RefreshList(true); }
            else if (tag is InfoBannerTag ib && ib.Key == "missing_all") { ExitMissingAllIfActive(); RefreshList(false); }
        }

        private void OnLootRightClicked(object tag, Point loc)
        {
            if (tag is NpcFolderTag rightNpc) ShowMoveNpcMenu(rightNpc.VendorName, loc);
            else if (tag is LootRowMeta meta) ShowLootItemMenu(meta.Item, loc);
        }

        private void UpdateChecklistAreaWeakness()
        {
            if (_mode != BrowseMode.Area || _cmbArea.SelectedItem == null) { _lblAreaWeakChip.Visible = false; return; }
            string area = _cmbArea.SelectedItem.ToString() ?? "";
            var (weak, tip) = AreaWeaknessCatalog.Lookup(area);
            if (weak == "-") _lblAreaWeakChip.Visible = false;
            else
            {
                _lblAreaWeakChip.Visible = true;
                _lblAreaWeakChip.Text = $"Weak: {weak}";
                _toolTip.SetToolTip(_lblAreaWeakChip, string.IsNullOrEmpty(tip) ? $"Recommended (#1 first): {weak}" : tip);
            }
            LayoutControlPanel();
        }

        private void BuildSourcesMenu()
        {
            _sourcesMenu = new ContextMenuStrip { BackColor = Ds2Theme.BgSurface, ForeColor = Ds2Theme.TextPrimary };
            _miSrcWorld = new ToolStripMenuItem("World") { Checked = _settings.SrcWorld, CheckOnClick = true };
            _miSrcNpc = new ToolStripMenuItem("NPC / Shop") { Checked = _settings.SrcNpc, CheckOnClick = true };
            _miSrcDrop = new ToolStripMenuItem("Enemy Drops") { Checked = _settings.SrcDrop, CheckOnClick = true };
            _miSrcBoss = new ToolStripMenuItem("Boss Trades") { Checked = _settings.SrcBoss, CheckOnClick = true };
            _miSrcCov = new ToolStripMenuItem("Covenant") { Checked = _settings.SrcCov, CheckOnClick = true };

            EventHandler onSrcChanged = (_, _) =>
            {
                _settings.SrcWorld = _miSrcWorld.Checked; _settings.SrcNpc = _miSrcNpc.Checked;
                _settings.SrcDrop = _miSrcDrop.Checked; _settings.SrcBoss = _miSrcBoss.Checked; _settings.SrcCov = _miSrcCov.Checked;
                _settings.Save(); UpdateFilterPillsVisual(); RefreshList(false);
            };
            foreach (var mi in new[] { _miSrcWorld, _miSrcNpc, _miSrcDrop, _miSrcBoss, _miSrcCov }) mi.CheckedChanged += onSrcChanged;

            var miAll = new ToolStripMenuItem("Select All Sources");
            miAll.Click += (_, _) => _miSrcWorld.Checked = _miSrcNpc.Checked = _miSrcDrop.Checked = _miSrcBoss.Checked = _miSrcCov.Checked = true;
            _sourcesMenu.Closing += (_, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };
            _sourcesMenu.Items.AddRange(new ToolStripItem[] { _miSrcWorld, _miSrcNpc, _miSrcDrop, _miSrcBoss, _miSrcCov, new ToolStripSeparator(), miAll });
        }

        private void LayoutControlPanel()
        {
            if (_controlPanel == null) return;
            int w = _controlPanel.ClientSize.Width;
            const int pad = 10;

            _btnReset.Location = new Point(w - pad - _btnReset.Width, 9);
            _btnUndo.Location = new Point(_btnReset.Left - 4 - _btnUndo.Width, 9);
            _modeDivider.Location = new Point(_btnUndo.Left - 8, 12);

            const int modeW = 50;
            _btnModeCov.Location = new Point(_modeDivider.Left - 8 - modeW, 9);
            _btnModeNpc.Location = new Point(_btnModeCov.Left - 4 - modeW, 9);
            _btnModeArea.Location = new Point(_btnModeNpc.Left - 4 - modeW, 9);

            int maxLeftSpace = Math.Max(140, _btnModeArea.Left - 12 - pad);
            int areaW = Math.Min(256, _lblAreaWeakChip.Visible ? Math.Max(150, maxLeftSpace - _lblAreaWeakChip.Width - 8) : maxLeftSpace);
            _cmbArea.Location = new Point(pad, 9);
            _cmbArea.Width = areaW;
            _cmbVendor.Location = new Point(pad, 9);
            _cmbVendor.Width = Math.Min(320, maxLeftSpace);
            if (_lblAreaWeakChip.Visible) _lblAreaWeakChip.Location = new Point(_cmbArea.Right + 8, 9);

            var catPills = new[] { _btnCatImp, _btnCatKey, _btnCatSpells, _btnCatRings, _btnCatWeapons, _btnCatArmor, _btnCatUpgrades, _btnCatCons };
            var utilPills = new[] { _btnSources, _btnNgPlus, _btnHideDone };

            int x = pad;
            foreach (var b in catPills) { b.Width = MeasureButtonWidth(b, padX: 20); b.Location = new Point(x, 42); x += b.Width + 5; }

            int rx = w - pad;
            for (int i = utilPills.Length - 1; i >= 0; i--)
            {
                string sample = i == 0 ? "Src 5/5 ▾" : (i == 1 ? "NG+" : "Hide Done");
                utilPills[i].Width = Math.Max(i == 1 ? 50 : 0, MeasureButtonWidth(utilPills[i], sample, padX: 20));
                rx -= utilPills[i].Width; utilPills[i].Location = new Point(rx, 42); rx -= 5;
            }

            _lblSearch.Location = new Point(pad, 77);
            _lblSearchCount.Location = new Point(w - pad - _lblSearchCount.Width, 74);
            _btnClearSearch.Location = new Point(_lblSearchCount.Left - 6 - _btnClearSearch.Width, 73);
            int searchLeft = _lblSearch.Right + 6;
            _txtSearch.Location = new Point(searchLeft, 73);
            _txtSearch.Width = Math.Max(140, _btnClearSearch.Left - 6 - searchLeft);
        }

        // =====================================================================
        // BOSSES TAB
        // =====================================================================
        private void BuildBossesTab()
        {
            _bossTopBar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Ds2Theme.BgSurface };
            _bossTopBar.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _bossTopBar.Height - 1, _bossTopBar.Width, _bossTopBar.Height - 1); };

            _btnBossAll = CreateSmallBtn("All (41)", 10, 8, 70, (_, _) => { _bossFilter = BossFilterMode.All; UpdateBossFilterButtons(); RefreshBossesTab(false); });
            _btnBossBase = CreateSmallBtn("Base (32)", 84, 8, 76, (_, _) => { _bossFilter = BossFilterMode.Base; UpdateBossFilterButtons(); RefreshBossesTab(false); });
            _btnBossDlc = CreateSmallBtn("DLC (9)", 164, 8, 66, (_, _) => { _bossFilter = BossFilterMode.Dlc; UpdateBossFilterButtons(); RefreshBossesTab(false); });

            _chkHideKilled = new CheckBox { Text = "Hide Defeated", ForeColor = Ds2Theme.Info, Font = _filterFont, AutoSize = true, Location = new Point(246, 11), Checked = _settings.HideKilledBosses, Cursor = Cursors.Hand };
            _chkHideKilled.CheckedChanged += (_, _) => { _settings.HideKilledBosses = _chkHideKilled.Checked; _settings.Save(); RefreshBossesTab(true); };

            _lblBossProgress = new Label { ForeColor = Ds2Theme.Gold, Font = new Font("Georgia", 9.5f, FontStyle.Bold), AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(580, 11), Text = "0 / 41 Defeated" };

            _bossTopBar.Controls.AddRange(new Control[] { _btnBossAll, _btnBossBase, _btnBossDlc, _chkHideKilled, _lblBossProgress });
            _bossTopBar.Resize += (_, _) => _lblBossProgress.Location = new Point(_bossTopBar.ClientSize.Width - _lblBossProgress.Width - 14, 11);

            _lvBosses = new BossListView { Dock = DockStyle.Fill };
            _lvBosses.Columns.Add("Boss (Click ▸ for Soul Trades)", 250);
            _lvBosses.Columns.Add("Area", 190);
            _lvBosses.Columns.Add("NG HP", 68);
            _lvBosses.Columns.Add("Souls", 74);
            _lvBosses.Columns.Add("Run / Soul Info", 230);
            _lvBosses.SizeChanged += (_, _) => ResizeBossColumns();

            _lvBosses.SectionExpandToggled += (sec, clickedIdx) =>
            {
                int visualOffset = Math.Max(0, clickedIdx - _lvBosses.GetTopIndex());
                if (!_collapsedBossSections.Add(sec)) _collapsedBossSections.Remove(sec);
                RefreshBossesTab(preserveScroll: true, anchorSection: sec, anchorVisualOffset: visualOffset);
            };
            _lvBosses.BossDefeatedToggled += (def, isDefeated) =>
            {
                if (isDefeated) _settings.DefeatedBossIds.Add(def.Id);
                else _settings.DefeatedBossIds.Remove(def.Id);
                _settings.Save();
                SaveCurrentProfile();
                UpdateProgressRing();
                RefreshBossesTab(true);
            };
            _lvBosses.BossExpandToggled += (def, clickedIdx) =>
            {
                int visualOffset = Math.Max(0, clickedIdx - _lvBosses.GetTopIndex());
                if (!_expandedBossIds.Add(def.Id)) _expandedBossIds.Remove(def.Id);
                RefreshBossesTab(preserveScroll: true, anchorBossId: def.Id, anchorVisualOffset: visualOffset);
            };
            _lvBosses.BossTradeToggled += (dbItem, isOwned) =>
            {
                dbItem.Collected = isOwned; _db.SetCollected(dbItem.Id, isOwned);
                SaveCurrentProfile();
                RefreshMiniHudLoot(); UpdateProgressRing(); RefreshBossesTab(true);
            };

            _tabBossesPanel.Controls.Add(_lvBosses);
            _tabBossesPanel.Controls.Add(_bossTopBar);
            UpdateBossFilterButtons();
        }

        // =====================================================================
        // CHARACTER TAB (REAL FLYNN RING CHECK + CLEAN SAVE-FILE MODE)
        // =====================================================================
        private void BuildStatsTab()
        {
            _statsTopCard = new Panel { Dock = DockStyle.Top, Height = 162, BackColor = Ds2Theme.BgSurface };
            _statsTopCard.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, _statsTopCard.Width - 1, _statsTopCard.Height - 1); };

            _lblCharSummary = new Label { Location = new Point(14, 10), AutoSize = true, ForeColor = Ds2Theme.Gold, Font = new Font("Georgia", 10.0f, FontStyle.Bold), Text = "Waiting for DarkSoulsII.exe..." };
            _lblBuildStats = new Label { Location = new Point(14, 34), AutoSize = true, ForeColor = Ds2Theme.TextPrimary, Font = new Font("Consolas", 8.9f), Text = "Stats: -  |  Agility: -  |  Flynn: -" };
            _lblMapTelemetry = new Label { Location = new Point(14, 56), AutoSize = true, ForeColor = Ds2Theme.Info, Font = new Font("Consolas", 8.4f), Text = "Location / Soul Memory Matchmaking: -" };
            _lblCounters = new Label { Location = new Point(14, 84), AutoSize = true, ForeColor = Ds2Theme.GoldSoft, Font = new Font("Segoe UI", 9.3f, FontStyle.Bold), Text = "Total Deaths: 0   |   Total Hits: 0" };

            var btnExport = CreateSmallBtn("Export Run (.txt)", 470, 80, 114, (_, _) => ExportRunTxt());
            var btnResetStats = CreateSmallBtn("Reset Counters", 590, 80, 106, (_, _) => ResetRunStats());
            Ds2Theme.StyleActionButton(btnResetStats, Ds2Theme.Danger, subtle: true);
            _statsTopCard.Resize += (_, _) =>
            {
                btnResetStats.Location = new Point(_statsTopCard.ClientSize.Width - btnResetStats.Width - 14, 80);
                btnExport.Location = new Point(btnResetStats.Left - btnExport.Width - 6, 80);
            };

            var lblBoss = new Label { Text = "Boss Timer:", ForeColor = Ds2Theme.TextMuted, Font = _filterFont, AutoSize = true, Location = new Point(14, 126) };
            _txtBossName = new TextBox { Font = new Font("Segoe UI", 8.8f), Location = new Point(84, 123), Width = 190, PlaceholderText = "Auto-detected (or type boss)" };
            Ds2Theme.StyleTextBox(_txtBossName);

            _btnBossStart = CreateSmallBtn("Start Attempt", 280, 122, 94, (_, _) => StartBossManual());
            Ds2Theme.StyleActionButton(_btnBossStart, Ds2Theme.Gold, subtle: true);

            _btnBossKill = CreateSmallBtn("Boss Killed", 380, 122, 96, (_, _) => CompleteBossKill());
            Ds2Theme.StyleActionButton(_btnBossKill, Ds2Theme.Success, subtle: true);

            _btnBossCancel = CreateSmallBtn("Cancel", 482, 122, 62, (_, _) => CancelBossAttempt());
            _lblBossLive = new Label { Location = new Point(552, 125), AutoSize = true, ForeColor = Ds2Theme.TextDim, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold), Text = "Auto-Boss Ready" };

            _statsTopCard.Controls.AddRange(new Control[]
            {
                _lblCharSummary, _lblBuildStats, _lblMapTelemetry, _lblCounters, btnExport, btnResetStats,
                lblBoss, _txtBossName, _btnBossStart, _btnBossKill, _btnBossCancel, _lblBossLive
            });

            _statsSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, BackColor = Ds2Theme.Border, SplitterWidth = 4 };
            _statsSplit.SizeChanged += (_, _) => EnsureStatsSplitAndColumns();

            _lvAreaStats = new DarkDetailsListView(Ds2Theme.TextPrimary) { Dock = DockStyle.Fill };
            _lvAreaStats.Columns.Add("Area", 200); _lvAreaStats.Columns.Add("Deaths", 68); _lvAreaStats.Columns.Add("Hits", 68);
            _lvAreaStats.SizeChanged += (_, _) => ResizeStatsColumns();

            _lvBossLog = new DarkDetailsListView(Ds2Theme.Gold) { Dock = DockStyle.Fill };
            _lvBossLog.Columns.Add("Boss", 160); _lvBossLog.Columns.Add("HP", 62); _lvBossLog.Columns.Add("Att", 44);
            _lvBossLog.Columns.Add("Hits", 48); _lvBossLog.Columns.Add("Time", 64);
            _lvBossLog.SizeChanged += (_, _) => ResizeStatsColumns();

            _statsSplit.Panel1.Controls.Add(_lvAreaStats);
            _statsSplit.Panel2.Controls.Add(_lvBossLog);

            _statsSpacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Ds2Theme.BgCanvas };
            _tabStatsPanel.Controls.Add(_statsSplit);
            _tabStatsPanel.Controls.Add(_statsSpacer);
            _tabStatsPanel.Controls.Add(_statsTopCard);
        }

        // =====================================================================
        // MINI-HUD CONFIG TAB (CLICK-THROUGH BY DEFAULT + MOVE HUD TOGGLE)
        // =====================================================================
        private void BuildMiniHudTab()
        {
            var lblTitle = new Label { Text = "In-Game Mini-HUD", ForeColor = Ds2Theme.Gold, Font = new Font("Georgia", 13.0f, FontStyle.Bold), Location = new Point(16, 12), AutoSize = true };
            var lblDesc = new Label { Text = "Click-through by default so mouse controls never snag. Toggle Move HUD below whenever you want to reposition it.", ForeColor = Ds2Theme.TextMuted, Font = new Font("Segoe UI", 8.6f), Location = new Point(18, 38), AutoSize = true };

            var card1 = MakeSectionCard("Display & Positioning", 16, 68, 720, 146);
            _chkHudVisible = MakeSettingsCheck("Show Mini-HUD (F10)", 16, 36, Ds2Theme.Gold);
            _chkHudVisible.CheckedChanged += (_, _) => { if (!_loadingHudSettingsUi && _miniHud != null && !_miniHud.IsDisposed) { if (_chkHudVisible.Checked) _miniHud.Show(); else _miniHud.Hide(); } };

            _chkHudMoveMode = MakeSettingsCheck("Move HUD (Unlock Dragging — Uncheck for Click-Through)", 210, 36, Ds2Theme.Info);
            _chkHudMoveMode.CheckedChanged += (_, _) => { if (!_loadingHudSettingsUi) _miniHud?.SetLocked(!_chkHudMoveMode.Checked); };

            _chkHudPinsExpanded = MakeSettingsCheck("Pinned Drawer Expanded (also toggleable from Sidebar → Pins)", 16, 64, Ds2Theme.Success);
            _chkHudPinsExpanded.CheckedChanged += (_, _) => { if (!_loadingHudSettingsUi && _miniHud != null && _miniHud.IsPinsExpanded != _chkHudPinsExpanded.Checked) _miniHud.TogglePinnedDrawer(); };

            var lblOp = new Label { Text = "Opacity:", ForeColor = Ds2Theme.TextPrimary, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold), Location = new Point(16, 102), AutoSize = true };
            _trkHudOpacity = new TrackBar { Minimum = 40, Maximum = 98, TickFrequency = 10, Value = _settings.HudOpacity, Location = new Point(84, 96), Size = new Size(240, 34), BackColor = Ds2Theme.BgSurface };
            _lblHudOpacityVal = new Label { Text = $"{_settings.HudOpacity}%", ForeColor = Ds2Theme.Gold, Font = new Font("Consolas", 9.0f, FontStyle.Bold), Location = new Point(332, 102), AutoSize = true };
            _trkHudOpacity.Scroll += (_, _) => { _settings.HudOpacity = _trkHudOpacity.Value; _lblHudOpacityVal.Text = $"{_settings.HudOpacity}%"; _settings.Save(); _miniHud?.ApplyConfig(_settings); };
            card1.Controls.AddRange(new Control[] { _chkHudVisible, _chkHudMoveMode, _chkHudPinsExpanded, lblOp, _trkHudOpacity, _lblHudOpacityVal });

            var card2 = MakeSectionCard("HUD Blocks & Pin Behavior", 16, 226, 720, 108);
            _chkHudCounters = MakeSettingsCheck("Top Strip: Deaths / Hits & Boss Timer", 16, 36, Ds2Theme.TextPrimary);
            _chkHudAreaCard = MakeSettingsCheck("Lower Card: Current Area & Weakness", 310, 36, Ds2Theme.TextPrimary);
            _chkHudPinned = MakeSettingsCheck("Lower Card: Collapsible Pinned List", 16, 68, Ds2Theme.Gold);
            _chkHudAutoRemove = MakeSettingsCheck("Auto-remove collected pins (unchecked = keep with ✓)", 310, 68, Ds2Theme.TextMuted);

            EventHandler onHudCfg = (_, _) => SaveAndApplyHudConfig();
            foreach (var cb in new[] { _chkHudCounters, _chkHudAreaCard, _chkHudPinned, _chkHudAutoRemove }) cb.CheckedChanged += onHudCfg;
            card2.Controls.AddRange(new Control[] { _chkHudCounters, _chkHudAreaCard, _chkHudPinned, _chkHudAutoRemove });

            var card3 = MakeSectionCard("Pinned Items (Right-click any item in Checklist to Pin)", 16, 346, 720, 200);
            _lstPinnedItems = new ListBox { Location = new Point(16, 36), Size = new Size(540, 148), BackColor = Ds2Theme.BgCanvas, ForeColor = Ds2Theme.TextPrimary, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 8.9f) };

            var btnUnpinSel = new Button { Text = "Unpin Selected", Location = new Point(570, 36), Size = new Size(134, 28), Font = new Font("Segoe UI", 8.4f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnUnpinSel, Ds2Theme.Gold, subtle: true);
            btnUnpinSel.Click += (_, _) => { if (_lstPinnedItems.SelectedItem is PinnedListEntry entry) { _settings.PinnedLootIds.Remove(entry.Id); _settings.Save(); SaveCurrentProfile(); RefreshHudConfigTab(); RefreshMiniHudLoot(); RefreshList(true); } };

            var btnClearDone = new Button { Text = "Clear Collected", Location = new Point(570, 72), Size = new Size(134, 28), Font = new Font("Segoe UI", 8.4f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnClearDone, Ds2Theme.Success, subtle: true);
            btnClearDone.Click += (_, _) => ClearCollectedPinnedItems();

            var btnClearAll = new Button { Text = "Clear All Pins", Location = new Point(570, 108), Size = new Size(134, 28), Font = new Font("Segoe UI", 8.4f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnClearAll, Ds2Theme.Danger, subtle: true);
            btnClearAll.Click += (_, _) => ClearAllPinnedItems();

            card3.Controls.AddRange(new Control[] { _lstPinnedItems, btnUnpinSel, btnClearDone, btnClearAll });
            _tabHudConfigPanel.Controls.AddRange(new Control[] { lblTitle, lblDesc, card1, card2, card3 });
        }

        private void RefreshHudConfigTab()
        {
            _loadingHudSettingsUi = true;
            try
            {
                _chkHudVisible.Checked = _miniHud != null && !_miniHud.IsDisposed ? _miniHud.Visible : _settings.HudVisible;
                bool locked = _miniHud != null && !_miniHud.IsDisposed ? _miniHud.IsHudLocked : _settings.HudLocked;
                _chkHudMoveMode.Checked = !locked;
                _chkHudPinsExpanded.Checked = _miniHud != null && !_miniHud.IsDisposed ? _miniHud.IsPinsExpanded : _settings.HudPinsExpanded;
                _trkHudOpacity.Value = Math.Clamp(_settings.HudOpacity, 40, 98);
                _lblHudOpacityVal.Text = $"{_settings.HudOpacity}%";

                _chkHudCounters.Checked = _settings.HudShowCounters;
                _chkHudAreaCard.Checked = _settings.HudShowAreaCard;
                _chkHudPinned.Checked = _settings.HudShowPinned;
                _chkHudAutoRemove.Checked = _settings.HudAutoRemoveCollectedPins;

                _lstPinnedItems.Items.Clear();
                if (_settings.PinnedLootIds.Count > 0)
                {
                    var all = _db.GetAllLoot().ToDictionary(x => x.Id);
                    foreach (int id in _settings.PinnedLootIds)
                        if (all.TryGetValue(id, out var item))
                            _lstPinnedItems.Items.Add(new PinnedListEntry(id, $"{(item.Collected ? "✓ [Done] " : "• ")}{item.Name}  —  {GetEffectiveArea(item)} ({item.Source})"));
                }
                if (_lstPinnedItems.Items.Count == 0) _lstPinnedItems.Items.Add("No pinned items yet. Right-click any item in Checklist to pin it.");
            }
            finally { _loadingHudSettingsUi = false; }
        }

        private void SaveAndApplyHudConfig()
        {
            if (_loadingHudSettingsUi) return;
            _settings.HudShowCounters = _chkHudCounters.Checked;
            _settings.HudShowAreaCard = _chkHudAreaCard.Checked;
            _settings.HudShowPinned = _chkHudPinned.Checked;
            _settings.HudAutoRemoveCollectedPins = _chkHudAutoRemove.Checked;
            _settings.Save();
            _miniHud?.ApplyConfig(_settings);
            RefreshMiniHudLoot();
        }

        // =====================================================================
        // SETTINGS TAB
        // =====================================================================
        private void BuildSettingsTab()
        {
            var lblTitle = new Label { Text = "Settings & Appearance", ForeColor = Ds2Theme.Gold, Font = new Font("Georgia", 13.0f, FontStyle.Bold), Location = new Point(16, 12), AutoSize = true };

            var card1 = MakeSectionCard("Theme, Tracking & Window", 16, 52, 720, 186);

            var lblTheme = new Label { Text = "Theme:", ForeColor = Ds2Theme.TextPrimary, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold), Location = new Point(16, 38), AutoSize = true };
            _cmbTheme = new ComboBox { Location = new Point(82, 34), Width = 216, Font = new Font("Segoe UI", 8.6f) };
            Ds2Theme.StyleCombo(_cmbTheme, Ds2Theme.Gold);
            foreach (AppThemeId tid in Enum.GetValues<AppThemeId>()) _cmbTheme.Items.Add(Ds2Theme.GetThemeLabel(tid));
            _cmbTheme.SelectedIndex = Math.Clamp((int)_settings.Theme, 0, _cmbTheme.Items.Count - 1);
            _cmbTheme.SelectedIndexChanged += (_, _) =>
            {
                _settings.Theme = (AppThemeId)_cmbTheme.SelectedIndex;
                _settings.Save();
                Ds2Theme.ApplyTheme(_settings.Theme);
                ApplyThemeToUi();
            };

            var btnColors = new Button { Text = "Checklist Category Colors...", Location = new Point(316, 33), Size = new Size(194, 26), Font = new Font("Segoe UI", 8.3f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnColors, Ds2Theme.Gold, subtle: true);
            btnColors.Click += (_, _) => OpenColorSettings();

            _chkLiveSync = MakeSettingsCheck("Live Sync (Read-Only Memory Tracking — Recommended)", 16, 74, Ds2Theme.Success);
            _chkLiveSync.Checked = _settings.RamEnabled;
            _chkLiveSync.CheckedChanged += (_, _) =>
            {
                _settings.RamEnabled = _chkLiveSync.Checked;
                _settings.Save();
                if (_ramWatcher != null) _ramWatcher.Enabled = _chkLiveSync.Checked;
                if (_saveWatcher != null) _saveWatcher.AutoEnabled = !_chkLiveSync.Checked;
                _tabArCalcPanel?.SetRamEnabled(_chkLiveSync.Checked);
                if (!_chkLiveSync.Checked)
                {
                    _lblFooterBar.ForeColor = _lastSaveStatus?.Ok == true ? Ds2Theme.Gold : Ds2Theme.TextMuted;
                    _lblFooterBar.Text = _lastSaveStatus?.Ok == true ? _lastSaveStatus.Message : "Save File Mode (.sl2) — Live Sync is OFF";
                }
                else
                {
                    _lblFooterBar.ForeColor = Ds2Theme.TextMuted;
                    _lblFooterBar.Text = "Live Sync ON — Waiting for DarkSoulsII.exe...";
                }
                UpdateSidebarStatus();
                UpdateLiveStatsLabels();
            };

            var lblSafe = new Label { Text = "Strictly read-only (PROCESS_VM_READ). Zero memory writes, zero DLL injection — same method as LiveSplit.", ForeColor = Ds2Theme.TextMuted, Font = new Font("Segoe UI", 7.9f), Location = new Point(36, 96), AutoSize = true };

            _chkTopMost = MakeSettingsCheck("Keep Main Window Always on Top", 16, 122, Ds2Theme.TextPrimary);
            _chkTopMost.Checked = _settings.TopMostPin;
            _chkTopMost.CheckedChanged += (_, _) => { this.TopMost = _chkTopMost.Checked; _settings.TopMostPin = _chkTopMost.Checked; _settings.Save(); };

            var lblGp = new Label { Text = "Gamepad Toggle (Bring to Front / Hide):", ForeColor = Ds2Theme.TextPrimary, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Location = new Point(16, 152), AutoSize = true };
            _cmbGamepad = new ComboBox { Location = new Point(260, 148), Width = 166, Font = new Font("Segoe UI", 8.5f) };
            Ds2Theme.StyleCombo(_cmbGamepad, Ds2Theme.Gold);
            _cmbGamepad.Items.AddRange(new object[] { "Off", "L3 + R3 (Instant)", "Back + R3" });
            _cmbGamepad.SelectedIndex = (int)_settings.GamepadToggle;
            _cmbGamepad.SelectedIndexChanged += (_, _) => { _settings.GamepadToggle = (GamepadToggleMode)_cmbGamepad.SelectedIndex; _settings.Save(); if (_gamepadWatcher != null) _gamepadWatcher.Mode = _settings.GamepadToggle; };

            card1.Controls.AddRange(new Control[] { lblTheme, _cmbTheme, btnColors, _chkLiveSync, lblSafe, _chkTopMost, lblGp, _cmbGamepad });

            var card2 = MakeSectionCard("Save File Mode (.sl2 Fallback)", 16, 250, 720, 142);
            var btnSyncSl2 = new Button { Text = "Sync .sl2 Now", Location = new Point(16, 36), Size = new Size(122, 28), Font = new Font("Segoe UI", 8.4f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnSyncSl2, Ds2Theme.Info, subtle: true);
            btnSyncSl2.Click += (_, _) =>
            {
                if (_settings.RamEnabled && _ramWatcher?.IsLiveInGame == true)
                {
                    MessageBox.Show("Live Sync is currently tracking your active character in-game.\nDisable Live Sync first if you want to sync manually from a .sl2 slot.", "Live Sync Active", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _saveWatcher?.SyncNow();
            };

            var btnSelectSl2 = new Button { Text = "Select .sl2 File...", Location = new Point(146, 36), Size = new Size(128, 28), Font = new Font("Segoe UI", 8.4f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnSelectSl2, Ds2Theme.TextPrimary, subtle: true);
            btnSelectSl2.Click += (_, _) => { using var dlg = new OpenFileDialog { Title = "Select DS2SOFS0000.sl2", Filter = "DS2 Save (*.sl2)|*.sl2|All Files (*.*)|*.*" }; if (dlg.ShowDialog() == DialogResult.OK) { _saveWatcher?.SetSl2Path(dlg.FileName); RefreshSettingsTab(); } };

            var lblSlot = new Label { Text = "Active .sl2 Character:", ForeColor = Ds2Theme.TextPrimary, Font = new Font("Segoe UI", 8.4f, FontStyle.Bold), Location = new Point(288, 42), AutoSize = true };
            _cmbSl2Slot = new ComboBox { Location = new Point(428, 37), Width = 274, Font = new Font("Segoe UI", 8.4f) };
            Ds2Theme.StyleCombo(_cmbSl2Slot, Ds2Theme.Gold);
            _cmbSl2Slot.Items.Add(new Sl2SlotOption("", "Auto (First Active Slot)"));
            _cmbSl2Slot.SelectedIndex = 0;
            _cmbSl2Slot.SelectedIndexChanged += (_, _) =>
            {
                if (_loadingSl2Slots || _cmbSl2Slot.SelectedItem is not Sl2SlotOption opt) return;
                _settings.Sl2PreferredSlot = opt.EntryName;
                _settings.Save();
                _saveWatcher?.SetPreferredSlot(opt.EntryName, syncNow: !_settings.RamEnabled);
            };

            _lblSl2Path = new Label { Location = new Point(16, 78), Size = new Size(686, 22), ForeColor = Ds2Theme.TextMuted, Font = new Font("Consolas", 8.1f), Text = "Save file: Auto-detecting..." };
            var lblSl2Hint = new Label { Location = new Point(16, 108), AutoSize = true, ForeColor = Ds2Theme.TextDim, Font = new Font("Segoe UI", 7.9f), Text = "Only runs when Live Sync is OFF. While Live Sync is ON, character detection and switching are 100% automatic." };
            card2.Controls.AddRange(new Control[] { btnSyncSl2, btnSelectSl2, lblSlot, _cmbSl2Slot, _lblSl2Path, lblSl2Hint });

            var card3 = MakeSectionCard("Profiles & Database", 16, 404, 720, 82);
            var btnReloadJson = new Button { Text = "Repair / Reload Database", Location = new Point(16, 36), Size = new Size(178, 28), Font = new Font("Segoe UI", 8.4f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnReloadJson, Ds2Theme.TextPrimary, subtle: true);
            btnReloadJson.Click += BtnReloadJson_Click;

            var btnProfilesDir = new Button { Text = "Open Profiles Folder", Location = new Point(202, 36), Size = new Size(156, 28), Font = new Font("Segoe UI", 8.4f, FontStyle.Bold) };
            Ds2Theme.StyleActionButton(btnProfilesDir, Ds2Theme.Gold, subtle: true);
            btnProfilesDir.Click += (_, _) =>
            {
                try
                {
                    Directory.CreateDirectory(ProfileStore.ProfilesDir);
                    Process.Start(new ProcessStartInfo(ProfileStore.ProfilesDir) { UseShellExecute = true });
                }
                catch { }
            };

            card3.Controls.AddRange(new Control[] { btnReloadJson, btnProfilesDir });
            _tabSettingsPanel.Controls.AddRange(new Control[] { lblTitle, card1, card2, card3 });
        }

        private void RefreshSettingsTab()
        {
            if (_lblSl2Path != null) _lblSl2Path.Text = $"Save file: {_saveWatcher?.Sl2Path ?? "Auto-detecting..."}";
            _saveWatcher?.RefreshSlotListOnly();
        }

        private Panel MakeSectionCard(string title, int x, int y, int w, int h)
        {
            var card = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = Ds2Theme.BgSurface };
            card.Paint += (_, e) =>
            {
                using var p = new Pen(Ds2Theme.Border, 1);
                e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using var gp = new Pen(Ds2Theme.BorderAccent, 1);
                e.Graphics.DrawLine(gp, 1, 0, 140, 0);
            };
            card.Controls.Add(new Label { Text = title, ForeColor = Ds2Theme.Gold, Font = new Font("Segoe UI", 8.9f, FontStyle.Bold), Location = new Point(14, 10), AutoSize = true });
            _surfaceCards.Add(card);
            return card;
        }

        private static CheckBox MakeSettingsCheck(string text, int x, int y, Color fore) => new()
        {
            Text = text,
            ForeColor = fore,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
            Location = new Point(x, y),
            AutoSize = true,
            Cursor = Cursors.Hand
        };

        // =====================================================================
        // LIFECYCLE, BORDERLESS RESIZE, 2-KEY HOTKEYS & SMART BRING-TO-FRONT
        // =====================================================================
        private void Form1_Load(object? sender, EventArgs e)
        {
            if (_miniHud != null) return;

            RegisterHotKey(this.Handle, HOTKEY_TOGGLE_VISIBILITY, 0, (int)Keys.F9);
            RegisterHotKey(this.Handle, HOTKEY_TOGGLE_HUD, 0, (int)Keys.F10);

            _runStats.StatsChanged += SaveCurrentProfile;

            _miniHud = new MiniHudForm();
            _miniHud.ApplyConfig(_settings);
            _miniHud.Location = ClampToVirtualScreen(_settings.HudX ?? 18, _settings.HudY ?? 18, 248, 90);
            if (_settings.HudVisible) _miniHud.Show();
            _miniHud.SetLocked(_settings.HudLocked);

            _miniHud.ClearCollectedPinsRequested += ClearCollectedPinnedItems;
            _miniHud.ClearPinsRequested += ClearAllPinnedItems;
            _miniHud.PinsExpandedChanged += exp =>
            {
                _settings.HudPinsExpanded = exp; _settings.Save();
                _btnQuickPins.Text = exp ? "Pins ▾" : "Pins ▸";
                Ds2Theme.StylePrimaryButton(_btnQuickPins, exp);
                if (_activeTab == MainTab.MiniHud) RefreshHudConfigTab();
            };
            _miniHud.LockStateChanged += locked =>
            {
                _settings.HudLocked = locked; _settings.Save();
                if (_activeTab == MainTab.MiniHud) RefreshHudConfigTab();
            };
            _miniHud.VisibilityStateChanged += visible =>
            {
                _settings.HudVisible = visible; _settings.Save();
                _btnQuickHud.Text = visible ? "HUD: ON" : "HUD: OFF";
                Ds2Theme.StylePrimaryButton(_btnQuickHud, visible);
                if (_activeTab == MainTab.MiniHud) RefreshHudConfigTab();
            };

            RefreshMiniHudLoot();

            _ramWatcher = new RamWatcher(_db.DbPath) { Enabled = _settings.RamEnabled };
            _ramWatcher.CharacterChanged += OnRamCharacterChanged;
            _ramWatcher.SnapshotUpdated += OnRamSnapshotUpdated;
            _ramWatcher.PlayerHit += OnPlayerHit;
            _ramWatcher.PlayerDied += OnPlayerDied;
            _ramWatcher.GameAreaChanged += OnGameAreaChanged;
            _ramWatcher.BossEntered += OnAutoBossEntered;
            _ramWatcher.BossKilled += OnAutoBossKilled;
            _ramWatcher.BossExited += OnAutoBossExited;
            _ramWatcher.Start();

            _saveWatcher = new SaveWatcher(_db.DbPath)
            {
                AutoEnabled = !_settings.RamEnabled,
                PreferredSlotName = _settings.Sl2PreferredSlot,
                ResolveStartingClassId = ResolveClassIdForSave
            };
            _saveWatcher.SlotsDiscovered += OnSl2SlotsDiscovered;
            _saveWatcher.CharacterChanged += OnSaveCharacterChanged;
            _saveWatcher.StatusUpdated += OnSaveStatusUpdated;
            _saveWatcher.Start();

            _gamepadWatcher = new GamepadWatcher { Mode = _settings.GamepadToggle };
            _gamepadWatcher.ToggleRequested += ToggleMainWindowSmart;
            _gamepadWatcher.Start();

            _uiTickTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _uiTickTimer.Tick += (_, _) => { if (_runStats.IsBossInArena) { UpdateMiniHudDisplay(); if (_activeTab == MainTab.Character) UpdateBossLiveLabel(); } };
            _uiTickTimer.Start();
            UpdateSidebarStatus();
        }

        private void ToggleMainWindowSmart()
        {
            IntPtr fg = GetForegroundWindow();
            uint fgPid = 0;
            if (fg != IntPtr.Zero)
                GetWindowThreadProcessId(fg, out fgPid);

            bool ownAppFocused = fg != IntPtr.Zero && fgPid == (uint)Environment.ProcessId;
            bool isFront = this.Visible &&
                           this.WindowState != FormWindowState.Minimized &&
                           (ownAppFocused || this.TopMost);

            if (isFront)
            {
                this.Hide();
                if (_lastExternalHwnd != IntPtr.Zero && IsWindow(_lastExternalHwnd))
                    ForceForegroundWindow(_lastExternalHwnd);
            }
            else
            {
                if (fg != IntPtr.Zero && !ownAppFocused)
                    _lastExternalHwnd = fg;

                if (!this.Visible) this.Show();
                if (this.WindowState == FormWindowState.Minimized) this.WindowState = FormWindowState.Normal;

                if (!_settings.TopMostPin)
                {
                    this.TopMost = true;
                    this.TopMost = false;
                }

                ForceForegroundWindow(this.Handle);
                this.BringToFront();
                this.Activate();
            }
        }

        private static void ForceForegroundWindow(IntPtr targetHwnd)
        {
            if (targetHwnd == IntPtr.Zero || !IsWindow(targetHwnd)) return;

            IntPtr fg = GetForegroundWindow();
            if (fg == targetHwnd)
            {
                BringWindowToTop(targetHwnd);
                return;
            }

            uint curTid = GetCurrentThreadId();
            uint fgTid = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
            uint targetTid = GetWindowThreadProcessId(targetHwnd, out _);

            bool attachedFg = false;
            bool attachedTarget = false;
            try
            {
                if (fgTid != 0 && fgTid != curTid)
                    attachedFg = AttachThreadInput(curTid, fgTid, true);
                if (targetTid != 0 && targetTid != curTid && targetTid != fgTid)
                    attachedTarget = AttachThreadInput(curTid, targetTid, true);

                BringWindowToTop(targetHwnd);
                SetForegroundWindow(targetHwnd);
            }
            finally
            {
                if (attachedTarget) AttachThreadInput(curTid, targetTid, false);
                if (attachedFg) AttachThreadInput(curTid, fgTid, false);
            }
        }

        private void Form1_FormClosing(object? sender, FormClosingEventArgs e)
        {
            SaveCurrentProfile();

            if (this.WindowState == FormWindowState.Normal)
            {
                _settings.MainX = this.Location.X; _settings.MainY = this.Location.Y;
                _settings.MainWidth = this.Width; _settings.MainHeight = this.Height;
            }
            if (_miniHud != null && !_miniHud.IsDisposed)
            {
                _settings.HudX = _miniHud.Location.X; _settings.HudY = _miniHud.Location.Y;
                _settings.HudVisible = _miniHud.Visible; _settings.HudLocked = _miniHud.IsHudLocked;
                _settings.HudPinsExpanded = _miniHud.IsPinsExpanded;
            }
            _settings.Save();

            _uiTickTimer?.Stop(); _uiTickTimer?.Dispose();
            _gamepadWatcher?.Dispose(); _ramWatcher?.Dispose(); _saveWatcher?.Dispose();
            _miniHud?.Close(); _miniHud?.Dispose();

            UnregisterHotKey(this.Handle, HOTKEY_TOGGLE_VISIBILITY);
            UnregisterHotKey(this.Handle, HOTKEY_TOGGLE_HUD);

            _normalFont.Dispose(); _filterFont.Dispose(); _pillFont.Dispose(); _toolTip.Dispose();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_TOGGLE_VISIBILITY) ToggleMainWindowSmart();
                else if (id == HOTKEY_TOGGLE_HUD) ToggleMiniHud();
                return;
            }
            if (m.Msg == WM_NCHITTEST && this.WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                if ((int)m.Result == HTCLIENT)
                {
                    int lp = unchecked((int)(long)m.LParam);
                    Point pt = this.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    const int edge = 6, corner = 12;

                    if (pt.X <= corner && pt.Y <= corner) { m.Result = (IntPtr)HTTOPLEFT; return; }
                    if (pt.X >= this.ClientSize.Width - corner && pt.Y <= corner) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                    if (pt.X <= corner && pt.Y >= this.ClientSize.Height - corner) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                    if (pt.X >= this.ClientSize.Width - corner && pt.Y >= this.ClientSize.Height - corner) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                    if (pt.X <= edge) { m.Result = (IntPtr)HTLEFT; return; }
                    if (pt.X >= this.ClientSize.Width - edge) { m.Result = (IntPtr)HTRIGHT; return; }
                    if (pt.Y <= edge) { m.Result = (IntPtr)HTTOP; return; }
                    if (pt.Y >= this.ClientSize.Height - edge) { m.Result = (IntPtr)HTBOTTOM; return; }
                }
                return;
            }
            base.WndProc(ref m);
        }

        private void ToggleMiniHud() { if (_miniHud != null && !_miniHud.IsDisposed) { if (_miniHud.Visible) _miniHud.Hide(); else _miniHud.Show(); } }

        // =====================================================================
        // LIVE SYNC, MINI-HUD & PINNED ITEMS
        // =====================================================================
        private void UpdateSidebarStatus()
        {
            if (_settings.RamEnabled)
            {
                if (_lastRamSnap?.InGame == true)
                {
                    _lblSyncBadge.ForeColor = Ds2Theme.Success; _lblSyncBadge.Text = "● Live Sync";
                    _lblSideChar.Text = $"{_lastRamSnap.CharName} · SL {_lastRamSnap.Level}";
                    string area = string.IsNullOrEmpty(_lastRamSnap.GameArea) ? "-" : _lastRamSnap.GameArea;
                    _lblSideArea.Text = area;
                    var (weak, _) = AreaWeaknessCatalog.Lookup(area);
                    _lblSideWeak.Text = weak != "-" ? $"Weak: {weak}" : "";
                }
                else if (_lastRamSnap?.Connected == true)
                {
                    _lblSyncBadge.ForeColor = Ds2Theme.Gold; _lblSyncBadge.Text = "○ Main Menu";
                    _lblSideChar.Text = string.IsNullOrWhiteSpace(_activeProfileName) ? "Waiting for character..." : _activeProfileName;
                    string area = GetActiveAreaName();
                    _lblSideArea.Text = area;
                    var (weak, _) = AreaWeaknessCatalog.Lookup(area);
                    _lblSideWeak.Text = weak != "-" ? $"Weak: {weak}" : "";
                }
                else
                {
                    _lblSyncBadge.ForeColor = Ds2Theme.TextMuted; _lblSyncBadge.Text = "○ Waiting for Game";
                    _lblSideChar.Text = string.IsNullOrWhiteSpace(_activeProfileName) ? "No character loaded" : _activeProfileName;
                    _lblSideArea.Text = GetActiveAreaName(); _lblSideWeak.Text = "";
                }
                return;
            }

            if (_lastSaveStatus?.Ok == true)
            {
                _lblSyncBadge.ForeColor = Ds2Theme.Gold; _lblSyncBadge.Text = "● Save File Mode";
                _lblSideChar.Text = string.IsNullOrWhiteSpace(_lastSaveStatus.CharacterName) ? "Save Loaded" : _lastSaveStatus.CharacterName;
                string area = GetActiveAreaName();
                _lblSideArea.Text = area;
                var (weak, _) = AreaWeaknessCatalog.Lookup(area);
                _lblSideWeak.Text = weak != "-" ? $"Weak: {weak}" : "";
            }
            else
            {
                _lblSyncBadge.ForeColor = Ds2Theme.TextMuted; _lblSyncBadge.Text = "● Save File Mode";
                _lblSideChar.Text = "Offline (.sl2)";
                _lblSideArea.Text = GetActiveAreaName(); _lblSideWeak.Text = "";
            }
        }

        private void OnSaveStatusUpdated(SaveSyncStatus status)
        {
            if (this.IsDisposed) return;
            _lastSaveStatus = status;
            if (!_settings.RamEnabled)
            {
                _lblFooterBar.ForeColor = status.Ok ? Ds2Theme.Gold : Ds2Theme.Danger;
                _lblFooterBar.Text = status.Message;
            }
            UpdateSidebarStatus();

            bool tokensChanged = status.Ok && !_settings.RamEnabled && status.Tokens != _lastTokens;
            if (tokensChanged) _lastTokens = status.Tokens;

            if (status.NewlyChecked > 0 || tokensChanged)
            {
                if (status.NewlyChecked > 0) SaveCurrentProfile();
                if (_mode != BrowseMode.Area) LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov", (_cmbVendor.SelectedItem as VendorOption)?.Key);
                RefreshList(true); RefreshMiniHudLoot(); UpdateProgressRing();
                if (_activeTab == MainTab.Bosses) RefreshBossesTab(true);
            }
        }

        private void OnRamSnapshotUpdated(RamSnapshot snap)
        {
            if (this.IsDisposed) return;
            _lastRamSnap = snap;

            if (snap.Enabled && snap.InGame)
            {
                bool validChar = snap.Level >= 1 && snap.Vgr >= 3 && snap.End >= 3 &&
                                 !string.IsNullOrWhiteSpace(snap.CharName) &&
                                 !snap.CharName.Equals("Unknown", StringComparison.OrdinalIgnoreCase);

                if (validChar && snap.StartingClassId > 0 &&
                    snap.CharName.Equals(_activeProfileName, StringComparison.OrdinalIgnoreCase) &&
                    _activeProfileClassId != snap.StartingClassId)
                {
                    _activeProfileClassId = snap.StartingClassId;
                    SaveCurrentProfile();
                    UpdateProgressRing();
                    RefreshList(true);
                }

                _tabArCalcPanel?.UpdateFromRam(snap);
                if (_runStats.IsBossInArena && snap.BossMaxHp > 0) _runStats.UpdateActiveBossHp(snap.BossCurHp, snap.BossMaxHp);

                _lblFooterBar.ForeColor = Ds2Theme.Success;
                _lblFooterBar.Text = snap.StatusText.Replace("[RAM] ", "Live Sync · ");

                int newThreshold = ItemClassifier.GetSoulThreshold(snap.SoulMemory, true);
                bool thresholdChanged = newThreshold != _lastSoulThreshold;
                if (thresholdChanged) _lastSoulThreshold = newThreshold;
                bool tokensChanged = snap.Tokens != _lastTokens;
                if (tokensChanged) _lastTokens = snap.Tokens;
                bool covChanged = snap.Covenants != null && !snap.Covenants.SameAs(_lastCovenants);
                if (covChanged) _lastCovenants = snap.Covenants;

                bool vendorUiDirty = _mode != BrowseMode.Area && (tokensChanged || covChanged || snap.NewlyCheckedUnique > 0 || snap.NewlyCheckedWorld > 0);
                if (snap.NewlyCheckedUnique > 0 || snap.NewlyCheckedWorld > 0 || thresholdChanged || vendorUiDirty)
                {
                    if (snap.NewlyCheckedUnique > 0 || snap.NewlyCheckedWorld > 0) SaveCurrentProfile();
                    if (vendorUiDirty) LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov", (_cmbVendor.SelectedItem as VendorOption)?.Key);
                    RefreshList(true); RefreshMiniHudLoot(); UpdateProgressRing();
                    if (_activeTab == MainTab.Bosses) RefreshBossesTab(true);
                }
            }
            else if (snap.Enabled)
            {
                _lblFooterBar.ForeColor = Ds2Theme.TextMuted;
                _lblFooterBar.Text = snap.StatusText.Replace("RAM:", "Live Sync:");
            }

            UpdateSidebarStatus();
            UpdateMiniHudDisplay();
            if (_activeTab == MainTab.Character) UpdateLiveStatsLabels();
        }

        private void OnAutoBossEntered(string bossName, string area, int curHp, int maxHp)
        {
            string ov = _txtBossName.Text.Trim();
            _runStats.EnterBossArena(!string.IsNullOrEmpty(ov) ? ov : bossName, area, curHp, maxHp);
            UpdateMiniHudDisplay();
            if (_activeTab == MainTab.Character) RefreshStatsTab();
        }

        private void OnAutoBossKilled(string bossName, string area)
        {
            if (_runStats.IsBossInArena)
            {
                var entry = _runStats.CompleteBossKill();
                if (entry != null) MarkBossDefeatedInCatalog(entry.BossName, entry.MaxHp, entry.Area);
                else MarkBossDefeatedInCatalog(bossName, 0, area);
                _txtBossName.Clear(); UpdateMiniHudDisplay(); UpdateProgressRing();
                if (_activeTab == MainTab.Character) RefreshStatsTab();
                if (_activeTab == MainTab.Bosses) RefreshBossesTab(true);
            }
        }

        private void OnAutoBossExited() { if (_runStats.IsBossInArena) { _runStats.LeaveBossArenaWithoutKill(); UpdateMiniHudDisplay(); if (_activeTab == MainTab.Character) RefreshStatsTab(); } }
        private void OnPlayerHit(string area, int damage) { _runStats.RecordHit(area); UpdateMiniHudDisplay(); if (_activeTab == MainTab.Character) RefreshStatsTab(); }
        private void OnPlayerDied(string area) { _runStats.RecordDeath(area); UpdateMiniHudDisplay(); if (_activeTab == MainTab.Character) RefreshStatsTab(); }

        private void OnGameAreaChanged(string newArea)
        {
            RefreshMiniHudLoot(); UpdateSidebarStatus();
            if (_mode != BrowseMode.Area || !string.IsNullOrWhiteSpace(_txtSearch.Text) || _showingMissingAll) return;
            for (int i = 0; i < _cmbArea.Items.Count; i++)
            {
                if (_cmbArea.Items[i]?.ToString()?.Equals(newArea, StringComparison.OrdinalIgnoreCase) == true)
                {
                    if (_cmbArea.SelectedIndex != i) { _isAutoSwitchingArea = true; _cmbArea.SelectedIndex = i; _isAutoSwitchingArea = false; UpdateChecklistAreaWeakness(); RefreshList(false); }
                    break;
                }
            }
        }

        private void UpdateMiniHudDisplay()
        {
            if (_miniHud == null || _miniHud.IsDisposed) return;
            if (_runStats.IsBossInArena) { _miniHud.UpdateBoss(_runStats.ActiveBossName, _runStats.ActiveBossAttempts, _runStats.ActiveBossAttemptHits, _runStats.GetActiveBossElapsed()); return; }
            string area = GetActiveAreaName();
            var (ad, ah) = _runStats.PeekAreaStat(area);
            _miniHud.UpdateNormal(area, _runStats.Data.TotalDeaths, ad, _runStats.Data.TotalHits, ah);
        }

        private void RefreshMiniHudLoot()
        {
            if (_miniHud == null || _miniHud.IsDisposed) return;
            var byId = _db.GetAllLoot().ToDictionary(x => x.Id);
            bool ramActive = _settings.RamEnabled && _lastRamSnap?.InGame == true;
            int sm = ramActive ? _lastRamSnap!.SoulMemory : 0;
            string curArea = GetActiveAreaName();

            bool modified = false;
            for (int i = _settings.PinnedLootIds.Count - 1; i >= 0; i--)
            {
                int pid = _settings.PinnedLootIds[i];
                if (!byId.TryGetValue(pid, out var item) || (_settings.HudAutoRemoveCollectedPins && item.Collected))
                {
                    _settings.PinnedLootIds.RemoveAt(i); modified = true;
                }
            }
            if (modified) { _settings.Save(); SaveCurrentProfile(); }

            var rows = new List<HudLootRow>();
            foreach (int pid in _settings.PinnedLootIds)
            {
                if (!byId.TryGetValue(pid, out var item)) continue;
                var cls = ItemClassifier.Classify(item.GameItemId, item.Name, item.SourceType, item.Tier);
                Color col = ItemClassifier.GetDisplayColor(cls, _settings.Colors, sm, ramActive);
                string effArea = GetEffectiveArea(item);
                rows.Add(new HudLootRow(item.Id, item.Name, effArea.Equals(curArea, StringComparison.OrdinalIgnoreCase) ? "" : effArea, col, item.Collected));
            }
            _miniHud.UpdatePinnedList(rows);
            if (_activeTab == MainTab.MiniHud) RefreshHudConfigTab();
        }

        private void ClearCollectedPinnedItems()
        {
            var byId = _db.GetAllLoot().ToDictionary(x => x.Id);
            _settings.PinnedLootIds.RemoveAll(id => !byId.TryGetValue(id, out var item) || item.Collected);
            _settings.Save(); SaveCurrentProfile(); RefreshMiniHudLoot(); RefreshList(true);
            if (_activeTab == MainTab.MiniHud) RefreshHudConfigTab();
        }

        private void ClearAllPinnedItems()
        {
            _settings.PinnedLootIds.Clear(); _settings.Save(); SaveCurrentProfile();
            RefreshMiniHudLoot(); RefreshList(true);
            if (_activeTab == MainTab.MiniHud) RefreshHudConfigTab();
        }

        // =====================================================================
        // CHECKLIST RENDERING & HELPERS
        // =====================================================================
        private Button CreatePillButton(string text, int width, string tip, Action onLeftClick, Action? onRightClick)
        {
            var btn = new Button { Text = text, FlatStyle = FlatStyle.Flat, Font = _pillFont, Padding = Padding.Empty, TextAlign = ContentAlignment.MiddleCenter, Size = new Size(width, 24), Cursor = Cursors.Hand };
            btn.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) onLeftClick(); else if (e.Button == MouseButtons.Right && onRightClick != null) onRightClick(); };
            _toolTip.SetToolTip(btn, tip);
            return btn;
        }

        private Button CreateModeButton(string text, Action onClick)
        {
            var btn = new Button { Text = text, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 8.3f, FontStyle.Bold), Size = new Size(50, 25), Cursor = Cursors.Hand };
            btn.Click += (_, _) => onClick();
            return btn;
        }

        private static Button CreateSmallBtn(string text, int x, int y, int w, EventHandler onClick)
        {
            var btn = new Button { Text = text, Font = new Font("Segoe UI", 8.2f, FontStyle.Bold), Location = new Point(x, y), Size = new Size(w, 25) };
            Ds2Theme.StyleActionButton(btn, Ds2Theme.TextPrimary, subtle: true);
            btn.Click += onClick;
            return btn;
        }

        private void ToggleCategory(LootCategory cat)
        {
            _settings.ImportantOnly = false;
            switch (cat)
            {
                case LootCategory.Key: _settings.CatKey = !_settings.CatKey; break;
                case LootCategory.Spells: _settings.CatSpells = !_settings.CatSpells; break;
                case LootCategory.Rings: _settings.CatRings = !_settings.CatRings; break;
                case LootCategory.Weapons: _settings.CatWeapons = !_settings.CatWeapons; break;
                case LootCategory.Armor: _settings.CatArmor = !_settings.CatArmor; break;
                case LootCategory.Upgrades: _settings.CatUpgrades = !_settings.CatUpgrades; break;
                case LootCategory.Cons: _settings.CatCons = !_settings.CatCons; break;
            }
            _settings.Save(); UpdateFilterPillsVisual(); RefreshList(false);
        }

        private void IsolateCategory(LootCategory cat)
        {
            _settings.ImportantOnly = false;
            bool alreadyOnly =
                _settings.CatKey == (cat == LootCategory.Key) && _settings.CatSpells == (cat == LootCategory.Spells) &&
                _settings.CatRings == (cat == LootCategory.Rings) && _settings.CatWeapons == (cat == LootCategory.Weapons) &&
                _settings.CatArmor == (cat == LootCategory.Armor) && _settings.CatUpgrades == (cat == LootCategory.Upgrades) &&
                _settings.CatCons == (cat == LootCategory.Cons);

            if (alreadyOnly) { _settings.CatKey = _settings.CatSpells = _settings.CatRings = _settings.CatWeapons = _settings.CatArmor = _settings.CatUpgrades = true; _settings.CatCons = false; }
            else
            {
                _settings.CatKey = cat == LootCategory.Key; _settings.CatSpells = cat == LootCategory.Spells;
                _settings.CatRings = cat == LootCategory.Rings; _settings.CatWeapons = cat == LootCategory.Weapons;
                _settings.CatArmor = cat == LootCategory.Armor; _settings.CatUpgrades = cat == LootCategory.Upgrades;
                _settings.CatCons = cat == LootCategory.Cons;
            }
            _settings.Save(); UpdateFilterPillsVisual(); RefreshList(false);
        }

        private void UpdateFilterPillsVisual()
        {
            var p = _settings.Colors;
            StylePill(_btnCatImp, _settings.ImportantOnly, ColorPaletteConfig.Parse(p.Important, Color.Gold));
            StylePill(_btnCatKey, !_settings.ImportantOnly && _settings.CatKey, ColorPaletteConfig.Parse(p.Key, Color.Orange));
            StylePill(_btnCatSpells, !_settings.ImportantOnly && _settings.CatSpells, ColorPaletteConfig.Parse(p.Spells, Color.MediumOrchid));
            StylePill(_btnCatRings, !_settings.ImportantOnly && _settings.CatRings, ColorPaletteConfig.Parse(p.Rings, Color.IndianRed));
            StylePill(_btnCatWeapons, !_settings.ImportantOnly && _settings.CatWeapons, ColorPaletteConfig.Parse(p.Weapons, Color.DeepSkyBlue));
            StylePill(_btnCatArmor, !_settings.ImportantOnly && _settings.CatArmor, ColorPaletteConfig.Parse(p.Armor, Color.MediumPurple));
            StylePill(_btnCatUpgrades, !_settings.ImportantOnly && _settings.CatUpgrades, ColorPaletteConfig.Parse(p.Upgrades, Color.MediumSeaGreen));
            StylePill(_btnCatCons, !_settings.ImportantOnly && _settings.CatCons, ColorPaletteConfig.Parse(p.ValuableSoul, Color.WhiteSmoke));

            StylePill(_btnNgPlus, _settings.ShowNgPlus, Ds2Theme.Gold);
            StylePill(_btnHideDone, _settings.HideDone, Ds2Theme.Info);

            int srcCount = (_settings.SrcWorld ? 1 : 0) + (_settings.SrcNpc ? 1 : 0) + (_settings.SrcDrop ? 1 : 0) + (_settings.SrcBoss ? 1 : 0) + (_settings.SrcCov ? 1 : 0);
            _btnSources.Text = $"Src {srcCount}/5 ▾";
            _btnSources.ForeColor = srcCount == 5 ? Ds2Theme.TextPrimary : Ds2Theme.Gold;
        }

        private static void StylePill(Button btn, bool active, Color accent)
        {
            if (active)
            {
                btn.BackColor = Color.FromArgb(Math.Clamp(20 + accent.R / 7, 22, 68), Math.Clamp(20 + accent.G / 7, 22, 68), Math.Clamp(24 + accent.B / 7, 24, 72));
                btn.ForeColor = accent; btn.FlatAppearance.BorderColor = accent;
            }
            else { btn.BackColor = Ds2Theme.BgCanvas; btn.ForeColor = Ds2Theme.TextDim; btn.FlatAppearance.BorderColor = Ds2Theme.Border; }
        }

        private static int MeasureButtonWidth(Button btn, string? sampleText = null, int padX = 14) =>
            TextRenderer.MeasureText(sampleText ?? btn.Text, btn.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + padX;

        private void ResizeLootColumns()
        {
            if (_isResizingColumns || _lvLoot == null || _lvLoot.Columns.Count < 3) return;
            int avail = _lvLoot.ClientSize.Width - 6;
            if (avail < 260) return;
            _isResizingColumns = true;
            try { int col0 = 88, rem = avail - col0, col1 = (int)(rem * 0.38); _lvLoot.Columns[0].Width = col0; _lvLoot.Columns[1].Width = col1; _lvLoot.Columns[2].Width = Math.Max(100, rem - col1); }
            finally { _isResizingColumns = false; }
        }

        private void SetBrowseMode(BrowseMode mode)
        {
            ExitMissingAllIfActive();
            _mode = mode;
            if (!string.IsNullOrEmpty(_txtSearch.Text)) _txtSearch.Text = "";
            UpdateModeButtons();
            if (_mode == BrowseMode.Area) { _cmbVendor.Visible = false; _cmbArea.Visible = true; UpdateChecklistAreaWeakness(); }
            else { _cmbArea.Visible = false; _lblAreaWeakChip.Visible = false; _cmbVendor.Visible = true; LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov"); }
            LayoutControlPanel(); RefreshList(false);
        }

        private void UpdateModeButtons()
        {
            Ds2Theme.StylePrimaryButton(_btnModeArea, _mode == BrowseMode.Area);
            Ds2Theme.StylePrimaryButton(_btnModeNpc, _mode == BrowseMode.NPC);
            Ds2Theme.StylePrimaryButton(_btnModeCov, _mode == BrowseMode.Cov);
        }

        private void UpdateBossFilterButtons()
        {
            Ds2Theme.StylePrimaryButton(_btnBossAll, _bossFilter == BossFilterMode.All);
            Ds2Theme.StylePrimaryButton(_btnBossBase, _bossFilter == BossFilterMode.Base);
            Ds2Theme.StylePrimaryButton(_btnBossDlc, _bossFilter == BossFilterMode.Dlc);
        }

        private void LoadAreasDropdown(string? preferredArea = null)
        {
            var areas = _db.GetAreas();
            _cmbArea.Items.Clear(); _cmbArea.Items.AddRange(areas.ToArray());
            if (_cmbArea.Items.Count == 0) return;
            int idx = preferredArea != null ? areas.FindIndex(a => a.Equals(preferredArea, StringComparison.OrdinalIgnoreCase)) : -1;
            _cmbArea.SelectedIndex = idx >= 0 ? idx : 0;
            UpdateChecklistAreaWeakness();
        }

        private void LoadVendorDropdown(string sourceType, string? preferredKey = null)
        {
            var rows = _db.GetVendorsByType(sourceType);
            var byVendor = _db.GetAllLoot()
                .Where(x => x.SourceType.Equals(sourceType, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.Vendor))
                .GroupBy(x => x.Vendor.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            _isLoadingVendorDropdown = true;
            try
            {
                _cmbVendor.Items.Clear(); int selectIdx = 0;
                for (int i = 0; i < rows.Count; i++)
                {
                    var (vendor, area, count) = rows[i];
                    string effArea = sourceType == "NPC" && _settings.MovedNpcs.TryGetValue(vendor, out var ma) ? ma : area;
                    byVendor.TryGetValue(vendor, out var vItems);
                    var prog = GetFarmProgress(sourceType, vendor, vItems);
                    string badge = !string.IsNullOrEmpty(prog.ShortBadge) ? $"  [{prog.ShortBadge}]" : "";
                    _cmbVendor.Items.Add(new VendorOption(vendor, $"{vendor}  ({effArea} · {count}){badge}"));
                    if (preferredKey != null && vendor.Equals(preferredKey, StringComparison.OrdinalIgnoreCase)) selectIdx = i;
                }
                if (_cmbVendor.Items.Count > 0) _cmbVendor.SelectedIndex = selectIdx;
            }
            finally { _isLoadingVendorDropdown = false; }
        }

        private FarmTokenCounts GetLiveTokens() => _settings.RamEnabled && _lastRamSnap?.InGame == true ? _lastRamSnap.Tokens : (_lastSaveStatus?.Ok == true ? _lastSaveStatus.Tokens : default);
        private CovenantLiveProgress? GetLiveCovenants() => _settings.RamEnabled && _lastRamSnap?.InGame == true ? _lastRamSnap.Covenants : null;
        private static bool HasVendorItemCollected(List<LootItem>? items, string itemName) => items != null && items.Any(x => x.Collected && x.Name.Equals(itemName, StringComparison.OrdinalIgnoreCase));

        private static (bool HasBanner, string TagText, string ShortBadge, string LeftText, string RightText, bool IsMaxed)
            FormatItemCovProgress(string itemLabel, int covId, int r1, int r2, int r3, int bag, string farmInfo, CovenantLiveProgress? covs, List<LootItem>? items, string r3ItemName)
        {
            if (covs != null)
            {
                int given = covs.Progress[covId], rank = covs.Ranks[covId];
                if (rank >= 3 || given >= r3) return (true, "MAX ✓", "MAX", $"{itemLabel}: {given}/{r3}  (Rank 3 MAX{(bag > 0 ? $" · Bag: {bag}" : "")})", farmInfo, true);
                int nextTarget = given < r1 ? r1 : (given < r2 ? r2 : r3);
                string nextTag = given < r1 ? "R1" : (given < r2 ? "R2" : "R3");
                return (true, $"R{rank}", bag > 0 ? $"{given}/{r3} +{bag}" : $"{given}/{r3}", $"{itemLabel}: {given}/{r3}  (Next {nextTag}: {Math.Max(0, nextTarget - given)} left · Bag: {bag})", farmInfo, false);
            }
            if (HasVendorItemCollected(items, r3ItemName)) return (true, "MAX ✓", "MAX", $"{itemLabel}: Rank 3 MAX (Bag: {bag})", farmInfo, true);
            return (true, "BAG", $"Bag:{bag}", $"{itemLabel}: Bag {bag} (R1:{r1} R2:{r2} R3:{r3})", farmInfo, false);
        }

        private static (bool HasBanner, string TagText, string ShortBadge, string LeftText, string RightText, bool IsMaxed)
            FormatKillCovProgress(string counterLabel, int covId, int r1, int r2, int r3, string farmInfo, CovenantLiveProgress? covs)
        {
            if (covs != null)
            {
                int cur = covs.Progress[covId], rank = covs.Ranks[covId];
                if (rank >= 3 || cur >= r3) return (true, "MAX ✓", "MAX", $"{counterLabel}: {cur}/{r3}  (Rank 3 MAX)", farmInfo, true);
                int nextTarget = cur < r1 ? r1 : (cur < r2 ? r2 : r3);
                string nextTag = cur < r1 ? "R1" : (cur < r2 ? "R2" : "R3");
                return (true, $"R{rank}", $"{cur}/{r3}", $"{counterLabel}: {cur}/{r3}  (Next {nextTag}: {Math.Max(0, nextTarget - cur)} left)", farmInfo, false);
            }
            return (true, "INFO", "", $"{counterLabel}: R1: {r1} · R2: {r2} · R3: {r3}", farmInfo, false);
        }

        private (bool HasBanner, string TagText, string ShortBadge, string LeftText, string RightText, bool IsMaxed)
            GetFarmProgress(string sourceType, string vendor, List<LootItem>? items)
        {
            var t = GetLiveTokens(); var covs = GetLiveCovenants();
            if (sourceType.Equals("NPC", StringComparison.OrdinalIgnoreCase) && vendor.Equals("Alsanna", StringComparison.OrdinalIgnoreCase))
            {
                int bag = t.LoyceSouls;
                if (bag >= 50 || HasVendorItemCollected(items, "Soul of Alsanna, Silent Oracle"))
                    return (true, "MAX ✓", $"{bag}/50 ✓", $"Loyce Soul: {bag}/50 (All rewards unlocked)", "Farm: Frozen Eleum Loyce — Charred Loyce Knight", true);
                return (true, "FARM", $"{bag}/50", $"Loyce Soul: {bag}/50 (Next: {(bag < 5 ? 5 : bag < 15 ? 15 : bag < 35 ? 35 : 50)})", "Farm: Frozen Eleum Loyce — Charred Loyce Knight", false);
            }
            if (!sourceType.Equals("Cov", StringComparison.OrdinalIgnoreCase)) return (false, "", "", "", "", false);

            if (vendor.Equals("Heirs of the Sun", StringComparison.OrdinalIgnoreCase)) return FormatItemCovProgress("Sunlight Medal", 1, 10, 20, 30, t.SunlightMedals, "Farm: Shaded Woods / Tseldora (Falconer)", covs, items, "Sunlight Spear");
            if (vendor.Equals("Blue Sentinels", StringComparison.OrdinalIgnoreCase)) return FormatKillCovProgress("Duel / Co-op Wins", 2, 50, 150, 500, "Offline: Wellager in Drangleic Castle [NG+2]", covs);
            if (vendor.Equals("Brotherhood of Blood", StringComparison.OrdinalIgnoreCase)) return FormatKillCovProgress("Net Arena Wins", 3, 50, 150, 500, "Offline: Wellager in Drangleic Castle [NG+2]", covs);
            if (vendor.Equals("Way of Blue", StringComparison.OrdinalIgnoreCase)) return FormatKillCovProgress("Red Phantom Kills", 4, 1, 5, 10, "Offline: Kill NPC red invaders", covs);
            if (vendor.Equals("Rat King", StringComparison.OrdinalIgnoreCase)) return FormatItemCovProgress("Rat Tail", 5, 10, 20, 35, t.RatTails, "Farm: Grave of Saints / Doors of Pharros", covs, items, "Slumbering Dragoncrest Ring");
            if (vendor.Equals("Bell Keepers", StringComparison.OrdinalIgnoreCase)) return FormatKillCovProgress("Mad Warrior / Wins", 6, 10, 30, 100, "Offline Farm: Belfry Sol — Mad Warrior", covs);
            if (vendor.Equals("Dragon Remnants", StringComparison.OrdinalIgnoreCase)) return FormatItemCovProgress("Dragon Scale", 7, 10, 20, 30, t.DragonScales, "Farm: Dragon Shrine (Dragon Knight)", covs, items, "Black Dragon Greatsword");
            if (vendor.Equals("Company of Champions", StringComparison.OrdinalIgnoreCase)) return FormatItemCovProgress("Awestone", 8, 10, 25, 50, t.Awestones, "Farm: Grave of Saints — Rhoy (Offline)", covs, items, "Vanquisher's Seal");
            if (vendor.Equals("Pilgrims of Dark", StringComparison.OrdinalIgnoreCase)) return FormatKillCovProgress("Dark Chasms & Darklurker", 9, 1, 2, 3, "Shaded Woods, Black Gulch, Drangleic Castle", covs);
            return (false, "", "", "", "", false);
        }

        private bool MatchesCategoryFilter(ItemClassification cls, int sm, bool ramActive)
        {
            if (_settings.ImportantOnly) return cls.IsImportant;
            bool direct = cls.Category switch
            {
                LootCategory.Key => _settings.CatKey,
                LootCategory.Spells => _settings.CatSpells,
                LootCategory.Rings => _settings.CatRings,
                LootCategory.Weapons => _settings.CatWeapons,
                LootCategory.Armor => _settings.CatArmor,
                LootCategory.Upgrades => _settings.CatUpgrades,
                LootCategory.Cons => _settings.CatCons,
                _ => false
            };
            if (direct) return true;
            if (cls.Category == LootCategory.Cons && !_settings.CatCons)
            {
                int mainOn = (_settings.CatKey ? 1 : 0) + (_settings.CatSpells ? 1 : 0) + (_settings.CatRings ? 1 : 0) + (_settings.CatWeapons ? 1 : 0) + (_settings.CatArmor ? 1 : 0) + (_settings.CatUpgrades ? 1 : 0);
                if (mainOn >= 2 && ItemClassifier.IsNotableCons(cls, sm, ramActive)) return true;
            }
            return false;
        }

        private bool MatchesSourceFilter(string s) => s switch { "World" => _settings.SrcWorld, "NPC" => _settings.SrcNpc, "Drop" => _settings.SrcDrop, "Boss" => _settings.SrcBoss, "Cov" => _settings.SrcCov, _ => true };
        private bool PassesNgFilter(LootItem i) => _settings.ShowNgPlus || (!i.Source.Contains("NG+", StringComparison.OrdinalIgnoreCase) && !i.Name.Contains("NG+", StringComparison.OrdinalIgnoreCase));
        private string GetEffectiveArea(LootItem i) => i.SourceType.Equals("NPC", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(i.Vendor) && _settings.MovedNpcs.TryGetValue(i.Vendor.Trim(), out var m) ? m : i.Area;

        private void RefreshList(bool preserveScroll = false)
        {
            int savedTop = _lvLoot.BeginScrollLock();
            _lvLoot.Items.Clear();

            bool hideDone = _settings.HideDone, ramActive = _settings.RamEnabled && _lastRamSnap?.InGame == true;
            int sm = ramActive ? _lastRamSnap!.SoulMemory : 0;

            var allLoot = _db.GetAllLoot();
            var ownedUniqueKeys = BuildOwnedUniqueKeys(allLoot);

            string query = _txtSearch.Text.Trim();
            if (!string.IsNullOrEmpty(query))
            {
                string normQ = NormalizeSearch(query), compactQ = normQ.Replace(" ", "");
                string[] qTokens = normQ.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (compactQ.Length > 0)
                {
                    var matches = allLoot.Where(i => !hideDone || !IsEffectivelyDone(i, ownedUniqueKeys))
                        .Select(i => new { Item = i, Score = MatchSearchScore(i.Name, normQ, compactQ, qTokens) })
                        .Where(x => x.Score >= 0).OrderBy(x => x.Score).ThenBy(x => IsEffectivelyDone(x.Item, ownedUniqueKeys)).ThenByDescending(x => x.Item.Tier)
                        .ThenBy(x => x.Item.Area, StringComparer.OrdinalIgnoreCase).ToList();
                    foreach (var m in matches.Take(200)) AddLootRow(m.Item, true, sm, ramActive, ownedUniqueKeys);
                    _lblSearchCount.Text = matches.Count > 200 ? $"200/{matches.Count}" : $"{matches.Count} found";
                }
                else _lblSearchCount.Text = "";
                ResizeLootColumns(); _lvLoot.EndScrollLock(savedTop, preserveScroll); return;
            }

            _lblSearchCount.Text = "";

            if (_showingMissingAll)
            {
                static int SrcRank(LootItem x) => x.SourceType switch { "World" => 0, "NPC" => 1, "Boss" => 2, "Cov" => 3, "Drop" => 4, _ => 5 };
                var starterKeys = BuildStarterNormalizedKeys();

                // 1) Multi-collectible important items (NG fixed locations only — never drops when spent)
                var multiByName = allLoot
                    .Where(IsMultiCollectibleTrackedRow)
                    .GroupBy(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Id).ToList(), StringComparer.OrdinalIgnoreCase);

                var multiSections = new List<(string Name, List<LootItem> Rows, ItemClassification Cls)>();
                int multiLeftTotal = 0;
                foreach (string mName in MultiCollectibleOrder)
                {
                    if (!multiByName.TryGetValue(mName, out var rows) || rows.Count == 0) continue;
                    var sample = rows[0];
                    var cls = ItemClassifier.Classify(sample.GameItemId, sample.Name, sample.SourceType, sample.Tier);
                    if (!MatchesCategoryFilter(cls, sm, ramActive)) continue;
                    int doneCnt = rows.Count(r => r.Collected);
                    multiLeftTotal += (rows.Count - doneCnt);
                    if (hideDone && doneCnt == rows.Count) continue;
                    multiSections.Add((mName, rows, cls));
                }

                // 2) Missing unique items (excluding [OPTIONAL] rings & multi-collectibles; NG+ unique items kept)
                var missingItems = allLoot
                    .Where(IsUniqueCollectible)
                    .GroupBy(x => NormalizeUniqueItemKey(x.Name), StringComparer.OrdinalIgnoreCase)
                    .Where(g => !g.Any(x => x.Collected) && !starterKeys.Contains(g.Key))
                    .Select(g => g
                        .OrderBy(x => IsNgPlusItem(x) ? 1 : 0)
                        .ThenBy(SrcRank)
                        .ThenBy(x => x.Id)
                        .First())
                    .Where(PassesNgFilter)
                    .Select(x => (Item: x, Cls: ItemClassifier.Classify(x.GameItemId, x.Name, x.SourceType, x.Tier)))
                    .Where(x => MatchesCategoryFilter(x.Cls, sm, ramActive))
                    .OrderBy(x => x.Item.Id)
                    .ToList();

                var banner = new ListViewItem("100%") { Tag = new InfoBannerTag("missing_all"), ForeColor = Ds2Theme.Accent, BackColor = Ds2Theme.BgSurfaceAlt };
                banner.SubItems.Add($"100% Tracker — {multiLeftTotal} multi + {missingItems.Count} unique left");
                banner.SubItems.Add("Click here or the ring again to return to Area view");
                _lvLoot.Items.Add(banner);

                foreach (var (mName, rows, cls) in multiSections)
                {
                    int done = rows.Count(r => r.Collected);
                    int total = rows.Count;
                    bool allDone = done == total;
                    string folderKey = $"__MISSING__|{mName}";
                    bool expanded = _expandedMultiFolders.Contains(folderKey);
                    var visibleChildren = rows.Where(c => !hideDone || !c.Collected).ToList();
                    Color accent = ItemClassifier.GetDisplayColor(cls, _settings.Colors, sm, ramActive);
                    Color frameCol = allDone ? Ds2Theme.Success : accent;
                    string catTag = (cls.IsImportant ? "★ " : "") + ItemClassifier.GetShortTag(cls);

                    var folderRow = new ListViewItem($"{(expanded ? "▾" : "▸")} {catTag}")
                    {
                        Tag = new MultiFolderTag(folderKey, mName, frameCol, expanded, visibleChildren.Count > 0),
                        ForeColor = frameCol,
                        BackColor = cls.IsImportant && !allDone ? ItemClassifier.GetImportantBgColor(_settings.Colors) : Ds2Theme.BgSurface
                    };
                    folderRow.SubItems.Add($"{mName}  ({done}/{total})");
                    folderRow.SubItems.Add(allDone
                        ? $"All {total}/{total} NG locations collected ✓"
                        : $"{total - done} left (NG fixed) — click to {(expanded ? "collapse" : "expand")}");
                    _lvLoot.Items.Add(folderRow);

                    if (expanded)
                    {
                        for (int i = 0; i < visibleChildren.Count; i++)
                            AddLootRow(visibleChildren[i], true, sm, ramActive, ownedUniqueKeys, frameCol, i == visibleChildren.Count - 1);
                    }
                }

                foreach (var entry in missingItems) AddLootRow(entry.Item, true, sm, ramActive, ownedUniqueKeys);

                _lblSearchCount.Text = $"{missingItems.Count + multiLeftTotal} left";
                ResizeLootColumns();
                _lvLoot.EndScrollLock(savedTop, preserveScroll);
                return;
            }

            if (_mode == BrowseMode.Area)
            {
                if (_cmbArea.SelectedItem == null) { _lvLoot.EndScrollLock(savedTop, false); return; }
                string area = _cmbArea.SelectedItem.ToString()!;

                var classified = allLoot
                    .Where(x => GetEffectiveArea(x).Equals(area, StringComparison.OrdinalIgnoreCase) && MatchesSourceFilter(x.SourceType) && PassesNgFilter(x))
                    .Select(x => (Item: x, Cls: ItemClassifier.Classify(x.GameItemId, x.Name, x.SourceType, x.Tier)))
                    .Where(x => MatchesCategoryFilter(x.Cls, sm, ramActive))
                    .OrderBy(x => x.Item.Collected).ThenByDescending(x => x.Cls.IsImportant).ThenBy(x => (int)x.Cls.Category).ThenBy(x => x.Item.Id)
                    .ToList();

                var nonNpc = classified.Where(x => x.Item.SourceType != "NPC").ToList();
                var npcGroups = classified.Where(x => x.Item.SourceType == "NPC")
                    .GroupBy(x => string.IsNullOrWhiteSpace(x.Item.Vendor) ? "NPC" : x.Item.Vendor.Trim(), StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

                var worldGroups = nonNpc.Where(x => x.Item.SourceType == "World")
                    .GroupBy(x => x.Item.Name, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.Select(z => z.Item).ToList(), StringComparer.OrdinalIgnoreCase);

                var emittedMulti = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var entry in nonNpc)
                {
                    var loot = entry.Item; var cls = entry.Cls;
                    if (loot.SourceType == "World" && worldGroups.TryGetValue(loot.Name, out var grp) && grp.Count >= 2)
                    {
                        if (!emittedMulti.Add(loot.Name)) continue;
                        int done = grp.Count(x => IsEffectivelyDone(x, ownedUniqueKeys)), total = grp.Count;
                        bool allDone = done == total;
                        if (hideDone && allDone) continue;

                        string folderKey = $"{area}|{loot.Name}";
                        bool expanded = _expandedMultiFolders.Contains(folderKey);
                        var visibleChildren = grp.Where(c => !hideDone || !IsEffectivelyDone(c, ownedUniqueKeys)).ToList();
                        Color accent = ItemClassifier.GetDisplayColor(cls, _settings.Colors, sm, ramActive);
                        Color frameCol = allDone ? Ds2Theme.TextDim : accent;
                        string catTag = (cls.IsImportant ? "★ " : "") + ItemClassifier.GetShortTag(cls);

                        var folderRow = new ListViewItem($"{(expanded ? "▾" : "▸")} {catTag}")
                        {
                            Tag = new MultiFolderTag(folderKey, loot.Name, frameCol, expanded, visibleChildren.Count > 0),
                            ForeColor = frameCol,
                            BackColor = cls.IsImportant && !allDone ? ItemClassifier.GetImportantBgColor(_settings.Colors) : Ds2Theme.BgSurface
                        };
                        folderRow.SubItems.Add($"{loot.Name}  ({done}/{total})");
                        folderRow.SubItems.Add($"{total} locations — click to {(expanded ? "collapse" : "expand")}");
                        _lvLoot.Items.Add(folderRow);

                        if (expanded)
                        {
                            for (int i = 0; i < visibleChildren.Count; i++)
                                AddLootRow(visibleChildren[i], false, sm, ramActive, ownedUniqueKeys, frameCol, i == visibleChildren.Count - 1);
                        }
                    }
                    else if (!hideDone || !IsEffectivelyDone(loot, ownedUniqueKeys)) AddLootRow(loot, false, sm, ramActive, ownedUniqueKeys);
                }

                foreach (var group in npcGroups)
                {
                    int done = group.Count(x => IsEffectivelyDone(x.Item, ownedUniqueKeys)), total = group.Count();
                    if (hideDone && done == total) continue;
                    string folderKey = $"{area}|{group.Key}";
                    bool expanded = _expandedNpcFolders.Contains(folderKey), isMoved = _settings.MovedNpcs.ContainsKey(group.Key);
                    var visibleChildren = group.Where(x => !hideDone || !IsEffectivelyDone(x.Item, ownedUniqueKeys)).ToList();
                    var folderRow = new ListViewItem(expanded ? "▾" : "▸")
                    {
                        Tag = new NpcFolderTag(folderKey, group.Key, area, expanded, visibleChildren.Count > 0),
                        ForeColor = Ds2Theme.Gold,
                        BackColor = Ds2Theme.BgSurface
                    };
                    folderRow.SubItems.Add($"{group.Key} [NPC]{(isMoved ? " (Moved)" : "")}  ({done}/{total})");
                    folderRow.SubItems.Add(MovableNpcCatalog.FindRule(group.Key) != null ? "Click: expand  |  Right-click: move NPC" : "Click to expand shop");
                    _lvLoot.Items.Add(folderRow);

                    if (expanded)
                    {
                        for (int i = 0; i < visibleChildren.Count; i++)
                            AddLootRow(visibleChildren[i].Item, false, sm, ramActive, ownedUniqueKeys, Ds2Theme.Gold, i == visibleChildren.Count - 1);
                    }
                }
            }
            else
            {
                if (_cmbVendor.SelectedItem is not VendorOption opt) { _lvLoot.EndScrollLock(savedTop, false); return; }
                string type = _mode == BrowseMode.NPC ? "NPC" : "Cov";
                var rawVendorItems = _db.GetLootByVendor(type, opt.Key, hideJunk: false);
                var prog = GetFarmProgress(type, opt.Key, rawVendorItems);
                if (prog.HasBanner)
                {
                    var banner = new ListViewItem(prog.TagText) { Tag = new InfoBannerTag(opt.Key), ForeColor = prog.IsMaxed ? Ds2Theme.Success : Ds2Theme.Gold, BackColor = Ds2Theme.BgSurfaceAlt };
                    banner.SubItems.Add(prog.LeftText); banner.SubItems.Add(prog.RightText);
                    _lvLoot.Items.Add(banner);
                }
                var items = rawVendorItems.Where(PassesNgFilter)
                    .Select(x => (Item: x, Cls: ItemClassifier.Classify(x.GameItemId, x.Name, x.SourceType, x.Tier)))
                    .Where(x => MatchesCategoryFilter(x.Cls, sm, ramActive))
                    .OrderBy(x => x.Item.Collected).ThenByDescending(x => x.Cls.IsImportant).ThenBy(x => (int)x.Cls.Category).ThenBy(x => x.Item.Id).ToList();
                foreach (var entry in items) if (!hideDone || !IsEffectivelyDone(entry.Item, ownedUniqueKeys)) AddLootRow(entry.Item, true, sm, ramActive, ownedUniqueKeys);
            }

            ResizeLootColumns();
            _lvLoot.EndScrollLock(savedTop, preserveScroll);
        }

        private void AddLootRow(LootItem loot, bool showAreaInSource, int sm, bool ramActive, HashSet<string> ownedUniqueKeys, Color? folderFrameColor = null, bool isLastInFolder = false)
        {
            var cls = ItemClassifier.Classify(loot.GameItemId, loot.Name, loot.SourceType, loot.Tier);
            string tag = (cls.IsImportant ? "★ " : "") + ItemClassifier.GetShortTag(cls);
            string pinMark = _settings.PinnedLootIds.Contains(loot.Id) ? "📌 " : "";
            string displayName = $"{pinMark}{loot.Name}";
            string sourceText = showAreaInSource ? $"[{GetEffectiveArea(loot)}] {loot.Source}" : loot.Source;

            bool ownedElsewhere = IsOwnedElsewhere(loot, ownedUniqueKeys);

            Color accent = loot.Collected ? Ds2Theme.TextDim : ItemClassifier.GetDisplayColor(cls, _settings.Colors, sm, ramActive);
            Color bg = loot.Collected ? Ds2Theme.BgCanvas : (cls.IsImportant ? ItemClassifier.GetImportantBgColor(_settings.Colors) : (cls.IsBossSoul ? ItemClassifier.GetBossSoulBgColor(_settings.Colors) : Ds2Theme.BgCanvas));

            string ownedTip = ownedElsewhere ? "\n✓ Already owned (starting class or another copy)" : "";
            var row = new ListViewItem(tag)
            {
                Tag = new LootRowMeta(loot, tag, displayName, sourceText, accent, bg, cls.IsImportant, cls.IsBossSoul, ownedElsewhere, folderFrameColor, isLastInFolder),
                ToolTipText = $"{loot.Name}\n{loot.Source} ({GetEffectiveArea(loot)}){ownedTip}\nRight-click to Pin/Unpin on Mini-HUD"
            };
            row.SubItems.Add(displayName); row.SubItems.Add(sourceText);
            _lvLoot.Items.Add(row);
        }

        private void ShowLootItemMenu(LootItem loot, Point clickPos)
        {
            var menu = new ContextMenuStrip { BackColor = Ds2Theme.BgSurface, ForeColor = Ds2Theme.TextPrimary };
            if (_settings.PinnedLootIds.Contains(loot.Id))
                menu.Items.Add(new ToolStripMenuItem($"Unpin \"{loot.Name}\" from Mini-HUD", null, (_, _) => { _settings.PinnedLootIds.Remove(loot.Id); _settings.Save(); SaveCurrentProfile(); RefreshMiniHudLoot(); RefreshList(true); }));
            else
                menu.Items.Add(new ToolStripMenuItem($"Pin \"{loot.Name}\" to Mini-HUD", null, (_, _) =>
                {
                    if (!_settings.PinnedLootIds.Contains(loot.Id)) _settings.PinnedLootIds.Add(loot.Id);
                    _settings.Save(); SaveCurrentProfile(); if (_miniHud != null && !_miniHud.Visible) ToggleMiniHud();
                    RefreshMiniHudLoot(); RefreshList(true);
                }));
            if (_settings.PinnedLootIds.Count > 1)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem("Clear Collected Pins", null, (_, _) => ClearCollectedPinnedItems()));
                menu.Items.Add(new ToolStripMenuItem("Clear All Pins", null, (_, _) => ClearAllPinnedItems()));
            }
            menu.Show(_lvLoot, clickPos);
        }

        private void ShowMoveNpcMenu(string vendorName, Point clickPos)
        {
            var rule = MovableNpcCatalog.FindRule(vendorName);
            bool alreadyMoved = _settings.MovedNpcs.ContainsKey(vendorName);
            if (rule == null && !alreadyMoved) return;
            var menu = new ContextMenuStrip { BackColor = Ds2Theme.BgSurface, ForeColor = Ds2Theme.TextPrimary };
            if (rule != null)
                foreach (string dest in rule.Destinations) { string t = dest; menu.Items.Add(new ToolStripMenuItem($"Move {vendorName} → {t}", null, (_, _) => { _settings.MovedNpcs[vendorName] = t; _settings.Save(); SaveCurrentProfile(); RefreshList(true); })); }
            if (alreadyMoved)
            {
                if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem($"Reset {vendorName} to Default Area", null, (_, _) => { _settings.MovedNpcs.Remove(vendorName); _settings.Save(); SaveCurrentProfile(); RefreshList(true); }));
            }
            menu.Show(_lvLoot, clickPos);
        }

        // =====================================================================
        // BOSSES & STATS DATA
        // =====================================================================
        private void ResizeBossColumns()
        {
            if (_isResizingBossColumns || _lvBosses == null || _lvBosses.Columns.Count < 5) return;
            int avail = _lvBosses.ClientSize.Width - 6; if (avail < 360) return;
            _isResizingBossColumns = true;
            try
            {
                int colHp = 68, colSouls = 76, rem = avail - colHp - colSouls, colBoss = (int)(rem * 0.36), colArea = (int)(rem * 0.28);
                _lvBosses.Columns[0].Width = colBoss; _lvBosses.Columns[1].Width = colArea;
                _lvBosses.Columns[2].Width = colHp; _lvBosses.Columns[3].Width = colSouls; _lvBosses.Columns[4].Width = Math.Max(100, rem - colBoss - colArea);
            }
            finally { _isResizingBossColumns = false; }
        }

        private Dictionary<string, LootItem> GetBossTradeLootMapFast()
        {
            var map = new Dictionary<string, LootItem>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(_db.DbPath)) return map;
            try
            {
                using var conn = new SqliteConnection($"Data Source={_db.DbPath};Mode=ReadOnly"); conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT Id, Area, Name, Source, SourceType, Vendor, Tier, GameItemId, Collected FROM LootItems WHERE SourceType = 'Boss' OR Vendor LIKE '%Straid%' OR Vendor LIKE '%Ornifex%';";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var item = new LootItem { Id = r.GetInt32(0), Area = r.GetString(1), Name = r.GetString(2), Source = r.GetString(3), SourceType = r.GetString(4), Vendor = r.GetString(5), Tier = r.GetInt32(6), GameItemId = r.GetInt64(7), Collected = r.GetInt32(8) == 1 };
                    string key = NormalizeSearch(item.Name).Replace(" ", "");
                    if (!map.TryGetValue(key, out var ex) || (ex.SourceType != "Boss" && item.SourceType == "Boss")) map[key] = item;
                }
            }
            catch { }
            return map;
        }

        private void RefreshBossesTab(bool preserveScroll = false, BossSection? anchorSection = null, string? anchorBossId = null, int anchorVisualOffset = 0)
        {
            if (_lvBosses == null) return;
            int savedTop = _lvBosses.BeginScrollLock();
            _lvBosses.Items.Clear();

            var lootByNormName = GetBossTradeLootMapFast();
            int defeatedTotal = BossCatalog.All.Count(b => _settings.DefeatedBossIds.Contains(b.Id));
            _lblBossProgress.Text = $"{defeatedTotal} / {BossCatalog.All.Count} Defeated";
            if (_lblBossProgress.Parent != null) _lblBossProgress.Location = new Point(_lblBossProgress.Parent.ClientSize.Width - _lblBossProgress.Width - 14, 11);

            int anchoredNewIdx = -1;

            foreach (var sec in new[] { BossSection.BaseGame, BossSection.SunkenKing, BossSection.OldIronKing, BossSection.IvoryKing })
            {
                if (_bossFilter == BossFilterMode.Base && sec != BossSection.BaseGame) continue;
                if (_bossFilter == BossFilterMode.Dlc && sec == BossSection.BaseGame) continue;

                var sectionBosses = BossCatalog.All.Where(b => b.Section == sec && (!_settings.HideKilledBosses || !_settings.DefeatedBossIds.Contains(b.Id))).ToList();
                if (sectionBosses.Count == 0) continue;

                if (_lvBosses.Items.Count > 0)
                {
                    var spacer = new ListViewItem("") { Tag = new BossSpacerTag() };
                    for (int s = 0; s < 4; s++) spacer.SubItems.Add("");
                    _lvBosses.Items.Add(spacer);
                }

                int secDone = BossCatalog.All.Count(b => b.Section == sec && _settings.DefeatedBossIds.Contains(b.Id));
                int secTotal = BossCatalog.All.Count(b => b.Section == sec);
                bool collapsed = _collapsedBossSections.Contains(sec);

                var hdr = new ListViewItem(BossCatalog.GetSectionTitle(sec)) { Tag = new BossSectionHeaderTag(sec, secDone, secTotal, collapsed) };
                hdr.SubItems.Add($"{secDone} / {secTotal} Defeated"); hdr.SubItems.Add(""); hdr.SubItems.Add(""); hdr.SubItems.Add("");
                int hdrIdx = _lvBosses.Items.Add(hdr).Index;
                if (anchorSection.HasValue && anchorSection.Value == sec) anchoredNewIdx = hdrIdx;

                if (collapsed) continue;

                foreach (var boss in sectionBosses)
                {
                    bool defeated = _settings.DefeatedBossIds.Contains(boss.Id), hasTrades = boss.Trades.Length > 0, expanded = hasTrades && _expandedBossIds.Contains(boss.Id);
                    var log = _runStats.Data.BossLogs.LastOrDefault(l => l.BossName.Equals(boss.Name, StringComparison.OrdinalIgnoreCase));
                    string runCol = log != null ? $"Att {log.Attempts} | Hits {log.KillHits} | {(int)TimeSpan.FromSeconds(log.KillSeconds).TotalMinutes:00}:{TimeSpan.FromSeconds(log.KillSeconds).Seconds:00}"
                        : (!string.IsNullOrEmpty(boss.Notes) ? boss.Notes : (hasTrades ? $"{boss.Trades.Length} trade{(boss.Trades.Length > 1 ? "s" : "")} — click ▸" : "-"));

                    var row = new ListViewItem(boss.Name) { Tag = new BossRowTag(boss, defeated, hasTrades, expanded) };
                    row.SubItems.Add(boss.Area); row.SubItems.Add(boss.NgMaxHp > 0 ? boss.NgMaxHp.ToString("N0") : "-");
                    row.SubItems.Add(boss.NgSouls > 0 ? boss.NgSouls.ToString("N0") : "0"); row.SubItems.Add(runCol);
                    int rowIdx = _lvBosses.Items.Add(row).Index;
                    if (anchorBossId != null && boss.Id.Equals(anchorBossId, StringComparison.OrdinalIgnoreCase)) anchoredNewIdx = rowIdx;

                    if (expanded)
                        foreach (var trade in boss.Trades)
                        {
                            lootByNormName.TryGetValue(NormalizeSearch(trade.ItemName).Replace(" ", ""), out var dbItem);
                            var child = new ListViewItem(trade.ItemName) { Tag = new BossTradeRowTag(dbItem, trade, dbItem?.Collected == true) };
                            child.SubItems.Add($"Trader: {trade.Trader}"); child.SubItems.Add(""); child.SubItems.Add("");
                            child.SubItems.Add(trade.IsNgPlusSoul ? "NG+ Boss Soul" : boss.SoulName);
                            _lvBosses.Items.Add(child);
                        }
                }
            }

            ResizeBossColumns();
            int finalTop = anchoredNewIdx >= 0 ? Math.Max(0, anchoredNewIdx - anchorVisualOffset) : savedTop;
            _lvBosses.EndScrollLock(finalTop, preserveScroll);
        }

        private void EnsureStatsSplitAndColumns()
        {
            if (_statsSplit == null || _statsSplit.Width < 260) return;
            if (!_statsSplitInitialized)
            {
                int target = (int)(_statsSplit.Width * 0.44), min = _statsSplit.Panel1MinSize, max = _statsSplit.Width - _statsSplit.Panel2MinSize - _statsSplit.SplitterWidth;
                if (target >= min && target <= max) { _statsSplit.SplitterDistance = target; _statsSplitInitialized = true; }
            }
            ResizeStatsColumns();
        }

        private void ResizeStatsColumns()
        {
            if (_isResizingStatsColumns) return;
            _isResizingStatsColumns = true;
            try
            {
                if (_lvAreaStats != null && _lvAreaStats.Columns.Count >= 3)
                {
                    int w1 = _lvAreaStats.ClientSize.Width - 6;
                    if (w1 >= 160) { int colD = Math.Clamp((int)(w1 * 0.20), 54, 76), colH = Math.Clamp((int)(w1 * 0.20), 50, 76); _lvAreaStats.Columns[0].Width = Math.Max(60, w1 - colD - colH); _lvAreaStats.Columns[1].Width = colD; _lvAreaStats.Columns[2].Width = colH; }
                }
                if (_lvBossLog != null && _lvBossLog.Columns.Count >= 5)
                {
                    int w2 = _lvBossLog.ClientSize.Width - 6;
                    if (w2 >= 220) { int colHp = 60, colAtt = 44, colHits = 48, colTime = 62; _lvBossLog.Columns[0].Width = Math.Max(80, w2 - colHp - colAtt - colHits - colTime); _lvBossLog.Columns[1].Width = colHp; _lvBossLog.Columns[2].Width = colAtt; _lvBossLog.Columns[3].Width = colHits; _lvBossLog.Columns[4].Width = colTime; }
                }
            }
            finally { _isResizingStatsColumns = false; }
        }

        private void UpdateLiveStatsLabels()
        {
            var s = _lastRamSnap;
            if (!_settings.RamEnabled)
            {
                _lblCharSummary.Text = "Live Sync is OFF  ·  Save File Mode (.sl2)";
                _lblBuildStats.Text = "Enable Live Sync in Settings for live stats, Agility, Flynn & auto Hit/Death tracking.";
                _lblMapTelemetry.Text = "Checklist (.sl2 sync), Bosses, Weapons (Sandbox / Equal 40) & Spells work fully offline.";
            }
            else if (s == null || !s.InGame)
            {
                _lblCharSummary.Text = s?.Connected == true ? "Attached (Main Menu / Loading)" : "Waiting for DarkSoulsII.exe...";
                _lblBuildStats.Text = "Stats: -";
                _lblMapTelemetry.Text = "Location / Soul Memory Matchmaking: -";
            }
            else
            {
                var (tier, range, match) = SoulMemoryHelper.GetTierInfo(s.SoulMemory);
                var (agl, iframes, nextAgl) = AgilityHelper.GetInfo(s.Adp, s.Atn);

                int effVit = Math.Clamp(s.Vit + (s.StatBonuses?.Vit ?? 0), 1, 99);
                int drg = s.EquippedRings?.DragonRingTier ?? 0;
                int rs = s.EquippedRings?.RoyalSoldierTier ?? 0;
                int flynnBonus = ArCalculator.GetFlynnBonus(effVit, drg, rs);
                string ringNote = (drg > 0 ? $"+Drg{drg}" : "") + (rs > 0 ? $"+RS" : "");
                string flynnTxt = flynnBonus >= 50 ? "Flynn: +50" : $"Flynn: +{flynnBonus} (VIT {effVit}{ringNote})";

                string? startCls = RamWatcher.GetStartingClassName(s.StartingClassId);
                string clsTag = string.IsNullOrEmpty(startCls) ? "" : $" ({startCls})";
                _lblCharSummary.Text = $"{s.CharName}{clsTag}  |  SL {s.Level}  |  HP {s.Hp}/{s.HollowMaxHp} (Base {s.BaseMaxHp})  |  Souls: {s.Souls:N0}  |  SM: {s.SoulMemory:N0} [T{tier}: {range}]";
                _lblBuildStats.Text = $"VGR:{s.Vgr} END:{s.End} VIT:{effVit} ATN:{s.Atn} STR:{s.Str} DEX:{s.Dex} INT:{s.IntStat} FTH:{s.Fth} ADP:{s.Adp}  |  AGL:{agl} ({iframes}f, {nextAgl})  |  {flynnTxt}";
                _lblMapTelemetry.Text = $"Area: {(string.IsNullOrEmpty(s.GameArea) ? "-" : s.GameArea)}  |  {match}";
            }

            string curArea = GetActiveAreaName(); var (ad, ah) = _runStats.PeekAreaStat(curArea);
            _lblCounters.Text = $"Total Deaths: {_runStats.Data.TotalDeaths} ({curArea}: {ad})   |   Total Hits: {_runStats.Data.TotalHits} ({curArea}: {ah})";
            UpdateBossLiveLabel();
        }

        private void UpdateBossLiveLabel()
        {
            if (_runStats.IsBossInArena)
            {
                var el = _runStats.GetActiveBossElapsed();
                _lblBossLive.ForeColor = Ds2Theme.Gold;
                _lblBossLive.Text = $"LIVE: {_runStats.ActiveBossName}{(_runStats.ActiveBossMaxHp > 0 ? $" [{_runStats.ActiveBossCurHp}/{_runStats.ActiveBossMaxHp}]" : "")} | Att {_runStats.ActiveBossAttempts} | Hits {_runStats.ActiveBossAttemptHits} | {(int)el.TotalMinutes:00}:{el.Seconds:00}";
            }
            else { _lblBossLive.ForeColor = Ds2Theme.TextDim; _lblBossLive.Text = _settings.RamEnabled ? "Auto-Boss Ready" : "Manual Boss Timer"; }
        }

        private void RefreshStatsTab()
        {
            UpdateLiveStatsLabels();
            _lvAreaStats.BeginUpdate(); _lvAreaStats.Items.Clear();
            foreach (var kvp in _runStats.Data.AreaStats.OrderByDescending(x => x.Value.Deaths).ThenByDescending(x => x.Value.Hits))
            {
                var row = new ListViewItem(kvp.Key); row.SubItems.Add(kvp.Value.Deaths.ToString()); row.SubItems.Add(kvp.Value.Hits.ToString()); _lvAreaStats.Items.Add(row);
            }
            _lvAreaStats.EndUpdate();

            _lvBossLog.BeginUpdate(); _lvBossLog.Items.Clear();
            foreach (var b in _runStats.Data.BossLogs)
            {
                var ts = TimeSpan.FromSeconds(b.KillSeconds);
                var row = new ListViewItem(b.BossName); row.SubItems.Add(b.MaxHp > 0 ? b.MaxHp.ToString() : "-"); row.SubItems.Add(b.Attempts.ToString()); row.SubItems.Add(b.KillHits.ToString()); row.SubItems.Add($"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}"); _lvBossLog.Items.Add(row);
            }
            _lvBossLog.EndUpdate(); ResizeStatsColumns();
        }

        // =====================================================================
        // ACTIONS, TOOLS & SEARCH
        // =====================================================================
        private void OpenColorSettings()
        {
            using var dlg = new ColorSettingsDialog(_settings.Colors, () => _settings.CustomColors, custom => { _settings.CustomColors = custom; _settings.Save(); },
                () => { _settings.Save(); UpdateFilterPillsVisual(); RefreshList(true); RefreshMiniHudLoot(); });
            dlg.TopMost = this.TopMost; dlg.ShowDialog(this);
        }

        private void StartBossManual() { string b = _txtBossName.Text.Trim(); _runStats.EnterBossArena(string.IsNullOrEmpty(b) ? $"Boss ({GetActiveAreaName()})" : b, GetActiveAreaName()); RefreshStatsTab(); UpdateMiniHudDisplay(); }
        private void CompleteBossKill()
        {
            if (!_runStats.IsBossInArena) return;
            var entry = _runStats.CompleteBossKill();
            if (entry != null) { MarkBossDefeatedInCatalog(entry.BossName, entry.MaxHp, entry.Area); _txtBossName.Clear(); RefreshStatsTab(); UpdateProgressRing(); if (_activeTab == MainTab.Bosses) RefreshBossesTab(true); UpdateMiniHudDisplay(); }
        }
        private void MarkBossDefeatedInCatalog(string bossName, int maxHp, string area) { var m = BossCatalog.Match(bossName, maxHp, area); if (m != null && _settings.DefeatedBossIds.Add(m.Id)) { _settings.Save(); SaveCurrentProfile(); } }
        private void CancelBossAttempt() { _runStats.CancelBoss(); RefreshStatsTab(); UpdateMiniHudDisplay(); }

        private void ExportRunTxt()
        {
            try
            {
                string charDisplay = !string.IsNullOrWhiteSpace(_activeProfileName)
                    ? _activeProfileName
                    : (_settings.RamEnabled && _lastRamSnap?.InGame == true ? _lastRamSnap.CharName : (_lastSaveStatus?.CharacterName ?? "-"));
                string path = _runStats.ExportSummaryTxt(charDisplay,
                    _settings.RamEnabled && _lastRamSnap?.InGame == true ? _lastRamSnap.SoulMemory : 0, _db.GetCollectedCount(), _db.GetAllLoot().Count);
                MessageBox.Show($"Run summary exported:\n{path}", "Export Run Summary", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show($"Export failed:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private void ResetRunStats()
        {
            if (MessageBox.Show("Reset all Death/Hit counters and Boss logs for the current character?", "Reset Counters", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            { _runStats.ResetAll(); RefreshStatsTab(); UpdateMiniHudDisplay(); }
        }

        private bool HasAnyBackup() => _db.HasBackup() || _settings.BackupDefeatedBossIds.Count > 0 || _settings.BackupMovedNpcs.Count > 0;
        private void UpdateUndoButtonState() { bool hb = HasAnyBackup(); _btnUndo.Enabled = hb; _btnUndo.ForeColor = hb ? Ds2Theme.Info : Ds2Theme.TextDim; }

        private void BtnReset_Click(object? sender, EventArgs e)
        {
            if (_db.GetCollectedCount() == 0 && _settings.DefeatedBossIds.Count == 0 && _settings.MovedNpcs.Count == 0) { MessageBox.Show("Nothing is checked or modified right now.", "Reset Run", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (MessageBox.Show("Reset all collected loot, defeated bosses, and moved NPCs for the current character?\n(A backup will be saved so you can Undo.)", "Reset Run", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _db.ResetAllCollected();
                _settings.BackupDefeatedBossIds = new HashSet<string>(_settings.DefeatedBossIds, StringComparer.OrdinalIgnoreCase);
                _settings.BackupMovedNpcs = new Dictionary<string, string>(_settings.MovedNpcs, StringComparer.OrdinalIgnoreCase);
                _settings.DefeatedBossIds.Clear(); _settings.MovedNpcs.Clear(); _settings.PinnedLootIds.Clear(); _settings.Save();
                SaveCurrentProfile();
                _ramWatcher?.ResetSessionCache();
                if (_mode != BrowseMode.Area) LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov", (_cmbVendor.SelectedItem as VendorOption)?.Key);
                RefreshList(false); RefreshBossesTab(false); RefreshMiniHudLoot(); UpdateProgressRing(); UpdateUndoButtonState();
            }
        }

        private void BtnUndo_Click(object? sender, EventArgs e)
        {
            if (!HasAnyBackup()) return;
            if ((_db.GetCollectedCount() > 0 || _settings.DefeatedBossIds.Count > 0 || _settings.MovedNpcs.Count > 0) &&
                MessageBox.Show("Replace current loot checkmarks, bosses, and moved NPCs with last backup?", "Undo Reset", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            if (_db.HasBackup()) _db.RestoreFromBackup();
            _settings.DefeatedBossIds = new HashSet<string>(_settings.BackupDefeatedBossIds, StringComparer.OrdinalIgnoreCase);
            _settings.MovedNpcs = new Dictionary<string, string>(_settings.BackupMovedNpcs, StringComparer.OrdinalIgnoreCase);
            _settings.BackupDefeatedBossIds.Clear(); _settings.BackupMovedNpcs.Clear(); _settings.Save();
            SaveCurrentProfile();
            if (_mode != BrowseMode.Area) LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov", (_cmbVendor.SelectedItem as VendorOption)?.Key);
            RefreshList(true); RefreshBossesTab(true); RefreshMiniHudLoot(); UpdateProgressRing(); UpdateUndoButtonState();
        }

        private void BtnReloadJson_Click(object? sender, EventArgs e)
        {
            if (!File.Exists(_db.JsonPath)) { MessageBox.Show($"File not found:\n{_db.JsonPath}", "Repair Database", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            try
            {
                string? curArea = _cmbArea.SelectedItem?.ToString(), curVendor = (_cmbVendor.SelectedItem as VendorOption)?.Key;
                var (total, preserved) = _db.ReloadFromJsonPreservingCollected(_db.JsonPath);
                ApplyCustomTierOverrides(); LoadAreasDropdown(curArea);
                if (_mode != BrowseMode.Area) LoadVendorDropdown(_mode == BrowseMode.NPC ? "NPC" : "Cov", curVendor);
                SaveCurrentProfile();
                UpdateUndoButtonState(); RefreshList(true); RefreshBossesTab(true); RefreshMiniHudLoot(); UpdateProgressRing();
                _ramWatcher?.ReloadMetadata();
                if (!_settings.RamEnabled) _saveWatcher?.SyncNow();
                MessageBox.Show($"Database repaired from loot_data.json.\n\nTotal Items: {total}\nPreserved Checkmarks: {preserved}", "Repair Database", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show($"Reload failed:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private string GetActiveAreaName() => _settings.RamEnabled && !string.IsNullOrEmpty(_ramWatcher?.CurrentGameArea) ? _ramWatcher.CurrentGameArea : (_cmbArea.SelectedItem?.ToString() ?? "Majula");

        private static Point ClampToVirtualScreen(int x, int y, int w, int h)
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            return new Point(Math.Clamp(x, vs.Left, Math.Max(vs.Left, vs.Right - Math.Min(w, 160))), Math.Clamp(y, vs.Top, Math.Max(vs.Top, vs.Bottom - Math.Min(h, 80))));
        }

        private static string NormalizeSearch(string s)
        {
            var sb = new StringBuilder(s.Length); bool prevSpace = false;
            foreach (char ch in s.ToLowerInvariant())
            {
                if (ch == '\'' || ch == '’' || ch == '`') continue;
                if (ch == '-' || ch == '/' || ch == '_' || ch == ',' || ch == '(' || ch == ')' || ch == '[' || ch == ']' || char.IsWhiteSpace(ch))
                { if (!prevSpace && sb.Length > 0) { sb.Append(' '); prevSpace = true; } continue; }
                sb.Append(ch); prevSpace = false;
            }
            return sb.ToString().TrimEnd();
        }

        private static int GetMaxFuzzyDist(int len) => len <= 3 ? 0 : (len <= 5 ? 1 : (len <= 8 ? 2 : 3));

        private static int MatchSearchScore(string itemName, string normQ, string compactQ, string[] qTokens)
        {
            string normName = NormalizeSearch(itemName), compactName = normName.Replace(" ", "");
            if (normName == normQ || compactName == compactQ) return 0;
            if (normName.StartsWith(normQ)) return 1;
            string[] nameWords = normName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (nameWords.Any(w => w.StartsWith(normQ))) return 2;
            if (normName.Contains(normQ) || compactName.Contains(compactQ)) return 3;

            if (qTokens.Length == 1)
            {
                int maxDist = GetMaxFuzzyDist(compactQ.Length); if (maxDist == 0) return -1;
                int bestDist = DamerauLevenshtein(compactQ, compactName, maxDist);
                foreach (string w in nameWords) bestDist = Math.Min(bestDist, DamerauLevenshtein(compactQ, w, maxDist));
                return bestDist <= maxDist ? 10 + bestDist : -1;
            }
            int totalDist = 0;
            foreach (string qt in qTokens)
            {
                if (nameWords.Any(w => w.Contains(qt)) || normName.Contains(qt)) continue;
                int maxD = GetMaxFuzzyDist(qt.Length); if (maxD == 0) return -1;
                int minD = maxD + 1;
                foreach (string w in nameWords) minD = Math.Min(minD, DamerauLevenshtein(qt, w, maxD));
                if (minD > maxD) return -1;
                totalDist += minD;
            }
            return 20 + totalDist;
        }

        private static int DamerauLevenshtein(string a, string b, int maxAllowed)
        {
            int n = a.Length, m = b.Length;
            if (Math.Abs(n - m) > maxAllowed) return maxAllowed + 1;
            if (n == 0) return m; if (m == 0) return n;
            var d = new int[n + 1, m + 1];
            for (int i = 0; i <= n; i++) d[i, 0] = i;
            for (int j = 0; j <= m; j++) d[0, j] = j;
            for (int i = 1; i <= n; i++)
            {
                int rowMin = int.MaxValue;
                for (int j = 1; j <= m; j++)
                {
                    int val = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) val = Math.Min(val, d[i - 2, j - 2] + 1);
                    d[i, j] = val; if (val < rowMin) rowMin = val;
                }
                if (rowMin > maxAllowed) return maxAllowed + 1;
            }
            return d[n, m];
        }
    }

    internal sealed class AmbientPanel : Panel
    {
        private readonly bool _isSidebar;
        public AmbientPanel(bool isSidebar) { _isSidebar = isSidebar; this.DoubleBuffered = true; this.ResizeRedraw = true; }
        protected override void OnPaintBackground(PaintEventArgs e) => Ds2Theme.PaintAmbientBackdrop(e.Graphics, this.ClientRectangle, _isSidebar);
    }

    internal sealed class CompletionRingWidget : Control
    {
        private readonly Font _pctFont = new("Segoe UI", 14.5f, FontStyle.Bold);
        private readonly Font _subFont = new("Segoe UI", 7.1f, FontStyle.Bold);
        private int _lootDone, _lootTotal = 1, _bossDone, _bossTotal = 41;
        private bool _filterActive;

        public CompletionRingWidget()
        {
            this.SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            this.BackColor = Color.Transparent;
        }

        public void SetFilterActive(bool active) { if (_filterActive != active) { _filterActive = active; this.Invalidate(); } }
        public void SetProgress(int lootDone, int lootTotal, int bossDone, int bossTotal) { _lootDone = lootDone; _lootTotal = Math.Max(1, lootTotal); _bossDone = bossDone; _bossTotal = Math.Max(1, bossTotal); this.Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            float pct = Math.Clamp((float)_lootDone / _lootTotal, 0f, 1f);
            int d = 76; var ringRect = new Rectangle((this.Width - d) / 2, 4, d, d);

            if (_filterActive) { using var glow = new SolidBrush(Color.FromArgb(40, Ds2Theme.Accent)); g.FillEllipse(glow, ringRect); }
            using (var track = new Pen(Color.FromArgb(_filterActive ? 110 : 65, 255, 255, 255), 5.5f)) g.DrawEllipse(track, ringRect);
            if (pct > 0.002f) { using var arcPen = new Pen(Ds2Theme.Accent, 5.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawArc(arcPen, ringRect, -90f, pct * 360f); }

            TextRenderer.DrawText(g, $"{(int)Math.Round(pct * 100)}%", _pctFont, new Rectangle(ringRect.X, ringRect.Y + 14, ringRect.Width, 28), Ds2Theme.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, _filterActive ? "MISSING" : "COMPLETE", _subFont, new Rectangle(ringRect.X, ringRect.Y + 42, ringRect.Width, 14), _filterActive ? Ds2Theme.Accent : Ds2Theme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, $"Bosses {_bossDone}/{_bossTotal}  ·  {_lootDone}/{_lootTotal}", _subFont, new Rectangle(0, ringRect.Bottom + 3, this.Width, 14), Ds2Theme.AccentSoft, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing) { if (disposing) { _pctFont.Dispose(); _subFont.Dispose(); } base.Dispose(disposing); }
    }

    internal sealed class LootListView : DoubleBufferedListView
    {
        private readonly Font _hdrFont = new("Segoe UI", 8.4f, FontStyle.Bold);
        private readonly Font _rowFont = new("Segoe UI", 9.3f, FontStyle.Regular);
        private readonly Font _boldFont = new("Segoe UI", 9.3f, FontStyle.Bold);
        private readonly Font _strikeFont = new("Segoe UI", 9.3f, FontStyle.Strikeout);
        private readonly Font _tagFont = new("Segoe UI", 7.8f, FontStyle.Bold);
        private readonly ImageList _rowSpacer;

        public event Action<LootItem, bool>? LootCheckToggled;
        public event Action<object>? FolderToggled;
        public event Action<object, Point>? ItemRightClicked;

        public LootListView()
        {
            this.View = View.Details; this.OwnerDraw = true; this.CheckBoxes = false;
            this.FullRowSelect = true; this.MultiSelect = false; this.HideSelection = false;
            this.ShowItemToolTips = true; this.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            this.BackColor = Ds2Theme.BgCanvas; this.ForeColor = Ds2Theme.TextPrimary; this.BorderStyle = BorderStyle.None;
            _rowSpacer = new ImageList { ImageSize = new Size(1, 27) }; this.SmallImageList = _rowSpacer;
        }

        public void RefreshTheme() { this.BackColor = Ds2Theme.BgCanvas; this.Invalidate(true); }

        private static Color BlendColor(Color baseCol, Color tint, float amount)
        {
            int r = Math.Clamp((int)(baseCol.R + (tint.R - baseCol.R) * amount), 0, 255);
            int g = Math.Clamp((int)(baseCol.G + (tint.G - baseCol.G) * amount), 0, 255);
            int b = Math.Clamp((int)(baseCol.B + (tint.B - baseCol.B) * amount), 0, 255);
            return Color.FromArgb(r, g, b);
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using var bg = new SolidBrush(Ds2Theme.BgSurface); e.Graphics.FillRectangle(bg, e.Bounds);
            using var sep = new Pen(Ds2Theme.Border);
            e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", _hdrFont, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height), Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.Item == null) return;
            var rect = e.Bounds;
            bool isFirstCol = e.ColumnIndex == 0;
            bool isLastCol = e.ColumnIndex == this.Columns.Count - 1;
            if (isLastCol && rect.Right < this.ClientSize.Width)
                rect = new Rectangle(rect.X, rect.Y, this.ClientSize.Width - rect.X, rect.Height);

            Color bg;
            if (e.Item.Tag is Form1.LootRowMeta lm)
            {
                if (e.Item.Selected) bg = Ds2Theme.BgSurfaceAlt;
                else if (lm.IsImportant || lm.IsBossSoul) bg = lm.RowBg;
                else if (lm.FolderFrameColor.HasValue) bg = BlendColor(Ds2Theme.BgCanvas, lm.FolderFrameColor.Value, 0.055f);
                else bg = Ds2Theme.BgCanvas;
            }
            else
            {
                bg = e.Item.Selected ? Ds2Theme.BgSurfaceAlt : Ds2Theme.BgSurface;
            }

            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, rect);
            using (var sep = new Pen(Ds2Theme.Border)) e.Graphics.DrawLine(sep, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);

            if (e.Item.Tag is Form1.LootRowMeta meta)
            {
                bool done = meta.Item.Collected;
                bool inFolder = meta.FolderFrameColor.HasValue;

                if (isFirstCol)
                {
                    int cbLeft = rect.X + (inFolder ? 12 : 8);
                    var cb = new Rectangle(cbLeft, rect.Y + (rect.Height - 13) / 2, 13, 13);
                    using (var cbBg = new SolidBrush(done ? Ds2Theme.BgSurfaceAlt : Ds2Theme.BgCanvas)) e.Graphics.FillRectangle(cbBg, cb);
                    using (var cbPen = new Pen(done ? Ds2Theme.Success : Ds2Theme.TextDim, 1)) e.Graphics.DrawRectangle(cbPen, cb);
                    if (done) { using var ck = new Pen(Ds2Theme.Success, 1.8f); e.Graphics.DrawLine(ck, cb.X + 2, cb.Y + 6, cb.X + 5, cb.Y + 9); e.Graphics.DrawLine(ck, cb.X + 5, cb.Y + 9, cb.X + 10, cb.Y + 3); }
                    int tagLeft = cbLeft + 18;
                    TextRenderer.DrawText(e.Graphics, meta.Tag, _tagFont, new Rectangle(tagLeft, rect.Y, Math.Max(0, rect.Right - tagLeft - 2), rect.Height), done ? Ds2Theme.TextDim : meta.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
                }
                else
                {
                    string txt = e.ColumnIndex == 1 ? meta.DisplayName : meta.SourceText;
                    Font fnt = done ? _strikeFont : ((e.ColumnIndex == 1 && (meta.IsImportant || meta.IsBossSoul)) ? _boldFont : _rowFont);
                    Color fg = done ? Ds2Theme.TextDim : (e.ColumnIndex == 1 ? meta.Accent : Ds2Theme.TextMuted);
                    bool showSubtleCheck = e.ColumnIndex == 1 && !done && meta.OwnedElsewhere;
                    int leftPad = (e.ColumnIndex == 1 && inFolder) ? 10 : 6;
                    int rightPad = showSubtleCheck ? 24 : 10;
                    TextRenderer.DrawText(e.Graphics, txt, fnt, new Rectangle(rect.X + leftPad, rect.Y, Math.Max(0, rect.Width - leftPad - rightPad), rect.Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    if (showSubtleCheck)
                        TextRenderer.DrawText(e.Graphics, "✓", _tagFont, new Rectangle(rect.Right - 22, rect.Y, 16, rect.Height), Color.FromArgb(115, 175, 130), TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
                }

                if (inFolder)
                {
                    using var fp = new Pen(Color.FromArgb(130, meta.FolderFrameColor!.Value), 1);
                    int xL = isFirstCol ? rect.Left + 2 : rect.Left;
                    int xR = isLastCol ? rect.Right - 3 : rect.Right;
                    if (isFirstCol) e.Graphics.DrawLine(fp, xL, rect.Top, xL, rect.Bottom - 1);
                    if (isLastCol) e.Graphics.DrawLine(fp, xR, rect.Top, xR, rect.Bottom - 1);
                    if (meta.IsLastInFolder) e.Graphics.DrawLine(fp, xL, rect.Bottom - 1, xR, rect.Bottom - 1);
                }
                return;
            }

            if (isFirstCol && e.Item.Tag is Form1.MultiFolderTag)
            {
                TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", _tagFont, new Rectangle(rect.X + 8, rect.Y, Math.Max(0, rect.Width - 10), rect.Height), e.Item.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
            else
            {
                Color sCol = e.ColumnIndex == 2 ? Ds2Theme.TextMuted : e.Item.ForeColor;
                TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", e.ColumnIndex <= 1 ? _boldFont : _rowFont, new Rectangle(rect.X + (isFirstCol ? 10 : 6), rect.Y, Math.Max(0, rect.Width - 12), rect.Height), sCol, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }

            Color? headerFrameCol = e.Item.Tag switch
            {
                Form1.MultiFolderTag mf when mf.IsExpanded && mf.HasVisibleChildren => mf.AccentColor,
                Form1.NpcFolderTag nf when nf.IsExpanded && nf.HasVisibleChildren => Ds2Theme.Gold,
                _ => null
            };
            if (headerFrameCol.HasValue)
            {
                using var fp = new Pen(Color.FromArgb(130, headerFrameCol.Value), 1);
                int xL = isFirstCol ? rect.Left + 2 : rect.Left;
                int xR = isLastCol ? rect.Right - 3 : rect.Right;
                e.Graphics.DrawLine(fp, xL, rect.Top, xR, rect.Top);
                if (isFirstCol) e.Graphics.DrawLine(fp, xL, rect.Top, xL, rect.Bottom);
                if (isLastCol) e.Graphics.DrawLine(fp, xR, rect.Top, xR, rect.Bottom);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var hit = this.HitTest(e.Location);
            if (hit.Item?.Tag != null)
            {
                if (e.Button == MouseButtons.Right) { ItemRightClicked?.Invoke(hit.Item.Tag, e.Location); return; }
                if (e.Button == MouseButtons.Left)
                {
                    if (hit.Item.Tag is Form1.LootRowMeta meta && e.X <= (meta.FolderFrameColor.HasValue ? 32 : 28)) { LootCheckToggled?.Invoke(meta.Item, !meta.Item.Collected); return; }
                    if (hit.Item.Tag is Form1.NpcFolderTag || hit.Item.Tag is Form1.MultiFolderTag || hit.Item.Tag is Form1.InfoBannerTag) { FolderToggled?.Invoke(hit.Item.Tag); return; }
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            var hit = this.HitTest(e.Location);
            if (hit.Item?.Tag is Form1.LootRowMeta meta && e.X > (meta.FolderFrameColor.HasValue ? 32 : 28)) LootCheckToggled?.Invoke(meta.Item, !meta.Item.Collected);
        }

        protected override void Dispose(bool disposing) { if (disposing) { _hdrFont.Dispose(); _rowFont.Dispose(); _boldFont.Dispose(); _strikeFont.Dispose(); _tagFont.Dispose(); _rowSpacer.Dispose(); } base.Dispose(disposing); }
    }

    internal sealed class DarkDetailsListView : DoubleBufferedListView
    {
        private readonly Color _primaryFore;
        private readonly Font _hdrFont = new("Segoe UI", 8.4f, FontStyle.Bold);
        private readonly Font _rowFont = new("Segoe UI", 9.0f, FontStyle.Regular);
        private readonly ImageList _spacer;

        public DarkDetailsListView(Color primaryFore)
        {
            _primaryFore = primaryFore; this.View = View.Details; this.OwnerDraw = true; this.FullRowSelect = true;
            this.HeaderStyle = ColumnHeaderStyle.Nonclickable; this.BackColor = Ds2Theme.BgCanvas; this.ForeColor = primaryFore; this.BorderStyle = BorderStyle.None;
            _spacer = new ImageList { ImageSize = new Size(1, 25) }; this.SmallImageList = _spacer;
        }

        public void RefreshTheme() { this.BackColor = Ds2Theme.BgCanvas; this.Invalidate(true); }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            using var bg = new SolidBrush(Ds2Theme.BgSurface); e.Graphics.FillRectangle(bg, e.Bounds);
            using var sep = new Pen(Ds2Theme.Border); e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", _hdrFont, new Rectangle(e.Bounds.X + 7, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height), Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.Item == null) return;
            var rect = e.Bounds;
            if (e.ColumnIndex == this.Columns.Count - 1 && rect.Right < this.ClientSize.Width) rect = new Rectangle(rect.X, rect.Y, this.ClientSize.Width - rect.X, rect.Height);
            using (var bg = new SolidBrush(e.Item.Selected ? Ds2Theme.BgSurfaceAlt : Ds2Theme.BgCanvas)) e.Graphics.FillRectangle(bg, rect);
            using (var sep = new Pen(Ds2Theme.Border)) e.Graphics.DrawLine(sep, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", _rowFont, new Rectangle(rect.X + 7, rect.Y, Math.Max(0, rect.Width - 10), rect.Height), e.ColumnIndex == 0 ? _primaryFore : Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing) { if (disposing) { _hdrFont.Dispose(); _rowFont.Dispose(); _spacer.Dispose(); } base.Dispose(disposing); }
    }

    internal sealed class ColorSettingsDialog : Form
    {
        private readonly ColorPaletteConfig _palette;
        private readonly Func<int[]> _getCustomColors;
        private readonly Action<int[]> _setCustomColors;
        private readonly Action _onChanged;
        private readonly List<(Func<string> GetHex, Action<string> SetHex, Button Swatch)> _rows = new();

        public ColorSettingsDialog(ColorPaletteConfig palette, Func<int[]> getCustomColors, Action<int[]> setCustomColors, Action onChanged)
        {
            _palette = palette; _getCustomColors = getCustomColors; _setCustomColors = setCustomColors; _onChanged = onChanged;
            this.Text = "Customize Category Colors"; this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false; this.MinimizeBox = false; this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = Ds2Theme.BgCanvas; this.ForeColor = Ds2Theme.TextPrimary; this.ClientSize = new Size(340, 462);
            this.HandleCreated += (_, _) => Ds2Theme.EnableDarkTitleBar(this.Handle);

            var entries = new (string Label, Func<string> Get, Action<string> Set)[]
            {
                ("★ Important (Estus, Slab, Brightbug...)", () => _palette.Important, v => _palette.Important = v),
                ("★ Important Row Background",              () => _palette.ImportantBg, v => _palette.ImportantBg = v),
                ("Key (Keys, DLC Keys, Progression)",       () => _palette.Key, v => _palette.Key = v),
                ("Spells (Sorcery / Miracle / Pyro / Hex)", () => _palette.Spells, v => _palette.Spells = v),
                ("Rings",                                   () => _palette.Rings, v => _palette.Rings = v),
                ("Weapons & Shields",                       () => _palette.Weapons, v => _palette.Weapons = v),
                ("Armor",                                   () => _palette.Armor, v => _palette.Armor = v),
                ("Upgrades (Normal Stones)",                () => _palette.Upgrades, v => _palette.Upgrades = v),
                ("Human Effigy",                            () => _palette.Effigy, v => _palette.Effigy = v),
                ("Boss Souls (Checklist Text)",             () => _palette.BossSoul, v => _palette.BossSoul = v),
                ("Boss Souls (Checklist Row Bg)",           () => _palette.BossSoulBg, v => _palette.BossSoulBg = v),
                ("Valuable Souls (SM-Scaled)",              () => _palette.ValuableSoul, v => _palette.ValuableSoul = v),
                ("Consumables (Other)",                     () => _palette.Cons, v => _palette.Cons = v)
            };

            int y = 10;
            foreach (var e in entries)
            {
                var lbl = new Label { Text = e.Label, Location = new Point(12, y + 4), Size = new Size(242, 20), ForeColor = Ds2Theme.TextPrimary, Font = new Font("Segoe UI", 8.5f) };
                var btn = new Button { Location = new Point(260, y), Size = new Size(66, 23), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, BackColor = ColorPaletteConfig.Parse(e.Get(), Color.Gray) };
                btn.FlatAppearance.BorderColor = Ds2Theme.Border;
                var entry = e;
                btn.Click += (_, _) =>
                {
                    using var cd = new ColorDialog { Color = btn.BackColor, FullOpen = true };
                    var savedCustom = _getCustomColors(); if (savedCustom != null && savedCustom.Length > 0) cd.CustomColors = savedCustom;
                    var res = cd.ShowDialog(this);
                    if (cd.CustomColors != null && cd.CustomColors.Length > 0) _setCustomColors(cd.CustomColors);
                    if (res == DialogResult.OK) { entry.Set(ColorPaletteConfig.ToHex(cd.Color)); btn.BackColor = cd.Color; _onChanged(); }
                };
                this.Controls.Add(lbl); this.Controls.Add(btn); _rows.Add((e.Get, e.Set, btn)); y += 30;
            }

            var btnReset = new Button { Text = "Reset Defaults", Location = new Point(12, y + 8), Size = new Size(110, 28) };
            Ds2Theme.StyleActionButton(btnReset, Ds2Theme.Danger, subtle: true);
            btnReset.Click += (_, _) => { _palette.ResetDefaults(); foreach (var r in _rows) r.Swatch.BackColor = ColorPaletteConfig.Parse(r.GetHex(), Color.Gray); _onChanged(); };

            var btnClose = new Button { Text = "Close", Location = new Point(246, y + 8), Size = new Size(80, 28) };
            Ds2Theme.StyleActionButton(btnClose, Ds2Theme.TextPrimary, subtle: true);
            btnClose.Click += (_, _) => this.Close();
            this.Controls.Add(btnReset); this.Controls.Add(btnClose);
        }
    }
}