using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using NUnit.Framework;

namespace AstroDX.Tests
{
    public sealed class ContentRegressionTests
    {
        private string temporaryRoot;
        private ContentStorage storage;
        private byte[] wave;

        [SetUp]
        public void SetUp()
        {
            temporaryRoot = Path.Combine(Path.GetTempPath(), "AstroDX.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporaryRoot);
            storage = new ContentStorage(Path.Combine(temporaryRoot, "Library"));
            storage.EnsureDirectories();
            wave = OwnedWave();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(temporaryRoot)) Directory.Delete(temporaryRoot, true);
        }

        [Test]
        [SetCulture("fr-FR")]
        public void UserMetadataOffsetsAndTempoAreReadWithoutDependingOnDeviceLocale()
        {
            string folder = Path.Combine(storage.SongsDirectory, "Unicode Song");
            WriteSong(folder, "Café 测试");
            SongRecord song = MaidataReader.ReadSong(folder);
            Assert.That(song.Title, Is.EqualTo("Café 测试"));
            Assert.That(song.Difficulties.Length, Is.EqualTo(1));
            DifficultyRecord difficulty = song.Difficulties[0];
            Assert.That(difficulty.Index, Is.EqualTo(5));
            Assert.That(difficulty.FirstOffset, Is.EqualTo(-0.125).Within(0.000001));
            RhythmChart chart = MaidataReader.ReadChart(song, difficulty);
            Assert.That(chart.FirstOffset, Is.EqualTo(-0.125).Within(0.000001));
            Assert.That(chart.Notes.Length, Is.EqualTo(4));
            for (int i = 0; i < chart.Notes.Length; i++)
            {
                Assert.That(chart.Notes[i].Kind, Is.EqualTo(NoteKind.Tap));
                Assert.That(chart.Notes[i].Time, Is.EqualTo(i * 0.5).Within(0.000001));
            }
        }

        [Test]
        public void AFlatUserPackageAndAMultiSongPackageBothBecomePlayableLibraryEntries()
        {
            string flat = Archive("Flat.zip", zip =>
            {
                AddSong(zip, "./", "Flat");
                Add(zip, "__MACOSX/._maidata.txt", new byte[] { 1 });
                Add(zip, ".DS_Store", new byte[] { 1 });
            });
            string multiple = Archive("Multiple.adx", zip =>
            {
                AddSong(zip, "Collection/First/", "First");
                AddSong(zip, "Collection/Second/", "Second");
            });
            ImportReport flatReport = storage.ImportArchive(flat);
            Assert.That(flatReport.Installed, Is.EqualTo(new[] { Path.Combine("Songs", "Flat") }));
            Assert.That(flatReport.Diagnostics, Is.Empty);
            Assert.That(storage.ImportArchive(multiple).Installed.Length, Is.EqualTo(2));
            ContentIndex index = storage.Scan();
            Assert.That(index.Songs.Length, Is.EqualTo(3));
            foreach (SongRecord song in index.Songs)
            {
                RhythmChart chart = MaidataReader.ReadChart(song, song.Difficulties[0]);
                Assert.That(chart.Notes.Length, Is.EqualTo(4));
                Assert.That(File.Exists(song.AudioPath), Is.True);
            }
        }

