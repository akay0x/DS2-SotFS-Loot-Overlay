using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Data.Sqlite;

namespace DS2LootOverlay
{
    public sealed class CovenantLiveProgress
    {
        public byte ActiveCovenantId { get; init; }
        public byte[] Ranks { get; init; } = new byte[10];
        public ushort[] Progress { get; init; } = new ushort[10];

        public bool SameAs(CovenantLiveProgress? other)
        {
            if (other == null) return false;
            if (ActiveCovenantId != other.ActiveCovenantId) return false;
            for (int i = 1; i <= 9; i++)
            {
                if (Ranks[i] != other.Ranks[i] || Progress[i] != other.Progress[i])
                    return false;
            }
            return true;
        }
    }

    public sealed record EquippedWeaponSlot(
        string HandSlot,
        uint WeaponId,
        int UpgradeLevel,
        InfusionType Infusion);

    public sealed record EquippedRingsInfo(
        int RobLevel,
        bool FlynnsRing,
        int DragonRingTier,
        int RoyalSoldierTier,
        bool MagicClutch,
        bool LightningClutch,
        bool FireClutch,
        bool DarkClutch,
        bool AbyssSeal,
        bool SunSeal,
        string SummaryText);

    public sealed record SpellGearBonuses(
        bool AbyssSeal,
        bool SunSeal,
        bool PenalHandcuffs,
        bool DominoMask,
        bool BlueDagger);

    public sealed record StatBonusInfo(
        int Vgr, int End, int Vit, int Atn, int Str, int Dex, int IntStat, int Fth, int Adp);

    public sealed record RamSnapshot(
        bool Enabled,
        bool Connected,
        bool InGame,
        string StatusText,
        string CharName,
        int Hp,
        int BaseMaxHp,
        int HollowMaxHp,
        int Level,
        int Souls,
        int SoulMemory,
        int Vgr, int End, int Vit, int Atn, int Str, int Dex, int IntStat, int Fth, int Adp,
        uint MapId,
        int ZoneId,
        string GameArea,
        string MapTelemetry,
        int BossCurHp,
        int BossMaxHp,
        string ActiveBossName,
        bool EstusFound,
        int EstusCurrent,
        int EstusMax,
        int EstusShardsInBag,
        int BoneDustInBag,
        int BoneDustBurnedRaw,
        int NewlyCheckedUnique,
        int NewlyCheckedWorld,
        FarmTokenCounts Tokens = default,
        CovenantLiveProgress? Covenants = null,
        EquippedRingsInfo? EquippedRings = null,
        StatBonusInfo? StatBonuses = null,
        EquippedWeaponSlot[]? EquippedWeapons = null,
        uint[]? AttunedSpellIds = null,
        SpellGearBonuses? SpellGear = null,
        int StartingClassId = 0);

    public sealed class RamWatcher : IDisposable
    {
        private const uint PROCESS_VM_READ = 0x0010;
        private const uint PROCESS_QUERY_INFORMATION = 0x0400;

        private const ulong GM_STATIC_OFFSET_103 = 0x16148F0;
        private const ulong GM_STATIC_OFFSET_102 = 0x160B8D0;

        private const int InvStart = 0x00F0;
        private const int InvEnd = 0xF0F0;
        private const int KeyBagStart = 0xF0F4;
        private const int KeyBagEnd = 0x100F4;
        private const int InvStride = 0x10;

