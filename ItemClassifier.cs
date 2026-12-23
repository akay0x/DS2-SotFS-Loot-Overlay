using System;
using System.Collections.Generic;
using System.Drawing;

namespace DS2LootOverlay
{
    public enum LootCategory
    {
        Key = 0,
        Spells = 1,
        Rings = 2,
        Weapons = 3,
        Armor = 4,
        Upgrades = 5,
        Cons = 6
    }

    public readonly record struct ItemClassification(
        LootCategory Category,
        bool IsImportant,
        bool IsEffigy,
        int SoulValue,
        bool IsBossSoul = false,
        bool IsNotableSpecial = false);

    public static class ItemClassifier
    {
        private static readonly HashSet<string> ImportantKeyItems = new(StringComparer.OrdinalIgnoreCase)
        {
            "Fragrant Branch of Yore",
            "Pharros' Lockstone",
            "Soul Vessel",
            "Bonfire Ascetic",
            "Soul of a Giant",
            "Aged Feather",
            "Crown of the Sunken King",
            "Crown of the Old Iron King",
            "Crown of the Ivory King",
            "King's Crown"
        };

        private static readonly HashSet<string> ImportantUpgradeItems = new(StringComparer.OrdinalIgnoreCase)
        {
            "Estus Flask Shard",
            "Sublime Bone Dust",
            "Titanite Slab",
            "Twinkling Titanite",
            "Petrified Dragon Bone",
            "Fire Seed",
            "Skeptic's Spice",
            "Simpleton's Spice"
        };

        private static readonly HashSet<string> KeyExactNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Dull Ember",
            "King's Ring",
            "Ashen Mist Heart",
            "Giant's Kinship",
            "Smelter Wedge",
            "Scorching Iron Scepter",
            "Dragon Talon",
            "Heavy Iron Key",
            "Frozen Flower",
            "Dragon Stone",
            "Dragon Head Stone",
            "Dragon Torso Stone",
            "Eternal Sanctum Key",
            "Tower Key",
            "Garrison Ward Key",
            "Rotunda Lockstone",
            "Aldia Key",
            "Antiquated Key",
            "Bastille Key",
            "Brightstone Key",
            "Fang Key",
            "Forgotten Key",
            "House Key",
            "Iron Key",
            "Key to King's Passage",
            "Key to the Embedded",
            "Lenigrast's Key",
            "Soldier Key",
            "Tseldora Den Key",
            "Undead Lockaway Key",
            "Eye of the Priestess",
            "Loyce Soul",
            "Crushed Eye Orb",
            "Ladder Miniature",
            "Champion's Tablet",
            "Petrified Egg"
        };

        private static readonly HashSet<string> NormalUpgrades = new(StringComparer.OrdinalIgnoreCase)
        {
            "Titanite Shard",
            "Large Titanite Shard",
            "Titanite Chunk",
            "Boltstone",
            "Bleed Stone",
            "Darknight Stone",
            "Faintstone",
            "Firedrake Stone",
            "Magic Stone",
            "Old Mundane Stone",
            "Palestone",
            "Poison Stone",
            "Raw Stone",
            "Dragon Scale",
            "Smooth & Silky Stone",
            "Small Smooth & Silky Stone",
            "Petrified Something"
        };

