using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.XR;

namespace AstroDX.Runtime
{
	/// <summary>
	///     Application root: owns content discovery, menus, audio clock, gameplay session and the board
	///     presentation. The scene builder calls <see cref="ConfigureScene"/> with the camera, tracking
	///     root, board and input hub; everything else (UI, renderer, audio, engine wiring) is created here.
	///     Release builds require external user content. Editor/Development builds may
	///     seed the reviewed CC0 debug songs without consuming the user's Inbox.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class AstroDXApp : MonoBehaviour
	{
		const string ContentFolderName = "AstroDX";

		enum ContentOperation { Scan, ImportInbox, ImportOnline }
#if UNITY_ANDROID || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
		float _nextOnlineInboxCheck;
		bool _onlineInboxProbePending;
#endif
#if UNITY_ANDROID
		readonly Queue<Guid> _pendingOnlineSongs = new();
		Guid? _downloadingOnlineSong;
		readonly Queue<OnlineCatalog.Entry> _pendingCommunity = new();
		string _downloadingCommunity;
#endif
		const float ContactRadiusMetres = 0.020f;

		/// <summary>Input wiring handed to <see cref="inputHub"/>; the wide-window radius is re-applied here.</summary>
		InputContext _inputContext;

		[Header("Scene references (assigned by the scene builder; serialized so the saved scene survives)")]
		[SerializeField] Camera    sceneCamera;
		[SerializeField] Transform trackingRoot;
		[SerializeField] Transform board;
		[SerializeField] InputHub  inputHub;

		readonly ConcurrentQueue<Action> _mainThreadQueue = new();
		readonly AstroDXSettings         _settings        = new();
		readonly AppPhaseMachine         _phase           = new();

		ContentStorage _content;
		readonly ScoreRecords _records = new ScoreRecords();
		ContentIndex   _index;
		string         _contentRoot = string.Empty;
		string         _scanStatus  = "Scanning…";
		bool           _contentBusy;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		string         _debugSeedWarning;
#endif

		SkinService        _skin;
		CoverArtLoader     _coverLoader;
		HitSoundPlayer     _hitSounds;
		CabinetMusic _cabinetMusic;
		BoardVisual        _boardVisual;
		NoteFieldRenderer  _field;
		MenuUi             _menu;
		HudUi              _hud;
		MenuTouchRouter    _menuTouch;
		XrJoystickLocomotion _locomotion;
		CabinetGrabController _cabinetGrab;
	bool _gripWasDown;
	float _gripDownTime;
	bool _gripEngagedGrab;
	bool _wasGrabbingCabinet;
	const float GripTapSeconds = 0.35f;
		XrControllerTouchSource _controllerSource;
		CabinetVisual      _cabinet;
		EventSystem        _eventSystem;
		SongClock          _clock;
		PlaySession        _session;
		BoardCalibration   _calibration;
		RecenterPolicy     _recenter;
		HeadPoseTracker    _headTracker;

		RhythmChart      _chart;
		SongRecord       _song;
		DifficultyRecord _difficulty;
		AudioClip        _clip;
		bool _practiceRun;
		bool _tutorialRun;
		double _resumeAt;
		bool _assistedRun;
		SongRecord       _clipSong; // owner of the cached decoded clip (retry reuse)

		bool _built;
		bool _recenterApplied;
		bool _xrMenuWasPressed;
		bool _judgedThisFrame;
		int  _sessionToken; // bumped whenever a load/session is abandoned (Back / stop)
		string _lastLoggedInputStatus;

		Vector3    _lastBoardPos;
		Quaternion _lastBoardRot;
		Vector3    _lastBoardScale;
		float      _lastBoardRadius = -1f;
		bool       _boardLayoutDirty = true;

		// Room snapping: resolved by name because AstroDX.Pico is not referenced from this assembly.
		// Requested on a button edge, then polled once per frame until the sample reports back.
		bool  _surfaceSnapRequested;
		
		static readonly System.Reflection.MethodInfo SurfaceSnapRequest =
			Type.GetType("AstroDX.Pico.PicoSurfaceSnap, AstroDX.Pico")?.GetMethod("RequestSnap",
				System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

		static readonly System.Reflection.MethodInfo SurfaceSnapTake =
			Type.GetType("AstroDX.Pico.PicoSurfaceSnap, AstroDX.Pico")?.GetMethod("TryTakeResult",
				System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

		static readonly System.Reflection.MethodInfo SurfaceSnapIdle =
			Type.GetType("AstroDX.Pico.PicoSurfaceSnap, AstroDX.Pico")?.GetMethod("get_RequestIdle",
				System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

		/// <summary>True when this build can ask the room detector where to put the board.</summary>
		bool SurfaceSnapAvailable => SurfaceSnapRequest != null && SurfaceSnapTake != null;

		public AppPhase Phase => _phase.Current;

		CoinPickup _coinPickup;
		Action _onPickedCoin;

		void Start() => Build();

		// ------------------------------------------------------------------ configuration

		/// <summary>
		///     Called by the scene builder with the scene's camera, tracking root, board and input hub.
		///     Stores scene references; runtime startup is also performed after a saved scene loads.
		/// </summary>
		public void ConfigureScene(Camera camera, Transform trackingRoot, Transform board, InputHub input)
		{
			sceneCamera       = camera;
			this.trackingRoot = trackingRoot;
			this.board        = board;
			inputHub          = input;

			if (Application.isPlaying) Build();
		}

		void Build()
		{
			if (_built)
				return;

			_built = true;

			if (sceneCamera == null || board == null)
			{
				Debug.LogError("[AstroDX] ConfigureScene requires a camera and a board transform.");
				enabled = false;
				return;
			}

			_settings.Load();
			// The menu palette must be set before the menus are built: every UI color reads the
			// static palette at construction time, so a change lands on the next launch.
			ArcadeMenuStyle.ApplyPalette(_settings.MenuPalette);
			QualitySettings.vSyncCount = 0;
#if UNITY_STANDALONE_LINUX
			Application.runInBackground = true;
#endif

			_contentRoot = Path.Combine(Application.persistentDataPath, ContentFolderName);
			_content     = new ContentStorage(_contentRoot);

			// Personal bests live beside the content so they survive reimports of the songs folder.
			_records.Load(_contentRoot);

			// Transparent clear enables hardware passthrough (MR) on PICO when VST is active.
			sceneCamera.clearFlags = CameraClearFlags.SolidColor;
			sceneCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);

			_headTracker = sceneCamera.GetComponentInParent<HeadPoseTracker>();

			SetupEventSystem();

			_skin        = new SkinService();
			_coverLoader = new CoverArtLoader();

			// Board presentation.
			var materials = new VisualMaterialCache();
			_boardVisual = new BoardVisual(board, materials);
			_boardVisual.SetReducedEffects(_settings.ReducedEffects);
			_boardVisual.SetBackgroundDim(_settings.BackgroundDim);
			_boardVisual.SetCenterDisplayVisible(_settings.ShowCenterDisplay);
			_field       = new NoteFieldRenderer(board, _skin, UiTheme.Font, materials);
			_field.SetSpeed(_settings.NoteSpeed, _settings.TouchSpeed);
			_field.SetMotionStyle(_settings.NoteMotion);

			// UI.
			var uiParent = new GameObject("AstroDXUiRoot").transform;
			_menu = new MenuUi(uiParent, sceneCamera);
			_coinPickup = new CoinPickup(uiParent, sceneCamera);
			_onPickedCoin = _menu.InsertPickedCoin;
			_menu.SetRecords(_records);
			_menu.SetCoverLoader(_coverLoader);
			_hud  = new HudUi(uiParent, sceneCamera);
			_hud.PauseRequested = PauseGame;
			_menu.SetLanguage(_settings.Language);
			_hud.SetLanguage(_settings.Language);
			HookMenuCallbacks();
			_menu.SetCabinetUpperAdditive(_settings.CabinetUpperAdditive);
			_menu.SetCabinetCenterMode(_settings.CabinetCenter);
			_menu.SetCabinetSensorGuide(_settings.CabinetSensorGuide);
			_menu.CabinetSensorGuideToggle = () =>
			{
				_settings.CabinetSensorGuide = !_settings.CabinetSensorGuide;
				_settings.Save();
				_menu.SetCabinetSensorGuide(_settings.CabinetSensorGuide);
			};
			_menu.CabinetCenterModeCycle = () =>
			{
				_settings.CabinetCenter = (CabinetCenterMode)(((int)_settings.CabinetCenter + 1) % ((int)CabinetCenterMode.Off + 1));
				_settings.Save();
				_menu.SetCabinetCenterMode(_settings.CabinetCenter);
			};
			_menu.CabinetUpperModeToggle = () =>
			{
				_settings.CabinetUpperAdditive = !_settings.CabinetUpperAdditive;
				_settings.Save();
				_menu.SetCabinetUpperAdditive(_settings.CabinetUpperAdditive);
			};

			_menuTouch = new MenuTouchRouter(_eventSystem, sceneCamera,
				new[] { _menu.Canvas, _menu.ConsoleCanvas, _menu.ArcadeDiscCanvas, _hud.PauseCanvas }, uiParent);
			_menuTouch.SetPlayBoard(board);
			_menuTouch.RayFeedback = (rayId, isClick) => XrHaptics.PulseUi(rayId, isClick, _settings.HapticsEnabled);
			// The visible controller beam is redrawn with the newest pose right before rendering,
			// so it tracks the rendered controller model instead of trailing a frame behind.
			_menuTouch.LatePose = ReadControllerAimRay;
			_menuTouch.TouchClickFeedback = (pointId, isInstant) =>
			{
				_hitSounds?.PlayButtonTick(_settings.ButtonSoundVolume);
				if (!_settings.HapticsEnabled)
					return;
				// Menu ids: 0..11 left hand, 12..23 right hand, 24 left controller, 25 right controller.
				bool right = (pointId >= 12 && pointId <= 23) || pointId == 25;
				XrHaptics.Pulse(right ? XRNode.RightHand : XRNode.LeftHand,
					isInstant ? 0.20f : 0.30f, isInstant ? 0.010f : 0.018f);
			};
			ApplyMenuSensitivity();
			_locomotion = new XrJoystickLocomotion { SnapTurnEnabled = _settings.SnapTurnEnabled };
			_cabinetGrab = new CabinetGrabController();

			// Cabinet model: the game's playfield is the cabinet's P1 panel, so the model is posed from
			// the board every frame (see PlaceAgainstBoard). A missing model only logs.
			_background = new BackgroundDome(transform, materials.Shader);

			_cabinet = CabinetVisual.Create(transform);
			if (!_cabinet.Valid)
				Debug.LogWarning("[AstroDX] " + _cabinet.MissingReason + " — running without the cabinet.");
			else
			{
				_cabinet.ApplyLightIntensity(_settings.CabinetLightIntensity);
				_cabinet.ApplyTheme((CabinetTheme2026)_settings.CabinetTheme);
			}
			_cabinet.SetRightMirror(_settings.MirrorRightCabinet, board);
			_cabinet.SetCredits(_menu.Credits, _menu.CreditCost);

			// Audio.
			var audioGo = new GameObject("AstroDXAudio");
			audioGo.transform.SetParent(transform, false);
			var source = audioGo.AddComponent<AudioSource>();
			source.playOnAwake  = false;
			source.loop         = false;
			source.spatialBlend = 0f;
			source.volume       = _settings.MusicVolume;

			_clock = new SongClock();
			_clock.BindSource(source);

			var sfxGo = new GameObject("AstroDXHitSounds");
			sfxGo.transform.SetParent(audioGo.transform, false);
			var sfxSource = sfxGo.AddComponent<AudioSource>();
			sfxSource.playOnAwake  = false;
			sfxSource.loop         = false;
			sfxSource.spatialBlend = 0f;
			_hitSounds = new HitSoundPlayer(sfxSource);
			var cabinetMusicGo = new GameObject("AstroDXCabinetMusic");
			cabinetMusicGo.transform.SetParent(audioGo.transform, false);
			_cabinetMusic = new CabinetMusic(cabinetMusicGo.AddComponent<AudioSource>());

			_session     = new PlaySession();
			_session.Judged += OnJudged;
			_session.NoteEngaged += OnNoteEngaged;
			_session.SlideCheckpointAdvanced += OnSlideCheckpointAdvanced;

			_calibration = new BoardCalibration();
			_calibration.Configure(board, trackingRoot, sceneCamera, _settings);

			_recenter = new RecenterPolicy();

			ConfigureInput();
			if (_controllerSource != null)
				_controllerSource.PlayMode = (ControllerPlayMode)_settings.ControllerPlayMode;
			ApplyGraphicsQuality();

			PlaceAgainstBoard();
			_hud.SetVisible(false);

			// Honour a saved Screen mode; Panel is the authored pose and needs nothing.


			if (_settings.DisplayMode == 1)
				ApplyDisplayMode(animate: false, silent: true);

			if (!string.IsNullOrEmpty(_settings.BuiltInTheme))
			{
				_background.ShowBuiltIn(BuiltInThemes.Find(_settings.BuiltInTheme));
			}
			else if (!string.IsNullOrEmpty(_settings.SceneThemePackage))
			{
				// The theme may have been uninstalled since; only a successful render keeps it.
				string apk = PicoThemeService.ApkPath(_settings.SceneThemePackage);
				ScenePanorama panorama = string.IsNullOrEmpty(apk)
					? null
					: SceneAssetExtractor.ExtractBest(apk, _settings.SceneThemePackage);
				if (panorama == null || (_background != null && !_background.ShowPanorama(panorama.Png)))
					_settings.SceneThemePackage = string.Empty;
			}

			if (!_background.Visible && !string.IsNullOrEmpty(_settings.BackgroundImage))
				_background.Show(_settings.BackgroundImage);

			_phase.Set(AppPhase.Library);
			_menu.ShowPanel(UiPanel.Library);
			RefreshLibraryText(); // renders the actionable empty state incl. the real content root
			_contentBusy = true;
			SetContentStatus(Text(UiText.Scanning, _contentRoot));
#if UNITY_ANDROID && !UNITY_EDITOR
			Application.deepLinkActivated += OnAndroidOnlineLink;
			OnAndroidOnlineLink(Application.absoluteURL);
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
			StartCoroutine(SeedDebugThenScan());
#else
			StartBackground(() => BackgroundScan(ContentOperation.Scan));
#endif
		}

		// ------------------------------------------------------------------ late pose

		void OnEnable()
		{
			Application.onBeforeRender += OnBeforeRender;
		}

		void OnDisable()
		{
			_menuTouch?.CancelAll();
			Application.onBeforeRender -= OnBeforeRender;
		}

		/// <summary>
		///     Refreshes the controller beams right before the frame renders. XR providers re-pose
		///     controller models in <c>Application.onBeforeRender</c>; without this hook the beams kept
		///     the Update-time pose and visibly trailed the model by a frame.
		/// </summary>
		void OnBeforeRender()
		{
			if (_built)
				_menuTouch?.LatePoseRefresh();
		}

		/// <summary>Latest controller aim ray per side, for the pre-render beam refresh.</summary>
		(Vector3 origin, Vector3 direction, bool tracked) ReadControllerAimRay(int rayId)
		{
			XRNode node = rayId == 1 ? XRNode.RightHand : XRNode.LeftHand;
			UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);
			if (!device.isValid)
				return (default, Vector3.forward, false);

			if (!device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) || !tracked ||
			    !device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out Vector3 local) ||
			    !device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion localRotation))
				return (default, Vector3.forward, false);