        [Test]
        public void OnlineInboxInstallsOneSongSelectivelyAndDeduplicatesBySource()
        {
            const string id = "d5a374a9-2dc0-49a0-ade8-8dbe03972e64";
            string archive = Archive("majdata-" + id + ".adx", zip =>
            {
                AddSong(zip, "", "Online Trial");
                Add(zip, "SOURCE.txt", Encoding.UTF8.GetBytes("https://majdata.net/song?id=" + id + "\n"));
            });
            string online = Path.Combine(storage.InboxDirectory, "Online");
            Directory.CreateDirectory(online);
            string queued = Path.Combine(online, Path.GetFileName(archive));
            File.Copy(archive, queued + ".part");
            Assert.That(storage.HasOnlinePackages(), Is.False);
            File.Copy(archive, Path.Combine(storage.InboxDirectory, "manual.adx"));
            File.Copy(archive, queued);
            Assert.That(storage.HasOnlinePackages(), Is.True);
            string installed = Path.Combine("Songs", "Online Trial");
            ImportReport first = storage.ImportOnlineInbox();
            Assert.That(first.Installed, Is.EqualTo(new[] { installed }));
            Assert.That(first.Diagnostics, Is.Empty);
            Assert.That(File.Exists(queued), Is.False);
            File.Copy(archive, queued);
            Assert.That(storage.ImportOnlineInbox().Installed, Is.EqualTo(new[] { installed }));
            Assert.That(storage.Scan().Songs, Has.Length.EqualTo(1));
            Assert.That(storage.HasOnlinePackages(), Is.False);
            Assert.That(File.Exists(Path.Combine(storage.InboxDirectory, "manual.adx")), Is.True);
        }

        [Test]
        public void OnlineInboxKeepsAnInvalidChartOutsideTheLibrary()
        {
            const string id = "a91283df-ad6c-4a30-8b88-29fdc96a85c8";
            string archive = Archive("majdata-" + id + ".adx", zip =>
            {
                Add(zip, "maidata.txt", Encoding.UTF8.GetBytes("&title=Invalid\n&lv_5=9\n&inote_5=(120){4}[unclosed\nE\n"));
                Add(zip, "track.wav", wave);
                Add(zip, "SOURCE.txt", Encoding.UTF8.GetBytes("https://majdata.net/song?id=" + id + "\n"));
            });
            string online = Path.Combine(storage.InboxDirectory, "Online");
            Directory.CreateDirectory(online);
            File.Copy(archive, Path.Combine(online, Path.GetFileName(archive)));
            ImportReport report = storage.ImportOnlineInbox();
            Assert.That(report.Installed, Is.Empty);
            Assert.That(report.Diagnostics, Has.Length.EqualTo(1));
            Assert.That(storage.HasOnlinePackages(), Is.False);
            Assert.That(Directory.GetFiles(Path.Combine(online, "Rejected")), Has.Length.EqualTo(1));
            Assert.That(storage.Scan().Songs, Is.Empty);
        }

        [Test]
        public void WrappedCollectionsImportValidSiblingsAndIgnoreArchiveMetadata()
        {
            string package = Archive("Collection.adx.zip", zip =>
            {
                Add(zip, "./", Array.Empty<byte>());
                Add(zip, "README.txt", Encoding.UTF8.GetBytes("Collection notes"));
                Add(zip, "./Collection/Vol 1/AA-Broken/maidata.txt", Encoding.UTF8.GetBytes(Maidata("Missing Audio")));
                AddSong(zip, "./Collection//Vol 1/./ZZ-First/", "First", "Maidata.TXT");
                AddSong(zip, "Collection/Vol 2/Extras/Second/", "Second");
                Add(zip, "Collection/Vol 2/Extras/Second/.DS_Store", new byte[] { 1 });
                Add(zip, "Collection/Vol 2/Extras/Thumbs.db", new byte[] { 1 });
                Add(zip, "Collection/Vol 1/__MACOSX/._track.wav", new byte[] { 1 });
                AddSong(zip, "__MACOSX/Fake/", "Mac Metadata");
            });

            ImportReport report = storage.ImportArchive(package);
            Assert.That(report.Installed, Is.EquivalentTo(new[] { Path.Combine("Songs", "First"), Path.Combine("Songs", "Second") }));
            Assert.That(report.Diagnostics, Has.Length.EqualTo(1));
            Assert.That(report.Diagnostics[0], Does.Contain("Collection/Vol 1/AA-Broken"));
            ContentIndex index = storage.Scan();
            Assert.That(index.Songs, Has.Length.EqualTo(2));
            foreach (SongRecord song in index.Songs)
                Assert.That(MaidataReader.ReadChart(song, song.Difficulties[0]).Notes, Has.Length.EqualTo(4));
            Assert.That(File.Exists(Path.Combine(storage.SongsDirectory, "Second", ".DS_Store")), Is.False);
        }

