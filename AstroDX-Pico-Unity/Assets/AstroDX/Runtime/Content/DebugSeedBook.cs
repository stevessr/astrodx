#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;

namespace AstroDX.Runtime.Content
{
    /// <summary>Installs the reviewed debug songs once per bundle revision, without consuming Inbox.</summary>
    public sealed class DebugSeedBook
    {
        public const int ExpectedSongCount = 8;

        private const string PreviousBundleSha256 = "d91e012d4b31954dc8da7eee3ca49e6d4a5b03672491b6688f5a71004feb088d";
        private static readonly string[] PreviousSongFolders =
        {
            "Cyberpunk Moonlight", "Takeover", "Melodic EDM", "Melodic Skippy EDM", "Tense Bass Drums"
        };
        private static readonly object InstallGate = new();

        private readonly ContentStorage storage;
        public string MarkerPath { get; }
        public bool IsInstalled => File.Exists(MarkerPath);

        public DebugSeedBook(string contentRoot)
        {
            storage = new ContentStorage(contentRoot);
            MarkerPath = Path.Combine(storage.Root, "DebugSeed", DebugBundle.Sha256 + ".done");
        }

        /// <summary>
        ///     Imports the reviewed bundle into Songs/. The marker is written only after the
        ///     expected songs installed with no diagnostics, and lists every installed
        ///     folder, so a failed attempt never marks success and can always be retried.
        /// </summary>
        /// <returns>True for a new installation; false if this revision was already installed.</returns>
        public bool Install(string archivePath)
        {
            lock (InstallGate)
            {
                if (IsInstalled) return false;
                if (!DebugBundle.Matches(archivePath))
                    throw new InvalidDataException("Debug bundle does not match the reviewed CC0 resource SHA-256.");

                string seedDirectory = Path.GetDirectoryName(MarkerPath);
                Directory.CreateDirectory(seedDirectory);
                bool upgrading = File.Exists(Path.Combine(seedDirectory, PreviousBundleSha256 + ".done"));
                var excluded = upgrading ? PreviousSongFolders : Array.Empty<string>();
                int expected = ExpectedSongCount - excluded.Length;
                ImportReport report = storage.ImportArchive(archivePath, excluded);
                if (report.Diagnostics.Length != 0 || report.Installed.Length != expected)
                {
                    CleanAttempt(report.Installed);
                    throw new InvalidDataException($"Expected {expected} debug songs, installed {report.Installed.Length}. "
                        + string.Join("; ", report.Diagnostics));
                }

                string temporaryMarker = MarkerPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllLines(temporaryMarker, report.Installed);
                    File.Move(temporaryMarker, MarkerPath);
                }
                catch
                {
                    CleanAttempt(report.Installed);
                    try { File.Delete(temporaryMarker); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    throw;
                }
                return true;
            }
        }

        /// <summary>
        ///     Best-effort removal of folders created by the failed attempt only; imports land
        ///     in fresh unique-suffix directories, so nothing pre-existing is ever deleted.
        /// </summary>
        private void CleanAttempt(string[] installed)
        {
            foreach (string relative in installed)
            {
                try
                {
                    string path = Path.Combine(storage.Root, relative);
                    if (Directory.Exists(path)) Directory.Delete(path, true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
#endif