			Transform root = trackingRoot != null ? trackingRoot : sceneCamera.transform.parent;
			if (root == null)
				return (default, Vector3.forward, false);

			Vector3 forward = (root.rotation * localRotation) * Vector3.forward;
			return (root.TransformPoint(local), forward, true);
		}

		// ------------------------------------------------------------------ background themes
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		System.Collections.IEnumerator SeedDebugThenScan()
		{
			// The delivery enumerator is driven manually because a `yield return` may not
			// sit inside a try/catch: seeding is optional, so ANY failure (inside the
			// enumerator or while creating it) must surface as a warning and still fall
			// through to the normal content scan instead of stranding the library screen.
			System.Collections.IEnumerator seed = null;
			string setupError = null;
			try
			{
				seed = DebugContentDelivery.Install(ResolveDebugBundleSource(), _contentRoot,
					message => { _debugSeedWarning = message; Debug.LogWarning("[AstroDX] " + message); });
			}
			catch (Exception error)
			{
				setupError = error.Message;
			}

			if (setupError != null)
			{
				_debugSeedWarning = "Debug bundle seed failed: " + setupError;
				Debug.LogWarning("[AstroDX] " + _debugSeedWarning);
			}
			else
			{
				try
				{
					while (true)
					{
						object current = null;
						try
						{
							if (!seed.MoveNext())
								break;
							current = seed.Current;
						}
						catch (Exception error)
						{
							_debugSeedWarning = "Debug bundle seed failed: " + error.Message;
							Debug.LogWarning("[AstroDX] " + _debugSeedWarning);
							break;
						}

						yield return current;
					}
				}
				finally
				{
					(seed as IDisposable)?.Dispose();
				}
			}

			StartBackground(() => BackgroundScan(ContentOperation.Scan));
		}

		/// <summary>
		///     Source of the reviewed CC0 bundle for development builds: the staged
		///     <c>StreamingAssets/Debug/</c> copy packed by "Build Android Development APK".
		///     In the Editor, Play mode falls back to <c>&lt;repository&gt;/DebugContent/</c>
		///     so no staging step is needed; the file itself is optional everywhere.
		/// </summary>
		public static string ResolveDebugBundleSource()
		{
			string source = Path.Combine(Application.streamingAssetsPath,
				DebugBundle.StagedFolderName, DebugBundle.PackageName);
#if UNITY_EDITOR
			string repositorySource = Path.GetFullPath(Path.Combine(Application.dataPath,
				"..", "..", "DebugContent", DebugBundle.PackageName));
			if (File.Exists(repositorySource)) source = repositorySource;
#endif
			return source;
		}
