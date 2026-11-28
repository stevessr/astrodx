using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace AstroDX.Runtime.Content
{
    /// <summary>
    ///     Parses skin.json into <see cref="SkinManifest" /> using only JsonUtility.
    ///     JsonUtility is strict about field names and does not support
    ///     "string or object" polymorphism, so the raw manifest is reshaped first:
    ///     1. keys are normalized from the documented camelCase aliases
    ///        (pivotX/pivotY) to snake_case DTO fields;
    ///     2. bare-string sprite shorthand ("tap": "custom_tap.png") is expanded to
    ///        {"path": "custom_tap.png"} with documented defaults;
    ///     3. comments (// and /\*\*…\*/) and trailing commas tolerated by hand-written
    ///        manifests are stripped.
    ///     Values keep their documented defaults when omitted:
    ///     ppu=200, pivot_x=0, pivot_y=0, top=0, bottom=0
    ///     (see https://wiki.astrodx.com/en/skin-creation/manifest — pivots are
    ///     NORMALIZED 0..1 from the left/bottom edge, NOT pixel offsets).
    /// </summary>
    public static class SkinManifestParser
    {
        public static SkinManifest Parse(string json, out string[] diagnostics)
        {
            var diags = new List<string>(4);

            var normalized = Normalize(json, diags);

            SkinManifest manifest;
            try
            {
                manifest = JsonUtility.FromJson<SkinManifest>(normalized);
            }
            catch (Exception e)
            {
                throw new InvalidDataException($"skin.json is not valid JSON: {e.Message}", e);
            }

            if (manifest == null)
                throw new InvalidDataException("skin.json parsed to null.");

            diagnostics = diags.ToArray();
            return manifest;
        }

        /// <summary>
        ///     Rewrites the JSON so JsonUtility can consume it:
        ///     - strips comments and trailing commas;
        ///     - converts camelCase alias keys (pivotX, pivotY) to the DTO's snake_case;
        ///     - expands bare-string shorthand values for TOP-LEVEL sprite properties
        ///       ("tap": "custom_tap.png" -> {"path": "custom_tap.png"}).
        /// </summary>
        internal static string Normalize(string json, List<string> diagnostics)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("skin.json is empty.");

            var sb = new StringBuilder(json.Length + 64);
            var i = 0;
            var n = json.Length;

            // Object-nesting stack of property keys: entry i labels the object at
            // depth i (null for the root).
            var objectStack = new Stack<string?>();
            objectStack.Push(null); // root object
            var depth = 0;

            while (i < n)
            {
                var c = json[i];

                // Comments are tolerated (not part of strict JSON).
                if (c == '/' && i + 1 < n && json[i + 1] == '/')
                {
                    while (i < n && json[i] != '\n') i++;
                    continue;
                }

                if (c == '/' && i + 1 < n && json[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < n && !(json[i] == '*' && json[i + 1] == '/')) i++;
                    i = Math.Min(i + 2, n);
                    continue;
                }

                if (c == '{')
                {
                    depth++;
                    if (depth > 1)
                    {
                        // Nested object: label it with the property just seen.
                        objectStack.Push(_currentProperty);
                    }

                    _currentProperty = null;
                    sb.Append(c);
                    i++;
                    continue;
                }

                if (c == '}')
                {
                    if (depth > 0)
                    {
                        depth--;
                        if (depth >= 1 && objectStack.Count > 1)
                            objectStack.Pop();
                    }

                    sb.Append(c);
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    // Copy the string verbatim.
                    sb.Append(c);
                    i++;
                    while (i < n)
                    {
                        var sc = json[i];
                        sb.Append(sc);
                        if (sc == '\\')
                        {
                            if (i + 1 < n)
                            {
                                sb.Append(json[i + 1]);
                                i += 2;
                                continue;
                            }

                            throw new InvalidDataException("Unterminated escape in skin.json.");
                        }

                        i++;
                        if (sc == '"')
                            break;
                    }

                    if (i > n) throw new InvalidDataException("Unterminated string in skin.json.");

                    // Key context: peek the next non-space char; if ':' this was a key.
                    var j = i;
                    while (j < n && char.IsWhiteSpace(json[j])) j++;

                    var isKey = j < n && json[j] == ':';

                    if (isKey)
                    {
                        // Recompute key from the tail of sb: find previous quote pair.
                        var keyText = ExtractLastJsonString(sb);
                        sb.Length -= keyText.Length + 2; // remove copied "key"

                        var mapped = MapKey(keyText);
                        sb.Append('"').Append(mapped).Append('"');

                        // Remember this property so a following '{' can classify itself.
                        _currentProperty = mapped;

                        // Bare-string shorthand ("tap": "file.png") expands to a
                        // SpriteDefinition object — only for TOP-LEVEL sprite keys
                        // (directly inside the root object) whose value is a plain
                        // string. Object values are already full definitions.
                        var insideRootObject = depth == 1;
                        if (insideRootObject && IsSpriteKey(mapped))
                        {
                            var k = j + 1;
                            while (k < n && char.IsWhiteSpace(json[k])) k++;
                            if (k < n && json[k] == '"')
                            {
                                var valueString = ReadJsonString(json, k, out var endOfString);
                                sb.Append(':');
                                sb.Append("{\"path\": ");
                                sb.Append('"').Append(valueString).Append('"');
                                sb.Append('}');
                                i = endOfString + 1;
                                _currentProperty = null;
                                continue;
                            }
                        }

                        // No shorthand: append whatever separates key and value (usually ':').
                        sb.Append(json[i]);
                        i++;
                        continue;
                    }

                    continue;
                }

                // Trailing comma removal: ',' followed by '}' or ']'.
                if (c == ',')
                {
                    var j = i + 1;
                    while (j < n && char.IsWhiteSpace(json[j])) j++;
                    if (j < n && (json[j] == '}' || json[j] == ']'))
                    {
                        i++;
                        continue;
                    }

                    sb.Append(c);
                    i++;
                    continue;
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static string? _currentProperty;

        private static string ExtractLastJsonString(StringBuilder sb)
        {
            // sb ends with "...": find the closing quote and the matching opening quote.
            var end = sb.Length - 1;
            if (end < 1 || sb[end] != '"')
                throw new InvalidDataException("Malformed key in skin.json.");

            var start = end - 1;
            while (start > 0)
            {
                if (sb[start] == '"')
                {
                    // Check escape: if odd number of backslashes precede, continue.
                    var backslashes = 0;
                    var k = start - 1;
                    while (k >= 0 && sb[k] == '\\')
                    {
                        backslashes++;
                        k--;
                    }

                    if (backslashes % 2 == 0)
                        break;
                }

                start--;
            }

            return sb.ToString(start + 1, end - start - 1);
        }

        private static string ReadJsonString(string json, int start, out int end)
        {
            // json[start] == '"'
            var i = start + 1;
            var sb = new StringBuilder();
            while (i < json.Length)
            {
                var c = json[i];
                if (c == '\\')
                {
                    if (i + 1 >= json.Length)
                        throw new InvalidDataException("Unterminated escape in skin.json.");
                    sb.Append(json[i]);
                    sb.Append(json[i + 1]);
                    i += 2;
                    continue;
                }

                if (c == '"')
                {
                    end = i;
                    return sb.ToString();
                }

                sb.Append(c);
                i++;
            }

            throw new InvalidDataException("Unterminated string in skin.json.");
        }

        private static string MapKey(string key)
        {
            return key switch
            {
                "pivotX" => "pivot_x",
                "pivotY" => "pivot_y",
                "tapColor" => "tap_color",
                "eachColor" => "each_color",
                "breakColor" => "break_color",
                "mineColor" => "mine_color",
                "slideColor" => "slide_color",
                _ => key
            };
        }

        private static bool IsSpriteKey(string key)
        {
            // Color keys and top-level metadata take real string values.
            switch (key)
            {
                case "name":
                case "designer":
                case "tap_color":
                case "each_color":
                case "break_color":
                case "mine_color":
                case "slide_color":
                    return false;
                default:
                    // Every other documented key is a SpriteDefinition.
                    return true;
            }
        }

        /// <summary>
        ///     Parses a documented hex color (#RGB, #RRGGBB, #RRGGBBAA).
        /// </summary>
        public static bool TryParseColor(string raw, out Color color)
        {
            color = default;
            if (string.IsNullOrEmpty(raw))
                return false;

            var s = raw.Trim();
            if (s.StartsWith("#"))
                s = s.Substring(1);

            if (s.Length is not (3 or 6 or 8))
                return false;

            if (s.Length == 3)
            {
                if (!TryParseHex(s[0], out var r) || !TryParseHex(s[1], out var g) ||
                    !TryParseHex(s[2], out var b))
                    return false;
                color = new Color(r / 15f, g / 15f, b / 15f, 1f);
                return true;
            }

            if (!TryParseHexPair(s, 0, out var rr) || !TryParseHexPair(s, 2, out var gg) ||
                !TryParseHexPair(s, 4, out var bb))
                return false;

            var aa = 255;
            if (s.Length == 8 && !TryParseHexPair(s, 6, out aa))
                return false;

            color = new Color32((byte)rr, (byte)gg, (byte)bb, (byte)aa);
            return true;
        }

        private static bool TryParseHex(char c, out int value)
        {
            if (c >= '0' && c <= '9') { value = c - '0'; return true; }
            if (c >= 'a' && c <= 'f') { value = c - 'a' + 10; return true; }
            if (c >= 'A' && c <= 'F') { value = c - 'A' + 10; return true; }
            value = 0;
            return false;
        }

        private static bool TryParseHexPair(string s, int offset, out int value)
        {
            if (!TryParseHex(s[offset], out var hi) || !TryParseHex(s[offset + 1], out var lo))
            {
                value = 0;
                return false;
            }

            value = hi * 16 + lo;
            return true;
        }
    }
}
