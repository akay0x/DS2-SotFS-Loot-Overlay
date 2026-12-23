using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DS2LootOverlay
{
    public class ImportSummary
    {
        public int TotalItems { get; set; }
        public int TotalDrops { get; set; }
        public int TotalAreas { get; set; }
        public int MatchedIds { get; set; }
        public int UnmatchedCount { get; set; }
        public int MissingGearCount { get; set; }
        public string UnmatchedLogPath { get; set; } = "";
        public string MissingGearLogPath { get; set; } = "";
        public string AuditReportPath { get; set; } = "";
    }

    public static class DataImporter
    {
        private record ItemMeta(long GameItemId, string Category);
        private record DropDef(string AreaHint, string Enemy, string[] Items, int? OverrideTier = null);
        private record NpcLootDef(string AreaHint, string Vendor, string Note, string[] Items, int? OverrideTier = null);
        private record BossLootDef(string AreaHint, string Vendor, string Label, string[] Items);
        private record CovLootDef(string AreaHint, string Vendor, string RankLabel, string[] Items);
        private record WorldAddDef(string AreaHint, string Source, string[] Items, int? OverrideTier = null);

        private static readonly HashSet<string> IgnoredCutItems = new(StringComparer.OrdinalIgnoreCase)
        {
            "no text", "Barrel", "♥♥♥♥♥♥♥♥♥ Ultra Greatsword",
            "Pursuer's Greatsword", "Chaos Robes", "Disc Bell", "Bell of the Idol",
            "Defender Helm", "Defender Mail", "Defender's Gauntlet", "Defender's Leggings",
            "Despatcher's Hood", "Despatcher's Robes",
            "Dragonknight's Bell", "Dragonknight's Shield", "Dragonknight Boots",
            "Dragonknight Gloves", "Dragonknight Helm", "Dragonknight Robes",
            "Hollow Mage Hood", "Hollow Mage Robes", "Imperial Shield", "Inquisitor's Blade",
            "Knight's Greatsword", "Rosabeth's Dress",
            "Imported Hood", "Imported Manchettes", "Imported Trousers", "Imported Tunic",
            "Black Dragon Armor", "Black Dragon Gauntlets", "Black Dragon Helm", "Black Dragon Leggings",
            "Illusory Ring of the Guilty", "Illusory Ring of the Vengeful",
            "Illusory Ring of a Conqueror", "Illusory Ring of the Exalted",
            "Lingering Dragoncrest Ring+2", "Ring of Thorns+2"
        };

        private static readonly Dictionary<string, ItemMeta> FallbackItemIds = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Agape Ring"] = new ItemMeta(0x0280DE80, "rings"),
            ["Drakewing Ultra Greatsword"] = new ItemMeta(0x004FCDB0, "weapons"),
            ["Scorching Iron Scepter"] = new ItemMeta(0x032A3DE0, "key"),
            ["Smelter Wedge"] = new ItemMeta(0x032BC480, "key"),
            ["Soul of Nadalia, Bride of Ash"] = new ItemMeta(0x03D8CD60, "key"),
            ["Hello Carving"] = new ItemMeta(0x039AB2F0, "consumables"),
            ["Thank You Carving"] = new ItemMeta(0x039ADA00, "consumables"),
            ["I'm Sorry Carving"] = new ItemMeta(0x039B0110, "consumables"),
            ["Very Good! Carving"] = new ItemMeta(0x039B2820, "consumables")
        };

        private static readonly Dictionary<string, string> VendorAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Maughlin the Armourer"] = "Maughlin",
            ["Maughlin the Armorer"] = "Maughlin",
            ["Blacksmith Lenigrast"] = "Lenigrast",
            ["Sweet Shalquoir"] = "Shalquoir",
            ["Laddersmith Gilligan"] = "Gilligan",
            ["Stone Trader Chloanne"] = "Chloanne",
            ["Grave Warden Agdayne"] = "Agdayne",
            ["Chancellor Wellager"] = "Wellager",
            ["Cromwell the Pardoner"] = "Cromwell",
            ["Magerold of Lanafir"] = "Magerold",
            ["Merchant Hag Melentia"] = "Melentia",
            ["Steady Hand McDuff"] = "McDuff",
            ["Straid of Olaphis"] = "Straid",
            ["Weaponsmith Ornifex"] = "Ornifex",
            ["Head of Vengarl"] = "Vengarl",
            ["Lonesome Gavlan"] = "Gavlan",
            ["Felkin the Outcast"] = "Felkin",
            ["Licia of Lindeldt"] = "Licia",
            ["Rosabeth of Melfia"] = "Rosabeth",
            ["Darkdiver Grandahl"] = "Grandahl",
            ["Carhillion of the Fold"] = "Carhillion",
            ["Blue Sentinel Targray"] = "Targray",
            ["Royal Sorcerer Navlaan"] = "Navlaan"
        };

        private static readonly string[] AreaProgressionOrder =
        {
            "Things Betwixt",
            "Majula",
            "Forest of Fallen Giants",
            "Heide's Tower of Flame",
            "Cathedral of Blue",
            "No-man's Wharf",
            "The Lost Bastille",
            "Belfry Luna",
            "Sinner's Rise",
            "Huntsman's Copse",
            "Harvest Valley",
            "Earthen Peak",
            "Iron Keep",
            "Belfry Sol",
            "Grave of Saints",
            "The Gutter",
            "Black Gulch",
            "Shaded Woods",
            "Doors of Pharros",
            "Brightstone Cove Tseldora",
            "Drangleic Castle",
            "Shrine of Amana",
            "Undead Crypt",
            "Aldia's Keep",
            "Dragon Aerie",
            "Dragon Shrine",
            "Giant Memories",
            "Dark Chasm of Old",
            "Throne of Want",
            "Shulva / Dragon's Sanctum",
            "Brume Tower",
            "Memory of the Old Iron King",
            "Iron Passage",
            "Frozen Eleum Loyce",
            "Frigid Outskirts"
        };

        private static readonly string[] Tier4Keywords =
        {
            "estus flask shard",
            "sublime bone dust",
            "fragrant branch of yore",
            "soul vessel",
            "pharros' lockstone",
            "bonfire ascetic",
            "smelter wedge",
            "king's ring",
            "ashen mist heart",
            "giant's kinship",
            "frozen flower",
            "heavy iron key",
            "dragon talon",
            "soul of a giant",
            "aged feather",
            "petrified egg",
            "loyce soul",
            "skeptic's spice",
            "simpleton's spice"
        };

        private static readonly string[] Tier2Keywords =
        {
            "titanite",
            "petrified dragon bone",
            "boltstone",
            "faintstone",
            "firedrake stone",
            "darknight stone",
            "magic stone",
            "poison stone",
            "bleed stone",
            "raw stone",
            "mundane stone",
            "palestone",
            "dragon scale",
            "petrified something",
            "sunlight medal",
            "awestone"
        };

        private static readonly WorldAddDef[] SotfsWorldAdditions =
        {
            new("Things Betwixt", "Dyna & Tillo nest trade", new[] { "Channeler's Trident", "Demon's Great Hammer", "Old Whip", "White Ring" }, 3),
            new("Earthen Peak", "Mimic in storage room above Mytha fog gate", new[] { "Dark Gauntlets", "Work Hook" }, 3),
            new("The Gutter", "Mimic in wooden tower near 1st bonfire", new[] { "Dark Armor" }, 3),
            new("Brightstone Cove Tseldora", "Mimic down the well (Lower Brightstone Cove)", new[] { "Staff of Wisdom", "Dark Leggings" }, 3),
            new("Brightstone Cove Tseldora", "Dragon Memory (after Freja, inspect dragon corpse)", new[] { "Ancient Dragon Soul" }, 3),
            new("Drangleic Castle", "Free Milfanito in top elevator tower (Key to the Embedded)", new[] { "Ring of the Dead" }, 3),
            new("Aldia's Keep", "Mimic in grass left of Foregarden bonfire", new[] { "Dark Mask" }, 3),
            new("Dragon Aerie", "Gift from Emerald Herald at entrance", new[] { "Aged Feather" }, 4),
            new("Dragon Aerie", "Drop from first Guardian Dragon", new[] { "Flame Quartz Ring+2" }, 3),
            new("Dragon Shrine", "Pedestal near Dragonfang Villard", new[] { "Petrified Egg" }, 4),
            new("Shulva / Dragon's Sanctum", "[DLC1] After defeating Sinh", new[] { "Crown of the Sunken King" }, 4),
            new("Brume Tower", "[DLC2] After defeating Fume Knight", new[] { "Crown of the Old Iron King" }, 4),
            new("Frozen Eleum Loyce", "[DLC3] In the Ivory King arena after defeating him", new[] { "Crown of the Ivory King" }, 4),
            new("Frozen Eleum Loyce", "[DLC3] Mimic drop (after melting ice)", new[] { "Symbol of Avarice", "Catarina Armor" }, 3),
            new("Frozen Eleum Loyce", "[DLC3] White Covetous Demon drop (lower cave)", new[] { "Ivory Warrior Ring" }, 3)
        };

        private static readonly DropDef[] SotfsEnemyDrops =
        {
            new("Things Betwixt", "Ogre", new[] { "Stone Ring" }),
            new("Forest of Fallen Giants", "Hollow Infantry", new[] { "Foot Soldier Sword", "Infantry Axe", "Infantry Helm", "Infantry Armor", "Infantry Gloves", "Infantry Boots", "Hollow Infantry Helm", "Hollow Infantry Armor", "Hollow Infantry Gloves", "Hollow Infantry Boots" }),
            new("Forest of Fallen Giants", "Hollow Soldier", new[] { "Bastard Sword", "Iron Parma", "Hollow Soldier Shield", "Hollow Soldier Helm", "Hollow Soldier Armor", "Hollow Soldier Gauntlets", "Hollow Soldier Leggings" }),
            new("Forest of Fallen Giants", "Ironclad Soldier", new[] { "Ironclad Helm", "Ironclad Armor", "Ironclad Gauntlets", "Ironclad Leggings" }),
            new("Forest of Fallen Giants", "Royal Soldier", new[] { "Royal Soldier Helm", "Royal Soldier Armor", "Royal Soldier Gauntlets", "Royal Soldier Leggings" }),
            new("Heide's Tower of Flame", "Heide Knight", new[] { "Heide Knight Sword", "Heide Spear", "Heide Lance", "Heide Greatlance", "Heide Knight Greathelm", "Heide Knight Iron Mask", "Heide Knight Chainmail", "Heide Knight Gauntlets", "Heide Knight Leggings" }),
            new("Heide's Tower of Flame", "Old Knight", new[] { "Old Knight Hammer", "Old Knight Halberd", "Old Knight Pike", "Old Knight Greatsword", "Old Knight Ultra Greatsword", "Old Knight's Shield", "Old Knight Greatshield", "Old Knight Helm", "Old Knight Armor", "Old Knight Gauntlets", "Old Knight Leggings" }),
            new("Heide's Tower of Flame", "Guardian Dragon", new[] { "Watchdragon Parma" }),
            new("No-man's Wharf", "Varangian Sailor", new[] { "Varangian Sword", "Varangian Shield", "Varangian Helm", "Varangian Armor", "Varangian Cuffs", "Varangian Leggings", "Sea Bow" }),
            new("No-man's Wharf", "Suspicious Shadow", new[] { "Shadow Dagger", "Shadow Claws", "Malformed Claws", "Shadow Mask", "Shadow Top", "Shadow Gauntlets", "Shadow Leggings" }),
            new("The Lost Bastille", "Royal Swordsman", new[] { "Royal Greatsword", "Royal Swordsman Helm", "Royal Swordsman Armor", "Royal Swordsman Gloves", "Royal Swordsman Leggings" }),
            new("The Lost Bastille", "Undead Jailer", new[] { "Prisoner's Hood", "Prisoner's Tatters", "Prisoner's Gloves", "Prisoner's Waistcloth" }),
            new("Belfry Luna", "Bell Keeper", new[] { "Bell Keeper Shield", "Bell Keeper Bow" }),
            new("Sinner's Rise", "Enhanced Undead", new[] { "Malformed Skull" }),
            new("Huntsman's Copse", "Artificial Undead", new[] { "Full Moon Sickle" }),
            new("Huntsman's Copse", "Torturer", new[] { "Bloodied Whip" }),
            new("Huntsman's Copse", "Undead Laborer", new[] { "Blood-Stained Skirt" }),
            new("Huntsman's Copse", "Rogue", new[] { "Thief Dagger", "Rogue Hood", "Rogue Armor", "Rogue Gauntlets", "Rogue Leggings" }),
            new("Huntsman's Copse", "Necromancer", new[] { "Lizard Staff", "Black Hollow Mage Hood", "Black Hollow Mage Robe" }),
            new("Harvest Valley", "Undead Steelworker", new[] { "Great Machete" }),
            new("Harvest Valley", "Mounted Overseer", new[] { "Sunlight Medal" }, 2),
            new("Harvest Valley", "Desert Sorceress", new[] { "Desert Sorceress Hood", "Desert Sorceress Top", "Desert Sorceress Gloves", "Desert Sorceress Skirt", "Lingering Dragoncrest Ring+1" }),
            new("Earthen Peak", "Desert Sorceress", new[] { "Desert Sorceress Hood", "Desert Sorceress Top", "Desert Sorceress Gloves", "Desert Sorceress Skirt", "Lingering Dragoncrest Ring+1" }),
            new("Earthen Peak", "Manikin", new[] { "Manikin Sabre", "Manikin Claws", "Manikin Knife", "Manikin Shield", "Manikin Mask", "Manikin Top", "Manikin Gloves", "Manikin Boots" }),
            new("Earthen Peak", "Grave Warden", new[] { "Silverblack Spear", "Silverblack Sickle", "Silverblack Shield", "Grave Warden Mask", "Grave Warden Top", "Grave Warden Cuffs", "Grave Warden Bottoms" }),
            new("Iron Keep", "Alonne Knight", new[] { "Blacksteel Katana", "Alonne Knight Helm", "Alonne Knight Armor", "Alonne Knight Gauntlets", "Alonne Knight Leggings" }),
            new("Iron Keep", "Alonne Knight Captain", new[] { "Alonne Greatbow", "Alonne Captain Helm", "Alonne Captain Armor" }),
            new("Iron Keep", "Ironclad Soldier", new[] { "Old Ironclad Helm", "Old Ironclad Armor", "Old Ironclad Gauntlets", "Old Ironclad Leggings" }),
            new("Belfry Sol", "Mad Warrior", new[] { "Berserker Blade", "Mad Warrior Mask", "Mad Warrior Armor", "Mad Warrior Gauntlets", "Mad Warrior Leggings" }),
            new("Belfry Sol", "Black Witch Phantom", new[] { "Black Witch Domino Mask", "Black Witch Veil" }),
            new("Belfry Sol", "Bell Keeper", new[] { "Bell Keeper Shield", "Bell Keeper Bow" }),
            new("Grave of Saints", "Rhoy the Explorer", new[] { "Ring of Thorns", "Awestone" }),
            new("Grave of Saints", "Rat", new[] { "Rat Tail" }, 1),
            new("Grave of Saints", "Pit Dark Spirit [NG+]", new[] { "Dingy Hood", "Dingy Robe", "Dingy Cuffs" }),
            new("Shaded Woods", "Lion Clan Warrior", new[] { "Lion Greataxe", "Lion Clan Shield", "Lion Warrior Helm", "Lion Warrior Cape", "Lion Warrior Cuffs", "Lion Warrior Skirt" }),
            new("Shaded Woods", "Golden Lion Warrior", new[] { "Red Lion Warrior Cape" }),
            new("Shaded Woods", "Falconer", new[] { "Sunlight Medal", "Golden Falcon Shield", "Falconer Helm", "Falconer Armor", "Falconer Gloves", "Falconer Boots" }),
            new("Shaded Woods", "Basilisk", new[] { "Faintstone", "Boltstone", "Firedrake Stone", "Darknight Stone", "Poison Stone", "Bleed Stone", "Raw Stone", "Magic Stone", "Old Mundane Stone", "Palestone" }, 2),
            new("Doors of Pharros", "Gyrm Warrior", new[] { "Gyrm Axe", "Gyrm Greataxe", "Gyrm Great Hammer", "Gyrm Greatshield", "Gyrm Warrior Helm", "Gyrm Warrior Greathelm", "Gyrm Warrior Armor", "Gyrm Warrior Gloves", "Gyrm Warrior Boots", "Titanite Chunk", "Large Titanite Shard" }),
            new("Doors of Pharros", "Gyrm", new[] { "Gyrm Helm", "Gyrm Armor", "Gyrm Gloves", "Gyrm Boots" }),
            new("Doors of Pharros", "Primal Knight", new[] { "Mastodon Halberd", "Mastodon Greatsword", "Mastodon Greatshield", "Rusted Mastodon Helm", "Rusted Mastodon Armor", "Rusted Mastodon Gauntlets", "Rusted Mastodon Leggings" }),
            new("Doors of Pharros", "Rat", new[] { "Rat Tail" }, 1),
            new("Brightstone Cove Tseldora", "Hollow Peasant", new[] { "Peasant Hat", "Peasant Attire", "Peasant Long Gloves", "Peasant Trousers" }),
            new("Brightstone Cove Tseldora", "Parasite Spider-Host", new[] { "Tseldora Cap", "Tseldora Robe", "Tseldora Manchettes", "Tseldora Trousers" }),
            new("Brightstone Cove Tseldora", "Hollow Priest", new[] { "Bat Staff", "White Hollow Mage Hood", "White Hollow Mage Robe" }),
            new("Brightstone Cove Tseldora", "Falconer", new[] { "Sunlight Medal" }, 2),
            new("Black Gulch", "Coal Tar", new[] { "Titanite Chunk", "Large Titanite Shard" }, 2),
            new("Drangleic Castle", "Ruin Sentinel", new[] { "Ruin Helm", "Ruin Armor", "Ruin Gauntlets", "Ruin Leggings" }),
            new("Drangleic Castle", "Syan Soldier", new[] { "Syan's Halberd", "Syan's Helm", "Syan's Armor", "Syan's Gauntlets", "Syan's Leggings" }),
            new("Drangleic Castle", "Stone Soldier", new[] { "Stone Twinblade", "Stone Soldier Spear", "Stone Parma", "Titanite Slab" }),
            new("Drangleic Castle", "Stone Horse Knight", new[] { "Llewellyn Shield" }),
            new("Drangleic Castle", "Primal Knight", new[] { "Mastodon Helm", "Mastodon Armor", "Mastodon Gauntlets", "Mastodon Leggings" }),
            new("Shrine of Amana", "Amana Priestess", new[] { "Staff of Amana", "Twinkling Titanite" }),
            new("Shrine of Amana", "Archdrake Pilgrim", new[] { "Archdrake Mace", "Archdrake Staff", "Archdrake Chime", "Archdrake Shield", "Slumbering Dragon Shield", "Archdrake Helm", "Archdrake Robes", "Archdrake Gloves", "Archdrake Boots", "Twinkling Titanite" }),
            new("Shrine of Amana", "Prowling Magus", new[] { "Warlock Mask", "Cursed Bone Shield" }),
            new("Undead Crypt", "Leydia Pyromancer", new[] { "Blue Flame", "Magic Shield", "Leydia Black Hood", "Leydia Black Robe", "Leydia Gauntlets" }),
            new("Undead Crypt", "Leydia Witch", new[] { "Black Witch's Staff", "Dark Quartz Ring+2", "Leydia White Hood", "Leydia White Robe", "Leydia Gauntlets" }),
            new("Undead Crypt", "Imperious Knight", new[] { "Orma's Greatshield", "Reeve's Greatshield", "Imperious Helm", "Imperious Armor", "Imperious Gloves", "Imperious Leggings", "Petrified Dragon Bone" }),
            new("Undead Crypt", "Insolent Spirit", new[] { "Shield of the Insolent", "Insolent Helm", "Insolent Armor", "Insolent Gloves", "Insolent Boots" }),
            new("Aldia's Keep", "Dragon Acolyte", new[] { "Aldia Hammer", "Bone Shield", "Dragon Acolyte Mask", "Dragon Acolyte Robe", "Dragon Acolyte Gloves", "Dragon Acolyte Boots", "Petrified Dragon Bone" }),
            new("Aldia's Keep", "Giant Basilisk", new[] { "Dragon Sage Hood" }),
            new("Aldia's Keep", "Aslatiel of Mirrah", new[] { "Old Mirrah Greatsword" }),
            new("Aldia's Keep", "Warlock", new[] { "Warlock Mask", "Cursed Bone Shield" }),
            new("Aldia's Keep", "Painting Guardian Phantom [NG+]", new[] { "Monastery Scimitar", "Monastery Headcloth", "Monastery Longshirt", "Monastery Long Gloves", "Monastery Skirt" }),
            new("Dragon Shrine", "Drakekeeper", new[] { "Drakekeeper's Sword", "Drakekeeper's Greataxe", "Drakekeeper's Great Hammer", "Drakekeeper's Warpick", "Drakekeeper's Ultra Greatsword", "Drakekeeper's Shield", "Drakekeeper's Greatshield", "Greatshield of Glory", "Drakekeeper Helm", "Drakekeeper Armor", "Drakekeeper Gauntlets", "Drakekeeper Boots" }),
            new("Dragon Shrine", "Dragon Knight", new[] { "Black Dragon Sword", "Black Dragon Greataxe", "Black Dragon Warpick", "Black Dragon Shield", "Dragon Scale" }),
            new("Shulva / Dragon's Sanctum", "Sanctum Soldier", new[] { "Sanctum Mace", "Sanctum Soldier Gauntlet" }),
            new("Shulva / Dragon's Sanctum", "Sanctum Knight", new[] { "Sanctum Crossbow", "Sanctum Repeating Crossbow", "Sanctum Knight Helm", "Sanctum Knight Armor", "Sanctum Knight Gauntlets", "Sanctum Knight Leggings" }),
            new("Shulva / Dragon's Sanctum", "Sanctum Priestess", new[] { "Sanctum Priestess Tiara" }),
            new("Brume Tower", "Ashen Warrior", new[] { "Ashen Warrior Sword" }),
            new("Brume Tower", "Possessed Armor", new[] { "Possessed Armor Sword", "Possessed Armor Greatbow" }),
            new("Brume Tower", "Fume Sorcerer", new[] { "Blue Dagger", "Umbral Dagger", "Fume Sorcerer Mask", "Fume Sorcerer Robes", "Fume Sorcerer Gloves", "Fume Sorcerer Boots" }),
            new("Brume Tower", "Iron Warrior", new[] { "Smelter Hammer", "Minotaur Helm" }),
            new("Frozen Eleum Loyce", "Rampart Golem", new[] { "Ice Rapier", "Rampart Golem Lance", "Rampart Golem Shield", "Rampart Golem Helm", "Rampart Golem Armor", "Rampart Golem Gauntlets", "Rampart Golem Leggings" }),
            new("Frozen Eleum Loyce", "Retainer", new[] { "Retainer's Short Sword", "Retainer Staff", "Retainer Robe" }),
            new("Frozen Eleum Loyce", "Charred Loyce Knight", new[] { "Loyce Soul", "Charred Loyce Greatsword", "Charred Loyce Shield", "Charred Loyce Helm", "Charred Loyce Armor", "Charred Loyce Gauntlets", "Charred Loyce Leggings" })
        };

        private static readonly NpcLootDef[] SotfsNpcLoot =
        {
            new("Things Betwixt", "Milibeth", "Gift after killing Ogres", new[] { "Handmaid's Ladle" }),
            new("Majula", "Maughlin", "Armor shop (after spending)", new[] { "Elite Knight Helm", "Elite Knight Armor", "Elite Knight Gloves", "Elite Knight Leggings", "Alva Helm", "Alva Armor", "Alva Gauntlets", "Alva Leggings" }),
            new("Majula", "Maughlin", "Armor shop [NG+2/3]", new[] { "Moon Butterfly Hat", "Moon Butterfly Wings", "Moon Butterfly Cuffs", "Moon Butterfly Skirt" }),
            new("Majula", "Lenigrast", "Gift after spending 8k", new[] { "Blacksmith's Hammer" }),
            new("Majula", "Cale", "Mansion map flames gift", new[] { "Cale's Helm", "Cale's Leather Armor", "Cale's Shoes" }),
            new("Majula", "Saulden", "4 NPCs in Majula / 100 deaths gift", new[] { "Soul Vessel", "Ring of Steel Protection" }),
            new("Forest of Fallen Giants", "Melentia", "Spend 10k gift", new[] { "Covetous Silver Serpent Ring+1" }),
            new("Forest of Fallen Giants", "Pate", "Gift after escaping gate trap", new[] { "White Sign Soapstone" }),
            new("Heide's Tower of Flame", "Licia", "30 Faith gift / Crushed Eye Orb in Majula", new[] { "Saint's Hood", "Saint's Dress", "Saint's Long Gloves", "Saint's Trousers", "Idol's Chime", "Soothing Sunlight" }),
            new("Cathedral of Blue", "Targray", "Blue Sentinels shop & Rank 3 / Kill", new[] { "Morning Star", "Halberd", "Emit Force", "Heavenly Thunder", "Boltstone", "Blue Knight's Halberd", "Targray's Helm", "Targray's Armor", "Targray's Manifers", "Targray's Leggings" }),
            new("No-man's Wharf", "Gavlan", "Poison shop", new[] { "Poison Moss", "Rotten Pine Resin", "Poison Throwing Knife", "Poison Arrow" }, 1),
            new("No-man's Wharf", "Gavlan", "Spend 16k gift", new[] { "Gyrm Greataxe" }),
            new("No-man's Wharf", "Carhillion", "Sorcery shop & 30 INT gift", new[]
            {
                "Soul Arrow", "Great Soul Arrow", "Heavy Soul Arrow", "Great Heavy Soul Arrow",
                "Shockwave", "Yearn", "Magic Weapon", "Soul Spear Barrage",
                "Sorcerer's Staff", "Spell Quartz Ring", "Clear Bluestone Ring",
                "Simpleton's Spice", "Northern Ritual Band+1"
            }),
            new("The Lost Bastille", "McDuff", "Spend 14k on infusions/upgrades gift", new[] { "Titanite Slab" }),
            new("The Lost Bastille", "Straid", "4 boss trades / Forlorn kills", new[] { "Black Hood", "Black Robes", "Black Gloves", "Black Boots", "Hood of the Forlorn", "Armor of the Forlorn", "Gauntlets of the Forlorn", "Leggings of the Forlorn", "Greatsword of the Forlorn", "Scythe of the Forlorn" }),
            new("Huntsman's Copse", "Felkin", "Hex shop & 20/20 gift", new[]
            {
                "Dark Orb", "Dark Weapon", "Resonant Soul", "Great Resonant Soul",
                "Resonant Flesh", "Resonant Weapon", "Magic Barrier",
                "Sunset Staff", "Archdrake Staff", "Archdrake Chime",
                "Chaos Rapier", "Chaos Shield", "Ring of Life Protection",
                "Hexer's Hood", "Hexer's Robes", "Hexer's Gloves", "Hexer's Boots"
            }),
            new("Huntsman's Copse", "Titchy Gren", "Covenant shop / Boss armor / Kill", new[]
            {
                "Great Scythe", "Priest's Chime", "Firestorm", "Great Combustion", "Fire Whip",
                "Delicate String", "Red Sign Soapstone", "Scythe of Nahr Alma",
                "Executioner Helm", "Executioner Armor", "Executioner Gauntlets", "Executioner Leggings",
                "Bone Crown", "Bone King Robe", "Bone King Cuffs", "Bone King Skirt",
                "Nahr Alma Hood", "Nahr Alma Robes"
            }),
            new("Harvest Valley", "Chloanne", "Spend 20k gift", new[] { "Twinkling Titanite" }),
            new("Earthen Peak", "Gilligan", "12k ladder gift (in Majula)", new[] { "Melu Scimitar" }),
            new("Earthen Peak", "Pate", "Questline reward (summon for Last Giant)", new[] { "Pate's Spear", "Pate's Shield", "Pate's Helm", "Pate's Armor", "Pate's Gloves", "Pate's Trousers" }),
            new("Earthen Peak", "Lucatiel", "3rd talk gift", new[] { "Ring of Steel Protection+1" }),
            new("Iron Keep", "Magerold", "Spend 10k gift", new[] { "Covetous Gold Serpent Ring+1" }),
            new("Shaded Woods", "Grandahl", "Dark shop & Rank 3 chime", new[] { "Cast Light", "Dark Orb", "Dark Hail", "Darkstorm", "Profound Still", "Dragon Chime", "Bonfire Ascetic" }),
            new("Shaded Woods", "Vengarl", "Questline reward", new[] { "Vengarl's Helm", "Vengarl's Armor", "Vengarl's Gloves", "Vengarl's Boots" }),
            new("Shaded Woods", "Tark", "Gift after defeating Freja", new[] { "Second Dragon Ring", "Black Scorpion Stinger" }),
            new("Brightstone Cove Tseldora", "Ornifex", "Sorcery & Weapon shop", new[] { "Homing Soul Arrow", "Homing Soulmass", "Fall Control", "Murakumo", "Twinblade", "Partizan", "Composite Bow", "Heavy Crossbow" }),
            new("Brightstone Cove Tseldora", "Cromwell", "35 Faith gift", new[] { "Ring of Resistance" }),
            new("Brightstone Cove Tseldora", "Creighton", "Questline reward (help vs Pate)", new[] { "Creighton's Steel Mask", "Creighton's Chainmail", "Creighton's Chain Gloves", "Creighton's Chain Leggings" }),
            new("Drangleic Castle", "Wellager", "Gift after Giant Lord", new[] { "Espada Ropera", "Royal Dirk", "Llewellyn Armor", "Llewellyn Gloves", "Llewellyn Shoes" }),
            new("Undead Crypt", "Agdayne", "Gift after King's Ring", new[] { "Darkdrift", "Agdayne's Black Robe", "Agdayne's Cuffs", "Agdayne's Kilt" }),
            new("Aldia's Keep", "Lucatiel", "Quest end reward (3 boss survivals)", new[] { "Mirrah Greatsword", "Lucatiel's Mask", "Lucatiel's Vest", "Lucatiel's Gloves", "Lucatiel's Trousers" }),
            new("Aldia's Keep", "Navlaan", "Assassination quest", new[] { "Forbidden Sun", "Unleash Magic", "Chaos Hood", "Chaos Robe", "Chaos Gloves", "Chaos Boots" }),
            new("Aldia's Keep", "Navlaan", "Shop & quest reward", new[] { "Dispelling Ring", "Thunder Quartz Ring+2", "Black Witch Hat", "Black Witch Robe", "Black Witch Gloves", "Black Witch Trousers", "Astrologist's Robe", "Astrologist's Gauntlets", "Astrologist's Bottoms", "Moon Hat" }),
            new("Giant Memories", "Captain Drummond", "Memory of Vammar gift", new[] { "Drangleic Helm" }),
            new("Giant Memories", "Benhart", "Memory of Orro reward (3 boss survivals)", new[] { "Bluemoon Greatsword", "Benhart's Parma", "Benhart's Knight Helm", "Benhart's Armor", "Benhart's Gauntlets", "Benhart's Boots" }),
            new("Frozen Eleum Loyce", "Alsanna", "5/15/35/50 Loyce Souls rewards", new[] { "Loyce Gauntlets", "Loyce Leggings", "Loyce Armor", "Loyce Helm", "Soul of Alsanna, Silent Oracle" })
        };

        private static readonly BossLootDef[] SotfsBossTrades =
        {
            new("Forest of Fallen Giants", "Straid", "Last Giant", new[] { "Giant Stone Axe" }),
            new("Forest of Fallen Giants", "Straid", "Pursuer", new[] { "Pursuer's Ultra Greatsword", "Pursuer's Greatshield" }),
            new("Heide's Tower of Flame", "Straid", "Dragonrider", new[] { "Dragonrider's Halberd", "Dragonrider Twinblade", "Dragonrider Bow", "Dragonrider Greatshield" }),
            new("Cathedral of Blue", "Ornifex", "Old Dragonslayer", new[] { "Dragonslayer Spear" }),
            new("No-man's Wharf", "Straid", "Flexile Sentry", new[] { "Warped Sword", "Arced Sword", "Barbed Club" }),
            new("The Lost Bastille", "Straid", "Ruin Sentinels", new[] { "Heavy Homing Soul Arrow" }),
            new("Belfry Luna", "Straid", "Belfry Gargoyles", new[] { "Gargoyle Bident" }),
            new("Sinner's Rise", "Ornifex", "Lost Sinner", new[] { "Lost Sinner's Sword" }),
            new("Sinner's Rise", "Straid", "Old Witch Soul [NG+]", new[] { "Flame Weapon" }),
            new("Sinner's Rise", "Ornifex", "Old Witch Soul [NG+]", new[] { "Chaos Blade" }),
            new("Huntsman's Copse", "Straid", "Skeleton Lords", new[] { "Roaring Halberd" }),
            new("Huntsman's Copse", "Straid", "Executioner's Chariot", new[] { "Chariot Lance", "Shield Crossbow" }),
            new("Earthen Peak", "Straid", "Covetous Demon", new[] { "Bone Scythe" }),
            new("Earthen Peak", "Straid", "Mytha, Baneful Queen", new[] { "Mytha's Bent Blade" }),
            new("Iron Keep", "Straid", "Smelter Demon", new[] { "Smelter Sword" }),
            new("Iron Keep", "Boss Drop", "Pursuer (Smelter Arena)", new[] { "Ring of Blades+1" }),
            new("Iron Keep", "Ornifex", "Old Iron King", new[] { "Iron King Hammer" }),
            new("Iron Keep", "Straid", "Old King Soul [NG+]", new[] { "Blinding Bolt" }),
            new("Iron Keep", "Ornifex", "Old King Soul [NG+]", new[] { "Dragonslayer Greatbow" }),
            new("Grave of Saints", "Straid", "Royal Rat Vanguard", new[] { "Toxic Mist" }),
            new("Doors of Pharros", "Straid", "Royal Rat Authority", new[] { "Acid Surge" }),
            new("Black Gulch", "Ornifex", "The Rotten", new[] { "Butcher's Knife" }),
            new("Black Gulch", "Straid", "Old Dead One Soul [NG+]", new[] { "Numbness" }),
            new("Black Gulch", "Ornifex", "Old Dead One Soul [NG+]", new[] { "Crypt Blacksword" }),
            new("Shaded Woods", "Straid", "Scorpioness Najka", new[] { "Soul Shower" }),
            new("Brightstone Cove Tseldora", "Ornifex", "Duke's Dear Freja", new[] { "Spider's Silk", "Spider Fang" }),
            new("Brightstone Cove Tseldora", "Straid", "Old Paledrake Soul [NG+]", new[] { "Crystal Soul Spear" }),
            new("Brightstone Cove Tseldora", "Ornifex", "Old Paledrake Soul [NG+]", new[] { "Moonlight Greatsword" }),
            new("Brightstone Cove Tseldora", "Ornifex", "Ancient Dragon Soul (Dragon Memory)", new[] { "Curved Dragon Greatsword" }),
            new("Drangleic Castle", "Ornifex", "Looking Glass Knight", new[] { "Thorned Greatsword", "King's Mirror" }),
            new("Drangleic Castle", "Boss Drop", "Twin Pursuers [NG+]", new[] { "Ring of Blades+2" }),
            new("Shrine of Amana", "Straid", "Demon of Song", new[] { "Spotted Whip" }),
            new("Undead Crypt", "Ornifex", "Velstadt", new[] { "Sacred Chime Hammer" }),
            new("Undead Crypt", "Straid", "Velstadt", new[] { "Sacred Oath" }),
            new("Undead Crypt", "Ornifex", "Vendrick", new[] { "Ruler's Sword", "King's Ultra Greatsword", "King's Shield" }),
            new("Aldia's Keep", "Ornifex", "Guardian Dragon", new[] { "Spitfire Spear", "Drakewing Ultra Greatsword" }),
            new("Giant Memories", "Straid", "Giant Lord", new[] { "Repel" }),
            new("Dark Chasm of Old", "Straid", "Darklurker", new[] { "Lifedrain Patch" }),
            new("Throne of Want", "Ornifex", "Throne Watcher", new[] { "Watcher Greatsword", "Watcher's Shield" }),
            new("Throne of Want", "Boss Armor", "Throne Watcher (Maughlin)", new[] { "Throne Watcher Helm", "Throne Watcher Armor", "Throne Watcher Gauntlets", "Throne Watcher Leggings" }),
            new("Throne of Want", "Ornifex", "Throne Defender", new[] { "Defender Greatsword", "Defender's Shield" }),
            new("Throne of Want", "Boss Armor", "Throne Defender (Maughlin)", new[] { "Throne Defender Helm", "Throne Defender Armor", "Throne Defender Gauntlets", "Throne Defender Leggings" }),
            new("Throne of Want", "Ornifex", "Nashandra", new[] { "Scythe of Want", "Bow of Want", "Chime of Want" }),
            new("Shulva / Dragon's Sanctum", "Ornifex", "Elana (DLC1)", new[] { "Wrathful Axe" }),
            new("Shulva / Dragon's Sanctum", "Ornifex", "Sinh (DLC1)", new[] { "Yorgh's Spear" }),
            new("Iron Passage", "Ornifex", "Blue Smelter Demon (DLC2)", new[] { "Aged Smelter Sword" }),
            new("Brume Tower", "Ornifex", "Fume Knight (DLC2)", new[] { "Fume Sword", "Fume Ultra Greatsword" }),
            new("Brume Tower", "Boss Armor", "Fume Knight (Magerold)", new[] { "Raime's Helm", "Raime's Armor", "Raime's Gauntlets", "Raime's Leggings" }),
            new("Memory of the Old Iron King", "Ornifex", "Sir Alonne (DLC2)", new[] { "Bewitched Alonne Sword" }),
            new("Memory of the Old Iron King", "Boss Armor", "Sir Alonne (Magerold)", new[] { "Alonne's Helm", "Alonne's Armor", "Alonne's Gauntlets", "Alonne's Leggings" }),
            new("Brume Tower", "Straid", "Nadalia (DLC2)", new[] { "Outcry" }),
            new("Brume Tower", "Ornifex", "Nadalia (DLC2)", new[] { "Chime of Screams" }),
            new("Frozen Eleum Loyce", "Ornifex", "Aava (DLC3)", new[] { "Ivory Straight Sword" }),
            new("Frozen Eleum Loyce", "Ornifex", "Burnt Ivory King (DLC3)", new[] { "Ivory King Ultra Greatsword" }),
            new("Frozen Eleum Loyce", "Ornifex", "Soul of Alsanna (DLC3)", new[] { "Eleum Loyce" }),
            new("Frozen Eleum Loyce", "Boss Armor", "Ivory King (Maughlin, 50 Loyce Souls)", new[] { "Ivory King Helm", "Ivory King Armor", "Ivory King Gauntlets", "Ivory King Leggings" }),
            new("Frigid Outskirts", "Ornifex", "Lud & Zallen (DLC3)", new[] { "Loyce Greatsword", "Loyce Shield" })
        };

        private static readonly CovLootDef[] SotfsCovenantRewards =
        {
            new("Majula", "Way of Blue", "Join", new[] { "Blue Seal" }),
            new("Majula", "Way of Blue", "Rank 1", new[] { "Bloodbite Ring" }),
            new("Majula", "Way of Blue", "Rank 2", new[] { "Hush" }),
            new("Majula", "Way of Blue", "Rank 3", new[] { "Blue Tearstone Ring" }),

            new("Majula", "Company of Champions", "Join", new[] { "Champion's Tablet" }),
            new("Majula", "Company of Champions", "Rank 1", new[] { "Great Magic Weapon" }),
            new("Majula", "Company of Champions", "Rank 2", new[] { "First Dragon Ring" }),
            new("Majula", "Company of Champions", "Rank 3", new[] { "Vanquisher's Seal" }),

            new("Cathedral of Blue", "Blue Sentinels", "Join", new[] { "Guardian's Seal" }),
            new("Cathedral of Blue", "Blue Sentinels", "Rank 1", new[] { "Spirit Tree Shield" }),
            new("Cathedral of Blue", "Blue Sentinels", "Rank 2", new[] { "Wrath of the Gods" }),
            new("Cathedral of Blue", "Blue Sentinels", "Rank 3", new[] { "Bountiful Sunlight" }),

            new("Huntsman's Copse", "Brotherhood of Blood", "Join", new[] { "Crest of Blood" }),
            new("Huntsman's Copse", "Brotherhood of Blood", "Rank 1", new[] { "Curved Twinblade" }),
            new("Huntsman's Copse", "Brotherhood of Blood", "Rank 2", new[] { "Crescent Sickle" }),
            new("Huntsman's Copse", "Brotherhood of Blood", "Rank 3", new[] { "Great Chaos Fireball" }),

            new("Harvest Valley", "Heirs of the Sun", "Join", new[] { "Sun Seal" }),
            new("Harvest Valley", "Heirs of the Sun", "Rank 1", new[] { "Sunlight Parma" }),
            new("Harvest Valley", "Heirs of the Sun", "Rank 2", new[] { "Sun Sword" }),
            new("Harvest Valley", "Heirs of the Sun", "Rank 3", new[] { "Sunlight Spear" }),

            new("Belfry Luna", "Bell Keepers", "Join", new[] { "Bell Keeper's Seal" }),
            new("Belfry Luna", "Bell Keepers", "Rank 1", new[] { "Titanite Slab" }),
            new("Belfry Luna", "Bell Keepers", "Rank 2", new[] { "Hidden Weapon" }),
            new("Belfry Luna", "Bell Keepers", "Rank 3", new[] { "Bell Keeper Helmet", "Bell Keeper Bellyband", "Bell Keeper Cuffs", "Bell Keeper Trousers" }),

            new("Doors of Pharros", "Rat King", "Join", new[] { "Crest of the Rat" }),
            new("Doors of Pharros", "Rat King", "Rank 1", new[] { "Small Smooth & Silky Stone" }),
            new("Doors of Pharros", "Rat King", "Rank 2", new[] { "Smooth & Silky Stone" }),
            new("Doors of Pharros", "Rat King", "Rank 3", new[] { "Slumbering Dragoncrest Ring" }),

            new("Shaded Woods", "Pilgrims of Dark", "Join", new[] { "Abyss Seal" }),
            new("Shaded Woods", "Pilgrims of Dark", "Rank 1", new[] { "Resonant Soul" }),
            new("Shaded Woods", "Pilgrims of Dark", "Rank 2", new[] { "Great Resonant Soul" }),
            new("Shaded Woods", "Pilgrims of Dark", "Rank 3", new[] { "Climax", "Xanthous Crown", "Xanthous Overcoat", "Xanthous Gloves", "Xanthous Waistcloth" }),

            new("Iron Keep", "Dragon Remnants", "Join", new[] { "Ancient Dragon Seal", "Dragon Eye" }),
            new("Iron Keep", "Dragon Remnants", "Rank 1", new[] { "Dragon Head Stone" }),
            new("Iron Keep", "Dragon Remnants", "Rank 2", new[] { "Dragon Torso Stone" }),
            new("Iron Keep", "Dragon Remnants", "Rank 3", new[] { "Black Dragon Greatsword" })
        };

        public static ImportSummary ImportSotfsData(string locationsPyPath, string alfizariJsonFolder, string outputJsonPath)
        {
            var itemCatalog = LoadAlfizariCatalog(alfizariJsonFolder);
            var lootList = new List<LootSeedEntry>();
            var unmatchedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] lines = File.ReadAllLines(locationsPyPath);
            bool inLocationTable = false;
            string currentArea = "";

            foreach (string rawLine in lines)
            {
                string line = StripPythonComment(rawLine).Trim();
                if (string.IsNullOrEmpty(line)) continue;

                if (!inLocationTable)
                {
                    if (line.StartsWith("location_table") && line.Contains('{'))
                        inLocationTable = true;
                    continue;
                }

                if (rawLine.StartsWith("}"))
                    break;

                if (IsAreaHeader(line, out string parsedArea))
                {
                    currentArea = CanonicalizeArea(parsedArea);
                    continue;
                }

                if (string.IsNullOrEmpty(currentArea) || !line.StartsWith("LocationData("))
                    continue;

                int openIdx = line.IndexOf('(');
                int closeIdx = line.LastIndexOf(')');
                if (openIdx < 0 || closeIdx <= openIdx) continue;

                string inner = line.Substring(openIdx + 1, closeIdx - openIdx - 1);
                var args = SplitTopLevelArgs(inner);
                if (args.Count < 3) continue;

                string codeArg = args[0].Trim();
                string descArg = Unquote(args[1].Trim());
                string itemsArg = args[2].Trim();

                if (codeArg == "None" || itemsArg == "None" || !itemsArg.StartsWith("["))
                    continue;

                bool isVanillaOnly = false;
                bool isEvent = false;
                bool isShop = false;
                bool isNgPlus = false;

                for (int i = 3; i < args.Count; i++)
                {
                    string kw = args[i].Replace(" ", "");
                    if (kw == "vanilla=True") isVanillaOnly = true;
                    else if (kw == "event=True") isEvent = true;
                    else if (kw == "shop=True") isShop = true;
                    else if (kw == "ngp=True") isNgPlus = true;
                }

                if (isVanillaOnly || isEvent)
                    continue;

                string rawVendor = isShop ? ExtractVendorFromDesc(descArg) : "";
                string vendor = NormalizeVendor(rawVendor);
                bool isBossUnlock = isShop && IsBossUnlockShop(descArg, vendor);
                bool isBossDrop = !isShop && IsBossDropDesc(descArg);

                string sourceType;
                string cleanSource;
                string finalVendor;

                if (isBossUnlock)
                {
                    sourceType = "Boss";
                    finalVendor = vendor == "Maughlin" ? "Boss Armor" : "Boss Unlock";
                    string tag = vendor == "Maughlin" ? "[BOSS-ARMOR]" : "[BOSS-UNLOCK]";
                    cleanSource = isNgPlus ? $"[NG+] {tag} {descArg.Trim()}" : $"{tag} {descArg.Trim()}";
                }
                else if (isBossDrop)
                {
                    sourceType = "Boss";
                    finalVendor = "Boss Drop";
                    string stripped = StripLeadingBracketTag(descArg);
                    cleanSource = isNgPlus ? $"[NG+] [BOSS-DROP] {stripped}" : $"[BOSS-DROP] {stripped}";
                }
                else if (isShop)
                {
                    sourceType = "NPC";
                    finalVendor = vendor;
                    cleanSource = CleanMovableNpcSource(FormatSource(descArg, true, isNgPlus));
                }
                else
                {
                    sourceType = "World";
                    finalVendor = "";
                    cleanSource = FormatSource(descArg, false, isNgPlus);
                }

                string resolvedArea = ResolveAreaFromTag(descArg, currentArea);
                if (sourceType == "NPC")
                {
                    if (finalVendor == "Maughlin") resolvedArea = "Majula";
                    else if (finalVendor == "Gilligan") resolvedArea = "Earthen Peak";
                    else if (finalVendor == "Chloanne") resolvedArea = "Harvest Valley";
                    else if (finalVendor == "Gavlan") resolvedArea = "No-man's Wharf";
                }

                var itemNames = ParsePythonStringList(itemsArg);

                foreach (string itemName in itemNames)
                {
                    if (string.IsNullOrWhiteSpace(itemName) || IgnoredCutItems.Contains(itemName))
                        continue;

                    TryLookupItem(itemCatalog, itemName, out var meta);
                    if (meta.GameItemId == 0) unmatchedNames.Add(itemName);

                    lootList.Add(new LootSeedEntry
                    {
                        Area = resolvedArea,
                        Name = itemName,
                        Source = cleanSource,
                        SourceType = sourceType,
                        Vendor = finalVendor,
                        Tier = DetermineTier(itemName, meta.Category),
                        GameItemId = meta.GameItemId
                    });
                }
            }

            foreach (var w in SotfsWorldAdditions)
            {
                string area = CanonicalizeArea(w.AreaHint);
                foreach (string itemName in w.Items)
                {
                    if (IgnoredCutItems.Contains(itemName)) continue;

                    TryLookupItem(itemCatalog, itemName, out var meta);
                    if (meta.GameItemId == 0) unmatchedNames.Add(itemName);

                    int tier = w.OverrideTier ?? DetermineTier(itemName, meta.Category);

                    lootList.Add(new LootSeedEntry
                    {
                        Area = area,
                        Name = itemName,
                        Source = w.Source,
                        SourceType = "World",
                        Vendor = "",
                        Tier = tier,
                        GameItemId = meta.GameItemId
                    });
                }
            }

            int dropCount = 0;
            foreach (var drop in SotfsEnemyDrops)
            {
                string area = CanonicalizeArea(drop.AreaHint);
                foreach (string itemName in drop.Items)
                {
                    if (IgnoredCutItems.Contains(itemName)) continue;

                    TryLookupItem(itemCatalog, itemName, out var meta);
                    if (meta.GameItemId == 0) unmatchedNames.Add(itemName);

                    int tier = drop.OverrideTier ?? DetermineTier(itemName, meta.Category);
                    if (drop.OverrideTier == null && tier < 2) tier = 3;

                    lootList.Add(new LootSeedEntry
                    {
                        Area = area,
                        Name = itemName,
                        Source = $"[DROP] {drop.Enemy}",
                        SourceType = "Drop",
                        Vendor = drop.Enemy,
                        Tier = tier,
                        GameItemId = meta.GameItemId
                    });
                    dropCount++;
                }
            }

            foreach (var npc in SotfsNpcLoot)
            {
                string area = CanonicalizeArea(npc.AreaHint);
                string vendor = NormalizeVendor(npc.Vendor);
                foreach (string itemName in npc.Items)
                {
                    if (IgnoredCutItems.Contains(itemName)) continue;

                    TryLookupItem(itemCatalog, itemName, out var meta);
                    if (meta.GameItemId == 0) unmatchedNames.Add(itemName);

                    int tier = npc.OverrideTier ?? DetermineTier(itemName, meta.Category);
                    if (npc.OverrideTier == null && tier < 2) tier = 3;

                    lootList.Add(new LootSeedEntry
                    {
                        Area = area,
                        Name = itemName,
                        Source = $"[NPC] {vendor} ({npc.Note})",
                        SourceType = "NPC",
                        Vendor = vendor,
                        Tier = tier,
                        GameItemId = meta.GameItemId
                    });
                }
            }

            foreach (var boss in SotfsBossTrades)
            {
                string area = CanonicalizeArea(boss.AreaHint);
                string vendor = NormalizeVendor(boss.Vendor);
                foreach (string itemName in boss.Items)
                {
                    if (IgnoredCutItems.Contains(itemName)) continue;

                    TryLookupItem(itemCatalog, itemName, out var meta);
                    if (meta.GameItemId == 0) unmatchedNames.Add(itemName);

                    lootList.Add(new LootSeedEntry
                    {
                        Area = area,
                        Name = itemName,
                        Source = $"[BOSS] {vendor} - {boss.Label}",
                        SourceType = "Boss",
                        Vendor = vendor,
                        Tier = 3,
                        GameItemId = meta.GameItemId
                    });
                }
            }

            foreach (var cov in SotfsCovenantRewards)
            {
                string area = CanonicalizeArea(cov.AreaHint);
                string vendor = NormalizeVendor(cov.Vendor);
                foreach (string itemName in cov.Items)
                {
                    if (IgnoredCutItems.Contains(itemName)) continue;

                    TryLookupItem(itemCatalog, itemName, out var meta);
                    if (meta.GameItemId == 0) unmatchedNames.Add(itemName);

                    int tier = DetermineTier(itemName, meta.Category);
                    if (tier < 2) tier = 3;

                    lootList.Add(new LootSeedEntry
                    {
                        Area = area,
                        Name = itemName,
                        Source = $"[COV] {vendor} ({cov.RankLabel})",
                        SourceType = "Cov",
                        Vendor = vendor,
                        Tier = tier,
                        GameItemId = meta.GameItemId
                    });
                }
            }

            string outDir = Path.GetDirectoryName(outputJsonPath)!;

            lootList = lootList
                .GroupBy(x =>
                    x.SourceType == "World"
                        ? $"{x.Area}|{x.Name}|World|{x.Source}"
                        : $"{x.Area}|{x.Name}|{x.SourceType}|{x.Vendor}",
                    StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var first = g.First();
                    first.Tier = g.Max(x => x.Tier);
                    if (first.GameItemId == 0)
                        first.GameItemId = g.Select(x => x.GameItemId).FirstOrDefault(id => id != 0);
                    return first;
                })
                .Select((item, index) => new { item, index })
                .OrderBy(x => GetAreaOrderIndex(x.item.Area))
                .ThenBy(x => x.item.Area, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.index)
                .Select(x => x.item)
                .ToList();

            var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(outputJsonPath, JsonSerializer.Serialize(lootList, jsonOptions));

            string unmatchedPath = Path.Combine(outDir, "unmatched_items.txt");
            File.WriteAllLines(unmatchedPath, unmatchedNames.OrderBy(x => x));

            var includedIds = lootList.Where(x => x.GameItemId != 0).Select(x => x.GameItemId).ToHashSet();
            var missingLines = new List<string>();
            int missingGearCount = 0;

            foreach (string cat in new[] { "weapons", "armors", "rings", "spells" })
            {
                var missingInCat = itemCatalog
                    .Where(kv => kv.Value.Category == cat
                        && !IgnoredCutItems.Contains(kv.Key)
                        && !includedIds.Contains(kv.Value.GameItemId))
                    .Select(kv => kv.Key)
                    .OrderBy(name => name)
                    .ToList();

                if (missingInCat.Count > 0)
                {
                    missingLines.Add($"=== {cat.ToUpperInvariant()} ({missingInCat.Count}) ===");
                    missingLines.AddRange(missingInCat);
                    missingLines.Add("");
                    missingGearCount += missingInCat.Count;
                }
            }

            string missingGearPath = Path.Combine(outDir, "missing_gear.txt");
            File.WriteAllLines(missingGearPath, missingLines);

            string auditPath = Path.Combine(outDir, "audit_report.txt");
            WriteAuditReport(lootList, auditPath);

            return new ImportSummary
            {
                TotalItems = lootList.Count,
                TotalDrops = dropCount,
                TotalAreas = lootList.Select(x => x.Area).Distinct().Count(),
                MatchedIds = lootList.Count(x => x.GameItemId != 0),
                UnmatchedCount = unmatchedNames.Count,
                MissingGearCount = missingGearCount,
                UnmatchedLogPath = unmatchedPath,
                MissingGearLogPath = missingGearPath,
                AuditReportPath = auditPath
            };
        }

        private static string CleanMovableNpcSource(string src)
        {
            return src
                .Replace(" - Majula", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" - Earthen Peak", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" - Harvest Valley", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" - Doors of Pharros", "", StringComparison.OrdinalIgnoreCase)
                .Trim();
        }

        private static bool IsAreaHeader(string line, out string areaName)
        {
            areaName = "";
            if (!line.StartsWith("\"") && !line.StartsWith("'"))
                return false;

            int colonIdx = line.LastIndexOf(':');
            if (colonIdx <= 0)
                return false;

            string afterColon = line.Substring(colonIdx + 1).Trim();
            if (afterColon != "[")
                return false;

            areaName = Unquote(line.Substring(0, colonIdx).Trim());
            return !string.IsNullOrWhiteSpace(areaName);
        }

        private static string ResolveAreaFromTag(string desc, string currentArea)
        {
            if (!desc.StartsWith("["))
                return currentArea;

            int end = desc.IndexOf(']');
            if (end <= 1)
                return currentArea;

            string tag = desc.Substring(1, end - 1).Trim();
            if (tag.Equals("HarvestValley", StringComparison.OrdinalIgnoreCase)) return "Harvest Valley";
            if (tag.Equals("Gulch", StringComparison.OrdinalIgnoreCase)) return "Black Gulch";
            if (tag.Equals("DragonShrine", StringComparison.OrdinalIgnoreCase)) return "Dragon Shrine";

            return currentArea;
        }

        private static string CanonicalizeArea(string rawArea)
        {
            string a = rawArea.Trim();
            string lower = a.ToLowerInvariant();

            if (lower.Contains("things betwixt")) return "Things Betwixt";
            if (lower == "majula") return "Majula";
            if (lower.Contains("fallen giants") || lower.StartsWith("fofg")) return "Forest of Fallen Giants";
            if (lower.Contains("heide's tower")) return "Heide's Tower of Flame";
            if (lower.Contains("cathedral of blue")) return "Cathedral of Blue";
            if (lower.Contains("no-man's wharf")) return "No-man's Wharf";
            if (lower.Contains("lost bastille")) return "The Lost Bastille";
            if (lower.Contains("belfry luna")) return "Belfry Luna";
            if (lower.Contains("sinner's rise") || lower.Contains("sinners' rise")) return "Sinner's Rise";
            if (lower.Contains("huntsman's copse") || lower.Contains("undead purgatory")) return "Huntsman's Copse";
            if (lower.Contains("harvest valley")) return "Harvest Valley";
            if (lower.Contains("earthen peak")) return "Earthen Peak";
            if (lower.Contains("iron keep")) return "Iron Keep";
            if (lower.Contains("belfry sol")) return "Belfry Sol";
            if (lower.Contains("grave of saints")) return "Grave of Saints";
            if (lower.Contains("gutter")) return "The Gutter";
            if (lower.Contains("black gulch")) return "Black Gulch";
            if (lower.Contains("shaded woods")) return "Shaded Woods";
            if (lower.Contains("doors of pharros")) return "Doors of Pharros";
            if (lower.Contains("brightstone cove")) return "Brightstone Cove Tseldora";
            if (lower.Contains("drangleic castle") || lower.Contains("king's passage")) return "Drangleic Castle";
            if (lower.Contains("shrine of amana")) return "Shrine of Amana";
            if (lower.Contains("undead crypt")) return "Undead Crypt";
            if (lower.Contains("aldia's keep")) return "Aldia's Keep";
            if (lower.Contains("dragon aerie")) return "Dragon Aerie";
            if (lower.Contains("dragon shrine")) return "Dragon Shrine";
            if (lower.Contains("memory of the old iron king")) return "Memory of the Old Iron King";
            if (lower.Contains("memory of jeigh") || lower.Contains("memory of orro") || lower.Contains("memory of vammar")) return "Giant Memories";
            if (lower.Contains("dark chasm")) return "Dark Chasm of Old";
            if (lower.Contains("throne of want")) return "Throne of Want";
            if (lower.Contains("shulva") || lower.Contains("dragon's sanctum")) return "Shulva / Dragon's Sanctum";
            if (lower.Contains("brume tower")) return "Brume Tower";
            if (lower.Contains("iron passage")) return "Iron Passage";
            if (lower.Contains("eleum loyce")) return "Frozen Eleum Loyce";
            if (lower.Contains("frigid outskirts")) return "Frigid Outskirts";

            return a;
        }

        private static bool IsBossDropDesc(string desc)
        {
            string clean = StripLeadingBracketTag(desc).ToLowerInvariant();
            return clean.EndsWith(" drop") ||
                   clean.EndsWith(" drop in ng+") ||
                   clean.EndsWith(" drop in ng+2");
        }

        private static string StripLeadingBracketTag(string desc)
        {
            string trimmed = desc.Trim();
            if (trimmed.StartsWith("["))
            {
                int end = trimmed.IndexOf(']');
                if (end > 0)
                    return trimmed.Substring(end + 1).Trim();
            }
            return trimmed;
        }

        private static void WriteAuditReport(List<LootSeedEntry> lootList, string auditPath)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"TOTAL ITEMS: {lootList.Count}");
            sb.AppendLine($"TOTAL AREAS: {lootList.Select(x => x.Area).Distinct().Count()}");
            sb.AppendLine($"MATCHED IDS: {lootList.Count(x => x.GameItemId != 0)}");
            sb.AppendLine($"ID=0 ROWS:   {lootList.Count(x => x.GameItemId == 0)}");
            sb.AppendLine();

            foreach (var areaGroup in lootList.GroupBy(x => x.Area).OrderBy(g => GetAreaOrderIndex(g.Key)))
            {
                int w = areaGroup.Count(x => x.SourceType == "World");
                int n = areaGroup.Count(x => x.SourceType == "NPC");
                int d = areaGroup.Count(x => x.SourceType == "Drop");
                int b = areaGroup.Count(x => x.SourceType == "Boss");
                int c = areaGroup.Count(x => x.SourceType == "Cov");

                sb.AppendLine($"[{areaGroup.Key}]  Total={areaGroup.Count()}  (W={w} N={n} D={d} B={b} C={c})");
            }

            File.WriteAllText(auditPath, sb.ToString());
        }

        private static string NormalizeVendor(string vendor)
        {
            string trimmed = vendor.Trim();
            return VendorAliases.TryGetValue(trimmed, out var alias) ? alias : trimmed;
        }

        private static bool IsBossUnlockShop(string desc, string normalizedVendor)
        {
            string lower = desc.ToLowerInvariant();
            if (normalizedVendor == "Maughlin" && IsBossArmorDesc(desc))
                return true;

            return lower.Contains("royal rat") ||
                   lower.Contains("looking glass knight") ||
                   lower.Contains("velstadt") ||
                   lower.Contains("lost sinner") ||
                   lower.Contains("smelter demon") ||
                   lower.Contains("throne watcher") ||
                   lower.Contains("throne defender") ||
                   lower.Contains("sir alonne") ||
                   lower.Contains("fume knight") ||
                   lower.Contains("ivory king");
        }

        private static bool IsBossArmorDesc(string desc)
        {
            string lower = desc.ToLowerInvariant();
            return lower.Contains("lost sinner") ||
                   lower.Contains("smelter demon") ||
                   lower.Contains("looking glass") ||
                   lower.Contains("velstadt") ||
                   lower.Contains("throne") ||
                   lower.Contains("alonne") ||
                   lower.Contains("raime") ||
                   lower.Contains("ivory king");
        }

        private static string ExtractVendorFromDesc(string desc)
        {
            if (desc.StartsWith("["))
            {
                int end = desc.IndexOf(']');
                if (end > 0)
                {
                    string tag = desc.Substring(1, end - 1).Trim();
                    int dash = tag.IndexOf('-');
                    return dash > 0 ? tag.Substring(0, dash).Trim() : tag;
                }
            }
            return "NPC";
        }

        private static int GetAreaOrderIndex(string area)
        {
            for (int i = 0; i < AreaProgressionOrder.Length; i++)
            {
                if (area.Equals(AreaProgressionOrder[i], StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return 999;
        }

        private static Dictionary<string, ItemMeta> LoadAlfizariCatalog(string jsonFolder)
        {
            var catalog = new Dictionary<string, ItemMeta>(StringComparer.OrdinalIgnoreCase);

            foreach (string file in Directory.GetFiles(jsonFolder, "*.json"))
            {
                string category = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                string content = File.ReadAllText(file);

                using var doc = JsonDocument.Parse(content);
                ReadJsonObjectRecursive(doc.RootElement, category, catalog);
            }
            return catalog;
        }

        private static void ReadJsonObjectRecursive(JsonElement element, string category, Dictionary<string, ItemMeta> catalog)
        {
            if (element.ValueKind != JsonValueKind.Object) return;

            foreach (var prop in element.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    string? hexStr = prop.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(hexStr) && TryParseLittleEndianHex(hexStr, out long itemId))
                    {
                        string key = NormalizeName(prop.Name);
                        catalog.TryAdd(key, new ItemMeta(itemId, category));
                    }
                }
                else if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    ReadJsonObjectRecursive(prop.Value, category, catalog);
                }
            }
        }

        private static bool TryParseLittleEndianHex(string hexStr, out long result)
        {
            result = 0;
            string[] parts = hexStr.Split(new[] { ' ', '-', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4) return false;

            byte[] bytes = new byte[4];
            for (int i = 0; i < 4; i++)
            {
                if (!byte.TryParse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                    return false;
            }
            result = BitConverter.ToUInt32(bytes, 0);
            return true;
        }

        private static bool TryLookupItem(Dictionary<string, ItemMeta> catalog, string rawName, out ItemMeta meta)
        {
            string normalized = NormalizeName(rawName);
            if (catalog.TryGetValue(normalized, out meta!)) return true;

            string compactPlus = normalized.Replace(" +", "+");
            if (catalog.TryGetValue(compactPlus, out meta!)) return true;

            int xIdx = normalized.LastIndexOf(" x", StringComparison.OrdinalIgnoreCase);
            if (xIdx > 0 && int.TryParse(normalized.Substring(xIdx + 2), out _))
            {
                string withoutQty = normalized.Substring(0, xIdx).Trim();
                if (catalog.TryGetValue(withoutQty, out meta!)) return true;
            }

            if (FallbackItemIds.TryGetValue(normalized, out meta!)) return true;

            meta = new ItemMeta(0, "unknown");
            return false;
        }

        private static int DetermineTier(string itemName, string category)
        {
            string lower = itemName.ToLowerInvariant();
            if (category == "key" || Tier4Keywords.Any(k => lower.Contains(k))) return 4;
            if (category == "upgrade" || Tier2Keywords.Any(k => lower.Contains(k))) return 2;
            if (category is "weapons" or "armors" or "rings" or "spells") return 3;
            if (lower.Contains(" key") || lower.EndsWith("key")) return 4;
            if (lower.Contains(" ring") || lower.EndsWith("ring")) return 3;
            return 1;
        }

        private static string FormatSource(string desc, bool isNpc, bool isNgPlus)
        {
            string result = desc.Trim();
            if (result.StartsWith("["))
            {
                int endBracket = result.IndexOf(']');
                if (endBracket > 0)
                {
                    string bracketTag = result.Substring(1, endBracket - 1).Trim();
                    string rest = result.Substring(endBracket + 1).Trim();
                    result = isNpc ? $"[NPC] {bracketTag}" : rest;
                }
            }
            else if (isNpc)
            {
                result = $"[NPC] {result}";
            }

            if (isNgPlus) result = $"[NG+] {result}";
            return result;
        }

        private static string NormalizeName(string name) =>
            name.Trim().Replace("’", "'").Replace("`", "'");

        private static string StripPythonComment(string line)
        {
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote == '\0')
                {
                    if (c == '\'' || c == '"') quote = c;
                    else if (c == '#') return line.Substring(0, i);
                }
                else if (c == quote && (i == 0 || line[i - 1] != '\\'))
                    quote = '\0';
            }
            return line;
        }

        private static List<string> SplitTopLevelArgs(string text)
        {
            var args = new List<string>();
            var sb = new StringBuilder();
            char quote = '\0';
            int bracketDepth = 0;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quote != '\0')
                {
                    sb.Append(c);
                    if (c == quote && (i == 0 || text[i - 1] != '\\')) quote = '\0';
                }
                else
                {
                    if (c == '\'' || c == '"') { quote = c; sb.Append(c); }
                    else if (c == '[') { bracketDepth++; sb.Append(c); }
                    else if (c == ']') { bracketDepth--; sb.Append(c); }
                    else if (c == ',' && bracketDepth == 0) { args.Add(sb.ToString().Trim()); sb.Clear(); }
                    else sb.Append(c);
                }
            }
            if (sb.Length > 0) args.Add(sb.ToString().Trim());
            return args;
        }

        private static List<string> ParsePythonStringList(string listText)
        {
            var result = new List<string>();
            string inner = listText.Trim();
            if (inner.StartsWith("[")) inner = inner.Substring(1);
            if (inner.EndsWith("]")) inner = inner.Substring(0, inner.Length - 1);

            foreach (string rawItem in SplitTopLevelArgs(inner))
            {
                string item = Unquote(rawItem.Trim());
                if (!string.IsNullOrWhiteSpace(item)) result.Add(item);
            }
            return result;
        }

        private static string Unquote(string text)
        {
            if (text.Length >= 2 &&
                ((text.StartsWith("\"") && text.EndsWith("\"")) ||
                 (text.StartsWith("'") && text.EndsWith("'"))))
            {
                return text.Substring(1, text.Length - 2).Replace("\\'", "'").Replace("\\\"", "\"");
            }
            return text;
        }
    }
}