using System.Drawing;

namespace IisDark.Hook
{
    internal static class ThemePalette
    {
        internal const int Revision = 1;

        internal static readonly Color Background = Color.FromArgb(30, 30, 30);
        internal static readonly Color Surface = Color.FromArgb(45, 45, 48);
        internal static readonly Color SurfaceAlt = Color.FromArgb(38, 38, 42);
        internal static readonly Color SurfaceRaised = Color.FromArgb(58, 58, 65);
        internal static readonly Color SurfaceFocused = Color.FromArgb(52, 52, 57);
        internal static readonly Color ToolStripBackground = Color.FromArgb(40, 40, 44);
        internal static readonly Color Text = Color.FromArgb(238, 238, 238);
        internal static readonly Color TextDisabled = Color.FromArgb(140, 140, 146);
        internal static readonly Color Border = Color.FromArgb(80, 80, 86);
        internal static readonly Color Accent = Color.FromArgb(86, 178, 255);
        internal static readonly Color AccentHover = Color.FromArgb(160, 210, 255);
        internal static readonly Color AccentVisited = Color.FromArgb(130, 187, 239);
        internal static readonly Color Selection = Color.FromArgb(38, 79, 120);
        internal static readonly Color Hover = Color.FromArgb(55, 55, 61);
        internal static readonly Color Pressed = Color.FromArgb(70, 70, 78);
        internal static readonly Color Error = Color.FromArgb(240, 105, 105);
        internal static readonly Color Warning = Color.FromArgb(232, 181, 92);
        internal static readonly Color AlertBackground = Color.FromArgb(48, 43, 32);
        internal static readonly Color AlertBorder = Color.FromArgb(135, 112, 68);
    }

    internal enum ThemeStrategy
    {
        Unprocessed,
        Properties,
        OwnerDraw,
        Subclassing,
        CustomRender,
        Unsupported,
        Investigate
    }

    internal enum ThemeState
    {
        Unprocessed,
        Themed,
        Partial,
        Failed,
        Unsupported,
        Investigate
    }
}
