using System;
using System.IO;
using AstroDX.Pico;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstroDX.Editor
{
    public static class ProjectCommands
    {
        public const string ScenePath = "Assets/AstroDX/Scenes/AstroDX.unity";
        public const string ApplicationId = "com.astrodx.pico";

        [MenuItem("AstroDX/Create or Open Game Scene")]
        public static void CreateOrOpenGameScene()
        {
            RequireEditMode();
            PreserveOpenScenes();
            if (File.Exists(ScenePath))
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                SetBuildScene();
                Debug.Log("AstroDX: opened existing game scene without replacing its contents.");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("AstroDX");
            Undo.RegisterCreatedObjectUndo(root, "Create AstroDX scene");
            var trackingRoot = new GameObject("Tracking Root").transform;
            trackingRoot.SetParent(root.transform, false);
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(trackingRoot, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 25f;
            camera.fieldOfView = 90f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.stereoTargetEye = StereoTargetEyeMask.Both;
            camera.allowHDR = false;
            camera.useOcclusionCulling = false;
            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<HeadPoseTracker>();

            var board = new GameObject("Play Board").transform;
            board.SetParent(root.transform, false);
            board.position = camera.transform.position + camera.transform.forward * 0.70f
                - camera.transform.up * 0.20f;
            board.rotation = camera.transform.rotation;
            board.localScale = Vector3.one * 0.45f;

            var input = root.AddComponent<InputHub>();
            root.AddComponent<DesktopContactSource>();
            root.AddComponent<PicoHandContactSource>();
            root.AddComponent<XrControllerTouchSource>();
            root.AddComponent<PicoXrVisuals>();
            var app = root.AddComponent<AstroDXApp>();
            app.ConfigureScene(camera, trackingRoot, board, input);
            EditorUtility.SetDirty(app);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new IOException("Could not save the AstroDX game scene: " + ScenePath);

            PlayerSettings.companyName = "AstroDX";
            PlayerSettings.productName = "AstroDX PICO";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, ApplicationId);
            SetBuildScene();
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root;
            Debug.Log("AstroDX: saved " + ScenePath + ". SDK/provider/hand settings were not changed.");
        }

        [MenuItem("AstroDX/Validate External Content Boundary")]
        public static void ValidateContentBoundary()
        {
            UserContentBuildGuard.ValidateProjectAssets();
            Debug.Log("AstroDX: no local song/skin packages are present in player asset locations.");
        }

        /// <summary>
        ///     Turns the PICO SDK's hand-tracking feature on and saves the project settings asset.
        ///     A freshly created worktree gets its Library rebuilt, and the SDK then rewrites this
        ///     asset back to its compiled-in default (off) during the first import - which the build
        ///     guard correctly refuses to paper over. Run this through -executeMethod before the
        ///     build so a scripted build can consent to the feature the same way the Inspector does.
        /// </summary>
        public static void EnableHandTracking()
        {
            const string settingPath = "Assets/Resources/PXR_ProjectSetting.asset";
            ScriptableObject setting = AssetDatabase.LoadAssetAtPath<ScriptableObject>(settingPath);
            if (setting == null)
                throw new BuildFailedException("PICO project settings asset is missing: " + settingPath);
            using (var serialized = new SerializedObject(setting))
            {
                SerializedProperty handTracking = serialized.FindProperty("handTracking");
                if (handTracking == null)
                    throw new BuildFailedException("PICO project settings asset has no handTracking field.");
                handTracking.boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("AstroDX: hand tracking enabled in " + settingPath);
        }

        [MenuItem("AstroDX/Build Android Development APK")]
        public static void BuildAndroid()
        {
            RequireEditMode();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new BuildFailedException("Open this project with Android as the active build target first.");
            UserContentBuildGuard.ValidateProjectAssets();
            UserContentBuildGuard.RequireHandTracking();
            CreateOrOpenGameScene();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            using (new DebugContentStage(projectRoot))
            {
                string output = Path.Combine(projectRoot, "Builds", "Android", "AstroDX-Pico.apk");
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                bool customKeystore = PlayerSettings.Android.useCustomKeystore;
                BuildReport report;
                try
                {
                    // This command creates a local Development APK, not a release artifact.
                    PlayerSettings.Android.useCustomKeystore = false;
                    report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = new[] { ScenePath },
                        locationPathName = output,
                        target = BuildTarget.Android,
                        options = BuildOptions.Development
                    });
                }
                finally
                {
                    PlayerSettings.Android.useCustomKeystore = customKeystore;
                }
                if (report.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException("AstroDX Android build failed: " + report.summary.result);
                Debug.Log("AstroDX: Android development APK built at " + output);
            }
        }

        [MenuItem("AstroDX/Build Linux Development Player")]
        public static void BuildLinux()
        {
            RequireEditMode();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneLinux64)
                throw new BuildFailedException("Open this project with Linux x86_64 as the active build target first.");
            UserContentBuildGuard.ValidateProjectAssets();
            CreateOrOpenGameScene();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string output = Path.Combine(projectRoot, "Builds", "Linux", "AstroDX.x86_64");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var target = NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(target);
            using (new DebugContentStage(projectRoot))
            {
                try
                {
                    PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                    var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = new[] { ScenePath },
                        locationPathName = output,
                        target = BuildTarget.StandaloneLinux64,
                        options = BuildOptions.Development
                    });
                    if (report.summary.result != BuildResult.Succeeded)
                        throw new BuildFailedException("AstroDX Linux build failed: " + report.summary.result);
                }
                finally
                {
                    PlayerSettings.SetScriptingBackend(target, backend);
                }
            }
            Debug.Log("AstroDX: Linux development player built at " + output);
        }

        [MenuItem("AstroDX/Validate Debug Bundle Staging")]
        public static void ValidateDebugBundleStaging()
        {
            RequireEditMode();
            UserContentBuildGuard.ValidateProjectAssets();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            using (new DebugContentStage(projectRoot))
            {
                UserContentBuildGuard.ValidateProjectAssets(developmentBuild: true);
                bool blocked = false;
                try { UserContentBuildGuard.ValidateProjectAssets(developmentBuild: false); }
                catch (BuildFailedException) { blocked = true; }
                if (!blocked) throw new BuildFailedException("Release validation accepted the debug bundle.");
                Debug.Log("DEBUG_STAGING_OK: exact CC0 bundle accepted for Development and rejected for release.");
            }
            UserContentBuildGuard.ValidateProjectAssets();
            Debug.Log("DEBUG_STAGING_CLEANUP_OK");
        }

        /// <summary>Owns only the files created by this attempt; never recursively deletes user directories.</summary>
        private sealed class DebugContentStage : IDisposable
        {
            private readonly string parent;
            private readonly string directory;
            private readonly string package;
            private bool ownsParent;
            private bool ownsParentMeta;
            private bool ownsDirectory;
            private bool disposed;

            public DebugContentStage(string projectRoot)
            {
                string source = Path.GetFullPath(Path.Combine(projectRoot, "..", "DebugContent", DebugBundle.PackageName));
                if (!DebugBundle.Matches(source))
                    throw new BuildFailedException("Missing or modified reviewed CC0 debug bundle: " + source);
                parent = Path.Combine(projectRoot, "Assets", "StreamingAssets");
                directory = Path.Combine(parent, DebugBundle.StagedFolderName);
                package = Path.Combine(directory, DebugBundle.PackageName);
                if (Directory.Exists(directory) || File.Exists(directory) || File.Exists(directory + ".meta"))
                    throw new BuildFailedException("Debug staging path is already present; move it aside without deleting user data: " + directory);
                try
                {
                    bool missingParent = !Directory.Exists(parent);
                    ownsParentMeta = !File.Exists(parent + ".meta");
                    Directory.CreateDirectory(parent);
                    ownsParent = missingParent;
                    Directory.CreateDirectory(directory);
                    ownsDirectory = true;
                    File.Copy(source, package, overwrite: false);
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    UserContentBuildGuard.ValidateProjectAssets(developmentBuild: true);
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (ownsDirectory)
                {
                    File.Delete(package);
                    File.Delete(package + ".meta");
                    if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0)
                        Directory.Delete(directory);
                    File.Delete(directory + ".meta");
                }
                if (ownsParent && Directory.Exists(parent) && Directory.GetFileSystemEntries(parent).Length == 0)
                {
                    Directory.Delete(parent);
                    if (ownsParentMeta) File.Delete(parent + ".meta");
                }
                if (ownsDirectory || ownsParent) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
        }

        private static void SetBuildScene()
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void RequireEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before editing or building the game scene.");
        }

        private static void PreserveOpenScenes()
        {
            bool dirty = false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                dirty |= SceneManager.GetSceneAt(i).isDirty;
            if (!dirty) return;
            if (Application.isBatchMode)
                throw new InvalidOperationException("Unsaved scenes are open; refusing to discard them in batch mode.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException("Scene operation canceled; unsaved scenes were preserved.");
        }
    }
}