#endif

		void ConfigureInput()
		{
			if (inputHub == null)
				return;

			// Upgrade existing saved scenes without requiring prefab or scene regeneration.
			_controllerSource = inputHub.GetComponent<XrControllerTouchSource>();
			if (_controllerSource == null)
				_controllerSource = inputHub.gameObject.AddComponent<XrControllerTouchSource>();

			// Visual hand/controller models live in AstroDX.Pico (which AstroDX.Runtime cannot
			// reference directly). Use string-based lookup so old scenes auto-upgrade at runtime.
			if (inputHub.GetComponent("PicoXrVisuals") == null)
			{
				var visualsType = System.Type.GetType("AstroDX.Pico.PicoXrVisuals, AstroDX.Pico");
				if (visualsType != null)
					inputHub.gameObject.AddComponent(visualsType);
			}

			var root = sceneCamera.transform.parent != null ? sceneCamera.transform.parent : trackingRoot;

			_inputContext = new InputContext
			{
				Board        = board,
				TrackingRoot = root,
				Camera       = sceneCamera,
				PressDepth   = 0.018f,
				ReleaseDepth = 0.045f,
				ContactRadius = ContactRadiusMetres,
				ContactRadiusScale = 1f
			};

			inputHub.Configure(_inputContext);
		}

		void SetupEventSystem()
		{
			_eventSystem = EventSystem.current;
			if (_eventSystem == null)
			{
				var go = new GameObject("AstroDXEventSystem");
				_eventSystem = go.AddComponent<EventSystem>();
			}

			if (_eventSystem.GetComponent<InputSystemUIInputModule>() == null)
				_eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();

			var legacy = _eventSystem.GetComponent<StandaloneInputModule>();
			if (legacy != null)
				legacy.enabled = false;
		}

		void HookMenuCallbacks()
		{
			_menu.SongSelected        = OnSongSelected;
			_menu.DifficultySelected  = OnDifficultySelected;
			_menu.StartChartRequested = OnStartChartRequested;
			_menu.SkinSelected        = OnSkinSelected;
			_menu.LibraryRequested    = OnLibraryRequested;
			_menu.ImportRequested     = OnImportRequested;
			_menu.RefreshRequested    = OnRefreshRequested;
#if UNITY_ANDROID
			_menu.OnlineImportRequested = OpenOnlineCatalog;
			_menu.OnlineSongRequested = RequestCatalogSong;
			_menu.CommunitySongRequested = RequestCommunitySong;
#elif UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
			_menu.OnlineImportRequested = () => Application.OpenURL("https://stevessr.github.io/astrodx/online-import/");
#endif
			_menu.CreditsChanged      = (credits, cost) => _cabinet?.SetCredits(credits, cost);
			_menu.CoinInserted        = (credits, cost) =>
			{
				_cabinet?.TriggerCoinInsert(credits, cost);
				_hitSounds?.PlayCoinInsert(_settings.ButtonSoundVolume, _settings.MenuStyle == 1);
			};
			_menu.SettingsRequested   = OnSettingsRequested;
			_menu.ThemesRequested     = OnThemesRequested;
			_menu.ThemeSelected       = OnThemeSelected;
			_menu.SkinsRequested      = OnSkinsRequested;
			_menu.BackRequested       = OnBackRequested;
			_menu.ResumeRequested    = OnResumeRequested;
			_menu.RetryRequested     = OnRetryRequested;
			_menu.RecenterRequested  = OnRecenterRequested;
			_menu.TimingOffsetDelta  = delta => { _settings.TimingOffsetSeconds += delta; SettingsChanged(); };
			_menu.NoteSpeedDelta     = delta => { _settings.NoteSpeed = Mathf.Clamp(_settings.NoteSpeed + delta, 1.0f, 10.0f); SettingsChanged(); };
			_menu.TouchSpeedDelta    = delta => { _settings.TouchSpeed = Mathf.Clamp(_settings.TouchSpeed + delta, 1.0f, 10.0f); SettingsChanged(); };
			_menu.MusicVolumeDelta   = delta => { _settings.MusicVolume = Mathf.Clamp01(_settings.MusicVolume + delta); SettingsChanged(); };
			_menu.HitSoundVolumeDelta = delta =>
			{
				_settings.HitSoundVolume   = Mathf.Clamp01(_settings.HitSoundVolume + delta);
				_settings.HitSoundsEnabled = _settings.HitSoundVolume > 0.001f;
				SettingsChanged();
			};
			_menu.LanguageCycle = delta =>
			{
				int languageCount = UiLocalization.LanguageCount;
				_settings.Language = (_settings.Language + delta + languageCount) % languageCount;
				_menu.SetLanguage(_settings.Language);
				_hud.SetLanguage(_settings.Language);
				if (!_contentBusy && _index != null)
				{
					_scanStatus = DescribeIndex(_index);
					RefreshLibraryText();
					RefreshSkinPanel();
				}
				SettingsChanged();
			};
			_menu.ButtonSoundVolumeDelta = delta =>
			{
				_settings.ButtonSoundVolume = Mathf.Clamp01(_settings.ButtonSoundVolume + delta);
				_hitSounds?.PlayButtonTick(_settings.ButtonSoundVolume);
				SettingsChanged();
			};
			_menu.BackgroundDimDelta = delta => { _settings.BackgroundDim = Mathf.Clamp(_settings.BackgroundDim + delta, 0f, 0.95f); SettingsChanged(); };
			_menu.BoardRadiusDelta = delta => SetBoardRadius(_settings.BoardRadius + delta);
			_menu.BoardRadiusChanged = SetBoardRadius;
			_menu.BoardDistanceDelta = delta => { _settings.BoardDistance = Mathf.Clamp(_settings.BoardDistance + delta, 0.30f, 2.00f); SettingsChanged(); };
			_menu.BoardVerticalDelta = delta => { _settings.BoardVerticalOffset = Mathf.Clamp(_settings.BoardVerticalOffset + delta, -1.00f, 0.50f); SettingsChanged(); };
			_menu.CabinetLightDelta  = delta =>
			{
				_settings.CabinetLightIntensity = Mathf.Clamp(_settings.CabinetLightIntensity + delta, 0f, 3f);
				_cabinet?.ApplyLightIntensity(_settings.CabinetLightIntensity);
				SettingsChanged();
			};
			_menu.ControllerModeCycle = delta => { _settings.ControllerPlayMode = (_settings.ControllerPlayMode + delta + 4) % 4; SettingsChanged(); };
			_menu.HapticsToggle       = () => { _settings.HapticsEnabled = !_settings.HapticsEnabled; SettingsChanged(); };
			_menu.MenuStyleCycle = delta =>
			{
				int next = (_settings.MenuStyle + delta + 2) % 2;
				if (next == _settings.MenuStyle) return;
				_settings.MenuStyle = next;
				_boardLayoutDirty = true;
				SettingsChanged();
			};
			_menu.MenuPaletteCycle   = delta => { _settings.MenuPalette = (_settings.MenuPalette + delta + 2) % 2; SettingsChanged(); };
			_menu.CoverArtOpacityChanged = value =>
			{
				_settings.CoverArtOpacity = Mathf.Clamp01(value);
				_boardVisual?.SetCoverArtOpacity(_settings.CoverArtOpacity);
				UpdateCoverPreview(force: true);
			};
			_menu.CoverArtOpacityCommitted = () => _settings.Save();
			_menu.CenterDisplayToggle = () => { _settings.ShowCenterDisplay = !_settings.ShowCenterDisplay; SettingsChanged(); };
			_menu.SnapTurnToggle      = () => { _settings.SnapTurnEnabled = !_settings.SnapTurnEnabled; SettingsChanged(); };
			_menu.JudgementTestRequested = () => StartJudgementTest(false);
			_menu.TutorialRequested = () => StartJudgementTest(true);
			_menu.CabinetFeedback = PlayCabinetFeedback;
			_menu.GameplayDeviceSelected = mode => { _settings.GameplayDevice = mode; SettingsChanged(); };
			_menu.WideWindowCycle = delta =>
			{
				_settings.WideWindow = Mathf.Clamp(_settings.WideWindow + delta, 0, AstroDXSettings.WideWindowSteps);
				SettingsChanged();
				_menu.SetSettingsValues(_settings, InputStatusText());
			};
			_menu.MenuSensitivityDelta = delta =>
			{
				_settings.MenuSensitivity = Mathf.Clamp(_settings.MenuSensitivity + delta, 0.4f, 2.5f);
				ApplyMenuSensitivity();
				SettingsChanged();
			};
			_menu.NoteMotionCycle = delta =>
			{
				_settings.NoteMotion = Mathf.Clamp(_settings.NoteMotion + delta, 0, AstroDXSettings.NoteMotionSteps);
				_field?.SetMotionStyle(_settings.NoteMotion);
				SettingsChanged();
			};
			_menu.ReducedEffectsToggle = () =>
			{
				_settings.ReducedEffects = !_settings.ReducedEffects;
				SettingsChanged();
			};
			_menu.DisplayModeCycle = delta =>
			{
				int next = Mathf.Clamp(_settings.DisplayMode + delta, 0, AstroDXSettings.DisplayModeSteps);
				if (next == _settings.DisplayMode)
					return;
				// A swing owns the board pose until it lands; a second press mid-flight would either
				// reverse from a half-way point (velocity jump) or, entering Screen, record an
				// interpolated pose as "where the panel was". Refuse it until the pose is settled.
				if (_calibration != null && _calibration.IsTraveling)
					return;
				_settings.DisplayMode = next;
				ApplyDisplayMode(animate: true);
				SettingsChanged();
			};
			_menu.MirrorRightToggle = () =>
			{
				_settings.MirrorRightCabinet = !_settings.MirrorRightCabinet;
				_cabinet?.SetRightMirror(_settings.MirrorRightCabinet, board);
				SettingsChanged();
			};
			_menu.CabinetThemeCycle   = delta =>
			{
				_settings.CabinetTheme = (_settings.CabinetTheme + delta + 3) % 3;
				_cabinet?.ApplyTheme((CabinetTheme2026)_settings.CabinetTheme);
				SettingsChanged();
			};
			_menu.GraphicsQualityCycle = delta =>
			{
				int currentPreset = _settings.GraphicsQuality > (int)GraphicsQualityPreset.Ultra
					? (int)GraphicsQualityPreset.High
					: _settings.GraphicsQuality;
				int next = (currentPreset + delta + 4) % 4;
				_settings.ApplyGraphicsPreset(next);
				ApplyGraphicsQuality();
				SettingsChanged();
			};
			_menu.RenderScaleDelta = delta =>
			{
				_settings.RenderScale = Mathf.Clamp(Mathf.Round((_settings.RenderScale + delta) * 20f) / 20f, 0.75f, 1.25f);
				_settings.SyncGraphicsPresetFromValues();
				ApplyGraphicsQuality();
				SettingsChanged();
			};
			_menu.MsaaCycle = delta =>
			{
				_settings.MsaaLevel = AstroDXSettings.StepMsaa(_settings.MsaaLevel, delta);
				_settings.SyncGraphicsPresetFromValues();
				ApplyGraphicsQuality();
				SettingsChanged();
			};
			_menu.FoveationCycle = delta =>
			{
				_settings.FoveationLevel = (_settings.FoveationLevel + delta + 5) % 5;
				_settings.SyncGraphicsPresetFromValues();
				ApplyGraphicsQuality();
				SettingsChanged();
			};
		}

		/// <summary>Input status line, flagged while the developer wide-window aid is on.</summary>
		string PlayStatusText()
		{
			string status = inputHub != null ? inputHub.Status : string.Empty;
			if (_practiceRun)
				status = Text(UiText.JudgementTest) + "  ·  " + status;
			if (!_settings.WideWindowEnabled)
				return status;
			string badge = Text(UiText.WideWindowBadge, _settings.WideWindowScale.ToString("0.00"));
			return string.IsNullOrEmpty(status) ? badge : status + "  ·  " + badge;
		}

		void ApplyMenuSensitivity()
		{
			if (_menuTouch == null)
				return;
			_menuTouch.DoubleTapSeconds = _settings.MenuDoubleTapSeconds;
		}

		void ApplyGraphicsQuality()
		{
			GraphicsQualityController.Apply(_settings, sceneCamera, _cabinet);
		}

		// ------------------------------------------------------------------ update

#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
		// ADB run-as writes into the app-private sandbox. No listener, exported component or
		// arbitrary command execution. Release builds do not compile this bridge.
		string _debugInbox;
		double _nextDebugPoll;
		string _debugSampleId;
		readonly float[] _debugFrames = new float[120];
		int _debugFrameCount;
		UiPanel _debugSamplePanel;

		void PollRemoteDebug()
		{
			if (_debugSampleId != null)
			{
				if (_menu.Current != _debugSamplePanel)
				{
					Debug.Log("[AstroDX.Debug] " + _debugSampleId + " error panel_changed");
					_debugSampleId = null;
				}
				else
				{
					_debugFrames[_debugFrameCount++] = Time.unscaledDeltaTime * 1000f;
					if (_debugFrameCount == _debugFrames.Length)
					{
						Array.Sort(_debugFrames);
						Debug.Log(FormattableString.Invariant($"[AstroDX.Debug] {_debugSampleId} ok panel={_debugSamplePanel} frames=120 p50_ms={_debugFrames[59]:F2} p95_ms={_debugFrames[113]:F2} max_ms={_debugFrames[119]:F2}"));
						_debugSampleId = null;
					}
				}
			}

			if (Time.unscaledTimeAsDouble < _nextDebugPoll)
				return;
			_nextDebugPoll = Time.unscaledTimeAsDouble + 0.25;
			if (_debugInbox == null)
			{
				using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
				using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
				using var files = activity.Call<AndroidJavaObject>("getFilesDir");
				_debugInbox = Path.Combine(files.Call<string>("getAbsolutePath"), "astrodx-debug.request");
				// Never replay a request left by a terminated activity.
				File.Delete(_debugInbox);
				return;
			}

			try
			{
				if (!File.Exists(_debugInbox))
					return;
				var request = new FileInfo(_debugInbox);
				string command = request.Length <= 128 ? File.ReadAllText(_debugInbox).Trim() : "";
				File.Delete(_debugInbox);
				var parts = command.Split(' ');
				if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out _))
					return;
				string id = parts[0];
				string action = parts[1];
				if (action == "state")
					Debug.Log($"[AstroDX.Debug] {id} ok phase={_phase.Current} panel={_menu.Current} category={_menu.DebugSettingsCategory}");
				else if (action == "frames" && _debugSampleId == null)
				{
					_debugSamplePanel = _menu.Current;
					_debugFrameCount = 0;
					_debugSampleId = id;
				}
				else if (action.Length == 10 && action.StartsWith("settings", StringComparison.Ordinal)
				         && action[8] == '-' && action[9] >= '0' && action[9] <= '4')
				{
					if (_phase.Current != AppPhase.Library || _menu.Current == UiPanel.Loading)
					{
						Debug.Log($"[AstroDX.Debug] {id} error not_in_library");
						return;
					}
					OnSettingsRequested();
					_menu.DebugSelectSettingsCategory(action[9] - '0');
					Debug.Log($"[AstroDX.Debug] {id} ok panel={_menu.Current} category={_menu.DebugSettingsCategory}");
				}
				else
					Debug.Log($"[AstroDX.Debug] {id} error unsupported_or_busy");
			}
			catch (IOException error)
			{
				Debug.LogWarning("[AstroDX.Debug] " + error.Message);
			}
		}