        [Test]
        public void UpgradeExclusionsApplyToDirectSongFoldersOnly()
        {
            string installed = Path.Combine(storage.SongsDirectory, "Legacy");
            WriteSong(installed, "User's Legacy");
            string package = Archive("Upgrade.adx", zip =>
            {
                // Missing audio would be diagnosed if the excluded song were staged.
                Add(zip, "./Legacy/Maidata.txt", Encoding.UTF8.GetBytes(Maidata("Old bundled chart")));
                AddSong(zip, "Collection/Legacy/", "Nested Legacy");
                AddSong(zip, "Dual/", "Co-located song");
                Add(zip, "Dual/SKIN.JSON", Encoding.UTF8.GetBytes("{\"name\":\"Dual Skin\"}"));
            });

            ImportReport report = ImportExcluding(package, "Legacy", "Collection", "Dual");
            Assert.That(report.Installed, Is.EquivalentTo(new[] { Path.Combine("Songs", "Nested Legacy"), Path.Combine("Skins", "Dual Skin") }));
            Assert.That(report.Diagnostics, Is.Empty);
            Assert.That(MaidataReader.ReadSong(installed).Title, Is.EqualTo("User's Legacy"));
            Assert.That(File.Exists(Path.Combine(storage.SkinsDirectory, "Dual Skin", "maidata.txt")), Is.True);
        }