        private const uint BareFistId = 3_400_000;
        private const uint EstusFlaskId = 0x0395E478;
        private const uint EstusShardId = 0x039B89C8;
        private const uint LoyceSoulId = 0x03D9B7C0;
        private const uint SunlightMedalId = 0x03B3E040;
        private const uint DragonScaleId = 0x03B40750;
        private const uint RatTailId = 0x03B42E60;
        private const uint AwestoneId = 0x03B45570;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(
            IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, int dwSize, out IntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private static readonly HashSet<string> EmptyStarterSet = new(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<int, HashSet<string>> StarterEquipmentByClassId = new()
        {
            [1] = new(StringComparer.OrdinalIgnoreCase) // Warrior
            {
                "Broken Straight Sword", "Iron Parma",
                "Hard Leather Armor", "Hard Leather Gauntlets", "Hard Leather Boots"
            },
            [2] = new(StringComparer.OrdinalIgnoreCase) // Knight
            {
                "Broadsword",
                "Falconer Armor", "Falconer Gloves", "Falconer Boots"
            },
            [4] = new(StringComparer.OrdinalIgnoreCase) // Bandit
            {
                "Hand Axe", "Short Bow", "Shortbow",
                "Brigand Hood", "Brigand Armor", "Brigand Gauntlets", "Brigand Trousers"
            },
            [6] = new(StringComparer.OrdinalIgnoreCase) // Cleric
            {
                "Mace", "Cleric's Sacred Chime", "Heal",
                "Archdrake Robes", "Archdrake Robe", "Archdrake Boots"
            },
            [7] = new(StringComparer.OrdinalIgnoreCase) // Sorcerer
            {
                "Dagger", "Sorcerer's Staff", "Soul Arrow"
            },
            [8] = new(StringComparer.OrdinalIgnoreCase) // Explorer
            {
                "Dagger",
                "Traveling Merchant Hat", "Traveling Merchant Coat",
                "Traveling Merchant Gloves", "Traveling Merchant Boots"
            },
            [9] = new(StringComparer.OrdinalIgnoreCase) // Swordsman
            {
                "Scimitar", "Shortsword",
                "Wanderer Hood", "Wanderer Coat", "Wanderer Manchettes", "Wanderer Boots"
            },
            [10] = EmptyStarterSet // Deprived
        };

        private static readonly HashSet<string> AlwaysDeltaNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Estus Flask Shard", "Sublime Bone Dust", "Fire Seed", "Brightbug",
            "Lifegem", "Radiant Lifegem", "Old Radiant Lifegem", "Elizabeth Mushroom",
            "Divine Blessing", "Fragrant Branch of Yore", "Soul Vessel", "Pharros' Lockstone",
            "Bonfire Ascetic", "Smelter Wedge", "Soul of a Giant", "Loyce Soul",
            "Human Effigy", "Homeward Bone", "Titanite Shard", "Large Titanite Shard",
            "Titanite Chunk", "Titanite Slab", "Twinkling Titanite", "Petrified Dragon Bone",
            "Torch", "Cracked Red Eye Orb", "Cracked Blue Eye Orb", "Simpleton's Spice",
            "Skeptic's Spice", "Smooth & Silky Stone", "Small Smooth & Silky Stone",
            "Petrified Something", "Dragon Scale"
        };

        private static readonly HashSet<string> MultiBarBossIds = new(StringComparer.OrdinalIgnoreCase)
        {
            "ruin_sentinels", "belfry_gargoyles", "skeleton_lords", "twin_dragonriders",
            "throne_watcher_defender", "gank_squad", "lud_zallen"
        };

        private static readonly Dictionary<int, string[]> ZoneBossIds = new()
        {
            [101000] = new[] { "last_giant", "pursuer" },
            [101400] = new[] { "prowling_magus", "freja" },
            [101500] = new[] { "guardian_dragon" },
            [101600] = new[] { "ruin_sentinels" },
            [101610] = new[] { "lost_sinner" },
            [101620] = new[] { "belfry_gargoyles" },
            [101700] = new[] { "covetous_demon" },
            [101710] = new[] { "mytha" },
            [101800] = new[] { "flexile_sentry" },
            [101900] = new[] { "smelter_demon", "old_iron_king" },
            [102300] = new[] { "skeleton_lords" },
            [102310] = new[] { "executioners_chariot" },
            [102510] = new[] { "the_rotten" },
            [102710] = new[] { "ancient_dragon" },
            [102900] = new[] { "scorpioness_najka" },
            [103000] = new[] { "dragonrider" },
            [103100] = new[] { "dragonrider" },
            [103110] = new[] { "old_dragonslayer" },
            [103200] = new[] { "scorpioness_najka" },
            [103300] = new[] { "royal_rat_authority" },
            [103400] = new[] { "royal_rat_vanguard" },
            [201000] = new[] { "giant_lord" },
            [201100] = new[] { "demon_of_song" },
            [202100] = new[] { "twin_dragonriders", "looking_glass_knight" },
            [202110] = new[] { "throne_watcher_defender", "nashandra", "aldia" },
            [202400] = new[] { "velstadt", "vendrick" },
            [400300] = new[] { "darklurker" },
            [503510] = new[] { "elana" },
            [503520] = new[] { "sinh" },
            [503530] = new[] { "gank_squad" },
            [503600] = new[] { "fume_knight", "blue_smelter", "sir_alonne" },
            [503610] = new[] { "blue_smelter" },
            [503620] = new[] { "sir_alonne" },
            [503700] = new[] { "aava" },
            [503710] = new[] { "burnt_ivory_king" },
            [503720] = new[] { "lud_zallen", "burnt_ivory_king" }
        };

        private static readonly Dictionary<int, string[]> ExactZoneKeywords = new()
        {
            [100200] = new[] { "Things Betwixt" },
            [100400] = new[] { "Majula" },
            [101000] = new[] { "Forest of Fallen Giants" },
            [101400] = new[] { "Brightstone Cove Tseldora" },
            [101500] = new[] { "Aldia's Keep" },
            [101600] = new[] { "The Lost Bastille", "Lost Bastille" },
            [101610] = new[] { "Sinner's Rise" },
            [101620] = new[] { "Belfry Luna" },
            [101700] = new[] { "Harvest Valley" },
            [101710] = new[] { "Earthen Peak" },
            [101800] = new[] { "No-Man's Wharf", "No-man's Wharf" },
            [101900] = new[] { "Iron Keep" },
            [101910] = new[] { "Belfry Sol", "Iron Keep" },
            [102300] = new[] { "Huntsman's Copse" },
            [102310] = new[] { "Huntsman's Copse" },
            [102500] = new[] { "The Gutter", "Gutter" },
            [102510] = new[] { "Black Gulch" },
            [102700] = new[] { "Dragon Aerie" },
            [102710] = new[] { "Dragon Shrine" },
            [102900] = new[] { "Shaded Woods" },
            [103000] = new[] { "Heide's Tower of Flame" },
            [103100] = new[] { "Heide's Tower of Flame" },
            [103110] = new[] { "Cathedral of Blue" },
            [103200] = new[] { "Shaded Woods" },
            [103300] = new[] { "Doors of Pharros" },
            [103400] = new[] { "Grave of Saints" },
            [201000] = new[] { "Giant Memories", "Memory of" },
            [201100] = new[] { "Shrine of Amana" },
            [202100] = new[] { "Drangleic Castle" },
            [202110] = new[] { "Throne of Want", "Drangleic Castle" },
            [202400] = new[] { "Undead Crypt" },
            [202600] = new[] { "Dragon Memories", "Brightstone Cove Tseldora" },
            [400300] = new[] { "Dark Chasm of Old" },
            [503500] = new[] { "Shulva" },
            [503510] = new[] { "Dragon's Sanctum", "Shulva" },
            [503520] = new[] { "Dragon's Rest", "Shulva" },
            [503530] = new[] { "Cave of the Dead", "Shulva" },
            [503600] = new[] { "Brume Tower" },
            [503610] = new[] { "Iron Passage", "Brume Tower" },
            [503620] = new[] { "Memory of the Old Iron King", "Brume Tower" },
            [503700] = new[] { "Frozen Eleum Loyce" },
            [503710] = new[] { "Grand Cathedral", "Frozen Eleum Loyce" },
            [503720] = new[] { "Frigid Outskirts", "The Old Chaos", "Frozen Eleum Loyce" },
            [503800] = new[] { "Memory of the King", "Undead Crypt" }
        };

        private static readonly Dictionary<uint, string> PrimaryMapKeywords = new()
        {
            [0x0A020000] = "Things Betwixt",
            [0x0A040000] = "Majula",
            [0x0A0A0000] = "Forest of Fallen Giants",
            [0x0A0E0000] = "Brightstone Cove Tseldora",
            [0x0A0F0000] = "Aldia's Keep",
            [0x0A100000] = "The Lost Bastille",
            [0x0A110000] = "Harvest Valley",
            [0x0A120000] = "No-Man's Wharf",
            [0x0A130000] = "Iron Keep",
            [0x0A170000] = "Huntsman's Copse",
            [0x0A190000] = "The Gutter",
            [0x0A1B0000] = "Dragon Aerie",
            [0x0A1D0000] = "Shaded Woods",
            [0x0A1E0000] = "Heide's Tower of Flame",
            [0x0A1F0000] = "Heide's Tower of Flame",
            [0x0A200000] = "Shaded Woods",
            [0x0A210000] = "Doors of Pharros",
            [0x0A220000] = "Grave of Saints",
            [0x140A0000] = "Giant Memories",
            [0x140B0000] = "Shrine of Amana",
            [0x14150000] = "Drangleic Castle",
            [0x14180000] = "Undead Crypt",
            [0x141A0000] = "Brightstone Cove Tseldora",
            [0x28030000] = "Dark Chasm of Old",
            [0x32230000] = "Shulva",
            [0x32240000] = "Brume Tower",
            [0x32250000] = "Frozen Eleum Loyce",
            [0x32260000] = "Memory of the King"
        };

        private static readonly double[] Ds2HpScaleTargets = { 1.0, 1.35, 1.5, 1.65, 2.0, 2.25, 2.5, 2.75, 3.0 };

        private readonly string _dbPath;
        private readonly System.Windows.Forms.Timer _timer;

        private readonly HashSet<uint> _uniqueTrackIds = new();
        private readonly HashSet<uint> _deltaTrackIds = new();
        private readonly HashSet<uint> _boneDustIds = new();
        private readonly HashSet<uint> _alreadyMarkedUniqueIds = new();
        private readonly Dictionary<uint, string> _itemNamesById = new();
        private readonly List<string> _dbAreas = new();

        private IntPtr _hProc = IntPtr.Zero;
        private int _attachedPid = -1;
        private ulong _modBase = 0;
        private ulong _gmStaticOffset = GM_STATIC_OFFSET_103;

        private bool _enabled = true;
        private bool _hasBaseline = false;
        private string _lastCharName = "";
        private string _lastGameArea = "";
        private int _prevHp = -1;
        private int _prevHollowMaxHp = -1;
        private int _prevSouls = -1;
        private DateTime _lastSoulDropUtc = DateTime.MinValue;
        private DateTime _lastDotHitUtc = DateTime.MinValue;
        private bool _deathReportedForZeroHp = false;
        private Dictionary<uint, int> _prevDeltaCounts = new();

        private bool _prevPosValid = false;
        private float _prevX, _prevY, _prevZ;
        private DateTime _lastFastFallUtc = DateTime.MinValue;

        private bool _bossActive = false;
        private bool _activeBossIsMulti = false;
        private bool _multiBossSawZeroBar = false;
        private int _activeBossNgSouls = 0;
        private int _activeBossMaxHp = 0;
        private string _activeBossName = "";
        private DateTime _bossHudGoneSinceUtc = DateTime.MinValue;
        private DateTime _bossCooldownUntilUtc = DateTime.MinValue;

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                if (!_enabled)
                {
                    Detach();
                    EmitDisconnected("Live Sync: OFF (using .sl2 save fallback)");
                }
            }
        }