#endif

		void Update()
		{
			if (!_built)
				return;

			DrainMainThreadQueue();
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
			PollRemoteDebug();
#endif
#if UNITY_ANDROID
			StartNextAndroidOnlineDownload();
			StartNextCommunityDownload();
#endif
#if UNITY_ANDROID || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
			CheckOnlineInbox();
#endif

			float dt = Mathf.Min(Time.deltaTime, 0.05f);
			var activeTrackingRoot = sceneCamera.transform.parent != null ? sceneCamera.transform.parent : trackingRoot;
			bool controllerActive = _controllerSource == null || _controllerSource.RaysEnabled;
			// Grabbing the cabinet is allowed in every phase EXCEPT active song playback: a grip
			// must never steal a hand mid-chart ("握手移动失效" while playing).
			bool grabAllowed = _phase.Current != AppPhase.Playing && _resumeAt <= 0 && controllerActive && !_coinPickup.Holding;
			bool grabbingCabinet = _cabinetGrab != null &&
				_cabinetGrab.Tick(board, activeTrackingRoot, dt, grabAllowed);
			if (grabbingCabinet && !_wasGrabbingCabinet)
				_calibration.CancelTravel(); // the grab owns the pose from here, not the lerp
			_wasGrabbingCabinet = grabbingCabinet;
			_locomotion?.Tick(activeTrackingRoot, sceneCamera, dt,
				controllerActive && !grabbingCabinet);

			if (_controllerSource != null)
				_controllerSource.GameplayRaySweepEnabled = _phase.Current == AppPhase.Playing;

			if (inputHub != null)
			{
				inputHub.GameplayDevice = _phase.Current == AppPhase.Playing || _resumeAt > 0 ? _settings.GameplayDevice : 0;
				inputHub.Poll();
				if (!string.Equals(_lastLoggedInputStatus, inputHub.Status, StringComparison.Ordinal))
				{
					_lastLoggedInputStatus = inputHub.Status;
					Debug.Log("[AstroDX] " + _lastLoggedInputStatus);
				}
			}

			bool coinInteraction = _coinPickup.Tick(_phase.Current == AppPhase.Library && _menu.UseCoinBox &&
				(_menu.Current == UiPanel.Library || _menu.Current == UiPanel.ArcadeBrowse),
				board, _cabinet?.CoinInlet, activeTrackingRoot, inputHub?.MenuTouches,
				inputHub?.MenuTouchCount ?? 0, _settings.Language, _onPickedCoin);
			bool pinching = inputHub != null && _cabinetGrab.TickPinches(board, inputHub.MenuTouches, inputHub.MenuTouchCount,
				_phase.Current != AppPhase.Playing && _resumeAt <= 0 && !grabbingCabinet && !coinInteraction);
			// Cabinet buttons are physical arcade hardware: every press ticks in menus too, not
			// only during a chart. Edges come from InputHub so one press plays exactly one tick.
			ulong pressedMask = inputHub != null ? inputHub.Frame.Pressed & 0xFFUL : 0UL;
			if (inputHub != null && pressedMask != 0UL)
				_hitSounds?.PlayButtonTick(_settings.ButtonSoundVolume);
			if (pressedMask != 0UL && _phase.Current != AppPhase.Playing && _menu != null && _settings.MenuStyle == 1)
				NavigateArcadeMenu(pressedMask);

			_menuTouch.BeginFrame();
			if (inputHub != null && !pinching && !grabbingCabinet && !coinInteraction)
			{
				for (int i = 0; i < inputHub.MenuTouchCount; i++)
				{
					MenuTouchSample touch = inputHub.MenuTouches[i];
					_menuTouch.Process(touch.Id, touch.WorldPoint, touch.Tracked);
				}

				for (int i = 0; i < inputHub.MenuRayCount; i++)
				{
					MenuRaySample ray = inputHub.MenuRays[i];
					_menuTouch.ProcessRay(ray.Id, ray.Origin, ray.Direction, ray.TriggerDown, ray.Tracked);
				}
			}
			_menuTouch.Tick(dt);
			_menuTouch.EndFrame();

			HandleGlobalKeys();

			// Room snapping runs while the player is between charts. The grip is the move gesture,
			// so a SNAP is a deliberate grip TAP: released quickly without the grab ever engaging.
			// Holding the grip and sweeping is the cabinet move; the two no longer fight over the
			// same press, which used to teleport the board mid-drag when the plane result landed.
			bool gripDown = CabinetGrabController.AnyGripHeld(activeTrackingRoot);
			if (gripDown && !_gripWasDown)
			{
				_gripDownTime = Time.unscaledTime;
				_gripEngagedGrab = false;
			}
			if (grabbingCabinet)
				_gripEngagedGrab = true;
			if (!gripDown && _gripWasDown && !_gripEngagedGrab &&
			    Time.unscaledTime - _gripDownTime < GripTapSeconds &&
			    _phase.Current != AppPhase.Playing)
				RequestSurfaceSnap();
			_gripWasDown = gripDown;
			PollSurfaceSnap();

			// Recenter travel is the single animated writer of the board pose, so the ready chime
			// rides its landing edge instead of a second timer.
			bool wasTraveling = _calibration.IsTraveling;
			_calibration.Tick();
			if (wasTraveling && !_calibration.IsTraveling)
				PlayDisplayChime();

			_recenter.Tick(_calibration, sceneCamera, _headTracker, XRSettings.isDeviceActive);

			if (!_recenterApplied && _recenter.InitialRecenterDone)
				_recenterApplied = true;

			PlaceAgainstBoardIfDirty();
			UpdateCoverPreview();
			_background?.Follow(sceneCamera.transform);

			ulong heldMask = inputHub != null ? inputHub.Frame.Held : 0UL;
			_cabinet?.Tick(dt, heldMask, _phase.Current == AppPhase.Playing);

			if (_boardVisual != null)
			{
				_boardVisual.SetCabinetPlayfield(_settings.MenuStyle == 1 &&
					(_phase.Current == AppPhase.Playing || _phase.Current == AppPhase.Paused), _settings.CabinetSensorGuide);
				_boardVisual.SetGlows(heldMask);
				_boardVisual.Tick(dt);
				_boardVisual.UpdateCenterDisplay(_session.Score, _phase.Current == AppPhase.Playing,
					_settings.MenuStyle == 1, _settings.CabinetCenter);
			}

			// Menu-side motion (spinning jacket disc, results count-up) rides the same frame.
			_menu?.TickMenuAnimations(dt);
			_cabinetMusic?.Update(_settings.MenuStyle == 1, _phase.Current, _menu.Current, _settings.MusicVolume);
			_hud?.TickHud(dt);

			if (_resumeAt > 0 && _phase.Current == AppPhase.Paused)
				TickResumeCountdown();
			else if (_phase.Current == AppPhase.Playing)
				TickPlaying();
		}

		double _cabinetFinishUntil;

		void TickPlaying()
		{
			if (_cabinetFinishUntil > 0)
			{
				double remaining = _cabinetFinishUntil - Time.unscaledTimeAsDouble;
				if (remaining <= 0)
					ShowResults();
				else
					_boardVisual.AnimateCabinetFinishBanner(BoardVisual.CabinetFinishSeconds - (float)remaining);
				return;
			}
			var engine = _session.Engine;
			if (engine == null)
				return;

			_clock.Step();
			var chartTime = _clock.ChartTime;
			var frame = inputHub != null ? inputHub.Frame : default;

			_judgedThisFrame = false;
			_session.Tick(chartTime, frame);

			ulong buttonsPressed = frame.Pressed & 0xFFUL;
			if (buttonsPressed != 0)
			{
				// The mechanical tick itself is played for every phase in Update().
				if (!_judgedThisFrame && _settings.HapticsEnabled && inputHub != null)
				{
					for (int b = 0; b < 8; b++)
					{
						if ((buttonsPressed & (1UL << b)) != 0)
							XrHaptics.PulseForSensor(b, inputHub.LeftHeldSensors, inputHub.RightHeldSensors, 0.14f, 0.012f);
					}
				}
			}

			_field.Tick(chartTime, engine.States, Time.deltaTime);
			_hud.ApplyScore(_session.Score);
			_menu.UpdateCabinetLiveScore(_session.Score);
			_hud.SetStatus(_tutorialRun ? Text(chartTime < 5 ? UiText.TutorialTap :
				chartTime < 9 ? UiText.TutorialChord : chartTime < 15 ? UiText.TutorialHold : UiText.TutorialSlide)
				: _settings.MenuStyle == 1 && !_practiceRun && !_assistedRun ? string.Empty : PlayStatusText());

			if (_session.Finished)
			{
				if (_settings.MenuStyle == 1 && _boardVisual != null &&
				    _boardVisual.ShowCabinetFinishBanner(_session.Score.ClearStatus))
				{
					_cabinetFinishUntil = Time.unscaledTimeAsDouble + BoardVisual.CabinetFinishSeconds;
					_clock.Stop();
					_field.Clear();
					_hud.SetPauseVisible(false);
					_cabinet?.TriggerRingRainbow();
					if (HitSoundPlayer.CabinetFinishCue(_session.Score.ClearStatus) is CabinetCue cue)
						PlayCabinetFeedback(cue);
				}
				else ShowResults();
			}
		}

		/// <summary>
		///     Asks the room detector to put the board on the surface the player is facing. The sample
		///     runs off the main thread, so the result is picked up by <see cref="PollSurfaceSnap" />.
		/// </summary>
		void RequestSurfaceSnap()
		{
			if (!SurfaceSnapAvailable || board == null || _surfaceSnapRequested)
				return;

			bool idle = SurfaceSnapIdle == null || (bool)SurfaceSnapIdle.Invoke(null, null);
			if (!idle)
				return;

			Transform head = sceneCamera != null ? sceneCamera.transform : null;
			if (head == null)
				return;

			try
			{
				SurfaceSnapRequest.Invoke(null, new object[] { head });
				_surfaceSnapRequested = true;
				// Sampling takes a few frames off-thread, so say so rather than
				// leaving the player pressing a button that looks inert.
				_menu?.SetLibraryStatus(Text(UiText.SnapSearching));
			}
			catch (Exception error)
			{
				// A refused sample must not strand the flag: stay unrequested and report it.
				Debug.LogWarning("[AstroDX] Room snap failed: " + error.Message);
			}
		}

		/// <summary>Applies a finished snap, one per frame, and reports it in the status line.</summary>
		void PollSurfaceSnap()
		{
			if (!_surfaceSnapRequested || SurfaceSnapTake == null)
				return;

			object[] arguments = { 0, default(Vector3), default(Quaternion) };
			try
			{
				if (!(bool)SurfaceSnapTake.Invoke(null, arguments))
					return;
			}
			catch (Exception error)
			{
				_surfaceSnapRequested = false;
				Debug.LogWarning("[AstroDX] Room snap result unavailable: " + error.Message);
				return;
			}

			_surfaceSnapRequested = false;
			int surface = (int)arguments[0];
			if (surface == 0 || board == null)
			{
				// The sample finished but saw no usable plane: say so instead of
				// silently leaving the cabinet where it was.
				_menu?.SetLibraryStatus(Text(UiText.SnapNotFound));
				return;
			}

			board.position = (Vector3)arguments[1];
			board.rotation = (Quaternion)arguments[2];
			_boardLayoutDirty = true;
			// Release builds never show the log, so the confirmation goes where the player
			// can actually see it: the status line under the board.
			UiText where = surface == 1 ? UiText.SnapFoundWall
				: surface == 2 ? UiText.SnapFoundFloor : UiText.SnapFoundCeiling;
			_menu?.SetLibraryStatus(Text(where));
			Debug.Log("[AstroDX] " + Text(where));
		}

		bool _systemRecenterPending;

		/// <summary>Called by the platform adapter after the system Home-button recenter.</summary>
		public void NotifySystemRecenter() => _systemRecenterPending = true;

		void HandleGlobalKeys()
		{
			bool backOrPause = false;

			var keyboard = Keyboard.current;
			bool recenter = _systemRecenterPending;
			_systemRecenterPending = false;
			bool keyboardRecenter = _recenter.PollHold(
				Application.isFocused && keyboard != null && keyboard.oKey.isPressed, Time.unscaledTimeAsDouble);
			if (recenter || keyboardRecenter)
			{
				OnRecenterRequested();
				Debug.Log(recenter ? "[AstroDX] Recentered from PICO Home" : "[AstroDX] Recentered from keyboard O");
			}

			if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
				backOrPause = true;

			bool xrMenuDown = IsControllerMenuOrBackPressed();
			if (xrMenuDown && !_xrMenuWasPressed)
				backOrPause = true;
			_xrMenuWasPressed = xrMenuDown;

			if (!backOrPause)
				return;

			if (_phase.Current == AppPhase.Playing)
				PauseGame();
			else if (_phase.Current == AppPhase.Paused)
				ResumeGame();
			else if (_phase.Current == AppPhase.Results || _menu.Current != UiPanel.Library)
				OnBackRequested();
		}

		static bool IsControllerMenuOrBackPressed()
		{
			var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
			if (left.isValid)
			{
				if (left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool menuDown) && menuDown)
					return true;
				if (left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool yDown) && yDown)
					return true;
			}

			var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
			if (right.isValid && right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool bDown) && bDown)
				return true;

			return false;
		}

		void OnDestroy()
		{
#if UNITY_ANDROID && !UNITY_EDITOR
			Application.deepLinkActivated -= OnAndroidOnlineLink;
#endif
			_recenterApplied = false;
			_background?.Dispose();
			_menuTouch?.Dispose();
			_menu?.ReleaseThemePreviews();
			_coinPickup?.Dispose();
			_cabinet?.Dispose();

			if (_session != null)
			{
				_session.Judged -= OnJudged;
				_session.NoteEngaged -= OnNoteEngaged;
				_session.SlideCheckpointAdvanced -= OnSlideCheckpointAdvanced;
			}

			_clock?.Stop();
			ReleaseClip();
			_hitSounds?.Dispose();
			_cabinetMusic?.Stop();
			_boardVisual?.ReleaseRightCoverPreview();
			if (_demoCoverTexture != null) Destroy(_demoCoverTexture);
			_coverLoader?.Dispose();
			_skin?.Dispose();
		}

		// ------------------------------------------------------------------ menu actions

		void OnSongSelected(int index)
		{
			if (_index?.Songs == null || index < 0 || index >= _index.Songs.Length)
				return;

			_song = _index.Songs[index];
			_menu.SetSong(_song);
			_menu.ShowPanel(UiPanel.Difficulty);
			PlaceAgainstBoard();
		}

		void OnDifficultySelected(int index)
		{
			if (_song?.Difficulties == null || index < 0 || index >= _song.Difficulties.Length)
				return;

			_difficulty = _song.Difficulties[index];
			StartChartLoad();
		}

		void OnStartChartRequested(int songIndex, int difficultyIndex)
		{
			if (_index?.Songs == null || songIndex < 0 || songIndex >= _index.Songs.Length)
				return;

			_song = _index.Songs[songIndex];
			if (_song?.Difficulties == null || difficultyIndex < 0 || difficultyIndex >= _song.Difficulties.Length)
				return;

			_difficulty = _song.Difficulties[difficultyIndex];
			StartChartLoad();
		}

		void OnLibraryRequested()
		{
			if (_phase.Current != AppPhase.Library)
				return;

			RefreshLibraryText();
			_menu.ShowPanel(UiPanel.Library);
			PlaceAgainstBoard();
		}

		void OnSkinSelected(int index)
		{
			if (index < 0 || _index?.Skins == null || index >= _index.Skins.Length)
			{
				_settings.SelectedSkin = string.Empty;
				_skin.Apply(null);
				ApplySkinToBoard();
			}
			else
			{
				var record = _index.Skins[index];
				_settings.SelectedSkin = record.Name;
				_skin.Apply(record);
				ApplySkinToBoard();
			}

			_settings.Save();
			RefreshSkinPanel();
		}

		void ApplySkinToBoard()
		{
			var ring = _skin.GetSprite(SkinKeys.Ring);
			_boardVisual.SetSkinRing(ring);
		}

		void OnImportRequested()
		{
			if (_phase.Current != AppPhase.Library || _contentBusy)
				return;

			_contentBusy = true;
			SetContentStatus(Text(UiText.ImportingInbox, _contentRoot));
			StartBackground(() => BackgroundScan(ContentOperation.ImportInbox));
		}

		void OnRefreshRequested()
		{
			if (_phase.Current != AppPhase.Library || _contentBusy)
				return;

			_contentBusy = true;
			SetContentStatus(Text(UiText.Rescanning, _contentRoot));
			StartBackground(() => BackgroundScan(ContentOperation.Scan));
		}

		void SetContentStatus(string status)
		{
			_scanStatus = status;
			_menu.SetLibraryStatus(status);
		}

		void OnSettingsRequested()
		{
			_menu.SetSettingsValues(_settings, InputStatusText());
			_menu.ShowPanel(UiPanel.Settings);
			PlaceAgainstBoard();
		}

		BackgroundOption[] _themes = Array.Empty<BackgroundOption>();
		BackgroundDome _background;

		void OnThemesRequested()
		{
			RefreshThemes(null);
			_menu.ShowPanel(UiPanel.Themes);
			PlaceAgainstBoard();
		}

		void OnThemeSelected(int index)
		{
			BackgroundOption option = index >= 0 && index < _themes.Length ? _themes[index] : null;
			if (option == null)
				return;

			bool applied;
			if (option.Kind == BackgroundKind.BuiltIn)
			{
				// App-rendered: covers the room itself, so the OS passthrough/scene decision is irrelevant.
				_background?.Hide();
				_settings.BackgroundImage = string.Empty;
				_settings.BuiltInTheme = option.BuiltInId;
				applied = _background != null && _background.ShowBuiltIn(BuiltInThemes.Find(option.BuiltInId));
				if (!applied)
					_settings.BuiltInTheme = string.Empty;
			}
			else if (option.Kind == BackgroundKind.Image)
			{
				_background?.Hide();
				_settings.BuiltInTheme = string.Empty;
				applied = _background != null && _background.Show(option.Path);
				_settings.BackgroundImage = applied ? option.Path : string.Empty;
			}
			else if (option.Kind == BackgroundKind.PicoScene)
			{
				// Preferred: reuse the scene package's own panorama and render it here — no
				// secure-settings grant, no passthrough fight, works on any OS update.
				_settings.BackgroundImage = string.Empty;
				_settings.BuiltInTheme = string.Empty;
				_settings.SceneThemePackage = string.Empty;
				string apk = PicoThemeService.ApkPath(option.Package);
				ScenePanorama panorama = string.IsNullOrEmpty(apk) ? null : SceneAssetExtractor.ExtractBest(apk, option.Package);
				if (panorama != null && _background != null && _background.ShowPanorama(panorama.Png))
				{
					applied = true;
					_settings.SceneThemePackage = option.Package;
				}
				else
				{
					// Fallback: the settings-based room switch needs the permission grant.
					_background?.Hide();
					applied = PicoThemeService.Apply(option.Package, option.Tag);
				}
			}
			else
			{
				_background?.Hide();
				_settings.BackgroundImage = string.Empty;
				_settings.BuiltInTheme = string.Empty;
				applied = PicoThemeService.Available && PicoThemeService.Apply(null, null);
			}

			// A settings-switched PICO scene shows through only when the camera passthrough layer is
			// gone; the "passthrough room" default needs it back. Domes (built-in, image, or a reused
			// scene panorama) cover the room with their own pixels, so they never touch the decision.
			bool sceneSwitched = applied && option.Kind == BackgroundKind.PicoScene
				&& string.IsNullOrEmpty(_settings.SceneThemePackage);
			if (applied && (sceneSwitched || option.Kind == BackgroundKind.Default) && PicoThemeService.Available)
			{
				_settings.PassthroughEnabled = option.Kind != BackgroundKind.PicoScene;
				ApplyGraphicsQuality();
			}
			SettingsChanged();
			RefreshThemes(applied ? option : null);
		}

		/// <summary>Rebuilds the background list and the status line shown under it.</summary>
		void RefreshThemes(BackgroundOption applied)
		{
			var options = new List<BackgroundOption>
			{
				BackgroundOption.Default(Text(UiText.BackgroundDefault))
			};

			// Built-in rendered themes: always available, no OS permission, no passthrough dependency.
			foreach (var option in BuiltInThemes.Options())
				options.Add(option);

			if (PicoThemeService.Available)
			{
				foreach (var scene in PicoThemeService.List())
					options.Add(BackgroundOption.Scene(scene));
			}

			// Custom 360° images dropped into <content root>/Backgrounds.
			try
			{
				if (Directory.Exists(_content.BackgroundsDirectory))
				{
					foreach (string file in Directory.GetFiles(_content.BackgroundsDirectory))
					{
						string extension = Path.GetExtension(file).ToLowerInvariant();
						if (extension is ".png" or ".jpg" or ".jpeg")
							options.Add(BackgroundOption.Image(Path.GetFileNameWithoutExtension(file), file));
					}
				}
			}
			catch (Exception error) when (error is IOException or UnauthorizedAccessException)
			{
				Debug.LogWarning("[AstroDX] Background folder unreadable: " + error.Message);
			}

			_themes = options.ToArray();

			string status;
			if (!PicoThemeService.Available)
				status = Text(UiText.BackgroundHint) + "\n" + Text(UiText.BackgroundBlocked, PicoThemeService.GrantCommand);
			else if (!PicoThemeService.CanApply)
				status = Text(UiText.BackgroundBlocked, PicoThemeService.GrantCommand);
			else if (applied != null)
				status = Text(UiText.BackgroundApplied, applied.Label)
					+ (applied.Kind == BackgroundKind.PicoScene && string.IsNullOrEmpty(_settings.SceneThemePackage)
						? "\n" + Text(UiText.BackgroundPassthroughOff) : string.Empty);
			else
				status = Text(UiText.BackgroundHint);

			_menu.SetThemes(_themes, status + "\n" + Text(UiText.BackgroundFolder, _content.BackgroundsDirectory));
		}

		void OnSkinsRequested()
		{
			RefreshSkinPanel();
			_menu.ShowPanel(UiPanel.Skins);
			PlaceAgainstBoard();
		}

		void OnBackRequested()
		{
			switch (_phase.Current)
			{
				case AppPhase.Playing:
				case AppPhase.Paused:
				case AppPhase.Results:
					StopSessionToLibrary();
					break;
				case AppPhase.Library:
					if (_menu.Current == UiPanel.Loading)
						_sessionToken++;
					if (_menu.Current != UiPanel.Library)
					{
						RefreshLibraryText();
						_menu.ShowPanel(UiPanel.Library);
						PlaceAgainstBoard();
					}
					break;
				default:
					// Leaving a loading/error screen: abandon any in-flight load.
					_sessionToken++;
					_phase.Set(AppPhase.Library);
					RefreshLibraryText();
					_menu.ShowPanel(UiPanel.Library);
					PlaceAgainstBoard();
					break;
			}
		}

		void OnResumeRequested() => ResumeGame();

		void OnRetryRequested()
		{
			CancelResumeCountdown();
			if (_chart == null)
			{
				_menu.ShowPanel(UiPanel.Library);
				return;
			}

			_sessionToken++;
			_clock.Stop();
			_session.Teardown();
			BeginChartSession();
		}

		void OnRecenterRequested()
		{
			_recenter.ForceRecenter(_calibration, animate: false);
			PlaceAgainstBoard();
		}

		void SetBoardRadius(float radius)
		{
			float next = Mathf.Clamp(radius, 0.20f, 1.20f);
			if (Mathf.Approximately(next, _settings.BoardRadius))
				return;
			_settings.BoardRadius = next;
			_calibration.ApplyScale();
			SettingsChanged();
		}

		bool _coverPreviewVisible;
		Texture2D _coverPreviewTexture;
		Texture2D _demoCoverTexture;
		void UpdateCoverPreview(bool force = false)
		{
			bool show = _menu != null && _menu.ShowsCoverPreview && _boardVisual != null;
			if (!force && show == _coverPreviewVisible) return;
			if (show && !_coverPreviewVisible)
			{
				_coverPreviewTexture = _coverLoader?.Load(_menu.SelectedSong?.CoverPath);
				if (_coverPreviewTexture == null && _index?.Songs != null)
					foreach (var song in _index.Songs)
					{
						_coverPreviewTexture = _coverLoader?.Load(song.CoverPath);
						if (_coverPreviewTexture != null) break;
					}
				if (_coverPreviewTexture == null)
				{
					if (_demoCoverTexture == null)
					{
						_demoCoverTexture = new Texture2D(2, 2, TextureFormat.RGB24, false);
						_demoCoverTexture.SetPixels(new[] { Color.magenta, Color.cyan, Color.blue, Color.yellow });
						_demoCoverTexture.Apply(false, true);
					}
					_coverPreviewTexture = _demoCoverTexture;
				}
			}
			if (!show) _coverPreviewTexture = null;
			_coverPreviewVisible = show;
			_boardVisual?.SetRightCoverPreview(_coverPreviewTexture, _settings.CoverArtOpacity);
		}

		void SettingsChanged()
		{
			// Non-geometric settings must not move a hand-placed cabinet or rewrite every canvas.
			_settings.Save();
			_field?.SetSpeed(_settings.NoteSpeed, _settings.TouchSpeed);
			_field?.SetMotionStyle(_settings.NoteMotion);
			_boardVisual?.SetBackgroundDim(_settings.BackgroundDim);
			_boardVisual?.SetCenterDisplayVisible(_settings.ShowCenterDisplay);
			_boardVisual?.SetReducedEffects(_settings.ReducedEffects);
			_boardVisual?.SetCoverArtOpacity(_settings.CoverArtOpacity);
			if (_controllerSource != null)
				_controllerSource.PlayMode = (ControllerPlayMode)_settings.ControllerPlayMode;
			if (_locomotion != null)
				_locomotion.SnapTurnEnabled = _settings.SnapTurnEnabled;
			ApplyMenuSensitivity();
			if (_clock?.Source != null)
				_clock.Source.volume = _settings.MusicVolume;

			_menu.SetSettingsValues(_settings, InputStatusText() + "\n" + Text(UiText.TimingOffsetNextStart));
		}

		// ------------------------------------------------------------------ session flow

		void StartJudgementTest(bool tutorial)
		{
			if (_phase.Current != AppPhase.Library)
				return;

			_sessionToken++;
			ReleaseClip();
			_practiceRun = true;
			_tutorialRun = tutorial;

			// Original, deterministic eight-bar drill. No media files, downloads, credits or PBs.
			var notes = new List<NoteDefinition>();
			void Add(double time, SensorGroup group, int lane, NoteKind kind = NoteKind.Tap,
				double duration = 0.0, NoteFlags flags = NoteFlags.None)
			{
				notes.Add(new NoteDefinition { Id = notes.Count, Kind = kind, Time = time,
					Location = new BoardLocation(group, lane), Duration = duration, Flags = flags });
			}

			if (tutorial)
			{
				Add(2, SensorGroup.Tap, 0);
				Add(3, SensorGroup.Tap, 1);
				Add(4, SensorGroup.C, 0, NoteKind.Touch);
				Add(6, SensorGroup.Tap, 0, flags: NoteFlags.Each);
				Add(6, SensorGroup.Tap, 1, flags: NoteFlags.Each);
				Add(8, SensorGroup.Tap, 1, flags: NoteFlags.Each);
				Add(8, SensorGroup.Tap, 6, flags: NoteFlags.Each);
				Add(10, SensorGroup.Tap, 0, NoteKind.Hold, 2.0);
				Add(11, SensorGroup.Tap, 1);
				Add(11, SensorGroup.Tap, 6);
				Add(13, SensorGroup.Tap, 6, NoteKind.Hold, 2.0);
				Add(14, SensorGroup.Tap, 5);
				Add(14, SensorGroup.Tap, 1);
			}
			else for (int bar = 0; bar < 8; bar++)
			{
				double time = 2.0 + bar * 2.0;
				int lane = bar % 8;
				Add(time, SensorGroup.Tap, lane);
				Add(time + 0.18, SensorGroup.Tap, lane);
				Add(time + 0.50, SensorGroup.Tap, (lane + 1) % 8);
				Add(time + 0.50, SensorGroup.Tap, (lane + 5) % 8);
				if ((bar & 1) == 0)
					Add(time + 1.0, SensorGroup.C, 0, NoteKind.Touch);
				else
					Add(time + 1.0, SensorGroup.Tap, lane, NoteKind.Hold, 0.40);
				Add(time + 1.50, SensorGroup.Tap, (lane + 3) % 8, flags: NoteFlags.Break);
			}

			Add(18.0, SensorGroup.Tap, 0, flags: NoteFlags.Star);
			notes.Add(new NoteDefinition
			{
				Id = notes.Count, Kind = NoteKind.Slide, Time = 18.0, SlideDelay = 0.5, Duration = 1.0,
				Location = new BoardLocation(SensorGroup.Tap, 0),
				Segments = new[] { new SlideSegmentDefinition { Shape = SlideShape.StraightLine,
					Vertices = new[] { new BoardLocation(SensorGroup.Tap, 4) } } }
			});

			const int rate = 22050;
			var samples = new float[21 * rate];
			void Cue(double time, double frequency, double volume)
			{
				int start = (int)Math.Round(time * rate);
				for (int i = 0; i < 640; i++)
					samples[start + i] = (float)(volume * Math.Sin(2.0 * Math.PI * frequency * i / rate)
						* Math.Sin(Math.PI * i / 640.0));
			}
			for (int beat = 0; beat < 40; beat++)
				Cue(beat * 0.5, beat % 4 == 0 ? 900 : 660, 0.18);
			for (int bar = 0; bar < 8; bar++)
				if (!tutorial) Cue(2.18 + bar * 2, 760, 0.14);

			_clip = AudioClip.Create("Judgement drill", samples.Length, 1, rate, false);
			_clip.SetData(samples, 0);
			_chart = new RhythmChart { Title = Text(tutorial ? UiText.PlayTutorial : UiText.JudgementTest), Difficulty = "Basic",
				Level = "—", EndTime = 19.5, Notes = notes.ToArray() };
			BeginChartSession();
		}

		void StartChartLoad()
		{
			if (_song == null || _difficulty == null)
				return;

			if (string.IsNullOrEmpty(_song.AudioPath))
			{
				ShowLoadingError(Text(UiText.MissingSongAudio));
				return;
			}

			_sessionToken++;
			_menu.SetLoading(Text(UiText.LoadingChart), cabinetTransition: true);
			_menu.ShowPanel(UiPanel.Loading);
			PlaceAgainstBoard();

			_practiceRun = false;
			_tutorialRun = false;
			var song       = _song;
			var difficulty = _difficulty;

			StartBackground(() =>
			{
				RhythmChart chart = null;
				string error = null;
				try
				{
					chart = MaidataReader.ReadChart(song, difficulty);
					if (chart == null || chart.Notes == null || chart.Notes.Length == 0)
						error = Text(UiText.ChartHasNoNotes);
				}
				catch (Exception e)
				{
					error = Text(UiText.ChartParseFailed, e.Message);
				}

				Post(() =>
				{
					if (error != null)
					{
						ShowLoadingError(error);
						return;
					}

					_chart = chart;
					BeginChartSession();
				});
			});
		}

		void BeginChartSession()
		{
			_menu.SetLoading(Text(UiText.LoadingAudio), cabinetTransition: true);
			_menu.ShowPanel(UiPanel.Loading);

			PlaceAgainstBoard();

			_session.Teardown();
			_assistedRun = _settings.WideWindowEnabled;
			_session.Start(_chart, new GameplayOptions
			{
				TimingOffsetSeconds = _settings.TimingOffsetSeconds,
				WideWindowScale     = _settings.WideWindowScale
			});

			_field.UseCabinetNoteArt = _settings.MenuStyle == 1;
			_field.Prepare(_chart);
			_hud.Reset(_chart.Title, _chart.Difficulty, _chart.Level);

			// Retry of the same song reuses the already-decoded clip (no second disk/web request).
			if (_clip != null && (_practiceRun || ReferenceEquals(_clipSong, _song)))
			{
				BeginPlayback();
				return;
			}

			StartCoroutine(LoadAudioThenPlay(_sessionToken));
		}

		System.Collections.IEnumerator LoadAudioThenPlay(int token)
		{
			AudioClip clip = null;
			string error = null;

			yield return AudioFileLoader.Load(_song.AudioPath,
				loaded => clip = loaded,
				message => error = message);

			// The user left the loading screen: discard the result instead of hijacking the UI.
			if (token != _sessionToken)
				yield break;

			if (error != null || clip == null)
			{
				ShowLoadingError(Text(UiText.AudioLoadFailed, error ?? _song.AudioPath));
				yield break;
			}

			_clip     = clip;
			_clipSong = _song;
			BeginPlayback();
		}

		void PlayCabinetFeedback(CabinetCue cue)
		{
			if (_settings.MenuStyle == 1)
				_hitSounds?.PlayCabinetCue(cue, _settings.ButtonSoundVolume);
		}

		void BeginPlayback()
		{
			_cabinetMusic?.Stop();
			_clock.Source.volume = _settings.MusicVolume;
			_clock.Start(_clip, _chart.FirstOffset);

			// On the screen plane the chart gets the cabinet's ready tone as it takes over.
			if (_settings.MenuStyle == 1)
				PlayCabinetFeedback(CabinetCue.Ready);
			else if (_settings.DisplayMode == 1)
				_hitSounds?.PlayScreenChime(_settings.ButtonSoundVolume);
			if (_settings.DisplayMode == 1)
				_boardVisual?.PlayScreenBanner(_chart.Title, _chart.Difficulty + " " + _chart.Level,
					new Color(0.20f, 0.45f, 0.85f, 1f));
			_boardVisual?.SkipScreenBoot();

			_boardVisual?.SetCoverArt(_practiceRun ? null : _coverLoader?.Load(_song?.CoverPath));
			_hud.ApplyScore(_session.Score);
			_hud.SetCabinetHud(_settings.MenuStyle == 1);
			_hud.SetVisible(true);
			_menu.ShowPanel(UiPanel.None);
			_phase.Set(AppPhase.Playing);
			ShowCabinetPlayHud();
		}

		void ShowCabinetPlayHud()
		{
			if (_settings.MenuStyle == 1 && _chart != null)
				_menu.ShowCabinetLiveScore(_chart.Title, _chart.Difficulty, _chart.Level, _session.Score,
					_practiceRun ? null : _coverLoader?.Load(_song?.CoverPath));
		}

		void ReleaseClip()
		{
			if (_clip != null)
				Destroy(_clip);

			_clip     = null;
			_clipSong = null;
		}

		// SNAP_ANCHOR

		void PauseGame()
		{
			if (_phase.Current != AppPhase.Playing || _cabinetFinishUntil > 0)
				return;

			_clock.Pause();
			inputHub?.Clear(); // drop held/pressed edges so a resume cannot fire stale judgements
			_phase.Set(AppPhase.Paused);
			_hud.SetPauseVisible(false);
			_menu.ShowPanel(UiPanel.Pause);
			PlaceAgainstBoard();
		}

		void ResumeGame()
		{
			if (_phase.Current != AppPhase.Paused)
				return;

			if (_resumeAt > 0)
				return;
			_resumeAt = Time.unscaledTimeAsDouble + 3.0;
			_menu.ShowPanel(UiPanel.None);
			_hud.ShowResumeCount(3);
		}

		void TickResumeCountdown()
		{
			int remaining = Mathf.CeilToInt((float)(_resumeAt - Time.unscaledTimeAsDouble));
			if (remaining > 0)
			{
				_hud.ShowResumeCount(remaining);
				return;
			}

			CancelResumeCountdown();
			_clock.Resume();
			_phase.Set(AppPhase.Playing);
			ShowCabinetPlayHud();
			_hud.SetPauseVisible(true);
		}

		void OnApplicationPause(bool suspended)
		{
			if (!suspended || _resumeAt <= 0)
				return;
			CancelResumeCountdown();
			_menu.ShowPanel(UiPanel.Pause);
		}

		void CancelResumeCountdown()
		{
			_resumeAt = 0;
			_hud.ShowResumeCount(0);
		}

		void ShowResults()
		{
			bool bannerShown = _cabinetFinishUntil > 0;
			_cabinetFinishUntil = 0;
			_boardVisual?.HideCabinetFinishBanner();
			_clock.Stop();
			inputHub?.Clear();
			_phase.Set(AppPhase.Results);
			_hud.SetVisible(false);

			var score = _session.Score;
			int totalNotes = _chart?.Notes?.Length ?? 0;
			if (!bannerShown && totalNotes > 0 && (score.Combo >= totalNotes || score.Achievement >= 100.0))
				_cabinet?.TriggerRingRainbow();
			else if (!bannerShown && score.Achievement >= 97.0)
				_cabinet?.TriggerRingJudgementWave(0, GradePalette.Get(NoteFlags.None, JudgeGrade.Perfect));
			var title = _chart == null ? string.Empty
				: $"{_chart.Title}  [{UiLocalization.DifficultyName(_settings.Language, _chart.Difficulty)} {_chart.Level}]";
			// Remember the run before showing it, so the panel can tell a first clear from an improvement.
			bool newRecord = false;
			bool hasPrevious = false;
			double previousBest = 0.0;
			if (!_practiceRun && !_assistedRun && _song != null && _chart != null)
			{
				ScoreRecords.Record before = _records.Best(_song.Directory, _chart.Difficulty);
				hasPrevious = before.Exists;
				previousBest = before.Achievement;
				bool allPerfect = score.Miss == 0 && score.Good == 0 && score.Great == 0 && score.Perfect == 0;
				newRecord = _records.Submit(_song.Directory, _chart.Difficulty, in score, score.Achievement,
					fullCombo: totalNotes > 0 && score.Combo >= totalNotes, allPerfect: allPerfect);
			}
			if (_practiceRun || _assistedRun)
				title += "  ·  " + Text(UiText.PracticeUnranked);
			string cabinetTrack = _chart?.Title ?? string.Empty;
			if (_practiceRun || _assistedRun)
				cabinetTrack += "  ·  " + Text(UiText.PracticeUnranked);
			_menu.SetResults(title, in score, score.Achievement, newRecord, hasPrevious, previousBest,
				cabinetTrack, _chart?.Difficulty, _chart?.Level,
				_settings.MenuStyle == 1 && !_practiceRun ? _coverLoader?.Load(_song?.CoverPath) : null);
			_menu.SetCabinetResultJudgements(_session.Engine?.BuildResultJudgementTable());
			_menu.ShowPanel(UiPanel.Results);
			PlayCabinetFeedback(CabinetCue.Result);
			PlaceAgainstBoard();
		}

		void StopSessionToLibrary()
		{
			CancelResumeCountdown();
			_sessionToken++;
			_clock.Stop();
			inputHub?.Clear();
			_session.Teardown();
			_field.Clear();
			_boardVisual?.ClearCoverArt();
			_hud.SetVisible(false);
			ReleaseClip();
			_chart = null;
			_practiceRun = false;
			_tutorialRun = false;

			_phase.Set(AppPhase.Library);
			RefreshLibraryText();
			_menu.ShowPanel(UiPanel.Library);
			PlaceAgainstBoard();
		}

		void ShowLoadingError(string message)
		{
			_clock.Stop();
			_session.Teardown();
			_field.Clear();
			_boardVisual?.ClearCoverArt();
			_hud.SetVisible(false);

			_phase.Set(AppPhase.Library);
			_menu.SetLoading(message + "\n\n" + Text(UiText.BackCheckSongFolder));
			_menu.ShowPanel(UiPanel.Loading);
			PlaceAgainstBoard();
		}

		void OnJudged(Judgement judgement)
		{
			_judgedThisFrame = true;
			_field.HandleJudgement(in judgement);
			if (_settings.HitSoundsEnabled)
			{
				bool cabinetMode = _settings.MenuStyle == 1;
				_hitSounds?.PlayJudgement(in judgement, _settings.HitSoundVolume, cabinetMode);
				_hitSounds?.PlayTouchFireworks(in judgement, _settings.HitSoundVolume, cabinetMode);
			}

			int sensorId = ResolveNoteSensorId(judgement.NoteId);
			if (sensorId >= 0 && sensorId < BoardLayout.TapCount)
			{
				Color gradeColor = GradePalette.Get(judgement.Flags, judgement.Grade);
				_boardVisual?.TriggerButtonLed(sensorId, gradeColor);
				_cabinet?.TriggerButtonLed(sensorId, gradeColor);
				// Screen mode answers every judged note on the lane it landed in, in its grade
				// colour: a whole-face wash stops meaning anything on a dense chart.
				if (_settings.DisplayMode == 1)
					_boardVisual?.FlashScreenSector(sensorId, gradeColor, judgement.Grade == JudgeGrade.Miss ? 0.28f : 0.70f);
				else
					_boardVisual?.FlashPlaySector(sensorId, gradeColor);
			}

			if ((judgement.Flags & NoteFlags.Break) != 0 && judgement.Grade != JudgeGrade.Miss)
			{
				_cabinet?.TriggerCabinetPulse(GradePalette.Get(judgement.Flags, judgement.Grade), 1.0f);
				_cabinet?.TriggerRingJudgementWave(sensorId >= 0 ? sensorId % BoardLayout.TapCount : 0,
					GradePalette.Get(judgement.Flags, judgement.Grade));
				if (_settings.DisplayMode == 1 && judgement.Grade == JudgeGrade.CriticalPerfect)
					_boardVisual?.SweepScreen(new Color(1f, 0.77f, 0.36f));
			}

			if (_settings.HapticsEnabled && sensorId >= 0 && inputHub != null)
				XrHaptics.PulseJudgement(in judgement, sensorId, inputHub.LeftHeldSensors, inputHub.RightHeldSensors, true);
		}

		void OnNoteEngaged(Judgement judgement)
		{
			_judgedThisFrame = true;
			_field.HandleNoteEngaged(in judgement);
			if (_settings.HitSoundsEnabled)
				_hitSounds?.PlayJudgement(in judgement, _settings.HitSoundVolume, _settings.MenuStyle == 1);

			int sensorId = ResolveNoteSensorId(judgement.NoteId);
			if (sensorId >= 0 && sensorId < BoardLayout.TapCount)
			{
				Color gradeColor = GradePalette.Get(judgement.Flags, judgement.Grade);
				_boardVisual?.TriggerButtonLed(sensorId, gradeColor);
				_cabinet?.TriggerButtonLed(sensorId, gradeColor);
			}

			if (_settings.HapticsEnabled && sensorId >= 0 && inputHub != null)
				XrHaptics.PulseJudgement(in judgement, sensorId, inputHub.LeftHeldSensors, inputHub.RightHeldSensors, true);
		}

		void OnSlideCheckpointAdvanced(int noteId, int checkpointIndex, int totalCheckpoints)
		{
			if (_settings.HitSoundsEnabled)
				_hitSounds?.PlaySlideTick(_settings.HitSoundVolume, _settings.MenuStyle == 1);

			if (_settings.HapticsEnabled && inputHub != null)
			{
				if (inputHub.LeftHeldSensors != 0UL)
					XrHaptics.Pulse(XRNode.LeftHand, 0.16f, 0.014f);
				if (inputHub.RightHeldSensors != 0UL)
					XrHaptics.Pulse(XRNode.RightHand, 0.16f, 0.014f);
			}
		}

		int ResolveNoteSensorId(int noteId)
		{
			if (_chart?.Notes == null || noteId < 0 || noteId >= _chart.Notes.Length)
				return -1;
			return BoardLayout.GetSensorId(_chart.Notes[noteId].Location);
		}

		// ------------------------------------------------------------------ content

