using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AstroDX.Runtime;

namespace AstroDX.Runtime.Content
{
    /// <summary>
    ///     Installs .adx / .zip / .adx.zip packages into the external content root,
    ///     following the official "ADX Archive Details" layouts:
    ///     - Basic: level files directly at the archive top level (one level, folder
    ///       name inferred from the maidata title);
    ///     - Multiple Levels: level folders, optionally nested inside collection folders;
    ///     - skin packages: folder(s) with skin.json (also accepted at top level);
    ///     - unambiguous flat packages: a top level that is exactly one basic level
    ///       or exactly one skin, plus nothing conflicting.
    ///     Safety model (all checks run BEFORE any install byte is written):
    ///     - path traversal ('..'), rooted/absolute entries, drive/UNC and backslash
    ///       tricks are rejected;
    ///     - symlink/reparse entry attributes are rejected;
    ///     - duplicate normalized entry paths are rejected;
    ///     - decompression expansion is capped per entry and per archive
    ///       (2 GiB official scale);
    ///     - valid items are staged inside the content root before moving any into
    ///       place. Invalid folders in collections produce diagnostics. A placement
    ///       failure rolls back items moved during this import;
    ///     - installs use unique-suffix names when the target exists (existing
    ///       content is never replaced or destroyed — deliberate deviation from the
    ///       official overwrite behavior, which this reconstruction must not do to
    ///       user files).
    /// </summary>
    internal sealed class AdxArchive : IDisposable
    {
        private const long MaxTotalBytes = 2L * 1024 * 1024 * 1024;
        private const long MaxStagingBytes = 4L * 1024 * 1024 * 1024; // staging capacity guard
        private const int MaxFilesPerPackage = 4096;
        private const string SkinManifestFileName = "skin.json";

        private readonly string _contentRoot;
        private readonly string _songsDirectory;
        private readonly string _skinsDirectory;
        private readonly string _stagingRoot;
        private readonly FileStream _fileStream;
        private readonly ZipReader _zip;
        private readonly List<ZipEntry> _entries;
        private bool _disposed;

        private AdxArchive(
            string contentRoot,
            string songsDirectory,
            string skinsDirectory,
            string stagingRoot,
            FileStream fileStream,
            ZipReader zip,
            List<ZipEntry> entries)
        {
            _contentRoot = contentRoot;
            _songsDirectory = songsDirectory;
            _skinsDirectory = skinsDirectory;
            _stagingRoot = stagingRoot;
            _fileStream = fileStream;
            _zip = zip;
            _entries = entries;
        }

