using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DS2LootOverlay
{
    public sealed class ArCalcPanel : Panel
    {
        private readonly DatabaseHelper _db;
        private List<WeaponArDef> _weapons = new();
        private Dictionary<int, WeaponArDef> _weaponsById = new();
        private Dictionary<string, (string Location, bool Owned)> _locationCache = new(StringComparer.OrdinalIgnoreCase);
        private string _jsonPath = "";
        private bool _updatingInputs = false;
        private bool _resizingCols = false;
        private bool _advancedMode = false;
        private bool _spellsMode = false;
        private bool _testModeActive = false;
        private bool _ramEnabled = true;
        private bool _popupWantedOpen = false;
        private bool _popupDismissedByUser = false;
        private int _lastRamLowest = 3;
        private RamSnapshot? _lastRamSnap;
        private Form? _hostForm;
        private string _lastEquippedSummary = "";
        private string _lastAttunedSig = "";

        // Shared top strips
        private Panel _equippedStrip = null!;
        private Label _lblEquippedSummary = null!;
        private Panel _infoStrip = null!;
        private Label _lblLiveStrip = null!;
        private Button _btnResetToRam = null!;

        // Shared Modern Sandbox Panel
        private Panel _advPanel = null!;
        private StatStepper _stpStr = null!;
        private StatStepper _stpDex = null!;
        private StatStepper _stpInt = null!;
        private StatStepper _stpFth = null!;
        private StatStepper _stpVit = null!;
        private Button _btn2H = null!;
        private Button _btnListLv = null!;
        private Button _btnRob = null!;
        private Button _btnFlynn = null!;
        private Button _btnDragon = null!;
        private Button _btnRoyal = null!;
        private Button _btnClutchMag = null!;
        private Button _btnClutchLtn = null!;
        private Button _btnClutchFire = null!;
        private Button _btnClutchDark = null!;

        private bool _twoHanded;
        private bool _listBaseLv;
        private int _robLevel;
        private bool _flynnOn;
        private int _dragonTier;
        private int _royalTier;
        private bool _clutchMag;
        private bool _clutchLtn;
        private bool _clutchFire;
        private bool _clutchDark;

        // --- WEAPONS CONTAINER ---
        private Panel _weaponsContainer = null!;
        private Panel _topBar = null!;
        private TextBox _txtSearch = null!;
        private ComboBox _cmbType = null!;
        private Button _btnInnate = null!;
        private ContextMenuStrip _innateMenu = null!;
        private ToolStripMenuItem _miInnatePhys = null!;
        private ToolStripMenuItem _miInnateMag = null!;
        private ToolStripMenuItem _miInnateLtn = null!;
        private ToolStripMenuItem _miInnateFire = null!;
        private ToolStripMenuItem _miInnateDark = null!;
        private ToolStripMenuItem _miInnatePois = null!;
        private ToolStripMenuItem _miInnateBld = null!;
        private ComboBox _cmbInfusion = null!;
        private ComboBox _cmbStatMode = null!;
        private CheckBox _chkIncludeRings = null!;
        private CheckBox _chkOwnedOnly = null!;
        private CheckBox _chkMeetReqOnly = null!;
        private Button _btnAdvToggle = null!;
        private Button _btnPlannerToggle = null!;
        private ArListView _lvWeapons = null!;
        private ArPlannerPopupForm? _plannerPopup;

        // --- SPELLS CONTAINER ---
        private Panel _spellsContainer = null!;
        private Panel _spellTopBar = null!;
        private Panel _spellBuffBar = null!;
        private TextBox _txtSpellSearch = null!;
        private ComboBox _cmbSpellSchool = null!;
        private ComboBox _cmbSpellCatalyst = null!;
        private CheckBox _chkSpellAttuned = null!;
        private CheckBox _chkSpellOwned = null!;
        private CheckBox _chkSpellDmgOnly = null!;
        private CheckBox _chkSpellReq = null!;
        private Button _btnBufAbyss = null!;
        private Button _btnBufSun = null!;
        private Button _btnBufPenal = null!;
        private Button _btnBufDomino = null!;
        private Button _btnBufBlueDag = null!;
        private Button _btnBufUnleash = null!;
        private bool _bufAbyss, _bufSun, _bufPenal, _bufDomino, _bufBlueDag, _bufUnleash;
        private Button _btnSpellStatsToggle = null!;
        private SpellListView _lvSpells = null!;
        private Label _lblSpellFooter = null!;
        private List<WeaponArDef> _catalysts = new();

        public ArCalcPanel(DatabaseHelper db)
        {
            _db = db;
            this.BackColor = Ds2Theme.BgCanvas;
            this.Padding = new Padding(0);

            LoadWeaponsData();
            RefreshLocationCache();
            BuildUi();
            ApplyModeLayout();
            SetSpellsMode(false);
            Recalculate();

            this.VisibleChanged += OnSelfVisibleChanged;
        }

        public void SetRamEnabled(bool enabled)
        {
            _ramEnabled = enabled;
            if (!enabled)
            {
                _lastEquippedSummary = "Save File Mode (.sl2)  ·  Use Sandbox or Equal 40 to compare weapons";
                if (_lblEquippedSummary != null) _lblEquippedSummary.Text = _lastEquippedSummary;
            }
            else if (_lastRamSnap?.InGame == true)
            {
                UpdateEquippedSummaryLabel(_lastRamSnap);
            }
            else
            {
                _lastEquippedSummary = "Equipped: Waiting for game...";
                if (_lblEquippedSummary != null) _lblEquippedSummary.Text = _lastEquippedSummary;
            }

            if (_spellsMode) RecalculateSpells();
            else Recalculate();
        }

        public void SetSpellsMode(bool spells)
        {
            _spellsMode = spells;
            if (_weaponsContainer != null) _weaponsContainer.Visible = !spells;
            if (_spellsContainer != null) _spellsContainer.Visible = spells;

            if (spells)
            {
                _plannerPopup?.Hide();
                RecalculateSpells();
            }
            else
            {
                if (this.Visible && _popupWantedOpen && _plannerPopup != null && !_plannerPopup.IsDisposed && _hostForm?.Visible == true)
                {
                    _plannerPopup.TopMost = _hostForm.TopMost;
                    _plannerPopup.SnapToHost(_hostForm);
                    _plannerPopup.Show();
                }
                Recalculate();
            }
        }

        public void RefreshTheme()
        {
            this.BackColor = Ds2Theme.BgCanvas;
            _weaponsContainer.BackColor = Ds2Theme.BgCanvas;
            _spellsContainer.BackColor = Ds2Theme.BgCanvas;
            _equippedStrip.BackColor = Ds2Theme.BgSidebar;
            _infoStrip.BackColor = Ds2Theme.BgSurface;
            _advPanel.BackColor = Ds2Theme.BgSurfaceAlt;
            _topBar.BackColor = Ds2Theme.BgSurface;
            _spellTopBar.BackColor = Ds2Theme.BgSurface;
            _spellBuffBar.BackColor = Ds2Theme.BgSurfaceAlt;
            _lblSpellFooter.BackColor = Ds2Theme.BgSurface;

            _txtSearch.BackColor = Ds2Theme.BgInput;
            _cmbType.BackColor = Ds2Theme.BgInput;
            _cmbInfusion.BackColor = Ds2Theme.BgInput;
            _cmbStatMode.BackColor = Ds2Theme.BgInput;
            _txtSpellSearch.BackColor = Ds2Theme.BgInput;
            _cmbSpellSchool.BackColor = Ds2Theme.BgInput;
            _cmbSpellCatalyst.BackColor = Ds2Theme.BgInput;

            _stpStr.RefreshTheme(); _stpDex.RefreshTheme(); _stpInt.RefreshTheme();
            _stpFth.RefreshTheme(); _stpVit.RefreshTheme();

            _lblEquippedSummary.ForeColor = Ds2Theme.AccentSoft;
            Ds2Theme.StylePrimaryButton(_btnPlannerToggle, _popupWantedOpen);
            UpdateSandboxVisuals();
            UpdateSpellBuffVisuals();
            _lvWeapons.RefreshTheme();
            _lvSpells.RefreshTheme();
            _plannerPopup?.RefreshTheme();
            this.Invalidate(true);
        }

        public void RefreshView()
        {
            if (_weapons.Count == 0) LoadWeaponsData();
            RefreshLocationCache();
            if (_ramEnabled && !_testModeActive && _lastRamSnap?.InGame == true)
                ApplyRamToInputs(_lastRamSnap);
            if (_spellsMode) RecalculateSpells();
            else Recalculate();
        }

        public void UpdateFromRam(RamSnapshot snap)
        {
            bool newlyCollected = snap.NewlyCheckedUnique + snap.NewlyCheckedWorld > 0;
            if (newlyCollected) RefreshLocationCache();

            _lastRamSnap = snap;
            if (!_ramEnabled || !snap.InGame) return;

            UpdateEquippedSummaryLabel(snap);

            string attSig = snap.AttunedSpellIds != null ? string.Join(",", snap.AttunedSpellIds) : "";
            bool attunedChanged = attSig != _lastAttunedSig;
            _lastAttunedSig = attSig;

            if (_testModeActive)
            {
                if (_spellsMode && attunedChanged && this.Visible) RecalculateSpells();
                if (!_spellsMode && _plannerPopup?.Visible == true) RefreshPopup(force: false);
                return;
            }

            bool statsOrGearChanged = ApplyRamToInputs(snap);
            if (statsOrGearChanged || attunedChanged)
            {
                if (this.Visible)
                {
                    if (_spellsMode) RecalculateSpells();
                    else Recalculate();
                }
                else if (_plannerPopup?.Visible == true)
                {
                    RefreshPopup(force: false);
                }
            }
            else if (!_spellsMode && _plannerPopup?.Visible == true)
            {
                RefreshPopup(force: false);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            AttachToHostForm();
        }

        private void AttachToHostForm()
        {
            if (_hostForm != null) return;
            _hostForm = this.FindForm();
            if (_hostForm == null) return;

            _hostForm.LocationChanged += OnHostMoved;
            _hostForm.SizeChanged += OnHostMoved;
            _hostForm.VisibleChanged += OnHostVisibleChanged;
            _hostForm.FormClosing += OnHostClosing;
        }

        private void OnHostMoved(object? sender, EventArgs e)
        {
            if (_plannerPopup != null && !_plannerPopup.IsDisposed && _plannerPopup.Visible)
                _plannerPopup.SnapToHost(_hostForm);
        }

        private void OnHostVisibleChanged(object? sender, EventArgs e)
        {
            if (_hostForm == null) return;
            if (!_hostForm.Visible) _plannerPopup?.Hide();
            else if (this.Visible && !_spellsMode && _popupWantedOpen && _plannerPopup != null && !_plannerPopup.IsDisposed)
            {
                _plannerPopup.TopMost = _hostForm.TopMost;
                _plannerPopup.SnapToHost(_hostForm);
                _plannerPopup.Show();
            }
        }

        private void OnHostClosing(object? sender, FormClosingEventArgs e) => _plannerPopup?.Close();

        private void OnSelfVisibleChanged(object? sender, EventArgs e)
        {
            if (!this.Visible || _spellsMode) _plannerPopup?.Hide();
            else if (_popupWantedOpen && _plannerPopup != null && !_plannerPopup.IsDisposed && _hostForm?.Visible == true)
            {
                _plannerPopup.TopMost = _hostForm.TopMost;
                _plannerPopup.SnapToHost(_hostForm);
                _plannerPopup.Show();
                RefreshPopup(force: true);
            }
        }

        private void LoadWeaponsData()
        {
            _weapons = ArCalculator.LoadWeapons(out _jsonPath);
            _weaponsById = _weapons.GroupBy(w => w.Id).ToDictionary(g => g.Key, g => g.First());
            _catalysts = _weapons
                .Where(w => w.IsCatalyst ||
                            w.Name.Contains("Blue Flame", StringComparison.OrdinalIgnoreCase) ||
                            w.Name.Contains("Mace of the Insolent", StringComparison.OrdinalIgnoreCase) ||
                            w.Name.Contains("Pilgrim's Spontoon", StringComparison.OrdinalIgnoreCase) ||
                            w.Name.Contains("Sorcerer's Twinblade", StringComparison.OrdinalIgnoreCase) ||
                            w.Name.Contains("Disc Chime", StringComparison.OrdinalIgnoreCase) ||
                            w.Name.Contains("Sanctum Shield", StringComparison.OrdinalIgnoreCase))
                .OrderBy(w => w.Type).ThenBy(w => w.Name)
                .ToList();
        }

        private void RefreshLocationCache()
        {
            _locationCache.Clear();
            try
            {
                foreach (var item in _db.GetAllLoot())
                {
                    string name = item.Name?.Trim() ?? "";
                    if (string.IsNullOrEmpty(name)) continue;
                    string area = item.Area?.Trim() ?? "", src = item.Source?.Trim() ?? "";
                    string loc = string.IsNullOrEmpty(area) ? src : (string.IsNullOrEmpty(src) ? area : $"{area} — {src}");
                    if (_locationCache.TryGetValue(name, out var prev))
                        _locationCache[name] = (!string.IsNullOrEmpty(prev.Location) ? prev.Location : loc, prev.Owned || item.Collected);
                    else
                        _locationCache[name] = (loc, item.Collected);
                }
            }
            catch { }
        }

        private (string Location, bool Owned) LookupItemLocation(string name) =>
            _locationCache.TryGetValue(name.Trim(), out var info) ? info : ("", false);

        private List<(WeaponArDef Weapon, InfusionType Inf, int Level)> LoadEquippedIntoPopup()
        {
            var list = new List<(WeaponArDef, InfusionType, int)>();
            if (!_ramEnabled || _lastRamSnap?.EquippedWeapons == null) return list;

            foreach (var eq in _lastRamSnap.EquippedWeapons)
            {
                int lookupId = (int)eq.WeaponId;
                if (!_weaponsById.TryGetValue(lookupId, out var w) && lookupId == 3_250_000)
                    _weaponsById.TryGetValue(3_251_000, out w);
                if (w != null)
                {
                    var inf = w.Inf.ContainsKey(((int)eq.Infusion).ToString()) ? eq.Infusion : InfusionType.Normal;
                    int lv = Math.Clamp(eq.UpgradeLevel, 0, Math.Max(0, w.MaxLv));
                    list.Add((w, inf, lv));
                    if (list.Count >= 4) break;
                }
            }
            return list;
        }

        private void BuildUi()
        {
            var fontUi = new Font("Segoe UI", 8.5f);
            var fontBold = new Font("Segoe UI", 8.2f, FontStyle.Bold);

            _equippedStrip = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = Ds2Theme.BgSidebar };
            _equippedStrip.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _equippedStrip.Height - 1, _equippedStrip.Width, _equippedStrip.Height - 1); };
            _lblEquippedSummary = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = Ds2Theme.AccentSoft,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 10, 0),
                Text = "Equipped: Waiting for game..."
            };
            _equippedStrip.Controls.Add(_lblEquippedSummary);

            _infoStrip = new Panel { Dock = DockStyle.Top, Height = 25, BackColor = Ds2Theme.BgSurface };
            _infoStrip.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _infoStrip.Height - 1, _infoStrip.Width, _infoStrip.Height - 1); };
            _lblLiveStrip = new Label
            {
                ForeColor = Ds2Theme.TextMuted,
                Font = new Font("Segoe UI", 8.3f),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                Text = "Waiting for Live Sync..."
            };
            _btnResetToRam = new Button
            {
                Text = "Sandbox — Reset to Character",
                ForeColor = Color.FromArgb(18, 16, 12),
                BackColor = Ds2Theme.Gold,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 7.9f, FontStyle.Bold),
                Dock = DockStyle.Right,
                Width = 200,
                Visible = false,
                Cursor = Cursors.Hand
            };
            _btnResetToRam.FlatAppearance.BorderSize = 0;
            _btnResetToRam.Click += (_, _) => ReturnToRamSync();
            _infoStrip.Controls.Add(_lblLiveStrip);
            _infoStrip.Controls.Add(_btnResetToRam);

            // --- MODERN SANDBOX PANEL ---
            _advPanel = new Panel { Dock = DockStyle.Top, Height = 74, BackColor = Ds2Theme.BgSurfaceAlt, Visible = false };
            _advPanel.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _advPanel.Height - 1, _advPanel.Width, _advPanel.Height - 1); };

            _stpStr = MakeStatStepper("STR", Color.FromArgb(240, 178, 114), 10, 7, 11);
            _stpDex = MakeStatStepper("DEX", Color.FromArgb(118, 214, 152), 118, 7, 8);
            _stpInt = MakeStatStepper("INT", Color.DeepSkyBlue, 226, 7, 3);
            _stpFth = MakeStatStepper("FTH", Color.Gold, 334, 7, 6);
            _stpVit = MakeStatStepper("VIT", Color.LightSteelBlue, 442, 7, 7);

            _btn2H = MakePillToggle("2H Req", 554, 8, 62, (_, _) => { _twoHanded = !_twoHanded; UpdateSandboxVisuals(); Recalculate(); });
            _btnListLv = MakePillToggle("Lv: Max", 622, 8, 70, (_, _) => { _listBaseLv = !_listBaseLv; UpdateSandboxVisuals(); Recalculate(); });

            _btnRob = MakePillToggle("RoB: Off", 10, 42, 72, (_, _) => { _robLevel = (_robLevel + 1) % 4; OnManualOverrideChanged(); });
            _btnFlynn = MakePillToggle("Flynn +50", 88, 42, 78, (_, _) => { _flynnOn = !_flynnOn; OnManualOverrideChanged(); });
            _btnDragon = MakePillToggle("Drg: Off", 172, 42, 68, (_, _) => { _dragonTier = (_dragonTier + 1) % 4; OnManualOverrideChanged(); });
            _btnRoyal = MakePillToggle("RS: Off", 246, 42, 62, (_, _) => { _royalTier = (_royalTier + 1) % 4; OnManualOverrideChanged(); });
            _btnClutchMag = MakePillToggle("MagC", 320, 42, 54, (_, _) => { _clutchMag = !_clutchMag; OnManualOverrideChanged(); });
            _btnClutchLtn = MakePillToggle("LtnC", 380, 42, 52, (_, _) => { _clutchLtn = !_clutchLtn; OnManualOverrideChanged(); });
            _btnClutchFire = MakePillToggle("FireC", 438, 42, 54, (_, _) => { _clutchFire = !_clutchFire; OnManualOverrideChanged(); });
            _btnClutchDark = MakePillToggle("DrkC", 498, 42, 54, (_, _) => { _clutchDark = !_clutchDark; OnManualOverrideChanged(); });

            _advPanel.Controls.AddRange(new Control[]
            {
                _stpStr, _stpDex, _stpInt, _stpFth, _stpVit, _btn2H, _btnListLv,
                _btnRob, _btnFlynn, _btnDragon, _btnRoyal, _btnClutchMag, _btnClutchLtn, _btnClutchFire, _btnClutchDark
            });
            UpdateSandboxVisuals();

            // --- WEAPONS CONTAINER ---
            _weaponsContainer = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas };
            _topBar = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Ds2Theme.BgSurface };
            _topBar.Resize += (_, _) => LayoutTopBar();
            _topBar.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1); };

            _txtSearch = new TextBox { Font = fontUi, Location = new Point(8, 7), Width = 132, PlaceholderText = "Search weapon..." };
            Ds2Theme.StyleTextBox(_txtSearch);
            _txtSearch.TextChanged += (_, _) => Recalculate();

            _cmbType = new ComboBox { Font = fontUi, Width = 108 };
            Ds2Theme.StyleCombo(_cmbType, Ds2Theme.TextPrimary);
            _cmbType.Items.Add("All"); _cmbType.Items.Add("Weapons Only"); _cmbType.Items.Add("Catalysts Only");
            foreach (string t in _weapons.Select(w => w.Type).Distinct().OrderBy(x => x)) _cmbType.Items.Add(t);
            _cmbType.SelectedIndex = 0;
            _cmbType.SelectedIndexChanged += (_, _) => Recalculate();

            BuildInnateMenu();
            _btnInnate = new Button { Text = "Innate ▾", Font = fontBold, Size = new Size(72, 24) };
            Ds2Theme.StyleActionButton(_btnInnate, Ds2Theme.TextMuted, subtle: true);
            _btnInnate.Click += (_, _) => _innateMenu.Show(_btnInnate, new Point(0, _btnInnate.Height));

            _cmbInfusion = new ComboBox { Font = fontUi, Width = 94 };
            Ds2Theme.StyleCombo(_cmbInfusion, Ds2Theme.Gold);
            _cmbInfusion.Items.AddRange(new object[] { "Normal", "Best (Max)", "Magic", "Lightning", "Fire", "Dark", "Poison", "Bleed", "Raw", "Enchanted", "Mundane" });
            _cmbInfusion.SelectedIndex = 0;
            _cmbInfusion.SelectedIndexChanged += (_, _) => Recalculate();

            _cmbStatMode = new ComboBox { Font = fontUi, Width = 88 };
            Ds2Theme.StyleCombo(_cmbStatMode, Ds2Theme.Info);
            _cmbStatMode.Items.AddRange(new object[] { "My Stats", "Equal 40", "Min Req" });
            _cmbStatMode.SelectedIndex = 0;
            _cmbStatMode.SelectedIndexChanged += (_, _) => { UpdateRingControlStates(); Recalculate(); };

            _chkIncludeRings = MakeCheck("Rings", true, Ds2Theme.Gold); _chkIncludeRings.Font = fontBold;
            _chkIncludeRings.CheckedChanged += (_, _) => { UpdateRingControlStates(); Recalculate(); };
            _chkOwnedOnly = MakeCheck("Owned", false, Ds2Theme.Success); _chkOwnedOnly.CheckedChanged += (_, _) => Recalculate();
            _chkMeetReqOnly = MakeCheck("Req", false, Ds2Theme.Info); _chkMeetReqOnly.CheckedChanged += (_, _) => Recalculate();

            _btnAdvToggle = new Button { Text = "Sandbox", Font = fontBold, Size = new Size(64, 24) };
            Ds2Theme.StyleActionButton(_btnAdvToggle, Ds2Theme.TextMuted, subtle: true);
            _btnAdvToggle.Click += (_, _) => { _advancedMode = !_advancedMode; ApplyModeLayout(); Recalculate(); };

            _btnPlannerToggle = new Button { Text = "Planner ▸", Font = fontBold, Size = new Size(78, 24) };
            Ds2Theme.StylePrimaryButton(_btnPlannerToggle, false);
            _btnPlannerToggle.Click += (_, _) => TogglePlannerPopup();

            _topBar.Controls.AddRange(new Control[]
            {
                _txtSearch, _cmbType, _btnInnate, _cmbInfusion, _cmbStatMode,
                _chkIncludeRings, _chkOwnedOnly, _chkMeetReqOnly, _btnAdvToggle, _btnPlannerToggle
            });

            _lvWeapons = new ArListView(rowHeight: 27, fontSize: 9.7f, colorByInfusion: false) { Dock = DockStyle.Fill };
            _lvWeapons.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) PreviewSelectedWeaponOnPopup(); };
            _lvWeapons.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) PinSelectedWeaponToPopup(); };
            _lvWeapons.SizeChanged += (_, _) => ResizeColumns();

            _weaponsContainer.Controls.Add(_lvWeapons);
            _weaponsContainer.Controls.Add(_topBar);

            BuildSpellsUi(fontUi, fontBold);

            this.Controls.Add(_weaponsContainer);
            this.Controls.Add(_spellsContainer);
            this.Controls.Add(_advPanel);
            this.Controls.Add(_infoStrip);
            this.Controls.Add(_equippedStrip);

            LayoutTopBar();
            UpdateRingControlStates();
        }

        private StatStepper MakeStatStepper(string label, Color accent, int x, int y, int defVal)
        {
            var stp = new StatStepper(label, accent, 1, 99, defVal) { Location = new Point(x, y), Size = new Size(102, 26) };
            stp.ValueChanged += () => { if (!_updatingInputs) OnManualOverrideChanged(); };
            return stp;
        }

        private static Button MakePillToggle(string text, int x, int y, int w, EventHandler onClick)
        {
            var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 24), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), Cursor = Cursors.Hand };
            b.Click += onClick;
            return b;
        }

        private void UpdateSandboxVisuals()
        {
            if (_btnRob == null) return;
            int flynnVal = ArCalculator.GetFlynnBonus(_stpVit.CurrentValue, _dragonTier, _royalTier);
            StyleSandboxPill(_btn2H, _twoHanded, Ds2Theme.Gold);
            _btnListLv.Text = _listBaseLv ? "Lv: +0" : "Lv: Max"; StyleSandboxPill(_btnListLv, _listBaseLv, Ds2Theme.Info);
            _btnRob.Text = _robLevel == 0 ? "RoB: Off" : (_robLevel == 1 ? "RoB +0" : (_robLevel == 2 ? "RoB +1" : "RoB +2")); StyleSandboxPill(_btnRob, _robLevel > 0, Ds2Theme.Gold);
            _btnFlynn.Text = $"Flynn +{flynnVal}"; StyleSandboxPill(_btnFlynn, _flynnOn, Ds2Theme.Gold);
            _btnDragon.Text = _dragonTier == 0 ? "Drg: Off" : $"Drg {_dragonTier}"; StyleSandboxPill(_btnDragon, _dragonTier > 0, Ds2Theme.Success);
            _btnRoyal.Text = _royalTier == 0 ? "RS: Off" : $"RS +{_royalTier - 1}"; StyleSandboxPill(_btnRoyal, _royalTier > 0, Ds2Theme.Info);
            StyleSandboxPill(_btnClutchMag, _clutchMag, Color.DeepSkyBlue);
            StyleSandboxPill(_btnClutchLtn, _clutchLtn, Color.Gold);
            StyleSandboxPill(_btnClutchFire, _clutchFire, Color.Coral);
            StyleSandboxPill(_btnClutchDark, _clutchDark, Color.MediumPurple);
        }

        private static void StyleSandboxPill(Button b, bool active, Color accent)
        {
            if (active)
            {
                b.BackColor = Color.FromArgb(Math.Clamp(22 + accent.R / 7, 24, 68), Math.Clamp(22 + accent.G / 7, 24, 68), Math.Clamp(26 + accent.B / 7, 26, 72));
                b.ForeColor = accent; b.FlatAppearance.BorderColor = accent;
            }
            else { b.BackColor = Ds2Theme.BgCanvas; b.ForeColor = Ds2Theme.TextDim; b.FlatAppearance.BorderColor = Ds2Theme.Border; }
        }

        private void BuildSpellsUi(Font fontUi, Font fontBold)
        {
            _spellsContainer = new Panel { Dock = DockStyle.Fill, BackColor = Ds2Theme.BgCanvas, Visible = false };
            _spellTopBar = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Ds2Theme.BgSurface };
            _spellTopBar.Resize += (_, _) => LayoutSpellTopBar();
            _spellTopBar.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _spellTopBar.Height - 1, _spellTopBar.Width, _spellTopBar.Height - 1); };

            _txtSpellSearch = new TextBox { Font = fontUi, Location = new Point(8, 7), Width = 140, PlaceholderText = "Search spell..." };
            Ds2Theme.StyleTextBox(_txtSpellSearch); _txtSpellSearch.TextChanged += (_, _) => RecalculateSpells();

            _cmbSpellSchool = new ComboBox { Font = fontUi, Width = 108 }; Ds2Theme.StyleCombo(_cmbSpellSchool, Ds2Theme.TextPrimary);
            _cmbSpellSchool.Items.AddRange(new object[] { "All Schools", "Sorcery", "Miracle", "Pyromancy", "Hex (Staff)", "Hex (Chime)" });
            _cmbSpellSchool.SelectedIndex = 0; _cmbSpellSchool.SelectedIndexChanged += (_, _) => RecalculateSpells();

            _cmbSpellCatalyst = new ComboBox { Font = fontUi, Width = 158 }; Ds2Theme.StyleCombo(_cmbSpellCatalyst, Ds2Theme.Gold);
            _cmbSpellCatalyst.Items.Add("Auto (Equipped / Best)"); foreach (var c in _catalysts) _cmbSpellCatalyst.Items.Add(c.Name);
            _cmbSpellCatalyst.SelectedIndex = 0; _cmbSpellCatalyst.SelectedIndexChanged += (_, _) => RecalculateSpells();

            _chkSpellAttuned = MakeCheck("Attuned", false, Ds2Theme.Success); _chkSpellAttuned.Font = fontBold; _chkSpellAttuned.CheckedChanged += (_, _) => RecalculateSpells();
            _chkSpellOwned = MakeCheck("Owned", false, Color.LightGreen); _chkSpellOwned.CheckedChanged += (_, _) => RecalculateSpells();
            _chkSpellDmgOnly = MakeCheck("Dmg Only", true, Ds2Theme.Gold); _chkSpellDmgOnly.CheckedChanged += (_, _) => RecalculateSpells();
            _chkSpellReq = MakeCheck("Req", false, Ds2Theme.Info); _chkSpellReq.CheckedChanged += (_, _) => RecalculateSpells();

            _spellTopBar.Controls.AddRange(new Control[] { _txtSpellSearch, _cmbSpellSchool, _cmbSpellCatalyst, _chkSpellAttuned, _chkSpellOwned, _chkSpellDmgOnly, _chkSpellReq });

            _spellBuffBar = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = Ds2Theme.BgSurfaceAlt };
            _spellBuffBar.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _spellBuffBar.Height - 1, _spellBuffBar.Width, _spellBuffBar.Height - 1); };

            var lblBuf = new Label { Text = "Boosts:", ForeColor = Ds2Theme.TextMuted, Font = fontBold, AutoSize = true, Location = new Point(10, 8) };
            _btnBufAbyss = MakePillToggle("Abyss +7.5%", 62, 4, 82, (_, _) => { _bufAbyss = !_bufAbyss; UpdateSpellBuffVisuals(); OnManualOverrideChanged(); });
            _btnBufSun = MakePillToggle("Sun +5%", 150, 4, 64, (_, _) => { _bufSun = !_bufSun; UpdateSpellBuffVisuals(); OnManualOverrideChanged(); });
            _btnBufPenal = MakePillToggle("Penal +7.5%", 220, 4, 80, (_, _) => { _bufPenal = !_bufPenal; UpdateSpellBuffVisuals(); OnManualOverrideChanged(); });
            _btnBufDomino = MakePillToggle("Domino +3%", 306, 4, 80, (_, _) => { _bufDomino = !_bufDomino; UpdateSpellBuffVisuals(); OnManualOverrideChanged(); });
            _btnBufBlueDag = MakePillToggle("BlueDag +5%", 392, 4, 84, (_, _) => { _bufBlueDag = !_bufBlueDag; UpdateSpellBuffVisuals(); OnManualOverrideChanged(); });
            _btnBufUnleash = MakePillToggle("Unleash +20%", 482, 4, 88, (_, _) => { _bufUnleash = !_bufUnleash; UpdateSpellBuffVisuals(); RecalculateSpells(); });

            _btnSpellStatsToggle = new Button { Text = "Sandbox", Font = new Font("Segoe UI", 7.9f, FontStyle.Bold), Size = new Size(72, 23), Location = new Point(660, 4) };
            Ds2Theme.StyleActionButton(_btnSpellStatsToggle, Ds2Theme.Gold, subtle: true);
            _btnSpellStatsToggle.Click += (_, _) => { _advancedMode = !_advancedMode; ApplyModeLayout(); RecalculateSpells(); };
            _spellBuffBar.Resize += (_, _) => _btnSpellStatsToggle.Location = new Point(_spellBuffBar.ClientSize.Width - _btnSpellStatsToggle.Width - 8, 4);

            _spellBuffBar.Controls.AddRange(new Control[] { lblBuf, _btnBufAbyss, _btnBufSun, _btnBufPenal, _btnBufDomino, _btnBufBlueDag, _btnBufUnleash, _btnSpellStatsToggle });
            UpdateSpellBuffVisuals();

            _lvSpells = new SpellListView(rowHeight: 27, fontSize: 9.7f) { Dock = DockStyle.Fill };
            _lvSpells.Columns.Add("Spell", 210); _lvSpells.Columns.Add("School", 92); _lvSpells.Columns.Add("Damage", 112);
            _lvSpells.Columns.Add("Casts", 52); _lvSpells.Columns.Add("Req I/F", 66); _lvSpells.Columns.Add("Slots", 48); _lvSpells.Columns.Add("Notes", 160);
            _lvSpells.SelectedIndexChanged += (_, _) => UpdateSpellFooter();
            _lvSpells.SizeChanged += (_, _) => ResizeSpellColumns();

            _lblSpellFooter = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                BackColor = Ds2Theme.BgSurface,
                ForeColor = Ds2Theme.Gold,
                Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 10, 0),
                Text = "Click any spell to see its catalyst AR and checklist location."
            };
            _lblSpellFooter.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, 0, _lblSpellFooter.Width, 0); };

            _spellsContainer.Controls.Add(_lvSpells); _spellsContainer.Controls.Add(_lblSpellFooter);
            _spellsContainer.Controls.Add(_spellBuffBar); _spellsContainer.Controls.Add(_spellTopBar);
            LayoutSpellTopBar();
        }

        private void UpdateSpellBuffVisuals()
        {
            if (_btnBufAbyss == null) return;
            StyleSandboxPill(_btnBufAbyss, _bufAbyss, Color.MediumPurple); StyleSandboxPill(_btnBufSun, _bufSun, Color.Gold);
            StyleSandboxPill(_btnBufPenal, _bufPenal, Color.Coral); StyleSandboxPill(_btnBufDomino, _bufDomino, Color.DeepSkyBlue);
            StyleSandboxPill(_btnBufBlueDag, _bufBlueDag, Color.LightSkyBlue); StyleSandboxPill(_btnBufUnleash, _bufUnleash, Ds2Theme.Success);
        }

        private void BuildInnateMenu()
        {
            _innateMenu = new ContextMenuStrip { BackColor = Ds2Theme.BgSurface, ForeColor = Ds2Theme.TextPrimary };
            _miInnatePhys = new ToolStripMenuItem("Pure Physical") { CheckOnClick = true };
            _miInnateMag = new ToolStripMenuItem("Magic") { CheckOnClick = true, ForeColor = Color.DeepSkyBlue };
            _miInnateLtn = new ToolStripMenuItem("Lightning") { CheckOnClick = true, ForeColor = Color.Gold };
            _miInnateFire = new ToolStripMenuItem("Fire") { CheckOnClick = true, ForeColor = Color.Coral };
            _miInnateDark = new ToolStripMenuItem("Dark") { CheckOnClick = true, ForeColor = Color.MediumPurple };
            _miInnatePois = new ToolStripMenuItem("Poison") { CheckOnClick = true, ForeColor = Color.LightGreen };
            _miInnateBld = new ToolStripMenuItem("Bleed") { CheckOnClick = true, ForeColor = Color.IndianRed };

            EventHandler onChanged = (_, _) => { UpdateInnateButtonLabel(); Recalculate(); };
            foreach (var mi in new[] { _miInnatePhys, _miInnateMag, _miInnateLtn, _miInnateFire, _miInnateDark, _miInnatePois, _miInnateBld }) mi.CheckedChanged += onChanged;

            var miClear = new ToolStripMenuItem("Clear Innate Filters");
            miClear.Click += (_, _) => _miInnatePhys.Checked = _miInnateMag.Checked = _miInnateLtn.Checked =
                _miInnateFire.Checked = _miInnateDark.Checked = _miInnatePois.Checked = _miInnateBld.Checked = false;
            _innateMenu.Closing += (_, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };
            _innateMenu.Items.AddRange(new ToolStripItem[] { _miInnatePhys, _miInnateMag, _miInnateLtn, _miInnateFire, _miInnateDark, new ToolStripSeparator(), _miInnatePois, _miInnateBld, new ToolStripSeparator(), miClear });
        }

        private void UpdateInnateButtonLabel()
        {
            int c = (_miInnatePhys.Checked ? 1 : 0) + (_miInnateMag.Checked ? 1 : 0) + (_miInnateLtn.Checked ? 1 : 0) +
                    (_miInnateFire.Checked ? 1 : 0) + (_miInnateDark.Checked ? 1 : 0) + (_miInnatePois.Checked ? 1 : 0) + (_miInnateBld.Checked ? 1 : 0);
            _btnInnate.Text = c == 0 ? "Innate ▾" : $"Innate({c}) ▾";
            Ds2Theme.StyleActionButton(_btnInnate, c == 0 ? Ds2Theme.TextMuted : Ds2Theme.Gold, subtle: c == 0);
        }

        private bool MatchesInnateFilters(WeaponArDef w) =>
            (!_miInnatePhys.Checked || w.IsPurePhysical) && (!_miInnateMag.Checked || w.HasInnateMagic) &&
            (!_miInnateLtn.Checked || w.HasInnateLightning) && (!_miInnateFire.Checked || w.HasInnateFire) &&
            (!_miInnateDark.Checked || w.HasInnateDark) && (!_miInnatePois.Checked || w.HasInnatePoison) &&
            (!_miInnateBld.Checked || w.HasInnateBleed);

        private void LayoutTopBar()
        {
            if (_topBar == null) return;
            int w = _topBar.ClientSize.Width; const int pad = 8, yCombo = 7, yChk = 10;
            _btnPlannerToggle.Location = new Point(w - pad - _btnPlannerToggle.Width, 7);
            _btnAdvToggle.Location = new Point(_btnPlannerToggle.Left - 5 - _btnAdvToggle.Width, 7);
            _chkMeetReqOnly.Location = new Point(_btnAdvToggle.Left - 6 - _chkMeetReqOnly.Width, yChk);
            _chkOwnedOnly.Location = new Point(_chkMeetReqOnly.Left - 5 - _chkOwnedOnly.Width, yChk);
            _chkIncludeRings.Location = new Point(_chkOwnedOnly.Left - 5 - _chkIncludeRings.Width, yChk);
            _cmbStatMode.Location = new Point(_chkIncludeRings.Left - 6 - _cmbStatMode.Width, yCombo);
            _cmbInfusion.Location = new Point(_cmbStatMode.Left - 4 - _cmbInfusion.Width, yCombo);
            _btnInnate.Location = new Point(_cmbInfusion.Left - 4 - _btnInnate.Width, 7);
            _cmbType.Location = new Point(_btnInnate.Left - 4 - _cmbType.Width, yCombo);
            _txtSearch.Location = new Point(pad, yCombo);
            _txtSearch.Width = Math.Max(66, _cmbType.Left - 5 - pad);
        }

        private void LayoutSpellTopBar()
        {
            if (_spellTopBar == null) return;
            int w = _spellTopBar.ClientSize.Width; const int pad = 8, yCombo = 7, yChk = 10;
            _chkSpellReq.Location = new Point(w - pad - _chkSpellReq.Width, yChk);
            _chkSpellDmgOnly.Location = new Point(_chkSpellReq.Left - 6 - _chkSpellDmgOnly.Width, yChk);
            _chkSpellOwned.Location = new Point(_chkSpellDmgOnly.Left - 6 - _chkSpellOwned.Width, yChk);
            _chkSpellAttuned.Location = new Point(_chkSpellOwned.Left - 6 - _chkSpellAttuned.Width, yChk);
            _cmbSpellCatalyst.Location = new Point(_chkSpellAttuned.Left - 7 - _cmbSpellCatalyst.Width, yCombo);
            _cmbSpellSchool.Location = new Point(_cmbSpellCatalyst.Left - 5 - _cmbSpellSchool.Width, yCombo);
            _txtSpellSearch.Location = new Point(pad, yCombo);
            _txtSpellSearch.Width = Math.Max(80, _cmbSpellSchool.Left - 6 - pad);
        }

        private void ApplyModeLayout()
        {
            _advPanel.Visible = _advancedMode;
            Ds2Theme.StyleActionButton(_btnAdvToggle, _advancedMode ? Ds2Theme.Info : Ds2Theme.TextMuted, subtle: !_advancedMode);
            if (_btnSpellStatsToggle != null) Ds2Theme.StyleActionButton(_btnSpellStatsToggle, _advancedMode ? Ds2Theme.Info : Ds2Theme.Gold, subtle: !_advancedMode);

            _lvWeapons.BeginUpdate();
            _lvWeapons.Columns.Clear();
            if (_advancedMode)
            {
                _lvWeapons.Columns.Add("Weapon", 210); _lvWeapons.Columns.Add("Type", 104); _lvWeapons.Columns.Add("Dmg", 80);
                _lvWeapons.Columns.Add("AR", 56); _lvWeapons.Columns.Add("Phys", 52); _lvWeapons.Columns.Add("Elem", 96);
                _lvWeapons.Columns.Add("Scaling (%)", 134); _lvWeapons.Columns.Add("Req", 80); _lvWeapons.Columns.Add("Ctr/Wt", 62);
            }
            else
            {
                _lvWeapons.Columns.Add("Weapon", 290); _lvWeapons.Columns.Add("Type", 134);
                _lvWeapons.Columns.Add("Dmg", 98); _lvWeapons.Columns.Add("AR", 68); _lvWeapons.Columns.Add("Req", 96);
            }
            _lvWeapons.EndUpdate();
            ResizeColumns();
        }

        private void EnsurePopupCreated()
        {
            AttachToHostForm();
            if (_plannerPopup != null && !_plannerPopup.IsDisposed) return;

            _plannerPopup = new ArPlannerPopupForm(LookupItemLocation, LoadEquippedIntoPopup);
            _plannerPopup.StateChanged += () => RefreshPopup(force: true);
            _plannerPopup.CloseRequested += () =>
            {
                _popupWantedOpen = false; _popupDismissedByUser = true;
                _btnPlannerToggle.Text = "Planner ▸"; Ds2Theme.StylePrimaryButton(_btnPlannerToggle, false);
            };
        }

        private void TogglePlannerPopup()
        {
            EnsurePopupCreated();
            _popupWantedOpen = !_popupWantedOpen; _popupDismissedByUser = !_popupWantedOpen;
            if (_popupWantedOpen)
            {
                if (_hostForm != null) { _plannerPopup!.TopMost = _hostForm.TopMost; _plannerPopup.SnapToHost(_hostForm); }
                _plannerPopup!.SyncDefaultPointsOnOpen();
                _plannerPopup.Show(); _btnPlannerToggle.Text = "Planner ◂"; Ds2Theme.StylePrimaryButton(_btnPlannerToggle, true);
                RefreshPopup(force: true);
            }
            else { _plannerPopup?.Hide(); _btnPlannerToggle.Text = "Planner ▸"; Ds2Theme.StylePrimaryButton(_btnPlannerToggle, false); }
        }

        private void PreviewSelectedWeaponOnPopup()
        {
            if (_lvWeapons.SelectedItems.Count == 0 || _lvWeapons.SelectedItems[0].Tag is not ArResult sel) return;
            EnsurePopupCreated();
            if (!_popupWantedOpen && !_popupDismissedByUser)
            {
                _popupWantedOpen = true; _btnPlannerToggle.Text = "Planner ◂"; Ds2Theme.StylePrimaryButton(_btnPlannerToggle, true);
                if (_hostForm != null) { _plannerPopup!.TopMost = _hostForm.TopMost; _plannerPopup.SnapToHost(_hostForm); }
                _plannerPopup!.SyncDefaultPointsOnOpen();
                _plannerPopup.Show();
            }
            _plannerPopup!.SetPreviewWeapon(sel.Weapon, sel.Infusion, sel.Level, switchToPreviewIfNotOnPlanner: true);
            if (_plannerPopup.Visible) RefreshPopup(force: true);
        }

        private void PinSelectedWeaponToPopup()
        {
            if (_lvWeapons.SelectedItems.Count == 0 || _lvWeapons.SelectedItems[0].Tag is not ArResult sel) return;
            EnsurePopupCreated();
            _popupWantedOpen = true; _popupDismissedByUser = false;
            _btnPlannerToggle.Text = "Planner ◂"; Ds2Theme.StylePrimaryButton(_btnPlannerToggle, true);
            if (_hostForm != null) { _plannerPopup!.TopMost = _hostForm.TopMost; _plannerPopup.SnapToHost(_hostForm); }
            _plannerPopup!.AddOrUpdateWeaponTab(sel.Weapon, sel.Infusion, sel.Level);
            if (!_plannerPopup.Visible)
            {
                _plannerPopup.SyncDefaultPointsOnOpen();
                _plannerPopup.Show();
            }
            RefreshPopup(force: true);
        }

        private void OnManualOverrideChanged()
        {
            if (_updatingInputs) return;
            _testModeActive = true; _btnResetToRam.Visible = _ramEnabled;
            UpdateSandboxVisuals();
            if (_spellsMode) RecalculateSpells(); else Recalculate();
        }

        private void ReturnToRamSync()
        {
            _testModeActive = false; _btnResetToRam.Visible = false;
            if (_ramEnabled && _lastRamSnap?.InGame == true) ApplyRamToInputs(_lastRamSnap);
            UpdateSandboxVisuals(); UpdateSpellBuffVisuals();
            if (_spellsMode) RecalculateSpells(); else Recalculate();
        }

        private void UpdateRingControlStates()
        {
            bool myStats = _cmbStatMode.SelectedIndex == 0;
            _chkIncludeRings.Enabled = myStats;
            bool en = myStats && _chkIncludeRings.Checked;
            foreach (var b in new[] { _btnRob, _btnFlynn, _btnDragon, _btnRoyal, _btnClutchMag, _btnClutchLtn, _btnClutchFire, _btnClutchDark }) b.Enabled = en;
        }

        private static CheckBox MakeCheck(string text, bool check, Color color) => new()
        { Text = text, ForeColor = color, Font = new Font("Segoe UI", 8.2f), AutoSize = true, Checked = check, Cursor = Cursors.Hand };

        private void UpdateEquippedSummaryLabel(RamSnapshot snap)
        {
            string summary;
            if (snap.EquippedWeapons == null || snap.EquippedWeapons.Length == 0) summary = "Equipped: None";
            else
            {
                var parts = new List<string>();
                foreach (var eq in snap.EquippedWeapons.Take(4))
                {
                    int lookupId = (int)eq.WeaponId;
                    if (!_weaponsById.TryGetValue(lookupId, out var w) && lookupId == 3_250_000)
                        _weaponsById.TryGetValue(3_251_000, out w);
                    if (w != null)
                        parts.Add($"{eq.HandSlot}: {(eq.Infusion == InfusionType.Normal ? "" : ArCalculator.GetInfusionShort(eq.Infusion) + " ")}{w.Name} +{eq.UpgradeLevel}");
                }
                int attCount = snap.AttunedSpellIds?.Length ?? 0;
                summary = (parts.Count > 0 ? string.Join("   ·   ", parts) : "Equipped: -") + (attCount > 0 ? $"   |   Attuned Spells: {attCount}" : "");
            }
            if (summary != _lastEquippedSummary) { _lastEquippedSummary = summary; _lblEquippedSummary.Text = summary; }
        }

        private bool ApplyRamToInputs(RamSnapshot snap)
        {
            var bon = snap.StatBonuses;
            int effStr = Math.Clamp(snap.Str + (bon?.Str ?? 0), 1, 99), effDex = Math.Clamp(snap.Dex + (bon?.Dex ?? 0), 1, 99);
            int effInt = Math.Clamp(snap.IntStat + (bon?.IntStat ?? 0), 1, 99), effFth = Math.Clamp(snap.Fth + (bon?.Fth ?? 0), 1, 99);
            int effVit = Math.Clamp(snap.Vit + (bon?.Vit ?? 0), 1, 99);
            int lowest = new[] { snap.Vgr + (bon?.Vgr ?? 0), snap.End + (bon?.End ?? 0), effVit, snap.Atn + (bon?.Atn ?? 0), effStr, effDex, effInt, effFth, snap.Adp + (bon?.Adp ?? 0) }.Where(v => v > 0).DefaultIfEmpty(3).Min();

            var r = snap.EquippedRings; var sg = snap.SpellGear;
            bool changed = _stpStr.CurrentValue != effStr || _stpDex.CurrentValue != effDex || _stpInt.CurrentValue != effInt || _stpFth.CurrentValue != effFth || _stpVit.CurrentValue != effVit || _lastRamLowest != lowest;
            if (r != null) changed |= _robLevel != r.RobLevel || _flynnOn != r.FlynnsRing || _dragonTier != r.DragonRingTier || _royalTier != r.RoyalSoldierTier || _clutchMag != r.MagicClutch || _clutchLtn != r.LightningClutch || _clutchFire != r.FireClutch || _clutchDark != r.DarkClutch;
            if (sg != null) changed |= _bufAbyss != sg.AbyssSeal || _bufSun != sg.SunSeal || _bufPenal != sg.PenalHandcuffs || _bufDomino != sg.DominoMask || _bufBlueDag != sg.BlueDagger;
            if (!changed) return false;

            _updatingInputs = true;
            try
            {
                _stpStr.SetValueSilent(effStr); _stpDex.SetValueSilent(effDex); _stpInt.SetValueSilent(effInt); _stpFth.SetValueSilent(effFth); _stpVit.SetValueSilent(effVit);
                _lastRamLowest = lowest;
                if (r != null)
                {
                    _robLevel = Math.Clamp(r.RobLevel, 0, 3); _flynnOn = r.FlynnsRing; _dragonTier = Math.Clamp(r.DragonRingTier, 0, 3); _royalTier = Math.Clamp(r.RoyalSoldierTier, 0, 3);
                    _clutchMag = r.MagicClutch; _clutchLtn = r.LightningClutch; _clutchFire = r.FireClutch; _clutchDark = r.DarkClutch;
                }
                if (sg != null) { _bufAbyss = sg.AbyssSeal; _bufSun = sg.SunSeal; _bufPenal = sg.PenalHandcuffs; _bufDomino = sg.DominoMask; _bufBlueDag = sg.BlueDagger; }
            }
            finally { _updatingInputs = false; }

            UpdateSandboxVisuals(); UpdateSpellBuffVisuals();
            return true;
        }

        private BuildInput CurrentBuild()
        {
            int str = _stpStr.CurrentValue, dex = _stpDex.CurrentValue, intel = _stpInt.CurrentValue, fth = _stpFth.CurrentValue, vit = _stpVit.CurrentValue;
            int lowest = (_ramEnabled && !_testModeActive) ? _lastRamLowest : Math.Min(Math.Min(str, dex), Math.Min(intel, Math.Min(fth, vit)));
            var bon = (_ramEnabled && !_testModeActive) ? _lastRamSnap?.StatBonuses : null;
            return new BuildInput(str, dex, intel, fth, vit, lowest, _advancedMode && _twoHanded, _cmbStatMode.SelectedIndex == 0 && _chkIncludeRings.Checked,
                _robLevel, _flynnOn, _dragonTier, _royalTier, _clutchMag, _clutchLtn, _clutchFire, _clutchDark,
                bon?.Str ?? 0, bon?.Dex ?? 0, bon?.IntStat ?? 0, bon?.Fth ?? 0, bon?.Vit ?? 0);
        }

        private static readonly BuildInput Equal40Build = new(40, 40, 40, 40, 14, 40, false, false, 0, false, 0, 0, false, false, false, false, 0, 0, 0, 0, 0);

        private InfusionType SelectedInfusion() => _cmbInfusion.SelectedIndex switch
        {
            0 => InfusionType.Normal,
            1 => InfusionType.Best,
            2 => InfusionType.Magic,
            3 => InfusionType.Lightning,
            4 => InfusionType.Fire,
            5 => InfusionType.Dark,
            6 => InfusionType.Poison,
            7 => InfusionType.Bleed,
            8 => InfusionType.Raw,
            9 => InfusionType.Enchanted,
            10 => InfusionType.Mundane,
            _ => InfusionType.Normal
        };

        private void Recalculate()
        {
            if (_spellsMode) { RecalculateSpells(); return; }
            if (_lvWeapons == null) return;

            var b = CurrentBuild();
            UpdateLiveStrip(b, ArCalculator.GetFlynnBonus(b.Vit, b.DragonRingTier, b.RoyalSoldierTier));
            if (_weapons.Count == 0) { _lvWeapons.Items.Clear(); _lblLiveStrip.Text = $"weapons_ar.json missing at: {_jsonPath}"; return; }

            HashSet<string>? ownedNames = _chkOwnedOnly.Checked ? _locationCache.Where(kv => kv.Value.Owned).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            string typeFilter = _cmbType.SelectedItem?.ToString() ?? "All", query = _txtSearch.Text.Trim();
            var targetInf = SelectedInfusion(); bool useMax = !_advancedMode || !_listBaseLv; int statMode = _cmbStatMode.SelectedIndex;

            var results = new List<ArResult>();
            foreach (var w in _weapons)
            {
                if (typeFilter == "Weapons Only" && w.IsCatalyst) continue;
                if (typeFilter == "Catalysts Only" && !w.IsCatalyst) continue;
                if (typeFilter != "All" && typeFilter != "Weapons Only" && typeFilter != "Catalysts Only" && !w.Type.Equals(typeFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (!MatchesInnateFilters(w)) continue;
                if (!string.IsNullOrEmpty(query) && !w.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                if (ownedNames != null && !ownedNames.Contains(w.Name)) continue;

                BuildInput evalBuild = statMode == 1 ? Equal40Build : (statMode == 2 ? ArCalculator.CreateMinReqBuild(w) : b);
                var res = targetInf == InfusionType.Best ? ArCalculator.CalculateBest(w, useMax, 0, evalBuild) : ArCalculator.Calculate(w, targetInf, 0, useMax, evalBuild);
                if (res == null) continue;
                if (statMode == 0 && _chkMeetReqOnly.Checked && !res.MeetsRequirements) continue;
                results.Add(res);
            }

            results.Sort((x, y) => y.DisplayAr.CompareTo(x.DisplayAr));
            int? prevSelectedId = _lvWeapons.SelectedItems.Count > 0 && _lvWeapons.SelectedItems[0].Tag is ArResult prev ? prev.Weapon.Id : null;

            _lvWeapons.BeginUpdate(); _lvWeapons.Items.Clear();
            foreach (var r in results)
            {
                string lvTag = r.Weapon.MaxLv > 0 ? $"+{r.Level}" : "";
                string dmgCol = targetInf == InfusionType.Best ? $"{ArCalculator.GetInfusionShort(r.Infusion)} · {r.DamageTypeText}" : r.DamageTypeText;
                var row = new ListViewItem($"{r.Weapon.Name} {lvTag}".Trim()) { Tag = r };
                row.SubItems.Add(r.Weapon.Type); row.SubItems.Add(dmgCol); row.SubItems.Add(r.DisplayAr.ToString());
                if (_advancedMode)
                {
                    row.SubItems.Add(r.Phys > 0 ? r.Phys.ToString() : "-"); row.SubItems.Add(r.ElemBreakdownText);
                    row.SubItems.Add(r.ScalingText); row.SubItems.Add($"{r.Weapon.Req[0]}/{r.Weapon.Req[1]}/{r.Weapon.Req[2]}/{r.Weapon.Req[3]}");
                    row.SubItems.Add($"{r.Weapon.Counter}/{r.Weapon.Weight:0.#}");
                }
                else row.SubItems.Add($"{r.Weapon.Req[0]}/{r.Weapon.Req[1]}/{r.Weapon.Req[2]}/{r.Weapon.Req[3]}");
                if (prevSelectedId == r.Weapon.Id) row.Selected = true;
                _lvWeapons.Items.Add(row);
            }
            _lvWeapons.EndUpdate(); ResizeColumns(); RefreshPopup(force: true);
        }

        private void RecalculateSpells()
        {
            if (_lvSpells == null) return;
            var b = CurrentBuild();
            UpdateLiveStrip(b, ArCalculator.GetFlynnBonus(b.Vit, b.DragonRingTier, b.RoyalSoldierTier));

            bool liveRam = _ramEnabled && _lastRamSnap?.InGame == true;
            int atn = liveRam ? Math.Clamp(_lastRamSnap!.Atn + (_lastRamSnap.StatBonuses?.Atn ?? 0), 1, 99) : 10;
            long? liveSouls = liveRam ? _lastRamSnap!.Souls : null;
            var attunedSet = new HashSet<uint>(liveRam ? (_lastRamSnap!.AttunedSpellIds ?? Array.Empty<uint>()) : Array.Empty<uint>());
            var buffs = new SpellBuffInput(_bufAbyss, _bufSun, _bufPenal, _bufDomino, _bufBlueDag, _bufUnleash);
            HashSet<string>? ownedNames = _chkSpellOwned.Checked ? _locationCache.Where(kv => kv.Value.Owned).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;

            string query = _txtSpellSearch.Text.Trim(); int schoolIdx = _cmbSpellSchool.SelectedIndex;
            string catSel = _cmbSpellCatalyst.SelectedItem?.ToString() ?? "Auto (Equipped / Best)";
            WeaponArDef? manualCat = catSel == "Auto (Equipped / Best)" ? null : _catalysts.FirstOrDefault(c => c.Name.Equals(catSel, StringComparison.OrdinalIgnoreCase));

            var results = new List<SpellCalcResult>();
            foreach (var sp in SpellCalculator.AllSpells)
            {
                if (schoolIdx > 0 && (int)sp.School != schoolIdx - 1) continue;
                if (_chkSpellDmgOnly.Checked && sp.Kind != SpellKind.Damage) continue;
                if (_chkSpellAttuned.Checked && !attunedSet.Contains(sp.Id)) continue;
                if (ownedNames != null && !ownedNames.Contains(sp.Name)) continue;
                if (!string.IsNullOrEmpty(query) && !sp.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;

                WeaponArDef? cat = manualCat; InfusionType catInf = SpellCalculator.RecommendedCatalystInfusion(sp.School);
                int catLv = 10; bool useMaxCat = true;

                if (cat == null)
                {
                    if (liveRam && _lastRamSnap!.EquippedWeapons != null)
                        foreach (var eq in _lastRamSnap.EquippedWeapons)
                            if (_weaponsById.TryGetValue((int)eq.WeaponId, out var eqW) && SpellCalculator.CanCastSchool(eqW, sp.School))
                            { cat = eqW; catInf = eq.Infusion; catLv = eq.UpgradeLevel; useMaxCat = false; break; }

                    if (cat == null)
                    {
                        int bestAr = -1;
                        foreach (var cand in _catalysts)
                        {
                            if (!SpellCalculator.CanCastSchool(cand, sp.School)) continue;
                            var infTry = cand.Inf.ContainsKey(((int)catInf).ToString()) ? catInf : InfusionType.Normal;
                            var res = ArCalculator.Calculate(cand, infTry, cand.MaxLv, true, b);
                            if (res == null) continue;
                            int elemAr = SpellCalculator.GetCatalystElementAr(res, sp.School);
                            if (elemAr > bestAr) { bestAr = elemAr; cat = cand; catInf = infTry; catLv = cand.MaxLv; useMaxCat = true; }
                        }
                    }
                }
                else { if (!SpellCalculator.CanCastSchool(cat, sp.School)) continue; if (!cat.Inf.ContainsKey(((int)catInf).ToString())) catInf = InfusionType.Normal; }

                var calc = SpellCalculator.CalculateSpell(sp, cat, catInf, catLv, useMaxCat, b, atn, buffs, liveSouls, attunedSet.Contains(sp.Id));
                if (_chkSpellReq.Checked && !calc.MeetsRequirements) continue;
                results.Add(calc);
            }

            results.Sort((x, y) => { int c = (y.PrimaryDamage + y.SplashDamage).CompareTo(x.PrimaryDamage + x.SplashDamage); return c != 0 ? c : string.Compare(x.Spell.Name, y.Spell.Name, StringComparison.OrdinalIgnoreCase); });
            uint? prevId = _lvSpells.SelectedItems.Count > 0 && _lvSpells.SelectedItems[0].Tag is SpellCalcResult pr ? pr.Spell.Id : null;

            _lvSpells.BeginUpdate(); _lvSpells.Items.Clear();
            foreach (var r in results)
            {
                var row = new ListViewItem((r.IsAttuned ? "★ " : "") + r.Spell.Name) { Tag = r };
                row.SubItems.Add(SpellCalculator.GetSchoolLabel(r.Spell.School)); row.SubItems.Add(r.DamageDisplay);
                row.SubItems.Add(r.Casts.ToString()); row.SubItems.Add($"{r.Spell.ReqInt}/{r.Spell.ReqFth}");
                row.SubItems.Add(r.Spell.Slots.ToString()); row.SubItems.Add(r.Spell.Note);
                if (prevId == r.Spell.Id) row.Selected = true;
                _lvSpells.Items.Add(row);
            }
            _lvSpells.EndUpdate(); ResizeSpellColumns(); UpdateSpellFooter();
        }

        private void UpdateSpellFooter()
        {
            if (_lvSpells.SelectedItems.Count == 0 || _lvSpells.SelectedItems[0].Tag is not SpellCalcResult r)
            {
                _lblSpellFooter.ForeColor = Ds2Theme.Gold;
                _lblSpellFooter.Text = $"Showing {_lvSpells.Items.Count} spells. Click any spell to see its catalyst AR and checklist location.";
                return;
            }
            var (loc, owned) = LookupItemLocation(r.Spell.Name);
            string locStr = !string.IsNullOrEmpty(loc) ? (owned ? $"✓ Owned ({loc})" : $"Where: {loc}") : (owned ? "✓ Owned" : "Shop / Boss Soul / Covenant");
            _lblSpellFooter.ForeColor = owned ? Ds2Theme.Success : Ds2Theme.Gold;
            _lblSpellFooter.Text = $"{r.Spell.Name}   |   Catalyst: {r.CatalystName} ({r.CatalystElementAr} Elem AR)   |   {locStr}";
        }

        private void UpdateLiveStrip(BuildInput b, int flynnVal)
        {
            if (!_spellsMode && _cmbStatMode.SelectedIndex == 1) { _lblLiveStrip.ForeColor = Ds2Theme.Info; _lblLiveStrip.Text = "EQUAL 40  ·  Fair comparison at 40 STR / 40 DEX / 40 INT / 40 FTH (No Rings)   |   Click: Preview · Double-Click: Pin"; return; }
            if (!_spellsMode && _cmbStatMode.SelectedIndex == 2) { _lblLiveStrip.ForeColor = Color.Orange; _lblLiveStrip.Text = "MIN REQ  ·  Each weapon shown at its own minimum stats (No Rings)   |   Click: Preview · Double-Click: Pin"; return; }

            static string FmtStat(string tag, int eff, int bon) => bon == 0 ? $"{tag} {eff}" : $"{tag} {eff} ({(bon > 0 ? "+" : "")}{bon})";
            string statsPart = $"{FmtStat("STR", b.Str, b.BonusStr)} · {FmtStat("DEX", b.Dex, b.BonusDex)} · {FmtStat("INT", b.IntStat, b.BonusInt)} · {FmtStat("FTH", b.Fth, b.BonusFth)} · {FmtStat("VIT", b.Vit, b.BonusVit)}";

            string ringsPart;
            if (!b.IncludeRings) ringsPart = "Rings: OFF";
            else if (_ramEnabled && !_testModeActive && _lastRamSnap?.EquippedRings != null)
            {
                string sum = _lastRamSnap.EquippedRings.SummaryText;
                if (b.FlynnsRing) sum = sum.Replace("Flynn", $"Flynn(+{flynnVal})");
                ringsPart = $"Rings: {sum}";
            }
            else
            {
                var rl = new List<string>();
                if (b.RobLevel > 0) rl.Add(b.RobLevel == 3 ? "RoB+2" : (b.RobLevel == 2 ? "RoB+1" : "RoB"));
                if (b.FlynnsRing) rl.Add($"Flynn(+{flynnVal})");
                if (b.DragonRingTier > 0) rl.Add($"Drg{b.DragonRingTier}");
                if (b.RoyalSoldierTier > 0) rl.Add($"RS+{b.RoyalSoldierTier - 1}");
                if (b.MagicClutch) rl.Add("MagC"); if (b.LightningClutch) rl.Add("LtnC"); if (b.FireClutch) rl.Add("FireC"); if (b.DarkClutch) rl.Add("DrkC");
                ringsPart = rl.Count > 0 ? "Rings: " + string.Join(", ", rl) : "Rings: None";
            }

            string prefix = !_ramEnabled ? "SAVE MODE · " : (_testModeActive ? "SANDBOX · " : (_lastRamSnap?.InGame == true ? "LIVE · " : ""));
            string tail = !_ramEnabled ? "Open Sandbox to edit stats" : (_spellsMode ? "★ = Attuned" : "Click: Preview · Double-Click: Pin");
            _lblLiveStrip.ForeColor = _testModeActive ? Ds2Theme.Gold : Ds2Theme.TextMuted;
            _lblLiveStrip.Text = $"{prefix}{statsPart}   |   {ringsPart}   |   {tail}";
        }

        private void RefreshPopup(bool force = false)
        {
            if (_plannerPopup == null || _plannerPopup.IsDisposed || !_plannerPopup.Visible) return;
            ArResult? sel = _lvWeapons.SelectedItems.Count > 0 ? _lvWeapons.SelectedItems[0].Tag as ArResult : null;
            _plannerPopup.RefreshAll(_ramEnabled ? _lastRamSnap : null, _ramEnabled, CurrentBuild(), sel, _cmbStatMode.SelectedIndex, force);
        }

        private void ResizeColumns()
        {
            if (_resizingCols || _lvWeapons == null) return;
            int avail = _lvWeapons.ClientSize.Width - 6; if (avail < 320) return;
            _resizingCols = true;
            try
            {
                if (_advancedMode && _lvWeapons.Columns.Count >= 9)
                {
                    int wType = 104, wDmg = _cmbInfusion.SelectedIndex == 1 ? 94 : 74, wAr = 54, wPhys = 50, wElem = 92, wScale = 132, wReq = 78, wCtr = 60;
                    _lvWeapons.Columns[0].Width = Math.Max(140, avail - wType - wDmg - wAr - wPhys - wElem - wScale - wReq - wCtr);
                    _lvWeapons.Columns[1].Width = wType; _lvWeapons.Columns[2].Width = wDmg; _lvWeapons.Columns[3].Width = wAr;
                    _lvWeapons.Columns[4].Width = wPhys; _lvWeapons.Columns[5].Width = wElem; _lvWeapons.Columns[6].Width = wScale;
                    _lvWeapons.Columns[7].Width = wReq; _lvWeapons.Columns[8].Width = wCtr;
                }
                else if (!_advancedMode && _lvWeapons.Columns.Count >= 5)
                {
                    int wType = 132, wDmg = _cmbInfusion.SelectedIndex == 1 ? 112 : 90, wAr = 66, wReq = 94;
                    _lvWeapons.Columns[0].Width = Math.Max(160, avail - wType - wDmg - wAr - wReq);
                    _lvWeapons.Columns[1].Width = wType; _lvWeapons.Columns[2].Width = wDmg; _lvWeapons.Columns[3].Width = wAr; _lvWeapons.Columns[4].Width = wReq;
                }
            }
            finally { _resizingCols = false; }
        }

        private void ResizeSpellColumns()
        {
            if (_lvSpells == null || _lvSpells.Columns.Count < 7) return;
            int avail = _lvSpells.ClientSize.Width - 6; if (avail < 400) return;
            int wSchool = 92, wDmg = 112, wCasts = 52, wReq = 64, wSlots = 48, wNote = 160;
            _lvSpells.Columns[0].Width = Math.Max(160, avail - wSchool - wDmg - wCasts - wReq - wSlots - wNote);
            _lvSpells.Columns[1].Width = wSchool; _lvSpells.Columns[2].Width = wDmg; _lvSpells.Columns[3].Width = wCasts;
            _lvSpells.Columns[4].Width = wReq; _lvSpells.Columns[5].Width = wSlots; _lvSpells.Columns[6].Width = wNote;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_hostForm != null)
                {
                    _hostForm.LocationChanged -= OnHostMoved; _hostForm.SizeChanged -= OnHostMoved;
                    _hostForm.VisibleChanged -= OnHostVisibleChanged; _hostForm.FormClosing -= OnHostClosing;
                }
                _plannerPopup?.Close(); _plannerPopup?.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class StatStepper : Panel
    {
        private readonly int _min, _max;
        private readonly Label _lblVal;
        private readonly Button _btnMinus, _btnPlus;
        private int _value;

        public int CurrentValue => _value;
        public event Action? ValueChanged;

        public StatStepper(string label, Color accent, int min, int max, int initial)
        {
            _min = min; _max = max; _value = Math.Clamp(initial, min, max);
            this.BackColor = Ds2Theme.BgCanvas;

            var lblTag = new Label { Text = label, ForeColor = accent, Font = new Font("Segoe UI", 7.6f, FontStyle.Bold), Dock = DockStyle.Left, Width = 30, TextAlign = ContentAlignment.MiddleCenter };
            _btnMinus = MakeStepBtn("−", DockStyle.Left, () => Step(-1));
            _btnPlus = MakeStepBtn("+", DockStyle.Right, () => Step(+1));
            _lblVal = new Label { Text = _value.ToString(), ForeColor = Ds2Theme.TextPrimary, Font = new Font("Consolas", 9.1f, FontStyle.Bold), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };

            this.Controls.Add(_lblVal); this.Controls.Add(_btnMinus); this.Controls.Add(lblTag); this.Controls.Add(_btnPlus);
            this.MouseWheel += (_, e) => Step(e.Delta > 0 ? 1 : -1);
            _lblVal.MouseWheel += (_, e) => Step(e.Delta > 0 ? 1 : -1);
            this.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1); };
        }

        public void RefreshTheme()
        {
            this.BackColor = Ds2Theme.BgCanvas;
            _btnMinus.BackColor = Ds2Theme.BgSurface; _btnMinus.FlatAppearance.MouseOverBackColor = Ds2Theme.BgInput;
            _btnPlus.BackColor = Ds2Theme.BgSurface; _btnPlus.FlatAppearance.MouseOverBackColor = Ds2Theme.BgInput;
            this.Invalidate(true);
        }

        private static Button MakeStepBtn(string text, DockStyle dock, Action onClick)
        {
            var b = new Button { Text = text, Dock = dock, Width = 20, FlatStyle = FlatStyle.Flat, BackColor = Ds2Theme.BgSurface, ForeColor = Ds2Theme.TextMuted, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = Ds2Theme.BgInput;
            b.Click += (_, _) => onClick();
            return b;
        }

        private void Step(int dir)
        {
            int mult = (ModifierKeys & Keys.Shift) != 0 ? 5 : 1;
            int next = Math.Clamp(_value + dir * mult, _min, _max);
            if (next == _value) return;
            _value = next; _lblVal.Text = _value.ToString();
            ValueChanged?.Invoke();
        }

        public void SetValueSilent(int val)
        {
            int clamped = Math.Clamp(val, _min, _max);
            if (clamped == _value) return;
            _value = clamped; _lblVal.Text = _value.ToString();
        }
    }

    internal sealed class ArPlannerPopupForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HT_CAPTION = 0x2;

        private static readonly (string Name, int Sl, int Vgr, int End, int Vit, int Atn, int Str, int Dex, int Adp, int Int, int Fth)[] FullClassBases =
        {
            ("Warrior",   12,  7, 6,  6,  5, 15, 11,  5,  5,  5),
            ("Knight",    13, 12, 6,  7,  4, 11,  8,  9,  3,  6),
            ("Swordsman", 12,  4, 8,  4,  6,  9, 16,  6,  7,  5),
            ("Bandit",    11,  9, 7, 11,  2,  9, 14,  3,  1,  8),
            ("Cleric",    14, 10, 3,  8, 10, 11,  5,  4,  4, 12),
            ("Sorcerer",  11,  5, 6,  5, 12,  3,  7,  8, 14,  4),
            ("Explorer",  10,  7, 6,  9,  7,  6,  6, 12,  5,  5),
            ("Deprived",   1,  6, 6,  6,  6,  6,  6,  6,  6,  6)
        };

        private sealed class WeaponTabState
        {
            public WeaponArDef Weapon { get; }
            public InfusionType SelectedInfusion { get; set; }
            public int CustomLevel { get; set; }
            public WeaponTabState(WeaponArDef w, InfusionType inf, int lv)
            { Weapon = w; SelectedInfusion = inf; CustomLevel = Math.Clamp(lv, 0, Math.Max(0, w.MaxLv)); }
        }

        private const int TabPlanner = -2;
        private const int TabPreview = -1;

        private readonly Func<string, (string Location, bool Owned)> _locationLookup;
        private readonly Func<List<(WeaponArDef Weapon, InfusionType Inf, int Level)>> _equippedLoader;
        private readonly List<WeaponTabState> _pinnedTabs = new();
        private WeaponTabState? _previewTab;
        private int _activeTabIndex = TabPlanner;
        private int? _lastFocusedWeaponId;

        private readonly Panel _topBar = new();
        private readonly FlowLayoutPanel _tabStrip = new();
        private readonly Panel _plannerView = new();
        private readonly Panel _weaponView = new();
        private readonly Panel _weaponTop = new();

        private readonly Button _btnNextLevels = new();
        private readonly Button _btnRebirth = new();
        private readonly Button _btnUseEquipped = new();
        private readonly Label _lblClassAuto = new();
        private readonly ComboBox _cmbClassOverride = new();
        private readonly StatStepper _stpPoints;
        private readonly CheckBox _chkPlannerRings = new();
        private readonly CheckBox _chkMaxLv = new();
        private readonly CheckBox _chkHybrid = new();
        private readonly Button _btnHybridMode = new();
        private readonly Label _lblSouls = new();
        private readonly Label _lblCanAfford = new();
        private readonly Label _lblNeedMore = new();
        private readonly Panel _weaponCardsPanel = new();
        private readonly Panel _recBox = new();
        private readonly Label _lblBestAlloc = new();
        private readonly Panel _roadmapBox = new();
        private readonly Label _lblRoadmap = new();
        private Color _roadmapStripeCol = Ds2Theme.Info;

        private readonly Panel _statSheetPanel = new();
        private readonly Label _lblSheetTitle = new();
        private readonly StatSheetRow _rowStr, _rowDex, _rowInt, _rowFth;
        private readonly Label _lblDarkPairBox = new();
        private readonly Label _lblReqBox = new();
        private readonly Panel _softcapBox = new();

        private bool _rebirthMode, _balancedHybrid = true, _userOverrodeClass, _ramEnabled = true;
        private int _statMode = 0;
        private bool _userEditedPoints, _pointsAutoInitialized;
        private string _lastPlannerSig = "", _lastWeaponSig = "", _lastAutoClassChar = "", _lastPointsChar = "";

        private readonly Label _lblWepHeader = new(), _lblWepLocation = new(), _lblWepMeta = new();
        private readonly ComboBox _cmbWepLevel = new();
        private readonly Button _btnWepMaxToggle = new();
        private readonly ArListView _lvWepInfusions;
        private bool _loadingWepLevel, _wepForceMax;

        private RamSnapshot? _lastSnap;
        private BuildInput? _lastBuild;
        private ArResult? _lastSelected;

        public event Action? StateChanged;
        public event Action? CloseRequested;

        public ArPlannerPopupForm(
            Func<string, (string Location, bool Owned)> locationLookup,
            Func<List<(WeaponArDef Weapon, InfusionType Inf, int Level)>> equippedLoader)
        {
            _locationLookup = locationLookup; _equippedLoader = equippedLoader;

            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.BackColor = Ds2Theme.BgSurface;
            this.Opacity = 1.0;
            this.Size = new Size(662, 474);
            this.DoubleBuffered = true;

            _topBar.Dock = DockStyle.Top; _topBar.Height = 32; _topBar.BackColor = Ds2Theme.BgTitleBar;
            _topBar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(this.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0); } };
            _topBar.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1); };

            var btnClose = new Button
            {
                Text = "×",
                ForeColor = Ds2Theme.Danger,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                Size = new Size(30, 31),
                Dock = DockStyle.Right,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 0; btnClose.FlatAppearance.MouseOverBackColor = Color.FromArgb(160, 44, 52);
            btnClose.Click += (_, _) => { this.Hide(); CloseRequested?.Invoke(); };

            _tabStrip.Dock = DockStyle.Fill; _tabStrip.FlowDirection = FlowDirection.LeftToRight;
            _tabStrip.WrapContents = false; _tabStrip.Padding = new Padding(6, 4, 2, 0); _tabStrip.BackColor = Color.Transparent;
            _tabStrip.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(this.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0); } };
            _topBar.Controls.Add(_tabStrip); _topBar.Controls.Add(btnClose);

            _stpPoints = new StatStepper("PTS", Ds2Theme.Gold, 1, 150, 1) { Location = new Point(12, 42), Size = new Size(102, 26) };
            _stpPoints.ValueChanged += () => { _userEditedPoints = true; StateChanged?.Invoke(); };

            _rowStr = new StatSheetRow("STR", Color.FromArgb(240, 178, 114));
            _rowDex = new StatSheetRow("DEX", Color.FromArgb(118, 214, 152));
            _rowInt = new StatSheetRow("INT", Color.DeepSkyBlue);
            _rowFth = new StatSheetRow("FTH", Color.Gold);

            BuildPlannerView();

            _lvWepInfusions = new ArListView(rowHeight: 26, fontSize: 9.5f, colorByInfusion: true) { Dock = DockStyle.Fill };
            BuildWeaponView();

            this.Controls.Add(_plannerView); this.Controls.Add(_weaponView); this.Controls.Add(_topBar);
            RebuildTabStrip(); SwitchView();
        }

        public void RefreshTheme()
        {
            this.BackColor = Ds2Theme.BgSurface;
            _topBar.BackColor = Ds2Theme.BgTitleBar;
            _plannerView.BackColor = Ds2Theme.BgSurface;
            _weaponView.BackColor = Ds2Theme.BgCanvas;
            _weaponTop.BackColor = Ds2Theme.BgSurfaceAlt;
            _weaponCardsPanel.BackColor = Ds2Theme.BgCanvas;
            _recBox.BackColor = Ds2Theme.BgCanvas;
            _roadmapBox.BackColor = Ds2Theme.BgCanvas;
            _statSheetPanel.BackColor = Ds2Theme.BgCanvas;
            _softcapBox.BackColor = Ds2Theme.BgSurface;
            _cmbClassOverride.BackColor = Ds2Theme.BgInput;
            _cmbWepLevel.BackColor = Ds2Theme.BgInput;

            _stpPoints.RefreshTheme();
            _rowStr.RefreshTheme(); _rowDex.RefreshTheme(); _rowInt.RefreshTheme(); _rowFth.RefreshTheme();
            _lvWepInfusions.RefreshTheme();

            Ds2Theme.StylePrimaryButton(_btnNextLevels, !_rebirthMode);
            Ds2Theme.StylePrimaryButton(_btnRebirth, _rebirthMode);
            RebuildTabStrip();
            this.Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Ds2Theme.BorderAccent, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, this.Width - 1, this.Height - 1);
        }

        public void SnapToHost(Form? host)
        {
            if (host == null || host.IsDisposed) return;
            Rectangle wa = Screen.FromControl(host).WorkingArea;
            int x = host.Right + 8;
            if (x + this.Width > wa.Right) x = Math.Max(wa.Left, host.Right - this.Width - 14);
            int y = Math.Clamp(host.Top + 40, wa.Top, Math.Max(wa.Top, wa.Bottom - this.Height));
            this.Location = new Point(x, y);
        }

        private void BuildPlannerView()
        {
            _plannerView.Dock = DockStyle.Fill; _plannerView.BackColor = Ds2Theme.BgSurface;

            _btnNextLevels.Text = "Next Levels"; _btnNextLevels.Location = new Point(12, 10); _btnNextLevels.Size = new Size(84, 24);
            _btnNextLevels.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold); Ds2Theme.StylePrimaryButton(_btnNextLevels, true);
            _btnNextLevels.Click += (_, _) => { _rebirthMode = false; UpdateModeButtons(); StateChanged?.Invoke(); };

            _btnRebirth.Text = "Rebirth"; _btnRebirth.Location = new Point(100, 10); _btnRebirth.Size = new Size(64, 24);
            _btnRebirth.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold); Ds2Theme.StylePrimaryButton(_btnRebirth, false);
            _btnRebirth.Click += (_, _) => { _rebirthMode = true; UpdateModeButtons(); StateChanged?.Invoke(); };

            _btnUseEquipped.Text = "Use Equipped"; _btnUseEquipped.Location = new Point(226, 10); _btnUseEquipped.Size = new Size(100, 24);
            _btnUseEquipped.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold); Ds2Theme.StyleActionButton(_btnUseEquipped, Ds2Theme.Success, subtle: true);
            _btnUseEquipped.Click += (_, _) => LoadFromEquippedRam();

            _chkPlannerRings.Text = "Rings"; _chkPlannerRings.ForeColor = Ds2Theme.Gold; _chkPlannerRings.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            _chkPlannerRings.AutoSize = true; _chkPlannerRings.Checked = true; _chkPlannerRings.Location = new Point(122, 46); _chkPlannerRings.Cursor = Cursors.Hand;
            _chkPlannerRings.CheckedChanged += (_, _) => StateChanged?.Invoke();

            _chkMaxLv.Text = "Max Lv"; _chkMaxLv.ForeColor = Ds2Theme.Info; _chkMaxLv.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            _chkMaxLv.AutoSize = true; _chkMaxLv.Location = new Point(180, 46); _chkMaxLv.Cursor = Cursors.Hand;
            _chkMaxLv.CheckedChanged += (_, _) => StateChanged?.Invoke();

            _chkHybrid.Text = "Hybrid"; _chkHybrid.ForeColor = Color.LightSkyBlue; _chkHybrid.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            _chkHybrid.AutoSize = true; _chkHybrid.Location = new Point(244, 46); _chkHybrid.Cursor = Cursors.Hand;
            _chkHybrid.CheckedChanged += (_, _) => { _btnHybridMode.Visible = !_rebirthMode && _chkHybrid.Checked; StateChanged?.Invoke(); };

            _lblClassAuto.Location = new Point(12, 74); _lblClassAuto.Size = new Size(196, 22);
            _lblClassAuto.ForeColor = Ds2Theme.Gold; _lblClassAuto.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            _lblClassAuto.TextAlign = ContentAlignment.MiddleLeft; _lblClassAuto.Visible = false;

            _cmbClassOverride.Location = new Point(212, 73); _cmbClassOverride.Width = 114; _cmbClassOverride.Font = new Font("Segoe UI", 8.0f);
            Ds2Theme.StyleCombo(_cmbClassOverride, Ds2Theme.Gold);
            foreach (var cls in ArCalculator.StartingClasses) _cmbClassOverride.Items.Add(cls);
            _cmbClassOverride.SelectedIndex = 0; _cmbClassOverride.Visible = false;
            _cmbClassOverride.SelectedIndexChanged += (_, _) => { _userOverrodeClass = true; StateChanged?.Invoke(); };

            _btnHybridMode.Text = "Balanced"; _btnHybridMode.Location = new Point(248, 73); _btnHybridMode.Size = new Size(78, 22);
            _btnHybridMode.Font = new Font("Segoe UI", 7.8f, FontStyle.Bold); _btnHybridMode.Visible = false;
            Ds2Theme.StyleActionButton(_btnHybridMode, Ds2Theme.Success, subtle: true);
            _btnHybridMode.Click += (_, _) =>
            {
                _balancedHybrid = !_balancedHybrid;
                _btnHybridMode.Text = _balancedHybrid ? "Balanced" : "Max Sum";
                Ds2Theme.StyleActionButton(_btnHybridMode, _balancedHybrid ? Ds2Theme.Success : Ds2Theme.Gold, subtle: true);
                StateChanged?.Invoke();
            };

            _lblSouls.Location = new Point(12, 102); _lblSouls.Size = new Size(314, 17); _lblSouls.ForeColor = Ds2Theme.Success; _lblSouls.Font = new Font("Consolas", 8.4f, FontStyle.Bold);
            _lblCanAfford.Location = new Point(12, 121); _lblCanAfford.Size = new Size(166, 17); _lblCanAfford.ForeColor = Ds2Theme.Info; _lblCanAfford.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            _lblNeedMore.Location = new Point(178, 121); _lblNeedMore.Size = new Size(148, 17); _lblNeedMore.ForeColor = Ds2Theme.Gold; _lblNeedMore.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold); _lblNeedMore.TextAlign = ContentAlignment.MiddleRight;

            _weaponCardsPanel.Location = new Point(12, 146); _weaponCardsPanel.Size = new Size(314, 138);
            _weaponCardsPanel.BackColor = Ds2Theme.BgCanvas; _weaponCardsPanel.AutoScroll = true;

            _recBox.Location = new Point(12, 292); _recBox.Size = new Size(314, 68); _recBox.BackColor = Ds2Theme.BgCanvas;
            _recBox.Paint += (_, e) =>
            {
                using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, _recBox.Width - 1, _recBox.Height - 1);
                using var s = new SolidBrush(Ds2Theme.Accent); e.Graphics.FillRectangle(s, 0, 0, 3, _recBox.Height);
            };
            _lblBestAlloc.Location = new Point(10, 5); _lblBestAlloc.Size = new Size(298, 58);
            _lblBestAlloc.ForeColor = Ds2Theme.Gold; _lblBestAlloc.Font = new Font("Segoe UI", 8.7f, FontStyle.Bold);
            _recBox.Controls.Add(_lblBestAlloc);

            _roadmapBox.Location = new Point(12, 368); _roadmapBox.Size = new Size(314, 58); _roadmapBox.BackColor = Ds2Theme.BgCanvas; _roadmapBox.Visible = false;
            _roadmapBox.Paint += (_, e) =>
            {
                using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, _roadmapBox.Width - 1, _roadmapBox.Height - 1);
                using var s = new SolidBrush(_roadmapStripeCol); e.Graphics.FillRectangle(s, 0, 0, 3, _roadmapBox.Height);
            };
            _lblRoadmap.Location = new Point(10, 5); _lblRoadmap.Size = new Size(298, 48);
            _lblRoadmap.ForeColor = Ds2Theme.Info; _lblRoadmap.Font = new Font("Segoe UI", 8.1f, FontStyle.Bold);
            _roadmapBox.Controls.Add(_lblRoadmap);

            // --- RIGHT COLUMN: EMERALD HERALD STAT SHEET + DS2 SOFTCAPS ---
            _statSheetPanel.Location = new Point(338, 10); _statSheetPanel.Size = new Size(312, 416); _statSheetPanel.BackColor = Ds2Theme.BgCanvas;
            _statSheetPanel.Paint += (_, e) =>
            {
                using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, _statSheetPanel.Width - 1, _statSheetPanel.Height - 1);
                using var gp = new Pen(Ds2Theme.BorderAccent, 1); e.Graphics.DrawLine(gp, 1, 0, _statSheetPanel.Width - 2, 0);
            };

            _lblSheetTitle.Text = "PROJECTED LEVEL UP"; _lblSheetTitle.ForeColor = Ds2Theme.Gold;
            _lblSheetTitle.Font = new Font("Georgia", 9.4f, FontStyle.Bold); _lblSheetTitle.Location = new Point(12, 10); _lblSheetTitle.Size = new Size(288, 20);

            var lblColHdr = new Label { Text = "STAT     NOW  →  NEW    ADD    NEXT +1", ForeColor = Ds2Theme.TextDim, Font = new Font("Consolas", 7.8f, FontStyle.Bold), Location = new Point(12, 36), Size = new Size(288, 16) };
            var hdrDiv = new Panel { Location = new Point(12, 54), Size = new Size(288, 1), BackColor = Ds2Theme.Border };

            _rowStr.Location = new Point(10, 62); _rowStr.Size = new Size(292, 42);
            _rowDex.Location = new Point(10, 110); _rowDex.Size = new Size(292, 42);
            _rowInt.Location = new Point(10, 158); _rowInt.Size = new Size(292, 42);
            _rowFth.Location = new Point(10, 206); _rowFth.Size = new Size(292, 42);

            _lblDarkPairBox.Location = new Point(12, 254); _lblDarkPairBox.Size = new Size(288, 42);
            _lblDarkPairBox.BackColor = Color.FromArgb(27, 21, 38); _lblDarkPairBox.ForeColor = Color.MediumPurple;
            _lblDarkPairBox.Font = new Font("Consolas", 8.2f, FontStyle.Bold); _lblDarkPairBox.TextAlign = ContentAlignment.MiddleCenter; _lblDarkPairBox.Visible = false;

            _lblReqBox.Location = new Point(12, 302); _lblReqBox.Size = new Size(288, 34);
            _lblReqBox.ForeColor = Ds2Theme.Danger; _lblReqBox.Font = new Font("Segoe UI", 8.1f, FontStyle.Bold);

            _softcapBox.Location = new Point(12, 342); _softcapBox.Size = new Size(288, 66);
            _softcapBox.BackColor = Ds2Theme.BgSurface;
            _softcapBox.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, _softcapBox.Width - 1, _softcapBox.Height - 1); };

            var lblScHdr = new Label { Text = "DS2 SOFTCAPS", ForeColor = Ds2Theme.Gold, Font = new Font("Segoe UI", 7.3f, FontStyle.Bold), Location = new Point(8, 5), AutoSize = true };
            var lblScBody = new Label
            {
                Text = "STR/DEX 40 (50)  ·  Mag/Ltn 40 (50)\nDark 30/30  ·  Fire 60 total  ·  AGL 96/99/105\nVGR 20/50  ·  END 20  ·  VIT 29 (Flynn ≤14)",
                ForeColor = Ds2Theme.TextMuted,
                Font = new Font("Consolas", 7.3f),
                Location = new Point(8, 20),
                Size = new Size(274, 42)
            };
            _softcapBox.Controls.Add(lblScHdr); _softcapBox.Controls.Add(lblScBody);

            _statSheetPanel.Controls.AddRange(new Control[]
            {
                _lblSheetTitle, lblColHdr, hdrDiv, _rowStr, _rowDex, _rowInt, _rowFth, _lblDarkPairBox, _lblReqBox, _softcapBox
            });

            _plannerView.Controls.AddRange(new Control[]
            {
                _btnNextLevels, _btnRebirth, _btnUseEquipped, _stpPoints, _chkPlannerRings, _chkMaxLv, _chkHybrid,
                _lblClassAuto, _cmbClassOverride, _btnHybridMode,
                _lblSouls, _lblCanAfford, _lblNeedMore, _weaponCardsPanel, _recBox, _roadmapBox, _statSheetPanel
            });
        }

        private void BuildWeaponView()
        {
            _weaponView.Dock = DockStyle.Fill; _weaponView.BackColor = Ds2Theme.BgCanvas; _weaponView.Visible = false;

            _weaponTop.Dock = DockStyle.Top; _weaponTop.Height = 84; _weaponTop.BackColor = Ds2Theme.BgSurfaceAlt;
            _weaponTop.Paint += (_, e) => { using var p = new Pen(Ds2Theme.Border, 1); e.Graphics.DrawLine(p, 0, _weaponTop.Height - 1, _weaponTop.Width, _weaponTop.Height - 1); };

            _lblWepHeader.Location = new Point(12, 6); _lblWepHeader.Size = new Size(460, 20); _lblWepHeader.ForeColor = Ds2Theme.Gold; _lblWepHeader.Font = new Font("Georgia", 10.2f, FontStyle.Bold);
            _lblWepLocation.Location = new Point(12, 28); _lblWepLocation.Size = new Size(480, 18); _lblWepLocation.ForeColor = Ds2Theme.Success; _lblWepLocation.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            _lblWepMeta.Location = new Point(12, 47); _lblWepMeta.Size = new Size(520, 16); _lblWepMeta.ForeColor = Ds2Theme.TextMuted; _lblWepMeta.Font = new Font("Segoe UI", 8.1f);
            var lblHint = new Label { Text = "Double-click any infusion row below to send it straight to Level Planner", ForeColor = Ds2Theme.GoldSoft, Font = new Font("Segoe UI", 7.8f, FontStyle.Italic), AutoSize = true, Location = new Point(12, 64) };

            _cmbWepLevel.Location = new Point(584, 8); _cmbWepLevel.Width = 62; _cmbWepLevel.Font = new Font("Segoe UI", 8.6f, FontStyle.Bold);
            Ds2Theme.StyleCombo(_cmbWepLevel, Ds2Theme.Gold);
            _cmbWepLevel.SelectedIndexChanged += (_, _) =>
            {
                if (_loadingWepLevel) return;
                var tab = GetCurrentWeaponTab(); if (tab == null) return;
                _wepForceMax = false;
                tab.CustomLevel = tab.Weapon.MaxLv <= 0 ? 0 : Math.Clamp(tab.Weapon.MaxLv - _cmbWepLevel.SelectedIndex, 0, tab.Weapon.MaxLv);
                UpdateWepMaxToggleText(tab); RefreshActiveWeaponTab(force: true);
            };

            _btnWepMaxToggle.Text = "Cur / Max"; _btnWepMaxToggle.Location = new Point(572, 36); _btnWepMaxToggle.Size = new Size(74, 22);
            _btnWepMaxToggle.Font = new Font("Segoe UI", 7.8f, FontStyle.Bold); Ds2Theme.StyleActionButton(_btnWepMaxToggle, Ds2Theme.Info, subtle: true);
            _btnWepMaxToggle.Click += (_, _) => { var tab = GetCurrentWeaponTab(); if (tab == null || tab.Weapon.MaxLv <= 0) return; _wepForceMax = !_wepForceMax; UpdateWepMaxToggleText(tab); RefreshActiveWeaponTab(force: true); };

            _weaponTop.Controls.AddRange(new Control[] { _lblWepHeader, _lblWepLocation, _lblWepMeta, lblHint, _cmbWepLevel, _btnWepMaxToggle });

            _lvWepInfusions.Columns.Add("Infusion", 104); _lvWepInfusions.Columns.Add("AR", 56); _lvWepInfusions.Columns.Add("Phys", 54);
            _lvWepInfusions.Columns.Add("Elem", 104); _lvWepInfusions.Columns.Add("Scaling (%)", 228); _lvWepInfusions.Columns.Add("P/B", 90);
            _lvWepInfusions.MouseDoubleClick += (_, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var tab = GetCurrentWeaponTab(); if (tab == null) return;
                var hit = _lvWepInfusions.HitTest(e.Location); if (hit.Item?.Tag is not ArResult clicked) return;
                tab.SelectedInfusion = clicked.Infusion; _lastFocusedWeaponId = tab.Weapon.Id;
                _activeTabIndex = TabPlanner; RebuildTabStrip(); SwitchView(); RefreshPlannerView(force: true);
            };

            _weaponView.Controls.Add(_lvWepInfusions); _weaponView.Controls.Add(_weaponTop);
        }

        private StartingClassDef ResolveStartingClass(out bool isAuto)
        {
            isAuto = false;
            if (_lastSnap?.InGame == true)
            {
                string cname = _lastSnap.CharName ?? "";
                if (!string.Equals(cname, _lastAutoClassChar, StringComparison.OrdinalIgnoreCase))
                {
                    _lastAutoClassChar = cname;
                    _userOverrodeClass = false;
                }
            }

            if (!_userOverrodeClass && _lastSnap?.InGame == true)
            {
                string? ramClassName = RamWatcher.GetStartingClassName(_lastSnap.StartingClassId);
                if (!string.IsNullOrEmpty(ramClassName))
                {
                    var exact = ArCalculator.StartingClasses.FirstOrDefault(x => x.Name.Equals(ramClassName, StringComparison.OrdinalIgnoreCase));
                    if (exact != null)
                    {
                        isAuto = true;
                        int idx = Array.IndexOf(ArCalculator.StartingClasses, exact);
                        if (idx >= 0 && _cmbClassOverride.SelectedIndex != idx)
                        {
                            bool prev = _userOverrodeClass;
                            _cmbClassOverride.SelectedIndex = idx;
                            _userOverrodeClass = prev;
                        }
                        return exact;
                    }
                }

                var s = _lastSnap;
                var valid = FullClassBases
                    .Where(c => s.Level >= c.Sl && s.Vgr >= c.Vgr && s.End >= c.End && s.Vit >= c.Vit && s.Atn >= c.Atn &&
                                s.Str >= c.Str && s.Dex >= c.Dex && s.Adp >= c.Adp && s.IntStat >= c.Int && s.Fth >= c.Fth)
                    .OrderBy(c => (s.Vgr - c.Vgr) + (s.End - c.End) + (s.Vit - c.Vit) + (s.Atn - c.Atn) + (s.Str - c.Str) + (s.Dex - c.Dex) + (s.Adp - c.Adp) + (s.IntStat - c.Int) + (s.Fth - c.Fth))
                    .FirstOrDefault();

                if (!string.IsNullOrEmpty(valid.Name))
                {
                    var match = ArCalculator.StartingClasses.FirstOrDefault(x => x.Name.Equals(valid.Name, StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                    {
                        isAuto = true;
                        int idx = Array.IndexOf(ArCalculator.StartingClasses, match);
                        if (idx >= 0 && _cmbClassOverride.SelectedIndex != idx)
                        {
                            bool prev = _userOverrodeClass;
                            _cmbClassOverride.SelectedIndex = idx;
                            _userOverrodeClass = prev;
                        }
                        return match;
                    }
                }
            }
            return _cmbClassOverride.SelectedItem as StartingClassDef ?? ArCalculator.StartingClasses[0];
        }

        private WeaponTabState? GetCurrentWeaponTab() => _activeTabIndex == TabPreview ? _previewTab : (_activeTabIndex >= 0 && _activeTabIndex < _pinnedTabs.Count ? _pinnedTabs[_activeTabIndex] : null);

        private void UpdateWepMaxToggleText(WeaponTabState tab)
        {
            if (tab.Weapon.MaxLv <= 0) { _btnWepMaxToggle.Visible = false; return; }
            _btnWepMaxToggle.Visible = true;
            _btnWepMaxToggle.Text = _wepForceMax ? $"Max (+{tab.Weapon.MaxLv})" : $"Cur (+{tab.CustomLevel})";
            Ds2Theme.StyleActionButton(_btnWepMaxToggle, _wepForceMax ? Ds2Theme.Gold : Ds2Theme.Info, subtle: true);
        }

        public void SyncDefaultPointsOnOpen()
        {
            _userEditedPoints = false;
            _pointsAutoInitialized = false;
        }

        private void UpdateModeButtons()
        {
            Ds2Theme.StylePrimaryButton(_btnNextLevels, !_rebirthMode);
            Ds2Theme.StylePrimaryButton(_btnRebirth, _rebirthMode);
            _lblClassAuto.Visible = _rebirthMode;
            _cmbClassOverride.Visible = _rebirthMode;
            _btnHybridMode.Visible = !_rebirthMode && _chkHybrid.Checked;
            _userEditedPoints = false;
            _pointsAutoInitialized = false;

            if (_rebirthMode)
            {
                if (_ramEnabled && _lastSnap?.InGame == true)
                {
                    var cls = ResolveStartingClass(out _);
                    int pool = Math.Clamp(_lastSnap.Level - cls.StartSl, 1, 150);
                    _stpPoints.SetValueSilent(pool);
                }
                else if (_stpPoints.CurrentValue < 20)
                {
                    _stpPoints.SetValueSilent(40);
                }
            }
            else
            {
                if (_ramEnabled && _lastSnap?.InGame == true)
                {
                    var ss = ArCalculator.CalculateSoulStatus(_lastSnap.Level, _lastSnap.Souls, 1);
                    _stpPoints.SetValueSilent(Math.Clamp(Math.Max(1, ss.AffordableNow), 1, 150));
                    _pointsAutoInitialized = true;
                }
                else if (_stpPoints.CurrentValue > 30)
                {
                    _stpPoints.SetValueSilent(1);
                }
            }
        }

        private void LoadFromEquippedRam()
        {
            var eqList = _equippedLoader(); if (eqList.Count == 0) return;
            _pinnedTabs.Clear(); foreach (var (w, inf, lv) in eqList) _pinnedTabs.Add(new WeaponTabState(w, inf, lv));
            _lastFocusedWeaponId = _pinnedTabs[0].Weapon.Id;
            _chkHybrid.Enabled = _pinnedTabs.Count >= 2; _chkHybrid.Checked = _pinnedTabs.Count >= 2;
            _btnHybridMode.Visible = !_rebirthMode && _chkHybrid.Checked;
            _activeTabIndex = TabPlanner; RebuildTabStrip(); SwitchView(); RefreshPlannerView(force: true);
        }

        public void SetPreviewWeapon(WeaponArDef weapon, InfusionType inf, int level, bool switchToPreviewIfNotOnPlanner)
        {
            if (_previewTab != null && _previewTab.Weapon.Id == weapon.Id) _previewTab.SelectedInfusion = inf;
            else { _previewTab = new WeaponTabState(weapon, inf, level); _wepForceMax = false; }
            _lastFocusedWeaponId = weapon.Id;
            if (switchToPreviewIfNotOnPlanner && _activeTabIndex != TabPlanner) _activeTabIndex = TabPreview;
            RebuildTabStrip(); SwitchView();
        }

        public void AddOrUpdateWeaponTab(WeaponArDef weapon, InfusionType inf, int level)
        {
            int existing = _pinnedTabs.FindIndex(t => t.Weapon.Id == weapon.Id && t.SelectedInfusion == inf);
            if (existing >= 0) { _pinnedTabs[existing].CustomLevel = Math.Clamp(level, 0, Math.Max(0, weapon.MaxLv)); _activeTabIndex = existing; }
            else { if (_pinnedTabs.Count >= 4) _pinnedTabs.RemoveAt(0); _pinnedTabs.Add(new WeaponTabState(weapon, inf, level)); _activeTabIndex = _pinnedTabs.Count - 1; }
            if (_previewTab != null && _previewTab.Weapon.Id == weapon.Id) _previewTab = null;
            _lastFocusedWeaponId = weapon.Id; RebuildTabStrip(); SwitchView();
        }

        private void RebuildTabStrip()
        {
            _tabStrip.SuspendLayout(); _tabStrip.Controls.Clear();
            var btnPlan = MakeStripTab("Level Planner", _activeTabIndex == TabPlanner, false, false);
            btnPlan.Click += (_, _) => { _activeTabIndex = TabPlanner; RebuildTabStrip(); SwitchView(); RefreshPlannerView(true); };
            _tabStrip.Controls.Add(btnPlan);

            if (_previewTab != null)
            {
                string sp = _previewTab.Weapon.Name.Length > 14 ? _previewTab.Weapon.Name[..13] + "…" : _previewTab.Weapon.Name;
                var btnPrev = MakeStripTab(sp, _activeTabIndex == TabPreview, true, true);
                btnPrev.Click += (_, _) => { _activeTabIndex = TabPreview; RebuildTabStrip(); SwitchView(); RefreshActiveWeaponTab(true); };
                _tabStrip.Controls.Add(btnPrev);
            }

            for (int i = 0; i < _pinnedTabs.Count; i++)
            {
                int idx = i; var tab = _pinnedTabs[i];
                bool dupWeapon = _pinnedTabs.Count(t => t.Weapon.Id == tab.Weapon.Id) > 1;
                string rawLabel = dupWeapon ? $"{ArCalculator.GetInfusionShort(tab.SelectedInfusion)} {tab.Weapon.Name}" : tab.Weapon.Name;
                string sn = rawLabel.Length > 14 ? rawLabel[..13] + "…" : rawLabel;
                var btn = MakeStripTab($"{sn} ×", _activeTabIndex == idx, false, true);
                btn.MouseUp += (_, e) =>
                {
                    if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && e.X >= btn.Width - 18))
                    {
                        if (_lastFocusedWeaponId == tab.Weapon.Id) _lastFocusedWeaponId = null;
                        _pinnedTabs.RemoveAt(idx);
                        if (_activeTabIndex == idx) _activeTabIndex = TabPlanner; else if (_activeTabIndex > idx) _activeTabIndex--;
                        RebuildTabStrip(); SwitchView(); RefreshPlannerView(true);
                    }
                    else if (e.Button == MouseButtons.Left) { _activeTabIndex = idx; _lastFocusedWeaponId = tab.Weapon.Id; RebuildTabStrip(); SwitchView(); RefreshActiveWeaponTab(true); }
                };
                _tabStrip.Controls.Add(btn);
            }
            _tabStrip.ResumeLayout();
        }

        private static Button MakeStripTab(string text, bool active, bool italic, bool isWeapon)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Height = 24,
                Margin = new Padding(0, 0, 4, 0),
                Padding = new Padding(6, 0, 6, 0),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.0f, FontStyle.Bold | (italic ? FontStyle.Italic : FontStyle.Regular)),
                BackColor = active ? Ds2Theme.AccentBg : Ds2Theme.BgSurface,
                ForeColor = active ? Ds2Theme.Accent : (italic ? Ds2Theme.Info : (isWeapon ? Ds2Theme.TextPrimary : Ds2Theme.TextMuted)),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = active ? Ds2Theme.BorderAccent : Ds2Theme.Border;
            return b;
        }

        private void SwitchView() { _plannerView.Visible = _activeTabIndex == TabPlanner; _weaponView.Visible = _activeTabIndex != TabPlanner; }

        public void RefreshAll(RamSnapshot? snap, bool ramEnabled, BuildInput build, ArResult? selected, int statMode, bool force)
        {
            _lastSnap = snap; _ramEnabled = ramEnabled; _lastBuild = build; _lastSelected = selected; _statMode = statMode;
            _btnUseEquipped.Enabled = ramEnabled && snap?.InGame == true && (snap.EquippedWeapons?.Length ?? 0) > 0;
            _chkHybrid.Enabled = _pinnedTabs.Count >= 2;
            _chkHybrid.Text = _pinnedTabs.Count >= 2 ? $"Hybrid ({_pinnedTabs.Count})" : "Hybrid";
            if (_pinnedTabs.Count < 2) { _chkHybrid.Checked = false; _btnHybridMode.Visible = false; }
            if (_activeTabIndex == TabPlanner) RefreshPlannerView(force); else RefreshActiveWeaponTab(force);
        }

        private void RefreshPlannerView(bool force)
        {
            if (_lastBuild == null) return;
            var cls = ResolveStartingClass(out bool classAuto);

            if (_ramEnabled && _lastSnap?.InGame == true)
            {
                string curChar = _lastSnap.CharName ?? "";
                if (!string.Equals(curChar, _lastPointsChar, StringComparison.OrdinalIgnoreCase))
                {
                    _lastPointsChar = curChar;
                    _userEditedPoints = false;
                    _pointsAutoInitialized = false;
                }

                if (!_userEditedPoints)
                {
                    if (_rebirthMode)
                    {
                        if (!_pointsAutoInitialized)
                        {
                            int pool = Math.Clamp(_lastSnap.Level - cls.StartSl, 1, 150);
                            _stpPoints.SetValueSilent(pool);
                            _pointsAutoInitialized = true;
                        }
                    }
                    else
                    {
                        var ssAuto = ArCalculator.CalculateSoulStatus(_lastSnap.Level, _lastSnap.Souls, 1);
                        int autoPts = Math.Clamp(Math.Max(1, ssAuto.AffordableNow), 1, 150);
                        if (!_pointsAutoInitialized || _stpPoints.CurrentValue != autoPts)
                        {
                            _stpPoints.SetValueSilent(autoPts);
                            _pointsAutoInitialized = true;
                        }
                    }
                }
            }

            int pts = _stpPoints.CurrentValue;
            bool forceMax = _chkMaxLv.Checked;

            var targets = new List<AdvisorTarget>();
            if (_chkHybrid.Checked && _pinnedTabs.Count >= 2)
                foreach (var pt in _pinnedTabs) targets.Add(new AdvisorTarget(pt.Weapon, pt.SelectedInfusion, forceMax ? pt.Weapon.MaxLv : pt.CustomLevel));
            else if (_lastSelected != null)
            {
                var tm = _pinnedTabs.FirstOrDefault(p => p.Weapon.Id == _lastSelected.Weapon.Id) ?? (_previewTab?.Weapon.Id == _lastSelected.Weapon.Id ? _previewTab : null);
                targets.Add(tm != null ? new AdvisorTarget(tm.Weapon, tm.SelectedInfusion, forceMax ? tm.Weapon.MaxLv : tm.CustomLevel) : new AdvisorTarget(_lastSelected.Weapon, _lastSelected.Infusion, forceMax ? _lastSelected.Weapon.MaxLv : _lastSelected.Level));
            }
            else if (_lastFocusedWeaponId.HasValue)
            {
                var tm = _pinnedTabs.FirstOrDefault(p => p.Weapon.Id == _lastFocusedWeaponId.Value) ?? (_previewTab?.Weapon.Id == _lastFocusedWeaponId.Value ? _previewTab : null);
                if (tm != null) targets.Add(new AdvisorTarget(tm.Weapon, tm.SelectedInfusion, forceMax ? tm.Weapon.MaxLv : tm.CustomLevel));
            }

            string targetSig = string.Join("|", targets.Select(t => $"{t.Weapon.Id}:{(int)t.Infusion}:{t.Level}"));
            string sig = $"{_ramEnabled}|{_statMode}|{_lastSnap?.InGame}|{_lastSnap?.Level}|{_lastSnap?.Souls}|{_lastBuild.Str},{_lastBuild.Dex},{_lastBuild.IntStat},{_lastBuild.Fth},{_lastBuild.Vit}|" +
                         $"{_lastBuild.RobLevel},{_lastBuild.FlynnsRing},{_lastBuild.DragonRingTier},{_lastBuild.RoyalSoldierTier}|" +
                         $"{pts}|{_rebirthMode}|{cls.Name}|{classAuto}|{_chkHybrid.Checked}|{_balancedHybrid}|{_chkPlannerRings.Checked}|{forceMax}|{targetSig}";

            if (!force && sig == _lastPlannerSig) return;
            _lastPlannerSig = sig;

            if (targets.Count == 0)
            {
                _lblSheetTitle.Text = _rebirthMode ? $"REBIRTH STAT SHEET  ({cls.Name})" : "PROJECTED LEVEL UP";
                RenderWeaponCards(null); _lblBestAlloc.ForeColor = Ds2Theme.TextMuted; _lblBestAlloc.Text = "Click any weapon on the left\n— or click Use Equipped above.";
                _roadmapBox.Visible = false;
                _rowStr.UpdateValues(_lastBuild.Str, _lastBuild.Str, 0); _rowDex.UpdateValues(_lastBuild.Dex, _lastBuild.Dex, 0);
                _rowInt.UpdateValues(_lastBuild.IntStat, _lastBuild.IntStat, 0); _rowFth.UpdateValues(_lastBuild.Fth, _lastBuild.Fth, 0);
                _lblDarkPairBox.Visible = false; _lblReqBox.Text = "";
                return;
            }

            BuildInput evalBuild;
            if (!_rebirthMode && _statMode == 1)
            {
                evalBuild = new BuildInput(40, 40, 40, 40, 14, 40, _lastBuild.TwoHanded, false,
                    0, false, 0, 0, false, false, false, false, 0, 0, 0, 0, 0);
            }
            else if (!_rebirthMode && _statMode == 2)
            {
                int reqS = Math.Max(6, targets.Max(t => t.Weapon.Req[0]));
                int reqD = Math.Max(6, targets.Max(t => t.Weapon.Req[1]));
                int reqI = Math.Max(6, targets.Max(t => t.Weapon.Req[2]));
                int reqF = Math.Max(6, targets.Max(t => t.Weapon.Req[3]));
                evalBuild = new BuildInput(reqS, reqD, reqI, reqF, 6, 6, _lastBuild.TwoHanded, false,
                    0, false, 0, 0, false, false, false, false, 0, 0, 0, 0, 0);
            }
            else
            {
                evalBuild = _lastBuild with { IncludeRings = _chkPlannerRings.Checked };
            }

            if (_rebirthMode)
            {
                _lblClassAuto.Text = classAuto ? $"Class: {cls.Name} (Auto)" : $"Class: {cls.Name}";
                _lblSheetTitle.Text = $"REBIRTH STAT SHEET  ({cls.Name})";
                _lblSouls.ForeColor = Ds2Theme.Gold;
                _lblSouls.Text = _lastSnap?.InGame == true ? $"Available Rebirth Pool: {Math.Max(0, _lastSnap.Level - cls.StartSl)} pts (SL {_lastSnap.Level})" : $"Rebirth Base: {cls.Str}/{cls.Dex}/{cls.IntStat}/{cls.Fth} (SL {cls.StartSl})";
                _lblCanAfford.Text = $"Budget: {pts} pts"; _lblNeedMore.Text = "";
            }
            else if (_statMode == 2)
            {
                _lblSheetTitle.Text = "PROJECTED LEVEL UP  (MIN REQ)";
                _lblSouls.ForeColor = Ds2Theme.Info;
                _lblSouls.Text = $"Min Req Base: {evalBuild.Str}/{evalBuild.Dex}/{evalBuild.IntStat}/{evalBuild.Fth}";
                _lblCanAfford.Text = $"Budget: +{pts} Lvls";
                _lblNeedMore.ForeColor = Ds2Theme.TextMuted;
                _lblNeedMore.Text = "Rings OFF";
            }
            else if (_statMode == 1)
            {
                _lblSheetTitle.Text = "PROJECTED LEVEL UP  (EQUAL 40)";
                _lblSouls.ForeColor = Ds2Theme.Info;
                _lblSouls.Text = "Equal 40 Base: 40/40/40/40";
                _lblCanAfford.Text = $"Budget: +{pts} Lvls";
                _lblNeedMore.ForeColor = Ds2Theme.TextMuted;
                _lblNeedMore.Text = "Rings OFF";
            }
            else
            {
                _lblSheetTitle.Text = "PROJECTED LEVEL UP";
                if (_ramEnabled && _lastSnap?.InGame == true)
                {
                    var ss = ArCalculator.CalculateSoulStatus(_lastSnap.Level, _lastSnap.Souls, pts);
                    _lblSouls.ForeColor = Ds2Theme.Success; _lblSouls.Text = $"SL {_lastSnap.Level}  |  Souls: {_lastSnap.Souls:N0}";
                    _lblCanAfford.Text = ss.AffordableNow > 0 ? $"Now: +{ss.AffordableNow} Lvls" : $"Next: {ss.NextLevelCost - _lastSnap.Souls:N0} more";
                    _lblNeedMore.ForeColor = ss.MissingForPlanned == 0 ? Ds2Theme.Success : Ds2Theme.Gold;
                    _lblNeedMore.Text = ss.MissingForPlanned == 0 ? $"+{pts} READY" : $"Need {ss.MissingForPlanned:N0}";
                }
                else
                {
                    _lblSouls.ForeColor = Ds2Theme.TextMuted;
                    _lblSouls.Text = _ramEnabled ? "Waiting for game..." : "Save File Mode (Live Sync OFF)";
                    _lblCanAfford.Text = "Edit stats in Sandbox";
                    _lblNeedMore.Text = "";
                }
            }
            var adv = ArCalculator.OptimizeTargets(targets, evalBuild, pts, _rebirthMode, cls, softcapStop: false, _balancedHybrid);
            if (adv == null) return;

            if (_rebirthMode)
            {
                _lblNeedMore.ForeColor = adv.RebirthBudgetShort ? Ds2Theme.Danger : Ds2Theme.GoldSoft;
                _lblNeedMore.Text = $"Reqs: {adv.RebirthReqCost}  ·  Scale: {adv.EffectiveBudget}";
            }

            RenderWeaponCards(adv.TargetSummaries);

            int startS = _rebirthMode ? cls.Str : adv.StartStr, startD = _rebirthMode ? cls.Dex : adv.StartDex;
            int startI = _rebirthMode ? cls.IntStat : adv.StartInt, startF = _rebirthMode ? cls.Fth : adv.StartFth;
            _rowStr.UpdateValues(startS, adv.EndStr, adv.NextStr1); _rowDex.UpdateValues(startD, adv.EndDex, adv.NextDex1);
            _rowInt.UpdateValues(startI, adv.EndInt, adv.NextInt1); _rowFth.UpdateValues(startF, adv.EndFth, adv.NextFth1);

            if (adv.ShowDarkPairHint) { _lblDarkPairBox.Visible = true; _lblDarkPairBox.Text = $"DARK PAIR (+1 INT & +1 FTH)\nNext +2 Lvls → +{adv.NextDarkPair2:0.1} AR ({adv.NextDarkPair2 / 2.0:0.1}/lvl)"; }
            else _lblDarkPairBox.Visible = false;

            if (adv.RebirthBudgetShort)
            {
                _lblBestAlloc.ForeColor = Ds2Theme.Danger;
                _lblBestAlloc.Text = $"Reqs need {adv.RebirthReqCost} pts from {cls.Name}.\nRaise PTS by at least +{adv.RebirthReqCost - pts}.";
            }
            else
            {
                int delta = adv.ProjectedAr - adv.BaseAr;
                string allocStr = FormatAllocList(adv.AddStr, adv.AddDex, adv.AddInt, adv.AddFth, adv.FireFlexible);
                if (!string.IsNullOrEmpty(allocStr))
                {
                    string hdr = _rebirthMode ? $"Scaling (+{adv.EffectiveBudget} pts after Reqs):" : $"Best +{pts} Level{(pts > 1 ? "s" : "")}:";
                    _lblBestAlloc.ForeColor = Ds2Theme.Gold;
                    _lblBestAlloc.Text = $"{hdr}\n{allocStr}\nTotal AR: {adv.BaseAr} → {adv.ProjectedAr} (+{delta})";
                }
                else
                {
                    _lblBestAlloc.ForeColor = Ds2Theme.TextMuted;
                    _lblBestAlloc.Text = adv.ShowDarkPairHint && adv.EffectiveBudget == 1
                        ? $"Dark Pair (+1): Put +1 in INT or FTH;\nnext point in the other adds +{adv.NextDarkPair2:0.0} AR."
                        : "No additional damage stat gain.";
                }
            }

            UpdateLookaheadRoadmap(targets, evalBuild, cls, pts, adv);

            if (_rebirthMode)
            {
                var rp = new List<string>();
                int dS = Math.Max(0, targets.Max(t => t.Weapon.Req[0]) - cls.Str), dD = Math.Max(0, targets.Max(t => t.Weapon.Req[1]) - cls.Dex);
                int dI = Math.Max(0, targets.Max(t => t.Weapon.Req[2]) - cls.IntStat), dF = Math.Max(0, targets.Max(t => t.Weapon.Req[3]) - cls.Fth);
                if (dS > 0) rp.Add($"+{dS} STR"); if (dD > 0) rp.Add($"+{dD} DEX"); if (dI > 0) rp.Add($"+{dI} INT"); if (dF > 0) rp.Add($"+{dF} FTH");
                _lblReqBox.ForeColor = adv.RebirthBudgetShort ? Ds2Theme.Danger : Ds2Theme.GoldSoft;
                _lblReqBox.Text = rp.Count > 0 ? $"Reqs from {cls.Name} ({adv.RebirthReqCost} pts):\n{string.Join(", ", rp)}" : $"All weapon reqs already met by {cls.Name} (0 pts).";
            }
            else
            {
                var reqs = new List<string>();
                int maxReqS = targets.Max(t => t.Weapon.Req[0]);
                int maxReqD = targets.Max(t => t.Weapon.Req[1]);
                int maxReqI = targets.Max(t => t.Weapon.Req[2]);
                int maxReqF = targets.Max(t => t.Weapon.Req[3]);
                int effStr = evalBuild.TwoHanded ? evalBuild.Str * 2 : evalBuild.Str;
                if (effStr < maxReqS) reqs.Add($"+{(evalBuild.TwoHanded ? (int)Math.Ceiling(maxReqS / 2.0) - evalBuild.Str : maxReqS - evalBuild.Str)} STR");
                if (evalBuild.Dex < maxReqD) reqs.Add($"+{maxReqD - evalBuild.Dex} DEX");
                if (evalBuild.IntStat < maxReqI) reqs.Add($"+{maxReqI - evalBuild.IntStat} INT");
                if (evalBuild.Fth < maxReqF) reqs.Add($"+{maxReqF - evalBuild.Fth} FTH");
                if (reqs.Count > 0)
                {
                    _lblReqBox.ForeColor = Ds2Theme.Danger;
                    _lblReqBox.Text = $"Missing Requirements:\n{string.Join(", ", reqs)}";
                }
                else
                {
                    _lblReqBox.ForeColor = Ds2Theme.Success;
                    _lblReqBox.Text = "✓ All weapon requirements met.";
                }
            }
        }

        private void UpdateLookaheadRoadmap(List<AdvisorTarget> targets, BuildInput evalBuild, StartingClassDef cls, int pts, LevelAdvice adv)
        {
            if (_rebirthMode || pts >= 10 || targets.Count == 0) { _roadmapBox.Visible = false; return; }

            int horizon = Math.Max(pts + 6, 10);
            var fut = ArCalculator.OptimizeTargets(targets, evalBuild, horizon, false, cls, softcapStop: false, _balancedHybrid);
            if (fut == null || fut.ProjectedAr <= fut.BaseAr) { _roadmapBox.Visible = false; return; }

            int futDelta = fut.ProjectedAr - fut.BaseAr;
            string futAlloc = FormatAllocList(fut.AddStr, fut.AddDex, fut.AddInt, fut.AddFth, fut.FireFlexible);

            var wastedStats = new List<string>();
            if (adv.AddStr > 0 && fut.AddStr < adv.AddStr) wastedStats.Add("STR");
            if (adv.AddDex > 0 && fut.AddDex < adv.AddDex) wastedStats.Add("DEX");
            if (!fut.FireFlexible)
            {
                if (adv.AddInt > 0 && fut.AddInt < adv.AddInt) wastedStats.Add("INT");
                if (adv.AddFth > 0 && fut.AddFth < adv.AddFth) wastedStats.Add("FTH");
            }
            else if ((adv.AddInt + adv.AddFth) > 0 && (fut.AddInt + fut.AddFth) < (adv.AddInt + adv.AddFth)) wastedStats.Add("INT/FTH");

            if (wastedStats.Count > 0)
            {
                _roadmapStripeCol = Color.Orange;
                _lblRoadmap.ForeColor = Color.FromArgb(255, 190, 105);
                _lblRoadmap.Text = $"⚠ +{horizon} Lookahead ({futAlloc} → +{futDelta} AR):\nLong-term path overtakes {string.Join("/", wastedStats)} — save points for it if leveling further.";
                _roadmapBox.Visible = true; _roadmapBox.Invalidate(); return;
            }

            var finishParts = new List<string>(); var pivotParts = new List<string>();
            void ClassifyStat(string name, int sAdd, int fAdd) { if (fAdd <= 0) return; if (sAdd > 0) finishParts.Add($"+{fAdd} {name}"); else pivotParts.Add($"+{fAdd} {name}"); }

            ClassifyStat("STR", adv.AddStr, fut.AddStr); ClassifyStat("DEX", adv.AddDex, fut.AddDex);
            if (fut.FireFlexible) ClassifyStat("INT/FTH", adv.AddInt + adv.AddFth, fut.AddInt + fut.AddFth);
            else { ClassifyStat("INT", adv.AddInt, fut.AddInt); ClassifyStat("FTH", adv.AddFth, fut.AddFth); }

            if (finishParts.Count > 0 && pivotParts.Count > 0)
            {
                _roadmapStripeCol = Ds2Theme.Info; _lblRoadmap.ForeColor = Ds2Theme.Info;
                _lblRoadmap.Text = $"→ +{horizon} Roadmap (+{futDelta} AR):\nFinish {string.Join(", ", finishParts)} first, then pivot to {string.Join(", ", pivotParts)}.";
            }
            else
            {
                _roadmapStripeCol = Ds2Theme.Success; _lblRoadmap.ForeColor = Ds2Theme.Success;
                _lblRoadmap.Text = $"✓ +{horizon} Roadmap (+{futDelta} AR total):\nSteady path — keep pushing {futAlloc}.";
            }
            _roadmapBox.Visible = true; _roadmapBox.Invalidate();
        }

        private static string FormatAllocList(int aS, int aD, int aI, int aF, bool fireFlex)
        {
            var p = new List<string>();
            if (aS > 0) p.Add($"+{aS} STR"); if (aD > 0) p.Add($"+{aD} DEX");
            if (fireFlex && (aI + aF) > 0) p.Add($"+{aI + aF} INT/FTH (Fire)");
            else { if (aI > 0) p.Add($"+{aI} INT"); if (aF > 0) p.Add($"+{aF} FTH"); }
            return string.Join(", ", p);
        }

        private void RenderWeaponCards(List<TargetArSummary>? summaries)
        {
            _weaponCardsPanel.SuspendLayout(); _weaponCardsPanel.Controls.Clear();
            if (summaries == null || summaries.Count == 0)
            {
                _weaponCardsPanel.Controls.Add(new Label { Text = "  No weapon selected.", ForeColor = Ds2Theme.TextDim, Font = new Font("Segoe UI", 8.4f, FontStyle.Italic), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
                _weaponCardsPanel.ResumeLayout(); return;
            }
            int y = 4, cardW = Math.Max(200, _weaponCardsPanel.ClientSize.Width - 10);
            foreach (var s in summaries)
            {
                Color accent = ArListView.GetInfusionAccentColor(s.Infusion), bg = ArListView.GetInfusionBgColor(s.Infusion);
                int diff = s.ProjectedAr - s.StartAr;
                var card = new Panel { Location = new Point(4, y), Size = new Size(cardW, 30), BackColor = bg };
                var strip = new Panel { Dock = DockStyle.Left, Width = 3, BackColor = accent };
                var lblAr = new Label { Text = diff > 0 ? $"{s.StartAr}→{s.ProjectedAr} (+{diff})" : $"{s.StartAr} AR", ForeColor = diff > 0 ? Ds2Theme.Gold : Ds2Theme.TextMuted, Font = new Font("Consolas", 8.2f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, Dock = DockStyle.Right, Width = 114, Padding = new Padding(0, 0, 6, 0) };
                var lblTitle = new Label { Text = $"{s.Weapon.Name} +{s.Level} [{ArCalculator.GetInfusionShort(s.Infusion)}]", ForeColor = Ds2Theme.TextPrimary, Font = new Font("Segoe UI", 8.2f, FontStyle.Bold), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Padding = new Padding(6, 0, 0, 0) };
                card.Controls.Add(lblTitle); card.Controls.Add(lblAr); card.Controls.Add(strip);
                _weaponCardsPanel.Controls.Add(card); y += 34;
            }
            _weaponCardsPanel.ResumeLayout();
        }

        private void RefreshActiveWeaponTab(bool force)
        {
            var tab = GetCurrentWeaponTab(); if (_lastBuild == null || tab == null) return;
            var w = tab.Weapon; int shownLv = _wepForceMax ? w.MaxLv : tab.CustomLevel;
            string sig = $"{w.Id}|{(int)tab.SelectedInfusion}|{shownLv}|{_wepForceMax}|{_statMode}|{_lastBuild.Str},{_lastBuild.Dex},{_lastBuild.IntStat},{_lastBuild.Fth},{_lastBuild.Vit}|{_lastBuild.IncludeRings},{_lastBuild.RobLevel},{_lastBuild.FlynnsRing}";
            if (!force && sig == _lastWeaponSig) return;
            _lastWeaponSig = sig;

            _loadingWepLevel = true;
            try
            {
                _cmbWepLevel.Items.Clear();
                if (w.MaxLv <= 0) { _cmbWepLevel.Items.Add("+0"); _cmbWepLevel.SelectedIndex = 0; _cmbWepLevel.Enabled = false; }
                else { for (int lv = w.MaxLv; lv >= 0; lv--) _cmbWepLevel.Items.Add($"+{lv}"); _cmbWepLevel.SelectedIndex = w.MaxLv - Math.Clamp(shownLv, 0, w.MaxLv); _cmbWepLevel.Enabled = true; }
            }
            finally { _loadingWepLevel = false; }

            UpdateWepMaxToggleText(tab);
            _lblWepHeader.Text = $"{(_activeTabIndex == TabPreview ? "[Preview] " : "")}{w.Name} +{shownLv}";
            var (loc, owned) = _locationLookup(w.Name);
            _lblWepLocation.ForeColor = owned ? Ds2Theme.Success : (!string.IsNullOrEmpty(loc) ? Ds2Theme.Info : Ds2Theme.TextDim);
            _lblWepLocation.Text = !string.IsNullOrEmpty(loc) ? (owned ? "✓ Owned · " : "Where: ") + loc : (owned ? "✓ Owned" : "Boss Soul / Enemy Drop / Shop");
            _lblWepMeta.Text = $"{w.Type}  |  Ctr: {w.Counter}  |  Poise: {w.Poise}  |  Wt: {w.Weight:0.#}  |  Req: {w.Req[0]}/{w.Req[1]}/{w.Req[2]}/{w.Req[3]}";

            BuildInput tabBuild = _statMode == 1
                ? new BuildInput(40, 40, 40, 40, 14, 40, _lastBuild.TwoHanded, false, 0, false, 0, 0, false, false, false, false, 0, 0, 0, 0, 0)
                : (_statMode == 2 ? ArCalculator.CreateMinReqBuild(w) : _lastBuild);
            var all = ArCalculator.CalculateAllInfusions(w, useMaxLevel: false, exactLevel: shownLv, tabBuild);
            _lvWepInfusions.BeginUpdate(); _lvWepInfusions.Items.Clear();
            foreach (var r in all)
            {
                var row = new ListViewItem((r.Infusion == tab.SelectedInfusion ? "★ " : "") + ArCalculator.GetInfusionName(r.Infusion)) { Tag = r };
                row.SubItems.Add(r.DisplayAr.ToString()); row.SubItems.Add(r.Phys > 0 ? r.Phys.ToString() : "-");
                row.SubItems.Add(r.ElemBreakdownText); row.SubItems.Add(r.ScalingText);
                string st = (r.Poison > 0 ? $"P:{r.Poison}" : "") + (r.Bleed > 0 ? $" B:{r.Bleed}" : "");
                row.SubItems.Add(string.IsNullOrWhiteSpace(st) ? "-" : st.Trim());
                if (r.Infusion == tab.SelectedInfusion) row.Selected = true;
                _lvWepInfusions.Items.Add(row);
            }
            _lvWepInfusions.EndUpdate();
        }
    }

    internal sealed class StatSheetRow : Panel
    {
        private readonly Color _accent;
        private readonly Label _lblStat, _lblFlow, _lblDelta, _lblNext;
        private bool _changed;

        public StatSheetRow(string statName, Color accent)
        {
            _accent = accent; this.BackColor = Ds2Theme.BgSurface;
            _lblStat = new Label { Text = statName, ForeColor = accent, Font = new Font("Segoe UI", 8.8f, FontStyle.Bold), Location = new Point(10, 0), Size = new Size(42, 42), TextAlign = ContentAlignment.MiddleLeft };
            _lblFlow = new Label { Text = "10 → 10", ForeColor = Ds2Theme.TextPrimary, Font = new Font("Consolas", 9.6f, FontStyle.Bold), Location = new Point(52, 0), Size = new Size(92, 42), TextAlign = ContentAlignment.MiddleLeft };
            _lblDelta = new Label { Text = "", ForeColor = Ds2Theme.Success, Font = new Font("Consolas", 8.8f, FontStyle.Bold), Location = new Point(144, 0), Size = new Size(52, 42), TextAlign = ContentAlignment.MiddleCenter };
            _lblNext = new Label { Text = "+0.0 AR", ForeColor = Ds2Theme.TextMuted, Font = new Font("Consolas", 8.5f), Location = new Point(198, 0), Size = new Size(86, 42), TextAlign = ContentAlignment.MiddleRight };
            this.Controls.AddRange(new Control[] { _lblStat, _lblFlow, _lblDelta, _lblNext });
            this.Paint += (_, e) =>
            {
                using var p = new Pen(_changed ? _accent : Ds2Theme.Border, 1); e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1);
                if (_changed) { using var sb = new SolidBrush(_accent); e.Graphics.FillRectangle(sb, 0, 0, 3, this.Height); }
            };
        }

        public void RefreshTheme() { this.BackColor = _changed ? Ds2Theme.BgSurfaceAlt : Ds2Theme.BgSurface; this.Invalidate(true); }

        public void UpdateValues(int curVal, int endVal, double next1)
        {
            int diff = endVal - curVal; _changed = diff > 0;
            this.BackColor = _changed ? Ds2Theme.BgSurfaceAlt : Ds2Theme.BgSurface;
            _lblFlow.Text = diff > 0 ? $"{curVal,2} → {endVal,2}" : $"{curVal,2}";
            _lblFlow.ForeColor = _changed ? Ds2Theme.Gold : Ds2Theme.TextMuted;
            _lblDelta.Text = diff > 0 ? $"+{diff}" : "—"; _lblDelta.ForeColor = diff > 0 ? Ds2Theme.Success : Ds2Theme.TextDim;
            _lblNext.Text = $"+{next1:0.1} AR"; _lblNext.ForeColor = next1 >= 0.8 ? Ds2Theme.Success : (next1 >= 0.2 ? Ds2Theme.TextPrimary : Ds2Theme.TextDim);
            this.Invalidate();
        }
    }

    internal sealed class ArListView : DoubleBufferedListView
    {
        private readonly Font _rowFont, _boldFont, _hdrFont;
        private readonly bool _colorByInfusion;

        public ArListView(int rowHeight = 27, float fontSize = 9.7f, bool colorByInfusion = false)
        {
            _colorByInfusion = colorByInfusion;
            _rowFont = new Font("Segoe UI", fontSize, FontStyle.Regular); _boldFont = new Font("Segoe UI", fontSize, FontStyle.Bold); _hdrFont = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            this.DoubleBuffered = true; this.OwnerDraw = true; this.View = View.Details;
            this.FullRowSelect = true; this.MultiSelect = false; this.HideSelection = false; this.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            this.BackColor = Ds2Theme.BgCanvas; this.ForeColor = Ds2Theme.TextPrimary; this.BorderStyle = BorderStyle.None;
            this.SmallImageList = new ImageList { ImageSize = new Size(1, rowHeight) };
            this.DrawColumnHeader += OnDrawHeader; this.DrawItem += (_, _) => { }; this.DrawSubItem += OnDrawSubItem;
        }

        public void RefreshTheme() { this.BackColor = Ds2Theme.BgCanvas; this.Invalidate(true); }

        private void OnDrawHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            using var bg = new SolidBrush(Ds2Theme.BgSurface); e.Graphics.FillRectangle(bg, e.Bounds);
            using var sep = new Pen(Ds2Theme.Border);
            e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", _hdrFont, new Rectangle(e.Bounds.X + 7, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height),
                Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            if (e.Item == null) return;
            var res = e.Item.Tag as ArResult; string text = e.SubItem?.Text ?? "";
            Color bg = _colorByInfusion ? (e.Item.Selected ? Ds2Theme.BgSurfaceAlt : (res != null ? GetInfusionBgColor(res.Infusion) : Ds2Theme.BgCanvas)) : GetElementRowBg(res, e.Item.Selected);
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
            using (var sep = new Pen(Ds2Theme.Border)) e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            if (!_colorByInfusion && e.ColumnIndex == 0 && res != null && (res.Poison > 0 || res.Bleed > 0))
            {
                if (res.Poison > 0 && res.Bleed > 0)
                {
                    int half = e.Bounds.Height / 2;
                    using var bP = new SolidBrush(Color.FromArgb(72, 185, 92)); using var bB = new SolidBrush(Color.FromArgb(204, 64, 74));
                    e.Graphics.FillRectangle(bP, e.Bounds.Left, e.Bounds.Top + 1, 3, half - 1); e.Graphics.FillRectangle(bB, e.Bounds.Left, e.Bounds.Top + half, 3, e.Bounds.Height - half - 1);
                }
                else { using var sb = new SolidBrush(res.Poison > 0 ? Color.FromArgb(72, 185, 92) : Color.FromArgb(204, 64, 74)); e.Graphics.FillRectangle(sb, e.Bounds.Left, e.Bounds.Top + 1, 3, e.Bounds.Height - 2); }
            }

            string colHdr = this.Columns[e.ColumnIndex].Text; int padLeft = e.ColumnIndex == 0 ? 9 : 7;
            Rectangle tr = new(e.Bounds.X + padLeft, e.Bounds.Y, Math.Max(0, e.Bounds.Width - padLeft - 5), e.Bounds.Height);

            if (colHdr.StartsWith("Scaling") && !string.IsNullOrWhiteSpace(text) && text != "None" && text != "Lowest Stat")
            {
                int x = tr.X; const TextFormatFlags fl = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                foreach (string tok in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (x >= tr.Right - 4) break;
                    Size sz = TextRenderer.MeasureText(e.Graphics, tok, _boldFont, new Size(tr.Right - x, tr.Height), fl);
                    TextRenderer.DrawText(e.Graphics, tok, _boldFont, new Rectangle(x, tr.Y, Math.Max(0, tr.Right - x), tr.Height), Ds2Theme.GetScalingTokenColor(tok), fl);
                    x += sz.Width + 6;
                }
                return;
            }

            Color fg = Ds2Theme.TextPrimary; Font font = _rowFont;
            if (res != null)
            {
                if (e.ColumnIndex == 0) { if (_colorByInfusion) { fg = GetInfusionAccentColor(res.Infusion); font = _boldFont; } else fg = res.MeetsRequirements ? Ds2Theme.TextPrimary : Color.IndianRed; }
                else if (colHdr == "AR") { fg = res.MeetsRequirements ? Ds2Theme.Gold : Ds2Theme.Danger; font = _boldFont; }
                else if (colHdr == "Dmg" || colHdr == "Elem") fg = (res.Weapon.Name.Contains("Drakeblood", StringComparison.OrdinalIgnoreCase) && res.PrimaryElem == PrimaryElement.Physical) ? Color.LightSkyBlue : GetElementAccent(res.PrimaryElem);
                else if (colHdr == "Type" || colHdr == "Req" || colHdr == "Ctr/Wt") fg = Ds2Theme.TextMuted;
                else if (text == "-" || text == "None") fg = Ds2Theme.TextDim;
            }
            TextRenderer.DrawText(e.Graphics, text, font, tr, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private static Color GetElementRowBg(ArResult? res, bool selected) =>
            selected ? Ds2Theme.BgSurfaceAlt : (res == null ? Ds2Theme.BgCanvas : res.PrimaryElem switch
            {
                PrimaryElement.Lightning => Color.FromArgb(30, 27, 18),
                PrimaryElement.Dark => Color.FromArgb(26, 20, 34),
                PrimaryElement.Magic => Color.FromArgb(18, 26, 37),
                PrimaryElement.Fire => Color.FromArgb(34, 21, 18),
                _ => Ds2Theme.BgCanvas
            });

        internal static Color GetInfusionBgColor(InfusionType inf) => inf switch
        {
            InfusionType.Magic => Color.FromArgb(18, 26, 38),
            InfusionType.Lightning => Color.FromArgb(31, 28, 18),
            InfusionType.Fire => Color.FromArgb(35, 21, 18),
            InfusionType.Dark => Color.FromArgb(28, 20, 36),
            InfusionType.Poison => Color.FromArgb(18, 31, 22),
            InfusionType.Bleed => Color.FromArgb(34, 18, 22),
            InfusionType.Raw => Color.FromArgb(24, 26, 32),
            InfusionType.Enchanted => Color.FromArgb(18, 30, 34),
            InfusionType.Mundane => Color.FromArgb(25, 23, 30),
            _ => Ds2Theme.BgSurface
        };

        internal static Color GetInfusionAccentColor(InfusionType inf) => inf switch
        {
            InfusionType.Magic => Color.DeepSkyBlue,
            InfusionType.Lightning => Color.Gold,
            InfusionType.Fire => Color.Coral,
            InfusionType.Dark => Color.MediumPurple,
            InfusionType.Poison => Color.LightGreen,
            InfusionType.Bleed => Color.IndianRed,
            InfusionType.Raw => Color.Gainsboro,
            InfusionType.Enchanted => Color.MediumTurquoise,
            InfusionType.Mundane => Color.Plum,
            _ => Ds2Theme.TextPrimary
        };

        private static Color GetElementAccent(PrimaryElement elem) => elem switch
        {
            PrimaryElement.Lightning => Color.Gold,
            PrimaryElement.Dark => Color.MediumPurple,
            PrimaryElement.Magic => Color.DeepSkyBlue,
            PrimaryElement.Fire => Color.Coral,
            _ => Ds2Theme.TextMuted
        };

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _rowFont.Dispose(); _boldFont.Dispose(); _hdrFont.Dispose(); this.SmallImageList?.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class SpellListView : DoubleBufferedListView
    {
        private readonly Font _rowFont, _boldFont, _hdrFont;

        public SpellListView(int rowHeight = 27, float fontSize = 9.7f)
        {
            _rowFont = new Font("Segoe UI", fontSize, FontStyle.Regular); _boldFont = new Font("Segoe UI", fontSize, FontStyle.Bold); _hdrFont = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            this.DoubleBuffered = true; this.OwnerDraw = true; this.View = View.Details;
            this.FullRowSelect = true; this.MultiSelect = false; this.HideSelection = false; this.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            this.BackColor = Ds2Theme.BgCanvas; this.ForeColor = Ds2Theme.TextPrimary; this.BorderStyle = BorderStyle.None;
            this.SmallImageList = new ImageList { ImageSize = new Size(1, rowHeight) };
            this.DrawColumnHeader += OnDrawHeader; this.DrawItem += (_, _) => { }; this.DrawSubItem += OnDrawSubItem;
        }

        public void RefreshTheme() { this.BackColor = Ds2Theme.BgCanvas; this.Invalidate(true); }

        private void OnDrawHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            using var bg = new SolidBrush(Ds2Theme.BgSurface); e.Graphics.FillRectangle(bg, e.Bounds);
            using var sep = new Pen(Ds2Theme.Border);
            e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", _hdrFont, new Rectangle(e.Bounds.X + 7, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height),
                Ds2Theme.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            if (e.Item == null) return;
            var res = e.Item.Tag as SpellCalcResult;
            Color bg = e.Item.Selected ? Ds2Theme.BgSurfaceAlt : (res != null ? res.Spell.School switch
            {
                SpellSchool.Sorcery => Color.FromArgb(18, 26, 37),
                SpellSchool.Miracle => Color.FromArgb(30, 27, 18),
                SpellSchool.Pyromancy => Color.FromArgb(34, 21, 18),
                SpellSchool.HexStaff or SpellSchool.HexChime => Color.FromArgb(26, 20, 34),
                _ => Ds2Theme.BgCanvas
            } : Ds2Theme.BgCanvas);

            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
            using (var sep = new Pen(Ds2Theme.Border)) e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            if (e.ColumnIndex == 0 && res?.IsAttuned == true) { using var sb = new SolidBrush(Ds2Theme.Success); e.Graphics.FillRectangle(sb, e.Bounds.Left, e.Bounds.Top + 1, 3, e.Bounds.Height - 2); }

            Color fg = Ds2Theme.TextPrimary; Font font = _rowFont;
            if (res != null)
            {
                Color accent = res.Spell.School switch { SpellSchool.Sorcery => Color.DeepSkyBlue, SpellSchool.Miracle => Color.Gold, SpellSchool.Pyromancy => Color.Coral, SpellSchool.HexStaff or SpellSchool.HexChime => Color.MediumPurple, _ => Ds2Theme.TextMuted };
                if (e.ColumnIndex == 0) { fg = res.MeetsRequirements ? (res.IsAttuned ? Ds2Theme.Success : Ds2Theme.TextPrimary) : Color.IndianRed; if (res.IsAttuned) font = _boldFont; }
                else if (e.ColumnIndex == 1) { fg = accent; font = _boldFont; }
                else if (e.ColumnIndex == 2) { fg = res.Spell.Kind == SpellKind.Damage ? Ds2Theme.Gold : Ds2Theme.TextMuted; font = _boldFont; }
                else if (e.ColumnIndex == 4) fg = res.MeetsRequirements ? Ds2Theme.TextMuted : Ds2Theme.Danger;
                else fg = Ds2Theme.TextMuted;
            }
            int padLeft = e.ColumnIndex == 0 ? 9 : 7;
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", font, new Rectangle(e.Bounds.X + padLeft, e.Bounds.Y, Math.Max(0, e.Bounds.Width - padLeft - 5), e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _rowFont.Dispose(); _boldFont.Dispose(); _hdrFont.Dispose(); this.SmallImageList?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}