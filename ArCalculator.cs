using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DS2LootOverlay
{
    public enum InfusionType
    {
        Best = -1,
        Normal = 0,
        Magic = 1,
        Lightning = 2,
        Fire = 3,
        Dark = 4,
        Poison = 5,
        Bleed = 6,
        Raw = 7,
        Enchanted = 8,
        Mundane = 9
    }

    public enum PrimaryElement
    {
        Physical,
        Magic,
        Lightning,
        Fire,
        Dark
    }

    public sealed record StartingClassDef(
        string Name,
        int StartSl,
        int Vgr, int End, int Vit, int Atn, int Str, int Dex, int Adp, int IntStat, int Fth)
    {
        public override string ToString() => $"{Name} (SL {StartSl})";
    }

    public sealed class WeaponInfusionScale
    {
        [JsonPropertyName("bvs")] public float BaseValueScale { get; set; }
        [JsonPropertyName("str")] public float[] Str { get; set; } = Array.Empty<float>();
        [JsonPropertyName("dex")] public float[] Dex { get; set; } = Array.Empty<float>();
        [JsonPropertyName("mag")] public float[] Mag { get; set; } = Array.Empty<float>();
        [JsonPropertyName("ltn")] public float[] Ltn { get; set; } = Array.Empty<float>();
        [JsonPropertyName("fire")] public float[] Fire { get; set; } = Array.Empty<float>();
        [JsonPropertyName("dark")] public float[] Dark { get; set; } = Array.Empty<float>();
        [JsonPropertyName("pois")] public float[] Pois { get; set; } = Array.Empty<float>();
        [JsonPropertyName("bld")] public float[] Bld { get; set; } = Array.Empty<float>();
        [JsonPropertyName("ench")] public float[] Ench { get; set; } = Array.Empty<float>();
    }

    public sealed class WeaponArDef
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("maxLv")] public int MaxLv { get; set; }
        [JsonPropertyName("req")] public int[] Req { get; set; } = new int[4];       // STR, DEX, INT, FTH
        [JsonPropertyName("weight")] public float Weight { get; set; }
        [JsonPropertyName("counter")] public int Counter { get; set; }
        [JsonPropertyName("poise")] public int Poise { get; set; }
        [JsonPropertyName("min")] public int[] Min { get; set; } = new int[7];       // P, M, L, F, D, Po, Bl
        [JsonPropertyName("max")] public int[] Max { get; set; } = new int[7];
        [JsonPropertyName("rates")] public int[] Rates { get; set; } = new int[7];
        [JsonPropertyName("addRates")] public int[] AddRates { get; set; } = new int[9];
        [JsonPropertyName("inf")] public Dictionary<string, WeaponInfusionScale> Inf { get; set; } = new();

        public bool IsCatalyst =>
            Type is "Staff" or "Chime" or "Pyromancy Flame";

        public bool IsCatalystOrRanged =>
            IsCatalyst || Type is "Bow" or "Greatbow" or "Crossbow";

        public bool HasInnateMagic => Rates[1] > 0;
        public bool HasInnateLightning => Rates[2] > 0;
        public bool HasInnateFire => Rates[3] > 0;
        public bool HasInnateDark => Rates[4] > 0;
        public bool HasInnatePoison => Rates[5] > 0;
        public bool HasInnateBleed => Rates[6] > 0;
        public bool IsPurePhysical => Rates[1] == 0 && Rates[2] == 0 && Rates[3] == 0 && Rates[4] == 0 && Rates[5] == 0 && Rates[6] == 0;
    }

    public sealed record BuildInput(
        int Str,
        int Dex,
        int IntStat,
        int Fth,
        int Vit,
        int LowestStat,
        bool TwoHanded,
        bool IncludeRings,
        int RobLevel,
        bool FlynnsRing,
        int DragonRingTier,
        int RoyalSoldierTier,
        bool MagicClutch,
        bool LightningClutch,
        bool FireClutch,
        bool DarkClutch,
        int BonusStr = 0,
        int BonusDex = 0,
        int BonusInt = 0,
        int BonusFth = 0,
        int BonusVit = 0);

    public sealed record ArResult(
        WeaponArDef Weapon,
        InfusionType Infusion,
        int Level,
        int Phys,
        int Mag,
        int Fire,
        int Ltn,
        int Dark,
        int Total,
        int DisplayAr,
        int Poison,
        int Bleed,
        bool MeetsRequirements,
        string ScalingText,
        string DamageTypeText,
        string ElemBreakdownText,
        PrimaryElement PrimaryElem);

    public sealed record AdvisorTarget(
        WeaponArDef Weapon,
        InfusionType Infusion,
        int Level);

    public sealed record TargetArSummary(
        WeaponArDef Weapon,
        InfusionType Infusion,
        int Level,
        int StartAr,
        int ProjectedAr);

    public sealed record LevelAdvice(
        int StartStr,
        int StartDex,
        int StartInt,
        int StartFth,
        int EndStr,
        int EndDex,
        int EndInt,
        int EndFth,
        int BaseAr,
        int ProjectedAr,
        double NextStr1,
        double NextDex1,
        double NextInt1,
        double NextFth1,
        double NextDarkPair2,
        bool ShowDarkPairHint,
        int PlannedPoints,
        int EffectiveBudget,
        int AddStr,
        int AddDex,
        int AddInt,
        int AddFth,
        bool FireFlexible,
        int UnusedPoints,
        int RebirthReqCost,
        bool RebirthBudgetShort,
        List<TargetArSummary> TargetSummaries);

    public sealed record LevelSoulStatus(
        int AffordableNow,
        long LeftoverNow,
        long NextLevelCost,
        long PlannedTotalCost,
        long MissingForPlanned,
        long LeftoverForPlanned);

    public static class ArCalculator
    {
        public static readonly StartingClassDef[] StartingClasses =
        {
            new("Knight",    13, 12, 6,  7,  4, 11,  8,  9,  3,  6),
            new("Warrior",   12,  7, 6,  6,  5, 15, 11,  5,  5,  5),
            new("Swordsman", 12,  4, 8,  4,  6,  9, 16,  6,  7,  5),
            new("Bandit",    11,  9, 7, 11,  2,  9, 14,  3,  1,  8),
            new("Cleric",    14, 10, 3,  8, 10, 11,  5,  4,  4, 12),
            new("Sorcerer",  11,  5, 6,  5, 12,  3,  7,  8, 14,  4),
            new("Explorer",  10,  7, 6,  9,  7,  6,  6, 12,  5,  5),
            new("Deprived",   1,  6, 6,  6,  6,  6,  6,  6,  6,  6)
        };

        // Exact DS2: SotFS ATK bonus piecewise curves (floor-truncated in game)
        private static readonly (int Stat, double Bonus)[] StrDexCurve =
        {
            (1, 50.0), (10, 57.5), (20, 80.0), (30, 102.5), (40, 140.0),
            (50, 155.0), (60, 162.5), (70, 170.0), (80, 177.5), (90, 185.0), (99, 200.0)
        };

        private static readonly (int Stat, double Bonus)[] MagLtnCurve =
        {
            (1, 50.0), (10, 57.5), (20, 80.0), (30, 109.0), (40, 140.0),
            (50, 155.0), (60, 162.5), (70, 170.0), (80, 177.5), (90, 185.0), (99, 200.0)
        };

        private static readonly (int Stat, double Bonus)[] FireCurve =
        {
            (0, 50.0), (20, 70.0), (30, 91.25), (40, 112.5), (50, 133.75),
            (60, 155.0), (80, 162.5), (100, 170.0), (120, 177.5), (140, 185.0), (198, 200.0)
        };

        private static readonly (int Stat, double Bonus)[] DarkCurve =
        {
            (0, 50.0), (10, 70.0), (20, 105.0), (30, 162.5), (40, 170.0),
            (50, 177.5), (60, 181.25), (70, 185.0), (80, 190.0), (90, 195.0), (99, 200.0)
        };

        // Exact DS2: SotFS PlayerLevelUpSoulsParam (Index = Current SL -> Cost for SL + 1, SL 1..838)
        private static readonly int[] LevelUpCosts =
        {
            0, 500, 528, 557, 587, 619, 653, 689, 727, 767, 810, 854, 901, 948, 997,
            1049, 1104, 1159, 1217, 1278, 1341, 1408, 1479, 1553, 1631, 1699, 1770, 1845, 1922, 2003,
            2087, 2175, 2266, 2361, 2460, 2564, 2671, 2784, 2900, 3022, 3149, 3256, 3367, 3482, 3600,
            3722, 3849, 3980, 4115, 4255, 4400, 4549, 4704, 4864, 5029, 5200, 5330, 5463, 5600, 5740,
            5883, 6031, 6181, 6336, 6494, 6657, 6823, 6994, 7168, 7348, 7531, 7697, 7866, 8039, 8216,
            8397, 8582, 8771, 8964, 9161, 9362, 9568, 9779, 9994, 10214, 10438, 10668, 10903, 11143, 11388,
            11638, 11836, 12037, 12242, 12450, 12662, 12877, 13096, 13319, 13545, 13775, 14009, 14248, 14490, 14736,
            14987, 15241, 15501, 15764, 16032, 16305, 16582, 16864, 17150, 17442, 17738, 18005, 18275, 18549, 18827,
            19109, 19396, 19687, 19982, 20282, 20586, 20895, 21208, 21527, 21849, 22177, 22510, 22847, 23190, 23538,
            23891, 24249, 24613, 24982, 25357, 25738, 26124, 26515, 26913, 27317, 27727, 28143, 28565, 28993, 29428,
            29869, 30317, 30772, 31234, 31702, 32178, 32661, 33150, 33648, 34152, 34665, 35185, 35712, 36248, 36792,
            37344, 37904, 38472, 39050, 39635, 40230, 40713, 41201, 41696, 42196, 42702, 43215, 43733, 44258, 44789,
            45327, 45689, 46055, 46423, 46795, 47169, 47546, 47927, 48310, 48697, 49086, 49479, 49875, 50274, 50676,
            51081, 51490, 51902, 52317, 52736, 53157, 55018, 56944, 58937, 60999, 63134, 65344, 67631, 69998, 72448,
            74984, 77608, 80324, 83136, 86046, 89057, 92174, 95400, 98739, 102195, 105772, 109474, 113306, 117271, 121376,
            125624, 130021, 134572, 139282, 144156, 149202, 154424, 159829, 165423, 171213, 177205, 183407, 189826, 196470, 203347,
            210464, 217830, 225454, 233345, 241512, 249965, 258714, 267769, 277141, 286841, 296880, 297622, 298367, 299112, 299860,
            300610, 301361, 302115, 302870, 303627, 304386, 305147, 305910, 306675, 307442, 308210, 308981, 309753, 310528, 311304,
            312082, 312862, 313645, 314429, 315215, 316003, 316793, 317585, 318379, 319175, 319973, 320772, 321574, 322378, 323184,
            323992, 324802, 325614, 326428, 327244, 328062, 328883, 329705, 330529, 331355, 332184, 333014, 333847, 334681, 335518,
            336357, 337198, 338041, 338886, 339733, 340582, 341434, 342287, 343143, 344001, 344861, 345723, 346588, 347454, 348323,
            349193, 350066, 350942, 351819, 352698, 353580, 354464, 355350, 356239, 357129, 358022, 358917, 359814, 360714, 361616,
            362520, 363426, 364335, 365246, 366159, 367074, 367992, 368912, 369834, 370759, 371685, 372615, 373546, 374480, 375416,
            376355, 377296, 378239, 379185, 380133, 381083, 382036, 382991, 383948, 384908, 385870, 386835, 387802, 388772, 389743,
            390718, 391695, 392674, 393656, 394640, 395626, 396615, 397607, 398601, 399597, 400596, 401598, 402602, 403608, 404617,
            405629, 406643, 407660, 408679, 409700, 410725, 411752, 412781, 413813, 414847, 415885, 416924, 417967, 419011, 420059,
            421109, 422162, 423217, 424275, 425336, 426399, 427465, 428534, 429605, 430679, 431756, 432835, 433918, 435002, 436090,
            437180, 438273, 439369, 440467, 441568, 442672, 443779, 444888, 446001, 447116, 448233, 449354, 450477, 451604, 452733,
            453864, 454999, 456137, 457277, 458420, 459566, 460715, 461867, 463022, 464179, 465340, 466503, 467669, 468838, 470010,
            471185, 472363, 473544, 474728, 475915, 477105, 478298, 479493, 480692, 481894, 483098, 484306, 485517, 486731, 487948,
            489167, 490390, 491616, 492845, 494078, 495313, 496551, 497792, 499037, 500284, 501535, 502789, 504046, 505306, 506569,
            507836, 509105, 510378, 511654, 512933, 514216, 515501, 516790, 518082, 519377, 520675, 521977, 523282, 524590, 525902,
            527217, 528535, 529856, 531181, 532508, 533840, 535174, 536512, 537854, 539198, 540546, 541898, 543252, 544610, 545972,
            547337, 548705, 550077, 551452, 552831, 554213, 555598, 556987, 558380, 559776, 561175, 562578, 563985, 565395, 566808,
            568225, 569646, 571070, 572497, 573929, 575364, 576802, 578244, 579690, 581139, 582592, 584048, 585508, 586972, 588439,
            589911, 591385, 592864, 594346, 595832, 597321, 598815, 600312, 601812, 603317, 604825, 606337, 607853, 609373, 610896,
            612424, 613955, 615489, 617028, 618571, 620117, 621667, 623222, 624780, 626342, 627908, 629477, 631051, 632629, 634210,
            635796, 637385, 638979, 640576, 642178, 643783, 645392, 647006, 648623, 650245, 651871, 653500, 655134, 656772, 658414,
            660060, 661710, 663364, 665023, 666685, 668352, 670023, 671698, 673377, 675061, 676748, 678440, 680136, 681837, 683541,
            685250, 686963, 688681, 690402, 692128, 693859, 695593, 697332, 699075, 700823, 702575, 704332, 706093, 707858, 709627,
            711401, 713180, 714963, 716750, 718542, 720339, 722139, 723945, 725755, 727569, 729388, 731211, 733039, 734872, 736709,
            738551, 740397, 742248, 744104, 745964, 747829, 749699, 751573, 753452, 755336, 757224, 759117, 761015, 762917, 764825,
            766737, 768653, 770575, 772502, 774433, 776369, 778310, 780256, 782206, 784162, 786122, 788087, 790058, 792033, 794013,
            795998, 797988, 799983, 801983, 803988, 805998, 808013, 810033, 812058, 814088, 816123, 818164, 820209, 822259, 824315,
            826376, 828442, 830513, 832589, 834671, 836757, 838849, 840946, 843049, 845156, 847269, 849387, 851511, 853640, 855774,
            857913, 860058, 862208, 864364, 866525, 868691, 870863, 873040, 875222, 877410, 879604, 881803, 884007, 886217, 888433,
            890654, 892881, 895113, 897351, 899594, 901843, 904098, 906358, 908624, 910895, 913173, 915456, 917744, 920039, 922339,
            924644, 926956, 929273, 931597, 933926, 936260, 938601, 940948, 943300, 945658, 948022, 950392, 952768, 955150, 957538,
            959932, 962332, 964738, 967150, 969567, 971991, 974421, 976857, 979300, 981748, 984202, 986663, 989129, 991602, 994081,
            996566, 999058, 1001555, 1004059, 1006569, 1009086, 1011609, 1014138, 1016673, 1019215, 1021763, 1024317, 1026878, 1029445, 1032019,
            1034599, 1037185, 1039778, 1042378, 1044984, 1047596, 1050215, 1052841, 1055473, 1058111, 1060757, 1063409, 1066067, 1068732, 1071404,
            1074083, 1076768, 1079460, 1082158, 1084864, 1087576, 1090295, 1093021, 1095753, 1098492, 1101239, 1103992, 1106752, 1109519, 1112292,
            1115073, 1117861, 1120656, 1123457, 1126266, 1129081, 1131904, 1134734, 1137571, 1140415, 1143266, 1146124, 1148989, 1151862, 1154741,
            1157628, 1160522, 1163424, 1166332, 1169248, 1172171, 1175102, 1178039, 1180984, 1183937, 1186897, 1189864, 1192839, 1195821, 1198810,
            1201807, 1204812, 1207824, 1210843, 1213870, 1216905, 1219947, 1222997, 1226055, 1229120, 1232193, 1235273, 1238361, 1241457, 1244561,
            1247672, 1250792, 1253918, 1257053, 1260196, 1263346, 1266505, 1269671, 1272845, 1276027, 1279217, 1282415, 1285621, 1288836
        };

        private static readonly InfusionType[] BestTieOrder =
        {
            InfusionType.Normal,
            InfusionType.Raw,
            InfusionType.Lightning,
            InfusionType.Dark,
            InfusionType.Magic,
            InfusionType.Fire,
            InfusionType.Enchanted,
            InfusionType.Mundane,
            InfusionType.Poison,
            InfusionType.Bleed
        };

        public static List<WeaponArDef> LoadWeapons(out string loadedPath)
        {
            string[] candidates =
            {
                Path.Combine(AppContext.BaseDirectory, "weapons_ar.json"),
                Path.Combine(Environment.CurrentDirectory, "weapons_ar.json")
            };

            foreach (string path in candidates)
            {
                if (File.Exists(path))
                {
                    loadedPath = path;
                    string json = File.ReadAllText(path);
                    return JsonSerializer.Deserialize<List<WeaponArDef>>(json) ?? new List<WeaponArDef>();
                }
            }

            loadedPath = candidates[0];
            return new List<WeaponArDef>();
        }

        public static LevelSoulStatus CalculateSoulStatus(int currentSl, long currentSouls, int plannedAdd)
        {
            currentSl = Math.Clamp(currentSl, 1, 838);
            currentSouls = Math.Max(0, currentSouls);
            plannedAdd = Math.Clamp(plannedAdd, 1, 150);

            long rem = currentSouls;
            int affordable = 0;
            int sl = currentSl;
            while (sl < 838 && rem >= LevelUpCosts[sl])
            {
                rem -= LevelUpCosts[sl];
                sl++;
                affordable++;
            }

            long nextCost = sl < 838 ? LevelUpCosts[sl] : 0;

            long plannedTotal = 0;
            for (int i = 0; i < plannedAdd && currentSl + i < 838; i++)
                plannedTotal += LevelUpCosts[currentSl + i];

            long missing = Math.Max(0, plannedTotal - currentSouls);
            long leftAfter = Math.Max(0, currentSouls - plannedTotal);

            return new LevelSoulStatus(affordable, rem, nextCost, plannedTotal, missing, leftAfter);
        }

        public static BuildInput CreateMinReqBuild(WeaponArDef w) => new(
            Math.Max(6, w.Req[0]),
            Math.Max(6, w.Req[1]),
            Math.Max(6, w.Req[2]),
            Math.Max(6, w.Req[3]),
            6, 6,
            TwoHanded: false,
            IncludeRings: false,
            RobLevel: 0,
            FlynnsRing: false,
            DragonRingTier: 0,
            RoyalSoldierTier: 0,
            MagicClutch: false,
            LightningClutch: false,
            FireClutch: false,
            DarkClutch: false);

        public static string GetInfusionName(InfusionType inf) => inf switch
        {
            InfusionType.Best => "Best",
            InfusionType.Normal => "Normal",
            InfusionType.Magic => "Magic",
            InfusionType.Lightning => "Lightning",
            InfusionType.Fire => "Fire",
            InfusionType.Dark => "Dark",
            InfusionType.Poison => "Poison",
            InfusionType.Bleed => "Bleed",
            InfusionType.Raw => "Raw",
            InfusionType.Enchanted => "Enchanted",
            InfusionType.Mundane => "Mundane",
            _ => "Normal"
        };

        public static string GetInfusionShort(InfusionType inf) => inf switch
        {
            InfusionType.Normal => "Norm",
            InfusionType.Magic => "Mag",
            InfusionType.Lightning => "Ltn",
            InfusionType.Fire => "Fire",
            InfusionType.Dark => "Dark",
            InfusionType.Poison => "Pois",
            InfusionType.Bleed => "Bld",
            InfusionType.Raw => "Raw",
            InfusionType.Enchanted => "Ench",
            InfusionType.Mundane => "Mund",
            _ => "Norm"
        };

        public static double GetMaxEquipLoad(int vit, int dragonTier, int royalTier)
        {
            vit = Math.Clamp(vit, 1, 99);
            double baseLoad;
            if (vit <= 29) baseLoad = 38.5 + vit * 1.5;
            else if (vit <= 49) baseLoad = 82.0 + (vit - 29) * 1.0;
            else if (vit <= 70) baseLoad = 102.0 + (vit - 49) * 0.5;
            else baseLoad = 112.5 + (vit - 70) * 0.25;

            double dragonMult = dragonTier switch { 1 => 1.05, 2 => 1.10, 3 => 1.125, _ => 1.0 };
            double royalMult = royalTier switch { 1 => 1.10, 2 => 1.15, 3 => 1.20, _ => 1.0 };
            return baseLoad * dragonMult * royalMult;
        }

        public static int GetFlynnBonus(int vit, int dragonTier, int royalTier)
        {
            double maxLoad = GetMaxEquipLoad(vit, dragonTier, royalTier);
            if (maxLoad <= 60.0) return 50;
            int penalty = (int)Math.Ceiling((maxLoad - 60.0) * 2.0);
            return Math.Max(0, 50 - penalty);
        }

        private static void ComputeRates(WeaponArDef w, int infIdx, out float[] rates, out bool hasInnateElement, out bool sameElementInfusion)
        {
            rates = new float[7];
            for (int i = 0; i < 7; i++) rates[i] = w.Rates[i];

            hasInnateElement = w.Rates[1] > 0 || w.Rates[2] > 0 || w.Rates[3] > 0 || w.Rates[4] > 0;
            sameElementInfusion = false;

            if (infIdx >= 1 && infIdx <= 6)
            {
                int targetSlot = infIdx;
                float addRate = w.AddRates[infIdx - 1];

                if (rates[targetSlot] > 0)
                {
                    sameElementInfusion = true;
                    int otherCount = 0;
                    for (int i = 0; i < 7; i++)
                        if (i != targetSlot && rates[i] > 0) otherCount++;

                    if (otherCount > 0)
                    {
                        float sub = addRate / otherCount;
                        for (int i = 0; i < 7; i++)
                            if (i != targetSlot && rates[i] > 0)
                                rates[i] = Math.Max(0f, rates[i] - sub);
                    }
                    rates[targetSlot] += addRate;
                }
                else
                {
                    int nzCount = 0;
                    for (int i = 0; i < 7; i++)
                        if (rates[i] > 0) nzCount++;

                    if (nzCount > 0)
                    {
                        float sub = addRate / nzCount;
                        for (int i = 0; i < 7; i++)
                            if (rates[i] > 0)
                                rates[i] = Math.Max(0f, rates[i] - sub);
                    }
                    rates[targetSlot] = addRate;
                }
            }
            else if (infIdx == 8)
            {
                float addEnch = w.AddRates[7];
                if (addEnch > 0)
                {
                    if (rates[0] > 0)
                    {
                        int otherCount = 0;
                        for (int i = 1; i < 7; i++)
                            if (rates[i] > 0) otherCount++;
                        if (otherCount > 0)
                        {
                            float sub = addEnch / otherCount;
                            for (int i = 1; i < 7; i++)
                                if (rates[i] > 0) rates[i] = Math.Max(0f, rates[i] - sub);
                        }
                        rates[0] += addEnch;
                    }
                    else
                    {
                        int nzCount = 0;
                        for (int i = 0; i < 7; i++)
                            if (rates[i] > 0) nzCount++;
                        if (nzCount > 0)
                        {
                            float sub = addEnch / nzCount;
                            for (int i = 0; i < 7; i++)
                                if (rates[i] > 0) rates[i] = Math.Max(0f, rates[i] - sub);
                        }
                        rates[0] = addEnch;
                    }
                }
            }
        }

        public static ArResult? Calculate(WeaponArDef w, InfusionType inf, int exactLevel, bool useMaxLevel, BuildInput b)
        {
            int infIdx = (int)inf;
            if (!w.Inf.TryGetValue(infIdx.ToString(), out var scale))
                return null;

            int lv = w.MaxLv <= 0 ? 0 : (useMaxLevel ? w.MaxLv : Math.Clamp(exactLevel, 0, w.MaxLv));
            double t = w.MaxLv > 0 ? (double)lv / w.MaxLv : 0.0;

            double[] baseRaw = new double[7];
            for (int i = 0; i < 7; i++)
                baseRaw[i] = w.Min[i] + (w.Max[i] - w.Min[i]) * t;

            ComputeRates(w, infIdx, out var rates, out bool hasInnateElement, out bool sameElementInfusion);

            double bvs = scale.BaseValueScale;
            double basePhysF = rates[0] > 0 ? baseRaw[0] * (rates[0] / 100.0) * bvs : 0;
            double baseMagF = rates[1] > 0 ? baseRaw[1] * (rates[1] / 100.0) * bvs : 0;
            double baseLtnF = rates[2] > 0 ? baseRaw[2] * (rates[2] / 100.0) * bvs : 0;
            double baseFireF = rates[3] > 0 ? baseRaw[3] * (rates[3] / 100.0) * bvs : 0;
            double baseDarkF = rates[4] > 0 ? baseRaw[4] * (rates[4] / 100.0) * bvs : 0;
            int basePhys = rates[0] > 0 ? (int)Math.Floor(basePhysF + 1e-6) : 0;
            int basePois = rates[5] > 0 ? (int)Math.Floor(baseRaw[5] * (rates[5] / 100.0) * bvs + 1e-6) : 0;
            int baseBld = rates[6] > 0 ? (int)Math.Floor(baseRaw[6] * (rates[6] / 100.0) * bvs + 1e-6) : 0;

            int strBonus = LookupCurveInt(StrDexCurve, b.Str);
            int dexBonus = LookupCurveInt(StrDexCurve, b.Dex);
            int magBonus = LookupCurveInt(MagLtnCurve, b.IntStat);
            int ltnBonus = LookupCurveInt(MagLtnCurve, b.Fth);
            int fireBonus = LookupCurveInt(FireCurve, b.IntStat + b.Fth);
            int darkBonus = LookupCurveInt(DarkCurve, Math.Min(b.IntStat, b.Fth));

            int sIdx = Math.Clamp(lv, 0, Math.Max(0, scale.Str.Length - 1));

            double effStr = (rates[0] > 0 && inf != InfusionType.Mundane) ? scale.Str[sIdx] * (rates[0] / 100.0) : 0;
            double effDex = (rates[0] > 0 && inf != InfusionType.Mundane) ? scale.Dex[sIdx] * (rates[0] / 100.0) : 0;
            double effEnch = (rates[0] > 0 && inf == InfusionType.Enchanted) ? scale.Ench[sIdx] * (rates[0] / 100.0) : 0;
            double effMag = rates[1] > 0 ? scale.Mag[sIdx] * (rates[1] / 100.0) : 0;
            double effLtn = rates[2] > 0 ? scale.Ltn[sIdx] * (rates[2] / 100.0) : 0;
            double effFire = rates[3] > 0 ? scale.Fire[sIdx] * (rates[3] / 100.0) : 0;
            double effDark = rates[4] > 0 ? scale.Dark[sIdx] * (rates[4] / 100.0) : 0;

            double physScale = 0;
            if (rates[0] > 0)
            {
                if (inf == InfusionType.Mundane)
                    physScale = GetMundaneBonus(b.LowestStat);
                else
                    physScale = effStr * strBonus + effDex * dexBonus + effEnch * magBonus;
            }

            // DS2 adds scaling to unfloored base damage per element before truncating to int
            int phys = rates[0] > 0 ? (int)Math.Floor(basePhysF + physScale + 1e-6) : 0;
            int mag = rates[1] > 0 ? (int)Math.Floor(baseMagF + effMag * magBonus + 1e-6) : 0;
            int ltn = rates[2] > 0 ? (int)Math.Floor(baseLtnF + effLtn * ltnBonus + 1e-6) : 0;
            int fire = rates[3] > 0 ? (int)Math.Floor(baseFireF + effFire * fireBonus + 1e-6) : 0;
            int dark = rates[4] > 0 ? (int)Math.Floor(baseDarkF + effDark * darkBonus + 1e-6) : 0;

            if (b.IncludeRings)
            {
                bool isInfusedElement = infIdx >= 1 && infIdx <= 6;

                if (b.RobLevel > 0 && basePhys > 0 && !w.IsCatalystOrRanged)
                {
                    int robRaw = b.RobLevel switch { 1 => 20, 2 => 35, _ => 50 };
                    double robMult = (!hasInnateElement && !isInfusedElement) ? 1.0
                        : (hasInnateElement && (!isInfusedElement || sameElementInfusion)) ? 0.80
                        : 0.50;
                    phys += (int)Math.Floor(robRaw * robMult);
                }

                if (b.FlynnsRing && basePhys > 0 && !w.IsCatalystOrRanged)
                    phys += GetFlynnBonus(b.Vit, b.DragonRingTier, b.RoyalSoldierTier);

                if (b.MagicClutch && mag > 0)
                    mag += (inf == InfusionType.Magic && !hasInnateElement) ? 15 : 30;
                if (b.LightningClutch && ltn > 0)
                    ltn += (inf == InfusionType.Lightning && !hasInnateElement) ? 15 : 30;
                if (b.FireClutch && fire > 0)
                    fire += (inf == InfusionType.Fire && !hasInnateElement) ? 15 : 30;
                if (b.DarkClutch && dark > 0)
                    dark += (inf == InfusionType.Dark && !hasInnateElement) ? 15 : 30;
            }

            int reqStrEff = b.TwoHanded ? b.Str * 2 : b.Str;
            bool meetsReq = reqStrEff >= w.Req[0] && b.Dex >= w.Req[1] && b.IntStat >= w.Req[2] && b.Fth >= w.Req[3];

            int total = phys + mag + fire + ltn + dark;
            int displayAr = w.IsCatalyst
                ? Math.Max(mag, Math.Max(ltn, Math.Max(fire, dark)))
                : total;

            string scalingText = BuildScalingText(inf, effStr, effDex, effEnch, effMag, effFire, effLtn, effDark);
            var (dmgTypeText, elemText, primaryElem) = BuildDamageProfile(w.Name, inf, phys, mag, fire, ltn, dark);

            return new ArResult(
                w, inf, lv, phys, mag, fire, ltn, dark, total, displayAr, basePois, baseBld,
                meetsReq, scalingText, dmgTypeText, elemText, primaryElem);
        }

        private static double CalculateContinuousAr(WeaponArDef w, InfusionType inf, int exactLevel, BuildInput b)
        {
            int infIdx = (int)inf;
            if (!w.Inf.TryGetValue(infIdx.ToString(), out var scale))
                return 0.0;

            int lv = w.MaxLv <= 0 ? 0 : Math.Clamp(exactLevel, 0, w.MaxLv);
            float t = w.MaxLv > 0 ? (float)lv / w.MaxLv : 0f;

            double[] baseRaw = new double[7];
            for (int i = 0; i < 7; i++)
                baseRaw[i] = w.Min[i] + (w.Max[i] - w.Min[i]) * t;

            ComputeRates(w, infIdx, out var rates, out bool hasInnateElement, out bool sameElementInfusion);

            double bvs = scale.BaseValueScale;
            double basePhys = rates[0] > 0 ? baseRaw[0] * (rates[0] / 100.0) * bvs : 0;
            double baseMag = rates[1] > 0 ? baseRaw[1] * (rates[1] / 100.0) * bvs : 0;
            double baseLtn = rates[2] > 0 ? baseRaw[2] * (rates[2] / 100.0) * bvs : 0;
            double baseFire = rates[3] > 0 ? baseRaw[3] * (rates[3] / 100.0) * bvs : 0;
            double baseDark = rates[4] > 0 ? baseRaw[4] * (rates[4] / 100.0) * bvs : 0;

            double strBonus = LookupCurveExact(StrDexCurve, b.Str);
            double dexBonus = LookupCurveExact(StrDexCurve, b.Dex);
            double magBonus = LookupCurveExact(MagLtnCurve, b.IntStat);
            double ltnBonus = LookupCurveExact(MagLtnCurve, b.Fth);
            double fireBonus = LookupCurveExact(FireCurve, b.IntStat + b.Fth);
            double darkBonus = LookupCurveExact(DarkCurve, Math.Min(b.IntStat, b.Fth));

            int sIdx = Math.Clamp(lv, 0, Math.Max(0, scale.Str.Length - 1));

            double effStr = (rates[0] > 0 && inf != InfusionType.Mundane) ? scale.Str[sIdx] * (rates[0] / 100.0) : 0;
            double effDex = (rates[0] > 0 && inf != InfusionType.Mundane) ? scale.Dex[sIdx] * (rates[0] / 100.0) : 0;
            double effEnch = (rates[0] > 0 && inf == InfusionType.Enchanted) ? scale.Ench[sIdx] * (rates[0] / 100.0) : 0;
            double effMag = rates[1] > 0 ? scale.Mag[sIdx] * (rates[1] / 100.0) : 0;
            double effLtn = rates[2] > 0 ? scale.Ltn[sIdx] * (rates[2] / 100.0) : 0;
            double effFire = rates[3] > 0 ? scale.Fire[sIdx] * (rates[3] / 100.0) : 0;
            double effDark = rates[4] > 0 ? scale.Dark[sIdx] * (rates[4] / 100.0) : 0;

            double physScale = 0;
            if (rates[0] > 0)
            {
                if (inf == InfusionType.Mundane)
                    physScale = GetMundaneBonus(b.LowestStat);
                else
                    physScale = effStr * strBonus + effDex * dexBonus + effEnch * magBonus;
            }

            double phys = basePhys + physScale;
            double mag = baseMag + effMag * magBonus;
            double ltn = baseLtn + effLtn * ltnBonus;
            double fire = baseFire + effFire * fireBonus;
            double dark = baseDark + effDark * darkBonus;

            if (b.IncludeRings)
            {
                bool isInfusedElement = infIdx >= 1 && infIdx <= 6;
                if (b.RobLevel > 0 && basePhys > 0 && !w.IsCatalystOrRanged)
                {
                    int robRaw = b.RobLevel switch { 1 => 20, 2 => 35, _ => 50 };
                    double robMult = (!hasInnateElement && !isInfusedElement) ? 1.0
                        : (hasInnateElement && (!isInfusedElement || sameElementInfusion)) ? 0.80
                        : 0.50;
                    phys += robRaw * robMult;
                }
                if (b.FlynnsRing && basePhys > 0 && !w.IsCatalystOrRanged)
                    phys += GetFlynnBonus(b.Vit, b.DragonRingTier, b.RoyalSoldierTier);

                if (b.MagicClutch && mag > 0) mag += (inf == InfusionType.Magic && !hasInnateElement) ? 15 : 30;
                if (b.LightningClutch && ltn > 0) ltn += (inf == InfusionType.Lightning && !hasInnateElement) ? 15 : 30;
                if (b.FireClutch && fire > 0) fire += (inf == InfusionType.Fire && !hasInnateElement) ? 15 : 30;
                if (b.DarkClutch && dark > 0) dark += (inf == InfusionType.Dark && !hasInnateElement) ? 15 : 30;
            }

            if (w.IsCatalyst)
                return Math.Max(mag, Math.Max(ltn, Math.Max(fire, dark)));

            return phys + mag + fire + ltn + dark;
        }

        public static ArResult? CalculateBest(WeaponArDef w, bool useMaxLevel, int exactLevel, BuildInput b)
        {
            ArResult? best = null;
            foreach (var inf in BestTieOrder)
            {
                if (!w.Inf.ContainsKey(((int)inf).ToString())) continue;
                var res = Calculate(w, inf, exactLevel, useMaxLevel, b);
                if (res != null && (best == null || res.DisplayAr > best.DisplayAr))
                    best = res;
            }
            return best;
        }

        public static List<ArResult> CalculateAllInfusions(WeaponArDef w, bool useMaxLevel, int exactLevel, BuildInput b)
        {
            var list = new List<ArResult>();
            foreach (var inf in BestTieOrder)
            {
                if (!w.Inf.ContainsKey(((int)inf).ToString())) continue;
                var res = Calculate(w, inf, exactLevel, useMaxLevel, b);
                if (res != null) list.Add(res);
            }
            return list.OrderByDescending(x => x.DisplayAr).ToList();
        }

        public static LevelAdvice? OptimizeTargets(
            IReadOnlyList<AdvisorTarget> targets,
            BuildInput b,
            int points,
            bool rebirthMode,
            StartingClassDef? rebirthClass,
            bool softcapStop,
            bool balancedHybrid)
        {
            if (targets.Count == 0) return null;

            int baseStr, baseDex, baseInt, baseFth;
            int bonStr, bonDex, bonInt, bonFth;
            int rebirthReqCost = 0;

            if (rebirthMode)
            {
                var cls = rebirthClass ?? StartingClasses[0];
                int reqStr = Math.Max(cls.Str, targets.Max(t => t.Weapon.Req[0]));
                int reqDex = Math.Max(cls.Dex, targets.Max(t => t.Weapon.Req[1]));
                int reqInt = Math.Max(cls.IntStat, targets.Max(t => t.Weapon.Req[2]));
                int reqFth = Math.Max(cls.Fth, targets.Max(t => t.Weapon.Req[3]));

                rebirthReqCost = (reqStr - cls.Str) + (reqDex - cls.Dex) + (reqInt - cls.IntStat) + (reqFth - cls.Fth);
                baseStr = reqStr;
                baseDex = reqDex;
                baseInt = reqInt;
                baseFth = reqFth;
                bonStr = bonDex = bonInt = bonFth = 0;
            }
            else
            {
                baseStr = Math.Clamp(b.Str - b.BonusStr, 1, 99);
                baseDex = Math.Clamp(b.Dex - b.BonusDex, 1, 99);
                baseInt = Math.Clamp(b.IntStat - b.BonusInt, 1, 99);
                baseFth = Math.Clamp(b.Fth - b.BonusFth, 1, 99);
                bonStr = b.BonusStr;
                bonDex = b.BonusDex;
                bonInt = b.BonusInt;
                bonFth = b.BonusFth;
            }

            points = Math.Clamp(points, 1, 150);
            int effectiveBudget = rebirthMode ? Math.Max(0, points - rebirthReqCost) : points;
            bool rebirthShort = rebirthMode && points < rebirthReqCost;

            BuildInput BuildWithDelta(int ds, int dd, int di, int df) => b with
            {
                Str = Math.Clamp(baseStr + ds + bonStr, 1, 99),
                Dex = Math.Clamp(baseDex + dd + bonDex, 1, 99),
                IntStat = Math.Clamp(baseInt + di + bonInt, 1, 99),
                Fth = Math.Clamp(baseFth + df + bonFth, 1, 99)
            };

            double EvalContinuousSum(int ds, int dd, int di, int df)
            {
                var nb = BuildWithDelta(ds, dd, di, df);
                double sum = 0.0;
                for (int i = 0; i < targets.Count; i++)
                    sum += CalculateContinuousAr(targets[i].Weapon, targets[i].Infusion, targets[i].Level, nb);
                return sum;
            }

            double baseCont = EvalContinuousSum(0, 0, 0, 0);
            var bestAtBudget = new (double SumVal, int Ds, int Dd, int Di, int Df)[effectiveBudget + 1];
            bestAtBudget[0] = (baseCont, 0, 0, 0, 0);

            if (effectiveBudget > 0)
            {
                if (targets.Count >= 2 && balancedHybrid)
                {
                    // Normalized Potential (Log/Nash) optimizer: prevents heavy weapons or catalysts from starving the partner weapon
                    double[] basePerTarget = new double[targets.Count];
                    double[] potPerTarget = new double[targets.Count];

                    int capS = baseStr < 40 ? 40 : Math.Min(99, baseStr + 20);
                    int capD = baseDex < 40 ? 40 : Math.Min(99, baseDex + 20);
                    int capI = baseInt < 40 ? 40 : Math.Min(99, baseInt + 20);
                    int capF = baseFth < 40 ? 40 : Math.Min(99, baseFth + 20);

                    var b0 = BuildWithDelta(0, 0, 0, 0);
                    var bCap = BuildWithDelta(capS - baseStr, capD - baseDex, capI - baseInt, capF - baseFth);
                    for (int i = 0; i < targets.Count; i++)
                    {
                        basePerTarget[i] = CalculateContinuousAr(targets[i].Weapon, targets[i].Infusion, targets[i].Level, b0);
                        double capAr = CalculateContinuousAr(targets[i].Weapon, targets[i].Infusion, targets[i].Level, bCap);
                        potPerTarget[i] = Math.Max(5.0, capAr - basePerTarget[i]);
                    }

                    double EvalBalancedUtil(int ds, int dd, int di, int df)
                    {
                        var nb = BuildWithDelta(ds, dd, di, df);
                        double u = 0.0;
                        for (int i = 0; i < targets.Count; i++)
                        {
                            double g = Math.Max(0.0, CalculateContinuousAr(targets[i].Weapon, targets[i].Infusion, targets[i].Level, nb) - basePerTarget[i]);
                            u += Math.Log(0.10 + g / potPerTarget[i]);
                        }
                        return u;
                    }

                    int[] baseArr = { baseStr, baseDex, baseInt, baseFth };

                    void Polish(int[] cur)
                    {
                        for (int iter = 0; iter < 24; iter++)
                        {
                            bool improved = false;
                            double cu = EvalBalancedUtil(cur[0], cur[1], cur[2], cur[3]);
                            for (int a = 0; a < 4; a++)
                            {
                                if (cur[a] <= 0) continue;
                                for (int c = 0; c < 4; c++)
                                {
                                    if (a == c) continue;
                                    int maxSh = Math.Min(cur[a], Math.Min(99 - (baseArr[c] + cur[c]), 10));
                                    for (int sh = 1; sh <= maxSh; sh++)
                                    {
                                        cur[a] -= sh;
                                        cur[c] += sh;
                                        double nu = EvalBalancedUtil(cur[0], cur[1], cur[2], cur[3]);
                                        if (nu > cu + 1e-9)
                                        {
                                            cu = nu;
                                            improved = true;
                                            break;
                                        }
                                        cur[a] += sh;
                                        cur[c] -= sh;
                                    }
                                    if (improved) break;
                                }
                                if (improved) break;
                            }
                            if (!improved) break;
                        }
                    }

                    var states = new int[effectiveBudget + 1][];
                    states[0] = new int[4];

                    for (int budget = 1; budget <= effectiveBudget; budget++)
                    {
                        // Candidate 1: +1 single stat from budget-1
                        int[] prev1 = states[budget - 1];
                        int[] bestState = (int[])prev1.Clone();
                        double bestU = EvalBalancedUtil(bestState[0], bestState[1], bestState[2], bestState[3]);

                        for (int a = 0; a < 4; a++)
                        {
                            if (baseArr[a] + prev1[a] >= 99) continue;
                            int[] cand = (int[])prev1.Clone();
                            cand[a]++;
                            double u = EvalBalancedUtil(cand[0], cand[1], cand[2], cand[3]);
                            if (u > bestU + 1e-12)
                            {
                                bestU = u;
                                bestState = cand;
                            }
                        }

                        // Candidate 2: +1 INT and +1 FTH from budget-2 (Dark pair)
                        if (budget >= 2)
                        {
                            int[] prev2 = states[budget - 2];
                            if (baseArr[2] + prev2[2] < 99 && baseArr[3] + prev2[3] < 99)
                            {
                                int[] cand = (int[])prev2.Clone();
                                cand[2]++;
                                cand[3]++;
                                double u = EvalBalancedUtil(cand[0], cand[1], cand[2], cand[3]);
                                if (u > bestU + 1e-12)
                                {
                                    bestU = u;
                                    bestState = cand;
                                }
                            }
                        }

                        Polish(bestState);
                        states[budget] = bestState;
                        double sumAr = EvalContinuousSum(bestState[0], bestState[1], bestState[2], bestState[3]);
                        bestAtBudget[budget] = (sumAr, bestState[0], bestState[1], bestState[2], bestState[3]);
                    }
                }
                else
                {
                    // Exact separable continuous AR optimizer (single weapon or Max Sum hybrid)
                    var bestSd = new (double Val, int Ds, int Dd)[effectiveBudget + 1];
                    var bestIf = new (double Val, int Di, int Df)[effectiveBudget + 1];

                    for (int k = 0; k <= effectiveBudget; k++)
                    {
                        bestSd[k] = (-1.0, 0, 0);
                        for (int ds = 0; ds <= k; ds++)
                        {
                            int dd = k - ds;
                            if (baseStr + ds > 99 || baseDex + dd > 99) continue;
                            double v = EvalContinuousSum(ds, dd, 0, 0);
                            if (v > bestSd[k].Val + 1e-9) bestSd[k] = (v, ds, dd);
                        }

                        bestIf[k] = (-1.0, 0, 0);
                        for (int di = 0; di <= k; di++)
                        {
                            int df = k - di;
                            if (baseInt + di > 99 || baseFth + df > 99) continue;
                            double v = EvalContinuousSum(0, 0, di, df);
                            if (v > bestIf[k].Val + 1e-9) bestIf[k] = (v, di, df);
                        }
                    }

                    for (int budget = 1; budget <= effectiveBudget; budget++)
                    {
                        double bestV = -1.0;
                        int bDs = 0, bDd = 0, bDi = 0, bDf = 0;
                        for (int k = 0; k <= budget; k++)
                        {
                            var sd = bestSd[k];
                            var ef = bestIf[budget - k];
                            if (sd.Val < 0 || ef.Val < 0) continue;

                            double combined = EvalContinuousSum(sd.Ds, sd.Dd, ef.Di, ef.Df);
                            if (combined > bestV + 1e-9)
                            {
                                bestV = combined;
                                bDs = sd.Ds;
                                bDd = sd.Dd;
                                bDi = ef.Di;
                                bDf = ef.Df;
                            }
                        }
                        bestAtBudget[budget] = bestV >= 0 ? (bestV, bDs, bDd, bDi, bDf) : bestAtBudget[budget - 1];
                    }
                }
            }

            int chosenBudget = 0;
            if (!softcapStop)
            {
                for (int budget = 1; budget <= effectiveBudget; budget++)
                {
                    if (bestAtBudget[budget].SumVal > bestAtBudget[chosenBudget].SumVal + 0.01)
                        chosenBudget = budget;
                }
            }
            else
            {
                const double minGainPerPt = 0.80;
                while (chosenBudget < effectiveBudget)
                {
                    double g1 = bestAtBudget[chosenBudget + 1].SumVal - bestAtBudget[chosenBudget].SumVal;
                    double g2 = (chosenBudget + 2 <= effectiveBudget)
                        ? (bestAtBudget[chosenBudget + 2].SumVal - bestAtBudget[chosenBudget].SumVal) / 2.0
                        : 0.0;

                    if (Math.Max(g1, g2) >= minGainPerPt)
                    {
                        chosenBudget++;
                    }
                    else
                    {
                        bool foundRamp = false;
                        int maxLook = Math.Min(25, effectiveBudget - chosenBudget);
                        for (int step = 2; step <= maxLook; step++)
                        {
                            double avg = (bestAtBudget[chosenBudget + step].SumVal - bestAtBudget[chosenBudget].SumVal) / step;
                            if (avg >= minGainPerPt)
                            {
                                chosenBudget += step;
                                foundRamp = true;
                                break;
                            }
                        }
                        if (!foundRamp) break;
                    }
                }
            }

            var chosen = bestAtBudget[chosenBudget];
            int bestDs = chosen.Ds, bestDd = chosen.Dd, bestDi = chosen.Di, bestDf = chosen.Df;
            int endStr = Math.Clamp(baseStr + bestDs, 1, 99);
            int endDex = Math.Clamp(baseDex + bestDd, 1, 99);
            int endInt = Math.Clamp(baseInt + bestDi, 1, 99);
            int endFth = Math.Clamp(baseFth + bestDf, 1, 99);

            bool fireFlexible = false;
            int elemPts = bestDi + bestDf;
            if (elemPts > 0 && bestDi != bestDf && baseInt + elemPts <= 99 && baseFth + elemPts <= 99)
            {
                double allInt = EvalContinuousSum(bestDs, bestDd, elemPts, 0);
                double allFth = EvalContinuousSum(bestDs, bestDd, 0, elemPts);
                if (Math.Abs(allInt - chosen.SumVal) < 0.01 && Math.Abs(allFth - chosen.SumVal) < 0.01)
                    fireFlexible = true;
            }

            double endCont = EvalContinuousSum(bestDs, bestDd, bestDi, bestDf);
            double nextS = endStr < 99 ? EvalContinuousSum(bestDs + 1, bestDd, bestDi, bestDf) - endCont : 0.0;
            double nextD = endDex < 99 ? EvalContinuousSum(bestDs, bestDd + 1, bestDi, bestDf) - endCont : 0.0;
            double nextI = endInt < 99 ? EvalContinuousSum(bestDs, bestDd, bestDi + 1, bestDf) - endCont : 0.0;
            double nextF = endFth < 99 ? EvalContinuousSum(bestDs, bestDd, bestDi, bestDf + 1) - endCont : 0.0;
            double nextDark2 = (endInt < 99 && endFth < 99)
                ? EvalContinuousSum(bestDs, bestDd, bestDi + 1, bestDf + 1) - endCont
                : 0.0;
            bool showDarkHint = nextDark2 > (nextI + nextF + 0.15);

            var startBuild = BuildWithDelta(0, 0, 0, 0);
            var endBuild = BuildWithDelta(bestDs, bestDd, bestDi, bestDf);
            var summaries = new List<TargetArSummary>(targets.Count);
            int startTotalInt = 0;
            int endTotalInt = 0;

            foreach (var t in targets)
            {
                int sAr = Calculate(t.Weapon, t.Infusion, t.Level, false, startBuild)?.DisplayAr ?? 0;
                int eAr = Calculate(t.Weapon, t.Infusion, t.Level, false, endBuild)?.DisplayAr ?? 0;
                startTotalInt += sAr;
                endTotalInt += eAr;
                summaries.Add(new TargetArSummary(t.Weapon, t.Infusion, t.Level, sAr, eAr));
            }

            return new LevelAdvice(
                baseStr, baseDex, baseInt, baseFth,
                endStr, endDex, endInt, endFth,
                startTotalInt, endTotalInt,
                nextS, nextD, nextI, nextF, nextDark2, showDarkHint,
                points, effectiveBudget,
                bestDs, bestDd, bestDi, bestDf, fireFlexible,
                Math.Max(0, effectiveBudget - chosenBudget),
                rebirthReqCost, rebirthShort,
                summaries);
        }

        private static string BuildScalingText(
            InfusionType inf, double s, double d, double ench, double m, double f, double l, double dk)
        {
            if (inf == InfusionType.Mundane) return "Lowest Stat";

            var parts = new List<string>(4);
            void Add(string tag, double val)
            {
                int pct = (int)Math.Round(val * 100.0);
                if (pct > 0) parts.Add($"{tag}:{pct}");
            }

            Add("S", s);
            Add("D", d);
            Add("Ench", ench);
            Add("M", m);
            Add("F", f);
            Add("L", l);
            Add("Dk", dk);

            return parts.Count > 0 ? string.Join(" ", parts) : "None";
        }

        private static (string DmgType, string ElemText, PrimaryElement Primary) BuildDamageProfile(
            string weaponName, InfusionType inf, int phys, int mag, int fire, int ltn, int dark)
        {
            var elems = new List<(string ShortTag, int Val, PrimaryElement Elem)>();
            if (ltn > 0) elems.Add(("Ltn", ltn, PrimaryElement.Lightning));
            if (dark > 0) elems.Add(("Dark", dark, PrimaryElement.Dark));
            if (mag > 0) elems.Add(("Mag", mag, PrimaryElement.Magic));
            if (fire > 0) elems.Add(("Fire", fire, PrimaryElement.Fire));

            if (elems.Count == 0)
                return ("Phys", "-", PrimaryElement.Physical);

            elems.Sort((a, b) => b.Val.CompareTo(a.Val));

            PrimaryElement primary = elems[0].Elem;
            if (weaponName.Contains("Drakeblood", StringComparison.OrdinalIgnoreCase) &&
                inf is InfusionType.Normal or InfusionType.Raw or InfusionType.Enchanted or InfusionType.Mundane)
            {
                primary = PrimaryElement.Physical;
            }

            string dmgType;
            if (phys > 0)
            {
                dmgType = elems.Count == 1
                    ? $"P/{elems[0].ShortTag}"
                    : $"P/{elems[0].ShortTag[0]}/{elems[1].ShortTag[0]}";
            }
            else
            {
                dmgType = elems.Count == 1
                    ? elems[0].ShortTag
                    : $"{elems[0].ShortTag}/{elems[1].ShortTag}";
            }

            string elemText = elems.Count == 1
                ? $"{elems[0].Val} {elems[0].ShortTag}"
                : $"{elems[0].Val}{elems[0].ShortTag[0]} + {elems[1].Val}{elems[1].ShortTag[0]}";

            return (dmgType, elemText, primary);
        }

        private static int GetMundaneBonus(int lowest)
        {
            lowest = Math.Clamp(lowest, 1, 99);
            if (lowest <= 20) return 50 + lowest * 6;
            if (lowest <= 30) return 170 + (lowest - 20) * 3;
            return 200 + (lowest - 30);
        }

        private static int LookupCurveInt((int Stat, double Bonus)[] curve, int stat) =>
            (int)Math.Floor(LookupCurveExact(curve, stat) + 1e-9);

        private static double LookupCurveExact((int Stat, double Bonus)[] curve, int stat)
        {
            if (stat <= curve[0].Stat) return curve[0].Bonus;
            if (stat >= curve[^1].Stat) return curve[^1].Bonus;

            for (int i = 0; i < curve.Length - 1; i++)
            {
                var (x0, y0) = curve[i];
                var (x1, y1) = curve[i + 1];
                if (stat >= x0 && stat <= x1)
                {
                    double frac = (double)(stat - x0) / (x1 - x0);
                    return y0 + (y1 - y0) * frac;
                }
            }
            return curve[^1].Bonus;
        }
    }
}