        public bool IsLiveInGame { get; private set; }
        public string CurrentGameArea => _lastGameArea;

        public event Action<RamSnapshot>? SnapshotUpdated;
        public event Action<string>? CharacterChanged;
        public event Action<string, int>? PlayerHit;
        public event Action<string>? PlayerDied;
        public event Action<string>? GameAreaChanged;
        public event Action<string, string, int, int>? BossEntered;
        public event Action<string, string>? BossKilled;
        public event Action? BossExited;

        public static string? GetStartingClassName(int classId) => classId switch
        {
            1 => "Warrior",
            2 => "Knight",
            4 => "Bandit",
            6 => "Cleric",
            7 => "Sorcerer",
            8 => "Explorer",
            9 => "Swordsman",
            10 => "Deprived",
            _ => null
        };

        public static IReadOnlySet<string> GetStarterEquipmentNames(int classId) =>
            StarterEquipmentByClassId.TryGetValue(classId, out var set) ? set : EmptyStarterSet;

        private static InfusionType MapRamInfusionByte(int raw) => raw switch
        {
            1 => InfusionType.Fire,
            2 => InfusionType.Magic,
            3 => InfusionType.Lightning,
            4 => InfusionType.Dark,
            5 => InfusionType.Poison,
            6 => InfusionType.Bleed,
            7 => InfusionType.Raw,
            8 => InfusionType.Enchanted,
            9 => InfusionType.Mundane,
            _ => InfusionType.Normal
        };

        public static uint NormalizeTrackedItemId(uint id) => id switch
        {
            3_251_000u => 3_250_000u,     // Santier's Spear (Broken -> Unbroken DB ID)
            22_271_100u => 22_270_100u,   // Prisoner's Hood (variant -> DB ID)
            22_271_101u => 22_270_101u,   // Prisoner's Tatters (variant -> DB ID)
            _ => id
        };

        public RamWatcher(string dbPath)
        {
            _dbPath = dbPath;
            ReloadMetadata();
            _timer = new System.Windows.Forms.Timer { Interval = 200 };
            _timer.Tick += (_, _) => Poll();
        }

        public void Start() => _timer.Start();

        public void ResetSessionCache()
        {
            _alreadyMarkedUniqueIds.Clear();
            _hasBaseline = false;
            _prevDeltaCounts.Clear();
            _prevPosValid = false;
            ExitBossIfActive(cooldownSeconds: 0);
        }

        public void ReloadMetadata()
        {
            _uniqueTrackIds.Clear();
            _deltaTrackIds.Clear();
            _alreadyMarkedUniqueIds.Clear();
            _boneDustIds.Clear();
            _itemNamesById.Clear();
            _dbAreas.Clear();

            _itemNamesById[40040000] = "First Dragon Ring";
            _itemNamesById[40040001] = "Second Dragon Ring";
            _itemNamesById[40040002] = "Third Dragon Ring";
            _itemNamesById[40160000] = "Ring of Blades";
            _itemNamesById[40160001] = "Ring of Blades+1";
            _itemNamesById[40160002] = "Ring of Blades+2";
            _itemNamesById[41100000] = "Flynn's Ring";
            _itemNamesById[41050000] = "Lightning Clutch Ring";

            if (!File.Exists(_dbPath)) return;

            using var conn = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly");
            conn.Open();

            using (var areaCmd = conn.CreateCommand())
            {
                areaCmd.CommandText = "SELECT Area FROM LootItems GROUP BY Area ORDER BY MIN(Id);";
                using var r = areaCmd.ExecuteReader();
                while (r.Read()) _dbAreas.Add(r.GetString(0));
            }

            var multiWorldIds = new HashSet<uint>();
            using (var multiCmd = conn.CreateCommand())
            {
                multiCmd.CommandText = @"
                    SELECT GameItemId FROM LootItems
                    WHERE GameItemId > 0 AND SourceType = 'World' AND Tier != 3
                    GROUP BY GameItemId
                    HAVING COUNT(*) > 1
                    UNION
                    SELECT GameItemId FROM LootItems
                    WHERE GameItemId > 0 AND SourceType = 'Boss'
                    GROUP BY GameItemId
                    HAVING COUNT(DISTINCT Area) > 1;";
                using var r = multiCmd.ExecuteReader();
                while (r.Read())
                {
                    long rawId = r.GetInt64(0);
                    if (rawId > 0 && rawId <= uint.MaxValue) multiWorldIds.Add((uint)rawId);
                }
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT GameItemId, Name, Tier FROM LootItems WHERE GameItemId > 0;";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    long rawId = r.GetInt64(0);
                    if (rawId <= 0 || rawId > uint.MaxValue) continue;
                    uint id = (uint)rawId;
                    string name = r.GetString(1);
                    int tier = r.GetInt32(2);

                    _itemNamesById[id] = name;

                    if (name.Equals("Sublime Bone Dust", StringComparison.OrdinalIgnoreCase))
                        _boneDustIds.Add(id);

                    if (AlwaysDeltaNames.Contains(name) || tier < 3 || multiWorldIds.Contains(id))
                        _deltaTrackIds.Add(id);
                    else
                        _uniqueTrackIds.Add(id);
                }
            }

