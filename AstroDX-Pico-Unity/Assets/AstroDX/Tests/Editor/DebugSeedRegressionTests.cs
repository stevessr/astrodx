using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstroDX.Tests
{
    /// <summary>
    ///     Behavior of the reviewed CC0 debug bundle against the real archive in the
    ///     repository's DebugContent/ folder (outside Assets), so hash, archive layout
    ///     and importer semantics are exercised exactly as shipped. The bundle holds one
    ///     folder per song, each with its own LICENSE.md copy of DebugContent/LICENSES.md.
    /// </summary>
    public sealed class DebugSeedRegressionTests
    {
        private const int SongCount = DebugSeedBook.ExpectedSongCount;

        // One entry per shipped title: the author and source page its audio came from.
        // Each LICENSE.md carries the full provenance text. Verify the associated
        // audio directly against its expected digest.
        private static readonly (string Title, string AuthorToken, string SourceToken, string AudioHash)[] ExpectedSongs =
        {
            ("Debug Chart (CC0)", "Joth",
                "https://opengameart.org/content/cyberpunk-moonlight-sonata",
                "c195845dab8b18c1086dafd1d70e5efd5350db3762d58a4abdaaee36bc82bff8"),
            ("Debug Takeover (CC0)", "Deva",
                "https://opengameart.org/content/kuesopop-takeover-electronic-music",
                "b158ac2c543c34729293caa1d4deae07492f820f8e60f276bf385b64e1296e3a"),
            ("Debug EDM (CC0)", "Fupi",
                "https://opengameart.org/content/melodic-edm-loops",
                "4a27cb0dbf827583594f33eb33d9ae7c3b271cac890ca13353261391bf64a041"),
            ("Debug Skippy EDM (CC0)", "Fupi",
                "https://opengameart.org/content/melodic-edm-loops",
                "f90b512173dec07d3a4ec9729c7906a53f9daba587d615ed118aa41dd8cf1b22"),
            ("Debug Drums (CC0)", "Fupi",
                "https://opengameart.org/content/melodic-edm-loops",
                "2e57ea1108cc3c2b7964e6582a7b3f4213b9a29170593f0156c4d5b0445ff4ef"),
            ("Glass Tide", "The project composed and synthesized", "Original synth practice tracks",
                "be4c637d2cad9a416e9ef49b5c21d4eff5b13fd8a9671dd06d0665150fd9eab7"),
            ("Copper Relay", "The project composed and synthesized", "Original synth practice tracks",
                "bb64fc398cddd4e3cc6f255960d7db90b29c2359d5bc857e30bb2b1938abfb93"),
            ("Violet Switchback", "The project composed and synthesized", "Original synth practice tracks",
                "f5e42c09fa62b4c27b3b406ec906b0cac95fa57d05b59d2e99d848572135a1fe"),
        };

        private string temporaryRoot;
        private string source;
        private ContentStorage storage;

        [SetUp]
        public void SetUp()
        {
            temporaryRoot = Path.Combine(Path.GetTempPath(), "AstroDX.DebugSeed." + Guid.NewGuid().ToString("N"));
            source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "DebugContent", DebugBundle.PackageName));
            Assert.That(File.Exists(source), Is.True, "Reviewed debug bundle missing: " + source);
            storage = new ContentStorage(Path.Combine(temporaryRoot, "Library"));
            storage.EnsureDirectories();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(temporaryRoot)) Directory.Delete(temporaryRoot, true);
        }

        private string WriteInboxSentinel()
        {
            string inbox = Path.Combine(storage.InboxDirectory, "unrelated.zip");
            File.WriteAllText(inbox, "must not be auto-imported or removed");
            return inbox;
        }

        private static string[] ExpectedTitleSet =>
            ExpectedSongs.Select(song => song.Title).ToArray();

        /// <summary>Scans and asserts the library titles are exactly the expected set.</summary>
        private static SongRecord[] AssertOnlyTheseTitles(ContentStorage storage, params string[] expectedTitles)
        {
            ContentIndex index = storage.Scan();
            string[] actual = index.Songs.Select(song => song.Title).OrderBy(title => title, StringComparer.Ordinal).ToArray();
            string[] expected = expectedTitles.OrderBy(title => title, StringComparer.Ordinal).ToArray();
            Assert.That(actual, Is.EqualTo(expected));
            return index.Songs;
        }

        /// <summary>The installed seed songs only (excludes any pre-existing user song).</summary>
        private static SongRecord[] SeededSongs(ContentStorage storage)
        {
            return storage.Scan().Songs
                .Where(song => ExpectedSongs.Any(expected => expected.Title == song.Title))
                .ToArray();
        }

        /// <summary>Every seed song carries its audio and a LICENSE.md with its provenance.</summary>
        private static void AssertEverySeededSongHasProvenance(ContentStorage storage)
        {
            SongRecord[] songs = SeededSongs(storage);
            Assert.That(songs.Length, Is.EqualTo(SongCount));
            foreach (var expected in ExpectedSongs)
            {
                SongRecord song = songs.Single(candidate => candidate.Title == expected.Title);
                Assert.That(File.Exists(song.AudioPath), Is.True, expected.Title + " has no audio file");
                string license = File.ReadAllText(Path.Combine(song.Directory, "LICENSE.md"));
                Assert.That(license, Does.Contain("CC0"), expected.Title + " LICENSE.md lacks CC0");
                Assert.That(license, Does.Contain(expected.AuthorToken), expected.Title + " LICENSE.md lacks its author");
                Assert.That(license, Does.Contain(expected.SourceToken), expected.Title + " LICENSE.md lacks its source");
                using var input = File.OpenRead(song.AudioPath);
                using var sha256 = SHA256.Create();
                string audioHash = BitConverter.ToString(sha256.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
                Assert.That(audioHash, Is.EqualTo(expected.AudioHash), expected.Title);
            }
        }

        /// <summary>Marker lines must be exactly the installed relative folder paths.</summary>
        private static void AssertMarkerListsInstalledFolders(DebugSeedBook book, string[] songDirectories)
        {
            string[] marker = File.ReadAllLines(book.MarkerPath);
            string[] installed = songDirectories
                .Select(directory => Path.Combine("Songs", Path.GetFileName(directory)))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
            Assert.That(marker.Length, Is.EqualTo(installed.Length), "marker must list every installed folder");
            Assert.That(marker.OrderBy(line => line, StringComparer.Ordinal).ToArray(), Is.EqualTo(installed));
        }

        /// <summary>Project-established valid test WAV (silent 16-bit PCM), as in ContentRegressionTests.</summary>
        private static byte[] ValidTestWave()
        {
            const int samples = 80;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46464952u);
                writer.Write(36 + samples * 2);
                writer.Write(0x45564157u);
                writer.Write(0x20746d66u);
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(8000);
                writer.Write(16000);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(0x61746164u);
                writer.Write(samples * 2);
                for (int i = 0; i < samples; i++) writer.Write((short)0);
                writer.Flush();
                return stream.ToArray();
            }
        }

        [Test]
        public void SeedInstallsOnceAndNeverTouchesUserSongsOrInbox()
        {
            // A pre-existing user song of the user's own (not the seed content).
            string userSongDirectory = Path.Combine(storage.SongsDirectory, "My Own Song");
            Directory.CreateDirectory(userSongDirectory);
            File.WriteAllText(Path.Combine(userSongDirectory, "maidata.txt"),
                "&title=My Own Song\n&inote_5=(120){4}\n1,2,\n");
            File.WriteAllBytes(Path.Combine(userSongDirectory, "track.wav"), ValidTestWave());
            File.WriteAllText(Path.Combine(userSongDirectory, "user.marker"), "keep this song");
            string inbox = WriteInboxSentinel();

            var book = new DebugSeedBook(storage.Root);
            Assert.That(book.Install(source), Is.True);
            Assert.That(book.IsInstalled, Is.True);
            AssertOnlyTheseTitles(storage, ExpectedTitleSet.Append("My Own Song").ToArray());
            AssertEverySeededSongHasProvenance(storage);
            AssertMarkerListsInstalledFolders(book, SeededSongs(storage).Select(song => song.Directory).ToArray());
            Assert.That(File.ReadAllText(inbox), Is.EqualTo("must not be auto-imported or removed"));
            Assert.That(File.ReadAllText(Path.Combine(userSongDirectory, "user.marker")), Is.EqualTo("keep this song"));

            // Relaunch: the same revision installs nothing again.
            Assert.That(new DebugSeedBook(storage.Root).Install(source), Is.False);
            Assert.That(storage.Scan().Songs.Length, Is.EqualTo(SongCount + 1));
        }

        [Test]
        public void TamperedBundleDoesNotInstallOrMarkAndCanBeRetriedWithReviewedBytes()
        {
            string tampered = Path.Combine(temporaryRoot, DebugBundle.PackageName);
            File.Copy(source, tampered);
            using (var file = new FileStream(tampered, FileMode.Open, FileAccess.Write))
            {
                file.Position = 0;
                file.WriteByte(0);
            }

            var book = new DebugSeedBook(storage.Root);
            Assert.Throws<InvalidDataException>(() => book.Install(tampered));
            Assert.That(book.IsInstalled, Is.False);
            Assert.That(storage.Scan().Songs, Is.Empty);

            Assert.That(book.Install(source), Is.True);
            AssertOnlyTheseTitles(storage, ExpectedTitleSet);
            AssertEverySeededSongHasProvenance(storage);
        }

        [Test]
        public void DeletingOneSeededSongLeavesTheOtherSongsUntouchedOnRelaunch()
        {
            var book = new DebugSeedBook(storage.Root);
            Assert.That(book.Install(source), Is.True);

            SongRecord deleted = SeededSongs(storage).Single(song => song.Title == "Debug Drums (CC0)");
            Directory.Delete(deleted.Directory, true);
            string[] before = SeededSongs(storage)
                .Select(song => song.Directory).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            Assert.That(before.Length, Is.EqualTo(SongCount - 1));

            // Relaunch: the completed revision never reinstalls; the deleted folder must
            // stay gone and the remaining songs must be the exact same folders.
            Assert.That(new DebugSeedBook(storage.Root).Install(source), Is.False);
            Assert.That(Directory.Exists(deleted.Directory), Is.False);

            string[] after = AssertOnlyTheseTitles(storage,
                    ExpectedTitleSet.Where(title => title != "Debug Drums (CC0)").ToArray())
                .Select(song => song.Directory).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            Assert.That(after, Is.EqualTo(before));
        }

        [Test]
        public void UpgradeAddsOnlyNewSongsAndDoesNotRestoreDeletedLegacySongs()
        {
            const string legacyHash = "d91e012d4b31954dc8da7eee3ca49e6d4a5b03672491b6688f5a71004feb088d";
            string markerDirectory = Path.Combine(storage.Root, "DebugSeed");
            Directory.CreateDirectory(markerDirectory);
            string existing = Path.Combine(storage.SongsDirectory, "Debug Chart (CC0)");
            Directory.CreateDirectory(existing);
            File.WriteAllText(Path.Combine(existing, "maidata.txt"),
                "&title=Debug Chart (CC0)\n&inote_5=(120){4}\n1,2,\n");
            byte[] originalAudio = ValidTestWave();
            File.WriteAllBytes(Path.Combine(existing, "track.wav"), originalAudio);
            string oldMarker = Path.Combine(markerDirectory, legacyHash + ".done");
            string oldMarkerContents = "Songs/Debug Chart (CC0)\nSongs/Deleted Legacy Song\n";
            File.WriteAllText(oldMarker, oldMarkerContents);

            var book = new DebugSeedBook(storage.Root);
            Assert.That(book.Install(source), Is.True);
            var songs = AssertOnlyTheseTitles(storage, "Debug Chart (CC0)", "Glass Tide", "Copper Relay", "Violet Switchback");
            AssertMarkerListsInstalledFolders(book, songs.Where(song => song.Directory != existing)
                .Select(song => song.Directory).ToArray());
            Assert.That(File.ReadAllBytes(Path.Combine(existing, "track.wav")), Is.EqualTo(originalAudio));
            Assert.That(File.ReadAllText(oldMarker), Is.EqualTo(oldMarkerContents));
            Assert.That(book.Install(source), Is.False);
        }

        [Test]
        public void NewPracticeChartsFitTheirPcmTracksAndIncreaseInDensity()
        {
            Assert.That(new DebugSeedBook(storage.Root).Install(source), Is.True);
            var songs = storage.Scan().Songs;
            foreach (string title in new[] { "Glass Tide", "Copper Relay", "Violet Switchback" })
            {
                SongRecord song = songs.Single(song => song.Title == title);
                Assert.That(song.Difficulties.Select(difficulty => difficulty.Index), Is.EqualTo(new[] { 2, 3, 4, 5 }));
                double duration = ReadPracticeAudioDuration(song.AudioPath);
                int previousNotes = 0;
                foreach (var difficulty in song.Difficulties)
                {
                    RhythmChart chart = MaidataReader.ReadChart(song, difficulty);
                    string label = title + " " + difficulty.Name;
                    Assert.That(chart.Notes.Length, Is.GreaterThan(previousNotes), label);
                    Assert.That(chart.EndTime + chart.FirstOffset, Is.LessThan(duration), label);
                    previousNotes = chart.Notes.Length;
                }
            }
        }

        private static double ReadPracticeAudioDuration(string path)
        {
            // The generator writes a canonical mono PCM WAV with a single data chunk.
            using var input = File.OpenRead(path);
            using var reader = new BinaryReader(input);
            Assert.That(reader.ReadUInt32(), Is.EqualTo(0x46464952u)); // RIFF
            input.Position = 20;
            Assert.That(reader.ReadUInt16(), Is.EqualTo(1)); // PCM
            Assert.That(reader.ReadUInt16(), Is.EqualTo(1)); // mono
            int sampleRate = reader.ReadInt32();
            Assert.That(sampleRate, Is.EqualTo(24000));
            input.Position = 34;
            Assert.That(reader.ReadUInt16(), Is.EqualTo(16));
            Assert.That(reader.ReadUInt32(), Is.EqualTo(0x61746164u)); // data
            int dataLength = reader.ReadInt32();
            Assert.That(dataLength, Is.EqualTo(input.Length - input.Position));
            input.Position += sampleRate * sizeof(short);
            Assert.That(Enumerable.Range(0, 4096).Select(_ => reader.ReadInt16()).Any(sample => sample != 0), Is.True);
            return dataLength / (sampleRate * (double)sizeof(short));
        }

        [UnityTest]
        public IEnumerator StreamingDeliveryImportsRealArchiveAndCleansItsPrivateDownload()
        {
            string inbox = WriteInboxSentinel();
            string warning = null;
            yield return DebugContentDelivery.Install(source, storage.Root, message => warning = message);
            Assert.That(warning, Is.Null);
            AssertOnlyTheseTitles(storage, ExpectedTitleSet);
            AssertEverySeededSongHasProvenance(storage);
            AssertMarkerListsInstalledFolders(new DebugSeedBook(storage.Root),
                SeededSongs(storage).Select(song => song.Directory).ToArray());
            Assert.That(File.ReadAllText(inbox), Is.EqualTo("must not be auto-imported or removed"));
            Assert.That(new DebugSeedBook(storage.Root).IsInstalled, Is.True);
            Assert.That(Directory.GetDirectories(storage.Root, ".debug-download-*"), Is.Empty);

            // Second launch over the same content root is a no-op.
            yield return DebugContentDelivery.Install(source, storage.Root, message => warning = message);
            Assert.That(warning, Is.Null);
            Assert.That(storage.Scan().Songs.Length, Is.EqualTo(SongCount));
        }

        [UnityTest]
        public IEnumerator TamperedBundleSurfacedByDeliveryLeavesNoTraceAndCanBeRetried()
        {
            string tampered = Path.Combine(temporaryRoot, "tampered.adx");
            File.Copy(source, tampered);
            using (var file = new FileStream(tampered, FileMode.Open, FileAccess.Write))
            {
                file.Position = 0;
                file.WriteByte(0);
            }

            string warning = null;
            yield return DebugContentDelivery.Install(tampered, storage.Root, message => warning = message);
            Assert.That(warning, Is.Not.Null);
            Assert.That(new DebugSeedBook(storage.Root).IsInstalled, Is.False);
            Assert.That(storage.Scan().Songs, Is.Empty);
            Assert.That(Directory.GetDirectories(storage.Root, ".debug-download-*"), Is.Empty);

            warning = null;
            yield return DebugContentDelivery.Install(source, storage.Root, message => warning = message);
            Assert.That(warning, Is.Null);
            Assert.That(new DebugSeedBook(storage.Root).IsInstalled, Is.True);
            AssertOnlyTheseTitles(storage, ExpectedTitleSet);
        }

        [UnityTest]
        public IEnumerator MissingOptionalBundleLeavesExistingLibraryAvailable()
        {
            storage.ImportArchive(source);
            string inbox = WriteInboxSentinel();
            string warning = null;
            yield return DebugContentDelivery.Install(Path.Combine(temporaryRoot, "missing.adx"), storage.Root,
                message => warning = message);
            Assert.That(warning, Is.Null);
            AssertOnlyTheseTitles(storage, ExpectedTitleSet);
            Assert.That(File.ReadAllText(inbox), Is.EqualTo("must not be auto-imported or removed"));
            Assert.That(new DebugSeedBook(storage.Root).IsInstalled, Is.False);
        }
    }
}
