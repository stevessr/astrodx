using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AstroDX.Runtime.Content
{
    /// <summary>One panorama image found inside an installed PICO scene package.</summary>
    public sealed class ScenePanorama
    {
        public string SourcePackage = string.Empty;
        public string EntryName = string.Empty;
        public byte[] Png = Array.Empty<byte>();
        public long Width;
        public long Height;
    }

    /// <summary>
    ///     Reuses installed PICO scene packages (system or PicoThemeManager themes) by reading their APK
    ///     directly: every scene APK is a ZIP, and the panoramas inside are plain PNG/JPG members under
    ///     <c>assets/</c>. Nothing is written outside the app's cache, and no secure-settings permission
    ///     is involved — reading another app's public APK works for any installed package on PICO OS.
    ///     <para>
    ///     Strategy: list the APK's entries, pick the largest image member that looks like an environment
    ///     panorama (wide aspect, under assets/scene or assets/), and copy its bytes out. Unity then decodes
    ///     the bytes like any other image, and the dome renders it — no OS scene switch, no passthrough fight.
    ///     </para>
    /// </summary>
    internal static class SceneAssetExtractor
    {
        const long MaxApkBytes = 2L * 1024 * 1024 * 1024;
        const long MaxImageBytes = 96L * 1024 * 1024;
        const int MaxEntries = 40_000;

        /// <summary>Extracts the best panorama for a scene package, or null when none is found.</summary>
        public static ScenePanorama ExtractBest(string apkPath, string packageName)
        {
            if (string.IsNullOrEmpty(apkPath) || !File.Exists(apkPath))
                return null;

            try
            {
                using var stream = new FileStream(apkPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var reader = new ZipReader(stream);
                List<ZipEntry> entries;
                try
                {
                    entries = reader.ReadCentralDirectory();
                }
                catch (Exception)
                {
                    return null; // not a readable zip / unsupported layout
                }

                if (entries.Count > MaxEntries)
                    return null;

                ScenePanorama best = null;
                long bestScore = -1;
                foreach (var entry in entries)
                {
                    if (!IsCandidate(entry.Name))
                        continue;
                    if (entry.UncompressedSize > MaxImageBytes)
                        continue;

                    // Copy once; reuse the bytes when this entry wins so no member is decoded twice.
                    byte[] bytes;
                    try
                    {
                        using var output = new MemoryStream();
                        reader.Extract(entry, output);
                        bytes = output.ToArray();
                    }
                    catch (Exception)
                    {
                        continue; // unreadable member — skip it
                    }

                    long dims = ProbeDimensions(bytes);
                    if (dims <= 0)
                        continue;

                    long width = dims >> 32;
                    long height = dims & 0xFFFFFFFFL;
                    if (height <= 0 || width <= 0)
                        continue;

                    float aspect = width / (float)height;
                    // Panoramas are much wider than tall; 2:1 (equirectangular) through 4:1 stripes.
                    if (aspect < 1.6f || aspect > 5f)
                        continue;

                    // Prefer bigger images; members under assets/scene rank first at equal size.
                    long score = width * height
                        + (entry.Name.StartsWith("assets/scene", StringComparison.OrdinalIgnoreCase) ? 1L << 40 : 0);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = new ScenePanorama
                        {
                            SourcePackage = packageName,
                            EntryName = entry.Name,
                            Width = width,
                            Height = height,
                            Png = bytes
                        };
                    }
                }

                return best;
            }
            catch (Exception)
            {
                return null;
            }
        }

        static bool IsCandidate(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            string lower = name.ToLowerInvariant();
            if (lower.EndsWith(".png") || lower.EndsWith(".jpg") || lower.EndsWith(".jpeg"))
                return lower.StartsWith("assets/", StringComparison.OrdinalIgnoreCase);
            return false;
        }

        /// <summary>Reads PNG/JPG dimensions straight from headers; returns (width << 32) | height, or -1.</summary>
        static long ProbeDimensions(byte[] bytes)
        {
            try
            {
                if (bytes.Length > 24 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
                {
                    // PNG: IHDR width/height at fixed offsets, big-endian.
                    long w = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
                    long h = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
                    return (w << 32) | h;
                }

                if (bytes.Length > 9 && bytes[0] == 0xFF && bytes[1] == 0xD8)
                {
                    // JPEG: walk segment markers for SOFn.
                    int i = 2;
                    while (i + 9 < bytes.Length)
                    {
                        if (bytes[i] != 0xFF)
                        {
                            i++;
                            continue;
                        }
                        byte marker = bytes[i + 1];
                        if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3)
                        {
                            long h = (bytes[i + 5] << 8) | bytes[i + 6];
                            long w = (bytes[i + 7] << 8) | bytes[i + 8];
                            return (w << 32) | h;
                        }
                        if (marker == 0xD8 || (marker >= 0xD0 && marker <= 0xD7))
                        {
                            i += 2;
                            continue;
                        }
                        int length = (bytes[i + 2] << 8) | bytes[i + 3];
                        i += 2 + length;
                    }
                }

                return -1;
            }
            catch (Exception)
            {
                return -1;
            }
        }
    }
}
