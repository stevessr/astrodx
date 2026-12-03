using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	public enum GraphicsQualityPreset
	{
		Low = 0,
		Medium = 1,
		High = 2,
		Ultra = 3,
		Custom = 4
	}

	/// <summary>
	///     Player-tweakable presentation settings, persisted via PlayerPrefs.
	///     Deliberately presentation-only: nothing here mutates SDK/provider/project settings.
	/// </summary>
	public sealed class AstroDXSettings
	{
		const string KeyTimingOffset   = "astrodx.timingOffsetMs";
		const string KeyMusicVolume    = "astrodx.musicVolume";
		const string KeyHitSoundEnabled = "astrodx.hitSoundsEnabled";
		const string KeyHitSoundVolume  = "astrodx.hitSoundVolume";
		const string KeyButtonSoundVolume = "astrodx.buttonSoundVolume";
		const string KeyLanguage = "astrodx.language";
		const string KeyMirrorRightCabinet = "astrodx.mirrorRightCabinet";
		const string KeyBoardRadius    = "astrodx.boardRadius";
		const string KeyBoardDist      = "astrodx.boardDistance";
		const string KeyBoardVert      = "astrodx.boardVertical";
		const string KeyBoardTilt      = "astrodx.boardTilt";
		const string KeyTravelTime     = "astrodx.recenterTravel";
		const string KeySkin           = "astrodx.selectedSkin";
		const string KeyLightIntensity = "astrodx.cabinetLightIntensity";
		const string KeyNoteSpeed      = "astrodx.noteSpeed";
		const string KeyTouchSpeed     = "astrodx.touchSpeed";
		const string KeyBackgroundDim  = "astrodx.backgroundDim";
		const string KeyGameplayDevice = "astrodx.gameplayDevice";
		const string KeyControllerMode = "astrodx.controllerPlayMode";
		const string KeyHaptics        = "astrodx.hapticsEnabled";
		const string KeyCenterDisplay  = "astrodx.showCenterDisplay";
		const string KeySnapTurn       = "astrodx.snapTurnEnabled";
		const string KeyCabinetTheme   = "astrodx.cabinetTheme";
		const string KeyMenuSensitivity = "astrodx.menuSensitivity";
		const string KeyNoteMotion = "astrodx.noteMotion";
		const string KeyDisplayMode = "astrodx.displayMode";
		const string KeyReducedEffects = "astrodx.reducedEffects";
		const string KeyWideWindow = "astrodx.wideWindow";
		const string KeyBackgroundImage = "astrodx.backgroundImage";
		const string KeyBuiltInTheme = "astrodx.builtinTheme";
		const string KeySceneThemePackage = "astrodx.sceneThemePackage";
		const string KeyPassthrough = "astrodx.passthrough";
		const string KeyGraphicsQuality = "astrodx.graphicsQuality";
		const string KeyRenderScale    = "astrodx.renderScale";
		const string KeyMsaaLevel      = "astrodx.msaaLevel";
		const string KeyFoveationLevel = "astrodx.foveationLevel";
		const string KeyCabinetSensorGuide = "astrodx.cabinetSensorGuide";
		const string KeyCabinetCenterMode = "astrodx.cabinetCenterMode";
		const string KeyCabinetUpperAdditive = "astrodx.cabinetUpperAdditive";
		const string KeyMenuStyle = "astrodx.menuStyle";
		const string KeyCoverOpacity = "astrodx.coverArtOpacity";
		const string KeyMenuPalette = "astrodx.menuPalette";

		static readonly int[] MsaaOptions = { 1, 2, 4 };

		/// <summary>User audio-vs-judgement offset in seconds (+ = judge later relative to audio).</summary>
		public double TimingOffsetSeconds;

		/// <summary>Music playback volume 0..1.</summary>
		public float MusicVolume = 1f;

		/// <summary>Whether note/key hit sounds are enabled during gameplay.</summary>
		public bool HitSoundsEnabled = true;

		/// <summary>Hit sound playback volume 0..1.</summary>
		public float HitSoundVolume = 0.85f;

		/// <summary>Mechanical button feedback volume, independent of note judgement sounds.</summary>
		public float ButtonSoundVolume = 0.85f;

		/// <summary>Menu language (English, Simplified Chinese, Japanese).</summary>
		public int Language;

		public bool MirrorRightCabinet;

		/// <summary>
		///     Physical board playfield radius in metres (normalized BoardLayout radius of 1). The default
		///     equals the cabinet model's button-ring radius, so the playfield lands 1:1 on the cabinet;
		///     any other value scales the cabinet by the same factor.
		/// </summary>
		public float BoardRadius = 0.32f;

		/// <summary>Horizontal distance of the board center from the head at recenter, in metres.</summary>
		public float BoardDistance = 0.80f;

		/// <summary>Vertical offset of the board center below the head at recenter, in metres (negative = below).</summary>
		public float BoardVerticalOffset = -0.45f;

		/// <summary>Panel lean-back angle in degrees; the cabinet model's panel uses 20°.</summary>
		public float BoardTiltDegrees = 20f;

		/// <summary>Duration of the smoothed recenter travel in seconds.</summary>
		public float RecenterTravelSeconds = 2f;

		/// <summary>
		///     Intensity of the directional light that lights the cabinet's materials, 0..3. 0 keeps the
		///     machine unlit (ambient only); the default 1.15 was tuned so the model reads in passthrough.
		/// </summary>
		public float CabinetLightIntensity = 1.15f;

		/// <summary>Selected skin name; empty means the original procedural presentation.</summary>
		public string SelectedSkin = string.Empty;

		/// <summary>maimai DX approach speed for ring notes (1.0..10.0, default 5.5 ≈ 0.727s approach).</summary>
		public float NoteSpeed = 5.5f;

		/// <summary>maimai DX approach speed for touch/touch-hold notes (1.0..10.0, default 5.5).</summary>
		public float TouchSpeed = 5.5f;

		/// <summary>Circular playfield screen dim opacity (0..0.95) for high note contrast in MR/VR.</summary>
		public float BackgroundDim = 0.78f;

		/// <summary>Controller gameplay mode: 0=Auto, 1=Physical, 2=RaySweep, 3=RayTrigger.</summary>
		public int ControllerPlayMode = 0;
		public int GameplayDevice;

		/// <summary>Whether XR controller haptics are enabled on note hits and UI clicks.</summary>
		public bool HapticsEnabled = true;

		/// <summary>Whether the center combo/achievement display is shown inside the spawn ring.</summary>
		public bool ShowCenterDisplay = true;
		public bool CabinetUpperAdditive;
		public bool CabinetSensorGuide;
		public CabinetCenterMode CabinetCenter;

		/// <summary>Whether right-stick turning snaps in 30° increments instead of smooth turning.</summary>
		public bool SnapTurnEnabled = false;

		/// <summary>2026 cabinet theme index: 0 = CiRCLE 26, 1 = PRiSM 26, 2 = MAGiCAL 26.</summary>
		public int CabinetTheme = 0;

		/// <summary>
		///     Finger-touch menu sensitivity (0.4..2.5). A menu control confirms after two fingertip
		///     contacts within <see cref="MenuDoubleTapSeconds"/>; higher sensitivity means a shorter
		///     confirmation window.
		/// </summary>
		public float MenuSensitivity = 1.0f;

		/// <summary>
		///     Default touch-confirmation window: two fingertip contacts on the same control within
		///     0.5 s confirm it. Higher sensitivity tightens the window to as little as 0.2 s; lower
		///     sensitivity never stretches it past 0.5 s.
		/// </summary>
		public const float DefaultDoubleTapSeconds = 0.50f;

		/// <summary>Maximum seconds between the two fingertip contacts of a menu double tap.</summary>
		public float MenuDoubleTapSeconds =>
			DefaultDoubleTapSeconds / Mathf.Clamp(MenuSensitivity, 1f, 2.5f);

		public const int WideWindowSteps = 3;

		/// <summary>Persisted assistance level: off, light, medium or high.</summary>
		public int WideWindow = 0;

		public double WideWindowScale => WideWindowScaleFor(WideWindow);

		/// <summary>True while wide-window mode is on, so the HUD can say so.</summary>
		public bool WideWindowEnabled => WideWindow > 0;

		/// <summary>Approach motion for notes: 0 official pulse (30%), 1 subtle (12%), 2 flat.</summary>
		public int NoteMotion = 0;

		/// <summary>Values 0..2 map to grow factors 30%, 12%, 0% used by the note renderer.</summary>
		public const int NoteMotionSteps = 2;

		/// <summary>
		///     How the playfield is presented: 0 panel (the board lies in the room's plane, the
		///     table-top layout) or 1 screen (the board stands upright facing the player, like the
		///     arcade cabinet's display, and the menu follows it onto a second, angled plane).
		/// </summary>
		public int DisplayMode = 0;

		public const int DisplayModeSteps = 1;

		/// <summary>
		///     Low-motion mode: mutes the screen breath, sweeps and whole-face washes, keeping the
		///     rim feedback and the notes themselves. For players who find the screen furniture
		///     fatiguing, and as the shipped escape hatch for flash sensitivity.
		/// </summary>
		public bool ReducedEffects = false;

		/// <summary>Step 0..<see cref="WideWindowSteps"/> to a multiplier: 1, 1.15, 1.30 or 1.45 times.</summary>
		public static double WideWindowScaleFor(int step) =>
			(100 + 15 * Mathf.Clamp(step, 0, WideWindowSteps)) / 100.0;

		/// <summary>Absolute path of the selected 360° background image; empty keeps passthrough.</summary>
		public string BackgroundImage = string.Empty;

		/// <summary>Id of the selected built-in rendered theme; empty means none.</summary>
		public string BuiltInTheme = string.Empty;

		/// <summary>Package of the scene theme whose panorama the app renders itself; empty means none.</summary>
		public string SceneThemePackage = string.Empty;

		/// <summary>
		///     Whether the camera room (video passthrough) is the requested display background. A PICO
		///     scene theme needs it off so the compositor shows that scene behind the cabinet.
		/// </summary>
		public bool PassthroughEnabled = true;

		/// <summary>Graphics preset index: 0=Low, 1=Medium, 2=High, 3=Ultra, 4=Custom.</summary>
		public int GraphicsQuality = (int)GraphicsQualityPreset.High;

		/// <summary>URP XR eye buffer render scale (0.75..1.25).</summary>
		public float RenderScale = 1.00f;

		/// <summary>URP MSAA sample count (1=Off, 2=2x, 4=4x).</summary>
		public int MsaaLevel = 4;

		/// <summary>PICO fixed foveated rendering level (0=Off, 1=Low, 2=Med, 3=High, 4=TopHigh).</summary>
		public int FoveationLevel = 2;

		/// <summary>Menu display style: 0=Spatial (floating content panel and control console), 1=maimai (cabinet display only).</summary>
		public int MenuStyle = 0;

		/// <summary>Cover art opacity on the disc playfield (0..1, default 0.9).</summary>
		public float CoverArtOpacity = 0.9f;

		/// <summary>
		///     Arcade menu color palette: 0 = standard deep blue, 1 = official DX
		///     (paper white, maimai pink, teal accent). Applied by
		///     <see cref="AstroDX.Runtime.Presentation.ArcadeMenuStyle.ApplyPalette"/>
		///     before the menu is built, so an in-game change takes effect on the next launch.
		/// </summary>
		public int MenuPalette = 1;

		public void ApplyGraphicsPreset(int preset)
		{
			int clamped = Mathf.Clamp(preset, (int)GraphicsQualityPreset.Low, (int)GraphicsQualityPreset.Ultra);
			GraphicsQuality = clamped;
			switch ((GraphicsQualityPreset)clamped)
			{
				case GraphicsQualityPreset.Low:
					RenderScale = 0.85f;
					MsaaLevel = 2;
					FoveationLevel = 3;
					break;
				case GraphicsQualityPreset.Medium:
					RenderScale = 1.00f;
					MsaaLevel = 2;
					FoveationLevel = 2;
					break;
				case GraphicsQualityPreset.Ultra:
					RenderScale = 1.15f;
					MsaaLevel = 4;
					FoveationLevel = 1;
					break;
				default:
					RenderScale = 1.00f;
					MsaaLevel = 4;
					FoveationLevel = 2;
					break;
			}
		}

		public void SyncGraphicsPresetFromValues()
		{
			RenderScale = Mathf.Clamp(RenderScale, 0.75f, 1.25f);
			MsaaLevel = NormalizeMsaa(MsaaLevel);
			FoveationLevel = Mathf.Clamp(FoveationLevel, 0, 4);

			if (Mathf.Abs(RenderScale - 0.85f) < 0.005f && MsaaLevel == 2 && FoveationLevel == 3)
				GraphicsQuality = (int)GraphicsQualityPreset.Low;
			else if (Mathf.Abs(RenderScale - 1.00f) < 0.005f && MsaaLevel == 2 && FoveationLevel == 2)
				GraphicsQuality = (int)GraphicsQualityPreset.Medium;
			else if (Mathf.Abs(RenderScale - 1.00f) < 0.005f && MsaaLevel == 4 && FoveationLevel == 2)
				GraphicsQuality = (int)GraphicsQualityPreset.High;
			else if (Mathf.Abs(RenderScale - 1.15f) < 0.005f && MsaaLevel == 4 && FoveationLevel == 1)
				GraphicsQuality = (int)GraphicsQualityPreset.Ultra;
			else
				GraphicsQuality = (int)GraphicsQualityPreset.Custom;
		}

		public static int NormalizeMsaa(int msaa) => msaa <= 1 ? 1 : (msaa <= 2 ? 2 : 4);

		public static int StepMsaa(int current, int delta)
		{
			int normalized = NormalizeMsaa(current);
			int idx = System.Array.IndexOf(MsaaOptions, normalized);
			if (idx < 0) idx = 2;
			int next = (idx + delta % MsaaOptions.Length + MsaaOptions.Length) % MsaaOptions.Length;
			return MsaaOptions[next];
		}

		public void Load()
		{
			TimingOffsetSeconds   = PlayerPrefs.GetFloat(KeyTimingOffset, 0f) / 1000.0;
			MusicVolume           = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMusicVolume, 1f));
			HitSoundsEnabled      = PlayerPrefs.GetInt(KeyHitSoundEnabled, 1) != 0;
			HitSoundVolume        = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyHitSoundVolume, 0.85f));
			ButtonSoundVolume     = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyButtonSoundVolume,
				HitSoundsEnabled ? HitSoundVolume : 0f));
			int systemLanguage = Application.systemLanguage switch
			{
				SystemLanguage.Chinese or SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional => 1,
				SystemLanguage.Japanese => 2,
				_ => 0
			};
			Language              = Mathf.Clamp(PlayerPrefs.GetInt(KeyLanguage, systemLanguage), 0, 2);
			MirrorRightCabinet    = PlayerPrefs.GetInt(KeyMirrorRightCabinet, 0) != 0;
			BoardRadius           = Mathf.Clamp(PlayerPrefs.GetFloat(KeyBoardRadius, 0.32f), 0.20f, 1.20f);
			BoardDistance         = Mathf.Clamp(PlayerPrefs.GetFloat(KeyBoardDist, 0.80f), 0.30f, 2.00f);
			BoardVerticalOffset   = Mathf.Clamp(PlayerPrefs.GetFloat(KeyBoardVert, -0.45f), -1.00f, 0.50f);
			BoardTiltDegrees      = Mathf.Clamp(PlayerPrefs.GetFloat(KeyBoardTilt, 20f), 0f, 45f);
			RecenterTravelSeconds = Mathf.Clamp(PlayerPrefs.GetFloat(KeyTravelTime, 2f), 0.25f, 5f);
			CabinetLightIntensity = Mathf.Clamp(PlayerPrefs.GetFloat(KeyLightIntensity, 1.15f), 0f, 3f);
			SelectedSkin          = PlayerPrefs.GetString(KeySkin, string.Empty);
			NoteSpeed             = Mathf.Clamp(PlayerPrefs.GetFloat(KeyNoteSpeed, 5.5f), 1.0f, 10.0f);
			TouchSpeed            = Mathf.Clamp(PlayerPrefs.GetFloat(KeyTouchSpeed, 5.5f), 1.0f, 10.0f);
			BackgroundDim         = Mathf.Clamp(PlayerPrefs.GetFloat(KeyBackgroundDim, 0.78f), 0.0f, 0.95f);
			GameplayDevice = Mathf.Clamp(PlayerPrefs.GetInt(KeyGameplayDevice, 0), 0, 2);
			ControllerPlayMode    = Mathf.Clamp(PlayerPrefs.GetInt(KeyControllerMode, 0), 0, 3);
			HapticsEnabled        = PlayerPrefs.GetInt(KeyHaptics, 1) != 0;
			ShowCenterDisplay     = PlayerPrefs.GetInt(KeyCenterDisplay, 1) != 0;
			CabinetSensorGuide = PlayerPrefs.GetInt(KeyCabinetSensorGuide, 0) != 0;
			CabinetUpperAdditive = PlayerPrefs.GetInt(KeyCabinetUpperAdditive, 0) != 0;
			CabinetCenter = (CabinetCenterMode)Mathf.Clamp(PlayerPrefs.GetInt(KeyCabinetCenterMode, 0),
				0, (int)CabinetCenterMode.Off);
			SnapTurnEnabled       = PlayerPrefs.GetInt(KeySnapTurn, 0) != 0;
			CabinetTheme          = Mathf.Clamp(PlayerPrefs.GetInt(KeyCabinetTheme, 0), 0, 2);
			MenuSensitivity       = Mathf.Clamp(PlayerPrefs.GetFloat(KeyMenuSensitivity, 1f), 0.4f, 2.5f);
			NoteMotion            = Mathf.Clamp(PlayerPrefs.GetInt(KeyNoteMotion, 0), 0, NoteMotionSteps);
			DisplayMode           = Mathf.Clamp(PlayerPrefs.GetInt(KeyDisplayMode, 0), 0, DisplayModeSteps);
			ReducedEffects        = PlayerPrefs.GetInt(KeyReducedEffects, 0) != 0;
			WideWindow            = Mathf.Clamp(PlayerPrefs.GetInt(KeyWideWindow, 0), 0, WideWindowSteps);
			BackgroundImage       = PlayerPrefs.GetString(KeyBackgroundImage, string.Empty);
			BuiltInTheme          = PlayerPrefs.GetString(KeyBuiltInTheme, string.Empty);
			SceneThemePackage     = PlayerPrefs.GetString(KeySceneThemePackage, string.Empty);
			PassthroughEnabled    = PlayerPrefs.GetInt(KeyPassthrough, 1) != 0;
			GraphicsQuality       = Mathf.Clamp(PlayerPrefs.GetInt(KeyGraphicsQuality, (int)GraphicsQualityPreset.High), 0, (int)GraphicsQualityPreset.Custom);
			RenderScale           = Mathf.Clamp(PlayerPrefs.GetFloat(KeyRenderScale, 1.00f), 0.75f, 1.25f);
			MsaaLevel             = NormalizeMsaa(PlayerPrefs.GetInt(KeyMsaaLevel, 4));
			FoveationLevel        = Mathf.Clamp(PlayerPrefs.GetInt(KeyFoveationLevel, 2), 0, 4);
			MenuStyle             = Mathf.Clamp(PlayerPrefs.GetInt(KeyMenuStyle, 0), 0, 1);
			CoverArtOpacity       = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyCoverOpacity, 0.9f));
			MenuPalette           = Mathf.Clamp(PlayerPrefs.GetInt(KeyMenuPalette, 1), 0, 1);
			SyncGraphicsPresetFromValues();
		}

		public void Save()
		{
			PlayerPrefs.SetFloat(KeyTimingOffset, (float)(TimingOffsetSeconds * 1000.0));
			PlayerPrefs.SetFloat(KeyMusicVolume, MusicVolume);
			PlayerPrefs.SetInt(KeyHitSoundEnabled, HitSoundsEnabled ? 1 : 0);
			PlayerPrefs.SetFloat(KeyHitSoundVolume, HitSoundVolume);
			PlayerPrefs.SetFloat(KeyButtonSoundVolume, ButtonSoundVolume);
			PlayerPrefs.SetInt(KeyLanguage, Language);
			PlayerPrefs.SetInt(KeyMirrorRightCabinet, MirrorRightCabinet ? 1 : 0);
			PlayerPrefs.SetFloat(KeyBoardRadius, BoardRadius);
			PlayerPrefs.SetFloat(KeyBoardDist, BoardDistance);
			PlayerPrefs.SetFloat(KeyBoardVert, BoardVerticalOffset);
			PlayerPrefs.SetFloat(KeyBoardTilt, BoardTiltDegrees);
			PlayerPrefs.SetFloat(KeyTravelTime, RecenterTravelSeconds);
			PlayerPrefs.SetFloat(KeyLightIntensity, CabinetLightIntensity);
			PlayerPrefs.SetString(KeySkin, SelectedSkin ?? string.Empty);
			PlayerPrefs.SetFloat(KeyNoteSpeed, NoteSpeed);
			PlayerPrefs.SetFloat(KeyTouchSpeed, TouchSpeed);
			PlayerPrefs.SetFloat(KeyBackgroundDim, BackgroundDim);
			PlayerPrefs.SetInt(KeyGameplayDevice, GameplayDevice);
			PlayerPrefs.SetInt(KeyControllerMode, ControllerPlayMode);
			PlayerPrefs.SetInt(KeyHaptics, HapticsEnabled ? 1 : 0);
			PlayerPrefs.SetInt(KeyCenterDisplay, ShowCenterDisplay ? 1 : 0);
			PlayerPrefs.SetInt(KeyCabinetSensorGuide, CabinetSensorGuide ? 1 : 0);
			PlayerPrefs.SetInt(KeyCabinetUpperAdditive, CabinetUpperAdditive ? 1 : 0);
			PlayerPrefs.SetInt(KeyCabinetCenterMode, (int)CabinetCenter);
			PlayerPrefs.SetInt(KeySnapTurn, SnapTurnEnabled ? 1 : 0);
			PlayerPrefs.SetInt(KeyCabinetTheme, CabinetTheme);
			PlayerPrefs.SetFloat(KeyMenuSensitivity, MenuSensitivity);
			PlayerPrefs.SetInt(KeyNoteMotion, NoteMotion);
			PlayerPrefs.SetInt(KeyDisplayMode, DisplayMode);
			PlayerPrefs.SetInt(KeyReducedEffects, ReducedEffects ? 1 : 0);
			PlayerPrefs.SetInt(KeyWideWindow, WideWindow);
			PlayerPrefs.SetString(KeyBackgroundImage, BackgroundImage ?? string.Empty);
			PlayerPrefs.SetString(KeyBuiltInTheme, BuiltInTheme ?? string.Empty);
			PlayerPrefs.SetString(KeySceneThemePackage, SceneThemePackage ?? string.Empty);
			PlayerPrefs.SetInt(KeyPassthrough, PassthroughEnabled ? 1 : 0);
			PlayerPrefs.SetInt(KeyGraphicsQuality, GraphicsQuality);
			PlayerPrefs.SetFloat(KeyRenderScale, RenderScale);
			PlayerPrefs.SetInt(KeyMsaaLevel, MsaaLevel);
			PlayerPrefs.SetInt(KeyFoveationLevel, FoveationLevel);
			PlayerPrefs.SetInt(KeyMenuStyle, MenuStyle);
			PlayerPrefs.SetFloat(KeyCoverOpacity, CoverArtOpacity);
			PlayerPrefs.SetInt(KeyMenuPalette, MenuPalette);
			PlayerPrefs.Save();
		}
	}
}
