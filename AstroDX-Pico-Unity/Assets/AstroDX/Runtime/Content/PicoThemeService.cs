using System;
using System.Collections.Generic;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
#endif

namespace AstroDX.Runtime.Content
{
	/// <summary>One installed PICO scene (environment) package that can become the room background.</summary>
	public sealed class PicoSceneTheme
	{
		public string Package = string.Empty;
		public string Tag = string.Empty;
		public string DisplayName = string.Empty;

		/// <summary>System scenes ship with the headset; custom themes are third-party packages.</summary>
		public bool IsSystem;

		public override string ToString() => DisplayName + (IsSystem ? "" : "  ·");
	}

	/// <summary>
	///     Lists and switches the PICO OS environment ("scene") that surrounds the cabinet, following
	///     the mechanism documented by PicoThemeManager: the launcher reads
	///     <c>Settings.Global.SceneManager.CurPackage</c>, <c>SceneManager.CurrentScene</c>,
	///     <c>current_scene</c> and <c>scene_change_type</c>.
	///     <para>
	///     Writing those keys needs <c>android.permission.WRITE_SECURE_SETTINGS</c>, which a sideloaded
	///     APK never holds by default. The service therefore reports <see cref="CanApply"/> and the
	///     exact adb command instead of failing silently. Enumeration (and therefore the picker) works
	///     without the permission.
	///     </para>
	/// </summary>
	public static class PicoThemeService
	{
		public const string Permission = "android.permission.WRITE_SECURE_SETTINGS";

		/// <summary>Packages the launcher itself uses and that must not be offered as a choice.</summary>
		static readonly string[] Ignored = { "default_scene", "AIGC", "Emulator", "Default" };

		/// <summary>True on a PICO device where scene packages can be enumerated.</summary>
		public static bool Available
		{
			get
			{
#if UNITY_ANDROID && !UNITY_EDITOR
				return true;
#else
				return false;
#endif
			}
		}

		/// <summary>True when this app may write the secure settings that switch the environment.</summary>
		public static bool CanApply
		{
			get
			{
#if UNITY_ANDROID && !UNITY_EDITOR
				try
				{
					using var activity = CurrentActivity();
					if (activity == null)
						return false;
					return activity.Call<int>("checkSelfPermission", Permission) == 0;
				}
				catch (Exception)
				{
					return false;
				}
#else
				return false;
#endif
			}
		}

		/// <summary>Command the user can run once over adb to enable switching.</summary>
		public static string GrantCommand
		{
			get
			{
#if UNITY_ANDROID && !UNITY_EDITOR
				try
				{
					using var activity = CurrentActivity();
					string package = activity != null ? activity.Call<string>("getPackageName") : "com.astrodx.pico";
					return "adb shell pm grant " + package + " " + Permission;
				}
				catch (Exception)
				{
					return "adb shell pm grant com.astrodx.pico " + Permission;
				}
#else
				return "adb shell pm grant com.astrodx.pico " + Permission;
#endif
			}
		}

		/// <summary>Every installed PICO scene package, system scenes first, then custom themes.</summary>
		public static List<PicoSceneTheme> List()
		{
			var themes = new List<PicoSceneTheme>();
#if UNITY_ANDROID && !UNITY_EDITOR
			try
			{
				using var activity = CurrentActivity();
				if (activity == null)
					return themes;

				using var manager = activity.Call<AndroidJavaObject>("getPackageManager");
				using var installed = manager.Call<AndroidJavaObject>("getInstalledPackages", 0);
				int count = installed.Call<int>("size");
				for (int i = 0; i < count; i++)
				{
					using var info = installed.Call<AndroidJavaObject>("get", i);
					string package = info.Get<string>("packageName");
					if (string.IsNullOrEmpty(package) || !package.StartsWith("com.pvr.", StringComparison.Ordinal) ||
					    !package.EndsWith(".scene", StringComparison.Ordinal))
						continue;

					string tag = ReadSceneTag(manager, package);
					if (string.IsNullOrEmpty(tag) || Array.IndexOf(Ignored, tag) >= 0)
						continue;

					themes.Add(new PicoSceneTheme
					{
						Package = package,
						Tag = tag,
						DisplayName = ReadSceneName(manager, package, tag),
						IsSystem = package == "com.pvr.scenemanager"
					});
				}
			}
			catch (Exception error)
			{
				Debug.LogWarning("[AstroDX] PICO scene enumeration failed: " + error.Message);
			}

			themes.Sort((a, b) =>
			{
				if (a.IsSystem != b.IsSystem)
					return a.IsSystem ? -1 : 1;
				return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
			});
#endif
			return themes;
		}

