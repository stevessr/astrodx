using System;
using System.Collections.Generic;

namespace AstroDX.Runtime.Content
{
    /// <summary>One app-rendered backdrop: a procedural panorama generated at selection time.</summary>
    public sealed class BuiltInTheme
    {
        public string Id = string.Empty;
        public string Label = string.Empty;
        public ColorSpec Sky = new();
        public ColorSpec Horizon = new();
        public ColorSpec Ground = new();
        public int Stars;
        public float StarBrightness;

        /// <summary>RGB triplet in 0..255 so catalogs read like palette files.</summary>
        public sealed class ColorSpec
        {
            public byte R;
            public byte G;
            public byte B;
            public byte A = 255;

            public UnityEngine.Color32 ToColor() => new UnityEngine.Color32(R, G, B, A);
        }
    }

    /// <summary>
    ///     The built-in rendered themes. They are drawn by the app itself (a procedural equirectangular
    ///     panorama painted once onto the background dome), so they never depend on PICO scene packages,
    ///     WRITE_SECURE_SETTINGS grants, or passthrough staying off — any headset, any OS update.
    /// </summary>
    public static class BuiltInThemes
    {
        /// <summary>Stable id stored in settings; appended entries must keep existing indexes.</summary>
        public static readonly BuiltInTheme[] Catalog =
        {
            new()
            {
                Id = "dusk",
                Label = "Dusk Sky",
                Sky = new() { R = 24, G = 20, B = 62 },
                Horizon = new() { R = 214, G = 108, B = 74 },
                Ground = new() { R = 12, G = 12, B = 26 },
                Stars = 900,
                StarBrightness = 0.9f
            },
            new()
            {
                Id = "midnight",
                Label = "Midnight Arcade",
                Sky = new() { R = 6, G = 10, B = 30 },
                Horizon = new() { R = 44, G = 82, B = 154 },
                Ground = new() { R = 4, G = 6, B = 16 },
                Stars = 1400,
                StarBrightness = 1.0f
            },
            new()
            {
                Id = "aurora",
                Label = "Aurora Room",
                Sky = new() { R = 10, G = 46, B = 44 },
                Horizon = new() { R = 88, G = 214, B = 168 },
                Ground = new() { R = 6, G = 20, B = 22 },
                Stars = 700,
                StarBrightness = 0.8f
            },
            new()
            {
                Id = "sunset",
                Label = "Sunset Boardwalk",
                Sky = new() { R = 84, G = 44, B = 120 },
                Horizon = new() { R = 240, G = 148, B = 96 },
                Ground = new() { R = 40, G = 24, B = 44 },
                Stars = 0,
                StarBrightness = 0f
            },
            new()
            {
                Id = "ink",
                Label = "Ink Black",
                Sky = new() { R = 8, G = 8, B = 10 },
                Horizon = new() { R = 24, G = 26, B = 34 },
                Ground = new() { R = 4, G = 4, B = 6 },
                Stars = 0,
                StarBrightness = 0f
            },
            new()
            {
                Id = "neon-hall",
                Label = "Neon Arcade Hall",
                Sky = new() { R = 18, G = 8, B = 42 },
                Horizon = new() { R = 255, G = 20, B = 147 },
                Ground = new() { R = 10, G = 5, B = 20 },
                Stars = 1200,
                StarBrightness = 0.85f
            },
            new()
            {
                Id = "retro-arcade",
                Label = "Retro Arcade Row",
                Sky = new() { R = 32, G = 16, B = 48 },
                Horizon = new() { R = 255, G = 165, B = 0 },
                Ground = new() { R = 24, G = 12, B = 28 },
                Stars = 800,
                StarBrightness = 0.7f
            },
            new()
            {
                Id = "game-center-dusk",
                Label = "Game Center Dusk",
                Sky = new() { R = 48, G = 24, B = 72 },
                Horizon = new() { R = 255, G = 140, B = 100 },
                Ground = new() { R = 30, G = 20, B = 35 },
                Stars = 600,
                StarBrightness = 0.75f
            },
            new()
            {
                Id = "arcade-carpet",
                Label = "Arcade Carpet Night",
                Sky = new() { R = 12, G = 8, B = 28 },
                Horizon = new() { R = 128, G = 60, B = 180 },
                Ground = new() { R = 56, G = 24, B = 44 },
                Stars = 1100,
                StarBrightness = 0.9f
            },
            new()
            {
                Id = "skylight-gaming",
                Label = "Skylight Gaming Lounge",
                Sky = new() { R = 60, G = 70, B = 90 },
                Horizon = new() { R = 180, G = 200, B = 220 },
                Ground = new() { R = 40, G = 45, B = 55 },
                Stars = 400,
                StarBrightness = 0.6f
            },
            new()
            {
                Id = "late-night-arcade",
                Label = "Late Night Game City",
                Sky = new() { R = 8, G = 4, B = 20 },
                Horizon = new() { R = 200, G = 50, B = 255 },
                Ground = new() { R = 6, G = 3, B = 12 },
                Stars = 1500,
                StarBrightness = 1.0f
            }
        };

        /// <summary>Looks a theme up by id; unknown ids fall back to the first entry.</summary>
        public static BuiltInTheme Find(string id)
        {
            foreach (var theme in Catalog)
            {
                if (string.Equals(theme.Id, id, StringComparison.Ordinal))
                    return theme;
            }
            return Catalog.Length > 0 ? Catalog[0] : null;
        }

        /// <summary>Index of a theme id, or -1 when unknown.</summary>
        public static int IndexOf(string id)
        {
            for (int i = 0; i < Catalog.Length; i++)
            {
                if (string.Equals(Catalog[i].Id, id, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        /// <summary>Wraps every catalog entry as a selectable background option.</summary>
        public static IEnumerable<BackgroundOption> Options()
        {
            foreach (var theme in Catalog)
                yield return BackgroundOption.BuiltIn(theme.Label, theme.Id);
        }
    }
}