            _deltaTrackIds.Add(EstusShardId);
            _uniqueTrackIds.ExceptWith(_deltaTrackIds);
        }

        private void Poll()
        {
            if (!_enabled) return;

            if (!Environment.Is64BitProcess)
            {
                EmitDisconnected("Live Sync requires 64-bit (x64) build");
                return;
            }

            if (!EnsureAttached())
            {
                EmitDisconnected("Waiting for DarkSoulsII.exe...");
                return;
            }

            try
            {
                ulong gm = ReadUInt64(_modBase + _gmStaticOffset);
                if (!IsValidPtr(gm))
                {
                    ulong alt = ReadUInt64(_modBase + GM_STATIC_OFFSET_102);
                    if (IsValidPtr(alt)) { _gmStaticOffset = GM_STATIC_OFFSET_102; gm = alt; }
                    else { ResetLiveState(); EmitWaitingCharacter("Attached (Main Menu / Loading)"); return; }
                }

                ulong pCtrl = ReadUInt64(gm + 0xD0);
                ulong gdm = ReadUInt64(gm + 0xA8);
                if (!IsValidPtr(pCtrl) || !IsValidPtr(gdm))
                {
                    ResetLiveState(); EmitWaitingCharacter("Attached (Waiting for character...)"); return;
                }

                ulong pData = ReadUInt64(pCtrl + 0x490);
                if (!IsValidPtr(pData)) { ResetLiveState(); EmitWaitingCharacter("Loading..."); return; }

                byte[]? ctrlBuf = ReadBytes(pCtrl + 0x160, 0x20);
                byte[]? dataBuf = ReadBytes(pData, 0x1E0);
                byte[]? gdmBuf = ReadBytes(gdm, 0x1D4);
                if (ctrlBuf == null || dataBuf == null || gdmBuf == null)
                {
                    ResetLiveState(); EmitWaitingCharacter("Loading..."); return;
                }

                int hp = BitConverter.ToInt32(ctrlBuf, 0x08);
                int baseMaxHp = BitConverter.ToInt32(ctrlBuf, 0x10);
                int hollowMaxHp = BitConverter.ToInt32(ctrlBuf, 0x14);
                if (baseMaxHp <= 0 || baseMaxHp > 30_000) { ResetLiveState(); EmitWaitingCharacter("Loading screen..."); return; }

                bool warpedThisTick = false;
                byte[]? posBuf = ReadBytes(pCtrl + 0x090, 12);
                if (posBuf != null)
                {
                    float curX = BitConverter.ToSingle(posBuf, 0);
                    float curY = BitConverter.ToSingle(posBuf, 4);
                    float curZ = BitConverter.ToSingle(posBuf, 8);
                    bool posValid =
                        !float.IsNaN(curX) && !float.IsInfinity(curX) && Math.Abs(curX) < 10_000f &&
                        !float.IsNaN(curY) && !float.IsInfinity(curY) && Math.Abs(curY) < 10_000f &&
                        !float.IsNaN(curZ) && !float.IsInfinity(curZ) && Math.Abs(curZ) < 10_000f;

                    if (posValid)
                    {
                        if (_prevPosValid)
                        {
                            float dx = curX - _prevX, dy = curY - _prevY, dz = curZ - _prevZ;
                            if (MathF.Sqrt(dx * dx + dy * dy + dz * dz) > 35f) warpedThisTick = true;
                            else if (dy <= -1.1f) _lastFastFallUtc = DateTime.UtcNow;
                        }
                        _prevX = curX; _prevY = curY; _prevZ = curZ; _prevPosValid = true;
                    }
                }

                int vgr = BitConverter.ToUInt16(dataBuf, 0x008);
                int end = BitConverter.ToUInt16(dataBuf, 0x00A);
                int vit = BitConverter.ToUInt16(dataBuf, 0x00C);
                int atn = BitConverter.ToUInt16(dataBuf, 0x00E);
                int str = BitConverter.ToUInt16(dataBuf, 0x010);
                int dex = BitConverter.ToUInt16(dataBuf, 0x012);
                int intStat = BitConverter.ToUInt16(dataBuf, 0x014);
                int fth = BitConverter.ToUInt16(dataBuf, 0x016);
                int adp = BitConverter.ToUInt16(dataBuf, 0x018);

                int CalcBonus(int effOff, int baseVal)
                {
                    int eff = BitConverter.ToUInt16(dataBuf, effOff);
                    return (eff >= 1 && eff <= 99) ? (eff - baseVal) : 0;
                }
                var statBonuses = new StatBonusInfo(
                    CalcBonus(0x01E, vgr), CalcBonus(0x020, end), CalcBonus(0x022, vit),
                    CalcBonus(0x024, atn), CalcBonus(0x026, str), CalcBonus(0x028, dex),
                    CalcBonus(0x02A, intStat), CalcBonus(0x02C, fth), CalcBonus(0x02E, adp));

                int level = BitConverter.ToInt32(dataBuf, 0x0D0);
                int souls = BitConverter.ToInt32(dataBuf, 0x0EC);
                int sm = BitConverter.ToInt32(dataBuf, 0x0F4);

                var covRanks = new byte[10];
                var covProg = new ushort[10];
                byte activeCov = dataBuf[0x1AD];
                for (int i = 1; i <= 9; i++)
                {
                    covRanks[i] = dataBuf[0x1B8 + i];
                    covProg[i] = BitConverter.ToUInt16(dataBuf, 0x1C2 + i * 2);
                }
                var covenants = new CovenantLiveProgress { ActiveCovenantId = activeCov, Ranks = covRanks, Progress = covProg };

                ReadEquippedLoadout(pCtrl, out var equippedRings, out var equippedWeapons, out var attunedSpells, out var spellGear);

                string charName = ReadNullUtf16(gdmBuf, 0x114, 16);
                if (string.IsNullOrWhiteSpace(charName)) charName = "Unknown";
                int startingClassId = BitConverter.ToInt32(gdmBuf, 0x154);

                bool isValidInGameChar = level >= 1 && vgr >= 3 && end >= 3 &&
                                         !charName.Equals("Unknown", StringComparison.OrdinalIgnoreCase);

                if (isValidInGameChar && !charName.Equals(_lastCharName, StringComparison.Ordinal))
                {
                    _hasBaseline = false;
                    _alreadyMarkedUniqueIds.Clear();
                    _prevDeltaCounts.Clear();
                    _prevPosValid = false;
                    ExitBossIfActive(cooldownSeconds: 2);
                    _lastCharName = charName;
                    CharacterChanged?.Invoke(charName);
                }

                uint mapGdm1B8 = BitConverter.ToUInt32(gdmBuf, 0x1B8);
                uint mapGdm1C8 = BitConverter.ToUInt32(gdmBuf, 0x1C8);
                ulong gm40 = ReadUInt64(gm + 0x40);
                uint mapGm40 = IsValidPtr(gm40) ? ReadUInt32(gm40 + 0x2F4) : 0;
                ulong gm70 = ReadUInt64(gm + 0x70);
                uint mapGm70 = IsValidPtr(gm70) ? ReadUInt32(gm70 + 0x164) : 0;

                uint chosenMap = PickLiveMapId(mapGm70, mapGm40, mapGdm1B8, mapGdm1C8);
                int zoneId = ReadLiveZoneId(gm, chosenMap);
                string gameArea = ResolveStrictAreaName(chosenMap, zoneId);

                if (!string.IsNullOrEmpty(gameArea) && gameArea != "-" && !gameArea.Equals(_lastGameArea, StringComparison.OrdinalIgnoreCase))
                {
                    bool hadArea = !string.IsNullOrEmpty(_lastGameArea);
                    _lastGameArea = gameArea;
                    if (hadArea && _bossActive) ExitBossIfActive(cooldownSeconds: 2);
                    GameAreaChanged?.Invoke(gameArea);
                }

                if (warpedThisTick && _bossActive) ExitBossIfActive(cooldownSeconds: 3);

                int soulsDelta = (_hasBaseline && _prevSouls >= 0) ? (souls - _prevSouls) : 0;
                if (soulsDelta < 0) _lastSoulDropUtc = DateTime.UtcNow;

                var (bossCurHp, bossMaxHp) = PollAutoBoss(gm70, hp, baseMaxHp, hollowMaxHp, soulsDelta, zoneId, _lastGameArea);
                string bossInfo = bossMaxHp > 0 ? $"Boss={bossCurHp}/{bossMaxHp}" : "Boss=None";
                string mapTelemetry = $"Map={FmtMap(chosenMap)}  Zone={(zoneId > 0 ? zoneId.ToString() : "-")}  {bossInfo}";

                if (_hasBaseline && isValidInGameChar)
                {
                    DateTime now = DateTime.UtcNow;
                    bool maxHpDropped = _prevHollowMaxHp > 0 && hollowMaxHp < _prevHollowMaxHp;
                    bool isFallDamage = (now - _lastFastFallUtc).TotalSeconds <= (hp <= 0 ? 1.5 : 0.8);

                    if (_prevHp > 0 && hp < _prevHp && !maxHpDropped && !isFallDamage)
                    {
                        int dmg = _prevHp - hp;
                        if (dmg >= 5)
                        {
                            if (dmg <= 28)
                            {
                                if ((now - _lastDotHitUtc).TotalSeconds >= 1.6) PlayerHit?.Invoke(_lastGameArea, dmg);
                                _lastDotHitUtc = now;
                            }
                            else PlayerHit?.Invoke(_lastGameArea, dmg);
                        }
                    }

                    if (_prevHp > 0 && hp <= 0 && !_deathReportedForZeroHp)
                    {
                        _deathReportedForZeroHp = true;
                        ClearBossLatch();
                        PlayerDied?.Invoke(_lastGameArea);
                    }
                    else if (hp > 0) _deathReportedForZeroHp = false;
                }

                bool estusFound = false;
                int estusCur = 0, estusMax = 0, estusShardsBag = 0, boneDustBag = 0, boneDustRaw = 0;
                int newlyUnique = 0, newlyWorld = 0;
                int loyceBag = 0, medalsBag = 0, scalesBag = 0, awestonesBag = 0, tailsBag = 0;

                ulong invBase = BitConverter.ToUInt64(gdmBuf, 0x010);
                if (IsValidPtr(invBase))
                {
                    byte[]? invBuf = ReadBytes(invBase, 0x10200) ?? ReadBytes(invBase, 0xF000) ?? ReadBytes(invBase, 0x8000);
                    if (invBuf != null)
                    {
                        var uniqueBagCounts = new Dictionary<uint, int>();
                        var curDeltaCounts = new Dictionary<uint, int>();

                        int mainMax = Math.Min(InvEnd - InvStride, invBuf.Length - InvStride);
                        for (int off = InvStart; off <= mainMax; off += InvStride)
                        {
                            uint rawId = BitConverter.ToUInt32(invBuf, off);
                            if (rawId == 0) continue;

                            if (rawId == EstusFlaskId)
                            {
                                estusFound = true;
                                estusCur = invBuf[off + 10];
                                estusMax = invBuf[off + 11];
                                boneDustRaw = invBuf[off + 12];
                            }

                            uint id = NormalizeTrackedItemId(rawId);
                            uint u8 = BitConverter.ToUInt32(invBuf, off + 8);
                            ushort qty16 = BitConverter.ToUInt16(invBuf, off + 8);
                            bool isEquipFloat = u8 >= 0x3F800000u && u8 <= 0x45000000u;
                            int stackQty = isEquipFloat ? 1 : ((qty16 > 0 && qty16 <= 999) ? qty16 : 0);

                            if (id == EstusShardId && stackQty > 0 && stackQty < 100) estusShardsBag += stackQty;
                            else if (_boneDustIds.Contains(id) && stackQty > 0 && stackQty < 100) boneDustBag += stackQty;

                            if (stackQty > 0 && !isEquipFloat)
                            {
                                if (id == LoyceSoulId) loyceBag += stackQty;
                                else if (id == SunlightMedalId) medalsBag += stackQty;
                                else if (id == DragonScaleId) scalesBag += stackQty;
                                else if (id == AwestoneId) awestonesBag += stackQty;
                                else if (id == RatTailId) tailsBag += stackQty;
                            }

                            if (_uniqueTrackIds.Contains(id))
                            {
                                int uQty = (!isEquipFloat && qty16 > 0 && qty16 <= 99) ? qty16 : 1;
                                uniqueBagCounts[id] = uniqueBagCounts.TryGetValue(id, out int oldU) ? oldU + uQty : uQty;
                            }

                            if (_deltaTrackIds.Contains(id) && stackQty > 0)
                            {
                                curDeltaCounts[id] = curDeltaCounts.TryGetValue(id, out int oldQ) ? oldQ + stackQty : stackQty;
                            }
                        }

                        int keyMax = Math.Min(KeyBagEnd - InvStride, invBuf.Length - InvStride);
                        for (int off = KeyBagStart; off <= keyMax; off += InvStride)
                        {
                            uint rawId = BitConverter.ToUInt32(invBuf, off);
                            if (rawId == 0) continue;

                            uint id = NormalizeTrackedItemId(rawId);
                            ushort qty = BitConverter.ToUInt16(invBuf, off + 8);
                            if (qty == 0 || qty > 999) continue;

                            if (id == LoyceSoulId) loyceBag += qty;
                            else if (id == SunlightMedalId) medalsBag += qty;
                            else if (id == DragonScaleId) scalesBag += qty;
                            else if (id == AwestoneId) awestonesBag += qty;
                            else if (id == RatTailId) tailsBag += qty;

                            if (_uniqueTrackIds.Contains(id))
                                uniqueBagCounts[id] = uniqueBagCounts.TryGetValue(id, out int oldU) ? oldU + qty : qty;

                            if (_deltaTrackIds.Contains(id))
                                curDeltaCounts[id] = curDeltaCounts.TryGetValue(id, out int oldQ) ? oldQ + qty : qty;
                        }

                        if (isValidInGameChar)
                        {
                            var starterNames = GetStarterEquipmentNames(startingClassId);
                            var foundUnique = new List<uint>();

                            foreach (var kvp in uniqueBagCounts)
                            {
                                uint id = kvp.Key;
                                if (_alreadyMarkedUniqueIds.Contains(id)) continue;

                                bool isStarter = starterNames.Count > 0 &&
                                                 _itemNamesById.TryGetValue(id, out var itemName) &&
                                                 starterNames.Contains(itemName);
                                if (isStarter && kvp.Value < 2) continue;

                                foundUnique.Add(id);
                            }

                            if (foundUnique.Count > 0)
                            {
                                newlyUnique = MarkUniqueItemsInDb(foundUnique);
                                foreach (uint id in foundUnique) _alreadyMarkedUniqueIds.Add(id);
                            }

                            bool likelyShopBuy = (DateTime.UtcNow - _lastSoulDropUtc).TotalSeconds < 1.5;
                            if (_hasBaseline && !likelyShopBuy && !string.IsNullOrEmpty(_lastGameArea))
                            {
                                foreach (var kvp in curDeltaCounts)
                                {
                                    _prevDeltaCounts.TryGetValue(kvp.Key, out int prevQ);
                                    int delta = kvp.Value - prevQ;
                                    if (delta > 0 && delta <= 99) newlyWorld += MarkOneItemInArea(_lastGameArea, kvp.Key);
                                }
                            }
                            _prevDeltaCounts = curDeltaCounts;
                        }
                    }
                }

                _prevHp = hp; _prevHollowMaxHp = hollowMaxHp; _prevSouls = souls;
                _hasBaseline = isValidInGameChar; IsLiveInGame = true;

                int totalShards = (estusFound ? Math.Max(0, estusMax - 1) : 0) + estusShardsBag;
                int burnedDust = estusFound && boneDustRaw >= 1 ? Math.Clamp(boneDustRaw - 1, 0, 5) : 0;
                string dustBagNote = boneDustBag > 0 ? $" (bag:{boneDustBag})" : "";
                string estusStr = estusFound
                    ? $"Estus +{burnedDust}/5{dustBagNote}  |  Shards {totalShards}/11"
                    : $"Estus: none  |  Shards {totalShards}/11";

                string areaDisplay = string.IsNullOrEmpty(_lastGameArea) ? FmtMap(chosenMap) : _lastGameArea;
                string status = $"[RAM] {charName}  |  {areaDisplay}  |  {estusStr}";
                if (newlyUnique + newlyWorld > 0) status += $"  |  +{newlyUnique + newlyWorld} checked";

                SnapshotUpdated?.Invoke(new RamSnapshot(
                    true, true, true, status, charName,
                    hp, baseMaxHp, hollowMaxHp, level, souls, sm,
                    vgr, end, vit, atn, str, dex, intStat, fth, adp,
                    chosenMap, zoneId, _lastGameArea, mapTelemetry,
                    bossCurHp, bossMaxHp, _activeBossName,
                    estusFound, estusCur, estusMax, estusShardsBag, boneDustBag, boneDustRaw,
                    newlyUnique, newlyWorld,
                    new FarmTokenCounts(loyceBag, medalsBag, scalesBag, awestonesBag, tailsBag),
                    covenants, equippedRings, statBonuses, equippedWeapons, attunedSpells, spellGear,
                    startingClassId));
            }
            catch
            {
                Detach();
                EmitDisconnected("Reconnecting...");
            }
        }

        private void ReadEquippedLoadout(
            ulong pCtrl,
            out EquippedRingsInfo? ringsInfo,
            out EquippedWeaponSlot[]? weaponsOut,
            out uint[]? attunedOut,
            out SpellGearBonuses? spellGearOut)
        {
            ringsInfo = null; weaponsOut = null; attunedOut = null; spellGearOut = null;

            ulong equipPtr = ReadUInt64(pCtrl + 0x378);
            if (!IsValidPtr(equipPtr)) return;

            byte[]? buf = ReadBytes(equipPtr, 0x560);
            if (buf == null) return;

            string[] slotLabels = { "L1", "R1", "L2", "R2", "L3", "R3" };
            var wepList = new List<EquippedWeaponSlot>();
            bool blueDagger = false;

            for (int i = 0; i < 6; i++)
            {
                int off = 0x09C + i * 0x14;
                uint id = BitConverter.ToUInt32(buf, off);
                if (id == 0 || id == 0xFFFFFFFFu || id == BareFistId) continue;

                int upg = Math.Clamp((int)buf[off + 0x0A], 0, 10);
                int infRaw = buf[off + 0x0B];
                var inf = MapRamInfusionByte(infRaw);

                wepList.Add(new EquippedWeaponSlot(slotLabels[i], id, upg, inf));
                if (_itemNamesById.TryGetValue(id, out var wn) && wn.Contains("Blue Dagger", StringComparison.OrdinalIgnoreCase))
                    blueDagger = true;
            }
            weaponsOut = wepList
                .OrderBy(x => x.HandSlot switch { "R1" => 0, "L1" => 1, "R2" => 2, "L2" => 3, "R3" => 4, _ => 5 })
                .ToArray();

            uint headId = BitConverter.ToUInt32(buf, 0x4C0);
            uint handsId = BitConverter.ToUInt32(buf, 0x4C8);
            bool dominoMask = _itemNamesById.TryGetValue(headId, out var hn) && hn.Contains("Domino Mask", StringComparison.OrdinalIgnoreCase);
            bool penalCuffs = _itemNamesById.TryGetValue(handsId, out var gn) && gn.Contains("Penal Handcuffs", StringComparison.OrdinalIgnoreCase);

            int rob = 0, dragon = 0, royal = 0;
            bool flynn = false, magC = false, ltnC = false, fireC = false, darkC = false, abyssSeal = false, sunSeal = false;
            var labels = new List<string>();

            for (int i = 0; i < 4; i++)
            {
                uint id = BitConverter.ToUInt32(buf, 0x4E8 + i * 4);
                if (id == 0 || id == 0xFFFFFFFFu || !_itemNamesById.TryGetValue(id, out var rawName)) continue;

                string n = rawName.Replace(" +", "+");
                if (n.Contains("Ring of Blades", StringComparison.OrdinalIgnoreCase))
                {
                    int lvl = n.Contains("+2") ? 3 : (n.Contains("+1") ? 2 : 1);
                    if (lvl > rob) rob = lvl;
                    labels.Add(lvl == 3 ? "RoB+2" : (lvl == 2 ? "RoB+1" : "RoB"));
                }
                else if (n.Contains("Flynn", StringComparison.OrdinalIgnoreCase)) { flynn = true; labels.Add("Flynn"); }
                else if (n.Contains("Third Dragon", StringComparison.OrdinalIgnoreCase)) { dragon = Math.Max(dragon, 3); labels.Add("TDR"); }
                else if (n.Contains("Second Dragon", StringComparison.OrdinalIgnoreCase)) { dragon = Math.Max(dragon, 2); labels.Add("2nd Drg"); }
                else if (n.Contains("First Dragon", StringComparison.OrdinalIgnoreCase)) { dragon = Math.Max(dragon, 1); labels.Add("1st Drg"); }
                else if (n.Contains("Royal Soldier", StringComparison.OrdinalIgnoreCase))
                {
                    int tier = n.Contains("+2") ? 3 : (n.Contains("+1") ? 2 : 1);
                    royal = Math.Max(royal, tier);
                    labels.Add(tier == 3 ? "RS+2" : (tier == 2 ? "RS+1" : "RS"));
                }
                else if (n.Contains("Sorcery Clutch", StringComparison.OrdinalIgnoreCase)) { magC = true; labels.Add("MagC"); }
                else if (n.Contains("Lightning Clutch", StringComparison.OrdinalIgnoreCase)) { ltnC = true; labels.Add("LtnC"); }
                else if (n.Contains("Fire Clutch", StringComparison.OrdinalIgnoreCase)) { fireC = true; labels.Add("FireC"); }
                else if (n.Contains("Dark Clutch", StringComparison.OrdinalIgnoreCase)) { darkC = true; labels.Add("DarkC"); }
                else if (n.Contains("Abyss Seal", StringComparison.OrdinalIgnoreCase)) { abyssSeal = true; labels.Add("Abyss"); }
                else if (n.Contains("Sun Seal", StringComparison.OrdinalIgnoreCase)) { sunSeal = true; labels.Add("SunSeal"); }
            }

            ringsInfo = new EquippedRingsInfo(rob, flynn, dragon, royal, magC, ltnC, fireC, darkC, abyssSeal, sunSeal, labels.Count > 0 ? string.Join(", ", labels) : "None");
            spellGearOut = new SpellGearBonuses(abyssSeal, sunSeal, penalCuffs, dominoMask, blueDagger);

            var spells = new List<uint>();
            for (int i = 0; i < 14; i++)
            {
                uint sid = BitConverter.ToUInt32(buf, 0x520 + i * 4);
                if (sid >= 31_000_000 && sid <= 36_000_000 && !spells.Contains(sid)) spells.Add(sid);
            }
            attunedOut = spells.ToArray();
        }

        private int ReadLiveZoneId(ulong gm, uint mapId)
        {
            if (!IsBinaryMapId(mapId)) return 0;
            int expectedMin = (int)(mapId >> 24) * 10000 + (int)((mapId >> 16) & 0xFF) * 100;
            int expectedMax = expectedMin + 99;

            foreach (ulong mgrOff in new ulong[] { 0x30, 0x38, 0x78 })
            {
                ulong mgr = ReadUInt64(gm + mgrOff);
                if (!IsValidPtr(mgr)) continue;
                byte[]? buf = ReadBytes(mgr, 0x1000) ?? ReadBytes(mgr, 0x600);
                if (buf == null) continue;

                var freq = new Dictionary<int, int>();
                for (int off = 0; off <= buf.Length - 4; off += 4)
                {
                    int v = BitConverter.ToInt32(buf, off);
                    if (v >= expectedMin && v <= expectedMax && (v % 5 == 0))
                        freq[v] = freq.TryGetValue(v, out int c) ? c + 1 : 1;
                }
                if (freq.Count > 0)
                    return freq.OrderByDescending(k => k.Value).ThenByDescending(k => k.Key).First().Key;
            }
            return expectedMin;
        }

        private (int CurHp, int MaxHp) PollAutoBoss(
            ulong gm70, int playerHp, int playerBaseMaxHp, int playerHollowMaxHp, int soulsDelta, int zoneId, string area)
        {
            bool hasGauge = ReadBossHudGauge(gm70, out int hudCurHp, out int hudMaxHp);

            if (_bossActive)
            {
                if (_activeBossIsMulti)
                {
                    if (hasGauge && hudCurHp <= 0) _multiBossSawZeroBar = true;
                    bool hasOtherAliveBar = false;
                    int displayCur = hasGauge ? Math.Max(0, hudCurHp) : 0;
                    int displayMax = (hasGauge && hudMaxHp > 0) ? hudMaxHp : _activeBossMaxHp;

                    if ((!hasGauge || hudCurHp <= 0) &&
                        TryReadAliveSiblingBossBar(gm70, _activeBossMaxHp, playerBaseMaxHp, playerHollowMaxHp, out int sibCur, out int sibMax))
                    {
                        hasOtherAliveBar = true; displayCur = sibCur; displayMax = sibMax;
                    }

                    int minBossSouls = Math.Max(4000, (int)(_activeBossNgSouls * 0.60));
                    if (playerHp > 0 && soulsDelta >= minBossSouls && (_multiBossSawZeroBar || !hasGauge || hudCurHp <= 0))
                    {
                        FireBossKilled(area); return (0, displayMax);
                    }
                    if ((hasGauge && hudCurHp > 0) || hasOtherAliveBar || hasGauge)
                    {
                        _bossHudGoneSinceUtc = DateTime.MinValue; return (displayCur, displayMax);
                    }
                    if (_bossHudGoneSinceUtc == DateTime.MinValue) _bossHudGoneSinceUtc = DateTime.UtcNow;
                    else if ((DateTime.UtcNow - _bossHudGoneSinceUtc).TotalSeconds >= 2.2)
                    {
                        if (_multiBossSawZeroBar && playerHp > 0) FireBossKilled(area);
                        else ExitBossIfActive(cooldownSeconds: 2);
                        return (0, 0);
                    }
                    return (0, _activeBossMaxHp);
                }

                if (hasGauge)
                {
                    _bossHudGoneSinceUtc = DateTime.MinValue;
                    if (hudCurHp <= 0 && playerHp > 0) { FireBossKilled(area); return (0, hudMaxHp); }
                    if (hudMaxHp > 0) _activeBossMaxHp = hudMaxHp;
                    return (Math.Max(0, hudCurHp), _activeBossMaxHp);
                }
                if (_bossHudGoneSinceUtc == DateTime.MinValue) _bossHudGoneSinceUtc = DateTime.UtcNow;
                else if ((DateTime.UtcNow - _bossHudGoneSinceUtc).TotalSeconds >= 1.2)
                {
                    ExitBossIfActive(cooldownSeconds: 2); return (0, 0);
                }
                return (0, _activeBossMaxHp);
            }

            if (playerHp <= 0 || DateTime.UtcNow < _bossCooldownUntilUtc) return (0, 0);

            if (hasGauge && hudCurHp > 0 && hudMaxHp >= 500)
            {
                var def = ResolveBossDefinition(zoneId, area, hudMaxHp);
                _bossActive = true;
                _activeBossMaxHp = hudMaxHp;
                _activeBossName = def?.Name ?? (string.IsNullOrWhiteSpace(area) ? "Boss" : $"{area} Boss");
                _activeBossIsMulti = def != null && MultiBarBossIds.Contains(def.Id);
                _activeBossNgSouls = def?.NgSouls ?? 0;
                _multiBossSawZeroBar = false;
                _bossHudGoneSinceUtc = DateTime.MinValue;
                BossEntered?.Invoke(_activeBossName, area, hudCurHp, hudMaxHp);
                return (hudCurHp, hudMaxHp);
            }
            return (0, 0);
        }

        private void FireBossKilled(string area)
        {
            string killedName = _activeBossName;
            ClearBossLatch();
            _bossCooldownUntilUtc = DateTime.UtcNow.AddSeconds(3);
            BossKilled?.Invoke(killedName, area);
        }

        private bool ReadBossHudGauge(ulong gm70, out int curHp, out int maxHp)
        {
            curHp = 0; maxHp = 0;
            if (!IsValidPtr(gm70)) return false;
            return TryReadGaugePair(gm70, 0x050, 0x264, out curHp, out maxHp) ||
                   TryReadGaugePair(gm70, 0x088, 0x0B4, out curHp, out maxHp);
        }

        private bool TryReadAliveSiblingBossBar(ulong gm70, int primaryMaxHp, int playerBaseMaxHp, int playerHollowMaxHp, out int curHp, out int maxHp)
        {
            curHp = 0; maxHp = 0;
            if (!IsValidPtr(gm70) || primaryMaxHp <= 0) return false;
            int minA = Math.Max(500, (int)(primaryMaxHp * 0.30));
            int maxA = Math.Min(50_000, (int)(primaryMaxHp * 2.50));

            foreach (var (childOff, scanLen) in new (ulong, int)[] { (0x050, 0x420), (0x088, 0x260) })
            {
                ulong node = ReadUInt64(gm70 + childOff);
                if (!IsValidPtr(node)) continue;
                byte[]? buf = ReadBytes(node, scanLen);
                if (buf == null) continue;
                for (int off = 0; off <= buf.Length - 8; off += 4)
                {
                    int m = BitConverter.ToInt32(buf, off);
                    int c = BitConverter.ToInt32(buf, off + 4);
                    if (m >= minA && m <= maxA && c > 0 && c <= m && m != playerBaseMaxHp && m != playerHollowMaxHp)
                    {
                        maxHp = m; curHp = c; return true;
                    }
                }
            }
            return false;
        }

        private bool TryReadGaugePair(ulong gm70, ulong childOff, ulong pairOff, out int curHp, out int maxHp)
        {
            curHp = 0; maxHp = 0;
            ulong node = ReadUInt64(gm70 + childOff);
            if (!IsValidPtr(node)) return false;
            byte[]? buf = ReadBytes(node + pairOff, 8);
            if (buf == null) return false;
            int m = BitConverter.ToInt32(buf, 0);
            int c = BitConverter.ToInt32(buf, 4);
            if (m >= 500 && m <= 50_000 && c >= 0 && c <= m) { maxHp = m; curHp = c; return true; }
            return false;
        }

        private static BossDefinition? ResolveBossDefinition(int zoneId, string area, int maxHp)
        {
            var exact = BossCatalog.All.Where(b => b.NgMaxHp > 0 && Math.Abs(b.NgMaxHp - maxHp) <= 5).ToList();
            if (exact.Count == 1) return exact[0];
            if (exact.Count > 1 && !string.IsNullOrWhiteSpace(area))
            {
                var ae = exact.FirstOrDefault(b => b.Area.Equals(area, StringComparison.OrdinalIgnoreCase));
                if (ae != null) return ae;
            }
            if (zoneId > 0 && ZoneBossIds.TryGetValue(zoneId, out var ids))
            {
                var zDefs = ids.Select(id => BossCatalog.All.FirstOrDefault(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                    .Where(b => b != null).Cast<BossDefinition>().ToList();
                if (zDefs.Count == 1) return zDefs[0];
                if (zDefs.Count > 1) return PickBestScaledMatch(zDefs, maxHp);
            }
            if (!string.IsNullOrWhiteSpace(area))
            {
                var aDefs = BossCatalog.All.Where(b => b.Area.Equals(area, StringComparison.OrdinalIgnoreCase)).ToList();
                if (aDefs.Count == 1) return aDefs[0];
                if (aDefs.Count > 1) return PickBestScaledMatch(aDefs, maxHp);
            }
            return exact.FirstOrDefault();
        }

        private static BossDefinition PickBestScaledMatch(List<BossDefinition> candidates, int observedMaxHp)
        {
            BossDefinition best = candidates[0];
            double bestErr = double.MaxValue;
            foreach (var c in candidates)
            {
                if (c.NgMaxHp <= 0) continue;
                double ratio = (double)observedMaxHp / c.NgMaxHp;
                double err = ratio < 0.92 ? 10.0 + Math.Abs(1.0 - ratio) : Ds2HpScaleTargets.Min(t => Math.Abs(ratio - t));
                if (err < bestErr) { bestErr = err; best = c; }
            }
            return best;
        }

        private void ClearBossLatch()
        {
            _bossActive = false; _activeBossIsMulti = false; _multiBossSawZeroBar = false;
            _activeBossNgSouls = 0; _activeBossMaxHp = 0; _activeBossName = "";
            _bossHudGoneSinceUtc = DateTime.MinValue;
        }

        private void ExitBossIfActive(double cooldownSeconds)
        {
            if (!_bossActive) return;
            ClearBossLatch();
            if (cooldownSeconds > 0) _bossCooldownUntilUtc = DateTime.UtcNow.AddSeconds(cooldownSeconds);
            BossExited?.Invoke();
        }

        private int MarkUniqueItemsInDb(List<uint> ids)
        {
            if (ids.Count == 0 || !File.Exists(_dbPath)) return 0;
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE LootItems SET Collected = 1 WHERE Collected = 0 AND GameItemId = @id AND Tier >= 3;";
            var pId = cmd.Parameters.Add("@id", SqliteType.Integer);
            int updated = 0;
            foreach (uint id in ids.Distinct()) { pId.Value = (long)id; updated += cmd.ExecuteNonQuery(); }
            tx.Commit();
            return updated;
        }

        private int MarkOneItemInArea(string area, uint gameItemId)
        {
            if (string.IsNullOrWhiteSpace(area) || !File.Exists(_dbPath)) return 0;
            using var conn = new SqliteConnection($"Data Source={_dbPath}");
            conn.Open();
            int targetRowId = -1;
            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = @"
                    SELECT Id FROM LootItems
                    WHERE Area = @area AND GameItemId = @gid AND SourceType IN ('World', 'Boss', 'Drop') AND Collected = 0
                    ORDER BY CASE WHEN Source LIKE '%NG+%' OR Name LIKE '%NG+%' THEN 1 ELSE 0 END ASC,
                             CASE WHEN SourceType = 'World' THEN 0 WHEN SourceType = 'Boss' THEN 1 ELSE 2 END ASC,
                             Id ASC
                    LIMIT 1;";
                sel.Parameters.AddWithValue("@area", area);
                sel.Parameters.AddWithValue("@gid", (long)gameItemId);
                object? scalar = sel.ExecuteScalar();
                if (scalar != null && scalar != DBNull.Value) targetRowId = Convert.ToInt32(scalar);
            }
            if (targetRowId < 0) return 0;
            using var upd = conn.CreateCommand();
            upd.CommandText = "UPDATE LootItems SET Collected = 1 WHERE Id = @id;";
            upd.Parameters.AddWithValue("@id", targetRowId);
            return upd.ExecuteNonQuery();
        }

        private uint PickLiveMapId(uint gm70, uint gm40, uint gdm1B8, uint gdm1C8) =>
            IsBinaryMapId(gdm1B8) ? gdm1B8 : (IsBinaryMapId(gdm1C8) ? gdm1C8 : (IsBinaryMapId(gm40) ? gm40 : (IsBinaryMapId(gm70) ? gm70 : 0)));

        private string ResolveStrictAreaName(uint mapId, int zoneId)
        {
            if (zoneId > 0 && ExactZoneKeywords.TryGetValue(zoneId, out var zoneKws))
            {
                foreach (string kw in zoneKws) { string? found = TryMatchDbArea(kw); if (found != null) return found; }
                return zoneKws[0];
            }
            if (mapId == 0) return "";
            if (!PrimaryMapKeywords.TryGetValue(mapId, out var mapKw)) return FmtMap(mapId);
            return TryMatchDbArea(mapKw) ?? mapKw;
        }

        private string? TryMatchDbArea(string keyword) =>
            _dbAreas.FirstOrDefault(a => a.Equals(keyword, StringComparison.OrdinalIgnoreCase))
            ?? _dbAreas.FirstOrDefault(a => a.Contains(keyword, StringComparison.OrdinalIgnoreCase));

        private static bool IsBinaryMapId(uint v)
        {
            if (v == 0 || (v & 0x0000FFFF) != 0) return false;
            byte b3 = (byte)(v >> 24), b2 = (byte)((v >> 16) & 0xFF);
            return (b3 == 10 || b3 == 20 || b3 == 40 || b3 == 50) && b2 >= 2 && b2 <= 39;
        }

        private static string FmtMap(uint v) =>
            !IsBinaryMapId(v) ? "-" : $"m{(byte)(v >> 24):00}_{(byte)((v >> 16) & 0xFF):00}";

        private bool EnsureAttached()
        {
            if (_hProc != IntPtr.Zero)
            {
                try { using var ex = Process.GetProcessById(_attachedPid); if (!ex.HasExited) return true; }
                catch { }
                Detach();
            }
            var procs = Process.GetProcessesByName("DarkSoulsII");
            if (procs.Length == 0) return false;
            try
            {
                var p = procs[0];
                IntPtr h = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, p.Id);
                if (h == IntPtr.Zero) return false;
                var mod = p.MainModule;
                if (mod == null) { CloseHandle(h); return false; }
                _hProc = h; _attachedPid = p.Id; _modBase = unchecked((ulong)mod.BaseAddress.ToInt64());
                return true;
            }
            catch { Detach(); return false; }
            finally { foreach (var p in procs) p.Dispose(); }
        }

        private void ResetLiveState()
        {
            IsLiveInGame = false; _hasBaseline = false; _prevHp = -1; _prevHollowMaxHp = -1;
            _prevSouls = -1; _prevPosValid = false; _deathReportedForZeroHp = false;
            ExitBossIfActive(cooldownSeconds: 2);
        }

        private void Detach()
        {
            ResetLiveState();
            if (_hProc != IntPtr.Zero) { CloseHandle(_hProc); _hProc = IntPtr.Zero; }
            _attachedPid = -1; _modBase = 0;
        }

        private void EmitDisconnected(string msg) =>
            SnapshotUpdated?.Invoke(new RamSnapshot(_enabled, false, false, msg, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, "", "-", 0, 0, "", false, 0, 0, 0, 0, 0, 0, 0));

        private void EmitWaitingCharacter(string msg) =>
            SnapshotUpdated?.Invoke(new RamSnapshot(_enabled, true, false, msg, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, "", "-", 0, 0, "", false, 0, 0, 0, 0, 0, 0, 0));

        private static bool IsValidPtr(ulong p) => p >= 0x10000UL && p <= 0x00007FFFFFFFFFFFUL && (p & 0x7UL) == 0;
        private ulong ReadUInt64(ulong addr) { byte[]? b = ReadBytes(addr, 8); return b == null ? 0 : BitConverter.ToUInt64(b, 0); }
        private uint ReadUInt32(ulong addr) { byte[]? b = ReadBytes(addr, 4); return b == null ? 0 : BitConverter.ToUInt32(b, 0); }

        private byte[]? ReadBytes(ulong addr, int size)
        {
            if (_hProc == IntPtr.Zero || size <= 0) return null;
            byte[] buf = new byte[size];
            return ReadProcessMemory(_hProc, unchecked((IntPtr)(long)addr), buf, size, out IntPtr read) && read.ToInt64() >= size ? buf : null;
        }

        private static string ReadNullUtf16(byte[] data, int offset, int maxChars)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < maxChars && offset + i * 2 + 1 < data.Length; i++)
            {
                ushort c = BitConverter.ToUInt16(data, offset + i * 2);
                if (c == 0) break;
                if (!char.IsControl((char)c)) sb.Append((char)c);
            }
            return sb.ToString().Trim();
        }

        public void Dispose() { _timer.Stop(); _timer.Dispose(); Detach(); }
    }
}