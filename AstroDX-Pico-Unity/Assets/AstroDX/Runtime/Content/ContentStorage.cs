using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
            BackgroundsDirectory = Path.Combine(Root, "Backgrounds");
        }

        public string Root { get; }
        public string SongsDirectory { get; }
        public string SkinsDirectory { get; }
        public string InboxDirectory { get; }

        /// <summary>Optional 360° backdrop images (<c>*.png</c>, <c>*.jpg</c>) for custom backgrounds.</summary>
        public string BackgroundsDirectory { get; }
        private string OnlineInbox => Path.Combine(InboxDirectory, "Online");

        /// <summary>Creates the content layout on demand (idempotent).</summary>
        public void EnsureDirectories()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(SongsDirectory);
            Directory.CreateDirectory(SkinsDirectory);
            Directory.CreateDirectory(InboxDirectory);
            Directory.CreateDirectory(BackgroundsDirectory);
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

        public bool HasOnlinePackages()
        {
            if (!Directory.Exists(OnlineInbox)) return false;
            foreach (var package in Directory.EnumerateFiles(OnlineInbox, "majdata-*.adx"))
                if (OnlineSongSource(package) != null) return true;
            foreach (var package in Directory.EnumerateFiles(OnlineInbox, "community-*.adx"))
                return true;
            return false;
        }

        internal ImportReport DownloadOnlineSong(Guid id, Action<int, long, long> progress = null)
        {
            EnsureDirectories();
            string existing = FindOnlineSong(OnlineSongSource(id));
            if (existing != null)
                return new ImportReport { Installed = new[] { existing } };

            MajdataOnlineDownload.Queue(OnlineInbox, id, progress);
            return ImportOnlinePackages(new[] { Path.Combine(OnlineInbox, $"majdata-{id:D}.adx") });
        }

        /// <summary>Processes complete packages published by a local online import handler.</summary>
        public ImportReport ImportOnlineInbox()
        {
            EnsureDirectories();
            if (!Directory.Exists(OnlineInbox)) return new ImportReport();
            return ImportOnlinePackages(Directory.GetFiles(OnlineInbox, "*.adx"));
        }

        private ImportReport ImportOnlinePackages(IEnumerable<string> packages)
        {
            var available = new List<string>();
            var diagnostics = new List<string>();
            foreach (var package in packages)
            {
                string source = OnlineSongSource(package);
                if (source == null) continue;
                try
                {
                    string existing = FindOnlineSong(source);
                    if (existing != null)
                        available.Add(existing);
                    else
                    {
                        using var plan = AdxArchive.OpenForInstall(package, Root, SongsDirectory, SkinsDirectory);
                        var report = plan.Install(Array.Empty<string>(), staged => ValidateOnlineSong(staged, source));
                        available.AddRange(report.Installed);
                        diagnostics.AddRange(report.Diagnostics);
                    }
                    TryDeletePackage(package, diagnostics);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
                {
                    diagnostics.Add($"Online package {Path.GetFileName(package)}: {error.Message}");
                    KeepRejectedOnlinePackage(package, diagnostics);
                }
            }
            return new ImportReport { Installed = available.ToArray(), Diagnostics = diagnostics.ToArray() };
        }

        internal static string OnlineSongSource(string package)
        {
            string file = Path.GetFileNameWithoutExtension(package);
            const string prefix = "majdata-";
            if (file.StartsWith(prefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(file.Substring(prefix.Length), "D", out Guid id))
                return OnlineSongSource(id);
            if (!file.StartsWith("community-", StringComparison.Ordinal))
                return null;

            // Community packages carry their key in the archive's SOURCE.txt. The package name is a
            // filesystem-safe form (':' becomes '_'), so rebuilding the key from it would fail the
            // validator and reject every native shop import; read the marker the downloader wrote.
            try
            {
                using var archive = ZipFile.OpenRead(package);
                var marker = archive.GetEntry("SOURCE.txt");
                if (marker != null)
                {
                    using var reader = new StreamReader(marker.Open());
                    var buffer = new char[512];
                    int read = reader.Read(buffer, 0, buffer.Length);
                    string line = new string(buffer, 0, read).Split('\n')[0].TrimEnd('\r');
                    if (line.StartsWith(CommunitySourcePrefix, StringComparison.Ordinal) &&
                        line.Length > CommunitySourcePrefix.Length)
                        return line;
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException
                                              or UnauthorizedAccessException)
            {
                // An unreadable archive still gets its filename-derived key so the importer reports
                // the real archive error instead of silently skipping the file forever.
            }

            return CommunitySourcePrefix + file["community-".Length..];
        }

        /// <summary>Source marker prefix used by CommunityChartDownload packages.</summary>
        internal const string CommunitySourcePrefix = "astrodx:";

        private static string OnlineSongSource(Guid id) => $"https://majdata.net/song?id={id:D}";

        internal static HashSet<Guid> InstalledOnlineSongs(ContentIndex index)
        {
            var result = new HashSet<Guid>();
            foreach (var song in index.Songs)
            {
                if (string.IsNullOrEmpty(song.AudioPath) || song.Difficulties.Length == 0) continue;
                try
                {
                    var source = new FileInfo(Path.Combine(song.Directory, "SOURCE.txt"));
                    if (!source.Exists || source.Length > 4096) continue;
                    using var reader = source.OpenText();
                    string line = reader.ReadLine();
                    const string prefix = "https://majdata.net/song?id=";
                    if (line != null && line.StartsWith(prefix, StringComparison.Ordinal)
                        && Guid.TryParseExact(line.Substring(prefix.Length), "D", out Guid id))
                        result.Add(id);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // An inaccessible source marker must not hide the rest of the library.
                }
            }
            return result;
        }

        /// <summary>Community-shop keys (astrodx: lines in SOURCE.txt) of songs already in the library.</summary>
        internal static HashSet<string> InstalledCommunitySongs(ContentIndex index)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var song in index.Songs)
            {
                if (string.IsNullOrEmpty(song.AudioPath) || song.Difficulties.Length == 0) continue;
                try
                {
                    var source = new FileInfo(Path.Combine(song.Directory, "SOURCE.txt"));
                    if (!source.Exists) continue;
                    foreach (string line in File.ReadAllLines(source.FullName))
                        if (line.StartsWith("astrodx:", StringComparison.Ordinal))
                        {
                            result.Add(line.Substring("astrodx:".Length));
                            break;
                        }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // An inaccessible source marker must not hide the rest of the library.
                }
            }
            return result;
        }
        private string FindOnlineSong(string source)
        {
            foreach (var directory in Directory.EnumerateDirectories(SongsDirectory))
            {
                if (HasOnlineSource(directory, source))
                    return Path.Combine("Songs", Path.GetFileName(directory));
            }
            return null;
        }

        private static bool HasOnlineSource(string directory, string source)
        {
            var file = new FileInfo(Path.Combine(directory, "SOURCE.txt"));
            if (!file.Exists || file.Length > 4096) return false;
            using var lines = file.OpenText();
            return string.Equals(lines.ReadLine(), source, StringComparison.Ordinal);
        }

        private static void ValidateOnlineSong(string directory, string source)
        {
            if (!HasOnlineSource(directory, source))
                throw new InvalidDataException("Online song source does not match the download request.");
            var song = MaidataReader.ReadSong(directory);
            if (string.IsNullOrEmpty(song.AudioPath) || song.Difficulties.Length == 0)
                throw new InvalidDataException("Song audio or chart is missing.");
            foreach (var difficulty in song.Difficulties)
            {
                if (MaidataReader.ReadChart(song, difficulty).Notes.Length == 0)
                    throw new InvalidDataException(difficulty.Name + " has no playable notes.");
            }
        }

        private void KeepRejectedOnlinePackage(string package, List<string> diagnostics)
        {
            try
            {
                string rejected = Path.Combine(OnlineInbox, "Rejected");
                Directory.CreateDirectory(rejected);
                string name = Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(package);
                File.Move(package, Path.Combine(rejected, name));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                diagnostics.Add("Could not keep the rejected online package: " + error.Message);
            }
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