#if UNITY_ANDROID && !UNITY_EDITOR
		void OnAndroidOnlineLink(string url)
		{
			const string prefix = "astrodx-import://majdata/";
			if (string.IsNullOrEmpty(url) || !url.StartsWith(prefix, StringComparison.Ordinal)) return;

			if (url.Length != prefix.Length + 36 || !Guid.TryParseExact(url.Substring(prefix.Length), "D", out Guid id))
			{
				SetContentStatus(Text(UiText.InvalidSongLink));
				return;
			}
			EnqueueOnlineSong(id);
		}
#endif

#if UNITY_ANDROID
		void OpenOnlineCatalog()
		{
			if (_phase.Current != AppPhase.Library) return;
			_menu.ShowPanel(UiPanel.OnlineCatalog);
			PlaceAgainstBoard();
		}

		void RequestCatalogSong(Guid id)
		{
			if (_menu.Current == UiPanel.OnlineCatalog)
				EnqueueOnlineSong(id);
		}

		/// <summary>Downloads a shop chart straight from that shop and imports it without the browser.</summary>
		// Downloads a shop chart straight from that shop and imports it without the browser.
		void RequestCommunitySong(OnlineCatalog.Entry entry)
		{
			if (entry == null || entry.Key == null) return;
			if (_downloadingCommunity == entry.Key) return;
			foreach (var queued in _pendingCommunity)
				if (queued.Key == entry.Key) return;
			if (_pendingCommunity.Count >= 8)
			{
				SetOnlineCatalogStatus(Text(UiText.CatalogQueueFull));
				return;
			}
			_pendingCommunity.Enqueue(entry);
			SetOnlineCatalogStatus(Text(UiText.CatalogWaiting));
			Debug.Log("[AstroDX] PICO community download requested: " + entry.Key);
			StartNextCommunityDownload();
		}

		void StartNextCommunityDownload()
		{
			if (_phase.Current != AppPhase.Library || _contentBusy || _pendingCommunity.Count == 0) return;

			var entry = _pendingCommunity.Dequeue();
			_downloadingCommunity = entry.Key;
			_contentBusy = true;
			SetOnlineCatalogStatus(Text(UiText.CatalogDownloading));
			StartBackground(() =>
			{
				try
				{
					CommunityChartDownload.Queue(Path.Combine(_contentRoot, "Inbox", "Online"), entry,
						(stage, received, total) => Post(() => ReportOnlineProgress(stage, received, total)));
					var report = _content.ImportOnlineInbox();
					var index = _content.Scan();
					index.Skins = SkinLoader.WithBuiltInPresets(index.Skins);
					var installed = ContentStorage.InstalledOnlineSongs(index);
					var community = ContentStorage.InstalledCommunitySongs(index);
					Post(() =>
					{
						_downloadingCommunity = null;
						_contentBusy = false;
						_index = index;
						foreach (var diagnostic in report.Diagnostics)
							Debug.LogWarning("[AstroDX] " + diagnostic);
						_menu.SetInstalledOnlineSongs(installed);
						_menu.SetInstalledCommunitySongs(community);
						SetOnlineCatalogStatus(Text(report.Installed.Length > 0
							? UiText.CatalogDownloaded : UiText.CatalogImportFailed));
						RefreshLibraryText();
						if (report.Installed.Length > 0)
						{
							string directory = Path.Combine(_contentRoot, report.Installed[report.Installed.Length - 1]);
							int selected = Array.FindIndex(index.Songs, song => song.Directory == directory);
							if (selected >= 0)
							{
								_menu.SelectSong(selected);
								Debug.Log("[AstroDX] Community import ready: " + index.Songs[selected].Title);
							}
						}
						StartNextCommunityDownload();
					});
				}
				catch (Exception error)
				{
					Post(() =>
					{
						_downloadingCommunity = null;
						_contentBusy = false;
						SetOnlineCatalogStatus(Text(UiText.OnlineImportError, error.Message));
						StartNextCommunityDownload();
					});
				}
			});
		}
		void EnqueueOnlineSong(Guid id)
		{
			if (_downloadingOnlineSong == id || _pendingOnlineSongs.Contains(id)) return;
			if (_pendingOnlineSongs.Count >= 8)
			{
				SetOnlineCatalogStatus(Text(UiText.CatalogQueueFull));
				return;
			}
			_pendingOnlineSongs.Enqueue(id);
			SetOnlineCatalogStatus(Text(UiText.CatalogWaiting));
			Debug.Log("[AstroDX] PICO online import requested: " + id);
		}

		void StartNextAndroidOnlineDownload()
		{
			if (_phase.Current != AppPhase.Library || _contentBusy || _pendingOnlineSongs.Count == 0) return;

			Guid id = _pendingOnlineSongs.Dequeue();
			_downloadingOnlineSong = id;
			_contentBusy = true;
			SetOnlineCatalogStatus(Text(UiText.CatalogDownloading));
			StartBackground(() => BackgroundScan(ContentOperation.ImportOnline, id));
		}

		void SetOnlineCatalogStatus(string status)
		{
			_menu.SetOnlineCatalogStatus(status, _downloadingOnlineSong.HasValue || _pendingOnlineSongs.Count != 0);
			SetContentStatus(status);
		}
