using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Runtime XR hook populated by <c>AstroDX.Pico</c> so <c>AstroDX.Runtime</c> can adjust
	///     device foveation without taking a direct assembly dependency on the PICO SDK.
	/// </summary>
	public static class XrGraphicsHook
	{
		public static Action<int> ApplyFoveationLevel;

		/// <summary>Enables or disables camera passthrough as the XR display background.</summary>
		public static Action<bool> SetPassthrough;
	}

	/// <summary>
	///     Applies user-selected graphics quality settings (URP Render Scale, MSAA, XR foveation,
	///     camera flags, and low-power cabinet LED mode) at startup and on menu changes.
	/// </summary>
	public static class GraphicsQualityController
	{
		public static void Apply(AstroDXSettings settings, Camera camera, CabinetVisual cabinet = null)
		{
			if (settings == null)
				return;

			ConfigureCamera(camera);

			if (Application.isPlaying)
			{
				var urpAsset = (QualitySettings.renderPipeline as UniversalRenderPipelineAsset)
				               ?? (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset);
				if (urpAsset != null)
					ApplyToPipelineAsset(urpAsset, settings);
			}

			XrGraphicsHook.ApplyFoveationLevel?.Invoke(settings.FoveationLevel);
			XrGraphicsHook.SetPassthrough?.Invoke(settings.PassthroughEnabled);
			cabinet?.SetLowPowerMode(settings.GraphicsQuality == (int)GraphicsQualityPreset.Low);
		}

		public static void ConfigureCamera(Camera camera)
		{
			if (camera == null)
				return;

			camera.allowHDR = false;
			camera.useOcclusionCulling = false;
			camera.nearClipPlane = 0.05f;
			camera.farClipPlane = 25f;

			var cameraData = camera.GetComponent<UniversalAdditionalCameraData>();
			if (cameraData != null)
			{
				cameraData.renderPostProcessing = false;
				cameraData.requiresDepthOption = CameraOverrideOption.Off;
				cameraData.requiresColorOption = CameraOverrideOption.Off;
				cameraData.antialiasing = AntialiasingMode.None;
			}
		}

		public static void ApplyToPipelineAsset(UniversalRenderPipelineAsset asset, AstroDXSettings settings)
		{
			if (asset == null || settings == null)
				return;

			asset.renderScale = Mathf.Clamp(settings.RenderScale, 0.75f, 1.25f);
			asset.msaaSampleCount = AstroDXSettings.NormalizeMsaa(settings.MsaaLevel);
		}

		public static string FormatPreset(int preset) => (GraphicsQualityPreset)preset switch
		{
			GraphicsQualityPreset.Low    => "Low",
			GraphicsQualityPreset.Medium => "Medium",
			GraphicsQualityPreset.High   => "High",
			GraphicsQualityPreset.Ultra  => "Ultra",
			_                            => "Custom"
		};

		public static string FormatMsaa(int msaa) => AstroDXSettings.NormalizeMsaa(msaa) switch
		{
			1 => "OFF",
			2 => "2x",
			_ => "4x"
		};

		public static string FormatFoveation(int level) => Mathf.Clamp(level, 0, 4) switch
		{
			0 => "OFF",
			1 => "Low",
			2 => "Med",
			3 => "High",
			_ => "TopHigh"
		};
	}
}
