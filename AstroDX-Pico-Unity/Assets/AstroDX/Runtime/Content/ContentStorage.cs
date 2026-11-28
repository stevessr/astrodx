using System;
using System.Collections.Generic;
using System.IO;
using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Content
{
    /// <summary>
    ///     External user-content store. Default root is
    ///     <c><Application.persistentDataPath>/AstroDX</c> with Songs/, Skins/ and
    ///     Inbox/ subdirectories. Original (paid or user-owned) media never enters the
    ///     Unity project — everything is read from this external root at runtime.
    ///     Construction only captures paths (main thread); scanning and imports are
    ///     plain filesystem work and are safe from background threads. Methods that
    ///     create Unity objects (SkinLoader.Load) are the caller's responsibility to
    ///     keep on the main thread.
    /// </summary>
    public sealed class ContentStorage
    {
        /// <summary>
        ///     Default root per contract: caller captures
        ///     Application.persistentDataPath on the main thread, then constructs
        ///     ContentStorage from any thread.
        /// </summary>
        public static string DefaultRoot => Path.Combine(Application.persistentDataPath, "AstroDX");

        public ContentStorage(string root)
        {
            if (string.IsNullOrWhiteSpace(root))
                throw new ArgumentException("Content root is empty.", nameof(root));

            Root = Path.GetFullPath(root);
            SongsDirectory = Path.Combine(Root, "Songs");
            SkinsDirectory = Path.Combine(Root, "Skins");
            InboxDirectory = Path.Combine(Root, "Inbox");
        }

        public string Root { get; }
        public string SongsDirectory { get; }
        public string SkinsDirectory { get; }
        public string InboxDirectory { get; }

        /// <summary>Creates the content layout on demand (idempotent).</summary>
        public void EnsureDirectories()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(SongsDirectory);
            Directory.CreateDirectory(SkinsDirectory);
            Directory.CreateDirectory(InboxDirectory);
        }

        /// <summary>
        ///     Scans Songs/ and Skins/:
        ///     - each direct child folder of Songs/ is attempted via
        ///       AstroDX.Runtime.MaidataReader.ReadSong (the canonical chart/metadata
        ///       parser owned by Runtime/Charts);
        ///       bad folders produce diagnostics, valid siblings still load
        ///       (never discard valid songs because a neighbor is broken);
        ///     - each direct child folder of Skins/ with a parseable skin.json becomes a
        ///       SkinRecord (deep load errors surface later through SkinLoader).
        ///     No Unity object creation: safe off main thread.
        /// </summary>
        public ContentIndex Scan()
        {
            var diagnostics = new List<string>(4);

            var songs = ScanSongs(diagnostics);
            var skins = ScanSkins(diagnostics);

            return new ContentIndex
            {
                Songs = songs,
                Skins = skins,
                Diagnostics = diagnostics.ToArray()
            };
        }

        private SongRecord[] ScanSongs(List<string> diagnostics)
        {
            if (!Directory.Exists(SongsDirectory))
                return Array.Empty<SongRecord>();

            var entries = SafeEnumerateDirectories(SongsDirectory, diagnostics);
            var records = new List<SongRecord>(entries.Count);

            foreach (var entry in entries)
            {
                try
                {
                    records.Add(MaidataReader.ReadSong(entry));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                              or InvalidOperationException or InvalidDataException
                                              or FileNotFoundException or ArgumentException)
                {
                    // MaidataException derives from IOException, so broken song folders
                    // surface here as diagnostics without hiding the other folders.
                    diagnostics.Add($"Song folder \"{Path.GetFileName(entry)}\": {e.Message}");
                }
            }

            return records.ToArray();
        }

        private SkinRecord[] ScanSkins(List<string> diagnostics)
        {
            if (!Directory.Exists(SkinsDirectory))
                return Array.Empty<SkinRecord>();

            var entries = SafeEnumerateDirectories(SkinsDirectory, diagnostics);
            var records = new List<SkinRecord>(entries.Count);

            foreach (var entry in entries)
            {
                var manifestPath = Path.Combine(entry, "skin.json");
                if (!File.Exists(manifestPath))
                {
                    diagnostics.Add($"Skin folder \"{Path.GetFileName(entry)}\": skin.json missing; skipped.");
                    continue;
                }

                string name = null, designer = null;
                try
                {
                    var json = File.ReadAllText(manifestPath);
                    var manifest = SkinManifestParser.Parse(json, out _);
                    name = manifest.name;
                    designer = manifest.designer;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    diagnostics.Add($"Skin folder \"{Path.GetFileName(entry)}\": unreadable skin.json ({e.Message}); skipped.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(name))
                    name = Path.GetFileName(entry);

                records.Add(new SkinRecord
                {
                    Directory = Path.GetFullPath(entry),
                    Name = name.Trim(),
                    Designer = (designer ?? string.Empty).Trim()
                });
            }

            return records.ToArray();
        }

        private static List<string> SafeEnumerateDirectories(
            string directory,
            List<string> diagnostics)
        {
            try
            {
                return new List<string>(Directory.EnumerateDirectories(directory));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add($"Cannot list \"{directory}\": {e.Message}");
                return new List<string>();
            }
        }

        /// <summary>
        ///     Imports every supported package currently in Inbox/ (.adx, .zip, .adx.zip).
        ///     Each package is imported independently; one failure never hides others and
        ///     never aborts the loop. Packages that installed at least one item are
        ///     removed from Inbox/ after the install to avoid importing the same items again.
        /// </summary>
        public ImportReport ImportInbox()
        {
            EnsureDirectories();

            var installed = new List<string>(4);
            var diagnostics = new List<string>(4);

            string[] packages;
            try
            {
                packages = Directory.GetFiles(InboxDirectory);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add($"Cannot list Inbox \"{InboxDirectory}\": {e.Message}");
                return new ImportReport
                {
                    Installed = installed.ToArray(),
                    Diagnostics = diagnostics.ToArray()
                };
            }

            foreach (var package in packages)
            {
                if (!AdxArchive.IsSupportedPackage(package))
                    continue; // unrelated files in Inbox are left alone, not errors

                try
                {
                    var report = ImportArchive(package);
                    installed.AddRange(report.Installed);
                    diagnostics.AddRange(report.Diagnostics);

                    if (report.Installed.Length > 0)
                        TryDeletePackage(package, diagnostics);
                    // Leave packages that installed nothing available for retry.
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                              or InvalidOperationException or InvalidDataException)
                {
                    diagnostics.Add($"Package \"{Path.GetFileName(package)}\": {e.Message}");
                }
            }

            return new ImportReport
            {
                Installed = installed.ToArray(),
                Diagnostics = diagnostics.ToArray()
            };
        }

        private static void TryDeletePackage(string package, List<string> diagnostics)
        {
            try
            {
                File.Delete(package);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add($"Package \"{Path.GetFileName(package)}\" installed but could not be removed from Inbox: {e.Message}");
            }
        }

        /// <summary>
        ///     Imports one archive. Supported layouts (official "ADX Archive Details"):
        ///     - Basic: maidata.txt/audio directly at archive top level (one level);
        ///     - Multiple Levels: level folders, optionally nested inside collection folders;
        ///     - skin packages: a folder with skin.json (or skin.json at top level);
        ///     - unambiguous flat packages (mixed basic level or single skin at top level).
        ///     Safety: path traversal/absolute/backslash tricks rejected, duplicate
        ///     normalized entry paths rejected, symlink entries rejected, expansion
        ///     limits enforced (2 GiB scale), all validation happens BEFORE any byte is
        ///     installed; installs land via unique-suffix directories — user files are
        ///     never replaced or destroyed.
        /// </summary>
        public ImportReport ImportArchive(string archivePath) =>
            ImportArchive(archivePath, Array.Empty<string>());

        internal ImportReport ImportArchive(string archivePath, IReadOnlyCollection<string> excludedTopLevelSongs)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
                throw new ArgumentException("Archive path is empty.", nameof(archivePath));

            if (!File.Exists(archivePath))
                throw new FileNotFoundException($"Archive not found: \"{archivePath}\".", archivePath);

            if (!AdxArchive.IsSupportedPackage(archivePath))
                throw new InvalidOperationException(
                    $"\"{Path.GetFileName(archivePath)}\" is not .adx, .zip or .adx.zip.");

            EnsureDirectories();

            using var plan = AdxArchive.OpenForInstall(archivePath, Root, SongsDirectory, SkinsDirectory);
            return plan.Install(excludedTopLevelSongs);
        }
    }
}