#endif

		void ReportOnlineProgress(int stage, long received, long total)
		{
#if UNITY_ANDROID
			_menu.SetOnlineCatalogProgress(stage, received, total);
#endif
		}

#if UNITY_ANDROID || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
		void CheckOnlineInbox()
		{
			if (_contentBusy || _onlineInboxProbePending || _phase.Current != AppPhase.Library ||
			    Time.unscaledTime < _nextOnlineInboxCheck)
				return;

			_nextOnlineInboxCheck = Time.unscaledTime + 2f;
			_onlineInboxProbePending = true;
			var content = _content;
			ThreadPool.QueueUserWorkItem(_ =>
			{
				bool hasPackages = false;
				Exception failure = null;
				try { hasPackages = content.HasOnlinePackages(); }
				catch (Exception error) { failure = error; }

				Post(() =>
				{
					_onlineInboxProbePending = false;
					// A chart or another scan may have started while the disk probe was running.
					// Leave the inbox alone and recheck on the next idle library poll.
					if (!_built || _contentBusy || _phase.Current != AppPhase.Library)
						return;
					if (failure != null)
					{
						SetContentStatus(Text(UiText.OnlineImportError, failure.Message));
						return;
					}
					if (!hasPackages)
						return;

					_contentBusy = true;
					SetContentStatus(Text(UiText.ImportingOnlineCharts));
					StartBackground(() => BackgroundScan(ContentOperation.ImportOnline));
				});
			});
		}