        [TestCase("./Legacy/../escape.txt", "contains '..'")]
        [TestCase("Legacy/./track.wav", "duplicate entry path")]
        [TestCase("__MACOSX/../escape.txt", "contains '..'")]
        public void UpgradeExclusionsAndIgnoredMetadataStillRequireValidArchivePaths(string entryName, string reason)
        {
            string package = Archive("UnsafeUpgrade.adx", zip =>
            {
                AddSong(zip, "Legacy/", "Legacy");
                AddSong(zip, "New/", "New");
                Add(zip, entryName, new byte[] { 1 });
            });

            var error = Assert.Throws<InvalidOperationException>(() => ImportExcluding(package, "Legacy"));
            Assert.That(error.Message, Does.Contain(reason));
            Assert.That(Directory.GetDirectories(storage.SongsDirectory), Is.Empty);
            Assert.That(Directory.Exists(Path.Combine(storage.Root, ".staging")), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RootManifestRemainsAmbiguousWithRealContentFolders(bool rootIsSkin)
        {
            string package = Archive("Ambiguous.zip", zip =>
            {
                if (rootIsSkin)
                    Add(zip, "skin.json", Encoding.UTF8.GetBytes("{\"name\":\"Root Skin\"}"));
                else
                    AddSong(zip, string.Empty, "Root Song");
                AddSong(zip, "Collection/Vol 1/Nested/", "Nested");
            });

            var error = Assert.Throws<InvalidOperationException>(() => storage.ImportArchive(package));
            Assert.That(error.Message, Does.Contain("ambiguous"));
            Assert.That(Directory.GetDirectories(storage.SongsDirectory), Is.Empty);
            Assert.That(Directory.GetDirectories(storage.SkinsDirectory), Is.Empty);
        }

        [Test]
        public void PlacementFailureRollsBackNewFoldersAndPreservesExistingSong()
        {
            string original = Path.Combine(storage.SongsDirectory, "Existing");
            WriteSong(original, "User's Original");
            string package = Archive("PlacementFailure.adx", zip =>
            {
                AddSong(zip, "Good/", "Existing");
                AddSong(zip, "TooLong/", new string('X', 1024));
            });

            Assert.Catch<IOException>(() => storage.ImportArchive(package));
            Assert.That(Directory.GetDirectories(storage.SongsDirectory), Is.EqualTo(new[] { original }));
            Assert.That(MaidataReader.ReadSong(original).Title, Is.EqualTo("User's Original"));
            Assert.That(Directory.GetFileSystemEntries(Path.Combine(storage.Root, ".staging")), Is.Empty);
        }

        [Test]
        public void InstallingACollidingFolderPreservesTheExistingSong()
        {
            string original = Path.Combine(storage.SongsDirectory, "Existing");
            WriteSong(original, "Original");
            string sentinel = Path.Combine(original, "user-notes.txt");
            File.WriteAllText(sentinel, "Keep this user's file.");
            string package = Archive("Collision.zip", zip => AddSong(zip, "Existing/", "Imported"));
            Assert.That(storage.ImportArchive(package).Installed.Length, Is.EqualTo(1));
            Assert.That(File.ReadAllText(sentinel), Is.EqualTo("Keep this user's file."));
            Assert.That(MaidataReader.ReadSong(original).Title, Is.EqualTo("Original"));
            ContentIndex index = storage.Scan();
            Assert.That(index.Songs.Length, Is.EqualTo(2));
            Assert.That(index.Songs[0].Id, Is.Not.EqualTo(index.Songs[1].Id));
        }

        [Test]
        public void APackageWithAnInvalidSongReportsItAndInstallsOnlyValidFolders()
        {
            string package = Archive("Atomic.zip", zip =>
            {
                AddSong(zip, "Good/", "Good");
                Add(zip, "Broken/maidata.txt", Encoding.UTF8.GetBytes(Maidata("Missing Audio")));
            });
            ImportReport report = storage.ImportArchive(package);
            Assert.That(report.Installed, Is.EqualTo(new[] { "Songs/Good" }));
            Assert.That(report.Diagnostics.Length, Is.GreaterThan(0));
            ContentIndex index = storage.Scan();
            Assert.That(index.Songs.Length, Is.EqualTo(1));
            Assert.That(index.Songs[0].Title, Is.EqualTo("Good"));
        }

        [TestCase("../escape.txt")]
        [TestCase("..\\escape.txt")]
        public void TraversalEntriesAreRejectedBeforeInstallingContent(string entryName)
        {
            string package = Archive("Traversal.zip", zip =>
            {
                AddSong(zip, "Song/", "Owned");
                Add(zip, entryName, new byte[] { 1, 2, 3 });
            });
            AssertRejected(package);
        }

        [Test]
        public void AbsoluteEntriesCannotWriteOutsideTheContentLibrary()
        {
            string escaped = Path.Combine(temporaryRoot, "escaped.txt");
            string package = Archive("Absolute.zip", zip =>
            {
                AddSong(zip, "Song/", "Owned");
                Add(zip, escaped.Replace('\\', '/'), new byte[] { 1, 2, 3 });
            });
            AssertRejected(package);
            Assert.That(File.Exists(escaped), Is.False);
        }

        [Test]
        public void UnixSymlinkEntriesAreRejectedInsteadOfBeingInstalledAsResources()
        {
            string package = Archive("Symlink.zip", zip =>
            {
                AddSong(zip, "Song/", "Owned");
                ZipArchiveEntry entry = zip.CreateEntry("Song/link");
                entry.ExternalAttributes = unchecked((int)0xA1FF0000);
                using (Stream stream = entry.Open())
                {
                    byte[] target = Encoding.UTF8.GetBytes("../target");
                    stream.Write(target, 0, target.Length);
                }
            });
            AssertRejected(package);
        }

        [Test]
        public void DuplicateNormalizedEntriesCannotOverwriteAnEarlierResource()
        {
            string package = Archive("Duplicate.zip", zip =>
            {
                AddSong(zip, "Song/", "Owned");
                Add(zip, "Song/./track.wav", wave);
            });
            AssertRejected(package);
        }

        [Test]
        public void InvalidExtractedFoldersDoNotHideValidSongsDuringRefresh()
        {
            WriteSong(Path.Combine(storage.SongsDirectory, "Good"), "Good");
            string broken = Path.Combine(storage.SongsDirectory, "Broken");
            Directory.CreateDirectory(broken);
            File.WriteAllText(Path.Combine(broken, "maidata.txt"), Maidata("Broken"));
            ContentIndex index = storage.Scan();
            Assert.That(index.Songs.Length, Is.EqualTo(1));
            Assert.That(index.Songs[0].Title, Is.EqualTo("Good"));
            Assert.That(index.Diagnostics.Length, Is.GreaterThan(0));
        }

        private ImportReport ImportExcluding(string package, params string[] folders)
        {
            var method = typeof(ContentStorage).GetMethod(nameof(ContentStorage.ImportArchive),
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(string), typeof(IReadOnlyCollection<string>) }, null);
            Assert.That(method, Is.Not.Null);
            var import = (Func<string, IReadOnlyCollection<string>, ImportReport>)method.CreateDelegate(
                typeof(Func<string, IReadOnlyCollection<string>, ImportReport>), storage);
            return import(package, folders);
        }

        private void AssertRejected(string package)
        {
            ImportReport report = null;
            Exception error = null;
            try { report = storage.ImportArchive(package); }
            catch (Exception exception) { error = exception; }
            Assert.That(error != null || (report != null && report.Diagnostics.Length != 0), Is.True,
                "A rejected package must produce an error, not silent success.");
            if (report != null) Assert.That(report.Installed, Is.Empty);
            Assert.That(Directory.GetDirectories(storage.SongsDirectory), Is.Empty);
            Assert.That(Directory.GetDirectories(storage.SkinsDirectory), Is.Empty);
        }

        [Test]
        public void NativeShopPackageKeepsItsMarkerKeyThroughImport()
        {
            // CommunityChartDownload names the package with a filesystem-safe form of the key
            // ('talobot:True Love Song' becomes 'talobot_True Love Song'). The SOURCE.txt marker
            // inside the archive is authoritative, so the validator must read it rather than
            // reconstruct the key from the filename, or every native shop import is rejected.
            string online = Path.Combine(storage.InboxDirectory, "Online");
            Directory.CreateDirectory(online);
            string package = Path.Combine(online, "community-talobot_True Love Song.adx");
            using (var zip = new ZipArchive(File.Create(package), ZipArchiveMode.Create))
            {
                Add(zip, "SOURCE.txt", Encoding.UTF8.GetBytes("astrodx:talobot:True Love Song\nhttps://adx.talobot.top/?q=True%20Love%20Song\n"));
                AddSong(zip, string.Empty, "True Love Song");
            }

            Assert.That(ContentStorage.OnlineSongSource(package), Is.EqualTo("astrodx:talobot:True Love Song"));
            var report = storage.ImportOnlineInbox();
            Assert.That(report.Diagnostics, Is.Empty);
            Assert.That(report.Installed.Length, Is.EqualTo(1));
            Assert.That(ContentStorage.InstalledCommunitySongs(storage.Scan()), Does.Contain("talobot:True Love Song"));
            Assert.That(Directory.GetFiles(online, "*.adx"), Is.Empty, "an installed package is removed from the online Inbox");
        }

        private void WriteSong(string directory, string title)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "maidata.txt"), Maidata(title), new UTF8Encoding(false));
            File.WriteAllBytes(Path.Combine(directory, "track.wav"), wave);
        }

        private void AddSong(ZipArchive zip, string prefix, string title, string maidataName = "maidata.txt")
        {
            Add(zip, prefix + maidataName, Encoding.UTF8.GetBytes(Maidata(title)));
            Add(zip, prefix + "track.wav", wave);
        }

        private string Archive(string filename, Action<ZipArchive> write)
        {
            string path = Path.Combine(temporaryRoot, filename);
            using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create)) write(zip);
            return path;
        }

        private static void Add(ZipArchive zip, string path, byte[] bytes)
        {
            using (Stream stream = zip.CreateEntry(path).Open()) stream.Write(bytes, 0, bytes.Length);
        }

        private static string Maidata(string title)
        {
            return "&title=" + title + "\n&artist=User\n&first=0.25\n&first_5=-0.125\n"
                + "&lv_5=12+\n&des_5=User\n&inote_5=(120){4}1,2,3,4,E\n";
        }

        private static byte[] OwnedWave()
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
    }
}
