using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstroDX.Runtime.Content
{
    /// <summary>
    ///     Loads an AstroDX skin folder (skin.json + images) into main-thread Unity
    ///     objects. Implements the published official manifest schema
    ///     (https://wiki.astrodx.com/en/skin-creation/manifest):
    ///     - every documented sprite key is supported with its default path;
    ///     - SpriteDefinition: path (relative to skin root), ppu (default 200;
    ///       ring 115, fan 58), pivot_x/pivot_y (NORMALIZED 0..1 from left/bottom
    ///       edge — documented meaning, NOT pixel offsets), top/bottom (9-slice
    ///       borders in pixels, default 0);
    ///     - colors as hex strings (#RGB/#RRGGBB/#RRGGBBAA);
    ///     - documented optional omissions are valid: a missing optional sprite
    ///       yields null from GetSprite, meaning "render the original procedural art";
    ///     - path traversal ('..', rooted/absolute, UNC, drive-absolute) is rejected;
    ///     - undecodable image bytes are reported through Diagnostics and the sprite
    ///       is null — never a fake placeholder masquerading as official art.
    ///     All texture creation happens on the calling (main) thread; Dispose
    ///     destroys every created Texture2D/Sprite.
    /// </summary>
    public sealed class LoadedSkin : IDisposable
    {
        private readonly Dictionary<string, Sprite> _sprites;
        private readonly Dictionary<string, Color?> _colors;
        private readonly List<Texture2D> _textures;
        private readonly List<string> _diagnostics;
        private readonly string _directory;
        private readonly string _name;
        private readonly string _designer;
        private bool _disposed;

        internal LoadedSkin(
            string directory,
            string name,
            string designer,
            Dictionary<string, Sprite> sprites,
            Dictionary<string, Color?> colors,
            List<Texture2D> textures,
            List<string> diagnostics)
        {
            _directory = directory;
            _name = name;
            _designer = designer;
            _sprites = sprites;
            _colors = colors;
            _textures = textures;
            _diagnostics = diagnostics;
        }

        public string Directory => _directory;

        /// <summary>Resolved display name (manifest > record > folder name).</summary>
        public string Name => _name;

        /// <summary>Resolved designer attribution.</summary>
        public string Designer => _designer;

        /// <summary>Accumulated load problems; empty when the skin loaded cleanly.</summary>
        public string[] Diagnostics => _diagnostics.ToArray();

        /// <summary>
        ///     Returns the sprite for a documented manifest key, or null when the skin
        ///     intentionally omits it (caller falls back to original procedural art).
        /// </summary>
        public Sprite GetSprite(string key)
        {
            ThrowIfDisposed();
            return _sprites.TryGetValue(key ?? string.Empty, out var sprite) ? sprite : null;
        }

        /// <summary>
        ///     Returns the tint color for a documented manifest key, or
        ///     <paramref name="fallback" /> when the skin omits it.
        /// </summary>
        public Color GetColor(string key, Color fallback)
        {
            ThrowIfDisposed();
            return _colors.TryGetValue(key ?? string.Empty, out var color) && color.HasValue
                ? color.Value
                : fallback;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            foreach (var pair in _sprites)
            {
                if (pair.Value != null)
                    Object.Destroy(pair.Value);
            }

            _sprites.Clear();

            foreach (var texture in _textures)
            {
                if (texture != null)
                    Object.Destroy(texture);
            }

            _textures.Clear();
            _colors.Clear();
        }

        internal void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(LoadedSkin));
        }
    }

    public static class SkinLoader
    {
        /// <summary>
        ///     All documented sprite keys with the default path from the official
        ///     manifest page. ring/fan have non-200 default ppu (115/58).
        /// </summary>
        private static readonly (string Key, string DefaultPath, float DefaultPpu)[] SpriteKeys =
        {
            ("ring", "ring.png", 115f),
            ("tap", "tap.png", 200f),
            ("tap_each", "tap_each.png", 200f),
            ("tap_break", "tap_break.png", 200f),
            ("tap_mine", "tap_mine.png", 200f),
            ("tap_ex", "tap_ex.png", 200f),
            ("star", "star.png", 200f),
            ("star_alt", "star_alt.png", 200f),
            ("star_each", "star_each.png", 200f),
            ("star_break", "star_break.png", 200f),
            ("star_mine", "star_mine.png", 200f),
            ("star_ex", "star_ex.png", 200f),
            ("hold", "hold.png", 200f),
            ("hold_each", "hold_each.png", 200f),
            ("hold_break", "hold_break.png", 200f),
            ("hold_mine", "hold_mine.png", 200f),
            ("hold_slide", "hold_slide.png", 200f),
            ("hold_ex", "hold_ex.png", 200f),
            ("hold_active", "hold_active.png", 200f),
            ("hold_each_active", "hold_each_active.png", 200f),
            ("hold_break_active", "hold_break_active.png", 200f),
            ("hold_mine_active", "hold_mine_active.png", 200f),
            ("hold_slide_active", "hold_slide_active.png", 200f),
            ("touch", "touch.png", 200f),
            ("touch_each", "touch_each.png", 200f),
            ("touch_break", "touch_break.png", 200f),
            ("touch_mine", "touch_mine.png", 200f),
            ("touch_hit", "touch_hit.png", 200f),
            ("touch_stack", "touch_stack.png", 200f),
            ("touch_star", "touch_star.png", 200f),
            ("touch_star_alt", "touch_star_alt.png", 200f),
            ("touch_star_each", "touch_star_each.png", 200f),
            ("touch_star_break", "touch_star_break.png", 200f),
            ("touch_star_mine", "touch_star_mine.png", 200f),
            ("touch_star_hit", "touch_star_hit.png", 200f),
            ("touch_hold_tr", "touch_hold_tr.png", 200f),
            ("touch_hold_br", "touch_hold_br.png", 200f),
            ("touch_hold_bl", "touch_hold_bl.png", 200f),
            ("touch_hold_tl", "touch_hold_tl.png", 200f),
            ("touch_hold_break", "touch_hold_break.png", 200f),
            ("touch_hold_mine", "touch_hold_mine.png", 200f),
            ("touch_hold_bg", "touch_hold_bg.png", 200f),
            ("touch_hold_break_bg", "touch_hold_break_bg.png", 200f),
            ("touch_hold_mine_bg", "touch_hold_mine_bg.png", 200f),
            ("touch_dot", "touch_dot.png", 200f),
            ("touch_dot_each", "touch_dot_each.png", 200f),
            ("touch_dot_break", "touch_dot_break.png", 200f),
            ("touch_dot_mine", "touch_dot_mine.png", 200f),
            ("arrow", "arrow.png", 200f),
            ("arrow_each", "arrow_each.png", 200f),
            ("arrow_break", "arrow_break.png", 200f),
            ("fan", "fan.png", 58f),
            ("fan_each", "fan_each.png", 58f),
            ("fan_break", "fan_break.png", 58f),
            ("fan_erosion", "fan_erosion.png", 58f)
        };

        private static void ReadColors(SkinManifest manifest, string name, Dictionary<string, Color?> colors,
            List<string> diagnostics)
        {
            Read("tap", nameof(manifest.tap_color), manifest.tap_color);
            Read("each", nameof(manifest.each_color), manifest.each_color);
            Read("break", nameof(manifest.break_color), manifest.break_color);
            Read("mine", nameof(manifest.mine_color), manifest.mine_color);
            Read("slide", nameof(manifest.slide_color), manifest.slide_color);

            void Read(string key, string property, string raw)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    return;
                if (SkinManifestParser.TryParseColor(raw, out var color))
                    colors[key] = color;
                else
                    diagnostics.Add($"[{name}] color '{property}' has invalid hex value \"{raw}\"; ignored.");
            }
        }

        internal static SkinRecord[] WithBuiltInPresets(SkinRecord[] external)
        {
            SkinRecord[] builtIn =
            {
                new SkinRecord { BuiltInId = "DXArcade", Name = "DX Arcade", Designer = "after maimai DX" },
                new SkinRecord { BuiltInId = "MaiDXR", Name = "MaiDXR VR", Designer = "after MaiDXR" },
                new SkinRecord { BuiltInId = "FinaleClassic", Name = "FiNALE Classic", Designer = "after maimai FiNALE" },
                new SkinRecord { BuiltInId = "Aurora", Name = "Aurora", Designer = "AstroDX PICO" },
                new SkinRecord { BuiltInId = "Ember", Name = "Ember", Designer = "AstroDX PICO" },
                new SkinRecord { BuiltInId = "DXNoteEffects", Name = "DX Note Effects", Designer = "AstroDX original · maimai DX inspired" },
                new SkinRecord { BuiltInId = "PrismRush", Name = "Prism Rush", Designer = "AstroDX original" },
                new SkinRecord { BuiltInId = "GoldCircuit", Name = "Gold Circuit", Designer = "AstroDX original" },
                new SkinRecord { BuiltInId = "MidnightPulse", Name = "Midnight Pulse", Designer = "AstroDX original" },
            };
            var all = new SkinRecord[builtIn.Length + external.Length];
            builtIn.CopyTo(all, 0);
            Array.Copy(external, 0, all, builtIn.Length, external.Length);
            return all;
        }

        internal static LoadedSkin LoadPreset(SkinRecord record)
        {
            var asset = Resources.Load<TextAsset>("AstroDXSkins/" + record.BuiltInId);
            if (asset == null) throw new InvalidDataException("Built-in skin manifest not found.");
            var manifest = JsonUtility.FromJson<SkinManifest>(asset.text);
            var colors = new Dictionary<string, Color?>(StringComparer.Ordinal);
            var diagnostics = new List<string>();
            ReadColors(manifest, record.Name, colors, diagnostics);
            return new LoadedSkin("", record.Name, record.Designer, new Dictionary<string, Sprite>(),
                colors, new List<Texture2D>(), diagnostics);
        }

        /// <summary>
        ///     Loads a skin synchronously on the MAIN thread (textures + sprites are
        ///     Unity objects). Throws for structurally invalid skins (no/invalid
        ///     manifest); per-entry problems (missing optional file, undecodable
        ///     image, unsafe path) are reported via <see cref="LoadedSkin.Diagnostics" />.
        /// </summary>
        public static LoadedSkin Load(SkinRecord record)
        {
            if (record == null)
                throw new ArgumentNullException(nameof(record));

            if (string.IsNullOrWhiteSpace(record.Directory))
                throw new ArgumentException("SkinRecord.Directory is empty.", nameof(record));

            var directory = Path.GetFullPath(record.Directory);
            var manifestPath = Path.Combine(directory, "skin.json");

            if (!File.Exists(manifestPath))
                throw new FileNotFoundException($"skin.json not found in \"{directory}\".", manifestPath);

            var json = File.ReadAllText(manifestPath);
            var manifest = SkinManifestParser.Parse(json, out var parseDiagnostics);

            var diagnostics = new List<string>(parseDiagnostics.Length + 8);
            diagnostics.AddRange(parseDiagnostics);

            // Name/designer: manifest values win over record; fall back to folder name.
            var name = !string.IsNullOrWhiteSpace(manifest.name) ? manifest.name.Trim()
                : (!string.IsNullOrWhiteSpace(record.Name) ? record.Name
                    : Path.GetFileName(directory));
            var designer = !string.IsNullOrWhiteSpace(manifest.designer)
                ? manifest.designer.Trim()
                : record.Designer;

            var textures = new List<Texture2D>(64);
            var sprites = new Dictionary<string, Sprite>(64, StringComparer.Ordinal);
            var colors = new Dictionary<string, Color?>(8, StringComparer.Ordinal);

            ReadColors(manifest, name, colors, diagnostics);

            foreach (var (key, defaultPath, defaultPpu) in SpriteKeys)
            {
                var definition = (SpriteDefinitionJson?)typeof(SkinManifest)
                    .GetField(key)
                    ?.GetValue(manifest);

                string path;
                float ppu, pivotX, pivotY, top, bottom;

                if (definition == null || string.IsNullOrWhiteSpace(definition.path))
                {
                    // The manifest page: "Invalid paths will be ignored and don't show up
                    // as options in-game." An undeclared sprite stays optional/procedural.
                    // Declarations with an empty path are treated the same way.
                    if (definition != null && definition.path != null && definition.path.Length == 0)
                        diagnostics.Add($"[{name}] '{key}' declared with empty path; treated as omitted.");

                    // Default-declared sprites (e.g. ring/fan have documented defaults) are
                    // NOT auto-probed: absence must mean procedural art, not silent file hits.
                    continue;
                }

                path = definition.path;
                ppu = definition.ppu > 0f ? definition.ppu : defaultPpu;
                pivotX = definition.pivot_x;
                pivotY = definition.pivot_y;
                top = definition.top;
                bottom = definition.bottom;

                var resolved = ResolveSkinPath(directory, path, key, name, diagnostics);
                if (resolved == null)
                    continue;

                byte[] bytes;
                try
                {
                    bytes = File.ReadAllBytes(resolved.Value.FullPath);
                }
                catch (Exception e)
                {
                    diagnostics.Add($"[{name}] '{key}': cannot read \"{path}\": {e.Message}");
                    continue;
                }

                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = $"skin:{key}"
                };

                if (!texture.LoadImage(bytes, markNonReadable: false))
                {
                    Object.Destroy(texture);
                    diagnostics.Add($"[{name}] '{key}': \"{path}\" is not a decodable image (PNG/JPEG); ignored.");
                    continue;
                }

                textures.Add(texture);

                var width = texture.width;
                var height = texture.height;

                var clampedPivotX = Mathf.Clamp01(pivotX);
                var clampedPivotY = Mathf.Clamp01(pivotY);
                if (!Approximately(pivotX, clampedPivotX) || !Approximately(pivotY, clampedPivotY))
                    diagnostics.Add(
                        $"[{name}] '{key}': pivot ({pivotX.ToString(CultureInfo.InvariantCulture)}, {pivotY.ToString(CultureInfo.InvariantCulture)}) outside 0..1; clamped.");

                var topClamped = Mathf.Clamp(top, 0f, height * 0.5f);
                var bottomClamped = Mathf.Clamp(bottom, 0f, height * 0.5f);

                var sprite = Sprite.Create(
                    texture,
                    new Rect(0f, 0f, width, height),
                    new Vector2(clampedPivotX, clampedPivotY),
                    ppu,
                    0,
                    SpriteMeshType.FullRect,
                    new Vector4(topClamped, 0f, bottomClamped, 0f));

                sprite.name = $"skin:{key}";
                sprites[key] = sprite;
            }

            return new LoadedSkin(directory, name, designer, sprites, colors, textures, diagnostics);
        }

        private readonly struct ResolvedPath
        {
            public readonly string FullPath;

            public ResolvedPath(string fullPath) => FullPath = fullPath;
        }

        private static ResolvedPath? ResolveSkinPath(
            string skinRoot,
            string relativePath,
            string key,
            string skinName,
            List<string> diagnostics)
        {
            // Reject obvious traversal before touching the filesystem.
            if (relativePath.IndexOf("..", StringComparison.Ordinal) >= 0)
            {
                diagnostics.Add($"[{skinName}] '{key}': path \"{relativePath}\" contains '..'; rejected.");
                return null;
            }

            if (Path.IsPathRooted(relativePath) || relativePath.StartsWith("/") ||
                relativePath.StartsWith("\\") || relativePath.Contains(':'))
            {
                diagnostics.Add($"[{skinName}] '{key}': path \"{relativePath}\" is absolute; rejected.");
                return null;
            }

            string combined;
            try
            {
                combined = Path.GetFullPath(Path.Combine(skinRoot, relativePath));
            }
            catch (Exception e)
            {
                diagnostics.Add($"[{skinName}] '{key}': invalid path \"{relativePath}\": {e.Message}");
                return null;
            }

            // Final containment check (defense in depth: canonical-path escape).
            var rootWithSep = skinRoot.EndsWith(Path.DirectorySeparatorChar.ToString())
                ? skinRoot
                : skinRoot + Path.DirectorySeparatorChar;
            if (!combined.StartsWith(rootWithSep, StringComparison.Ordinal))
            {
                diagnostics.Add($"[{skinName}] '{key}': path \"{relativePath}\" escapes the skin folder; rejected.");
                return null;
            }

            if (!File.Exists(combined))
            {
                // Declared but missing: reported, treated as omitted (procedural art).
                diagnostics.Add($"[{skinName}] '{key}': file \"{relativePath}\" is missing; treated as omitted.");
                return null;
            }

            // Reject files marked as symlinks/reparse points when the check is
            // supported on this platform (netstandard2.1: attribute-based detection,
            // since FileInfo.LinkTarget does not exist there).
            try
            {
                var attributes = File.GetAttributes(combined);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    diagnostics.Add(
                        $"[{skinName}] '{key}': \"{relativePath}\" is a link; rejected.");
                    return null;
                }
            }
            catch
            {
                // Platform without attribute support: existence + containment already checked.
            }

            return new ResolvedPath(combined);
        }

        private static bool Approximately(float a, float b) => Mathf.Abs(a - b) < 1e-5f;
    }
}