        private static readonly Dictionary<string, int> ConsumableSoulValues = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Fading Soul"] = 50,
            ["Soul of a Lost Undead"] = 200,
            ["Large Soul of a Lost Undead"] = 400,
            ["Soul of a Nameless Soldier"] = 800,
            ["Large Soul of a Nameless Soldier"] = 1_000,
            ["Soul of a Proud Knight"] = 2_000,
            ["Large Soul of a Proud Knight"] = 3_000,
            ["Soul of a Brave Warrior"] = 5_000,
            ["Large Soul of a Brave Warrior"] = 8_000,
            ["Soul of a Hero"] = 10_000,
            ["Soul of a Great Hero"] = 20_000
        };

        public static ItemClassification Classify(long gameItemId, string name, string sourceType, int tier)
        {
            string n = (name ?? "").Trim();

            if (n.Equals("Human Effigy", StringComparison.OrdinalIgnoreCase))
                return new ItemClassification(LootCategory.Cons, false, true, 0);

            if (n.Equals("Brightbug", StringComparison.OrdinalIgnoreCase))
                return new ItemClassification(LootCategory.Cons, true, false, 0);

            if (n.Equals("Divine Blessing", StringComparison.OrdinalIgnoreCase))
                return new ItemClassification(LootCategory.Cons, false, false, 0, IsNotableSpecial: true);

            if (ConsumableSoulValues.TryGetValue(n, out int soulVal))
                return new ItemClassification(LootCategory.Cons, false, false, soulVal);

            if (ImportantUpgradeItems.Contains(n))
                return new ItemClassification(LootCategory.Upgrades, true, false, 0);

            if (NormalUpgrades.Contains(n))
                return new ItemClassification(LootCategory.Upgrades, false, false, 0);

            if (ImportantKeyItems.Contains(n))
                return new ItemClassification(LootCategory.Key, true, false, 0);

            if (KeyExactNames.Contains(n) ||
                n.EndsWith(" Key", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Key to ", StringComparison.OrdinalIgnoreCase))
            {
                return new ItemClassification(LootCategory.Key, false, false, 0);
            }

            if ((gameItemId >= 1_000_000 && gameItemId < 20_000_000) ||
                (gameItemId >= 900_000_000 && gameItemId < 901_000_000))
            {
                return new ItemClassification(LootCategory.Weapons, false, false, 0);
            }

            if ((gameItemId >= 20_000_000 && gameItemId < 30_000_000) ||
                (gameItemId >= 892_000_000 && gameItemId < 893_000_000))
            {
                return new ItemClassification(LootCategory.Armor, false, false, 0);
            }

            if (gameItemId >= 31_000_000 && gameItemId < 36_000_000)
                return new ItemClassification(LootCategory.Spells, false, false, 0);

            if (gameItemId >= 40_000_000 && gameItemId < 50_000_000)
                return new ItemClassification(LootCategory.Rings, false, false, 0);

            if (n.EndsWith(" Ring", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Ring+", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Ring of ", StringComparison.OrdinalIgnoreCase))
            {
                return new ItemClassification(LootCategory.Rings, false, false, 0);
            }

            if (n.EndsWith(" Bow", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Sword", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Shield", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Axe", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Spear", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Halberd", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Staff", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Chime", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Dagger", StringComparison.OrdinalIgnoreCase))
            {
                return new ItemClassification(LootCategory.Weapons, false, false, 0);
            }

            if (n.EndsWith(" Helm", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Hood", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Hat", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Mask", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Armor", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Robe", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Robes", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Tatters", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Gloves", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Gauntlets", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Boots", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Leggings", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Trousers", StringComparison.OrdinalIgnoreCase) ||
                n.EndsWith(" Waistcloth", StringComparison.OrdinalIgnoreCase))
            {
                return new ItemClassification(LootCategory.Armor, false, false, 0);
            }

            if ((sourceType.Equals("Boss", StringComparison.OrdinalIgnoreCase) && n.Contains("Soul", StringComparison.OrdinalIgnoreCase)) ||
                n.EndsWith(" Soul", StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Soul of ", StringComparison.OrdinalIgnoreCase))
            {
                return new ItemClassification(LootCategory.Cons, false, false, 0, IsBossSoul: true);
            }

            return new ItemClassification(LootCategory.Cons, false, false, 0);
        }

        public static int GetSoulThreshold(int soulMemory, bool ramActive)
        {
            if (!ramActive || soulMemory <= 0) return 5_000;
            if (soulMemory < 40_000) return 1_000;
            if (soulMemory < 120_000) return 2_000;
            if (soulMemory < 250_000) return 5_000;
            if (soulMemory < 600_000) return 8_000;
            if (soulMemory < 1_500_000) return 10_000;
            return 20_000;
        }

        public static bool IsValuableSoul(ItemClassification cls, int soulMemory, bool ramActive) =>
            cls.SoulValue > 0 && cls.SoulValue >= GetSoulThreshold(soulMemory, ramActive);

        public static bool IsNotableCons(ItemClassification cls, int soulMemory, bool ramActive) =>
            cls.IsImportant || cls.IsEffigy || cls.IsBossSoul || cls.IsNotableSpecial || IsValuableSoul(cls, soulMemory, ramActive);

        public static string GetShortTag(ItemClassification cls) => cls.IsBossSoul ? "SOUL" : cls.Category switch
        {
            LootCategory.Key => "KEY",
            LootCategory.Spells => "SPL",
            LootCategory.Rings => "RING",
            LootCategory.Weapons => "WEP",
            LootCategory.Armor => "ARM",
            LootCategory.Upgrades => "UPG",
            _ => "CONS"
        };

        public static Color GetDisplayColor(ItemClassification cls, ColorPaletteConfig p, int soulMemory, bool ramActive)
        {
            if (cls.IsImportant) return ColorPaletteConfig.Parse(p.Important, Color.Gold);
            if (cls.IsEffigy) return ColorPaletteConfig.Parse(p.Effigy, Color.LightGreen);
            if (cls.IsBossSoul) return ColorPaletteConfig.Parse(p.BossSoul, Color.DarkOrange);
            if (cls.IsNotableSpecial) return ColorPaletteConfig.Parse(p.ValuableSoul, Color.White);
            if (IsValuableSoul(cls, soulMemory, ramActive)) return ColorPaletteConfig.Parse(p.ValuableSoul, Color.White);

            return cls.Category switch
            {
                LootCategory.Key => ColorPaletteConfig.Parse(p.Key, Color.Orange),
                LootCategory.Spells => ColorPaletteConfig.Parse(p.Spells, Color.MediumOrchid),
                LootCategory.Rings => ColorPaletteConfig.Parse(p.Rings, Color.Red),
                LootCategory.Weapons => ColorPaletteConfig.Parse(p.Weapons, Color.DeepSkyBlue),
                LootCategory.Armor => ColorPaletteConfig.Parse(p.Armor, Color.MediumPurple),
                LootCategory.Upgrades => ColorPaletteConfig.Parse(p.Upgrades, Color.MediumSeaGreen),
                _ => ColorPaletteConfig.Parse(p.Cons, Color.Gray)
            };
        }

        public static Color GetImportantBgColor(ColorPaletteConfig p) =>
            ColorPaletteConfig.Parse(p.ImportantBg, Color.FromArgb(38, 33, 18));

        public static Color GetBossSoulBgColor(ColorPaletteConfig p) =>
            ColorPaletteConfig.Parse(p.BossSoulBg, Color.FromArgb(43, 27, 16));
    }
}