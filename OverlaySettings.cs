using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;

namespace DS2LootOverlay
{
    public enum GamepadToggleMode
    {
        Off = 0,
        L3R3 = 1,
        BackR3 = 2
    }

    public sealed class ColorPaletteConfig
    {
        public string Important { get; set; } = "#FFD54F";
        public string ImportantBg { get; set; } = "#262112";
        public string Key { get; set; } = "#FF9E40";
        public string Spells { get; set; } = "#971CFB";
        public string Rings { get; set; } = "#FF5252";
        public string Weapons { get; set; } = "#00C6FF";
        public string Armor { get; set; } = "#8B82DF";
        public string Upgrades { get; set; } = "#66BB6A";
        public string Effigy { get; set; } = "#E8C66A";
        public string BossSoul { get; set; } = "#FF944D";
        public string BossSoulBg { get; set; } = "#2B1B10";
        public string ValuableSoul { get; set; } = "#FFFFFF";
        public string Cons { get; set; } = "#888888";

        public void ResetDefaults()
        {
            Important = "#FFD54F";
            ImportantBg = "#262112";
            Key = "#FF9E40";
            Spells = "#971CFB";
            Rings = "#FF5252";
            Weapons = "#00C6FF";
            Armor = "#8B82DF";
            Upgrades = "#66BB6A";
            Effigy = "#E8C66A";
            BossSoul = "#FF944D";
            BossSoulBg = "#2B1B10";
            ValuableSoul = "#FFFFFF";
            Cons = "#888888";
        }

        public static Color Parse(string? hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            try
            {
                string clean = hex.Trim();
                if (!clean.StartsWith('#') && (clean.Length == 6 || clean.Length == 3))
                    clean = "#" + clean;
                return ColorTranslator.FromHtml(clean);
            }
            catch { return fallback; }
        }

        public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }

    public sealed class OverlaySettings
    {
        private static readonly string SettingsPath =
            Path.Combine(AppContext.BaseDirectory, "settings.json");

        private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

        // Theme & Main Window
        public AppThemeId Theme { get; set; } = AppThemeId.DrangleicGold;
        public int? MainX { get; set; }
        public int? MainY { get; set; }
        public int MainWidth { get; set; } = 1180;
        public int MainHeight { get; set; } = 720;
        public bool TopMostPin { get; set; } = false;

        // Mini-HUD (Click-Through by default so mouse gameplay never snags)
        public int? HudX { get; set; }
        public int? HudY { get; set; }
        public bool HudVisible { get; set; } = true;
        public bool HudLocked { get; set; } = true;
        public int HudOpacity { get; set; } = 84;
        public bool HudShowCounters { get; set; } = true;
        public bool HudShowAreaCard { get; set; } = true;
        public bool HudShowPinned { get; set; } = true;
        public bool HudPinsExpanded { get; set; } = true;
        public bool HudAutoRemoveCollectedPins { get; set; } = false;

        // Pinned loot items
        public int? PinnedLootId { get; set; }
        public List<int> PinnedLootIds { get; set; } = new();

        // Core toggles
        public bool RamEnabled { get; set; } = true;

        public string Sl2PreferredSlot { get; set; } = "";
        public GamepadToggleMode GamepadToggle { get; set; } = GamepadToggleMode.Off;

        // Checklist category pills
        public bool ImportantOnly { get; set; } = false;
        public bool CatKey { get; set; } = true;
        public bool CatSpells { get; set; } = true;
        public bool CatRings { get; set; } = true;
        public bool CatWeapons { get; set; } = true;
        public bool CatArmor { get; set; } = true;
        public bool CatUpgrades { get; set; } = true;
        public bool CatCons { get; set; } = false;

        // Source filters
        public bool SrcWorld { get; set; } = true;
        public bool SrcNpc { get; set; } = true;
        public bool SrcDrop { get; set; } = true;
        public bool SrcBoss { get; set; } = true;
        public bool SrcCov { get; set; } = true;

        // Other filters
        public bool ShowNgPlus { get; set; } = true;
        public bool HideDone { get; set; } = false;
        public bool HideKilledBosses { get; set; } = false;

        // Customizable checklist palette + ColorDialog custom slots
        public ColorPaletteConfig Colors { get; set; } = new();
        public bool EffigyColorMigrated { get; set; } = true;
        public bool HudLockDefaultMigrated { get; set; } = true;
        public int[] CustomColors { get; set; } = Array.Empty<int>();

        // Active run state + Undo backups
        public Dictionary<string, string> MovedNpcs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> DefeatedBossIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> BackupMovedNpcs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> BackupDefeatedBossIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public static OverlaySettings Load()
        {
            if (!File.Exists(SettingsPath))
                return new OverlaySettings();

            try
            {
                string json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<OverlaySettings>(json) ?? new OverlaySettings();
                loaded.Colors ??= new ColorPaletteConfig();
                loaded.CustomColors ??= Array.Empty<int>();
                loaded.PinnedLootIds ??= new List<int>();
                if (loaded.PinnedLootId.HasValue && !loaded.PinnedLootIds.Contains(loaded.PinnedLootId.Value))
                    loaded.PinnedLootIds.Add(loaded.PinnedLootId.Value);
                loaded.PinnedLootId = null;

                if (!json.Contains("EffigyColorMigrated", StringComparison.OrdinalIgnoreCase))
                {
                    if (loaded.Colors.Effigy.Equals("#66BB6A", StringComparison.OrdinalIgnoreCase))
                        loaded.Colors.Effigy = "#E8C66A";
                    loaded.EffigyColorMigrated = true;
                }

                if (!json.Contains("HudLockDefaultMigrated", StringComparison.OrdinalIgnoreCase))
                {
                    loaded.HudLocked = true;
                    loaded.HudLockDefaultMigrated = true;
                }

                loaded.HudOpacity = Math.Clamp(loaded.HudOpacity, 40, 98);

                loaded.MovedNpcs = new Dictionary<string, string>(
                    loaded.MovedNpcs ?? new Dictionary<string, string>(),
                    StringComparer.OrdinalIgnoreCase);
                loaded.DefeatedBossIds = new HashSet<string>(
                    loaded.DefeatedBossIds ?? new HashSet<string>(),
                    StringComparer.OrdinalIgnoreCase);
                loaded.BackupMovedNpcs = new Dictionary<string, string>(
                    loaded.BackupMovedNpcs ?? new Dictionary<string, string>(),
                    StringComparer.OrdinalIgnoreCase);
                loaded.BackupDefeatedBossIds = new HashSet<string>(
                    loaded.BackupDefeatedBossIds ?? new HashSet<string>(),
                    StringComparer.OrdinalIgnoreCase);
                return loaded;
            }
            catch { return new OverlaySettings(); }
        }

        public void Save()
        {
            try { File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, JsonOpts)); }
            catch { }
        }
    }
}