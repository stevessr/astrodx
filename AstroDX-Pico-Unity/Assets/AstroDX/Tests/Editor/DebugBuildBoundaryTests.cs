using System.IO;
using AstroDX.Editor;
using AstroDX.Runtime.Content;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace AstroDX.Tests
{
    public sealed class DebugBuildBoundaryTests
    {
        private string parent;
        private string folder;
        private string package;
        private bool ownsParent;
        private bool ownsFolder;

        [SetUp]
        public void SetUp()
        {
            parent = Path.Combine(Application.dataPath, "StreamingAssets");
            folder = Path.Combine(parent, DebugBundle.StagedFolderName);
            package = Path.Combine(folder, DebugBundle.PackageName);
            if (Directory.Exists(folder) || File.Exists(folder) || File.Exists(folder + ".meta"))
                Assert.Ignore("Reserved debug staging path is already in use; never touch its existing content.");
            ownsParent = !Directory.Exists(parent);
        }

        [TearDown]
        public void TearDown()
        {
            if (ownsFolder)
            {
                File.Delete(package);
                File.Delete(package + ".meta");
                File.Delete(Path.Combine(folder, "unreviewed.data"));
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
                File.Delete(folder + ".meta");
            }
            if (ownsParent && Directory.Exists(parent) && Directory.GetFileSystemEntries(parent).Length == 0)
            {
                Directory.Delete(parent);
                File.Delete(parent + ".meta");
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private void StageReviewedBundle()
        {
            Directory.CreateDirectory(folder);
            ownsFolder = true;
            string source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "DebugContent", DebugBundle.PackageName));
            File.Copy(source, package);
        }

        [Test]
        public void ReviewedBundleIsAcceptedOnlyWhenDevelopmentIsExplicit()
        {
            StageReviewedBundle();
            UserContentBuildGuard.ValidateProjectAssets(developmentBuild: true);
            Assert.Throws<BuildFailedException>(() => UserContentBuildGuard.ValidateProjectAssets(developmentBuild: false));
            Assert.Throws<BuildFailedException>(() => UserContentBuildGuard.ValidateProjectAssets());
        }

        [Test]
        public void DevelopmentCannotHideUnreviewedFilesInTheDebugFolder()
        {
            StageReviewedBundle();
            File.WriteAllText(Path.Combine(folder, "unreviewed.data"), "not a reviewed CC0 resource");
            Assert.Throws<BuildFailedException>(() => UserContentBuildGuard.ValidateProjectAssets(developmentBuild: true));
        }

        [Test]
        public void DevelopmentRejectsAnAlteredBundleEvenWithTheApprovedFileName()
        {
            StageReviewedBundle();
            using (var file = new FileStream(package, FileMode.Open, FileAccess.Write)) file.WriteByte(0);
            Assert.Throws<BuildFailedException>(() => UserContentBuildGuard.ValidateProjectAssets(developmentBuild: true));
        }

        [Test]
        public void ExistingStagingContentIsNotDeletedByTheBuildCommand()
        {
            StageReviewedBundle();
            string sentinel = Path.Combine(folder, "unreviewed.data");
            File.WriteAllText(sentinel, "preserve this existing resource");
            Assert.Throws<BuildFailedException>(() => ProjectCommands.ValidateDebugBundleStaging());
            Assert.That(File.ReadAllText(sentinel), Is.EqualTo("preserve this existing resource"));
            Assert.That(DebugBundle.Matches(package), Is.True);
        }

        [Test]
        public void ValidateDebugBundleStagingCyclesThroughStagingAndCleanup()
        {
            ProjectCommands.ValidateDebugBundleStaging();
            Assert.That(Directory.Exists(folder), Is.False);
            Assert.That(File.Exists(folder + ".meta"), Is.False);
            if (ownsParent) Assert.That(Directory.Exists(parent), Is.False);
        }

        [Test]
        public void ReleaseRejectsEntireDebugSubtreeEvenWithInertExtensions()
        {
            Directory.CreateDirectory(folder);
            ownsFolder = true;
            File.WriteAllText(Path.Combine(folder, "readme.md"), "plain text, no chart or audio");
            Assert.Throws<BuildFailedException>(() => UserContentBuildGuard.ValidateProjectAssets(developmentBuild: false));
            Assert.Throws<BuildFailedException>(() => UserContentBuildGuard.ValidateProjectAssets(developmentBuild: true));
        }

        [Test]
        public void OrphanDebugMetaResidueIsRejectedInRelease()
        {
            // Simulates a previous crash that removed the folder but left Unity's folder meta.
            Directory.CreateDirectory(parent);
            File.WriteAllText(folder + ".meta", "folder meta left behind");
            try
            {
                Assert.Throws<BuildFailedException>(() => UserContentBuildGuard.ValidateProjectAssets(developmentBuild: false));
            }
            finally
            {
                File.Delete(folder + ".meta");
            }
        }
    }
}
