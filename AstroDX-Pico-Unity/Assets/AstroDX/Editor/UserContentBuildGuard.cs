using System;
using System.Collections.Generic;
using System.IO;
using AstroDX.Runtime.Content;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AstroDX.Editor
{
    // Paid/user content stays external. Only one reviewed CC0 bundle may enter development players.
    public sealed class UserContentBuildGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public static readonly string DebugStagingFolder = "Assets/StreamingAssets/" + DebugBundle.StagedFolderName;
        private static readonly string[] ExternalOnlyFolders =
        {
            "Assets/UserContent", "Assets/LocalContent", "Assets/PaidResources",
            "Assets/AstroDX/UserContent", "Assets/AstroDX/Content",
            "Assets/StreamingAssets/Songs", "Assets/StreamingAssets/Skins", "Assets/StreamingAssets/Inbox",
            "Assets/Resources/Songs", "Assets/Resources/Skins", "Assets/Resources/Inbox"
        };
        private static readonly HashSet<string> ExternalOnlyExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".adx", ".zip", ".unitypackage", ".ogg", ".mp3", ".wav", ".flac", ".m4a", ".aac",
            ".fbx", ".obj", ".gltf", ".glb", ".bundle", ".unity3d", ".txt"
        };
        private const string UiFontLicense = "Assets/AstroDX/Runtime/Presentation/Resources/AstroDXUiFonts/OFL.txt";
        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".tga", ".psd"
        };

        // Reviewed project-owned model assets (the maimai cabinet imported from the MIT-licensed
        // MaiDXR project; provenance in Assets/AstroDX/Art/Cabinet/SOURCE.md). These are project
        // content written and reviewed in this repository, not user-supplied song/skin resources, so
        // the external-only model/image rules below must not reject them.
        private static readonly string[] ReviewedModelFolders =
        {
            "Assets/AstroDX/Art/Cabinet", "Assets/AstroDX/Resources/Cabinet"
        };

        public int callbackOrder => -1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform is not (BuildTarget.Android or BuildTarget.StandaloneLinux64))
                throw new BuildFailedException("AstroDX player builds must target Android or Linux x86_64.");
            ValidateProjectAssets((report.summary.options & BuildOptions.Development) != 0);
            if (report.summary.platform == BuildTarget.Android) RequireHandTracking();
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            var paths = new List<string>();
            foreach (PackedAssets packed in report.packedAssets)
                foreach (PackedAssetInfo entry in packed.contents) paths.Add(entry.sourceAssetPath);
            var violations = FindViolations(paths, (report.summary.options & BuildOptions.Development) != 0);
            if (violations.Count == 0) return;
            string output = report.summary.outputPath;
            string extension = Path.GetExtension(output);
            if ((extension.Equals(".apk", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".aab", StringComparison.OrdinalIgnoreCase)) && File.Exists(output))
                File.Delete(output);
            throw BoundaryFailure(violations);
        }

        public static void ValidateProjectAssets() => ValidateProjectAssets(developmentBuild: false);

        public static void ValidateProjectAssets(bool developmentBuild)
        {
            var violations = FindViolations(AssetDatabase.GetAllAssetPaths(), developmentBuild);
            if (violations.Count != 0) throw BoundaryFailure(violations);
        }

        private static List<string> FindViolations(IEnumerable<string> paths, bool developmentBuild)
        {
            string streaming = Path.Combine(Application.dataPath, "StreamingAssets");
            string bundle = Path.Combine(streaming, DebugBundle.StagedFolderName, DebugBundle.PackageName);
            bool approvedDebugBundle = developmentBuild && DebugBundle.Matches(bundle);
            var violations = new List<string>();
            foreach (string path in paths)
                if (IsExternalContent(path, approvedDebugBundle)) violations.Add(path);
            // StreamingAssets is copied verbatim, including files not yet imported by AssetDatabase.
            if (Directory.Exists(streaming))
                foreach (string file in Directory.GetFileSystemEntries(streaming, "*", SearchOption.AllDirectories))
                {
                    string path = "Assets/" + file.Substring(Application.dataPath.Length + 1).Replace('\\', '/');
                    if (IsExternalContent(path, approvedDebugBundle) && !violations.Contains(path)) violations.Add(path);
                }
            return violations;
        }

        public static void RequireHandTracking()
        {
            const string settingPath = "Assets/Resources/PXR_ProjectSetting.asset";
            ScriptableObject setting = AssetDatabase.LoadAssetAtPath<ScriptableObject>(settingPath);
            if (setting == null)
                throw new BuildFailedException("PICO project settings asset is missing: " + settingPath);
            using (var serialized = new SerializedObject(setting))
            {
                SerializedProperty handTracking = serialized.FindProperty("handTracking");
                if (handTracking == null || !handTracking.boolValue)
                    throw new BuildFailedException("Enable Hand Tracking in " + settingPath
                        + " using the PICO Inspector, then save. The build command does not modify SDK features.");
            }
        }

        private static bool IsExternalContent(string path, bool approvedDebugBundle)
        {
            if (string.IsNullOrEmpty(path)) return false;
            path = path.Replace('\\', '/');
            if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.Equals(DebugStagingFolder, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(DebugStagingFolder + "/", StringComparison.OrdinalIgnoreCase)
                || path.Equals(DebugStagingFolder + ".meta", StringComparison.OrdinalIgnoreCase))
            {
                if (!approvedDebugBundle) return true;
                string reviewed = DebugStagingFolder + "/" + DebugBundle.PackageName;
                return !path.Equals(DebugStagingFolder, StringComparison.Ordinal)
                    && !path.Equals(reviewed, StringComparison.Ordinal)
                    && !path.Equals(reviewed + ".meta", StringComparison.Ordinal)
                    && !path.Equals(DebugStagingFolder + ".meta", StringComparison.Ordinal);
            }
            foreach (string folder in ExternalOnlyFolders)
                if (path.Equals(folder, StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string folder in ReviewedModelFolders)
                if (path.Equals(folder, StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)) return false;
            // Bundle the license alongside the project's localized UI fonts.
            if (path.Equals(UiFontLicense, StringComparison.Ordinal)) return false;
            string name = Path.GetFileName(path);
            if (name.Equals("maidata.txt", StringComparison.OrdinalIgnoreCase)
                || name.Equals("skin.json", StringComparison.OrdinalIgnoreCase)) return true;
            string extension = Path.GetExtension(path);
            if (ExternalOnlyExtensions.Contains(extension)) return true;
            return path.StartsWith("Assets/AstroDX/", StringComparison.OrdinalIgnoreCase)
                && ImageExtensions.Contains(extension);
        }

        private static BuildFailedException BoundaryFailure(List<string> paths)
        {
            const int maximumShown = 24;
            string details = string.Join("\n", paths.GetRange(0, Math.Min(paths.Count, maximumShown)));
            if (paths.Count > maximumShown) details += "\n... additional forbidden content paths omitted.";
            return new BuildFailedException("User-owned song/skin resources must not enter source or player assets."
                + " Move them outside this Unity project into the app's persistent AstroDX/Songs, Skins, or Inbox folders."
                + " Only the hash-pinned CC0 debug bundle is allowed, and only in Development Builds:\n" + details);
        }
    }
}
