using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DS2LootOverlay
{
    public enum AppThemeId
    {
        DrangleicGold = 0,
        AbyssPurple = 1,
        EmberRed = 2,
        MoonlightBlue = 3,
        ShulvaEmerald = 4,
        CrimsonAsh = 5,
        ThreeCrowns = 6
    }

    public static class Ds2Theme
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;

        // Per-Theme Dark Surfaces
        public static Color BgCanvas { get; private set; } = Color.FromArgb(19, 18, 17);
        public static Color BgSidebar { get; private set; } = Color.FromArgb(13, 12, 12);
        public static Color BgTitleBar { get; private set; } = Color.FromArgb(10, 10, 10);
        public static Color BgSurface { get; private set; } = Color.FromArgb(27, 25, 24);
        public static Color BgSurfaceAlt { get; private set; } = Color.FromArgb(34, 31, 29);
        public static Color BgInput { get; private set; } = Color.FromArgb(39, 36, 33);
        public static Color Border { get; private set; } = Color.FromArgb(54, 49, 44);

        // Fixed Semantic Colors
        public static readonly Color Gold = Color.FromArgb(224, 186, 102);
        public static readonly Color GoldSoft = Color.FromArgb(176, 148, 86);
        public static readonly Color TextPrimary = Color.FromArgb(236, 234, 226);
        public static readonly Color TextMuted = Color.FromArgb(156, 160, 174);
        public static readonly Color TextDim = Color.FromArgb(98, 102, 118);
        public static readonly Color Success = Color.FromArgb(92, 214, 152);
        public static readonly Color Danger = Color.FromArgb(228, 112, 120);
        public static readonly Color Info = Color.FromArgb(110, 184, 255);

        // Dynamic Theme Accent Colors
        public static AppThemeId CurrentTheme { get; private set; } = AppThemeId.DrangleicGold;
        public static Color Accent { get; private set; } = Color.FromArgb(222, 184, 98);
        public static Color AccentSoft { get; private set; } = Color.FromArgb(174, 146, 82);
        public static Color AccentBg { get; private set; } = Color.FromArgb(46, 39, 24);
        public static Color BorderAccent { get; private set; } = Color.FromArgb(134, 108, 54);

        public static Color GoldBg => AccentBg;
        public static Color BorderGold => BorderAccent;

        public static void ApplyTheme(AppThemeId theme)
        {
            CurrentTheme = theme;
            switch (theme)
            {
                case AppThemeId.AbyssPurple: // Oolacile — Chasm of the Abyss
                    BgCanvas = Color.FromArgb(11, 10, 18);
                    BgSidebar = Color.FromArgb(7, 6, 12);
                    BgTitleBar = Color.FromArgb(5, 5, 9);
                    BgSurface = Color.FromArgb(18, 16, 29);
                    BgSurfaceAlt = Color.FromArgb(25, 22, 39);
                    BgInput = Color.FromArgb(30, 26, 46);
                    Border = Color.FromArgb(48, 41, 72);
                    Accent = Color.FromArgb(184, 148, 252);
                    AccentSoft = Color.FromArgb(144, 116, 208);
                    AccentBg = Color.FromArgb(34, 24, 56);
                    BorderAccent = Color.FromArgb(124, 92, 186);
                    break;

                case AppThemeId.EmberRed: // First Flame / Brume Ash
                    BgCanvas = Color.FromArgb(20, 14, 13);
                    BgSidebar = Color.FromArgb(14, 9, 9);
                    BgTitleBar = Color.FromArgb(10, 7, 7);
                    BgSurface = Color.FromArgb(29, 20, 18);
                    BgSurfaceAlt = Color.FromArgb(38, 26, 23);
                    BgInput = Color.FromArgb(44, 30, 27);
                    Border = Color.FromArgb(64, 43, 38);
                    Accent = Color.FromArgb(242, 134, 84);
                    AccentSoft = Color.FromArgb(196, 108, 70);
                    AccentBg = Color.FromArgb(52, 26, 19);
                    BorderAccent = Color.FromArgb(162, 80, 50);
                    break;

                case AppThemeId.MoonlightBlue: // Eleum / Moonlight
                    BgCanvas = Color.FromArgb(12, 18, 26);
                    BgSidebar = Color.FromArgb(8, 13, 20);
                    BgTitleBar = Color.FromArgb(6, 10, 16);
                    BgSurface = Color.FromArgb(18, 27, 39);
                    BgSurfaceAlt = Color.FromArgb(24, 35, 50);
                    BgInput = Color.FromArgb(29, 42, 59);
                    Border = Color.FromArgb(44, 64, 88);
                    Accent = Color.FromArgb(118, 208, 250);
                    AccentSoft = Color.FromArgb(88, 162, 202);
                    AccentBg = Color.FromArgb(20, 41, 58);
                    BorderAccent = Color.FromArgb(72, 136, 178);
                    break;

                case AppThemeId.ShulvaEmerald: // Sunken King — Shulva Sanctum
                    BgCanvas = Color.FromArgb(12, 20, 17);
                    BgSidebar = Color.FromArgb(8, 14, 12);
                    BgTitleBar = Color.FromArgb(6, 11, 9);
                    BgSurface = Color.FromArgb(18, 30, 25);
                    BgSurfaceAlt = Color.FromArgb(24, 39, 33);
                    BgInput = Color.FromArgb(29, 46, 39);
                    Border = Color.FromArgb(42, 68, 56);
                    Accent = Color.FromArgb(104, 218, 158);
                    AccentSoft = Color.FromArgb(82, 168, 124);
                    AccentBg = Color.FromArgb(19, 44, 33);
                    BorderAccent = Color.FromArgb(64, 146, 104);
                    break;

                case AppThemeId.CrimsonAsh: // Merged Ashen Steel Grey + Blood Crimson Particles
                    BgCanvas = Color.FromArgb(16, 17, 20);
                    BgSidebar = Color.FromArgb(11, 12, 15);
                    BgTitleBar = Color.FromArgb(8, 9, 12);
                    BgSurface = Color.FromArgb(24, 25, 30);
                    BgSurfaceAlt = Color.FromArgb(32, 33, 39);
                    BgInput = Color.FromArgb(37, 38, 45);
                    Border = Color.FromArgb(56, 57, 66);
                    Accent = Color.FromArgb(232, 86, 102);
                    AccentSoft = Color.FromArgb(186, 78, 92);
                    AccentBg = Color.FromArgb(44, 21, 27);
                    BorderAccent = Color.FromArgb(158, 56, 70);
                    break;

                case AppThemeId.ThreeCrowns: // Tri-DLC Hybrid (Shulva Emerald + Brume Ember + Eleum Frost)
                    BgCanvas = Color.FromArgb(14, 15, 18);
                    BgSidebar = Color.FromArgb(9, 10, 13);
                    BgTitleBar = Color.FromArgb(7, 8, 10);
                    BgSurface = Color.FromArgb(21, 23, 28);
                    BgSurfaceAlt = Color.FromArgb(28, 30, 37);
                    BgInput = Color.FromArgb(33, 36, 44);
                    Border = Color.FromArgb(50, 54, 64);
                    Accent = Color.FromArgb(232, 198, 124);
                    AccentSoft = Color.FromArgb(158, 190, 210);
                    AccentBg = Color.FromArgb(34, 32, 30);
                    BorderAccent = Color.FromArgb(138, 118, 76);
                    break;

                default: // Drangleic Stone & Gold
                    BgCanvas = Color.FromArgb(19, 18, 17);
                    BgSidebar = Color.FromArgb(13, 12, 12);
                    BgTitleBar = Color.FromArgb(10, 10, 10);
                    BgSurface = Color.FromArgb(27, 25, 24);
                    BgSurfaceAlt = Color.FromArgb(34, 31, 29);
                    BgInput = Color.FromArgb(39, 36, 33);
                    Border = Color.FromArgb(54, 49, 44);
                    Accent = Color.FromArgb(222, 184, 98);
                    AccentSoft = Color.FromArgb(174, 146, 82);
                    AccentBg = Color.FromArgb(46, 39, 24);
                    BorderAccent = Color.FromArgb(134, 108, 54);
                    break;
            }
        }

        public static string GetThemeLabel(AppThemeId theme) => theme switch
        {
            AppThemeId.AbyssPurple => "Oolacile Abyss (Void)",
            AppThemeId.EmberRed => "First Flame (Ember)",
            AppThemeId.MoonlightBlue => "Moonlight (Frost)",
            AppThemeId.ShulvaEmerald => "Shulva (Emerald Mist)",
            AppThemeId.CrimsonAsh => "Crimson Ash (Grey & Blood)",
            AppThemeId.ThreeCrowns => "Three Crowns (Tri-DLC)",
            _ => "Drangleic (Stone & Gold)"
        };

        /// <summary>
        /// Draws theme-specific atmospheric backdrop with fine ribbons & particles on the sidebar.
        /// </summary>
        public static void PaintAmbientBackdrop(Graphics g, Rectangle bounds, bool isSidebar)
        {
            if (bounds.Width <= 2 || bounds.Height <= 2) return;
            var prevMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color topCol = isSidebar ? BgSidebar : BgTitleBar;
            Color botCol = isSidebar
                ? Color.FromArgb(
                    Math.Clamp(BgSidebar.R + (CurrentTheme == AppThemeId.EmberRed ? 16 : 6), 0, 255),
                    Math.Clamp(BgSidebar.G + (CurrentTheme == AppThemeId.ShulvaEmerald || CurrentTheme == AppThemeId.MoonlightBlue ? 14 : 6), 0, 255),
                    Math.Clamp(BgSidebar.B + (CurrentTheme == AppThemeId.AbyssPurple || CurrentTheme == AppThemeId.MoonlightBlue || CurrentTheme == AppThemeId.ThreeCrowns ? 16 : 7), 0, 255))
                : BgSurface;

            using (var grad = new LinearGradientBrush(bounds, topCol, botCol, isSidebar ? LinearGradientMode.Vertical : LinearGradientMode.Horizontal))
                g.FillRectangle(grad, bounds);

            if (!isSidebar)
            {
                g.SmoothingMode = prevMode;
                return;
            }

            float w = bounds.Width;
            float h = bounds.Height;

            switch (CurrentTheme)
            {
                case AppThemeId.AbyssPurple:
                    DrawRadialMist(g, new PointF(w * 0.25f, h * 0.30f), w * 1.05f, Color.FromArgb(48, 102, 62, 186));
                    DrawRadialMist(g, new PointF(w * 0.80f, h * 0.68f), w * 1.15f, Color.FromArgb(44, 82, 52, 164));
                    DrawRadialMist(g, new PointF(w * 0.45f, h * 0.90f), w * 0.95f, Color.FromArgb(32, 152, 128, 224));

                    DrawAbyssRibbon(g, -10, h * 0.17f, w * 0.42f, h * 0.24f, w * 0.62f, h * 0.10f, w + 10, h * 0.20f, 3.0f);
                    DrawAbyssRibbon(g, -10, h * 0.57f, w * 0.35f, h * 0.50f, w * 0.68f, h * 0.66f, w + 10, h * 0.58f, 3.6f);
                    DrawAbyssRibbon(g, -10, h * 0.74f, w * 0.45f, h * 0.82f, w * 0.55f, h * 0.68f, w + 10, h * 0.77f, 3.2f);
                    DrawAbyssRibbon(g, -10, h * 0.91f, w * 0.38f, h * 0.86f, w * 0.72f, h * 0.95f, w + 10, h * 0.89f, 2.5f);

                    DrawHumanityWisp(g, w * 0.20f, h * 0.63f, 6.2f);
                    DrawHumanityWisp(g, w * 0.76f, h * 0.52f, 4.6f);
                    DrawHumanityWisp(g, w * 0.68f, h * 0.78f, 6.8f);
                    DrawHumanityWisp(g, w * 0.16f, h * 0.86f, 4.2f);
                    DrawHumanityWisp(g, w * 0.80f, h * 0.22f, 4.0f);
                    break;

                case AppThemeId.EmberRed:
                    DrawRadialMist(g, new PointF(w * 0.50f, h * 0.96f), w * 1.30f, Color.FromArgb(62, 224, 78, 32));
                    DrawRadialMist(g, new PointF(w * 0.22f, h * 0.64f), w * 0.90f, Color.FromArgb(34, 240, 122, 46));
                    DrawGlowRibbon(g, -10, h * 0.94f, w * 0.32f, h * 0.76f, w * 0.68f, h * 0.82f, w + 10, h * 0.62f, Color.FromArgb(68, 242, 108, 46), 3.6f);
                    DrawGlowRibbon(g, -10, h * 0.78f, w * 0.46f, h * 0.63f, w * 0.60f, h * 0.70f, w + 10, h * 0.48f, Color.FromArgb(50, 255, 152, 72), 2.8f);
                    DrawSpark(g, w * 0.22f, h * 0.76f, 2.1f, Color.FromArgb(175, 255, 158, 72));
                    DrawSpark(g, w * 0.70f, h * 0.60f, 1.8f, Color.FromArgb(155, 255, 188, 96));
                    DrawSpark(g, w * 0.44f, h * 0.85f, 2.3f, Color.FromArgb(180, 252, 126, 56));
                    DrawSpark(g, w * 0.80f, h * 0.80f, 1.7f, Color.FromArgb(140, 255, 142, 68));
                    DrawSpark(g, w * 0.30f, h * 0.48f, 1.5f, Color.FromArgb(115, 255, 174, 88));
                    break;

                case AppThemeId.MoonlightBlue:
                    DrawRadialMist(g, new PointF(w * 0.14f, h * 0.12f), w * 1.20f, Color.FromArgb(50, 92, 182, 242));
                    DrawRadialMist(g, new PointF(w * 0.85f, h * 0.78f), w * 1.00f, Color.FromArgb(36, 74, 156, 224));
                    DrawGlowRibbon(g, -12, h * 0.10f, w * 0.35f, h * 0.25f, w * 0.65f, h * 0.38f, w + 12, h * 0.55f, Color.FromArgb(56, 142, 214, 255), 3.4f);
                    DrawGlowRibbon(g, -12, h * 0.46f, w * 0.38f, h * 0.61f, w * 0.66f, h * 0.74f, w + 12, h * 0.90f, Color.FromArgb(44, 118, 198, 248), 2.8f);
                    DrawSpark(g, w * 0.76f, h * 0.18f, 1.9f, Color.FromArgb(145, 196, 240, 255));
                    DrawSpark(g, w * 0.24f, h * 0.60f, 1.8f, Color.FromArgb(125, 170, 230, 255));
                    DrawSpark(g, w * 0.68f, h * 0.74f, 2.1f, Color.FromArgb(135, 206, 244, 255));
                    DrawSpark(g, w * 0.18f, h * 0.84f, 1.6f, Color.FromArgb(110, 182, 234, 255));
                    break;

                case AppThemeId.ShulvaEmerald:
                    DrawRadialMist(g, new PointF(w * 0.28f, h * 0.24f), w * 1.05f, Color.FromArgb(46, 48, 168, 112));
                    DrawRadialMist(g, new PointF(w * 0.76f, h * 0.82f), w * 1.10f, Color.FromArgb(42, 66, 186, 126));
                    DrawGlowRibbon(g, -10, h * 0.55f, w * 0.36f, h * 0.46f, w * 0.66f, h * 0.65f, w + 10, h * 0.56f, Color.FromArgb(58, 92, 214, 148), 3.4f);
                    DrawGlowRibbon(g, -10, h * 0.80f, w * 0.40f, h * 0.88f, w * 0.65f, h * 0.73f, w + 10, h * 0.83f, Color.FromArgb(46, 148, 224, 152), 2.8f);
                    DrawSpark(g, w * 0.22f, h * 0.64f, 1.9f, Color.FromArgb(150, 134, 244, 178));
                    DrawSpark(g, w * 0.76f, h * 0.56f, 1.8f, Color.FromArgb(135, 212, 232, 136));
                    DrawSpark(g, w * 0.58f, h * 0.82f, 2.0f, Color.FromArgb(145, 116, 236, 168));
                    DrawSpark(g, w * 0.20f, h * 0.88f, 1.6f, Color.FromArgb(120, 154, 242, 188));
                    break;

                case AppThemeId.CrimsonAsh:
                    // Cool steel-grey ash backdrop + sharp crimson blood silk strands & glowing red sparks
                    DrawRadialMist(g, new PointF(w * 0.28f, h * 0.22f), w * 1.05f, Color.FromArgb(30, 176, 186, 204));
                    DrawRadialMist(g, new PointF(w * 0.74f, h * 0.78f), w * 1.15f, Color.FromArgb(44, 196, 38, 58));
                    DrawGlowRibbon(g, -10, h * 0.58f, w * 0.36f, h * 0.50f, w * 0.66f, h * 0.68f, w + 10, h * 0.60f, Color.FromArgb(66, 224, 58, 78), 3.4f);
                    DrawGlowRibbon(g, -10, h * 0.84f, w * 0.42f, h * 0.76f, w * 0.68f, h * 0.89f, w + 10, h * 0.80f, Color.FromArgb(44, 198, 206, 222), 2.5f);
                    DrawSpark(g, w * 0.22f, h * 0.66f, 2.1f, Color.FromArgb(185, 244, 72, 92));
                    DrawSpark(g, w * 0.76f, h * 0.56f, 1.8f, Color.FromArgb(165, 255, 102, 118));
                    DrawSpark(g, w * 0.52f, h * 0.86f, 2.2f, Color.FromArgb(180, 232, 56, 76));
                    DrawSpark(g, w * 0.82f, h * 0.78f, 1.7f, Color.FromArgb(150, 248, 86, 104));
                    DrawSpark(g, w * 0.30f, h * 0.44f, 1.5f, Color.FromArgb(115, 220, 226, 238));
                    break;

                case AppThemeId.ThreeCrowns:
                    // Tri-DLC Hybrid: Sunken Emerald (top) + Brume Ember (mid) + Eleum Frost (bottom)
                    DrawRadialMist(g, new PointF(w * 0.22f, h * 0.16f), w * 1.00f, Color.FromArgb(44, 56, 186, 124));
                    DrawRadialMist(g, new PointF(w * 0.78f, h * 0.54f), w * 1.05f, Color.FromArgb(46, 234, 102, 46));
                    DrawRadialMist(g, new PointF(w * 0.34f, h * 0.88f), w * 1.15f, Color.FromArgb(48, 86, 182, 244));

                    DrawGlowRibbon(g, -10, h * 0.18f, w * 0.38f, h * 0.25f, w * 0.66f, h * 0.12f, w + 10, h * 0.21f, Color.FromArgb(56, 94, 218, 152), 3.0f);
                    DrawGlowRibbon(g, -10, h * 0.57f, w * 0.36f, h * 0.49f, w * 0.64f, h * 0.65f, w + 10, h * 0.56f, Color.FromArgb(62, 246, 122, 58), 3.2f);
                    DrawGlowRibbon(g, -10, h * 0.85f, w * 0.42f, h * 0.91f, w * 0.66f, h * 0.78f, w + 10, h * 0.86f, Color.FromArgb(58, 122, 206, 252), 3.2f);

                    DrawSpark(g, w * 0.78f, h * 0.16f, 1.8f, Color.FromArgb(155, 124, 242, 174));
                    DrawSpark(g, w * 0.22f, h * 0.54f, 1.9f, Color.FromArgb(165, 255, 148, 72));
                    DrawSpark(g, w * 0.74f, h * 0.64f, 1.8f, Color.FromArgb(155, 255, 174, 90));
                    DrawSpark(g, w * 0.24f, h * 0.84f, 2.0f, Color.FromArgb(160, 166, 228, 255));
                    DrawSpark(g, w * 0.72f, h * 0.88f, 1.8f, Color.FromArgb(150, 188, 236, 255));
                    break;

                default:
                    DrawRadialMist(g, new PointF(w * 0.50f, h * 0.10f), w * 1.10f, Color.FromArgb(38, 212, 168, 76));
                    DrawRadialMist(g, new PointF(w * 0.50f, h * 0.88f), w * 1.05f, Color.FromArgb(34, 184, 140, 62));
                    DrawGlowRibbon(g, -10, h * 0.58f, w * 0.36f, h * 0.51f, w * 0.64f, h * 0.66f, w + 10, h * 0.60f, Color.FromArgb(52, 224, 184, 96), 3.2f);
                    DrawGlowRibbon(g, -10, h * 0.84f, w * 0.40f, h * 0.78f, w * 0.66f, h * 0.89f, w + 10, h * 0.82f, Color.FromArgb(42, 204, 162, 78), 2.6f);
                    DrawSpark(g, w * 0.76f, h * 0.62f, 1.8f, Color.FromArgb(135, 242, 204, 114));
                    DrawSpark(g, w * 0.22f, h * 0.76f, 1.9f, Color.FromArgb(125, 230, 190, 102));
                    DrawSpark(g, w * 0.56f, h * 0.86f, 1.6f, Color.FromArgb(115, 238, 198, 110));
                    break;
            }

            g.SmoothingMode = prevMode;
        }

        private static void DrawRadialMist(Graphics g, PointF center, float radius, Color innerColor)
        {
            if (radius <= 2f) return;
            using var path = new GraphicsPath();
            path.AddEllipse(center.X - radius, center.Y - radius, radius * 2f, radius * 2f);
            using var pgb = new PathGradientBrush(path)
            {
                CenterPoint = center,
                CenterColor = innerColor,
                SurroundColors = new[] { Color.FromArgb(0, innerColor) }
            };
            g.FillPath(pgb, path);
        }

        private static void DrawAbyssRibbon(Graphics g, float x1, float y1, float cx1, float cy1, float cx2, float cy2, float x2, float y2, float thickness)
        {
            using (var outer = new Pen(Color.FromArgb(34, 152, 118, 228), thickness * 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(outer, x1, y1, cx1, cy1, cx2, cy2, x2, y2);
            using (var core = new Pen(Color.FromArgb(200, 4, 3, 8), thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(core, x1, y1, cx1, cy1, cx2, cy2, x2, y2);
            using (var highlight = new Pen(Color.FromArgb(74, 214, 206, 248), 0.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(highlight, x1, y1 - thickness * 0.45f, cx1, cy1 - thickness * 0.45f, cx2, cy2 - thickness * 0.45f, x2, y2 - thickness * 0.45f);
        }

        private static void DrawGlowRibbon(Graphics g, float x1, float y1, float cx1, float cy1, float cx2, float cy2, float x2, float y2, Color col, float thickness)
        {
            using (var soft = new Pen(Color.FromArgb(col.A / 3, col), thickness * 2.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(soft, x1, y1, cx1, cy1, cx2, cy2, x2, y2);
            using (var inner = new Pen(col, Math.Max(1.0f, thickness * 0.42f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(inner, x1, y1, cx1, cy1, cx2, cy2, x2, y2);
        }

        private static void DrawHumanityWisp(Graphics g, float cx, float cy, float size)
        {
            DrawRadialMist(g, new PointF(cx, cy), size * 2.8f, Color.FromArgb(58, 214, 204, 250));
            using var path = new GraphicsPath();
            path.AddEllipse(cx - size * 0.55f, cy - size * 0.95f, size * 1.1f, size * 1.9f);
            using (var core = new SolidBrush(Color.FromArgb(230, 5, 4, 9)))
                g.FillPath(core, path);
            using (var rim = new Pen(Color.FromArgb(135, 228, 220, 252), 1.0f))
                g.DrawPath(rim, path);
        }

        private static void DrawSpark(Graphics g, float x, float y, float r, Color col)
        {
            DrawRadialMist(g, new PointF(x, y), r * 4.2f, Color.FromArgb(col.A / 3, col));
            using var b = new SolidBrush(col);
            g.FillEllipse(b, x - r, y - r, r * 2f, r * 2f);
        }

        public static void EnableDarkTitleBar(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref useDark, sizeof(int));
            }
            catch { }
        }

        public static void StylePrimaryButton(Button btn, bool active)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.Cursor = Cursors.Hand;
            if (active)
            {
                btn.BackColor = AccentBg;
                btn.ForeColor = Accent;
                btn.FlatAppearance.BorderColor = BorderAccent;
            }
            else
            {
                btn.BackColor = BgSurface;
                btn.ForeColor = TextMuted;
                btn.FlatAppearance.BorderColor = Border;
            }
        }

        public static void StyleActionButton(Button btn, Color accent, bool subtle = false)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.Cursor = Cursors.Hand;
            btn.ForeColor = accent;
            btn.BackColor = subtle ? BgSurface : Color.FromArgb(
                Math.Clamp(20 + accent.R / 9, 22, 56),
                Math.Clamp(20 + accent.G / 9, 22, 56),
                Math.Clamp(25 + accent.B / 9, 26, 62));
            btn.FlatAppearance.BorderColor = Color.FromArgb(
                Math.Clamp(40 + accent.R / 4, 46, 132),
                Math.Clamp(40 + accent.G / 4, 46, 132),
                Math.Clamp(48 + accent.B / 4, 52, 142));
        }

        public static void StyleCombo(ComboBox cmb, Color? foreColor = null)
        {
            cmb.DropDownStyle = ComboBoxStyle.DropDownList;
            cmb.BackColor = BgInput;
            cmb.ForeColor = foreColor ?? TextPrimary;
            cmb.FlatStyle = FlatStyle.Flat;
        }

        public static void StyleTextBox(TextBox txt)
        {
            txt.BackColor = BgInput;
            txt.ForeColor = TextPrimary;
            txt.BorderStyle = BorderStyle.FixedSingle;
        }

        public static Color GetScalingTokenColor(string token)
        {
            if (token.StartsWith("S:", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(240, 178, 114);
            if (token.StartsWith("D:", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(118, 214, 152);
            if (token.StartsWith("M:", StringComparison.OrdinalIgnoreCase)) return Color.DeepSkyBlue;
            if (token.StartsWith("F:", StringComparison.OrdinalIgnoreCase)) return Color.Coral;
            if (token.StartsWith("L:", StringComparison.OrdinalIgnoreCase)) return Color.Gold;
            if (token.StartsWith("Dk:", StringComparison.OrdinalIgnoreCase)) return Color.MediumPurple;
            if (token.StartsWith("Ench:", StringComparison.OrdinalIgnoreCase)) return Color.MediumTurquoise;
            return TextMuted;
        }
    }

    public static class AreaWeaknessCatalog
    {
        private static readonly (string Keyword, string Weakness, string Tip)[] Rules =
        {
            ("Things Betwixt",            "Strike / Fire",        ""),
            ("Majula",                    "Hub (Safe)",           ""),
            ("Forest of Fallen Giants",   "Strike / Fire",        "Pursuer & armored hollows weak to Strike"),
            ("Heide's Tower of Flame",    "Strike / Ltn",         "Old Knights melt to Strike"),
            ("Cathedral of Blue",         "Strike / Dark",        "Avoid Ltn on Dragonslayer"),
            ("No-Man's Wharf",            "Fire / Ltn",           "Bring Torch for Darkstalkers"),
            ("Lost Bastille",             "Strike / Ltn",         "Sentinels weak to Strike & Ltn"),
            ("Sinner's Rise",             "Ltn / Strike",         "Water boosts Lightning"),
            ("Belfry Luna",               "Strike / Ltn",         "Gargoyles weak to Strike & Ltn"),
            ("Huntsman's Copse",          "Strike / Fire",        "Skeletons weak to Strike"),
            ("Undead Purgatory",          "Strike / Ltn",         "Kill Necromancers first"),
            ("Harvest Valley",            "Fire / Strike",        "Poison resist helps"),
            ("Earthen Peak",              "Fire / Ltn",           "Burn windmill for Mytha"),
            ("Iron Keep",                 "Strike / Ltn",         "Alonne Knights weak to Strike; avoid Fire"),
            ("Belfry Sol",                "Strike / Magic",       ""),
            ("Shaded Woods",              "Physical / Fire",      "Lions resist elements"),
            ("Doors of Pharros",          "Ltn / Fire",           "Water boosts Lightning"),
            ("Brightstone Cove",          "Fire / Thrust",        "Torch repels spiders"),
            ("Grave of Saints",           "Fire / Slash",         "AoE / Fire clears rats"),
            ("The Gutter",                "Fire / Slash",         "Bring Torch"),
            ("Black Gulch",               "Fire / Ltn",           "Fire ignites oil pools"),
            ("Drangleic Castle",          "Strike / Magic",       "LGK resists Ltn"),
            ("Throne of Want",            "Ltn / Strike",         "Bring Dark resist for Nashandra"),
            ("Shrine of Amana",           "Ltn / Bow",            "Water boosts Lightning"),
            ("Undead Crypt",              "Ltn / Strike",         "Avoid Dark"),
            ("Aldia's Keep",              "Ltn / Dark",           ""),
            ("Dragon Aerie",              "Ltn / Magic",          "Drakes weak to Lightning"),
            ("Dragon Shrine",             "Strike / Ltn",         "Drakekeepers weak to Strike"),
            ("Giant Memories",            "Dark / Fire",          "Giant Lord weak to Dark"),
            ("Dragon Memories",           "Lore Area",            ""),
            ("Dark Chasm of Old",         "Fire / Ltn",           "Avoid Dark on Darklurker"),
            ("Shulva",                    "Strike / Physical",    "DLC mobs have high elem resist"),
            ("Dragon's Sanctum",          "Strike / Physical",    "DLC mobs have high elem resist"),
            ("Dragon's Rest",             "Physical / Ltn",       "Sinh resists Fire & Poison"),
            ("Cave of the Dead",          "Strike / Slash",       ""),
            ("Brume Tower",               "Strike / Ltn",         "Avoid Fire"),
            ("Iron Passage",              "Strike / Poison",      "Blue Smelter: Poison & Strike"),
            ("Memory of the Old Iron",    "Strike / Ltn",         "Alonne weak to Strike & Ltn"),
            ("Frozen Eleum Loyce",        "Strike / Fire",        "Golems weak to Strike; Aava weak to Fire"),
            ("Grand Cathedral",           "Strike / Ltn",         "Free all 4 Loyce Knights"),
            ("Frigid Outskirts",          "Strike / Fire",        "Stone Ring staggers horses"),
            ("Old Chaos",                 "Strike / Ltn",         ""),
            ("Memory of the King",        "Lore Area",            "")
        };

        public static (string Weakness, string Tip) Lookup(string? area)
        {
            if (string.IsNullOrWhiteSpace(area)) return ("-", "");
            foreach (var r in Rules)
            {
                if (area.Contains(r.Keyword, StringComparison.OrdinalIgnoreCase))
                    return (r.Weakness, r.Tip);
            }
            return ("-", "");
        }
    }
}