		/// <summary>Switches the PICO environment to the given scene. Returns false without permission.</summary>
		public static bool Apply(PicoSceneTheme theme)
		{
			if (theme == null)
				return false;
			return Apply(theme.Package, theme.Tag);
		}

		/// <summary>
		///     Resolves an installed scene package's APK path (world-readable public source dir), so the
		///     panorama inside can be rendered by the app itself without touching secure settings.
		/// </summary>
		public static string ApkPath(string package)
		{
#if UNITY_ANDROID && !UNITY_EDITOR
			if (string.IsNullOrEmpty(package))
				return string.Empty;
			try
			{
				using var activity = CurrentActivity();
				using var manager = activity.Call<AndroidJavaObject>("getPackageManager");
				using var info = manager.Call<AndroidJavaObject>("getApplicationInfo", package, 0);
				return info.Get<string>("publicSourceDir") ?? string.Empty;
			}
			catch (Exception error)
			{
				Debug.LogWarning("[AstroDX] Scene APK lookup failed for " + package + ": " + error.Message);
				return string.Empty;
			}
#else
			return string.Empty;
#endif
		}

		/// <summary>Switches the PICO environment, or restores the default room when tag is empty.</summary>
		public static bool Apply(string package, string tag)
		{
#if UNITY_ANDROID && !UNITY_EDITOR
			if (!CanApply)
				return false;

			try
			{
				using var activity = CurrentActivity();
				using var resolver = activity.Call<AndroidJavaObject>("getContentResolver");
				using var global = new AndroidJavaClass("android.provider.Settings$Global");
				long stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

				if (string.IsNullOrEmpty(tag))
				{
					global.CallStatic<bool>("putString", resolver, "SceneManager.CurPackage", null);
					global.CallStatic<bool>("putString", resolver, "SceneManager.CurrentScene", string.Empty);
					global.CallStatic<bool>("putString", resolver, "current_scene", "default_scene");
					global.CallStatic<int>("putInt", resolver, "current_support_skybox", 0);
					global.CallStatic<bool>("putString", resolver, "current_scene_custom", null);
					global.CallStatic<bool>("putString", resolver, "scene_change_type", stamp + "1");
					return true;
				}

				global.CallStatic<bool>("putString", resolver, "SceneManager.CurPackage", package);
				global.CallStatic<bool>("putString", resolver, "SceneManager.CurrentScene", tag);
				global.CallStatic<bool>("putString", resolver, "current_scene",
					"/assets/scene/" + tag + "/Scene_" + tag + "_1_1.unity3d");
				global.CallStatic<bool>("putString", resolver, "scene_change_type", stamp + "1");
				return true;
			}
			catch (Exception error)
			{
				Debug.LogWarning("[AstroDX] PICO scene switch failed: " + error.Message);
				return false;
			}
#else
			return false;
#endif
		}

#if UNITY_ANDROID && !UNITY_EDITOR
		static AndroidJavaObject CurrentActivity()
		{
			using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
			return player.GetStatic<AndroidJavaObject>("currentActivity");
		}

		static string ReadSceneTag(AndroidJavaObject manager, string package)
		{
			try
			{
				using var resources = manager.Call<AndroidJavaObject>("getResourcesForApplication", package);
				int id = resources.Call<int>("getIdentifier", "sceneTag", "string", package);
				return id == 0 ? null : resources.Call<string>("getString", id);
			}
			catch (Exception)
			{
				return null;
			}
		}

		static string ReadSceneName(AndroidJavaObject manager, string package, string tag)
		{
			try
			{
				using var resources = manager.Call<AndroidJavaObject>("getResourcesForApplication", package);
				int id = resources.Call<int>("getIdentifier", "SceneName_" + tag, "string", package);
				string name = id == 0 ? null : resources.Call<string>("getString", id);
				return string.IsNullOrEmpty(name) ? tag : name;
			}
			catch (Exception)
			{
				return tag;
			}
		}
#endif
	}
}