#endif

		void BackgroundScan(ContentOperation operation, Guid? downloadId = null)
		{
			try
			{
				_content.EnsureDirectories();
				var report = operation switch
				{
					ContentOperation.ImportInbox => _content.ImportInbox(),
					ContentOperation.ImportOnline => downloadId.HasValue
						? _content.DownloadOnlineSong(downloadId.Value, (stage, received, total) =>
							Post(() => ReportOnlineProgress(stage, received, total)))
						: _content.ImportOnlineInbox(),
					_ => null
				};
				var index = _content.Scan();
				index.Skins = SkinLoader.WithBuiltInPresets(index.Skins);
#if UNITY_ANDROID
				var installedOnlineSongs = ContentStorage.InstalledOnlineSongs(index);
#endif
				Post(() =>
				{
					_contentBusy = false;
					_index = index;
					_scanStatus = operation switch
					{
						ContentOperation.ImportInbox => DescribeImport(report),
						ContentOperation.ImportOnline => DescribeOnlineImport(report),
						_ => DescribeIndex(index)
					};
					foreach (var diagnostic in report?.Diagnostics ?? Array.Empty<string>())
						Debug.LogWarning("[AstroDX] " + diagnostic);
					foreach (var diagnostic in index.Diagnostics)
						Debug.LogWarning("[AstroDX] " + diagnostic);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
					if (!string.IsNullOrEmpty(_debugSeedWarning))
						_scanStatus += " · " + _debugSeedWarning;
#endif
#if UNITY_ANDROID
					_menu.SetInstalledOnlineSongs(installedOnlineSongs);
					if (downloadId.HasValue)
					{
						_downloadingOnlineSong = null;
						if (report.Installed.Length > 0)
						{
							SetOnlineCatalogStatus(Text(UiText.CatalogDownloaded));
						}
						else
							SetOnlineCatalogStatus(Text(UiText.CatalogImportFailed));
					}
#endif
					RefreshLibraryText();
					if (operation == ContentOperation.ImportOnline && report.Installed.Length > 0)
					{
						string importedDirectory = Path.Combine(_contentRoot, report.Installed[report.Installed.Length - 1]);
						int selected = Array.FindIndex(index.Songs, song => song.Directory == importedDirectory);
						if (selected >= 0)
						{
							_menu.SelectSong(selected);
							Debug.Log("[AstroDX] Online import ready: " + index.Songs[selected].Title);
						}
					}
					ApplySavedSkin();
					RefreshSkinPanel();
				});
			}
			catch (Exception e)
			{
				Post(() =>
				{
					_contentBusy = false;
#if UNITY_ANDROID
					if (downloadId.HasValue)
					{
						_downloadingOnlineSong = null;
						Debug.LogWarning("[AstroDX] PICO online import failed: " + e);
						SetOnlineCatalogStatus(Text(UiText.OnlineImportError, e.Message));
						return;
					}
#endif
					SetContentStatus(Text(operation == ContentOperation.Scan ? UiText.ScanFailed : UiText.ImportFailed, e.Message));
				});
			}
		}

		void ApplySavedSkin()
		{
			if (_index?.Skins == null || string.IsNullOrEmpty(_settings.SelectedSkin))
			{
				_skin.Apply(null);
				ApplySkinToBoard();
				return;
			}

			foreach (var record in _index.Skins)
			{
				if (string.Equals(record.Name, _settings.SelectedSkin, StringComparison.Ordinal))
				{
					_skin.Apply(record);
					ApplySkinToBoard();
					return;
				}
			}

			_skin.Apply(null);
			ApplySkinToBoard();
		}

		void RefreshLibraryText()
		{
			_menu.SetLibrary(_index, _contentRoot, _scanStatus);
		}

		void RefreshSkinPanel()
		{
			var attribution = string.IsNullOrEmpty(_skin.SkinName)
				? Text(UiText.UsingOriginalSkin)
				: Text(UiText.SkinAttribution, _skin.SkinName);

			var diagnostics = _skin.Diagnostics != null && _skin.Diagnostics.Length > 0
				? string.Join("\n", _skin.Diagnostics)
				: string.Empty;

			_menu.SetSkins(_index, _settings.SelectedSkin, attribution, diagnostics);
			_menu.SetSkinPreview(_skin);
		}

		string DescribeIndex(ContentIndex index)
		{
			var diagnostics = index.Diagnostics.Length;
			return diagnostics > 0 ? Text(UiText.LibraryWarnings, diagnostics) : Text(UiText.Ready);
		}

		string DescribeImport(ImportReport report)
		{
			var installed   = report?.Installed?.Length ?? 0;
			var diagnostics = report?.Diagnostics?.Length ?? 0;
			return Text(UiText.ImportedItems, installed) + (diagnostics > 0 ? Text(UiText.ImportWarnings, diagnostics) : "");
		}

		string DescribeOnlineImport(ImportReport report)
		{
			int ready = report.Installed.Length;
			int warnings = report.Diagnostics.Length;
			return Text(UiText.OnlineImportReady, ready)
			       + (warnings > 0 ? Text(UiText.ImportWarnings, warnings) : "");
		}

		string Text(UiText key) => UiLocalization.Get(_settings.Language, key);

		string Text(UiText key, params object[] args) => UiLocalization.Format(_settings.Language, key, args);

		string InputStatusText()
		{
			if (inputHub == null)
				return Text(UiText.InputNotConfigured);

			return Text(UiText.InputStatus, inputHub.Status, inputHub.ContactCount);
		}

		// ------------------------------------------------------------------ placement

		const float DisplayModeSwingSeconds = 0.42f;
		float      _displayChimeAt = float.NegativeInfinity;
		bool       _displayChimePending;
		bool       _displayChimeSilent;

		// ---------------------------------------------------------------- display mode
		// The board pose itself belongs to BoardCalibration, which already owns distance, vertical
		// offset, tilt, radius and the smooth recenter travel. Screen mode is a second target pose
		// inside that owner, not a second writer: this class only flips the mode, mirrors it onto the
		// menu and the playfield furniture, and plays the ready chime when the travel lands.

		/// <summary>Applies the current display mode; animate lets the board swing instead of snapping.</summary>
		void ApplyDisplayMode(bool animate, bool silent = false)
		{
			if (board == null)
				return;

			bool screen = _settings.DisplayMode == 1;
			_boardVisual?.SetScreenMode(screen);

			_displayChimeSilent = silent;
			_displayChimePending = !silent;
			_calibration?.Recenter(animate, animate ? DisplayModeSwingSeconds : -1f);
			if (!animate)
				PlayDisplayChime();
		}

		/// <summary>One "ready" chime per landed swing, and never on startup or a repeat toggle.</summary>
		void PlayDisplayChime()
		{
			if (!_displayChimePending || _displayChimeSilent)
				return;
			_displayChimePending = false;
			if (Time.unscaledTime - _displayChimeAt < 0.35f)
				return;
			_displayChimeAt = Time.unscaledTime;
			_hitSounds?.PlayScreenChime(_settings.ButtonSoundVolume);
		}

		/// <summary>
		///     Maimai-style hardware control while the menu is on the cabinet screen: the outer
		///     buttons page left/right, the bottom button goes back and the top button confirms the
		///     first row of the active list. Direct hand touches on the screen stay the primary input.
		///     Sensor ids are 1..8, one bit each in the pressed mask.
		/// </summary>
		void NavigateArcadeMenu(ulong pressed)
		{
			if (_menu.NavigateCabinetDisc(pressed)) return;
			string panelName = _menu.Current switch
			{
				UiPanel.Library or UiPanel.ArcadeBrowse => "LibraryPanel",
				UiPanel.Difficulty => "DifficultyPanel",
				UiPanel.Skins => "SkinPanel",
				UiPanel.Settings => "SettingsPanel",
				UiPanel.Themes => "ThemePanel",
				UiPanel.DeveloperSettings => "DeveloperPanel",
				UiPanel.OnlineCatalog => "OnlineCatalogPanel",
				_ => null
			};
			if (panelName == null)
				return;
			Transform panel = _menu.Root.Find(panelName);
			if (panel == null)
				return;

			// Left/right outer buttons page the active panel, whichever pager it uses.
			if ((pressed & (1UL << 6)) != 0UL) // sensor 7, left
				ClickFirst(panel, "PrevPage", "SettingsPagePrev-371", "SettingsPageNext-371");
			if ((pressed & (1UL << 2)) != 0UL) // sensor 3, right
				ClickFirst(panel, "NextPage", "SettingsPageNext-371", "SettingsPagePrev-371");
			if ((pressed & (1UL << 4)) != 0UL) // sensor 5, bottom: back
				OnBackRequested();
			if ((pressed & 1UL) != 0UL) // sensor 1, top: confirm the first row of the list
				ClickFirst(panel, "SongRow0", "ThemeRow0", "SkinRow0", "StartButton");
		}

		static void ClickFirst(Transform panel, params string[] names)
		{
			foreach (string name in names)
			{
				Transform found = panel.Find(name);
				if (found == null)
					continue;
				var button = found.GetComponent<UnityEngine.UI.Button>();
				if (button != null && button.interactable && button.gameObject.activeInHierarchy)
				{
					button.onClick.Invoke();
					return;
				}
			}
		}

		/// <summary>
		///     Poses the cabinet, HUD and menu against the current board transform. Skips redundant
		///     UGUI canvas writes while stationary, with zero deadband for slow board rotation.
		/// </summary>
		void PlaceAgainstBoardIfDirty()
		{
			if (board == null)
				return;

			if (!_boardLayoutDirty
			    && board.position == _lastBoardPos
			    && RotationsClose(_lastBoardRot, board.rotation)
			    && board.localScale == _lastBoardScale
			    && Mathf.Approximately(_settings.BoardRadius, _lastBoardRadius))
				return;

			PlaceAgainstBoard();
		}

		static bool RotationsClose(in Quaternion a, in Quaternion b)
		{
			float sign = (a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w) < 0f ? -1f : 1f;
			float dx = a.x - b.x * sign;
			float dy = a.y - b.y * sign;
			float dz = a.z - b.z * sign;
			float dw = a.w - b.w * sign;
			return dx * dx + dy * dy + dz * dz + dw * dw < 1e-10f;
		}

		void PlaceAgainstBoard()
		{
			if (board == null)
				return;

			var radius = Mathf.Max(0.2f, _settings.BoardRadius);

			_cabinet?.Align(board, radius);

			if (_hud != null)
			{
				_hud.Root.position = board.position + board.up * (radius * 1.55f + 0.35f) - board.forward * (radius * 0.65f);
				_hud.Root.rotation = board.rotation;
				_hud.PlacePauseOnBoard(board);
			}

			_menu?.SetSpatialMenu(_settings.MenuStyle == 0);
			_menu?.SetCabinetMenuMode(_settings.MenuStyle == 1);
			if (_settings.MenuStyle == 1)
				_menu?.PlaceCabinetMenu(board, radius, _cabinet);
			else
				_menu?.PlaceOnPanel(board, radius * MenuWidthInPlayfieldRadii);

			_lastBoardPos = board.position;
			_lastBoardRot = board.rotation;
			_lastBoardScale = board.localScale;
			_lastBoardRadius = _settings.BoardRadius;
			_boardLayoutDirty = false;
			if (_coverPreviewVisible) UpdateCoverPreview(force: true);
		}

		/// <summary>Menu width as a multiple of the playfield radius (~0.77 m at the 1:1 cabinet, fitting cleanly inside P1).</summary>
		const float MenuWidthInPlayfieldRadii = 2.4f;


		// ------------------------------------------------------------------ threading

		void StartBackground(Action work)
		{
			var thread = new Thread(() =>
			{
				try
				{
					work();
				}
				catch (Exception e)
				{
					Post(() => Debug.LogError("[AstroDX] background work failed: " + e));
				}
			})
			{
				IsBackground = true,
				Name         = "AstroDX.Content"
			};

			thread.Start();
		}

		void Post(Action action) => _mainThreadQueue.Enqueue(action);

		void DrainMainThreadQueue()
		{
			while (_mainThreadQueue.TryDequeue(out var action))
			{
				try
				{
					action();
				}
				catch (Exception e)
				{
					Debug.LogError("[AstroDX] main-thread task failed: " + e);
				}
			}
		}
	}
}