        public static bool IsSupportedPackage(string path)
        {
            var name = Path.GetFileName(path);
            return name.EndsWith(".adx", StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        }

        public static AdxArchive OpenForInstall(
            string archivePath,
            string contentRoot,
            string songsDirectory,
            string skinsDirectory)
        {
            var stagingRoot = Path.Combine(contentRoot, ".staging", "adx-" + Guid.NewGuid().ToString("N"));

            var fileStream = new FileStream(
                archivePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 64 * 1024, FileOptions.SequentialScan);

            try
            {
                var zip = new ZipReader(fileStream);
                var entries = zip.ReadCentralDirectory();
                return new AdxArchive(contentRoot, songsDirectory, skinsDirectory,
                    stagingRoot, fileStream, zip, entries);
            }
            catch
            {
                fileStream.Dispose();
                throw;
            }
        }

        public ImportReport Install(IReadOnlyCollection<string> excludedTopLevelSongs, Action<string> validateOnlineSong = null)
        {
            // Validate the whole archive before deciding which entries to stage.
            var entries = ValidateEntries();
            var layout = Classify(entries);
            var installed = new List<string>(2);
            var diagnostics = new List<string>(2);

            try
            {
                var staged = StageAll(layout, entries, excludedTopLevelSongs, diagnostics);
                if (validateOnlineSong != null)
                {
                    if (staged.Count != 1 || staged[0].Kind != StagedKind.Song)
                        throw new InvalidDataException("An online package must contain one song.");
                    validateOnlineSong(staged[0].StagedPath);
                }

                foreach (var item in staged)
                {
                    var destination = UniqueDestination(item.Kind == StagedKind.Song
                        ? _songsDirectory
                        : _skinsDirectory, item.Name);

                    Directory.Move(item.StagedPath, destination);
                    installed.Add(item.Kind == StagedKind.Song
                        ? Path.Combine("Songs", Path.GetFileName(destination))
                        : Path.Combine("Skins", Path.GetFileName(destination)));
                }
            }
            catch
            {
                // Roll back any folders already moved this run.
                Rollback(installed);
                throw;
            }
            finally
            {
                CleanupStaging();
            }

            return new ImportReport
            {
                Installed = installed.ToArray(),
                Diagnostics = diagnostics.ToArray()
            };
        }

        private void Rollback(List<string> installed)
        {
            foreach (var relative in installed)
            {
                try
                {
                    var full = Path.Combine(_contentRoot, relative);
                    if (Directory.Exists(full))
                        Directory.Delete(full, true);
                }
                catch
                {
                    // Best-effort rollback; staging cleanup follows.
                }
            }

            installed.Clear();
        }

        private void CleanupStaging()
        {
            try
            {
                if (Directory.Exists(_stagingRoot))
                    Directory.Delete(_stagingRoot, true);
            }
            catch
            {
                // A leftover staging dir must not fail an otherwise complete install.
            }
        }

        private enum StagedKind
        {
            Song,
            Skin
        }

        private enum LayoutKind
        {
            /// <summary>Level files directly at top level.</summary>
            Basic,

            /// <summary>Folders, each a level or a skin.</summary>
            Multiple,

            /// <summary>skin.json at top level.</summary>
            BasicSkin
        }

        private readonly struct ArchiveEntry
        {
            public readonly ZipEntry Entry;
            public readonly string[] Segments;
            public readonly bool IsDirectory;

            public ArchiveEntry(ZipEntry entry, string[] segments)
            {
                Entry = entry;
                Segments = segments;
                IsDirectory = entry.Name.EndsWith("/", StringComparison.Ordinal);
            }

            public bool IsFileNamed(string name) =>
                !IsDirectory && Segments[^1].Equals(name, StringComparison.OrdinalIgnoreCase);
        }

        private static LayoutKind Classify(List<ArchiveEntry> entries)
        {
            var hasTopLevelMaidata = false;
            var hasTopLevelSkin = false;
            var hasFolders = false;

            foreach (var entry in entries)
            {
                // A nested path also declares its parent folders.
                if (entry.IsDirectory || entry.Segments.Length > 1)
                {
                    hasFolders = true;
                    continue;
                }

                hasTopLevelMaidata |= entry.IsFileNamed(MaidataReader.MaidataFileName);
                hasTopLevelSkin |= entry.IsFileNamed(SkinManifestFileName);
            }

            if (hasTopLevelMaidata && hasTopLevelSkin)
                throw new InvalidOperationException(
                    "Archive mixes a level and a skin at the top level; it is ambiguous.");

            if (hasTopLevelMaidata)
            {
                if (hasFolders)
                    throw new InvalidOperationException(
                        "Archive mixes top-level level files with folders; it is ambiguous.");
                return LayoutKind.Basic;
            }

            if (hasTopLevelSkin)
            {
                if (hasFolders)
                    throw new InvalidOperationException(
                        "Archive mixes a top-level skin.json with folders; it is ambiguous.");
                return LayoutKind.BasicSkin;
            }

            if (hasFolders)
                return LayoutKind.Multiple;

            throw new InvalidOperationException(
                "Archive contains no recognizable level (maidata.txt) or skin (skin.json) content.");
        }

        private readonly struct StagedItem
        {
            public readonly StagedKind Kind;
            public readonly string Name;
            public readonly string StagedPath;

            public StagedItem(StagedKind kind, string name, string stagedPath)
            {
                Kind = kind;
                Name = name;
                StagedPath = stagedPath;
            }
        }

        private List<ArchiveEntry> ValidateEntries()
        {
            if (_entries.Count > MaxFilesPerPackage)
                throw new InvalidOperationException(
                    $"Archive declares more than {MaxFilesPerPackage} files; refusing.");

            var entries = new List<ArchiveEntry>(_entries.Count);
            var seenPaths = new HashSet<string>(StringComparer.Ordinal);
            long totalBytes = 0;
            foreach (var entry in _entries)
            {
                ValidateEntryName(entry);

                if (entry.UncompressedSize > ZipFormat.MaxEntryBytes)
                    throw new InvalidOperationException(
                        $"Entry \"{entry.Name}\" expands to {entry.UncompressedSize} bytes; over the per-file limit.");

                totalBytes += entry.UncompressedSize;
                if (totalBytes > MaxTotalBytes)
                    throw new InvalidOperationException(
                        "Archive would expand beyond the documented 2 GiB scale; refusing.");

                // Use the same path segments for duplicate detection and extraction.
                var segments = entry.Name.Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .Where(segment => segment != ".").ToArray();
                var normalized = string.Join("/", segments).ToLowerInvariant();
                if (!seenPaths.Add(normalized))
                    throw new InvalidOperationException(
                        $"Archive contains duplicate entry path \"{normalized}\" (zip-bomb collision).");

                var path = new ArchiveEntry(entry, segments);
                if (segments.Length > 0 && !IsArchiveMetadata(path))
                    entries.Add(path);
            }

            if (totalBytes > MaxStagingBytes && !HasFreeSpace(_contentRoot, totalBytes))
                throw new IOException(
                    $"Not enough free space to stage {totalBytes} bytes in \"{_contentRoot}\".");

            return entries;
        }

        private static bool IsArchiveMetadata(ArchiveEntry entry)
        {
            var directoryCount = entry.IsDirectory ? entry.Segments.Length : entry.Segments.Length - 1;
            for (var i = 0; i < directoryCount; i++)
            {
                if (entry.Segments[i].Equals("__MACOSX", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return entry.IsFileNamed(".DS_Store") || entry.IsFileNamed("Thumbs.db") ||
                   entry.IsFileNamed("desktop.ini") ||
                   (!entry.IsDirectory && entry.Segments[^1].StartsWith("._", StringComparison.Ordinal));
        }

        private List<StagedItem> StageAll(
            LayoutKind layout,
            List<ArchiveEntry> entries,
            IReadOnlyCollection<string> excludedTopLevelSongs,
            List<string> diagnostics)
        {
            var staged = new List<StagedItem>(2);
            if (layout == LayoutKind.Basic || layout == LayoutKind.BasicSkin)
            {
                var kind = layout == LayoutKind.Basic ? StagedKind.Song : StagedKind.Skin;
                var folder = Path.Combine(_stagingRoot, kind == StagedKind.Song ? "level" : "skin");
                ExtractEntries(entries, folder, prefixSegments: 0);
                EnsureCanonicalContentFile(folder, kind == StagedKind.Song ? MaidataReader.MaidataFileName : SkinManifestFileName);
                var name = kind == StagedKind.Song ? InferSongName(folder) : InferSkinName(folder);
                staged.Add(new StagedItem(kind, name, folder));
                return staged;
            }

            var exclusions = new HashSet<string>(excludedTopLevelSongs, StringComparer.Ordinal);
            var groupIndex = 0;
            foreach (var group in entries.Where(entry => entry.IsDirectory || entry.Segments.Length > 1)
                         .GroupBy(entry => entry.Segments[0], StringComparer.Ordinal))
            {
                if (exclusions.Contains(group.Key) &&
                    group.Any(entry => entry.Segments.Length == 2 && entry.IsFileNamed(MaidataReader.MaidataFileName)) &&
                    !group.Any(entry => entry.Segments.Length == 2 && entry.IsFileNamed(SkinManifestFileName)))
                    continue;

                // Isolate case-distinct ZIP folders on case-insensitive filesystems.
                var groupRoot = Path.Combine(_stagingRoot, groupIndex.ToString(CultureInfo.InvariantCulture));
                groupIndex++;
                var folder = Path.Combine(groupRoot, group.Key);
                try
                {
                    ExtractEntries(group, folder, prefixSegments: 1);
                    StageContentFolder(folder, group.Key, staged, diagnostics);
                }
                catch (Exception e) when (IsFolderImportError(e))
                {
                    diagnostics.Add($"Folder \"{group.Key}\": {e.Message}");
                }
            }

            return staged;
        }

        private static bool HasFreeSpace(string root, long required)
        {
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!);
                return drive.AvailableFreeSpace > required + (64L * 1024 * 1024);
            }
            catch
            {
                // Unknown free space: allow (per-entry + total caps already bound size).
                return true;
            }
        }

        private static void StageContentFolder(
            string folder,
            string displayName,
            List<StagedItem> staged,
            List<string> diagnostics)
        {
            try
            {
                // A skin owns its whole subtree, including any song files beside its manifest.
                if (EnsureCanonicalContentFile(folder, SkinManifestFileName))
                {
                    staged.Add(new StagedItem(StagedKind.Skin, InferSkinName(folder), folder));
                    return;
                }

                if (EnsureCanonicalContentFile(folder, MaidataReader.MaidataFileName))
                {
                    staged.Add(new StagedItem(StagedKind.Song, InferSongName(folder), folder));
                    return;
                }

                var hasSubfolders = false;
                foreach (var subfolder in Directory.EnumerateDirectories(folder))
                {
                    hasSubfolders = true;
                    StageContentFolder(subfolder, displayName + "/" + Path.GetFileName(subfolder), staged, diagnostics);
                }

                if (!hasSubfolders)
                    diagnostics.Add($"Folder \"{displayName}\" contains neither maidata.txt nor skin.json; skipped.");
            }
            catch (Exception e) when (IsFolderImportError(e))
            {
                // Report broken items at any depth and keep processing their siblings.
                diagnostics.Add($"Folder \"{displayName}\": {e.Message}");
            }
        }

        private static bool IsFolderImportError(Exception e) =>
            e is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or ArgumentException;

        private static bool EnsureCanonicalContentFile(string folder, string fileName)
        {
            var canonical = Path.Combine(folder, fileName);
            if (File.Exists(canonical))
                return true;

            var path = Directory.EnumerateFiles(folder)
                .FirstOrDefault(candidate => Path.GetFileName(candidate).Equals(fileName, StringComparison.OrdinalIgnoreCase));
            if (path == null)
                return false;

            // The library readers expect the canonical spelling on case-sensitive systems.
            File.Move(path, canonical);
            return true;
        }

        private static string InferSongName(string stagedFolder)
        {
            // Official behavior infers the folder name from the level title.
            // Uses the canonical AstroDX.Runtime.MaidataReader (Runtime/Charts);
            // &title is optional in the spec, so a title-less folder installs under
            // a folder-name fallback instead of being rejected.
            var record = MaidataReader.ReadSong(stagedFolder);
            var title = record.Title;
            if (!string.IsNullOrWhiteSpace(title))
                return SafeInstallName(title);

            // netstandard2.1 has no Path.TrimEndingDirectorySeparator; GetFullPath
            // only keeps a trailing separator at the volume root, so a plain trim
            // here always leaves a name.
            var fullPath = Path.GetFullPath(stagedFolder);
            var trimmed = fullPath.Length > 1
                ? fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                : fullPath;
            var folderName = Path.GetFileName(trimmed);
            return SafeInstallName(folderName);
        }

        private static string InferSkinName(string stagedFolder)
        {
            var manifestPath = Path.Combine(stagedFolder, SkinManifestFileName);
            try
            {
                var json = File.ReadAllText(manifestPath);
                var manifest = SkinManifestParser.Parse(json, out _);
                if (!string.IsNullOrWhiteSpace(manifest.name))
                    return SafeInstallName(manifest.name);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                throw new InvalidOperationException($"Staged skin is invalid: {e.Message}", e);
            }

            return "skin";
        }

        private static string SafeInstallName(string name)
        {
            var safe = name.Trim();
            foreach (var c in Path.GetInvalidFileNameChars())
                safe = safe.Replace(c, '_');
            while (safe.EndsWith(".") || safe.EndsWith(" "))
                safe = safe[..^1];
            return string.IsNullOrEmpty(safe) ? "content" : safe;
        }

        /// <summary>Unique target that never replaces user files: name, name-1, name-2…</summary>
        private static string UniqueDestination(string parent, string name)
        {
            Directory.CreateDirectory(parent);
            var candidate = Path.Combine(parent, name);
            if (!Directory.Exists(candidate) && !File.Exists(candidate))
                return candidate;

            for (var suffix = 1; suffix < 10_000; suffix++)
            {
                candidate = Path.Combine(parent, $"{name}-{suffix.ToString(CultureInfo.InvariantCulture)}");
                if (!Directory.Exists(candidate) && !File.Exists(candidate))
                    return candidate;
            }

            throw new IOException($"Could not find a unique install name for \"{name}\".");
        }

        private void ExtractEntries(
            IEnumerable<ArchiveEntry> entries,
            string destinationRoot,
            int prefixSegments)
        {
            Directory.CreateDirectory(destinationRoot);
            var rootWithSeparator = EnsureTrailingSeparator(destinationRoot);

            foreach (var path in entries)
            {
                var entry = path.Entry;
                var segments = path.Segments;
                if (segments.Length <= prefixSegments)
                    // Directory marker for the root itself, or an unexpected top-level
                    // loose file when extracting a folder prefix — nothing to map.
                    continue;

                var relative = string.Join(Path.DirectorySeparatorChar.ToString(),
                    segments, prefixSegments, segments.Length - prefixSegments);

                var target = Path.GetFullPath(Path.Combine(destinationRoot, relative));
                if (!target.StartsWith(rootWithSeparator, StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        $"Entry \"{entry.Name}\" resolves outside the staging folder; refusing.");

                if (path.IsDirectory)
                {
                    Directory.CreateDirectory(target);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);

                if (entry.UncompressedSize == 0)
                {
                    using (File.Create(target)) { }
                    continue;
                }

                using (var output = new FileStream(target, FileMode.Create, FileAccess.Write,
                           FileShare.None, 64 * 1024, FileOptions.SequentialScan))
                {
                    _zip.Extract(entry, output);
                }
            }
        }

        private static string EnsureTrailingSeparator(string path)
        {
            return path.EndsWith(Path.DirectorySeparatorChar.ToString())
                ? path
                : path + Path.DirectorySeparatorChar;
        }

        private void ValidateEntryName(ZipEntry entry)
        {
            // Symlink check: Unix-created archives signal symlinks via mode bits in
            // the high word of the central-directory external attributes
            // (S_IFLNK = 0xA000 << 16).
            if ((entry.ExternalAttributes & 0xA000u << 16) == 0xA000u << 16)
                throw new InvalidOperationException(
                    $"Entry \"{entry.Name}\" is a symlink; refusing to install.");

            var name = entry.Name;

            if (name.Contains('\\'))
                throw new InvalidOperationException(
                    $"Entry \"{entry.Name}\" uses backslash path separators; refusing (path traversal trick).");

            if (name.StartsWith("/") || name.StartsWith('\\'.ToString()) ||
                Path.IsPathRooted(name))
                throw new InvalidOperationException(
                    $"Entry \"{entry.Name}\" is rooted; refusing.");

            if (name.Length >= 2 && name[1] == ':')
                throw new InvalidOperationException(
                    $"Entry \"{entry.Name}\" contains a drive letter; refusing.");

            if (name.Contains('\0') || name.Contains('\u0001'))
                throw new InvalidOperationException(
                    $"Entry \"{entry.Name}\" contains control characters; refusing.");

            foreach (var segment in name.Split('/'))
            {
                if (segment == "..")
                    throw new InvalidOperationException(
                        $"Entry \"{entry.Name}\" contains '..'; refusing path traversal.");

                foreach (var c in Path.GetInvalidFileNameChars())
                {
                    if (segment.IndexOf(c) >= 0 && c != '/' && c != '\\')
                        throw new InvalidOperationException(
                            $"Entry \"{entry.Name}\" contains invalid character '{c}'; refusing.");
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _zip.Dispose();
            _fileStream.Dispose();
            CleanupStaging();
        }
    }
}
