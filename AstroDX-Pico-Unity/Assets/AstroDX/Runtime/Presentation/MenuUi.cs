using System;
using System.Collections.Generic;
using Arcade = AstroDX.Runtime.Presentation.ArcadeMenuStyle;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	public enum UiPanel
	{
		None,
		Library,
		Difficulty,
		Skins,
		Settings,
		Pause,
		Results,
		Loading,
		OnlineCatalog,
		Themes,
		/// <summary>Hidden developer page behind the last settings page (wide-window debugging).</summary>
		DeveloperSettings,
		ArcadeBrowse
	}

	/// <summary>
	///     Worldspace UGUI menu styled after maimai/AstroDX:
	///     <list type="bullet">
	///         <item>Persistent top navigation tabs (Songs / Skins / Settings) across main menus.</item>
	///         <item>Unified song list + color-coded maimai difficulty selector + Start button inside Library.</item>
	///         <item>Settings, Skins, Pause, Results and Loading panels.</item>
	///     </list>
	///     Built once; row buttons are reused across pages and updates never allocate per frame.
	/// </summary>
	public sealed class MenuUi
	{
		const int LibraryRows = 6;
		const int ListRows = 7;
		const int MaxInlineDiffs = 5;

		// Library list bands (panel-local Y): toolbar, title, six rows, pager and import rail each
		// own a band, so the last row can never reach into the pager (row 5 ends at y -204, the
		// pager starts at -223) and the import buttons clear the status rail below them.
		const float LibraryToolbarY = 273f;
		const float LibraryTitleY = 224f;
		const float LibraryRowFirstY = 146f;
		const float LibraryRowPitch = 64f;
		const float LibraryPagerY = -250f;
		const float LibraryImportY = -318f;

		/// <summary>Pause board: the HUD canvas at 0.6625 scale, leaving a control card column on the right.</summary>
		const float PauseBoardScale = 0.6625f;
		static readonly Vector2 PauseBoardPosition = new(-140f, 16f);
		static readonly Vector2 PauseBoardSize = new(UiTheme.DesignWidth * PauseBoardScale,
			UiTheme.DesignHeight * PauseBoardScale);
		static readonly Vector2 PauseCardPosition = new(610f, 74f);
		static readonly Vector2 PauseCardSize = new(360f, 480f);

		public readonly Canvas Canvas;
		public readonly Canvas ArcadeDiscCanvas;
		public readonly Canvas ArcadeUpperCanvas;
		const float ArcadeDiscDesign = 900f;
		bool _arcadeMode;
		readonly Button[] _arcadeSongs = new Button[LibraryRows];
		readonly RawImage[] _arcadeCovers = new RawImage[LibraryRows];
		Button _arcadeBack, _arcadeConfirm;
		Button _arcadeStart, _arcadePrev, _arcadeNext;
		Text _arcadeCoin, _arcadeDifficulty, _arcadeUpperTitle, _arcadeUpperSubtitle, _arcadeStepTitle;
		GameObject _arcadeBrowseChrome, _arcadeUtilityChrome;
		GameObject _arcadeSongChrome, _arcadeStepChrome;
		RectTransform _arcadeCarouselTrack;
		RectTransform _arcadeSongLevelRow;
		readonly Text[] _arcadeSongLevelLabels = new Text[6];
		readonly Image[] _arcadeSongLevelPlates = new Image[6];
		RectTransform _upperResultTable;
		RectTransform _upperLive;
		Image _arcadeUpperAccent;
		RawImage _upperLiveJacket;
		Text _upperLiveChart, _upperLiveDifficulty, _upperLiveLevel, _upperLiveScore, _upperLiveDx;
		Image _upperLiveDifficultyBand, _upperLiveLevelChip;
		bool _cabinetLiveShown, _cabinetUpperAdditive;
		Text _cabinetUpperModeLabel, _cabinetSensorGuideLabel;
		bool _cabinetSensorGuide;
		public Action CabinetSensorGuideToggle;
		public Action CabinetUpperModeToggle, CabinetCenterModeCycle;
		Text _cabinetCenterModeLabel;
		CabinetCenterMode _cabinetCenterMode;
		int _upperLiveScoreBasis = -1, _upperLiveDxValue = -1, _upperLiveDxMax = -1;
		readonly Text[] _upperResultCells = new Text[25];
		readonly List<(Image Panel, Color PanelColor, RawImage Backdrop, Image Header, Color HeaderColor, Image Rule, Color RuleColor)> _cabinetFrames = new();
		RectTransform _arcadeCategoryRail, _arcadeSongRail, _arcadeChartRail, _arcadeOptionRail;
		readonly Button[] _arcadeCharts = new Button[3];
		enum CabinetStep { Category, Song, Difficulty, Options }
		CabinetStep _cabinetStep;
		static readonly Color CnSky = new(0.05f, 0.65f, 0.94f);
		static readonly Color CnOrange = new(1f, 0.48f, 0.06f);
		static readonly Color CnBlue = new(0.03f, 0.42f, 0.78f);
		public readonly Canvas ConsoleCanvas;
		public readonly RectTransform Root;

		readonly RectTransform _library;
		readonly RectTransform _difficulty;
		readonly RectTransform _skins;
		readonly RectTransform _settings;
		readonly RectTransform _pause;
		readonly RectTransform _results;
		readonly RectTransform _loading;
		readonly RectTransform _themes;
		readonly RectTransform _developer;
		const int ThemeCardsPerPage = 6;
		readonly Button[] _themeCards = new Button[ThemeCardsPerPage];
		readonly RectTransform[] _themeCardSurfaces = new RectTransform[ThemeCardsPerPage];
		readonly RawImage[] _themePreviewImages = new RawImage[ThemeCardsPerPage];
		int _themePageIndex;
		int _themePageCount;
		Button _themePrevButton;
		Button _themeNextButton;
		Text _themePageLabel;
		readonly Text _themeStatus;

		// Pause placement editor (see BuildPauseEditor).
		RectTransform _pauseEditor;
		RectTransform _pauseMarker;
		PausePlacementSurface _pauseSurface;
		PausePlacementSlider _pauseHorizontal;
		PausePlacementSlider _pauseVertical;
		Text _pauseHorizontalValue;
		Text _pauseVerticalValue;
		readonly Button[] _pausePresetCells = new Button[PausePlacement.Presets.Length];
		readonly Image[] _pausePresetBars = new Image[PausePlacement.Presets.Length];
#if UNITY_ANDROID
		readonly RectTransform _onlineCatalog;
		readonly OnlineCatalogPanel _onlineCatalogPanel;
#endif

		readonly UiTextBindings _labels = new();
		readonly Text _libraryStatus;
		readonly Text _libraryPage;
		readonly Button _previousSongPage;
		readonly Button _nextSongPage;
		readonly Button[] _songRows = new Button[LibraryRows];
		readonly Text[] _songTitles = new Text[LibraryRows];
		readonly Text[] _songArtists = new Text[LibraryRows];
		readonly Image[] _songMarkers = new Image[LibraryRows];

		// Local library browse filters sharing ChartBrowseQuery with the online shop; the order
		// list holds filtered song indices that address the original library array.
		readonly ChartBrowseQuery _query = new();
		readonly List<int> _libraryOrder = new();
		// Source chart indices of the selected song that the difficulty subset shows, in order.
		readonly List<int> _diffOrder = new();
		readonly Button _difficultyFilter;
		readonly Button _levelFilter;
		readonly Button _sortFilter;
		readonly Text[] _filterLabels;

		// Inline maimai track/difficulty card inside LibraryPanel.
		readonly RawImage _cardCover;
		readonly RawImage[] _songCovers = new RawImage[LibraryRows];
		readonly Text _cardTitle;
		readonly Text _cardArtist;
		readonly Text _cardDesigner;
		readonly Button[] _inlineDiffButtons = new Button[MaxInlineDiffs];
		readonly Text[] _inlineDiffLevels = new Text[MaxInlineDiffs];
		readonly Button _previousDiffPage;
		readonly Button _nextDiffPage;
		readonly Text _difficultyPage;
		readonly Button _startButton;
		readonly Text _startSummary;
		CoverArtLoader _coverLoader;
		ScoreRecords  _records;
		// Official dynamics: the track-card vinyl disc spins on its own pivot while the results
		// achievement counts up. One shared angle keeps the song and the difficulty card in step.
		RectTransform _trackDisc;
		float _discSpinAngle;
		float _resultsCountUpElapsed;
		double _resultsAchievementTarget;
		bool _resultsCountUpQueued;
		// Each row is the five controls that visually belong together; the pager moves and
		// shows/hides the whole group, so no orphan label or stepper is ever left behind.
		readonly System.Collections.Generic.List<(int Page, RectTransform[] Parts)> _settingRowsLeft = new();
		readonly System.Collections.Generic.List<(int Page, RectTransform[] Parts)> _settingRowsRight = new();
		int _settingsPage;

		readonly Text _difficultyTitle;
		readonly Button[] _difficultyRows = new Button[ListRows];

		readonly Text _skinAttribution;
		readonly Text _skinDiagnostics;
		readonly Button[] _skinRows = new Button[ListRows];

		readonly Dictionary<UiText, Text> _settingValues = new();
		// The same value can be shown on two panels (the wide window lives on the settings card
		// and on the developer page); aliases all refresh together instead of overwriting.
		readonly System.Collections.Generic.List<(UiText Key, Text Label)> _settingValueAliases = new();
		readonly Text _settingsStatus;
		// Active dropdown panel (only one open at a time); closed on page flip or panel switch.
		RectTransform _activeDropdown;
		readonly Dictionary<UiText, RectTransform> _dropdownPanels = new();
		readonly Dictionary<UiText, (Func<int, string> Getter, Text[] Labels)> _dropdownOptions = new();

		readonly Text _resultsTitle;
		readonly Text _resultsRank;
		readonly Text _resultsAchievement;
		readonly Text _resultsClear;
		Transform _clearBadge;
		float _clearBadgePopT = 1f;
		readonly Text _resultsDx;
		readonly Text[] _resultsStarLabels = new Text[5];
		readonly Text _resultsCounts;
		readonly Text _resultsTiming;
		readonly Text _resultsRecord;
		readonly Text _resultsBest;

		readonly Text _loadingLabel;
		GameObject _cabinetLoadingArt;
		GameObject _cabinetUpperLoadingArt;
		bool _cabinetLoadingTransition;
		RectTransform _quickNav;
		RectTransform _quickLibrary, _quickSettings;
		Button _quickPrevSong, _quickNextSong, _quickStart;
		Text _quickCoinLabel;
		bool _spatialMenu;

		// Play/results motion (armed by ShowPanel, advanced from TickMenuAnimations): the result
		// card slides up and fades in, the rank medallion stamps down onto it, and the loading
		// label breathes while the loading panel is up.
		RectTransform _resultsCard;
		CanvasGroup _resultsCardGroup;
		Vector2 _resultsCardRestPosition;
		RectTransform _rankDisc;
		bool _resultsEntryActive;
		float _resultsEntryElapsed;
		bool _rankStampActive;
		float _rankStampElapsed;
		float _loadingBreathElapsed;

		// Callbacks (assigned by the app).
		public Action<int> SongSelected;
		public Action<int> DifficultySelected;
		public Action<int, int> StartChartRequested;
		public Action<int> SkinSelected;      // -1 = procedural
		public Action<int> SongPageChanged;
		public Action LibraryRequested;
		public Action ImportRequested;
		public Action RefreshRequested;
		public Action OnlineImportRequested;
#if UNITY_ANDROID
		public Action<Guid> OnlineSongRequested;
		/// <summary>Raised when a shop chart with a direct download plan is requested.</summary>
		internal Action<OnlineCatalog.Entry> CommunitySongRequested;
#endif
		public Action SettingsRequested;
		public Action SkinsRequested;
		public Action BackRequested;
		public Action ResumeRequested;
		public Action RetryRequested;
		public Action RecenterRequested;
		public Action<double> TimingOffsetDelta;
		public Action<float> NoteSpeedDelta;
		public Action<float> TouchSpeedDelta;
		public Action<float> MusicVolumeDelta;
		public Action<float> HitSoundVolumeDelta;
		public Action<float> BackgroundDimDelta;
		public Action<float> BoardRadiusDelta;
		public Action<float> BoardDistanceDelta;
		public Action<float> BoardVerticalDelta;
		public Action<float> CabinetLightDelta;
		public Action<int> ControllerModeCycle;
		public Action HapticsToggle;
		public Action CenterDisplayToggle;
		public Action SnapTurnToggle;
		public Action<float> MenuSensitivityDelta;
		public Action<int> NoteMotionCycle;
		public Action<int> DisplayModeCycle;
		public Action ReducedEffectsToggle;
		public Action<int> WideWindowCycle;
		public Action JudgementTestRequested;
		public Action TutorialRequested;
		public Action<CabinetCue> CabinetFeedback;
		public Action<int> GameplayDeviceSelected;
		public Action ThemesRequested;
		public Action<int> ThemeSelected;
		public Action<int> CabinetThemeCycle;
		public Action<int> GraphicsQualityCycle;
		public Action<float> RenderScaleDelta;
		public Action<int> MsaaCycle;
		public Action<int> FoveationCycle;
		public Action<int> LanguageCycle;
		public Action<float> ButtonSoundVolumeDelta;
		public Action MirrorRightToggle;
		public Action<int> MenuStyleCycle;
		public Action<float> CoverArtOpacityChanged;
		public Action CoverArtOpacityCommitted;
		public Action<float> BoardRadiusChanged;
		PausePlacementSlider _coverOpacityTrack;
		InputField _radiusInput;
		public bool ShowsCoverPreview => Current == UiPanel.Settings && _settingsPage == 4 &&
			!_pauseEditor.gameObject.activeSelf;
		public Action<int> MenuPaletteCycle;

		ContentIndex _libraryIndex;
		int _songPage;
		int _songCount;
		int _selectedSongIndex = -1;
		int _selectedDiffIndex = 0;
		int _skinPage;
		int _skinCount;
		string _selectedSkin = string.Empty;
		ContentIndex _skinIndex;
		SongRecord _difficultySong;
		AstroDXSettings _settingsValues;
		string _contentRoot;
		string _scanStatus;
		string _libraryStatusOverride;
		ScoreSnapshot? _lastScore;
		double _lastAchievement;
		bool _hasLoadingMessage;

		public MenuUi(Transform parent, Camera camera)
		{
			var canvasGo = new GameObject("AstroDXUi", typeof(RectTransform));
			Canvas = canvasGo.AddComponent<Canvas>();
			Canvas.renderMode = RenderMode.WorldSpace;
			Canvas.worldCamera = camera;
			Canvas.sortingOrder = 100;

			var scaler = canvasGo.AddComponent<CanvasScaler>();
			scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
			scaler.scaleFactor = 1f;

			canvasGo.AddComponent<GraphicRaycaster>();

			Root = (RectTransform)canvasGo.transform;
			Root.SetParent(parent, false);
			Root.sizeDelta  = new Vector2(UiTheme.DesignWidth, UiTheme.DesignHeight);
			Root.localScale = Vector3.one * UiTheme.WorldScale;

			_library    = BuildLibrary(out _libraryStatus, out _libraryPage, out _previousSongPage, out _nextSongPage,
				out _cardCover, out _cardTitle, out _cardArtist,
				out _cardDesigner, out _previousDiffPage, out _nextDiffPage, out _difficultyPage, out _startButton, out _startSummary,
				out _difficultyFilter, out _levelFilter, out _sortFilter, out _filterLabels);
			_difficulty = BuildDifficulty(out _difficultyTitle);
			_skins      = BuildSkins(out _skinAttribution, out _skinDiagnostics);
			_settings   = BuildSettings(out _settingsStatus);
			_pause      = BuildPause();
			_results    = BuildResults(out _resultsTitle, out _resultsRank, out _resultsAchievement, out _resultsClear,
				out _resultsDx, out _resultsCounts, out _resultsTiming, out _resultsRecord, out _resultsBest);
			_loading    = BuildLoading(out _loadingLabel);
			_themes     = BuildThemes(out _themeStatus);
			_developer  = BuildDeveloperSettings();
#if UNITY_ANDROID
			_onlineCatalog = BuildBase("OnlineCatalogPanel");
			_onlineCatalogPanel = new OnlineCatalogPanel(_onlineCatalog, _labels,
				id => OnlineSongRequested?.Invoke(id), entry => CommunitySongRequested?.Invoke(entry),
				() => BackRequested?.Invoke());
			// The shop's source menu, sort dropdown and search bar share the menu's popup-open motion.
			_onlineCatalogPanel.PopupOpened = AnimatePopupOpen;
#endif

			// A separate canvas is essential: direct touch and ray hit tests use its own
			// plane rather than projecting the angled controls onto the main menu.
			_quickNav = Arcade.Panel(Root, "QuickNav", Arcade.Ink, new Vector2(1340f, 238f),
				new Vector2(0f, -580f)).rectTransform;
			_quickNav.localPosition = new Vector3(0f, -580f, -155f);
			_quickNav.localRotation = Quaternion.Euler(54f, 0f, 0f);
			ConsoleCanvas = _quickNav.gameObject.AddComponent<Canvas>();
			ConsoleCanvas.overrideSorting = true;
			ConsoleCanvas.worldCamera = camera;
			ConsoleCanvas.sortingOrder = Canvas.sortingOrder + 1;
			_quickNav.gameObject.AddComponent<GraphicRaycaster>();

			Button QuickCell(Transform parent, string name, UiText label, float x, Action action) =>
				Button(parent, name, label, new Vector2(300f, 88f), new Vector2(x, 0f), action, 34);

			RectTransform QuickRow(string name, float y)
			{
				var row = UiBuilder.CreateRect(_quickNav, name);
				row.anchoredPosition = new Vector2(0f, y);
				return row;
			}

			var nav = QuickRow("Navigation", 58f);
			QuickCell(nav, "QuickSongs", UiText.Songs, -495f, () => LibraryRequested?.Invoke());
			QuickCell(nav, "QuickSkins", UiText.Skins, -165f, () => SkinsRequested?.Invoke());
			QuickCell(nav, "QuickSettings", UiText.Settings, 165f, () => SettingsRequested?.Invoke());
			QuickCell(nav, "QuickBack", UiText.Back, 495f, () => BackRequested?.Invoke());

			_quickLibrary = QuickRow("LibraryActions", -52f);
			_quickPrevSong = QuickCell(_quickLibrary, "Previous", UiText.Previous, -495f, () => ChangeSongPage(-1));
			_quickNextSong = QuickCell(_quickLibrary, "Next", UiText.Next, -165f, () => ChangeSongPage(1));
			var coin = Arcade.Button(_quickLibrary, "InsertCoin", "", new Vector2(300f, 88f),
				new Vector2(165f, 0f), InsertCoin, 28);
			_quickCoinLabel = coin.transform.Find("Label").GetComponent<Text>();
			_quickStart = QuickCell(_quickLibrary, "Start", UiText.Start, 495f, OnStartClicked);
			Arcade.Paint(_quickStart, Arcade.Yellow, Arcade.Ink);
			RefreshCoinLabels();

			_quickSettings = QuickRow("SettingsActions", -52f);
			BuildCategoryButtons(_quickSettings, _quickCategoryButtons, 0f, 258f, 240f, 88f);

			_quickNav.gameObject.SetActive(false);
			ArcadeDiscCanvas = BuildArcadeDisc(parent, camera);
			ArcadeUpperCanvas = BuildArcadeUpper(parent, camera);
			_labels.ApplyFont(ArcadeDiscCanvas.transform);
			_labels.ApplyFont(ArcadeUpperCanvas.transform);

			_labels.ApplyFont(Root);
			RefreshLibraryRows();
			RefreshSelectedCard();
			ShowPanel(UiPanel.None);
		}

		Canvas CreateArcadeCanvas(Transform parent, Camera camera, string name, Vector2 size, int order, bool interactive)
		{
			var rect = UiBuilder.CreateRect(parent, name);
			rect.sizeDelta = size;
			var canvas = rect.gameObject.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.WorldSpace;
			canvas.worldCamera = camera;
			canvas.sortingOrder = order;
			if (interactive) rect.gameObject.AddComponent<GraphicRaycaster>();
			return canvas;
		}

		Canvas BuildArcadeDisc(Transform parent, Camera camera)
		{
			var canvas = CreateArcadeCanvas(parent, camera, "ArcadeDiscMenu", Vector2.one * ArcadeDiscDesign, 99, true);
			var root = canvas.transform;
			Arcade.Circle(root, "Rim", new Color(0.83f, 0.95f, 0.99f), 900f, Vector2.zero);
			Arcade.Circle(root, "RoundScreen", CnSky, 871f, Vector2.zero);
			var browseChrome = UiBuilder.CreateRect(root, "BrowseChrome");
			_arcadeBrowseChrome = browseChrome.gameObject;
			var stepChrome = UiBuilder.CreateRect(browseChrome, "StepChrome");
			_arcadeStepChrome = stepChrome.gameObject;
			Arcade.Circle(stepChrome, "InnerTrack", CnOrange, 635f, Vector2.zero);
			Arcade.Circle(stepChrome, "InnerFill", CnSky, 573f, Vector2.zero);
			Arcade.Circle(stepChrome, "Header", CnOrange, 167f, new Vector2(0f, 301f));

			// The song carousel has pale upper artwork, a horizontal purple
			// divider and a lavender lower arc. The other steps keep their own art.
			var songChrome = UiBuilder.CreateRect(browseChrome, "SongChrome");
			_arcadeSongChrome = songChrome.gameObject;
			Arcade.Circle(songChrome, "PastelFace", new Color(0.82f, 0.96f, 0.94f), 860f, Vector2.zero);
			var horizon = UiBuilder.CreateRect(songChrome, "RainbowHorizon");
			horizon.sizeDelta = new Vector2(864f, 540f);
			horizon.anchoredPosition = new Vector2(0f, -160f);
			var horizonImage = horizon.gameObject.AddComponent<RawImage>();
			horizonImage.texture = Arcade.CabinetSongHorizon();
			horizonImage.raycastTarget = false;
			Arcade.Circle(songChrome, "LowerArc", new Color(0.61f, 0.37f, 0.86f), 573f, new Vector2(0f, -81f));
			Arcade.Circle(songChrome, "ArcFill", new Color(0.94f, 0.89f, 0.97f), 497f, new Vector2(0f, -68f));
			var sky = UiBuilder.CreateRect(songChrome, "PastelSky");
			sky.sizeDelta = new Vector2(864f, 340f);
			sky.anchoredPosition = new Vector2(0f, 270f);
			var skyImage = sky.gameObject.AddComponent<RawImage>();
			skyImage.texture = Arcade.CabinetSongSky();
			skyImage.raycastTarget = false;
			Arcade.Panel(songChrome, "TitleBand", new Color(0.30f, 0.21f, 0.62f),
				new Vector2(782f, 51f), new Vector2(0f, 129f)).raycastTarget = false;
			_arcadeSongChrome.SetActive(false);

			// Utility pages use their own circular shell, not the carousel's track and step badge.
			var utility = UiBuilder.CreateRect(root, "UtilityChrome");
			_arcadeUtilityChrome = utility.gameObject;
			Arcade.Circle(utility, "UtilityTrack", new Color(0.30f, 0.82f, 1f), 832f, Vector2.zero);
			Arcade.Circle(utility, "UtilityFace", new Color(0.05f, 0.29f, 0.60f), 808f, Vector2.zero);
			for (int i = 0; i < 8; i++)
			{
				float angle = 45f * i;
				var offset = Quaternion.Euler(0f, 0f, angle) * Vector3.up * 407f;
				var mark = Arcade.Panel(utility, "LaneMark" + i, CnOrange, new Vector2(32f, 9f), offset);
				mark.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
				mark.raycastTarget = false;
			}
			_arcadeStepTitle = Arcade.Display(root, "StepTitle", "", 34, TextAnchor.MiddleCenter,
				new Vector2(362f, 56f), new Vector2(0f, 303f), Color.white, 24);
			_arcadeCarouselTrack = Arcade.Panel(root, "CarouselTrack", new Color(0.86f, 0.96f, 1f),
				new Vector2(706f, 236f), Vector2.zero).rectTransform;

			_arcadeCategoryRail = UiBuilder.CreateRect(root, "Categories");
			_arcadeSongRail = UiBuilder.CreateRect(root, "Songs");
			_arcadeChartRail = UiBuilder.CreateRect(root, "Charts");
			_arcadeOptionRail = UiBuilder.CreateRect(root, "Options");

			UiText[] categories = { UiText.FilterAll, UiText.SortTitle, UiText.LevelFilter };
			for (int i = 0; i < categories.Length; i++)
			{
				int slot = i;
				var folder = Button(_arcadeCategoryRail, "Folder" + i, categories[i], new Vector2(184f, 153f),
					new Vector2((i - 1) * 205f, 0f), () => ChooseCabinetCategory(slot), 30);
				Arcade.Paint(folder, CnBlue, Color.white);
			}
			for (int i = 0; i < _arcadeSongs.Length; i++)
			{
				int slot = i;
				_arcadeSongs[i] = Arcade.Button(_arcadeSongRail, "ArcadeSong" + i, "", new Vector2(116f, 196f),
					Vector2.zero, () => ChooseCabinetSong(slot), 19);
				var card = _arcadeSongs[i].transform;
				var label = card.Find("Label").GetComponent<Text>();
				label.resizeTextMinSize = 11;
				var captionPlate = Arcade.Panel(card, "CaptionPlate", new Color(0.10f, 0.14f, 0.38f),
					new Vector2(100f, 38f), new Vector2(0f, -62f));
				captionPlate.sprite = null;
				captionPlate.type = Image.Type.Simple;
				captionPlate.transform.SetAsFirstSibling();
				_arcadeCovers[i] = CreateRowCover(card, 0f);
				label.transform.SetAsLastSibling();
			}
			// The jacket's lower strip lists available chart levels in their difficulty colors.
			_arcadeSongLevelRow = UiBuilder.CreateRect(_arcadeSongs[2].transform, "LevelStrip");
			_arcadeSongLevelRow.anchoredPosition = new Vector2(0f, -103f);
			for (int i = 0; i < _arcadeSongLevelLabels.Length; i++)
			{
				var plate = Arcade.Panel(_arcadeSongLevelRow, "LevelPlate" + i, Arcade.Ink,
					new Vector2(26f, 24f), Vector2.zero);
				plate.raycastTarget = false;
				_arcadeSongLevelPlates[i] = plate;
				_arcadeSongLevelLabels[i] = Arcade.Display(plate.transform, "Level", "", 15,
					TextAnchor.MiddleCenter, new Vector2(24f, 22f), Vector2.zero, Color.white, 10);
			}
			for (int i = 0; i < _arcadeCharts.Length; i++)
			{
				int offset = i - 1;
				_arcadeCharts[i] = Arcade.Button(_arcadeChartRail, "Chart" + i, "", new Vector2(184f, 166f),
					new Vector2(offset * 199f, 0f), () =>
					{
						if (offset != 0) MoveCabinetDifficulty(offset);
						SetCabinetStep(CabinetStep.Options);
						CabinetFeedback?.Invoke(CabinetCue.Confirm);
					}, 33);
			}
			Button(_arcadeOptionRail, "ArcadeSettings", UiText.Settings, new Vector2(190f, 110f),
				new Vector2(-212f, 0f), () => SettingsRequested?.Invoke(), 29);
			var coin = Arcade.Button(_arcadeOptionRail, "InsertCoin", "", new Vector2(190f, 110f),
				Vector2.zero, InsertCoin, 26);
			_arcadeCoin = coin.transform.Find("Label").GetComponent<Text>();
			_arcadeStart = Button(_arcadeOptionRail, "Start", UiText.Start, new Vector2(190f, 110f),
				new Vector2(212f, 0f), OnStartClicked, 35);
			Arcade.Paint(_arcadeStart, new Color(0.27f, 0.73f, 0.17f), Color.white);
			var upperMode = Arcade.Button(_arcadeOptionRail, "UpperAchievementMode", "", new Vector2(258f, 44f),
				new Vector2(-138f, -108f), () => CabinetUpperModeToggle?.Invoke(), 22);
			_cabinetUpperModeLabel = upperMode.transform.Find("Label").GetComponent<Text>();
			_cabinetUpperModeLabel.text = _labels.Get(UiText.UpperSubtractive);

			var centerMode = Arcade.Button(_arcadeOptionRail, "CenterDisplayMode", "", new Vector2(258f, 44f),
				new Vector2(138f, -108f), () => CabinetCenterModeCycle?.Invoke(), 21);
			_cabinetCenterModeLabel = centerMode.transform.Find("Label").GetComponent<Text>();
			var guide = Arcade.Button(_arcadeOptionRail, "SensorGuide", "", new Vector2(244f, 41f),
				new Vector2(0f, 92f), () => CabinetSensorGuideToggle?.Invoke(), 22);
			_cabinetSensorGuideLabel = guide.transform.Find("Label").GetComponent<Text>();
			SetCabinetSensorGuide(false);
			SetCabinetCenterMode(CabinetCenterMode.ComboAndType2);

			_arcadePrev = Arcade.Button(root, "Previous", "◀", new Vector2(75f, 62f), new Vector2(-300f, -135f),
				() => MoveCabinetSelection(-1), 31);
			_arcadeNext = Arcade.Button(root, "Next", "▶", new Vector2(75f, 62f), new Vector2(300f, -135f),
				() => MoveCabinetSelection(1), 31);
			Arcade.Paint(_arcadePrev, Color.white, CnBlue);
			Arcade.Paint(_arcadeNext, Color.white, CnBlue);
			_arcadeDifficulty = Arcade.Display(root, "Selection", "", 29, TextAnchor.MiddleCenter,
				new Vector2(430f, 49f), new Vector2(0f, -182f), Color.white, 22);
			_arcadeBack = Button(root, "Back", UiText.Back, new Vector2(164f, 56f), new Vector2(-110f, -310f),
				BackCabinetStep, 30);
			Arcade.Paint(_arcadeBack, CnBlue, Color.white);
			_arcadeConfirm = Button(root, "Confirm", UiText.Confirm, new Vector2(164f, 56f), new Vector2(110f, -310f),
				ConfirmCabinetStep, 30);
			Arcade.Paint(_arcadeConfirm, CnOrange, Color.white);
			Button(root, "Browse", UiText.OnlineImport, new Vector2(168f, 45f), new Vector2(0f, 214f),
				() => OnlineImportRequested?.Invoke(), 23);
			Button(root, "ArcadeSkins", UiText.Skins, new Vector2(136f, 44f), new Vector2(-165f, 214f),
				() => SkinsRequested?.Invoke(), 23);
			Button(root, "SettingsShortcut", UiText.Settings, new Vector2(136f, 44f), new Vector2(165f, 214f),
				() => SettingsRequested?.Invoke(), 23);
			return canvas;
		}

		Canvas BuildArcadeUpper(Transform parent, Camera camera)
		{
			var canvas = CreateArcadeCanvas(parent, camera, "ArcadeUpperDisplay", new Vector2(840f, 320f), 101, false);
			var root = canvas.transform;
			Arcade.Panel(root, "Glass", Arcade.Ink, new Vector2(840f, 320f), Vector2.zero);
			_arcadeUpperAccent = Arcade.Panel(root, "Accent", Arcade.Cyan, new Vector2(794f, 11f), new Vector2(0f, 128f));
			_arcadeUpperTitle = Arcade.Display(root, "TrackTitle", "", 69, TextAnchor.MiddleCenter,
				new Vector2(792f, 125f), new Vector2(0f, 24f), Arcade.White, 32);
			_arcadeUpperSubtitle = Arcade.Display(root, "Details", "", 39, TextAnchor.MiddleCenter,
				new Vector2(790f, 70f), new Vector2(0f, -84f), Arcade.Cyan, 22);
			_cabinetUpperLoadingArt = BuildCabinetUpperLoading(root).gameObject;
			_cabinetUpperLoadingArt.SetActive(false);
			_upperResultTable = UiBuilder.CreateRect(root, "ResultJudgementTable");
			void TableBlock(string name, Color tint, Vector2 size, Vector2 position)
			{
				var block = Arcade.Panel(_upperResultTable, name, tint, size, position);
				block.sprite = null;
				block.type = Image.Type.Simple;
			}

			TableBlock("Grid", new Color(0.31f, 0.64f, 0.85f), new Vector2(804f, 283f), Vector2.zero);
			string[] rows = { "TAP", "HOLD", "SLIDE", "TOUCH", "BREAK" };
			string[] columns = { "CRITICAL", "PERFECT", "GREAT", "GOOD", "MISS" };
			Color[] colors = { new(1f, 0.77f, 0.28f), new(1f, 0.89f, 0.49f), new(1f, 0.72f, 0.87f),
				new(0.68f, 0.89f, 0.58f), new(0.82f, 0.87f, 0.91f) };
			Color[] countInk = { new(0.67f, 0.37f, 0.06f), new(0.55f, 0.37f, 0.09f),
				new(0.66f, 0.22f, 0.44f), new(0.25f, 0.46f, 0.19f), new(0.29f, 0.38f, 0.47f) };
			for (int grade = 0; grade < columns.Length; grade++)
			{
				float x = -201f + 132f * grade;
				TableBlock("Grade" + grade, colors[grade], new Vector2(130f, 43f), new Vector2(x, 112f));
				Arcade.Display(_upperResultTable, "GradeLabel" + grade, columns[grade], 23, TextAnchor.MiddleCenter,
					new Vector2(123f, 37f), new Vector2(x, 112f), Arcade.Ink, 15);
			}
			for (int row = 0; row < rows.Length; row++)
			{
				float y = 66f - 45f * row;
				TableBlock("TypePlate" + row, new Color(0.15f, 0.33f, 0.62f),
					new Vector2(130f, 43f), new Vector2(-333f, y));
				Arcade.Display(_upperResultTable, "Type" + row, rows[row], 23, TextAnchor.MiddleCenter,
					new Vector2(128f, 41f), new Vector2(-333f, y), Color.white, 16);
				for (int grade = 0; grade < columns.Length; grade++)
				{
					int cell = row * 5 + grade;
					var point = new Vector2(-201f + 132f * grade, y);
					TableBlock("Cell" + cell, row % 2 == 0 ? new Color(0.96f, 0.99f, 1f) : new Color(0.91f, 0.97f, 1f),
						new Vector2(130f, 43f), point);
					_upperResultCells[cell] = Arcade.Display(_upperResultTable, "Count" + cell, "—", 27,
						TextAnchor.MiddleCenter, new Vector2(122f, 39f), point, countInk[grade], 16);
				}
			}
			_upperResultTable.gameObject.SetActive(false);
			_upperLive = UiBuilder.CreateRect(root, "LiveScore");
			var strip = new Color(0.29f, 0.25f, 0.58f);
			var inset = new Color(0.055f, 0.15f, 0.36f);
			Arcade.Panel(_upperLive, "JacketFrame", new Color(0.86f, 0.75f, 0.99f),
				new Vector2(227f, 227f), new Vector2(-287f, -10f));
			_upperLiveJacket = CreateRowCover(_upperLive, -287f);
			_upperLiveJacket.rectTransform.anchoredPosition = new Vector2(-287f, -10f);
			_upperLiveJacket.rectTransform.sizeDelta = Vector2.one * 205f;
			_upperLiveDifficultyBand = Arcade.Panel(_upperLive, "DifficultyBand", strip,
				new Vector2(547f, 58f), new Vector2(124f, 104f));
			_upperLiveLevelChip = Arcade.Panel(_upperLive, "LevelChip", Color.white,
				new Vector2(115f, 48f), new Vector2(333f, 104f));
			Arcade.Panel(_upperLive, "TrackBand", inset, new Vector2(547f, 51f), new Vector2(124f, 41f));
			Arcade.Panel(_upperLive, "ScoreWell", inset, new Vector2(547f, 115f), new Vector2(124f, -52f));
			_upperLiveDifficulty = Arcade.Display(_upperLive, "Difficulty", "", 37, TextAnchor.MiddleLeft,
				new Vector2(400f, 52f), new Vector2(63f, 104f), Color.white, 24);
			_upperLiveLevel = Arcade.Display(_upperLive, "Level", "", 40, TextAnchor.MiddleCenter,
				new Vector2(106f, 48f), new Vector2(333f, 104f), Arcade.Ink, 24);
			_upperLiveChart = Arcade.Display(_upperLive, "Track", "", 32, TextAnchor.MiddleCenter,
				new Vector2(523f, 47f), new Vector2(124f, 41f), Color.white, 19);
			_upperLiveScore = Arcade.Display(_upperLive, "Percentage", "", 78, TextAnchor.MiddleRight,
				new Vector2(417f, 101f), new Vector2(97f, -50f), new Color(1f, 0.76f, 0.27f), 48);
			var percent = Arcade.Display(_upperLive, "PercentSign", "%", 48, TextAnchor.MiddleLeft,
				new Vector2(61f, 80f), new Vector2(338f, -59f), _upperLiveScore.color, 33);
			foreach (var label in new[] { _upperLiveScore, percent })
			{
				var scoreStroke = label.gameObject.AddComponent<Outline>();
				scoreStroke.effectColor = new Color(0.52f, 0.22f, 0.09f);
				scoreStroke.effectDistance = new Vector2(2f, -2f);
			}
			_upperLiveDx = Arcade.Display(_upperLive, "DxScore", "", 36, TextAnchor.MiddleCenter,
				new Vector2(518f, 40f), new Vector2(124f, -133f), new Color(0.54f, 0.92f, 1f), 16);
			_upperLive.gameObject.SetActive(false);
			return canvas;
		}

		public void ShowCabinetLiveScore(string title, string difficulty, string level, in ScoreSnapshot score, Texture2D jacket = null)
		{
			SetRowCover(_upperLiveJacket, jacket);
			_upperLiveChart.text = title;
			_upperLiveDifficulty.text = UiLocalization.DifficultyName(_labels.Language, difficulty);
			_upperLiveLevel.text = string.IsNullOrWhiteSpace(level) ? "—" : level;
			var accent = DifficultyAccent(DifficultyIndex(difficulty));
			_upperLiveDifficultyBand.color = Color.Lerp(accent, Arcade.Ink, 0.23f);
			_upperLiveLevelChip.color = Color.Lerp(accent, Color.white, 0.71f);
			_cabinetLiveShown = true;
			UpdateCabinetLiveScore(in score);
			UpdateArcadeCanvasVisibility();
		}

		static int DifficultyIndex(string difficulty) => (difficulty ?? "").ToUpperInvariant() switch
		{
			"EASY" => 1, "BASIC" => 2, "ADVANCED" => 3, "EXPERT" => 4, "MASTER" => 5, "RE:MASTER" => 6, _ => 0
		};

		public void SetCabinetSensorGuide(bool enabled)
		{
			_cabinetSensorGuide = enabled;
			_cabinetSensorGuideLabel.text = _labels.Get(enabled ? UiText.CabinetSensorGuideOn : UiText.CabinetSensorGuideOff);
		}

		public void SetCabinetCenterMode(CabinetCenterMode mode)
		{
			_cabinetCenterMode = mode;
			var option = mode switch
			{
				CabinetCenterMode.Combo => "COMBO",
				CabinetCenterMode.Additive => "+",
				CabinetCenterMode.Type1 => "−1",
				CabinetCenterMode.Type2 => "−2",
				CabinetCenterMode.DxScore => "DX",
				CabinetCenterMode.Off => "OFF",
				_ => "COMBO / −2"
			};
			_cabinetCenterModeLabel.text = _labels.Get(UiText.CenterDisplayMode) + "  " + option;
		}

		public void SetCabinetUpperAdditive(bool enabled)
		{
			_cabinetUpperAdditive = enabled;
			_cabinetUpperModeLabel.text = _labels.Get(enabled ? UiText.UpperAdditive : UiText.UpperSubtractive);
		}

		public void UpdateCabinetLiveScore(in ScoreSnapshot score)
		{
			if (!_arcadeMode || !_cabinetLiveShown || Current != UiPanel.None)
				return;
			double value = _cabinetUpperAdditive ? score.Achievement : score.AchievementFrom101;
			int basis = (int)Math.Round(value * 10000.0);
			if (basis != _upperLiveScoreBasis)
			{
				_upperLiveScoreBasis = basis;
				_upperLiveScore.text = (basis / 10000.0).ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
			}
			if (score.DxScore != _upperLiveDxValue || score.MaxDxScore != _upperLiveDxMax)
			{
				_upperLiveDxValue = score.DxScore;
				_upperLiveDxMax = score.MaxDxScore;
				_upperLiveDx.text = FormattableString.Invariant($"DX SCORE   {score.DxScore} / {score.MaxDxScore}");
			}
		}

		public void SetCabinetResultJudgements(int[] cells)
		{
			for (int i = 0; i < _upperResultCells.Length; i++)
				_upperResultCells[i].text = cells != null && cells.Length == _upperResultCells.Length
					? cells[i].ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";
		}

		void SetCabinetStep(CabinetStep step)
		{
			_cabinetStep = step;
			RefreshArcadeDisc();
		}

		void ChooseCabinetCategory(int category)
		{
			_query.Difficulty = 0;
			_query.LevelBand = 0;
			_query.Sort = category == 1 ? ChartListSort.Title : category == 2 ? ChartListSort.LevelAscending : ChartListSort.Source;
			RequeryLibrary();
			SetCabinetStep(CabinetStep.Song);
			CabinetFeedback?.Invoke(CabinetCue.Confirm);
		}

		int CabinetSongIndex => _libraryOrder.IndexOf(_selectedSongIndex);

		void ChooseCabinetSong(int slot)
		{
			int index = Mathf.Max(0, CabinetSongIndex) + slot - 2;
			if ((uint)index >= (uint)_libraryOrder.Count) return;
			if (index == CabinetSongIndex) ConfirmCabinetStep();
			else { SelectSong(_libraryOrder[index]); CabinetFeedback?.Invoke(CabinetCue.Select); }
		}

		void MoveCabinetDifficulty(int delta)
		{
			int next = _diffOrder.IndexOf(_selectedDiffIndex) + delta;
			if ((uint)next >= (uint)_diffOrder.Count) return;
			_selectedDiffIndex = _diffOrder[next];
			RefreshSelectedCard();
			CabinetFeedback?.Invoke(CabinetCue.Select);
		}

		void MoveCabinetSelection(int delta)
		{
			if (_cabinetStep == CabinetStep.Difficulty)
				MoveCabinetDifficulty(delta);
			else if (_cabinetStep == CabinetStep.Song)
			{
				int index = CabinetSongIndex + delta;
				if ((uint)index < (uint)_libraryOrder.Count) { SelectSong(_libraryOrder[index]); CabinetFeedback?.Invoke(CabinetCue.Select); }
			}
		}

		void ConfirmCabinetStep()
		{
			switch (_cabinetStep)
			{
				case CabinetStep.Category: ChooseCabinetCategory(0); break;
				case CabinetStep.Song: if (_diffOrder.Count > 0) { SetCabinetStep(CabinetStep.Difficulty); CabinetFeedback?.Invoke(CabinetCue.Confirm); } break;
				case CabinetStep.Difficulty: if (_diffOrder.Count > 0) { SetCabinetStep(CabinetStep.Options); CabinetFeedback?.Invoke(CabinetCue.Confirm); } break;
				case CabinetStep.Options: if (_arcadeStart.interactable) OnStartClicked(); break;
			}
		}

		void BackCabinetStep()
		{
			if (_cabinetStep == CabinetStep.Category) return;
			SetCabinetStep((CabinetStep)((int)_cabinetStep - 1));
			CabinetFeedback?.Invoke(CabinetCue.Back);
		}

		void RefreshCabinetSongLevels(DifficultyRecord[] charts, int selected)
		{
			int count = Mathf.Min(charts?.Length ?? 0, _arcadeSongLevelLabels.Length);
			int first = Mathf.Clamp(selected - count + 1, 0, Mathf.Max(0, (charts?.Length ?? 0) - count));
			for (int i = 0; i < _arcadeSongLevelLabels.Length; i++)
			{
				var plate = _arcadeSongLevelPlates[i];
				UiBuilder.SetActive(plate.gameObject, i < count);
				if (i >= count) continue;
				int index = first + i;
				var chart = charts[index];
				bool highlighted = index == selected;
				plate.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * 28f, 0f);
				plate.rectTransform.sizeDelta = new Vector2(26f, highlighted ? 25f : 19f);
				plate.color = DifficultyAccent(chart.Index);
				var label = _arcadeSongLevelLabels[i];
				label.text = string.IsNullOrWhiteSpace(chart.Level) ? "—" : chart.Level;
				label.color = highlighted ? Color.white : Arcade.Ink;
			}
		}

		void LayoutCabinetSongControls(bool songs)
		{
			var cyan = new Color(0.22f, 0.77f, 0.94f);
			Arcade.ShapeNavigationButton(_arcadePrev, songs);
			Arcade.ShapeNavigationButton(_arcadeNext, songs);
			Arcade.Paint(_arcadePrev, songs ? cyan : Color.white, songs ? Color.white : CnBlue);
			Arcade.Paint(_arcadeNext, songs ? cyan : Color.white, songs ? Color.white : CnBlue);
			_arcadeBack.transform.localRotation = songs ? Quaternion.Euler(0f, 0f, -21f) : Quaternion.identity;
			_arcadeConfirm.transform.localRotation = songs ? Quaternion.Euler(0f, 0f, 21f) : Quaternion.identity;
		}

		void RefreshArcadeDisc()
		{
			if (ArcadeDiscCanvas == null || !_arcadeMode) return;
			SetCabinetUpperAdditive(_cabinetUpperAdditive);
			SetCabinetCenterMode(_cabinetCenterMode);
			SetCabinetSensorGuide(_cabinetSensorGuide);
			var selected = CardSong;
			var diffs = selected?.Difficulties;
			int chart = _diffOrder.IndexOf(_selectedDiffIndex);
			string difficulty = _selectedDiffIndex >= 0 && _selectedDiffIndex < (diffs?.Length ?? 0)
				? DifficultyDisplayName(diffs[_selectedDiffIndex]) + "  " + diffs[_selectedDiffIndex].Level : "—";
			if (Current == UiPanel.Library)
			{
				var step = _cabinetStep;
				int focus = Mathf.Max(0, CabinetSongIndex);
				bool songs = step == CabinetStep.Song;
				LayoutCabinetSongControls(songs);
				UiBuilder.SetActive(_arcadeStepChrome, !songs);
				UiBuilder.SetActive(_arcadeSongChrome, songs);
				_arcadeStepTitle.rectTransform.anchoredPosition = new Vector2(0f, songs ? 129f : 303f);
				_arcadeCarouselTrack.anchoredPosition = new Vector2(0f, songs ? -32f : 0f);
				_arcadeCarouselTrack.sizeDelta = new Vector2(songs ? 743f : 706f, songs ? 265f : 236f);
				_arcadeDifficulty.color = songs ? Arcade.Ink : Color.white;
				_arcadeCarouselTrack.GetComponent<Image>().color = songs
					? new Color(0.95f, 0.91f, 0.98f) : new Color(0.86f, 0.96f, 1f);
				UiBuilder.SetActive(_arcadeCategoryRail.gameObject, step == CabinetStep.Category);
				UiBuilder.SetActive(_arcadeSongRail.gameObject, step == CabinetStep.Song);
				UiBuilder.SetActive(_arcadeChartRail.gameObject, step == CabinetStep.Difficulty);
				UiBuilder.SetActive(_arcadeOptionRail.gameObject, step == CabinetStep.Options);
				if (step == CabinetStep.Song)
				{
					for (int i = 0; i < _arcadeSongs.Length; i++)
					{
						int offset = i - 2;
						int index = focus + offset;
						bool visible = i < 5 && (uint)index < (uint)_libraryOrder.Count;
						UiBuilder.SetActive(_arcadeSongs[i].gameObject, visible);
						if (!visible) continue;
						var song = _libraryIndex.Songs[_libraryOrder[index]];
						var rect = (RectTransform)_arcadeSongs[i].transform;
						bool selectedSong = offset == 0;
						rect.anchoredPosition = new Vector2(offset * 119f + Math.Sign(offset) * 34f, selectedSong ? -29f : -42f);
						rect.sizeDelta = selectedSong ? new Vector2(182f, 251f) : new Vector2(111f, 166f);
						if (selectedSong)
							RefreshCabinetSongLevels(song.Difficulties, _selectedDiffIndex);
						var cover = _arcadeCovers[i].rectTransform;
						cover.sizeDelta = Vector2.one * (selectedSong ? 153f : 94f);
						cover.anchoredPosition = new Vector2(0f, selectedSong ? 37f : 24f);
						var captionPosition = new Vector2(0f, selectedSong ? -63f : -46f);
						var captionSize = new Vector2(selectedSong ? 158f : 96f, selectedSong ? 50f : 36f);
						var captionPlate = (RectTransform)rect.Find("CaptionPlate");
						captionPlate.anchoredPosition = captionPosition;
						captionPlate.sizeDelta = captionSize;
						var label = rect.Find("Label").GetComponent<Text>();
						label.rectTransform.anchoredPosition = captionPosition;
						label.rectTransform.sizeDelta = captionSize - new Vector2(8f, 2f);
						UiBuilder.SetButtonLabel(_arcadeSongs[i], song.Title);
						Arcade.Paint(_arcadeSongs[i], selectedSong ? new Color(0.99f, 0.98f, 1f) :
							new Color(0.72f, 0.56f, 0.96f), Color.white);
						SetRowCover(_arcadeCovers[i], _coverLoader?.Load(song.CoverPath));
					}
				}
				if (step == CabinetStep.Difficulty)
					for (int i = 0; i < _arcadeCharts.Length; i++)
					{
						int index = chart + i - 1;
						bool visible = diffs != null && (uint)index < (uint)_diffOrder.Count;
						UiBuilder.SetActive(_arcadeCharts[i].gameObject, visible);
						if (!visible) continue;
						var diff = diffs[_diffOrder[index]];
						UiBuilder.SetButtonLabel(_arcadeCharts[i], DifficultyDisplayName(diff) + "\nLv. " + diff.Level);
						var chip = _arcadeCharts[i];
						((RectTransform)chip.transform).sizeDelta = i == 1 ? new Vector2(196f, 180f) : new Vector2(174f, 150f);
						var color = DifficultyAccent(diff.Index);
						Arcade.Paint(chip, i == 1 ? color : Color.Lerp(color, Color.white, 0.34f), Arcade.Ink);
					}
				_arcadePrev.interactable = step == CabinetStep.Song ? focus > 0 : step == CabinetStep.Difficulty && chart > 0;
				_arcadeNext.interactable = step == CabinetStep.Song ? focus + 1 < _libraryOrder.Count :
					step == CabinetStep.Difficulty && chart + 1 < _diffOrder.Count;
				_arcadeStart.interactable = _startButton.interactable && _startButton.gameObject.activeSelf;
			}
			_arcadeStepTitle.text = _labels.Get(_cabinetStep switch
			{
				CabinetStep.Category => UiText.SelectCategory, CabinetStep.Song => UiText.SongSelect,
				CabinetStep.Difficulty => UiText.Difficulties, _ => UiText.Settings
			});
			_arcadeDifficulty.text = _cabinetStep == CabinetStep.Song && _libraryOrder.Count > 0
				? $"{CabinetSongIndex + 1} / {_libraryOrder.Count}" : _cabinetStep >= CabinetStep.Difficulty ? difficulty : "";
			_arcadeCoin.text = _coinLabel.text;
			_arcadeUpperTitle.text = Current == UiPanel.Library || Current == UiPanel.ArcadeBrowse
				? selected?.Title ?? _labels.Get(UiText.NoSongs)
				: _labels.Get(Current switch
				{
					UiPanel.Settings => UiText.Settings, UiPanel.Loading => UiText.Loading, UiPanel.Skins => UiText.Skins, UiPanel.OnlineCatalog => UiText.OnlineImport,
					UiPanel.Themes => UiText.Background, UiPanel.Pause => UiText.Pause, UiPanel.Results => UiText.Results,
					UiPanel.DeveloperSettings => UiText.DeveloperTools, _ => UiText.Songs
				});
			_arcadeUpperSubtitle.text = Current == UiPanel.Library || Current == UiPanel.ArcadeBrowse
				? $"{difficulty}   ·   {_arcadeStepTitle.text}"
				: Current == UiPanel.Settings ? _labels.Get(CategoryNames[_settingsPage]) : selected?.Title ?? "";
		}

		public void SetCabinetMenuMode(bool enabled)
		{
			if (_arcadeMode == enabled) return;
			_arcadeMode = enabled;
			foreach (var frame in _cabinetFrames)
			{
				frame.Panel.color = enabled ? new Color(0.87f, 0.96f, 1f) : frame.PanelColor;
				frame.Backdrop.enabled = !enabled;
				frame.Header.color = enabled ? new Color(0.36f, 0.82f, 0.99f) : frame.HeaderColor;
				frame.Rule.color = enabled ? CnOrange : frame.RuleColor;
			}
			ApplyCabinetResultLayout(enabled);
			ApplyCabinetLoadingLayout();
			if (!enabled && Current == UiPanel.ArcadeBrowse) ShowPanel(UiPanel.Library);
			UpdateArcadeCanvasVisibility();
		}

		void UpdateArcadeCanvasVisibility()
		{
			if (ArcadeDiscCanvas == null) return;
			bool main = _arcadeMode && Current == UiPanel.Library;
			bool show = _arcadeMode && Current != UiPanel.None;
			UiBuilder.SetActive(ArcadeDiscCanvas.gameObject, show);
			if (Current != UiPanel.None)
				_cabinetLiveShown = false;
			bool live = _arcadeMode && Current == UiPanel.None && _cabinetLiveShown;
			UiBuilder.SetActive(ArcadeUpperCanvas.gameObject, show || live);
			UiBuilder.SetActive(_upperLive.gameObject, live);
			UiBuilder.SetActive(_arcadeUpperAccent.gameObject, !live);
			bool results = show && Current == UiPanel.Results;
			UiBuilder.SetActive(_upperResultTable.gameObject, results);
			bool loading = show && Current == UiPanel.Loading && _cabinetLoadingTransition;
			UiBuilder.SetActive(_cabinetUpperLoadingArt, loading);
			UiBuilder.SetActive(_arcadeUpperTitle.gameObject, !results && !live && !loading);
			UiBuilder.SetActive(_arcadeUpperSubtitle.gameObject, !results && !live && !loading);
			UiBuilder.SetActive(_arcadeBrowseChrome, main);
			UiBuilder.SetActive(_arcadeUtilityChrome, show && !main);
			Canvas.enabled = !main;
			UiBuilder.SetActive(_library.gameObject, !main &&
				(Current == UiPanel.Library || Current == UiPanel.ArcadeBrowse));
			foreach (Transform child in ArcadeDiscCanvas.transform)
				if (child.GetComponent<Button>() != null || child == _arcadeCategoryRail || child == _arcadeSongRail ||
				    child == _arcadeChartRail || child == _arcadeOptionRail || child.name is "CarouselTrack" or "Selection" or "StepTitle")
					UiBuilder.SetActive(child.gameObject, main);
			RefreshArcadeDisc();
		}

		public bool NavigateCabinetDisc(ulong pressed)
		{
			if (!_arcadeMode || Current != UiPanel.Library) return false;
			if ((pressed & (1UL << 5)) != 0) MoveCabinetSelection(-1); // 6
			if ((pressed & (1UL << 2)) != 0) MoveCabinetSelection(1);  // 3
			if ((pressed & (1UL << 7)) != 0 && _cabinetStep == CabinetStep.Song) MoveCabinetDifficulty(-1);
			if ((pressed & 1UL) != 0 && _cabinetStep == CabinetStep.Song) MoveCabinetDifficulty(1);
			if ((pressed & (1UL << 4)) != 0) BackCabinetStep(); // 5
			if ((pressed & (1UL << 3)) != 0) ConfirmCabinetStep(); // 4
			return true;
		}

		public void PlaceCabinetMenu(Transform board, float radius, CabinetVisual cabinet)
		{
			var disc = ArcadeDiscCanvas.transform;
			Vector3 forward = board.forward;
			float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
			// The imported cabinet panel remains tilted even when game Display Mode is flat.
			Quaternion plane = cabinet != null && cabinet.Valid
				? Quaternion.Euler(CabinetVisual.ModelPanelTiltDegrees, yaw, 0f) : board.rotation;
			Vector3 front = plane * Vector3.forward;
			disc.SetPositionAndRotation(board.position - front * (radius * 0.23f), plane);
			disc.localScale = Vector3.one * (radius * 2f / ArcadeDiscDesign);
			// Other pages appear inside the circular screen, never in the upper status display.
			// Fit by the rectangle's diagonal, not just width: its corners must stay
			// inside the illuminated inner rim while settings and popups are open.
			const float safeRadiusFraction = 0.93f;
			float designDiagonal = new Vector2(UiTheme.DesignWidth, UiTheme.DesignHeight).magnitude;
			Root.localScale = Vector3.one * (2f * radius * safeRadiusFraction / designDiagonal);
			Root.SetPositionAndRotation(disc.position - front * (radius * 0.035f), plane);
			_rootBaseRotation = plane;

			var upper = ArcadeUpperCanvas.transform;
			if (cabinet != null && cabinet.TryPlaceUpperDisplay(upper)) return;
			upper.SetPositionAndRotation(board.TransformPoint(0f, 1.60f, -0.35f), board.rotation);
			upper.localScale = Vector3.one * (radius * 1.48f / 840f);
		}


		RectTransform BuildBase(string name, UiText? title = null)
		{
			var panel = Arcade.Panel(Root, name, Arcade.Blue,
				new Vector2(UiTheme.DesignWidth, UiTheme.DesignHeight), Vector2.zero).rectTransform;

			panel.GetComponent<Image>().raycastTarget = true;
			Arcade.Frame(panel);
			var background = panel.GetComponent<Image>();
			var header = panel.Find("HeaderStripe").GetComponent<Image>();
			var rule = panel.Find("HeaderRule").GetComponent<Image>();
			_cabinetFrames.Add((background, background.color, panel.Find("ArcadeBackdrop").GetComponent<RawImage>(),
				header, header.color, rule, rule.color));
			if (title.HasValue)
				Label(panel, "Title", title.Value, 62, TextAnchor.MiddleLeft,
					new Vector2(1410f, 84f), new Vector2(0f, 367f), Arcade.Ink);

			return panel;
		}

		Text Label(Transform parent, string name, UiText key, int fontSize, TextAnchor anchor,
			Vector2 size, Vector2 position, Color color, int minSize = 0)
		{
			Text label = Arcade.Display(parent, name, string.Empty, fontSize, anchor, size, position, color, minSize);
			_labels.Bind(label, key);
			return label;
		}

		Button Button(Transform parent, string name, UiText key, Vector2 size, Vector2 position,
			Action action, int fontSize = 38)
		{
			Button button = Arcade.Button(parent, name, string.Empty, size, position, action, fontSize);
			// Press feedback: every button built here stamps to its peak scale on click and
			// springs back over TickMenuMotion; Arcade.Button-built controls stay unstamped.
			button.onClick.AddListener(() => StampButton(button));
			_labels.Bind(button.transform.Find("Label").GetComponent<Text>(), key);
			return button;
		}

		void BuildTopNavTabs(RectTransform panel, UiPanel activeTab)
		{
			var nav = UiBuilder.CreateRect(panel, "TopTabs");
			nav.sizeDelta = new Vector2(1480f, 96f);
			nav.anchoredPosition = new Vector2(0f, 367f);

			var mark = Arcade.Circle(nav, "WordmarkDisc", Arcade.Blue, 57f, new Vector2(-680f, 0f));
			Arcade.Circle(mark.transform, "Center", Arcade.Cyan, 23f, Vector2.zero);
			Arcade.Circle(mark.transform, "Satellite", Arcade.Yellow, 17f, new Vector2(23f, 23f));
			Arcade.Display(nav, "Wordmark", "AstroDX", 58, TextAnchor.MiddleLeft,
				new Vector2(320f, 88f), new Vector2(-467f, 0f), Arcade.Ink, 36);

			var size = new Vector2(200f, 62f);
			var songs = Button(nav, "TabSongs", UiText.Songs, size, new Vector2(182f, 0f), () => LibraryRequested?.Invoke(), 32);
			var skins = Button(nav, "TabSkins", UiText.Skins, size, new Vector2(397f, 0f), () => SkinsRequested?.Invoke(), 32);
			var settings = Button(nav, "TabSettings", UiText.Settings, size, new Vector2(612f, 0f), () => SettingsRequested?.Invoke(), 32);

			Arcade.SetSelected(songs, activeTab == UiPanel.Library || activeTab == UiPanel.Difficulty);
			Arcade.SetSelected(skins, activeTab == UiPanel.Skins);
			Arcade.SetSelected(settings, activeTab == UiPanel.Settings);
		}

		public void SetCoverLoader(CoverArtLoader loader)
		{
			_coverLoader = loader;
			RefreshLibraryRows();
			RefreshSelectedCard();
		}

		internal static RawImage CreateRowCover(Transform parent, float x)
		{
			var rect = UiBuilder.CreateRect(parent, "Cover");
			rect.sizeDelta = new Vector2(52f, 52f);
			rect.anchoredPosition = new Vector2(x, 0f);
			var cover = rect.gameObject.AddComponent<RawImage>();
			cover.raycastTarget = false;
			return cover;
		}

		internal static void SetRowCover(RawImage cover, Texture2D texture)
		{
			if (texture == null)
			{
				var icon = ProceduralArt.Get(ProceduralArt.Shape.Star);
				var bounds = icon.textureRect;
				cover.texture = icon.texture;
				cover.color = Arcade.Lilac;
				cover.uvRect = new Rect(bounds.x / icon.texture.width, bounds.y / icon.texture.height,
					bounds.width / icon.texture.width, bounds.height / icon.texture.height);
				return;
			}
			cover.texture = texture;
			cover.color = Color.white;
			float width = Mathf.Min(1f, (float)texture.height / texture.width);
			float height = Mathf.Min(1f, (float)texture.width / texture.height);
			cover.uvRect = new Rect((1f-width)*0.5f, (1f-height)*0.5f, width, height);
		}

		/// <summary>Personal bests, so the selected chart can show the record standing on it.</summary>
		public void SetRecords(ScoreRecords records)
		{
			_records = records;
			RefreshSelectedCard();
		}

		RectTransform BuildLibrary(
			out Text status,
			out Text page,
			out Button previousSongPage,
			out Button nextSongPage,
			out RawImage cardCover,
			out Text cardTitle,
			out Text cardArtist,
			out Text cardDesigner,
			out Button previousDiffPage,
			out Button nextDiffPage,
			out Text difficultyPage,
			out Button startButton,
			out Text startSummary,
			out Button difficultyFilter,
			out Button levelFilter,
			out Button sortFilter,
			out Text[] filterLabels)
		{
			var panel = BuildBase("LibraryPanel");
			BuildTopNavTabs(panel, UiPanel.Library);
#if UNITY_ANDROID || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
			var tools = Arcade.Panel(panel, "DownloadMenu", Arcade.Ink,
				new Vector2(238f, 78f), new Vector2(-174f, 367f)).rectTransform;
			Arcade.Paint(Button(tools, "OpenOnlineCatalog", UiText.OnlineImport, new Vector2(218f, 62f),
				Vector2.zero, () => OnlineImportRequested?.Invoke(), 30), Arcade.Cyan, Arcade.Ink);
#endif

			Arcade.Panel(panel, "SongListSurface", Arcade.Tint, new Vector2(644f, 648f), new Vector2(-426f, -33f));
			Label(panel, "LibraryTitle", UiText.SongSelect, 43, TextAnchor.MiddleLeft,
				new Vector2(395f, 42f), new Vector2(-522f, LibraryTitleY), Arcade.Ink);

			// Browse toolbar: difficulty, level band and sort each cycle through the shared query.
			Transform toolbar = Arcade.Panel(panel, "LibraryToolbar", Arcade.Tint,
				new Vector2(644f, 48f), new Vector2(-426f, LibraryToolbarY)).transform;
			var filterLabelArray = new Text[3];
			Button MakeFilter(string name, int slot, Action action)
			{
				Button filter = Arcade.Button(toolbar, name, string.Empty, new Vector2(206f, 48f),
					new Vector2(-215f + slot * 215f, 0f), action, 24);
				filterLabelArray[slot] = filter.transform.Find("Label").GetComponent<Text>();
				return filter;
			}
			difficultyFilter = MakeFilter("DifficultyFilter", 0, () => CycleDifficultyFilter(1));
			var levelOptions = new Button[8];
			var levels = MakeLevelDropdown(panel, new Vector2(-426f, LibraryToolbarY - 214f), levelOptions,
				() => _query.LevelBand, band =>
				{
					CloseDropdown();
					_query.LevelBand = band;
					RequeryLibrary();
				}, _labels);
			levelFilter = MakeFilter("LevelFilter", 1, () =>
			{
				bool open = _activeDropdown != levels;
				CloseDropdown();
				if (!open) return;
				RefreshLevelDropdown(levelOptions, _query.LevelBand, _labels);
				levels.SetAsLastSibling();
				levels.gameObject.SetActive(true);
				_activeDropdown = levels;
				AnimatePopupOpen(levels);
			});
			sortFilter = MakeFilter("SortFilter", 2, () => CycleSortFilter(1));
			filterLabels = filterLabelArray;

			for (int i = 0; i < LibraryRows; i++)
			{
				var rowIndex = i;
				var button = Arcade.Button(panel, "SongRow" + i, "", new Vector2(592f, 60f),
					new Vector2(-426f, LibraryRowFirstY - i * LibraryRowPitch), () => OnSongRowClicked(rowIndex), 31);
				_songRows[i] = button;
				_songCovers[i] = CreateRowCover(button.transform, -244f);
				_songTitles[i] = button.transform.Find("Label").GetComponent<Text>();
				_songTitles[i].alignment = TextAnchor.MiddleLeft;
				_songTitles[i].rectTransform.sizeDelta = new Vector2(486f, 34f);
				_songTitles[i].rectTransform.anchoredPosition = new Vector2(36f, 10f);
				_songArtists[i] = Arcade.Display(button.transform, "Artist", "", 22, TextAnchor.MiddleLeft,
					new Vector2(486f, 24f), new Vector2(36f, -16f), Arcade.Muted, 18);
				_songMarkers[i] = Arcade.Panel(button.transform, "SelectedMarker", Arcade.Cyan,
					new Vector2(8f, 42f), new Vector2(-273f, 0f));
			}

			page = Arcade.Display(panel, "Page", "1 / 1", 28, TextAnchor.MiddleRight,
				new Vector2(124f, 54f), new Vector2(-426f, LibraryPagerY), Arcade.Muted);
			previousSongPage = Button(panel, "PrevPage", UiText.Previous, new Vector2(190f, 54f), new Vector2(-627f, LibraryPagerY),
				() => ChangeSongPage(-1), 31);
			nextSongPage = Button(panel, "NextPage", UiText.Next, new Vector2(190f, 54f), new Vector2(-225f, LibraryPagerY),
				() => ChangeSongPage(1), 31);
#if UNITY_ANDROID || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
			Arcade.Paint(Button(panel, "Import", UiText.ImportFiles, new Vector2(192f, 52f),
				new Vector2(-575f, LibraryImportY), () => ImportRequested?.Invoke(), 28), Arcade.Lilac, Arcade.Ink);
			Button(panel, "Refresh", UiText.Rescan, new Vector2(184f, 52f), new Vector2(-278f, LibraryImportY),
				() => RefreshRequested?.Invoke(), 28);
#else
			Arcade.Paint(Button(panel, "Import", UiText.ImportRefresh, new Vector2(290f, 52f),
				new Vector2(-576f, LibraryImportY), () => ImportRequested?.Invoke(), 28), Arcade.Lilac, Arcade.Ink);
			Button(panel, "Refresh", UiText.Rescan, new Vector2(280f, 52f), new Vector2(-283f, LibraryImportY),
				() => RefreshRequested?.Invoke(), 28);
#endif

			var card = Arcade.Panel(panel, "TrackCard", Arcade.Paper, new Vector2(808f, 648f), new Vector2(344f, -33f)).rectTransform;
			Arcade.Panel(card, "TrackHeader", Arcade.Lilac, new Vector2(780f, 285f), new Vector2(0f, 169f));
			var coverPosition = new Vector2(-246f, 170f);
			Arcade.Circle(card, "CoverRim", Arcade.Blue, 237f, coverPosition);
			Arcade.Circle(card, "CoverRimHighlight", Arcade.Cyan, 221f, coverPosition);
			var coverFrame = Arcade.Circle(card, "CoverFrame", Arcade.Ink, 209f, coverPosition);
			coverFrame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
			// The vinyl disc (track + label + spindle + dots) spins on its own pivot in
			// TickMenuAnimations, without turning the jacket that sits on top of it.
			var disc = UiBuilder.CreateRect(coverFrame.transform, "Disc");
			disc.sizeDelta = coverFrame.rectTransform.sizeDelta;
			Arcade.Circle(disc, "DiscTrack", Arcade.Blue, 169f, Vector2.zero);
			Arcade.Circle(disc, "DiscLabel", Arcade.Pink, 94f, Vector2.zero);
			Arcade.Circle(disc, "DiscSpindle", Arcade.Ink, 22f, Vector2.zero);
			for (int i = 0; i < 8; i++)
			{
				float angle = i * Mathf.PI / 4f;
				var center = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 68f;
				Arcade.Circle(disc, "DiscDot" + i, Arcade.Cyan, 11f, center);
			}
			_trackDisc = disc;

			var cover = UiBuilder.CreateRect(coverFrame.transform, "TrackCover");
			BindCardPresentation(null, cover);
			cover.sizeDelta = new Vector2(209f, 209f);
			cardCover = cover.gameObject.AddComponent<RawImage>();
			cardCover.raycastTarget = false;
			cardCover.enabled = false;

			cardTitle = Arcade.Display(card, "TrackTitle", string.Empty, 54, TextAnchor.MiddleLeft,
				new Vector2(470f, 112f), new Vector2(126f, 218f), Arcade.Ink, 30);
			cardArtist = Arcade.Display(card, "TrackArtist", "", 30, TextAnchor.MiddleLeft,
				new Vector2(470f, 42f), new Vector2(126f, 138f), Arcade.Ink, 22);
			cardDesigner = Arcade.Display(card, "TrackDesigner", "", 24, TextAnchor.MiddleLeft,
				new Vector2(470f, 44f), new Vector2(126f, 91f), Arcade.Muted, 18);

			Label(card, "DifficultyTitle", UiText.Difficulty, 31, TextAnchor.MiddleLeft,
				new Vector2(280f, 45f), new Vector2(-225f, -13f), Arcade.Ink);
			BindCardDifficultyHeader(card.transform.Find("DifficultyTitle").GetComponent<Text>());
			for (int i = 0; i < MaxInlineDiffs; i++)
			{
				var slot = i;
				var button = Arcade.Button(card, "InlineDiff" + i, "", new Vector2(140f, 104f),
					new Vector2(-296f + i * 148f, -92f), () => OnInlineDifficultyClicked(slot), 23);
				var caption = button.transform.Find("Label").GetComponent<Text>();
				caption.rectTransform.sizeDelta = new Vector2(130f, 34f);
				caption.rectTransform.anchoredPosition = new Vector2(0f, 25f);
				_inlineDiffButtons[i] = button;
				_inlineDiffLevels[i] = Arcade.Display(button.transform, "Level", "", 49, TextAnchor.MiddleCenter,
					new Vector2(130f, 63f), new Vector2(0f, -16f), Arcade.Ink, 29);
				UiBuilder.SetActive(button.gameObject, false);
			}

			previousDiffPage = Arcade.Button(card, "PrevDifficultyPage", "‹", new Vector2(84f, 50f),
				new Vector2(139f, -13f), () => ChangeDifficultyPage(-1), 35);
			nextDiffPage = Arcade.Button(card, "NextDifficultyPage", "›", new Vector2(84f, 50f),
				new Vector2(329f, -13f), () => ChangeDifficultyPage(1), 35);
			difficultyPage = Arcade.Display(card, "DifficultyPage", "", 26, TextAnchor.MiddleCenter,
				new Vector2(110f, 42f), new Vector2(234f, -13f), Arcade.Muted);

			Arcade.Panel(card, "StartRail", Arcade.Ink, new Vector2(780f, 132f), new Vector2(0f, -231f));
			startSummary = Arcade.Display(card, "SelectedChart", string.Empty, 25, TextAnchor.MiddleCenter,
				new Vector2(696f, 28f), new Vector2(0f, -187f), Arcade.Cyan, 18);
			startButton = Button(card, "StartButton", UiText.Start, new Vector2(405f, 75f),
				new Vector2(145f, -247f), OnStartClicked, 47);
			var coin = Arcade.Button(card, "InsertCoin", "", new Vector2(272f, 75f), new Vector2(-210f, -247f),
				InsertCoin, 27);
			_coinLabel = coin.transform.Find("Label").GetComponent<Text>();
			RefreshCoins();
			Arcade.Paint(startButton, Arcade.Yellow, Arcade.Ink);
			UiBuilder.SetActive(startButton.gameObject, false);

			Arcade.Panel(panel, "StatusRail", Arcade.Ink, new Vector2(1510f, 68f), new Vector2(0f, -392f));
			status = Arcade.Display(panel, "Status", "", 26, TextAnchor.MiddleCenter,
				new Vector2(1430f, 64f), new Vector2(0f, -392f), Arcade.White, 19);
			return panel;
		}

		void OnSongRowClicked(int slot)
		{
			// Rows show the filtered order, so a slot maps to a real library song through it.
			int view = _songPage * LibraryRows + slot;
			if (view < 0 || view >= _libraryOrder.Count)
				return;

			SelectSong(_libraryOrder[view]);
		}

		internal SongRecord SelectedSong => _selectedSongIndex >= 0 && _selectedSongIndex < _songCount
			? _libraryIndex.Songs[_selectedSongIndex]
			: null;

		/// <summary>
		///     The selected song while the active filter still lists it. The selection itself survives
		///     filter changes and empty results, but the card and Start only react to a song the
		///     player can actually see and launch.
		/// </summary>
		SongRecord CardSong => _selectedSongIndex >= 0 && _selectedSongIndex < _songCount
			&& _libraryOrder.Contains(_selectedSongIndex)
			? _libraryIndex.Songs[_selectedSongIndex]
			: null;

		void ChangeSongPage(int delta)
		{
			int page = _songPage + delta;
			if (page < 0 || page > LibraryMaxPage())
				return;

			_songPage = page;
			if (page * LibraryRows < _libraryOrder.Count)
				SetSelection(_libraryOrder[page * LibraryRows]);
			RefreshLibraryRows();
			RefreshSelectedCard();
			SongPageChanged?.Invoke(_songPage);
		}

		void ChangeDifficultyPage(int delta)
		{
			if (_diffOrder.Count == 0)
				return;

			int page = DiffPage() + delta;
			if (page < 0 || page * MaxInlineDiffs >= _diffOrder.Count)
				return;

			_selectedDiffIndex = _diffOrder[page * MaxInlineDiffs];
			RefreshSelectedCard();
		}

		void OnInlineDifficultyClicked(int slot)
		{
			int position = DiffPage() * MaxInlineDiffs + slot;
			if (position >= _diffOrder.Count)
				return;

			int diffIndex = _diffOrder[position];
			if (_selectedDiffIndex == diffIndex)
			{
				OnStartClicked();
				return;
			}

			_selectedDiffIndex = diffIndex;
			RefreshSelectedCard();
		}

		/// <summary>Page of the currently selected chart inside the visible difficulty subset.</summary>
		int DiffPage()
		{
			int position = _diffOrder.IndexOf(_selectedDiffIndex);
			return position < 0 ? 0 : position / MaxInlineDiffs;
		}

		int _credits;
		int _coinCost = Mathf.Clamp(PlayerPrefs.GetInt("AstroDX.CoinCost", 1), 0, 9);
		int _coinValue = Mathf.Clamp(PlayerPrefs.GetInt("AstroDX.CoinValue", 1), 1, 9);
		Text _coinLabel;
		Button _coinMode;
		void RefreshCoinMode()
		{
			if (_coinMode != null)
				UiBuilder.SetButtonLabel(_coinMode, _labels.Get(UseCoinBox ? UiText.CoinBox : UiText.CoinButtonMode));
		}
		public bool UseCoinBox { get; private set; } = PlayerPrefs.GetInt("AstroDX.UseCoinBox", 0) != 0;
		public void InsertPickedCoin()
		{
			if (UseCoinBox) CreditCoins();
		}

		void InsertCoin()
		{
			if (!UseCoinBox) CreditCoins();
		}

		void CreditCoins()
		{
			_credits = Mathf.Min(999, _credits + _coinValue);
			RefreshCoins();
			CoinInserted?.Invoke(_credits, _coinCost);
		}

		void RefreshCoinLabels()
		{
			string label = UseCoinBox ? (_coinCost == 0 ? _labels.Get(UiText.CoinBox) : $"CREDIT {_credits}/{_coinCost}") : _coinCost == 0 ? $"+{_coinValue}  FREE PLAY" : $"+{_coinValue}  CREDIT {_credits}/{_coinCost}";
			_coinLabel.text = label;
			if (_quickCoinLabel != null)
				_quickCoinLabel.text = label;
		}

		void RefreshCoins()
		{
			RefreshCoinLabels();
			if (_startButton != null) _startButton.interactable = _credits >= _coinCost;
			RefreshQuickActions();
			RefreshArcadeDisc();
			CreditsChanged?.Invoke(_credits, _coinCost);
		}
		/// <summary>Current virtual credit balance and the cost of one play.</summary>
		public int Credits => _credits;
		public int CreditCost => _coinCost;

		/// <summary>Raised whenever the credit balance or price changes (cabinet coin slot).</summary>
		public Action<int, int> CreditsChanged;

		/// <summary>Raised after a coin is inserted, with the new balance and the play price.</summary>
		public Action<int, int> CoinInserted;
		void OnStartClicked()
		{
			if (_libraryIndex?.Songs == null || _selectedSongIndex < 0 || _selectedSongIndex >= _libraryIndex.Songs.Length)
				return;
			if (_libraryOrder.IndexOf(_selectedSongIndex) < 0)
				return; // filtered out or empty results: Start stays unavailable

			if (_credits < _coinCost) { RefreshCoins(); return; }
			_credits -= _coinCost;
			RefreshCoins();
			if (StartChartRequested != null)
			{
				StartChartRequested.Invoke(_selectedSongIndex, _selectedDiffIndex);
			}
			else
			{
				SongSelected?.Invoke(_selectedSongIndex);
				DifficultySelected?.Invoke(_selectedDiffIndex);
			}
		}

		public void SelectSong(int songIndex)
		{
			int previous = _selectedSongIndex;
			if (songIndex == previous) return;
			int previousPage = _songPage;
			SetSelection(songIndex);
			if (previous >= 0)
				BeginCoverSlide(songIndex - previous);
			if (_songPage != previousPage)
				RefreshLibraryRows();
			else
				RefreshLibraryRowSelection();
			RefreshSelectedCard();
		}

		void SetSelection(int songIndex, int? difficultyIndex = null)
		{
			_selectedSongIndex = songIndex >= 0 && songIndex < _songCount ? songIndex : -1;
			int view = _libraryOrder.IndexOf(_selectedSongIndex);
			if (view >= 0)
				_songPage = view / LibraryRows;
			else if (_songPage > LibraryMaxPage())
				_songPage = LibraryMaxPage();

			var difficulties = SelectedSong?.Difficulties ?? Array.Empty<DifficultyRecord>();
			int previous = difficultyIndex.HasValue
				? Array.FindIndex(difficulties, chart => chart.Index == difficultyIndex.Value)
				: -1;
			int defaultDifficulty = Math.Max(0, Math.Min(difficulties.Length, MaxInlineDiffs) - 1);
			_selectedDiffIndex = previous >= 0 ? previous : defaultDifficulty;
		}

		public void SetLibrary(ContentIndex index, string contentRoot, string scanStatus)
		{
			if (!ReferenceEquals(_libraryIndex, index))
			{
				var previousSong = SelectedSong;
				var previousDifficulties = previousSong?.Difficulties;
				int? previousDifficulty = _selectedDiffIndex >= 0 && _selectedDiffIndex < (previousDifficulties?.Length ?? 0)
					? previousDifficulties[_selectedDiffIndex].Index
					: null;
				_libraryIndex = index;
				var songs = index?.Songs ?? Array.Empty<SongRecord>();
				_songCount = songs.Length;
				RequeryLibrary();

				int retained = previousSong == null ? -1 : Array.FindIndex(songs, song =>
					ReferenceEquals(song, previousSong) || (!string.IsNullOrEmpty(previousSong.Id) && song.Id == previousSong.Id));
				if (retained >= 0)
					SetSelection(retained, previousDifficulty);
				else
					SetSelection(_libraryOrder.Count > 0
						? _libraryOrder[Math.Min(_songPage * LibraryRows, _libraryOrder.Count - 1)]
						: -1);
			}

			RefreshLibraryRows();
			RefreshSelectedCard();

			_contentRoot = contentRoot;
			_scanStatus = scanStatus;
			_libraryStatusOverride = null;
			RefreshLibraryStatus();
		}

		void RefreshLibraryStatus()
		{
			if (_libraryStatusOverride != null)
			{
				_libraryStatus.text = _libraryStatusOverride;
				return;
			}

			string summary = _songCount == 0
				? (string.IsNullOrEmpty(_contentRoot) ? string.Empty : _labels.Format(UiText.EmptyLibrary, _contentRoot))
				: _labels.Format(UiText.LibraryCounts, _songCount, _libraryIndex?.Skins?.Length ?? 0);
			_libraryStatus.text = string.IsNullOrEmpty(_scanStatus) ? summary
				: string.IsNullOrEmpty(summary) ? _scanStatus : summary + " · " + _scanStatus;
		}

		/// <summary>Max song page for the current filtered order.</summary>
		int LibraryMaxPage() => _libraryOrder.Count == 0 ? 0 : (_libraryOrder.Count - 1) / LibraryRows;

		/// <summary>
		///     Re-runs the browse query after data or filter changes: rebuilds the filtered order,
		///     follows the selection to its new page, snaps the highlighted chart into the filter
		///     and refreshes the toolbar captions, rows and card.
		/// </summary>
		void RequeryLibrary()
		{
			_libraryOrder.Clear();
			_libraryOrder.AddRange(_query.SongOrder(_libraryIndex?.Songs));

			int selectionView = _libraryOrder.IndexOf(_selectedSongIndex);
			if (selectionView >= 0)
				_songPage = selectionView / LibraryRows;
			else if (_songPage > LibraryMaxPage())
				_songPage = LibraryMaxPage();

			RefreshLibraryFilterButtons();
			RefreshLibraryRows();
			RefreshSelectedCard();
		}

		void CycleDifficultyFilter(int delta)
		{
			_query.Difficulty = (_query.Difficulty + delta + 8) % 8;
			RequeryLibrary();
		}

		internal static RectTransform MakeLevelDropdown(Transform parent, Vector2 position, Button[] options,
			Func<int> selected, Action<int> select, UiTextBindings labels)
		{
			var image = Arcade.Panel(parent, "LevelDropdown", Arcade.Tint, new Vector2(286f, 376f), position);
			image.raycastTarget = true;
			for (int i = 0; i < options.Length; i++)
			{
				int band = i;
				options[i] = Arcade.Button(image.transform, "Level" + i, "", new Vector2(266f, 42f),
					new Vector2(0, 160f - i * 46f), () => select(band), 28);
			}
			RefreshLevelDropdown(options, selected(), labels);
			image.gameObject.SetActive(false);
			return image.rectTransform;
		}

		internal static void RefreshLevelDropdown(Button[] options, int selected, UiTextBindings labels)
		{
			for (int i = 0; i < options.Length; i++)
			{
				options[i].transform.Find("Label").GetComponent<Text>().text =
					ChartBrowseQuery.LevelBandLabel(i) ?? labels.Get(UiText.FilterAll);
				Arcade.SetSelected(options[i], i == selected);
			}
		}

		void CycleSortFilter(int delta)
		{
			// Local browse only cycles the five client-sideable sorts (Source..LevelDescending);
			// the server-only sorts appended to the enum belong to the online shop.
			_query.Sort = (ChartListSort)(((int)_query.Sort + delta + 5) % 5);
			RequeryLibrary();
		}

		/// <summary>Toolbar captions show the active difficulty, level band and sort.</summary>
		void RefreshLibraryFilterButtons()
		{
			if (_filterLabels == null || _filterLabels[0] == null)
				return;
			_filterLabels[0].text = _labels.Get(_query.DifficultyLabel);
			_filterLabels[1].text = _query.LevelBand == 0
				? _labels.Get(UiText.FilterAll)
				: _labels.Get(UiText.LevelFilter) + " " + _query.LevelLabel;
			_filterLabels[2].text = _labels.Get(_query.SortLabel);
		}

		static string SongByline(SongRecord song) => string.IsNullOrEmpty(song.SourceName) ? song.Artist ?? "" :
			string.IsNullOrWhiteSpace(song.Artist) ? song.SourceName : song.Artist + " · " + song.SourceName;

		void RefreshLibraryRows()
		{
			int maxPage = LibraryMaxPage();
			if (_songPage > maxPage)
				_songPage = maxPage;

			for (var i = 0; i < LibraryRows; i++)
			{
				int view = _songPage * LibraryRows + i;
				bool visible = view < _libraryOrder.Count;
				UiBuilder.SetActive(_songRows[i].gameObject, visible);

				if (!visible)
					continue;

				var song = _libraryIndex.Songs[_libraryOrder[view]];
				SetRowCover(_songCovers[i], _coverLoader?.Load(song.CoverPath));
				_songTitles[i].text = string.IsNullOrEmpty(song.Title) ? _labels.Get(UiText.Untitled) : song.Title;
				_songArtists[i].text = SongByline(song);
			}

			RefreshLibraryRowSelection();
			_previousSongPage.interactable = _songPage > 0;
			_nextSongPage.interactable = _songPage < maxPage;
			_libraryPage.text = (_songPage + 1) + " / " + (maxPage + 1);
			RefreshQuickActions();
			BeginRowStagger();
		}

		void RefreshLibraryRowSelection()
		{
			for (int i = 0; i < LibraryRows; i++)
			{
				int view = _songPage * LibraryRows + i;
				if (view >= _libraryOrder.Count) break;
				bool selected = _libraryOrder[view] == _selectedSongIndex;
				_songArtists[i].color = selected ? Arcade.Cyan : Arcade.Muted;
				_songMarkers[i].enabled = selected;
				Arcade.SetSelected(_songRows[i], selected);
			}
		}

		void RefreshSelectedCard()
		{
			var song = CardSong;
			if (song == null)
			{
				_cardCover.texture = null;
				_cardCover.enabled = false;
				_cardTitle.text = _labels.Get(_songCount == 0 ? UiText.NoSongs
					: _libraryOrder.Count == 0 ? UiText.NoMatchingCharts : UiText.SelectSong);
				_cardArtist.text = string.Empty;
				_cardDesigner.text = string.Empty;
				_diffOrder.Clear();
				for (var i = 0; i < MaxInlineDiffs; i++)
					UiBuilder.SetActive(_inlineDiffButtons[i].gameObject, false);
				_startSummary.text = string.Empty;
				SetDifficultyPager(0, 0);
				UiBuilder.SetActive(_startButton.gameObject, false);
				RefreshArcadeDisc();
				RefreshQuickActions();
				return;
			}

			var coverTex = _coverLoader?.Load(song.CoverPath);
			_cardCover.texture = coverTex;
			_cardCover.enabled = coverTex != null;
			if (coverTex != null)
			{
				float side = Math.Min(coverTex.width, coverTex.height);
				float width = side / coverTex.width;
				float height = side / coverTex.height;
				_cardCover.uvRect = new Rect((1f - width) * 0.5f, (1f - height) * 0.5f, width, height);
			}
			_cardTitle.text = string.IsNullOrEmpty(song.Title) ? _labels.Get(UiText.Untitled) : song.Title;
			_cardArtist.text = SongByline(song);

			// The card lists exactly the difficulty subset the active filter matches. Slots map
			// through _diffOrder to source chart indices, so Select/Start always report the real
			// difficulty and deselecting the filter re-resolves that same chart in the full list.
			var diffs = song.Difficulties ?? Array.Empty<DifficultyRecord>();
			_diffOrder.Clear();
			for (int i = 0; i < diffs.Length; i++)
				if (!_query.HasChartFilter || _query.MatchesChart(diffs[i].Name, diffs[i].Level, diffs[i].Index))
					_diffOrder.Add(i);

			if (_diffOrder.Count == 0)
				_selectedDiffIndex = -1;
			else if (!_diffOrder.Contains(_selectedDiffIndex))
				_selectedDiffIndex = _diffOrder[0];

			int page = DiffPage();
			if (_diffOrder.Count > 0)
			{
				var active = diffs[_selectedDiffIndex];
				_cardDesigner.text = string.IsNullOrEmpty(active.Designer)
					? _labels.Format(UiText.ChartName, DifficultyDisplayName(active))
					: _labels.Format(UiText.ChartAuthor, active.Designer);
				_startSummary.text = _labels.Format(UiText.SelectedChart, DifficultyDisplayName(active), active.Level);
				// The chart's stored best, so a player can see the wall to beat before starting it.
				ScoreRecords.Record best = _records == null ? default : _records.Best(song.Directory, active.Name);
				if (best.Exists)
					_startSummary.text += "   ·   BEST " + best.Achievement.ToString("F2") + "%";
			}
			else
			{
				_cardDesigner.text = _labels.Get(UiText.MissingDifficulties);
				_startSummary.text = string.Empty;
			}

			for (var i = 0; i < MaxInlineDiffs; i++)
			{
				int slot = page * MaxInlineDiffs + i;
				var visible = slot < _diffOrder.Count;
				UiBuilder.SetActive(_inlineDiffButtons[i].gameObject, visible);
				if (!visible)
					continue;

				var diff = diffs[_diffOrder[slot]];
				bool selected = _diffOrder[slot] == _selectedDiffIndex;
				UiBuilder.SetButtonLabel(_inlineDiffButtons[i], DifficultyDisplayName(diff));
				_inlineDiffLevels[i].text = string.IsNullOrEmpty(diff.Level) ? "—" : diff.Level;
				_inlineDiffLevels[i].color = StyleDifficultyButton(_inlineDiffButtons[i], diff.Index, selected);
			}

			SetDifficultyPager(page, _diffOrder.Count);
			StampSelectedDifficultyChip();
			int accentIndex = _selectedDiffIndex >= 0 && _selectedDiffIndex < diffs.Length
				? diffs[_selectedDiffIndex].Index : 0;
			BeginDifficultyAccent(accentIndex);
			UiBuilder.SetActive(_startButton.gameObject, _diffOrder.Count > 0);
			RefreshCoins();
		}

		void SetDifficultyPager(int page, int count)
		{
			bool paged = count > MaxInlineDiffs;
			UiBuilder.SetActive(_previousDiffPage.gameObject, paged);
			UiBuilder.SetActive(_nextDiffPage.gameObject, paged);
			UiBuilder.SetActive(_difficultyPage.gameObject, paged);
			if (!paged)
				return;

			int lastPage = (count - 1) / MaxInlineDiffs;
			_previousDiffPage.interactable = page > 0;
			_nextDiffPage.interactable = page < lastPage;
			_difficultyPage.text = (page + 1) + " / " + (lastPage + 1);
		}

		string DifficultyDisplayName(DifficultyRecord diff) => string.IsNullOrEmpty(diff.Name)
			? _labels.Format(UiText.DifficultyLevel, diff.Index)
			: UiLocalization.DifficultyName(_labels.Language, diff.Name);

		static Color StyleDifficultyButton(Button button, int difficultyIndex, bool selected)
		{
			var baseColor = difficultyIndex switch
			{
				1 => new Color(0.20f, 0.56f, 0.85f, 1f), // EASY
				2 => new Color(0.18f, 0.68f, 0.36f, 1f), // BASIC
				3 => new Color(0.84f, 0.56f, 0.16f, 1f), // ADVANCED
				4 => new Color(0.85f, 0.24f, 0.33f, 1f), // EXPERT
				5 => new Color(0.58f, 0.28f, 0.80f, 1f), // MASTER
				6 => new Color(0.72f, 0.60f, 0.86f, 1f), // Re:MASTER
				_ => Arcade.Blue
			};

			var foreground = selected ? Arcade.White : Arcade.Ink;
			var background = selected
				? Color.Lerp(baseColor, Arcade.Ink, 0.40f)
				: Color.Lerp(baseColor, Arcade.White, 0.67f);
			Arcade.Paint(button, background, foreground);
			return foreground;
		}

		// ---------------------------------------------------------------- difficulty (fallback panel)

		RectTransform BuildDifficulty(out Text title)
		{
			var panel = BuildBase("DifficultyPanel");
			BuildTopNavTabs(panel, UiPanel.Difficulty);
			title = Arcade.Display(panel, "SongTitle", "", 52, TextAnchor.MiddleCenter,
				new Vector2(1300f, 80f), new Vector2(0f, 260f), Arcade.Ink, 30);

			for (var i = 0; i < ListRows; i++)
			{
				var rowIndex = i;
				var button = Arcade.Button(panel, "DiffRow" + i, "", new Vector2(1000f, 68f),
					new Vector2(0f, 174f - i * 72f), () => DifficultySelected?.Invoke(rowIndex), 40);
				_difficultyRows[i] = button;
			}

			Button(panel, "Back", UiText.Back, new Vector2(260f, 76f), new Vector2(0f, -385f), () => BackRequested?.Invoke());
			return panel;
		}

		public void SetSong(SongRecord song)
		{
			_difficultySong = song;
			_difficultyTitle.text = song == null ? "" : song.Title + "  ·  " + song.Artist;

			var count = song?.Difficulties?.Length ?? 0;
			for (var i = 0; i < ListRows; i++)
			{
				var visible = i < count;
				UiBuilder.SetActive(_difficultyRows[i].gameObject, visible);
				if (!visible)
					continue;

				var diff = song.Difficulties[i];
				UiBuilder.SetButtonLabel(_difficultyRows[i], DifficultyDisplayName(diff) + "   " + diff.Level);
				StyleDifficultyButton(_difficultyRows[i], diff.Index, true);
			}

			if (count == 0)
				_difficultyTitle.text = (song?.Title ?? "") + "\n" + _labels.Get(UiText.NoSongDifficulties);
		}

		// ---------------------------------------------------------------- skins

		readonly Image[] _skinPreviewNotes = new Image[4];
		static readonly string[] SkinPreviewColors = { "tap", "each", "break", "slide" };
		static readonly NoteFlags[] SkinPreviewFlags = { 0, NoteFlags.Each, NoteFlags.Break, 0 };

		public void SetSkinPreview(SkinService skin)
		{
			for (int i = 0; i < _skinPreviewNotes.Length; i++)
			{
				bool slide = i == 3;
				var sprite = skin?.GetSprite(slide ? SkinKeys.Arrow : SkinKeys.TapFor(SkinPreviewFlags[i]))
				             ?? skin?.GetSprite(slide ? SkinKeys.Arrow : SkinKeys.Tap)
				             ?? ProceduralArt.Get(slide ? ProceduralArt.Shape.Arrow : ProceduralArt.Shape.Ring);
				var fallback = i switch
				{
					1 => NotePalette.EachTint, 2 => NotePalette.BreakTint, 3 => NotePalette.Star, _ => NotePalette.TapBase
				};
				_skinPreviewNotes[i].sprite = sprite;
				_skinPreviewNotes[i].color = skin?.GetColor(SkinPreviewColors[i], fallback) ?? fallback;
			}
		}

		RectTransform BuildSkins(out Text attribution, out Text diagnostics)
		{
			var panel = BuildBase("SkinPanel");
			BuildTopNavTabs(panel, UiPanel.Skins);
			Arcade.Paint(Button(panel, "ImportSkins", UiText.ImportFiles, new Vector2(218f, 62f),
				new Vector2(-174f, 367f), () => ImportRequested?.Invoke(), 30), Arcade.Lilac, Arcade.Ink);

			for (var i = 0; i < ListRows; i++)
			{
				var rowIndex = i;
				var button = Arcade.Button(panel, "SkinRow" + i, "", new Vector2(825f, 62f),
					new Vector2(-242f, 250f - i * 70f), () => SkinSelected?.Invoke(_skinPage * ListRows + rowIndex - 1), 38);
				_skinRows[i] = button;
			}

			Arcade.Button(panel, "PrevPage", "◀", new Vector2(80f, 62f), new Vector2(-713f, 250f - (ListRows / 2) * 70f),
				() => { if (_skinPage > 0) { _skinPage--; RefreshSkinRows(); } });
			Arcade.Button(panel, "NextPage", "▶", new Vector2(80f, 62f), new Vector2(230f, 250f - (ListRows / 2) * 70f),
				() => { if ((_skinPage + 1) * ListRows - 1 < _skinCount) { _skinPage++; RefreshSkinRows(); } });

			var preview = Arcade.Panel(panel, "SkinPreview", Arcade.Ink, new Vector2(420f, 482f),
				new Vector2(530f, 40f)).rectTransform;
			Label(preview, "PreviewTitle", UiText.SkinPreview, 34, TextAnchor.MiddleCenter,
				new Vector2(390f, 60f), new Vector2(0f, 190f), Arcade.White, 22);
			for (int i = 0; i < _skinPreviewNotes.Length; i++)
			{
				float x = (i % 2 == 0 ? -102f : 102f);
				float y = (i < 2 ? 70f : -118f);
				var rect = UiBuilder.CreateRect(preview, "Sample" + i);
				rect.sizeDelta = new Vector2(108f, 108f);
				rect.anchoredPosition = new Vector2(x, y);
				var image = rect.gameObject.AddComponent<Image>();
				image.preserveAspect = true;
				image.raycastTarget = false;
				_skinPreviewNotes[i] = image;
				Arcade.Display(preview, "SampleCaption" + i, SkinPreviewColors[i].ToUpperInvariant(),
					23, TextAnchor.MiddleCenter, new Vector2(180f, 35f), new Vector2(x, y - 76f), Arcade.White);
			}
			SetSkinPreview(null);

			attribution = Arcade.Display(panel, "Attribution", "", 32, TextAnchor.MiddleCenter, new Vector2(1300f, 44f), new Vector2(0f, -260f), Arcade.Muted);
			diagnostics = Arcade.Display(panel, "Diagnostics", "", 28, TextAnchor.UpperCenter, new Vector2(1300f, 90f), new Vector2(0f, -320f), Arcade.Blue);

			Button(panel, "Back", UiText.BackToSongs, new Vector2(300f, 72f), new Vector2(0f, -400f), () => BackRequested?.Invoke(), 34);
			return panel;
		}

		public void SetSkins(ContentIndex index, string selectedSkin, string attributionText, string diagnosticsText)
		{
			_skinIndex = index;
			_skinCount = index?.Skins?.Length ?? 0;
			_selectedSkin = selectedSkin ?? string.Empty;
			_skinAttribution.text = attributionText ?? string.Empty;
			_skinDiagnostics.text = diagnosticsText ?? string.Empty;
			RefreshSkinRows();
		}

		void RefreshSkinRows()
		{
			BeginRowStagger(_skinRows);
			for (var i = 0; i < ListRows; i++)
			{
				var slot = i;
				var skinIndex = _skinPage * ListRows + slot - 1;
				var isProcedural = skinIndex < 0;
				var valid = isProcedural || (_skinIndex?.Skins != null && skinIndex < _skinIndex.Skins.Length);

				UiBuilder.SetActive(_skinRows[i].gameObject, valid);
				if (!valid)
					continue;

				string label;
				bool selected;
				if (isProcedural)
				{
					label    = _labels.Get(UiText.OriginalSkin);
					selected = string.IsNullOrEmpty(_selectedSkin);
				}
				else
				{
					var skin = _skinIndex.Skins[skinIndex];
					label    = skin.Name + (string.IsNullOrEmpty(skin.Designer) ? "" : "  ·  " + skin.Designer);
					selected = string.Equals(_selectedSkin, skin.Name, StringComparison.Ordinal);
				}

				UiBuilder.SetButtonLabel(_skinRows[i], label);
				Arcade.SetSelected(_skinRows[i], selected);
			}
		}

		// ---------------------------------------------------------------- settings

		RectTransform BuildSettings(out Text status)
		{
			var panel = BuildBase("SettingsPanel");
			BuildTopNavTabs(panel, UiPanel.Settings);
			BuildPauseEditor(panel);
			Button(panel, "EditPause", UiText.LayoutGuide, new Vector2(220,62), new Vector2(-170,367),
				OpenPauseEditor, 28);
			var coins = Arcade.Panel(panel, "CoinMenu", Arcade.Tint, new Vector2(300f, 180f),
				new Vector2(-570f, -219f));
			coins.raycastTarget = true;
			coins.gameObject.SetActive(false);
			Button(panel, "Coins", UiText.Coins, new Vector2(260f, 48f), new Vector2(-570f, -344f), () =>
			{
				bool open = _activeDropdown != coins.rectTransform;
				CloseDropdown();
				if (!open) return;
				_activeDropdown = coins.rectTransform;
				coins.transform.SetAsLastSibling();
				coins.gameObject.SetActive(true);
				AnimatePopupOpen(coins.rectTransform);
			}, 28);
			Button price = null;
			string PriceText() => $"COINS / PLAY: {_coinCost}";
			price = Arcade.Button(coins.transform, "CoinCost", PriceText(), new Vector2(260,48), new Vector2(0f, 58f), () => {
				_coinCost = (_coinCost + 1) % 10;
				PlayerPrefs.SetInt("AstroDX.CoinCost", _coinCost);
				PlayerPrefs.Save();
				price.transform.Find("Label").GetComponent<Text>().text = PriceText();
				RefreshCoins();
			}, 25);

			Button value = null;
			string ValueText() => $"COINS / TAP: {_coinValue}";
			value = Arcade.Button(coins.transform, "CoinValue", ValueText(), new Vector2(260,48), Vector2.zero, () => {
				_coinValue = _coinValue % 9 + 1;
				PlayerPrefs.SetInt("AstroDX.CoinValue", _coinValue);
				PlayerPrefs.Save();
				value.transform.Find("Label").GetComponent<Text>().text = ValueText();
				RefreshCoins();
			}, 25);

			var mode = Arcade.Button(coins.transform, "CoinMode", "", new Vector2(260, 48),
				new Vector2(0f, -58f), () =>
				{
					UseCoinBox = !UseCoinBox;
					PlayerPrefs.SetInt("AstroDX.UseCoinBox", UseCoinBox ? 1 : 0);
					PlayerPrefs.Save();
					RefreshCoinMode();
					RefreshCoins();
				}, 24);
			_coinMode = mode;
			RefreshCoinMode();

			const float leftX = -SettingsCardCenter;
			const float rightX = SettingsCardCenter;
			Arcade.Panel(panel, "PlaySettingsCard", Arcade.Tint, new Vector2(SettingsCardWidth, 620f), new Vector2(leftX, 8f));
			Arcade.Panel(panel, "CabinetSettingsCard", Arcade.Tint, new Vector2(SettingsCardWidth, 620f), new Vector2(rightX, 8f));
			_settingsCategoryTitle = Arcade.Display(panel, "CategoryTitle", "", 34, TextAnchor.MiddleLeft,
				new Vector2(628f, 48f), new Vector2(leftX, 281f), Arcade.Ink, 22);
			BuildCategoryButtons(panel, _mainCategoryButtons, -266f, 283f, 264f, 52f);
			void Left(UiText key, string id, Action minus, Action plus) =>
				_settingRowsLeft.Add((SettingsCategory(key), BuildSettingRowAt(panel, key, id, leftX, SettingsTopY, minus, plus)));
			void Right(UiText key, string id, Action minus, Action plus) =>
				_settingRowsRight.Add((SettingsCategory(key), BuildSettingRowAt(panel, key, id, rightX, SettingsTopY, minus, plus)));
			void LeftDropdown(UiText key, string id, int optionCount, Func<int, string> optionGetter, Action<int> onSelect, Action minus, Action plus) =>
				_settingRowsLeft.Add((SettingsCategory(key), BuildDropdownRowAt(panel, key, id, leftX, SettingsTopY, optionCount, optionGetter, onSelect, minus, plus)));
			void RightDropdown(UiText key, string id, int optionCount, Func<int, string> optionGetter, Action<int> onSelect, Action minus, Action plus) =>
				_settingRowsRight.Add((SettingsCategory(key), BuildDropdownRowAt(panel, key, id, rightX, SettingsTopY, optionCount, optionGetter, onSelect, minus, plus)));

			LeftDropdown(UiText.Language, "Language", 3, i => UiLocalization.LanguageName(i),
				i => { var current = _settingsValues?.Language ?? 0; LanguageCycle?.Invoke((i - current + 3) % 3); },
				() => LanguageCycle?.Invoke(-1), () => LanguageCycle?.Invoke(1));
			Left(UiText.TimingOffset, "Timing offset", () => TimingOffsetDelta?.Invoke(-0.005), () => TimingOffsetDelta?.Invoke(0.005));
			Left(UiText.NoteSpeed, "Note speed", () => NoteSpeedDelta?.Invoke(-0.5f), () => NoteSpeedDelta?.Invoke(0.5f));
			Left(UiText.TouchSpeed, "Touch speed", () => TouchSpeedDelta?.Invoke(-0.5f), () => TouchSpeedDelta?.Invoke(0.5f));
			Left(UiText.MusicVolume, "Music volume", () => MusicVolumeDelta?.Invoke(-0.1f), () => MusicVolumeDelta?.Invoke(0.1f));
			Left(UiText.HitSound, "Hit sounds", () => HitSoundVolumeDelta?.Invoke(-0.15f), () => HitSoundVolumeDelta?.Invoke(0.15f));
			Left(UiText.ButtonSound, "Button volume", () => ButtonSoundVolumeDelta?.Invoke(-0.1f), () => ButtonSoundVolumeDelta?.Invoke(0.1f));
			LeftDropdown(UiText.Graphics, "Graphics", 5, i => _labels.Get((GraphicsQualityPreset)i switch {
				GraphicsQualityPreset.Low => UiText.Low,
				GraphicsQualityPreset.Medium => UiText.Medium,
				GraphicsQualityPreset.High => UiText.High,
				GraphicsQualityPreset.Ultra => UiText.Ultra,
				_ => UiText.Custom
			}), i => { var current = _settingsValues?.GraphicsQuality ?? 2; GraphicsQualityCycle?.Invoke((i - current + 5) % 5); },
				() => GraphicsQualityCycle?.Invoke(-1), () => GraphicsQualityCycle?.Invoke(1));
			Left(UiText.RenderScale, "Render scale", () => RenderScaleDelta?.Invoke(-0.05f), () => RenderScaleDelta?.Invoke(0.05f));
			LeftDropdown(UiText.Msaa, "MSAA", 3, i => {
				int[] levels = { 1, 2, 4 };
				return levels[i] <= 1 ? _labels.Get(UiText.Off) : GraphicsQualityController.FormatMsaa(levels[i]);
			}, i => { int[] levels = { 1, 2, 4 }; var current = _settingsValues?.MsaaLevel ?? 4; var curIdx = System.Array.IndexOf(levels, AstroDXSettings.NormalizeMsaa(current)); if (curIdx < 0) curIdx = 2; MsaaCycle?.Invoke((i - curIdx + 3) % 3); },
				() => MsaaCycle?.Invoke(-1), () => MsaaCycle?.Invoke(1));
			LeftDropdown(UiText.Foveation, "Foveation", 5, i => _labels.Get(i switch {
				0 => UiText.Off,
				1 => UiText.Low,
				2 => UiText.Med,
				3 => UiText.High,
				_ => UiText.TopHigh
			}), i => { var current = Mathf.Clamp(_settingsValues?.FoveationLevel ?? 2, 0, 4); FoveationCycle?.Invoke((i - current + 5) % 5); },
				() => FoveationCycle?.Invoke(-1), () => FoveationCycle?.Invoke(1));
			// The developer lenient mode, on the page itself instead of a hidden corner: widens
			// every judgement window and the contact radius for accessibility and debugging.
			Left(UiText.WideWindow, "Wide window", () => WideWindowCycle?.Invoke(-1), () => WideWindowCycle?.Invoke(1));

			RightDropdown(UiText.CabinetTheme, "Cabinet theme", 3,
				i => Cabinet2026Textures.GetColors((CabinetTheme2026)i).DisplayName,
				i => { var current = _settingsValues?.CabinetTheme ?? 0; CabinetThemeCycle?.Invoke((i - current + 3) % 3); },
				() => CabinetThemeCycle?.Invoke(-1), () => CabinetThemeCycle?.Invoke(1));
			Right(UiText.MirrorRight, "Mirror right cabinet", () => MirrorRightToggle?.Invoke(), () => MirrorRightToggle?.Invoke());
			Right(UiText.CabinetLight, "Cabinet light", () => CabinetLightDelta?.Invoke(-0.15f), () => CabinetLightDelta?.Invoke(0.15f));
			var radiusParts = BuildDropdownRowAt(panel, UiText.BoardRadius, "Board radius", rightX, SettingsTopY,
				5, i => i == 4 ? _labels.Get(UiText.Custom) : $"{CabinetRadiusPresets[i]:0.00} m", i =>
				{
					if (i < 4) BoardRadiusChanged?.Invoke(CabinetRadiusPresets[i]);
					else OpenRadiusInput();
				}, () => BoardRadiusDelta?.Invoke(-0.05f), () => BoardRadiusDelta?.Invoke(0.05f));
			_settingRowsRight.Add((3, radiusParts));
			BuildRadiusInput(panel);
			Right(UiText.BoardDistance, "Board distance", () => BoardDistanceDelta?.Invoke(-0.05f), () => BoardDistanceDelta?.Invoke(0.05f));
			Right(UiText.BoardHeight, "Board height", () => BoardVerticalDelta?.Invoke(-0.05f), () => BoardVerticalDelta?.Invoke(0.05f));
			Right(UiText.ScreenDim, "Screen dim", () => BackgroundDimDelta?.Invoke(-0.10f), () => BackgroundDimDelta?.Invoke(0.10f));
			RightDropdown(UiText.Controller, "Controller", 4, i => _labels.Get(i switch {
				1 => UiText.Physical,
				2 => UiText.RaySweep,
				3 => UiText.Trigger,
				_ => UiText.Auto
			}), i => { var current = _settingsValues?.ControllerPlayMode ?? 0; ControllerModeCycle?.Invoke((i - current + 4) % 4); },
				() => ControllerModeCycle?.Invoke(-1), () => ControllerModeCycle?.Invoke(1));
			RightDropdown(UiText.GameplayDevice, "Play input", 3, i => _labels.Get(DeviceName(i)),
				i => GameplayDeviceSelected?.Invoke(i),
				() => GameplayDeviceSelected?.Invoke(((_settingsValues?.GameplayDevice ?? 0) + 2) % 3),
				() => GameplayDeviceSelected?.Invoke(((_settingsValues?.GameplayDevice ?? 0) + 1) % 3));
			Right(UiText.Haptics, "Haptics", () => HapticsToggle?.Invoke(), () => HapticsToggle?.Invoke());
			Right(UiText.CenterHud, "Center HUD", () => CenterDisplayToggle?.Invoke(), () => CenterDisplayToggle?.Invoke());
			Right(UiText.TurnMode, "Turn mode", () => SnapTurnToggle?.Invoke(), () => SnapTurnToggle?.Invoke());
			Right(UiText.MenuSensitivity, "Menu sensitivity", () => MenuSensitivityDelta?.Invoke(-0.2f), () => MenuSensitivityDelta?.Invoke(0.2f));
			RightDropdown(UiText.NoteMotion, "Note motion", 3, i => _labels.Get(i switch {
				1 => UiText.MotionSubtle,
				2 => UiText.MotionFlat,
				_ => UiText.MotionOfficial
			}), i => { var current = _settingsValues?.NoteMotion ?? 0; NoteMotionCycle?.Invoke((i - current + 3) % 3); },
				() => NoteMotionCycle?.Invoke(-1), () => NoteMotionCycle?.Invoke(1));
			RightDropdown(UiText.DisplayMode, "Display mode", 2, i => _labels.Get(i == 1 ? UiText.DisplayScreen : UiText.DisplayPanel),
				i => { var current = _settingsValues?.DisplayMode ?? 0; DisplayModeCycle?.Invoke((i - current + 2) % 2); },
				() => DisplayModeCycle?.Invoke(-1), () => DisplayModeCycle?.Invoke(1));
			Right(UiText.ReducedEffects, "Reduced effects", () => ReducedEffectsToggle?.Invoke(), () => ReducedEffectsToggle?.Invoke());
			RightDropdown(UiText.MenuStyle, "Menu style", 2, i => _labels.Get(i == 1 ? UiText.MenuMaimai : UiText.MenuSpatial),
				i => { var current = _settingsValues?.MenuStyle ?? 0; MenuStyleCycle?.Invoke((i - current + 2) % 2); },
				() => MenuStyleCycle?.Invoke(-1), () => MenuStyleCycle?.Invoke(1));
			// Official DX palette choice (0 standard deep blue / 1 official DX); applied on
			// the next launch, when AstroDXApp calls ArcadeMenuStyle.ApplyPalette before the menu builds.
			RightDropdown(UiText.MenuPalette, "Menu palette", 2, i => _labels.Get(i == 1 ? UiText.PaletteOfficialDx : UiText.PaletteStandard),
				i => { var current = _settingsValues?.MenuPalette ?? 0; MenuPaletteCycle?.Invoke((i - current + 2) % 2); },
				() => MenuPaletteCycle?.Invoke(-1), () => MenuPaletteCycle?.Invoke(1));
			_settingRowsLeft.Add((4, BuildCoverOpacityRow(panel, leftX)));
			BuildCabinetPositionDiagram(panel);
			ApplySettingsPage();

			status = Arcade.Display(panel, "Status", "", 25, TextAnchor.MiddleCenter,
				new Vector2(990f, 52f), new Vector2(140f, -344f), Arcade.Muted, 18);
			Button(panel, "Back", UiText.BackToSongs, new Vector2(340f, 48f), new Vector2(-530f, -405f), () => BackRequested?.Invoke(), 32);
			Button(panel, "Recenter", UiText.Recenter, new Vector2(340f, 48f), new Vector2(198f, -405f), () => RecenterRequested?.Invoke(), 32);
			Arcade.Paint(Button(panel, "Background", UiText.Background, new Vector2(340f, 48f), new Vector2(-166f, -405f),
				() => ThemesRequested?.Invoke(), 32), Arcade.Cyan, Arcade.Ink);
			Arcade.Paint(Button(panel, "DeveloperPage", UiText.DeveloperTools, new Vector2(308f, 48f),
				new Vector2(546f, -405f), () => ShowPanel(UiPanel.DeveloperSettings), 30), Arcade.Lilac, Arcade.Ink);
			return panel;
		}

		/// <summary>Enable the hand-level console for the floating menu, not the cabinet screen.</summary>
		public void SetSpatialMenu(bool enabled)
		{
			if (_spatialMenu == enabled)
				return;
			_spatialMenu = enabled;
			RefreshQuickNav();
		}

		void RefreshQuickNav()
		{
			bool mainMenu = Current == UiPanel.Library || Current == UiPanel.Difficulty ||
			                Current == UiPanel.Settings || Current == UiPanel.Skins ||
			                Current == UiPanel.Themes || Current == UiPanel.DeveloperSettings;
			bool show = _spatialMenu && mainMenu && !_pauseEditor.gameObject.activeInHierarchy;
			UiBuilder.SetActive(_quickLibrary.gameObject, show && Current == UiPanel.Library);
			UiBuilder.SetActive(_quickSettings.gameObject, show && Current == UiPanel.Settings);
			UiBuilder.SetActive(_quickNav.gameObject, show);
			RefreshQuickActions();
		}

		void RefreshQuickActions()
		{
			if (_quickStart == null || !_quickNav.gameObject.activeSelf)
				return;

			if (Current == UiPanel.Library)
			{
				_quickPrevSong.interactable = _previousSongPage.interactable;
				_quickNextSong.interactable = _nextSongPage.interactable;
				_quickStart.interactable = _startButton.gameObject.activeSelf && _startButton.interactable;
			}

		}

		// ---------------------------------------------------------------- pause placement
		/// <summary>
		///     Pause placement page: the in-play HUD drawn as a smaller board so the pause button can be
		///     tapped into place or dragged there, next to its preset cells, per-axis sliders, − / + nudges
		///     and reset. Built once at startup; the board takes the saved position when the page opens.
		/// </summary>
		RectTransform BuildPauseEditor(RectTransform panel)
		{
			var editor = Arcade.Panel(panel, "LayoutEditor", Arcade.Tint,
				new Vector2(UiTheme.DesignWidth, UiTheme.DesignHeight), Vector2.zero).rectTransform;
			editor.GetComponent<Image>().raycastTarget = true;
			_pauseEditor = editor;

			Label(editor, "PauseTitle", UiText.PausePlacement, 42, TextAnchor.MiddleLeft,
				new Vector2(760f, 64f), new Vector2(-390f, 398f), Arcade.Ink, 24);
			var hint = Label(editor, "PauseHint", UiText.PausePlacementHint, 26, TextAnchor.MiddleLeft,
				new Vector2(1000f, 56f), new Vector2(-270f, 344f), Arcade.Muted, 18);
			hint.raycastTarget = false;

			// Editor and gameplay use the same normalized board coordinates. The gameplay
			// pause canvas is independent of the overhead score HUD.
			Arcade.Panel(editor, "BoardFrame", Arcade.Lilac, PauseBoardSize + new Vector2(16f, 16f),
				PauseBoardPosition);
			var board = Arcade.Panel(editor, "Board", Arcade.Paper, PauseBoardSize, PauseBoardPosition).rectTransform;
			board.GetComponent<Image>().raycastTarget = true;

			var content = UiBuilder.CreateRect(board, "HudContent");
			content.sizeDelta  = new Vector2(UiTheme.DesignWidth, UiTheme.DesignHeight);
			content.localScale = Vector3.one * PauseBoardScale;

			Arcade.Circle(content, "GameplayDisc", Arcade.Ink, 650f, new Vector2(0f, -15f));
			Arcade.Circle(content, "JudgementRing", Arcade.Cyan, 590f, new Vector2(0f, -15f));
			Arcade.Circle(content, "RingInterior", Arcade.Blue, 554f, new Vector2(0f, -15f));
			Arcade.Display(content, "ScorePreview", "100.0000%", 50, TextAnchor.MiddleCenter,
				new Vector2(550f, 76f), new Vector2(0f, 330f), Arcade.Ink);
			Arcade.Display(content, "ComboPreview", "128", 52, TextAnchor.MiddleCenter,
				new Vector2(320f, 80f), new Vector2(0f, -15f), Arcade.White);
			var marker = Arcade.Panel(content, "Preview", Arcade.Ink, PausePlacement.ButtonSize,
				PausePlacement.Current);
			marker.raycastTarget = false;
			var glyph = Arcade.Display(marker.transform, "Glyph", "Ⅱ", 36, TextAnchor.MiddleCenter,
				PausePlacement.ButtonSize, Vector2.zero, Arcade.White);
			glyph.raycastTarget = false;
			_pauseMarker = marker.rectTransform;
			_pauseMarker.SetAsLastSibling();

			_pauseSurface = editor.gameObject.AddComponent<PausePlacementSurface>();
			_pauseSurface.Marker = _pauseMarker;
			_pauseSurface.Content = content;
			_pauseSurface.PositionChanged = OnPausePositionChanged;

			BuildPauseControls(editor);
			OnPausePositionChanged(PausePlacement.Current);
			editor.gameObject.SetActive(false);
			return editor;
		}

		/// <summary>Preset cells, the two position sliders, reset and OK beside the pause board.</summary>
		void BuildPauseControls(RectTransform editor)
		{
			Arcade.Panel(editor, "PauseControls", Arcade.Paper, PauseCardSize, PauseCardPosition);

			var presets = Label(editor, "PausePresets", UiText.PausePresets, 26, TextAnchor.MiddleLeft,
				new Vector2(200f, 34f), new Vector2(550f, 290f), Arcade.Muted);
			presets.raycastTarget = false;

			for (var i = 0; i < PausePlacement.Presets.Length; i++)
			{
				var index = i;
				var cell = Arcade.Button(editor, "Preset" + i, string.Empty, new Vector2(100f, 68f),
					PausePresetCellPosition(i), () => ApplyPausePreset(index), 20);
				_pausePresetCells[i] = cell;
				// The bar inside a cell is the pause button at that preset, so the grid reads as a board.
				_pausePresetBars[i] = Arcade.Panel(cell.transform, "Bar", Arcade.Ink, new Vector2(34f, 11f),
					PausePresetBarOffset(i));
			}

			Arcade.Panel(editor, "PauseDivider", Arcade.Lilac, new Vector2(320f, 3f), new Vector2(610f, 104f));

			Arcade.Display(editor, "PauseXLabel", "X", 26, TextAnchor.MiddleLeft,
				new Vector2(40f, 34f), new Vector2(460f, 72f), Arcade.Muted);
			_pauseHorizontalValue = Arcade.Display(editor, "PauseXValue", "", 26, TextAnchor.MiddleRight,
				new Vector2(170f, 34f), new Vector2(700f, 72f), Arcade.Blue, 18);
			Arcade.Display(editor, "PauseYLabel", "Y", 26, TextAnchor.MiddleLeft,
				new Vector2(40f, 34f), new Vector2(460f, -14f), Arcade.Muted);
			_pauseVerticalValue = Arcade.Display(editor, "PauseYValue", "", 26, TextAnchor.MiddleRight,
				new Vector2(170f, 34f), new Vector2(700f, -14f), Arcade.Blue, 18);

			_pauseHorizontal = BuildPauseTrack(editor, "PauseXTrack", new Vector2(614f, 30f),
				new Vector2(-PausePlacement.NudgeStep, 0f), new Vector2(PausePlacement.NudgeStep, 0f),
				PausePlacement.HorizontalLimit);
			_pauseVertical = BuildPauseTrack(editor, "PauseYTrack", new Vector2(614f, -52f),
				new Vector2(0f, -PausePlacement.NudgeStep), new Vector2(0f, PausePlacement.NudgeStep),
				PausePlacement.VerticalLimit);

			Arcade.Paint(Button(editor, "PauseReset", UiText.PauseReset, new Vector2(300f, 58f),
				new Vector2(610f, -118f), ResetPause, 30), Arcade.Lilac, Arcade.Ink);

			Arcade.Paint(Arcade.Button(editor, "Done", "OK", new Vector2(280f, 64f),
				new Vector2(610f, -360f), () => { editor.gameObject.SetActive(false); RefreshQuickNav(); }, 32), Arcade.Cyan, Arcade.Ink);

			var guide = Label(editor, "Guide", UiText.ArcadeGuide, 24, TextAnchor.UpperLeft,
				new Vector2(960f, 100f), new Vector2(-290f, -360f), Arcade.Muted, 16);
			guide.raycastTarget = false;

			_pauseHorizontal.ValueChanged = value =>
				_pauseSurface.SetPosition(new Vector2(value, _pauseSurface.Position.y), commit: false);
			_pauseVertical.ValueChanged = value =>
				_pauseSurface.SetPosition(new Vector2(_pauseSurface.Position.x, value), commit: false);
		}

		/// <summary>A drag track with a − and a + nudge at its ends; the knob follows the value.</summary>
		PausePlacementSlider BuildPauseTrack(RectTransform editor, string id, Vector2 position,
			Vector2 minusStep, Vector2 plusStep, float limit)
		{
			Arcade.Paint(Arcade.Button(editor, id + "Minus", "−", new Vector2(60f, 44f),
				position + new Vector2(-144f, 0f), () => NudgePause(-minusStep), 30), Arcade.Lilac, Arcade.Ink);
			Arcade.Paint(Arcade.Button(editor, id + "Plus", "+", new Vector2(60f, 44f),
				position + new Vector2(144f, 0f), () => NudgePause(plusStep), 30), Arcade.Cyan, Arcade.Ink);

			Image track = Arcade.Panel(editor, id, Arcade.Lilac, new Vector2(220f, 22f), position);
			track.raycastTarget = true;

			Image fill = Arcade.Panel(track.rectTransform, "Fill", Arcade.Blue, new Vector2(2f, 14f), Vector2.zero);
			var fillRect = fill.rectTransform;
			fillRect.anchorMin = new Vector2(0f, 0.5f);
			fillRect.anchorMax = new Vector2(0f, 0.5f);
			fillRect.pivot = new Vector2(0f, 0.5f);
			fillRect.anchoredPosition = Vector2.zero;

			var knob = Arcade.Circle(track.rectTransform, "Knob", Arcade.Ink, 30f, Vector2.zero);

			var slider = track.gameObject.AddComponent<PausePlacementSlider>();
			slider.Knob = knob.rectTransform;
			slider.Fill = fillRect;
			slider.Min = -limit;
			slider.Max = limit;
			slider.Committed = PausePlacement.Commit;
			return slider;
		}

		/// <summary>Jumps the preview to one of the preset cells and remembers it.</summary>
		void ApplyPausePreset(int index)
		{
			_pauseSurface.SetPosition(PausePlacement.Presets[index]);
		}

		void NudgePause(Vector2 step) => _pauseSurface.Nudge(step);

		void ResetPause() => _pauseSurface.ResetPosition();

		/// <summary>Opens the page over the settings with the saved position instead of a stale preview.</summary>
		void OpenPauseEditor()
		{
			CloseDropdown();
			_pauseSurface.Load();
			_pauseEditor.SetAsLastSibling();
			_pauseMarker.SetAsLastSibling(); // above the guide and the controls, for touches
			_pauseEditor.gameObject.SetActive(true);
			RefreshQuickNav();
		}

		/// <summary>Moves the sliders, the X / Y readout and the lit preset cell to the marker's position.</summary>
		void OnPausePositionChanged(Vector2 position)
		{
			if (_pauseHorizontal != null)
				_pauseHorizontal.SetValue(position.x);
			if (_pauseVertical != null)
				_pauseVertical.SetValue(position.y);
			if (_pauseHorizontalValue != null)
				_pauseHorizontalValue.text = Mathf.RoundToInt(position.x).ToString("+0;-0;0");
			if (_pauseVerticalValue != null)
				_pauseVerticalValue.text = Mathf.RoundToInt(position.y).ToString("+0;-0;0");

			for (var i = 0; i < _pausePresetCells.Length; i++)
			{
				bool selected = (PausePlacement.Presets[i] - position).sqrMagnitude < 1f;
				Arcade.SetSelected(_pausePresetCells[i], selected);
				if (_pausePresetBars[i] != null)
					_pausePresetBars[i].color = selected ? Arcade.White : Arcade.Ink;
			}
		}

		/// <summary>Preset cell centre: the 3 x 2 grid that mirrors <see cref="PausePlacement.Presets" />.</summary>
		static Vector2 PausePresetCellPosition(int index) => new(
			500f + index % 3 * 110f, index < 3 ? 232f : 156f);

		/// <summary>Bar offset inside a preset cell: the HUD position normalised to the board's limits.</summary>
		static Vector2 PausePresetBarOffset(int index) => new(
			PausePlacement.Presets[index].x / PausePlacement.HorizontalLimit * 30f,
			PausePlacement.Presets[index].y / PausePlacement.VerticalLimit * 22f);
		/// <summary>
		///     Hidden developer page reached from the discreet button in the settings page corner. It holds
		///     the wide-window switch used to debug charts on a slow machine; nothing here changes the
		///     shipped judgement, which stays the standard ladder.
		/// </summary>
		RectTransform BuildDeveloperSettings()
		{
			var panel = BuildBase("DeveloperPanel", UiText.DeveloperTools);
			BuildTopNavTabs(panel, UiPanel.Settings);

			var card = Arcade.Panel(panel, "DeveloperCard", Arcade.Tint, new Vector2(1100f, 420f), new Vector2(0f, 40f));
			Label(panel, "WideWindowLabel", UiText.WideWindow, 34, TextAnchor.MiddleLeft,
				new Vector2(420f, 50f), new Vector2(-300f, 150f), Arcade.Ink);
			Arcade.Paint(Arcade.Button(panel, "WideWindowMinus", "−", new Vector2(84f, 52f),
				new Vector2(120f, 150f), () => CycleWideWindow(-1), 34), Arcade.Lilac, Arcade.Ink);
			_settingValueAliases.Add((UiText.WideWindow, Arcade.Display(panel, "WideWindowValue", "", 30,
				TextAnchor.MiddleCenter, new Vector2(190f, 52f), new Vector2(250f, 150f), Arcade.Blue, 18)));
			Arcade.Paint(Arcade.Button(panel, "WideWindowPlus", "+", new Vector2(84f, 52f),
				new Vector2(380f, 150f), () => CycleWideWindow(1), 34), Arcade.Cyan, Arcade.Ink);

			Arcade.Paint(Button(panel, "JudgementTest", UiText.JudgementTest, new Vector2(420f, 62f),
				new Vector2(-230f, -107f), () => JudgementTestRequested?.Invoke(), 30), Arcade.Cyan, Arcade.Ink);
			Arcade.Paint(Button(panel, "PlayTutorial", UiText.PlayTutorial, new Vector2(420f, 62f),
				new Vector2(230f, -107f), () => TutorialRequested?.Invoke(), 30), Arcade.Yellow, Arcade.Ink);

			var hint = Label(panel, "WideWindowHint", UiText.WideWindowHint, 28, TextAnchor.UpperLeft,
				new Vector2(940f, 150f), new Vector2(0f, -20f), Arcade.Muted, 18);
			hint.raycastTarget = false;
			card.raycastTarget = false;

			Button(panel, "Back", UiText.Back, new Vector2(340f, 48f), new Vector2(-166f, -405f),
				() => SettingsRequested?.Invoke(), 32);
			return panel;
		}

		static UiText DeviceName(int value) => value == 1 ? UiText.GameplayHands : value == 2 ? UiText.GameplayControllers : UiText.Auto;

		void CycleWideWindow(int delta)
		{
			WideWindowCycle?.Invoke(delta);
			RefreshSettingsValues();
		}
		const float SettingsCardCenter = 371f;
		const float SettingsCardWidth = 713f;
		const float SettingsTopY = 229f;
		const float SettingsStep = 58f;
		static readonly UiText[] CategoryNames = { UiText.CategoryPlay, UiText.CategoryAudio, UiText.CategoryGraphics, UiText.CategoryCabinet, UiText.CategoryInterface };
		readonly Button[] _mainCategoryButtons = new Button[5];
		readonly Button[] _quickCategoryButtons = new Button[5];
		Text _settingsCategoryTitle;
		RectTransform _cabinetDiagram, _cabinetDiagramMarker;
		Text _cabinetDiagramReadout;

		static int SettingsCategory(UiText key) => key switch
		{
			UiText.MusicVolume or UiText.HitSound or UiText.ButtonSound => 1,
			UiText.Graphics or UiText.RenderScale or UiText.Msaa or UiText.Foveation or UiText.ReducedEffects => 2,
			UiText.CabinetTheme or UiText.MirrorRight or UiText.CabinetLight or UiText.BoardRadius or
			UiText.BoardDistance or UiText.BoardHeight => 3,
			UiText.Language or UiText.MenuStyle or UiText.MenuPalette or UiText.CoverOpacity or
			UiText.DisplayMode or UiText.CenterHud or UiText.ScreenDim => 4,
			_ => 0
		};

		void BuildCategoryButtons(Transform parent, Button[] buttons, float y, float pitch, float width, float height)
		{
			for (int i = 0; i < buttons.Length; i++)
			{
				int category = i;
				buttons[i] = Button(parent, "Category" + i, CategoryNames[i], new Vector2(width, height),
					new Vector2((i - 2) * pitch, y), () => SelectSettingsCategory(category), 30);
			}
		}

#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
		internal int DebugSettingsCategory => _settingsPage;
		internal void DebugSelectSettingsCategory(int page) => SelectSettingsCategory(page);
#endif

		void SelectSettingsCategory(int page)
		{
			CloseDropdown();
			_settingsPage = page;
			ApplySettingsPage();
		}

		void ApplySettingsPage()
		{
			ApplySettingsPageSide(_settingRowsLeft);
			ApplySettingsPageSide(_settingRowsRight);
			_settingsCategoryTitle.text = _labels.Get(CategoryNames[_settingsPage]);
			if (_arcadeMode && Current == UiPanel.Settings)
				_arcadeUpperSubtitle.text = _settingsCategoryTitle.text;
			UiBuilder.SetActive(_cabinetDiagram.gameObject, _settingsPage == 3);
			for (int i = 0; i < CategoryNames.Length; i++)
			{
				Arcade.SetSelected(_mainCategoryButtons[i], i == _settingsPage);
				if (_quickCategoryButtons[i] != null)
					Arcade.SetSelected(_quickCategoryButtons[i], i == _settingsPage);
			}
		}

		void ApplySettingsPageSide(List<(int Page, RectTransform[] Parts)> rows)
		{
			int shown = 0;
			foreach (var (page, parts) in rows)
			{
				bool visible = page == _settingsPage;
				float delta = SettingsTopY - shown * SettingsStep - parts[0].anchoredPosition.y;
				foreach (RectTransform part in parts)
				{
					UiBuilder.SetActive(part.gameObject, visible);
					if (visible && delta != 0f)
						part.anchoredPosition += new Vector2(0f, delta);
				}
				if (visible) shown++;
			}
		}

		static readonly float[] CabinetRadiusPresets = { 0.24f, 0.32f, 0.45f, 0.60f };
		RectTransform _radiusPopup;

		void BuildRadiusInput(RectTransform panel)
		{
			_radiusPopup = Arcade.Panel(panel, "BoardRadiusInput", Arcade.Tint,
				new Vector2(620f, 190f), new Vector2(SettingsCardCenter, 10f)).rectTransform;
			_radiusPopup.GetComponent<Image>().raycastTarget = true;
			Label(_radiusPopup, "Title", UiText.RadiusInputHint, 27, TextAnchor.MiddleCenter,
				new Vector2(570f, 50f), new Vector2(0f, 60f), Arcade.Ink, 19);
			var box = Arcade.Panel(_radiusPopup, "Value", Arcade.Paper, new Vector2(325f, 62f), new Vector2(-111f, -8f));
			box.raycastTarget = true;
			var text = Arcade.Display(box.transform, "Text", "", 34, TextAnchor.MiddleCenter,
				new Vector2(300f, 56f), Vector2.zero, Arcade.Ink, 22);
			_radiusInput = box.gameObject.AddComponent<InputField>();
			_radiusInput.targetGraphic = box;
			_radiusInput.textComponent = text;
			_radiusInput.contentType = InputField.ContentType.DecimalNumber;
			_radiusInput.keyboardType = TouchScreenKeyboardType.NumbersAndPunctuation;
			_radiusInput.characterLimit = 8;
			Arcade.Button(_radiusPopup, "Apply", "OK", new Vector2(156f, 62f),
				new Vector2(177f, -8f), ApplyRadiusInput, 32);
			Button(_radiusPopup, "Cancel", UiText.Back, new Vector2(170f, 42f),
				new Vector2(177f, -66f), CloseDropdown, 24);
			_radiusPopup.gameObject.SetActive(false);
		}

		void OpenRadiusInput()
		{
			_radiusInput.SetTextWithoutNotify((_settingsValues?.BoardRadius ?? 0.32f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
			_radiusPopup.SetAsLastSibling();
			_radiusPopup.gameObject.SetActive(true);
			_activeDropdown = _radiusPopup;
			_radiusInput.ActivateInputField();
		}

		void ApplyRadiusInput()
		{
			var culture = System.Globalization.CultureInfo.InvariantCulture;
			if (!float.TryParse(_radiusInput.text.Replace(',', '.'), System.Globalization.NumberStyles.Float, culture, out float radius) ||
			    float.IsNaN(radius) || float.IsInfinity(radius))
				return;
			CloseDropdown();
			BoardRadiusChanged?.Invoke(Mathf.Clamp(radius, 0.20f, 1.20f));
		}

		RectTransform[] BuildCoverOpacityRow(RectTransform panel, float x)
		{
			const float y = SettingsTopY;
			var surface = Arcade.Panel(panel, "Cover opacitySurface", Arcade.Paper, new Vector2(650f, 54f), new Vector2(x, y)).rectTransform;
			var label = Label(panel, "Cover opacityLabel", UiText.CoverOpacity, 33, TextAnchor.MiddleLeft,
				new Vector2(250f, 54f), new Vector2(x - 178f, y), Arcade.Ink, 22);
			var track = Arcade.Panel(panel, "Cover opacitySlider", Arcade.Lilac, new Vector2(234f, 42f), new Vector2(x + 77f, y));
			track.raycastTarget = true;
			var knob = Arcade.Circle(track.transform, "Knob", Arcade.Blue, 32f, Vector2.zero);
			_coverOpacityTrack = track.gameObject.AddComponent<PausePlacementSlider>();
			_coverOpacityTrack.Min = 0f;
			_coverOpacityTrack.Max = 1f;
			_coverOpacityTrack.Knob = knob.rectTransform;
			var value = Arcade.Display(panel, "Cover opacityValue", "", 30, TextAnchor.MiddleCenter,
				new Vector2(102f, 54f), new Vector2(x + 254f, y), Arcade.Ink, 22);
			_settingValues[UiText.CoverOpacity] = value;
			_coverOpacityTrack.ValueChanged = opacity =>
			{
				value.text = Mathf.RoundToInt(opacity * 100f) + "%";
				CoverArtOpacityChanged?.Invoke(opacity);
			};
			_coverOpacityTrack.Committed = () => CoverArtOpacityCommitted?.Invoke();
			return new[] { surface, label.rectTransform, track.rectTransform, value.rectTransform };
		}

		void BuildCabinetPositionDiagram(RectTransform panel)
		{
			_cabinetDiagram = Arcade.Panel(panel, "CabinetPositionDiagram", Arcade.Ink,
				new Vector2(650f, 400f), new Vector2(-SettingsCardCenter, 32f)).rectTransform;
			Label(_cabinetDiagram, "Title", UiText.CabinetPositionDiagram, 31, TextAnchor.MiddleCenter,
				new Vector2(600f, 48f), new Vector2(0f, 164f), Arcade.White, 22);
			Arcade.Panel(_cabinetDiagram, "Floor", Arcade.Muted, new Vector2(550f, 3f), new Vector2(0f, -112f));
			Arcade.Circle(_cabinetDiagram, "PlayerEye", Arcade.White, 32f, new Vector2(-225f, 76f));
			Arcade.Panel(_cabinetDiagram, "Player", Arcade.Muted, new Vector2(24f, 145f), new Vector2(-225f, -38f));
			_cabinetDiagramMarker = Arcade.Panel(_cabinetDiagram, "Cabinet", Arcade.Cyan, new Vector2(56f, 70f), Vector2.zero).rectTransform;
			_cabinetDiagramReadout = Arcade.Display(_cabinetDiagram, "Dimensions", "", 24, TextAnchor.MiddleCenter,
				new Vector2(610f, 50f), new Vector2(0f, -160f), Arcade.White, 18);
			Label(_cabinetDiagram, "TrackingRecommendation", UiText.TrackingRecommendation, 24, TextAnchor.MiddleCenter,
				new Vector2(360f, 38f), new Vector2(36f, 115f), Arcade.Cyan, 18);
			RefreshCabinetPositionDiagram(new AstroDXSettings());
		}

		void RefreshCabinetPositionDiagram(AstroDXSettings settings)
		{
			_cabinetDiagramMarker.anchoredPosition = new Vector2(
				Mathf.Lerp(-130f, 215f, Mathf.InverseLerp(0.3f, 2f, settings.BoardDistance)),
				Mathf.Lerp(-68f, 104f, Mathf.InverseLerp(-1f, 0.5f, settings.BoardVerticalOffset)));
			_cabinetDiagramMarker.sizeDelta = Vector2.one * Mathf.Lerp(38f, 105f,
				Mathf.InverseLerp(0.2f, 1.2f, settings.BoardRadius));
			_cabinetDiagramReadout.text = $"{_labels.Get(UiText.BoardDistance)} {settings.BoardDistance:0.00} m  ·  " +
				$"{_labels.Get(UiText.BoardHeight)} {settings.BoardVerticalOffset:+0.00;-0.00;0.00} m";
		}

		// Kept as direct children of the settings panel with the historic names: tests and the
		// value refresh address them by panel path. The row group carries all five so paging
		// moves them together.
		RectTransform[] BuildSettingRowAt(RectTransform panel, UiText key, string id, float centerX, float y, Action minus, Action plus)
		{
			RectTransform surface = Arcade.Panel(panel, id + "Surface", Arcade.Paper, new Vector2(650f, 54f), new Vector2(centerX, y)).rectTransform;
			Label(panel, id + "Label", key, 33, TextAnchor.MiddleLeft,
				new Vector2(258f, 54f), new Vector2(centerX - 174f, y), Arcade.Ink, 24);
			var previous = Arcade.Button(panel, id + "Minus", "−", new Vector2(74f, 48f), new Vector2(centerX - 3f, y), minus, 38);
			Arcade.Paint(previous, Arcade.Lilac, Arcade.Ink);

			_settingValues[key] = Arcade.Display(panel, id + "Value", "", 31, TextAnchor.MiddleCenter,
				new Vector2(180f, 54f), new Vector2(centerX + 132f, y), Arcade.Blue, 22);

			var next = Arcade.Button(panel, id + "Plus", "+", new Vector2(74f, 48f), new Vector2(centerX + 272f, y), plus, 38);
			Arcade.Paint(next, Arcade.Cyan, Arcade.Ink);

			return new[]
			{
				surface,
				(RectTransform)panel.Find(id + "Label"),
				(RectTransform)previous.transform,
				(RectTransform)_settingValues[key].transform,
				(RectTransform)next.transform
			};
		}
		void CloseDropdown()
		{
			if (_activeDropdown != null)
			{
				// Closing stays immediate; the popup is put back to rest first, so a half-finished
				// open animation can never linger on the hidden panel.
				EndPopupAnimation(_activeDropdown);
				if (_activeDropdown == _radiusPopup) _radiusInput.DeactivateInputField();
				UiBuilder.SetActive(_activeDropdown.gameObject, false);
				_activeDropdown = null;
			}
		}

		/// <summary>
		///     Builds a dropdown setting row: the same five-control group as a stepper row
		///     (Surface/Label/Minus/Value/Plus, so the pager moves and hides it identically),
		///     but the value cell is a button that opens a popup listing the value's options.
		///     Choosing an option fires onSelect(index), which cycles from the current value to
		///     the chosen one. Only one popup is open at a time; it closes on selection, page
		///     flip and panel switch.
		/// </summary>
		RectTransform[] BuildDropdownRowAt(RectTransform panel, UiText key, string id, float centerX, float y,
			int optionCount, Func<int, string> optionGetter, Action<int> onSelect, Action minus, Action plus)
		{
			RectTransform surface = Arcade.Panel(panel, id + "Surface", Arcade.Paper, new Vector2(650f, 54f), new Vector2(centerX, y)).rectTransform;
			Label(panel, id + "Label", key, 33, TextAnchor.MiddleLeft,
				new Vector2(258f, 54f), new Vector2(centerX - 174f, y), Arcade.Ink, 24);
			var previous = Arcade.Button(panel, id + "Minus", "−", new Vector2(74f, 48f), new Vector2(centerX - 3f, y), minus, 38);
			Arcade.Paint(previous, Arcade.Lilac, Arcade.Ink);

			// The value cell is a button that toggles the option popup; its transform is captured
			// so the popup can follow the row wherever the settings pager re-flows it.
			var valueTransform = default(RectTransform);
			var valueButton = Arcade.Button(panel, id + "Value", "", new Vector2(180f, 54f), new Vector2(centerX + 132f, y),
				() => ToggleDropdown(key, valueTransform), 31);
			valueTransform = (RectTransform)valueButton.transform;
			Arcade.Paint(valueButton, Arcade.Blue, Color.white);
			_settingValues[key] = valueButton.GetComponentInChildren<Text>();

			var next = Arcade.Button(panel, id + "Plus", "+", new Vector2(74f, 48f), new Vector2(centerX + 272f, y), plus, 38);
			Arcade.Paint(next, Arcade.Cyan, Arcade.Ink);

			// The popup itself: a hidden panel child, stacked above the row's controls. It is
			// repositioned each time it opens, so it never depends on the row's re-flowed y.
			float itemHeight = 48f;
			float dropdownHeight = optionCount * itemHeight + 8f;
			var dropdown = Arcade.Panel(panel, id + "Dropdown", Arcade.Tint, new Vector2(442f, dropdownHeight),
				new Vector2(centerX + 132f, y)).rectTransform;
			dropdown.gameObject.SetActive(false);

			var optionLabels = new Text[optionCount];
			for (int i = 0; i < optionCount; i++)
			{
				int index = i;
				float optionY = dropdownHeight / 2f - 4f - (i + 0.5f) * itemHeight;
				var optionButton = Arcade.Button(dropdown, id + "Option" + i, optionGetter(i),
					new Vector2(426f, 44f), new Vector2(0f, optionY),
					() => SelectDropdownOption(key, index, onSelect), 28);
				Arcade.Paint(optionButton, Arcade.Paper, Arcade.Ink);
				optionLabels[i] = optionButton.transform.Find("Label").GetComponent<Text>();
			}

			_dropdownPanels[key] = dropdown;
			_dropdownOptions[key] = (optionGetter, optionLabels);

			return new[]
			{
				surface,
				(RectTransform)panel.Find(id + "Label"),
				(RectTransform)previous.transform,
				valueTransform,
				(RectTransform)next.transform
			};
		}

		void ToggleDropdown(UiText key, RectTransform valueTransform)
		{
			if (!_dropdownPanels.TryGetValue(key, out RectTransform dropdown))
				return;

			if (_activeDropdown == dropdown)
			{
				CloseDropdown();
				return;
			}

			CloseDropdown();

			// Position above the row's value button; if that would poke above the settings card,
			// flip below instead, then clamp inside the card either way.
			float y = valueTransform != null ? valueTransform.anchoredPosition.y : 0f;
			float half = dropdown.sizeDelta.y * 0.5f;
			float rowTop = y + 27f;
			float dropdownY = rowTop + half + 6f;
			const float cardTop = 318f;
			const float cardBottom = -302f;
			if (dropdownY + half > cardTop)
				dropdownY = y - 27f - half - 6f;
			dropdownY = Mathf.Clamp(dropdownY, cardBottom + half, cardTop - half);

			Vector2 pos = dropdown.anchoredPosition;
			float cardX = pos.x < 0f ? -SettingsCardCenter : SettingsCardCenter;
			float horizontalTravel = (SettingsCardWidth - dropdown.rect.width) * 0.5f - 12f;
			pos.x = Mathf.Clamp(pos.x, cardX - horizontalTravel, cardX + horizontalTravel);
			pos.y = dropdownY;
			dropdown.anchoredPosition = pos;

			dropdown.gameObject.SetActive(true);
			AnimatePopupOpen(dropdown);
			dropdown.SetAsLastSibling();
			_activeDropdown = dropdown;
		}

		void SelectDropdownOption(UiText key, int index, Action<int> onSelect)
		{
			CloseDropdown();
			onSelect?.Invoke(index);
		}


		public void SetSettingsValues(AstroDXSettings settings, string statusText)
		{
			_settingsValues = settings;
			_settingsStatus.text = statusText ?? string.Empty;
			if (settings == null || !RefreshLanguage(settings.Language))
				RefreshSettingsValues();
		}

		void RefreshSettingsValues()
		{
			var settings = _settingsValues;
			if (settings == null)
				return;

			RefreshCabinetPositionDiagram(settings);
			_settingsCategoryTitle.text = _labels.Get(CategoryNames[_settingsPage]);

			void Value(UiText key, string value)
			{
				if (_settingValues.TryGetValue(key, out Text text))
				{
					if (text.text != value)
						PulseValueText(text);
					text.text = value;
				}
				foreach (var alias in _settingValueAliases)
					if (alias.Key == key)
						alias.Label.text = value;
			}
			string Toggle(bool on) => _labels.Get(on ? UiText.On : UiText.Off);
			string Percent(float value) => Mathf.RoundToInt(value * 100f) + "%";

			Value(UiText.Language, UiLocalization.LanguageName(settings.Language));
			Value(UiText.TimingOffset, (settings.TimingOffsetSeconds * 1000.0).ToString("+0;-0;0") + " ms");
			Value(UiText.NoteSpeed, settings.NoteSpeed.ToString("F1"));
			Value(UiText.TouchSpeed, settings.TouchSpeed.ToString("F1"));
			Value(UiText.MusicVolume, Percent(settings.MusicVolume));
			Value(UiText.HitSound, !settings.HitSoundsEnabled || settings.HitSoundVolume <= 0.001f
				? Toggle(false) : Percent(settings.HitSoundVolume));
			Value(UiText.ButtonSound, settings.ButtonSoundVolume <= 0.001f ? Toggle(false) : Percent(settings.ButtonSoundVolume));
			Value(UiText.ScreenDim, Percent(settings.BackgroundDim));
			// Shown as both the playfield radius and the factor against the real cabinet's button
			// ring, because that factor is the number a player reads as "bigger" or "smaller".
			Value(UiText.BoardRadius, settings.BoardRadius.ToString("F2") + " m · " +
				(settings.BoardRadius / CabinetVisual.ModelButtonRingRadius).ToString("F2") + "×");
			Value(UiText.BoardDistance, settings.BoardDistance.ToString("F2") + " m");
			Value(UiText.BoardHeight, settings.BoardVerticalOffset.ToString("F2") + " m");
			Value(UiText.CabinetLight, settings.CabinetLightIntensity == 0f ? Toggle(false) : settings.CabinetLightIntensity.ToString("F2"));
			Value(UiText.Controller, _labels.Get(settings.ControllerPlayMode switch
			{
				1 => UiText.Physical,
				2 => UiText.RaySweep,
				3 => UiText.Trigger,
				_ => UiText.Auto
			}));
			Value(UiText.GameplayDevice, _labels.Get(DeviceName(settings.GameplayDevice)));
			Value(UiText.Haptics, Toggle(settings.HapticsEnabled));
			Value(UiText.CenterHud, Toggle(settings.ShowCenterDisplay));
			Value(UiText.TurnMode, _labels.Get(settings.SnapTurnEnabled ? UiText.SnapTurn : UiText.SmoothTurn));
			Value(UiText.MenuSensitivity, settings.MenuSensitivity.ToString("F1") + "×  " +
				settings.MenuDoubleTapSeconds.ToString("F2") + " s");
			Value(UiText.DisplayMode, _labels.Get(settings.DisplayMode == 1
				? UiText.DisplayScreen
				: UiText.DisplayPanel));
			Value(UiText.ReducedEffects, Toggle(settings.ReducedEffects));
			Value(UiText.NoteMotion, _labels.Get(settings.NoteMotion switch
			{
				1 => UiText.MotionSubtle,
				2 => UiText.MotionFlat,
				_ => UiText.MotionOfficial,
			}));

			Value(UiText.WideWindow, settings.WideWindow <= 0
				? _labels.Get(UiText.WideWindowOff)
				: "×" + settings.WideWindowScale.ToString("0.00") + "  " +
				  settings.WideWindow + "/" + AstroDXSettings.WideWindowSteps);
			Value(UiText.CabinetTheme, Cabinet2026Textures.GetColors((CabinetTheme2026)settings.CabinetTheme).DisplayName);
			Value(UiText.MirrorRight, Toggle(settings.MirrorRightCabinet));
			Value(UiText.Graphics, _labels.Get((GraphicsQualityPreset)settings.GraphicsQuality switch
			{
				GraphicsQualityPreset.Low => UiText.Low,
				GraphicsQualityPreset.Medium => UiText.Medium,
				GraphicsQualityPreset.High => UiText.High,
				GraphicsQualityPreset.Ultra => UiText.Ultra,
				_ => UiText.Custom
			}));
			Value(UiText.RenderScale, Percent(settings.RenderScale));
			Value(UiText.Msaa, settings.MsaaLevel <= 1 ? Toggle(false) : GraphicsQualityController.FormatMsaa(settings.MsaaLevel));
			Value(UiText.Foveation, _labels.Get(Mathf.Clamp(settings.FoveationLevel, 0, 4) switch
			{
				0 => UiText.Off,
				1 => UiText.Low,
				2 => UiText.Med,
				3 => UiText.High,
				_ => UiText.TopHigh
			}));
			Value(UiText.MenuStyle, _labels.Get(settings.MenuStyle == 1 ? UiText.MenuMaimai : UiText.MenuSpatial));
			_coverOpacityTrack.SetValue(settings.CoverArtOpacity);
			Value(UiText.CoverOpacity, Percent(settings.CoverArtOpacity));
			Value(UiText.MenuPalette, _labels.Get(settings.MenuPalette == 1 ? UiText.PaletteOfficialDx : UiText.PaletteStandard));
		}


		// ---------------------------------------------------------------- background / PICO scenes

		RectTransform BuildThemes(out Text status)
		{
			var panel = BuildBase("ThemePanel", UiText.Background);
			BuildTopNavTabs(panel, UiPanel.Settings);

			// Grid layout: 3 columns x 2 rows, 6 cards per page
			const float cardWidth = 360f;
			const float cardHeight = 240f;
			const float gapX = 30f;
			const float gapY = 30f;
			const float startX = -(cardWidth + gapX);
			const float startY = 150f;

			for (var i = 0; i < ThemeCardsPerPage; i++)
			{
				var col = i % 3;
				var row = i / 3;
				var x = startX + col * (cardWidth + gapX);
				var y = startY - row * (cardHeight + gapY);

				var cardIndex = i;
				// Card background
				_themeCardSurfaces[i] = Arcade.Panel(panel, "ThemeCard" + i, Arcade.Tint,
					new Vector2(cardWidth, cardHeight), new Vector2(x, y)).rectTransform;

				// Preview area: 3-color gradient using RawImage
				var previewRect = UiBuilder.CreateRect(panel, "ThemePreview" + i);
				previewRect.SetParent(panel, false);
				previewRect.anchoredPosition = new Vector2(x, y + 50f);
				previewRect.sizeDelta = new Vector2(cardWidth - 20f, 140f);
				var preview = previewRect.gameObject.AddComponent<RawImage>();
				preview.raycastTarget = false;
				_themePreviewImages[i] = preview;

				// Theme name button at bottom of card
				var button = Arcade.Button(panel, "ThemeButton" + i, "", new Vector2(cardWidth - 20f, 60f),
					new Vector2(x, y - 80f), () => ThemeSelected?.Invoke(_themePageIndex * ThemeCardsPerPage + cardIndex), 28);
				_themeCards[i] = button;

				// Badge indicator for type (will be set in SetThemes)
				Arcade.Display(button.transform, "ThemeBadge" + i, "", 18, TextAnchor.MiddleRight,
					new Vector2(100f, 24f), new Vector2(130f, 0f), Arcade.Muted, 14);
			}

			// Pagination controls
			_themePrevButton = Arcade.Button(panel, "ThemePagePrev", "‹", new Vector2(90f, 52f), new Vector2(-420f, -280f),
				() => ChangeThemePage(-1), 40);
			_themePageLabel = Arcade.Display(panel, "ThemePageLabel", "1 / 1", 28, TextAnchor.MiddleCenter,
				new Vector2(160f, 52f), new Vector2(0f, -280f), Arcade.Ink, 20);
			_themeNextButton = Arcade.Button(panel, "ThemePageNext", "›", new Vector2(90f, 52f), new Vector2(420f, -280f),
				() => ChangeThemePage(1), 40);

			status = Arcade.Display(panel, "ThemeStatus", "", 24, TextAnchor.MiddleCenter,
				new Vector2(1300f, 74f), new Vector2(0f, -340f), Arcade.Muted, 16);
			Button(panel, "Back", UiText.BackToSongs, new Vector2(360f, 66f), new Vector2(0f, -410f),
				() => BackRequested?.Invoke(), 32);
			return panel;
		}

		/// <summary>Fills the background panel; index -1 is the default passthrough room.</summary>
		public void SetThemes(System.Collections.Generic.IList<BackgroundOption> options, string statusText)
		{
			_themeOptions = options;
			_themeCount = options?.Count ?? 0;
			_themeStatus.text = statusText ?? string.Empty;
			_themePageCount = (_themeCount + ThemeCardsPerPage - 1) / ThemeCardsPerPage;
			_themePageIndex = Mathf.Clamp(_themePageIndex, 0, Mathf.Max(0, _themePageCount - 1));
			RefreshThemePage();
		}

		System.Collections.Generic.IList<BackgroundOption> _themeOptions;
		int _themeCount;

		void RefreshThemePage()
		{
			int startIndex = _themePageIndex * ThemeCardsPerPage;
			for (var i = 0; i < ThemeCardsPerPage; i++)
			{
				int optionIndex = startIndex + i;
				bool valid = optionIndex < _themeCount;
				UiBuilder.SetActive(_themeCards[i].gameObject, valid);
				UiBuilder.SetActive(_themeCardSurfaces[i].gameObject, valid);
				UiBuilder.SetActive(_themePreviewImages[i].gameObject, valid);
				if (!valid)
					continue;

				var option = _themeOptions[optionIndex];
				string badge = option.Kind switch
				{
					BackgroundKind.PicoScene => option.IsSystem ? "PICO" : _labels.Get(UiText.BackgroundCustom),
					BackgroundKind.Image => _labels.Get(UiText.BackgroundImage),
					BackgroundKind.BuiltIn => _labels.Get(UiText.BackgroundBuiltIn),
					_ => ""
				};

				// Set button label and badge
				UiBuilder.SetButtonLabel(_themeCards[i], option.Label);
				var badgeText = _themeCards[i].transform.Find("ThemeBadge" + i).GetComponent<Text>();
				badgeText.text = badge;

				var theme = option.Kind == BackgroundKind.BuiltIn && !string.IsNullOrEmpty(option.BuiltInId)
					? Content.BuiltInThemes.Find(option.BuiltInId) : null;
				_themePreviewImages[i].texture = theme != null ? PreviewFor(theme) : PlaceholderPreviewFor(option.Kind);

				Arcade.Paint(_themeCards[i], option.Kind == BackgroundKind.Default ? Arcade.Lilac : Arcade.Paper, Arcade.Ink);
			}

			// Update pagination controls
			_themePageLabel.text = _themePageCount > 0 ? $"{_themePageIndex + 1} / {_themePageCount}" : "0 / 0";
			_themePrevButton.interactable = _themePageIndex > 0;
			_themeNextButton.interactable = _themePageIndex < _themePageCount - 1;
		}

		void ChangeThemePage(int delta)
		{
			int page = Mathf.Clamp(_themePageIndex + delta, 0, Mathf.Max(0, _themePageCount - 1));
			if (page == _themePageIndex)
				return; // a flip that clamps to the same page keeps the grid at rest
			_themePageIndex = page;
			RefreshThemePage();
			BeginThemeGridFade();
		}

		/// <summary>
		///     Cache stylized background thumbnails per menu; flipping the page only rebinds textures.
		/// </summary>
		readonly System.Collections.Generic.Dictionary<string, Texture2D> _themePreviewCache = new();
		readonly System.Collections.Generic.Dictionary<BackgroundKind, Texture2D> _placeholderPreviewCache = new();

		public void ReleaseThemePreviews()
		{
			foreach (var preview in _themePreviewImages)
				if (preview != null)
					preview.texture = null;
			foreach (var texture in _themePreviewCache.Values)
				DestroyPreview(texture);
			foreach (var texture in _placeholderPreviewCache.Values)
				DestroyPreview(texture);
			_themePreviewCache.Clear();
			_placeholderPreviewCache.Clear();
		}

		static void DestroyPreview(Texture2D texture)
		{
			if (Application.isPlaying)
				UnityEngine.Object.Destroy(texture);
			else
				UnityEngine.Object.DestroyImmediate(texture);
		}

		Texture2D PreviewFor(Content.BuiltInTheme theme)
		{
			if (_themePreviewCache.TryGetValue(theme.Id, out Texture2D cached) && cached != null)
				return cached;

			const int width = 340;
			const int height = 140;
			var tex = new Texture2D(width, height, TextureFormat.RGB24, false)
			{ name = "AstroDX.ThemePreview." + theme.Id };
			var pixels = new Color32[width * height];

			Color32 sky = theme.Sky.ToColor();
			Color32 horizon = theme.Horizon.ToColor();
			Color32 ground = theme.Ground.ToColor();
			int horizonY = (int)(height * 0.52f);

			for (int y = 0; y < height; y++)
			{
				Color32 row;
				if (y < horizonY)
				{
					float t = Mathf.SmoothStep(0f, 1f, y / (float)horizonY);
					row = Color32.Lerp(ground, horizon, t);
				}
				else
				{
					float t = Mathf.SmoothStep(0f, 1f, (y - horizonY) / (float)(height - horizonY));
					row = Color32.Lerp(horizon, sky, t);
				}
				for (int x = 0; x < width; x++)
					pixels[y * width + x] = row;
			}

			// A horizon glow line, the brightest thing in the dome painter's palette.
			int glow = Mathf.Max(1, height / 28);
			for (int y = horizonY - glow; y < horizonY + glow; y++)
			{
				if (y < 0 || y >= height)
					continue;
				float falloff = 1f - Mathf.Abs(y - horizonY) / (float)glow;
				for (int x = 0; x < width; x++)
				{
					var c = pixels[y * width + x];
					int r = Mathf.Min(255, c.r + (int)(60 * falloff));
					int g = Mathf.Min(255, c.g + (int)(50 * falloff));
					int b2 = Mathf.Min(255, c.b + (int)(40 * falloff));
					pixels[y * width + x] = new Color32((byte)r, (byte)g, (byte)b2, 255);
				}
			}

			// Seed the stars so a theme has a stable thumbnail.
			if (theme.Stars > 0)
			{
				var rng = new System.Random(theme.Id.GetHashCode());
				for (int i = 0; i < theme.Stars; i++)
				{
					int x = rng.Next(width);
					int y = rng.Next(horizonY + glow, height);
					byte bright = (byte)(180 + rng.Next(76));
					pixels[y * width + x] = new Color32(bright, bright, (byte)Mathf.Min(255, bright + 20), 255);
				}
			}

			tex.SetPixels32(pixels);
			tex.Apply(false, true);
			_themePreviewCache[theme.Id] = tex;
			return tex;
		}
		Texture2D PlaceholderPreviewFor(BackgroundKind kind)
		{
			if (_placeholderPreviewCache.TryGetValue(kind, out Texture2D cached))
				return cached;
			var tex = new Texture2D(1, 1, TextureFormat.RGB24, false);
			var color = kind switch
			{
				BackgroundKind.PicoScene => new Color32(200, 220, 255, 255),
				BackgroundKind.Image => new Color32(220, 200, 255, 255),
				_ => new Color32(230, 230, 230, 255)
			};
			tex.SetPixel(0, 0, color);
			tex.Apply(false, true);
			_placeholderPreviewCache.Add(kind, tex);
			return tex;
		}

		// ---------------------------------------------------------------- pause

		RectTransform BuildPause()
		{
			var panel = BuildBase("PausePanel", UiText.Paused);
			Arcade.Panel(panel, "PauseCard", Arcade.Paper, new Vector2(1090f, 380f), new Vector2(0f, 36f));
			var size = new Vector2(470f, 98f);
			var resume = Button(panel, "Resume", UiText.Resume, size, new Vector2(-254f, 105f), () => ResumeRequested?.Invoke(), 46);
			Arcade.Paint(resume, Arcade.Yellow, Arcade.Ink);
			Button(panel, "Retry", UiText.Retry, size, new Vector2(254f, 105f), () => RetryRequested?.Invoke(), 40);
			Button(panel, "Recenter", UiText.Recenter, size, new Vector2(-254f, -33f), () => RecenterRequested?.Invoke(), 38);
			Button(panel, "Library", UiText.BackToLibrary, size, new Vector2(254f, -33f), () => BackRequested?.Invoke(), 38);
			return panel;
		}

		// ---------------------------------------------------------------- results

		readonly List<(RectTransform Rect, Vector2 BasePosition, Vector2 BaseSize,
			Vector2 ArcadePosition, Vector2 ArcadeSize)> _cabinetResultLayout = new();
		Text _cabinetResultMedal, _cabinetResultTrack, _cabinetResultLevel;
		Image _cabinetResultLevelPlate;
		RawImage _cabinetResultJacket, _cabinetResultRainbow;
		CabinetRankFoil _cabinetRankFoil;
		Outline _cabinetRankOutline, _cabinetResultScoreOutline, _cabinetResultClearOutline;
		Image _cabinetClearBanner;

		void ApplyCabinetResultLayout(bool enabled)
		{
			foreach (var item in _cabinetResultLayout)
			{
				item.Rect.anchoredPosition = enabled ? item.ArcadePosition : item.BasePosition;
				item.Rect.sizeDelta = enabled ? item.ArcadeSize : item.BaseSize;
			}

			foreach (var name in new[] { "ResultCard", "HeaderStripe", "HeaderRule", "Title", "AchievementCard", "RankRim", "ClearPill", "SongTitle" })
				UiBuilder.SetActive(_results.Find(name).gameObject, !enabled);
			_results.GetComponent<Image>().enabled = !enabled;
			UiBuilder.SetActive(_results.Find("CabinetResultArt").gameObject, enabled);
			_resultsClear.resizeTextMaxSize = enabled ? 68 : 34;
			_resultsClear.fontSize = enabled ? 68 : 34;
			_resultsAchievement.resizeTextMaxSize = enabled ? 124 : 87;
			_resultsAchievement.fontSize = enabled ? 124 : 87;
			_resultsTitle.alignment = enabled ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
			_resultsAchievement.alignment = enabled ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
			_resultsCounts.alignment = enabled ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
			_resultsTiming.alignment = enabled ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
			_resultsDx.alignment = enabled ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
			_rankDisc.GetComponent<Image>().enabled = !enabled;
			_cabinetRankOutline.enabled = enabled;
			RefreshCabinetRankFoil(enabled);
			_cabinetResultScoreOutline.enabled = enabled;
			_cabinetResultClearOutline.enabled = enabled;
			_resultsAchievement.color = enabled ? new Color(1f, 0.78f, 0.36f) : Arcade.Ink;
			_resultsClear.color = enabled ? Color.white : Arcade.Ink;
			var caption = _results.Find("AchievementLabel").GetComponent<Text>();
			caption.alignment = enabled ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
			_resultsRank.color = enabled ? new Color(1f, 0.90f, 0.48f) : Arcade.Ink;
			if (_lastScore.HasValue) RefreshCabinetResultStatus(_lastScore.Value.ClearStatus);
		}

		void RefreshCabinetRankFoil(bool arcade)
		{
			_cabinetRankFoil.enabled = arcade && (_resultsRank.text is "SSS" or "SSS+");
		}

		void RefreshCabinetResultStatus(ClearStatus status)
		{
			_resultsClear.text = !_arcadeMode ? DescribeClear(status) :
				status == ClearStatus.Failed ? "FAILED" : "CLEAR!";
			_cabinetResultClearOutline.effectColor = status == ClearStatus.Failed
				? new Color(0.21f, 0.39f, 0.64f) : new Color(0.66f, 0.25f, 0.57f);
			UiBuilder.SetActive(_cabinetResultRainbow.gameObject, status != ClearStatus.Failed);
			_cabinetResultMedal.text = status >= ClearStatus.FullCombo ? DescribeClear(status) : string.Empty;
			_cabinetClearBanner.color = status == ClearStatus.Failed
				? new Color(0.72f, 0.83f, 0.97f) : new Color(0.98f, 0.63f, 0.86f);
		}

		RectTransform BuildResults(out Text title, out Text rank, out Text achievement, out Text clear,
			out Text dx, out Text counts, out Text timing, out Text record, out Text best)
		{
			var panel = BuildBase("ResultsPanel", UiText.Results);
			var card = Arcade.Panel(panel, "ResultCard", Arcade.Paper, new Vector2(1438f, 550f), new Vector2(0f, -2f));
			// Entrance motion state: the card fades through its own canvas group (so the paper
			// keeps its color) and the rest position anchors the slide-up target.
			_resultsCard = card.rectTransform;
			_resultsCardRestPosition = _resultsCard.anchoredPosition;
			_resultsCardGroup = card.gameObject.AddComponent<CanvasGroup>();
			title = Arcade.Display(panel, "SongTitle", "", 42, TextAnchor.MiddleLeft,
				new Vector2(1320f, 70f), new Vector2(0f, 220f), Arcade.Ink, 24);
			Arcade.Circle(panel, "RankRim", Arcade.Blue, 335f, new Vector2(-456f, -23f));
			var medallion = Arcade.Circle(panel, "RankDisc", Arcade.Yellow, 295f, new Vector2(-456f, -23f));
			_rankDisc = medallion.rectTransform;
			rank = Arcade.Display(medallion.transform, "Rank", "", 118, TextAnchor.MiddleCenter,
				new Vector2(268f, 130f), new Vector2(0f, 5f), Arcade.Ink, 66);
			_cabinetRankFoil = rank.gameObject.AddComponent<CabinetRankFoil>();
			_cabinetRankFoil.enabled = false;
			_cabinetRankOutline = rank.gameObject.AddComponent<Outline>();
			_cabinetRankOutline.effectColor = new Color(0.38f, 0.18f, 0.59f);
			_cabinetRankOutline.effectDistance = new Vector2(5f, -5f);
			_cabinetRankOutline.enabled = false;

			Arcade.Panel(panel, "AchievementCard", Arcade.Tint, new Vector2(846f, 295f), new Vector2(223f, 37f));
			Label(panel, "AchievementLabel", UiText.Achievement, 27, TextAnchor.MiddleLeft,
				new Vector2(452f, 42f), new Vector2(73f, 135f), Arcade.Muted);
			achievement = Arcade.Display(panel, "Achievement", "", 87, TextAnchor.MiddleLeft,
				new Vector2(630f, 117f), new Vector2(164f, 61f), Arcade.Ink, 44);
			Arcade.Panel(panel, "ClearPill", Arcade.Cyan, new Vector2(306f, 55f), new Vector2(423f, -55f));
			_clearBadge = panel.Find("ClearPill");
			clear = Arcade.Display(panel, "ClearStatus", "", 34, TextAnchor.MiddleCenter,
				new Vector2(292f, 50f), new Vector2(423f, -55f), Arcade.Ink, 23);
			_cabinetResultClearOutline = clear.gameObject.AddComponent<Outline>();
			_cabinetResultClearOutline.effectDistance = new Vector2(4f, -4f);
			_cabinetResultClearOutline.enabled = false;
			_cabinetResultScoreOutline = achievement.gameObject.AddComponent<Outline>();
			_cabinetResultScoreOutline.effectDistance = new Vector2(4f, -4f);
			_cabinetResultScoreOutline.effectColor = new Color(0.62f, 0.27f, 0.10f);
			_cabinetResultScoreOutline.enabled = false;
			dx = Arcade.Display(panel, "DxScore", "", 34, TextAnchor.MiddleLeft,
				new Vector2(430f, 55f), new Vector2(62f, -55f), Arcade.Blue, 20);
			// Five star slots under the DX line: the official star row pops one star at a time.
			for (int i = 0; i < _resultsStarLabels.Length; i++)
			{
				_resultsStarLabels[i] = Arcade.Display(panel, "DxStar" + i, "★", 40, TextAnchor.MiddleCenter,
					new Vector2(52f, 52f), new Vector2(316f + i * 54f, -55f), Arcade.Yellow, 24);
				_resultsStarLabels[i].gameObject.SetActive(false);
			}
			counts = Arcade.Display(panel, "Judgements", "", 30, TextAnchor.MiddleLeft,
				new Vector2(846f, 61f), new Vector2(223f, -157f), Arcade.Ink, 18);
			timing = Arcade.Display(panel, "Timing", "", 27, TextAnchor.MiddleLeft,
				new Vector2(846f, 54f), new Vector2(223f, -218f), Arcade.Muted, 18);
			// Personal-best feedback: a NEW RECORD badge over the medallion, and the previous best
			// pinned under the DX line so a first clear and an improvement read differently.
			record = Arcade.Display(panel, "NewRecord", "", 40, TextAnchor.MiddleCenter,
				new Vector2(330f, 62f), new Vector2(-456f, 148f), Arcade.Yellow, 30);
			best = Arcade.Display(panel, "BestRecord", "", 26, TextAnchor.MiddleLeft,
				new Vector2(846f, 44f), new Vector2(223f, -110f), Arcade.Muted, 18);

			var retry = Button(panel, "Retry", UiText.Retry, new Vector2(372f, 78f), new Vector2(-223f, -349f), () => RetryRequested?.Invoke(), 42);
			Arcade.Paint(retry, Arcade.Yellow, Arcade.Ink);
			Button(panel, "Library", UiText.BackToLibrary, new Vector2(422f, 78f), new Vector2(224f, -349f), () => BackRequested?.Invoke(), 40);
			// The cabinet's clear banner and track stripe sit above the score; the
			// arcade result is a vertical composition, not a desktop two-column dialog.
			var art = UiBuilder.CreateRect(panel, "CabinetResultArt");
			art.SetAsFirstSibling();
			Arcade.Circle(art, "ResultField", new Color(0.98f, 0.85f, 0.50f), 1840f, Vector2.zero);
			Arcade.Circle(art, "ResultFieldInner", new Color(1f, 0.96f, 0.78f), 1770f, Vector2.zero);
			var backdrop = UiBuilder.CreateRect(art, "ClearRainbow");
			backdrop.sizeDelta = Vector2.one * 1840f;
			_cabinetResultRainbow = backdrop.gameObject.AddComponent<RawImage>();
			_cabinetResultRainbow.texture = Arcade.CabinetResultRainbow();
			_cabinetResultRainbow.raycastTarget = false;
			_cabinetClearBanner = Arcade.Panel(art, "ClearBanner", new Color(0.98f, 0.63f, 0.86f),
				new Vector2(650f, 108f), new Vector2(0f, 552f));
			_cabinetClearBanner.raycastTarget = false;
			foreach (var band in new[]
			{
				Arcade.Panel(art, "TrackStripe", new Color(0.82f, 0.91f, 1f), new Vector2(1120f, 81f), new Vector2(0f, 402f)),
				Arcade.Panel(art, "DetailStripe", new Color(0.83f, 0.94f, 1f), new Vector2(1170f, 109f), new Vector2(0f, -205f))
			})
				band.raycastTarget = false;
			_cabinetResultJacket = CreateRowCover(art, -487f);
			_cabinetResultJacket.rectTransform.anchoredPosition = new Vector2(-487f, 402f);
			_cabinetResultJacket.rectTransform.sizeDelta = Vector2.one * 76f;
			_cabinetResultTrack = Arcade.Display(art, "TrackName", "", 44, TextAnchor.MiddleCenter,
				new Vector2(740f, 74f), new Vector2(0f, 402f), Arcade.Ink, 24);
			_cabinetResultLevelPlate = Arcade.Panel(art, "TrackLevelPlate", Arcade.Lilac,
				new Vector2(150f, 66f), new Vector2(471f, 402f));
			_cabinetResultLevelPlate.raycastTarget = false;
			_cabinetResultLevel = Arcade.Display(art, "TrackLevel", "", 38, TextAnchor.MiddleCenter,
				new Vector2(145f, 63f), new Vector2(471f, 402f), Arcade.Ink, 20);

			_cabinetResultMedal = Arcade.Display(art, "ComboMedal", "", 29, TextAnchor.MiddleCenter,
				new Vector2(440f, 45f), new Vector2(0f, -81f), new Color(0.35f, 0.19f, 0.57f), 18);
			_cabinetResultMedal.raycastTarget = false;
			art.gameObject.SetActive(false);

			void Position(string name, float x, float y, float width, float height)
			{
				var rect = (RectTransform)panel.Find(name);
				_cabinetResultLayout.Add((rect, rect.anchoredPosition, rect.sizeDelta,
					new Vector2(x, y), new Vector2(width, height)));
			}

			Position("ClearStatus", 0, 552, 580, 104);
			Position("AchievementLabel", 0, 306, 350, 39);
			Position("Achievement", 0, 209, 1020, 144);
			Position("RankDisc", 0, 9, 318, 153);
			Position("DxScore", 0, -130, 750, 52);
			Position("Judgements", 0, -184, 1100, 48);
			Position("Timing", 0, -229, 1070, 44);
			Position("NewRecord", 444, -13, 312, 52);
			Position("BestRecord", -449, -13, 320, 54);
			Position("Retry", -221, -336, 360, 78);
			Position("Library", 225, -336, 422, 78);

			return panel;
		}

		public void SetResults(string title, in ScoreSnapshot score, double achievement)
			=> SetResults(title, in score, achievement, isNewRecord: false, hasPreviousBest: false, previousBest: 0.0);

		/// <summary>
		///     Shows a result, and whether it became the chart's personal best. <paramref name="hasPreviousBest" />
		///     separates "beat my earlier run" from "first clear", which read very differently.
		/// </summary>
		public void SetResults(string title, in ScoreSnapshot score, double achievement,
			bool isNewRecord, bool hasPreviousBest, double previousBest, string cabinetTrack = null,
			string difficulty = null, string level = null, Texture2D jacket = null)
		{
			_resultsTitle.text = title;
			_cabinetResultTrack.text = cabinetTrack ?? title;
			SetRowCover(_cabinetResultJacket, jacket);
			bool hasLevel = !string.IsNullOrWhiteSpace(level);
			UiBuilder.SetActive(_cabinetResultLevelPlate.gameObject, hasLevel);
			UiBuilder.SetActive(_cabinetResultLevel.gameObject, hasLevel);
			_cabinetResultLevel.text = level ?? string.Empty;
			_cabinetResultLevelPlate.color = Color.Lerp(DifficultyAccent(DifficultyIndex(difficulty)), Color.white, 0.65f);
			_lastScore = score;
			_lastAchievement = achievement;
			_resultsRecord.text = isNewRecord ? _labels.Get(hasPreviousBest ? UiText.NewRecord : UiText.FirstRecord) : string.Empty;
			_resultsBest.text = hasPreviousBest ? _labels.Format(UiText.PreviousBest, previousBest) : string.Empty;
			RefreshResults(in score, achievement);
			// Official count-up: the achievement re-rolls from 0.0000% on the next animation tick.
			_resultsCountUpElapsed = 0f;
			_resultsCountUpQueued = true;
		}

		void RefreshResults(in ScoreSnapshot score, double achievement)
		{
			_resultsRank.text = GradePalette.GetRank(achievement);
			RefreshCabinetRankFoil(_arcadeMode);
			_resultsAchievementTarget = achievement;
			// The final percentage shows immediately, so a caller that never ticks (tests,
			// language refreshes) still reads the real result; the count-up re-rolls it.
			_resultsAchievement.text = achievement.ToString("F4") + "%";
			RefreshCabinetResultStatus(score.ClearStatus);
			bool celebrated = score.ClearStatus >= ClearStatus.FullCombo && score.ClearStatus != ClearStatus.Failed;
			if (_clearBadge != null && celebrated)
			{
				_clearBadgePopT = 0f;
				_clearBadge.localScale = Vector3.one * ClearBadgePeakScale;
			}
			else if (_clearBadge != null)
				_clearBadge.localScale = Vector3.one;
			int stars = GradePalette.GetDxStars(score.DxScore, score.MaxDxScore);
			_resultsDx.text = "DX " + score.DxScore + " / " + score.MaxDxScore;
			for (int i = 0; i < _resultsStarLabels.Length; i++)
			{
				bool lit = i < stars;
				_resultsStarLabels[i].gameObject.SetActive(lit);
				_resultsStarLabels[i].transform.localScale = Vector3.one;
				if (lit)
					PulseScale(_resultsStarLabels[i].transform, DxStarBeatPeakScale, DxStarBeatSeconds, 1, DxStarBeatDelay + i * DxStarBeatSpacing);
			}
			_resultsCounts.text = _labels.Format(UiText.Judgements,
				score.CriticalPerfect, score.Perfect, score.Great, score.Good, score.Miss);
			_resultsTiming.text = _labels.Format(UiText.Timing, score.FastCount, score.LateCount,
				score.Combo, score.MaxCombo, score.JudgedNotes, score.TotalNotes);
		}

		string DescribeClear(ClearStatus status) => _labels.Get(status switch
		{
			ClearStatus.AllPerfectPlus => UiText.AllPerfectPlus,
			ClearStatus.AllPerfect     => UiText.AllPerfect,
			ClearStatus.FullComboPlus  => UiText.FullComboPlus,
			ClearStatus.FullCombo      => UiText.FullCombo,
			ClearStatus.Clear          => UiText.Clear,
			_                          => UiText.Failed
		});

		// ---------------------------------------------------------------- official dynamics

		/// <summary>Turntable speed of the track-card vinyl, in degrees per second (official maimai DX feel).</summary>
		public const float DiscSpinDegreesPerSecond = 30f;

		/// <summary>Length of the results achievement count-up from 0.0 to the real percentage.</summary>
		public const float ResultsCountUpSeconds = 1.2f;

		/// <summary>Length of the results-card slide-and-fade entrance.</summary>
		public const float ResultsEntrySeconds = 0.25f;

		/// <summary>How far below its resting spot the result card starts, in canvas pixels.</summary>
		public const float ResultsEntrySlidePixels = 30f;

		/// <summary>Scale the rank medallion stamps down from.</summary>
		public const float RankDiscStampStartScale = 1.5f;

		/// <summary>Total length of the medallion stamp: landing plus elastic overshoot settle.</summary>
		public const float RankDiscStampSeconds = 0.35f;

		/// <summary>Length of the landing phase; the remainder of the stamp is the overshoot settle.</summary>
		public const float RankDiscStampLandSeconds = 0.2f;

		/// <summary>Elastic overshoot peak the medallion springs to just after landing.</summary>
		public const float RankDiscStampOvershootScale = 1.06f;

		/// <summary>Length of one full loading-label breath (0.6 up to 1.0 and back).</summary>
		public const float LoadingBreathSeconds = 1.2f;

		/// <summary>Lowest alpha of the loading-label breath.</summary>
		public const float LoadingBreathMinAlpha = 0.6f;

		/// <summary>Highest alpha of the loading-label breath.</summary>
		public const float LoadingBreathMaxAlpha = 1f;

		/// <summary>
		///     Per-frame menu dynamics: the track-card vinyl disc keeps spinning (one shared
		///     transform, so the song card and the difficulty card stay perfectly in step) and the
		///     results achievement counts up from 0.0 to the real value and freezes on it. Call from
		///     the app's Update with the frame delta; the tick is a cheap no-op when idle.
		/// </summary>
		public void TickMenuAnimations(float deltaTime)
		{
			if (deltaTime <= 0f)
				return;

			// The angle only grows with time, so the disc never snaps back on a card refresh.
			_discSpinAngle = Mathf.Repeat(_discSpinAngle + DiscSpinDegreesPerSecond * deltaTime, 360f);
			if (_trackDisc != null && _trackDisc.gameObject.activeInHierarchy)
				_trackDisc.localRotation = Quaternion.Euler(0f, 0f, _discSpinAngle);

			TickResultsCountUp(deltaTime);
			TickResultsEntry(deltaTime);
			TickRankDiscStamp(deltaTime);
			TickLoadingBreath(deltaTime);
			TickMenuMotion(deltaTime);
			TickDifficultyAccent(deltaTime);
			TickCoverSlide(deltaTime);
			TickIdleBreath(deltaTime);
			TickClearBadgePop(deltaTime);
			TickMicroPulses(deltaTime);
		}

		void TickClearBadgePop(float deltaTime)
		{
			if (_clearBadge == null || _clearBadgePopT >= 1f)
				return;
			_clearBadgePopT = Mathf.Min(1f, _clearBadgePopT + deltaTime / ClearBadgePopSeconds);
			_clearBadge.localScale = Vector3.one * Mathf.Lerp(ClearBadgePeakScale, 1f, MotionEaseOut(_clearBadgePopT));
			if (_clearBadgePopT >= 1f)
				_clearBadge.localScale = Vector3.one;
		}

		void TickResultsCountUp(float deltaTime)
		{
			if (!_resultsCountUpQueued)
				return;

			_resultsCountUpElapsed += deltaTime;
			bool finished = _resultsCountUpElapsed >= ResultsCountUpSeconds;
			float t = Mathf.Clamp01(_resultsCountUpElapsed / ResultsCountUpSeconds);
			// Ease-out: the counter sprints from 0.0000% and gently settles on the final value.
			double shown = finished
				? _resultsAchievementTarget
				: _resultsAchievementTarget * (1.0 - (1.0 - t) * (1.0 - t));
			string text = shown.ToString("F4") + "%";
			if (_resultsAchievement.text != text)
				_resultsAchievement.text = text;
			if (finished)
				_resultsCountUpQueued = false;
		}

		// ---------------------------------------------------------------- results entry motion

		/// <summary>
		///     Arms or resets the results entrance: entering Results restarts the card slide/fade
		///     and the medallion stamp from their start poses, leaving snaps everything back to
		///     rest so the next entry always replays cleanly. The start pose is applied here, so
		///     callers that never tick still see a sane card.
		/// </summary>
		void BeginResultsEntryMotion(bool shown)
		{
			if (!shown)
			{
				_resultsEntryActive = false;
				_rankStampActive = false;
				if (_resultsCardGroup != null)
					_resultsCardGroup.alpha = 1f;
				if (_resultsCard != null)
					_resultsCard.anchoredPosition = _resultsCardRestPosition;
				if (_rankDisc != null)
					_rankDisc.localScale = Vector3.one;
				return;
			}

			_resultsEntryActive = true;
			_resultsEntryElapsed = 0f;
			_rankStampActive = true;
			_rankStampElapsed = 0f;
			if (_resultsCardGroup != null)
				_resultsCardGroup.alpha = 0f;
			if (_resultsCard != null)
				_resultsCard.anchoredPosition =
					_resultsCardRestPosition + Vector2.down * ResultsEntrySlidePixels;
			if (_rankDisc != null)
				_rankDisc.localScale = Vector3.one * RankDiscStampStartScale;
		}

		/// <summary>Result card entrance: slides up 30px to rest while alpha eases 0 to 1.</summary>
		void TickResultsEntry(float deltaTime)
		{
			if (!_resultsEntryActive)
				return;

			_resultsEntryElapsed += deltaTime;
			bool finished = _resultsEntryElapsed >= ResultsEntrySeconds;
			float t = finished ? 1f : _resultsEntryElapsed / ResultsEntrySeconds;
			// Ease-out cubic: the card rushes in and settles softly on its resting spot.
			float ease = 1f - (1f - t) * (1f - t) * (1f - t);
			if (_resultsCardGroup != null)
				_resultsCardGroup.alpha = ease;
			if (_resultsCard != null)
				_resultsCard.anchoredPosition =
					_resultsCardRestPosition + Vector2.down * (ResultsEntrySlidePixels * (1f - ease));
			if (finished)
				_resultsEntryActive = false;
		}

		/// <summary>
		///     Rank medallion stamp: eases down from 1.5 to its rest scale, then springs past it
		///     to the 1.06 overshoot peak and settles back on exactly 1.
		/// </summary>
		void TickRankDiscStamp(float deltaTime)
		{
			if (!_rankStampActive)
				return;

			_rankStampElapsed += deltaTime;
			if (_rankDisc != null)
			{
				float scale;
				if (_rankStampElapsed >= RankDiscStampSeconds)
				{
					scale = 1f;
				}
				else if (_rankStampElapsed <= RankDiscStampLandSeconds)
				{
					float u = _rankStampElapsed / RankDiscStampLandSeconds;
					float ease = 1f - (1f - u) * (1f - u) * (1f - u);
					scale = RankDiscStampStartScale + (1f - RankDiscStampStartScale) * ease;
				}
				else
				{
					float u = (_rankStampElapsed - RankDiscStampLandSeconds)
						/ (RankDiscStampSeconds - RankDiscStampLandSeconds);
					scale = 1f + (RankDiscStampOvershootScale - 1f) * Mathf.Sin(Mathf.PI * u);
				}
				_rankDisc.localScale = new Vector3(scale, scale, 1f);
			}

			if (_rankStampElapsed >= RankDiscStampSeconds)
				_rankStampActive = false;
		}

		/// <summary>
		///     Arms the loading-label breath: the label alpha oscillates 0.6 to 1.0 on a 1.2 s
		///     sine while the loading panel is up. The phase restarts on every ShowPanel(Loading).
		/// </summary>
		void BeginLoadingBreath(bool shown)
		{
			if (!shown)
				return;

			_loadingBreathElapsed = 0f;
			ApplyLoadingBreath(0f);
		}

		void TickLoadingBreath(float deltaTime)
		{
			if (Current != UiPanel.Loading)
				return;

			_loadingBreathElapsed += deltaTime;
			ApplyLoadingBreath(_loadingBreathElapsed / LoadingBreathSeconds);
		}

		void ApplyLoadingBreath(float cycles)
		{
			if (_loadingLabel == null)
				return;

			float mid = (LoadingBreathMinAlpha + LoadingBreathMaxAlpha) * 0.5f;
			float amplitude = (LoadingBreathMaxAlpha - LoadingBreathMinAlpha) * 0.5f;
			float alpha = mid + amplitude * Mathf.Sin(cycles * (2f * Mathf.PI));
			var color = _loadingLabel.color;
			color.a = alpha;
			_loadingLabel.color = color;
		}

		// ---------------------------------------------------------------- loading

		static RectTransform BuildCabinetUpperLoading(Transform parent)
		{
			var art = UiBuilder.CreateRect(parent, "CabinetUpperLoadingArt");
			void Block(string name, Color color, Vector2 size, Vector2 position)
			{
				var tile = Arcade.Panel(art, name, color, size, position);
				tile.sprite = null;
				tile.type = Image.Type.Simple;
				tile.raycastTarget = false;
			}

			var paper = new Color(1f, 0.99f, 0.95f);
			Block("Paper", paper, new Vector2(840f, 320f), Vector2.zero);
			for (int side = 0; side < 2; side++)
			{
				float sign = side == 0 ? 1f : -1f;
				for (int row = 0; row < 20; row++)
				{
					float y = row * 16f - 152f;
					// Every edge advances with the row so the stripes are parallel,
					// not vertical columns chopped off by a diagonal silhouette.
					float edge = y - 353f;
					for (int band = 0; band < 4; band++)
					{
						float start = band == 0 ? -420f : Mathf.Max(-420f, edge - (4 - band) * 28f);
						float end = edge - (3 - band) * 28f;
						if (end <= start) continue;
						Color tint = band switch
						{
							0 => new Color(0.23f, 0.81f, 0.91f),
							1 => new Color(0.36f, 0.76f, 0.95f),
							2 => new Color(0.30f, 0.91f, 0.82f),
							_ => new Color(0.57f, 0.96f, 0.87f)
						};
						Block($"Corner{side}_{row}_{band}", tint, new Vector2(end - start, 16f),
							new Vector2((start + end) * 0.5f, y) * sign);
					}
					if (row % 2 == 0 && edge >= -420f)
						Block($"EdgePixel{side}_{row}", new Color(0.57f, 0.96f, 0.87f), new Vector2(8f, 8f),
							new Vector2(edge + 4f, y + 4f) * sign);
				}
				for (int i = 0; i < 5; i++)
				{
					var dash = Arcade.Panel(art, $"Dash{side}_{i}", new Color(1f, 0.69f, 0.64f),
						new Vector2(21f, 7f), new Vector2(-236f + 16f * i, -95f + 16f * i) * sign);
					dash.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
					dash.raycastTarget = false;
				}
			}
			Arcade.Circle(art, "Ring", new Color(1f, 0.77f, 0.56f), 214f, Vector2.zero).raycastTarget = false;
			Arcade.Circle(art, "RingCenter", paper, 169f, Vector2.zero).raycastTarget = false;
			for (int i = 0; i < 8; i++)
			{
				var rotation = Quaternion.Euler(0f, 0f, 45f * i);
				var mark = Arcade.Panel(art, "RingTick" + i, paper, new Vector2(23f, 12f),
					rotation * Vector3.up * 95f);
				mark.rectTransform.localRotation = rotation;
				mark.raycastTarget = false;
			}
			return art;
		}

		RectTransform BuildLoading(out Text label)
		{
			var panel = BuildBase("LoadingPanel", UiText.Loading);
			Arcade.Panel(panel, "MessageCard", Arcade.Paper, new Vector2(1300f, 408f), new Vector2(0f, 38f));
			label = Arcade.Display(panel, "Label", _labels.Get(UiText.Loading), 48, TextAnchor.MiddleCenter,
				new Vector2(1180f, 320f), new Vector2(0f, 38f), Arcade.Ink, 24);

			Button(panel, "Back", UiText.Back, new Vector2(340f, 80f), new Vector2(0f, -348f), () => BackRequested?.Invoke());
			var art = UiBuilder.CreateRect(panel, "CabinetLoadingArt");
			art.SetAsFirstSibling();
			_cabinetLoadingArt = art.gameObject;
			Arcade.Circle(art, "MintRim", new Color(0.24f, 0.88f, 0.81f), 1840f, Vector2.zero);
			Arcade.Circle(art, "PaperDisc", new Color(1f, 0.99f, 0.95f), 1816f, Vector2.zero);
			// Opposing diagonal cyan corner fields, with a stepped pixel edge.
			for (int side = 0; side < 2; side++)
			{
				float sign = side == 0 ? 1f : -1f;
				for (int row = 0; row < 25; row++)
				for (int col = 0; col < 25; col++)
				{
					var center = new Vector2(col * 36f - 864f, row * 36f + 18f);
					float diagonal = center.y - center.x;
					if (diagonal < 1000f || (new Vector2(Mathf.Abs(center.x) + 18f,
						center.y + 18f)).sqrMagnitude > 908f * 908f)
						continue;
					var color = diagonal > 1170f ? new Color(0.23f, 0.81f, 0.91f)
						: diagonal > 1060f ? new Color(0.30f, 0.91f, 0.82f)
						: new Color(0.57f, 0.96f, 0.87f);
					var tile = Arcade.Panel(art, $"Corner{side}_{row}_{col}", color,
						new Vector2(36f, 36f), center * sign);
					tile.sprite = null;
					tile.type = Image.Type.Simple;
					tile.raycastTarget = false;
				}
			}
			var ringCenter = new Vector2(0f, 80f);
			Arcade.Circle(art, "ReadyRing", new Color(1f, 0.77f, 0.56f), 383f, ringCenter);
			Arcade.Circle(art, "ReadyCenter", new Color(1f, 0.98f, 0.91f), 303f, ringCenter);
			for (int i = 0; i < 8; i++)
			{
				var rotation = Quaternion.Euler(0f, 0f, 45f * i);
				var position = rotation * Vector3.up * 171f + (Vector3)ringCenter;
				var mark = Arcade.Panel(art, "ReadyTick" + i, new Color(1f, 0.95f, 0.78f),
					new Vector2(39f, 25f), position);
				mark.rectTransform.localRotation = rotation;
				mark.raycastTarget = false;
			}
			for (int i = 0; i < 6; i++)
			{
				var position = new Vector2(-400f + i * 43f, -465f + i * 43f);
				for (int side = 0; side < 2; side++)
				{
					var stripe = Arcade.Panel(art, $"PeachStripe{side}_{i}", new Color(1f, 0.69f, 0.64f),
						new Vector2(48f, 15f), side == 0 ? position : -position);
					stripe.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
					stripe.raycastTarget = false;
				}
			}
			_cabinetLoadingArt.SetActive(false);
			return panel;
		}

		void ApplyCabinetLoadingLayout()
		{
			bool transition = _arcadeMode && _cabinetLoadingTransition;
			UiBuilder.SetActive(_cabinetLoadingArt, transition);
			foreach (var name in new[] { "MessageCard", "Title", "HeaderStripe", "HeaderRule" })
				UiBuilder.SetActive(_loading.Find(name).gameObject, !transition);
			_loading.GetComponent<Image>().enabled = !transition;
			_loadingLabel.rectTransform.anchoredPosition = new Vector2(0f, transition ? -180f : 38f);
			_loadingLabel.rectTransform.sizeDelta = new Vector2(1180f, transition ? 110f : 320f);
		}

		public void SetLoading(string text, bool cabinetTransition = false)
		{
			if (_cabinetLoadingTransition != cabinetTransition)
			{
				_cabinetLoadingTransition = cabinetTransition;
				ApplyCabinetLoadingLayout();
				if (Current == UiPanel.Loading) UpdateArcadeCanvasVisibility();
			}
			_hasLoadingMessage = !string.IsNullOrEmpty(text);
			_loadingLabel.text = _hasLoadingMessage ? text : _labels.Get(UiText.Loading);
		}

		/// <summary>Updates only the library status line (progress/import feedback).</summary>
		public void SetLibraryStatus(string text)
		{
			_libraryStatusOverride = text ?? string.Empty;
			RefreshLibraryStatus();
		}

#if UNITY_ANDROID
		public void SetInstalledOnlineSongs(HashSet<Guid> ids) => _onlineCatalogPanel.SetInstalled(ids);
		public void SetInstalledCommunitySongs(HashSet<string> keys) => _onlineCatalogPanel.SetInstalledCommunity(keys);
		public void SetOnlineCatalogProgress(int stage, long received, long total) =>
			_onlineCatalogPanel.SetProgress(stage, received, total);
		public void SetOnlineCatalogStatus(string message, bool busy) => _onlineCatalogPanel.SetStatus(message, busy);
#endif

		public void SetLanguage(int language) => RefreshLanguage(language);

		bool RefreshLanguage(int language)
		{
			if (!_labels.SetLanguage(Root, language))
				return false;
			RefreshCoinMode();
			RefreshCoinLabels();

			_labels.ApplyFont(ArcadeDiscCanvas.transform);
			_labels.ApplyFont(ArcadeUpperCanvas.transform);
			foreach (var (getOption, labels) in _dropdownOptions.Values)
				for (int i = 0; i < labels.Length; i++)
					labels[i].text = getOption(i);

			RefreshLibraryStatus();
			RefreshLibraryRows();
			RefreshLibraryFilterButtons();
			RefreshSelectedCard();
			RefreshSkinRows();
			RefreshSettingsValues();
			if (_difficultySong != null)
				SetSong(_difficultySong);
			if (_lastScore is ScoreSnapshot score)
				RefreshResults(in score, _lastAchievement);
			if (!_hasLoadingMessage)
				_loadingLabel.text = _labels.Get(UiText.Loading);
#if UNITY_ANDROID
			_onlineCatalogPanel.RefreshLanguage();
#endif
			return true;
		}

		// ---------------------------------------------------------------- panel switching

		public UiPanel Current { get; private set; } = UiPanel.None;

		public void ShowPanel(UiPanel panel)
		{
			Current = panel;
			CloseDropdown();
			if (panel != UiPanel.Settings)
				UiBuilder.SetActive(_pauseEditor.gameObject, false);

			UiBuilder.SetActive(_library.gameObject,    panel == UiPanel.Library || panel == UiPanel.ArcadeBrowse);
			UiBuilder.SetActive(_difficulty.gameObject, panel == UiPanel.Difficulty);
			UiBuilder.SetActive(_skins.gameObject,      panel == UiPanel.Skins);
			UiBuilder.SetActive(_settings.gameObject,   panel == UiPanel.Settings);
			if (panel == UiPanel.Settings && _settingsPage != 0)
			{
				_settingsPage = 0;
				ApplySettingsPage();
			}
			UiBuilder.SetActive(_pause.gameObject,      panel == UiPanel.Pause);
			UiBuilder.SetActive(_results.gameObject,    panel == UiPanel.Results);
			BeginResultsEntryMotion(panel == UiPanel.Results);
			UiBuilder.SetActive(_loading.gameObject,    panel == UiPanel.Loading);
			BeginLoadingBreath(panel == UiPanel.Loading);
			UiBuilder.SetActive(_themes.gameObject,     panel == UiPanel.Themes);
			UiBuilder.SetActive(_developer.gameObject,  panel == UiPanel.DeveloperSettings);
#if UNITY_ANDROID
			UiBuilder.SetActive(_onlineCatalog.gameObject, panel == UiPanel.OnlineCatalog);
#endif

			// Menu motion: the entering panel starts transparent and slightly small and eases in
			// over TickMenuMotion. Activation itself (SetActive + Current) stays immediate and the
			// old panel is already hidden by the SetActive calls above.
			RefreshQuickNav();
			UpdateArcadeCanvasVisibility();
			BeginPanelIntro(PanelOf(panel));
		}

		// ---------------------------------------------------------------- menu motion
		// All frame-driven transitions live here and are advanced from TickMenuMotion (called
		// by TickMenuAnimations): entering-panel intros, button press stamps, popup opens and
		// the theme grid page-flip fade. Every animation is procedural, lands exactly on its
		// rest state, and never delays SetActive/Current in ShowPanel or the immediate close.

		/// <summary>Entering-panel intro: alpha 0→1 and localScale 0.96→1, ease-out.</summary>
		public const float PanelIntroSeconds = 0.16f;

		/// <summary>Scale the entering panel starts from.</summary>
		public const float PanelIntroScaleFrom = 0.96f;

		/// <summary>Button press stamp: peak right after the click, springing back within this time.</summary>
		public const float ButtonStampSeconds = 0.12f;

		/// <summary>Peak scale of the button press stamp.</summary>
		public const float ButtonStampPeakScale = 1.06f;

		/// <summary>Popup open: scale 0.92→1 plus alpha 0→1, ease-out; closing stays immediate.</summary>
		public const float PopupOpenSeconds = 0.12f;

		/// <summary>Scale a popup starts from when it opens.</summary>
		public const float PopupOpenScaleFrom = 0.92f;

		/// <summary>Theme grid page-flip fade: alpha 0.5→1 within this time.</summary>
		public const float ThemeGridFadeSeconds = 0.12f;

		/// <summary>Alpha the theme grid dips to when the page flips.</summary>
		public const float ThemeGridFadeFrom = 0.5f;

		RectTransform _introPanel;
		CanvasGroup _introCanvas;
		float _introElapsed;
		readonly System.Collections.Generic.List<(Button Button, float Elapsed)> _buttonStamps = new();
		RectTransform _popupPanel;
		CanvasGroup _popupCanvas;
		float _popupElapsed;
		CanvasGroup _themeGridCanvas;
		float _themeGridFadeElapsed;
		bool _themeGridFadeActive;

		/// <summary>Panel root of a UiPanel; null for None and for panels this build does not carry.</summary>
		RectTransform PanelOf(UiPanel panel) => panel switch
		{
			UiPanel.Library or UiPanel.ArcadeBrowse => _library,
			UiPanel.Difficulty => _difficulty,
			UiPanel.Skins => _skins,
			UiPanel.Settings => _settings,
			UiPanel.Pause => _pause,
			UiPanel.Results => _results,
			UiPanel.Loading => _loading,
			UiPanel.Themes => _themes,
			UiPanel.DeveloperSettings => _developer,
#if UNITY_ANDROID
			UiPanel.OnlineCatalog => _onlineCatalog,
#endif
			_ => null
		};

		/// <summary>
		///     Panel intro: the panel is already active (ShowPanel keeps SetActive + Current
		///     immediate), it only starts fully transparent and slightly small, then TickMenuMotion
		///     eases alpha and scale to full. A running theme-grid fade on the same panel is
		///     stopped, so exactly one animation owns the panel's alpha at any time.
		/// </summary>
		void BeginPanelIntro(RectTransform panel)
		{
			if (panel == null)
				return;

			if (_themeGridFadeActive && panel == _themes)
				_themeGridFadeActive = false;

			_introPanel = panel;
			_introCanvas = panel.gameObject.GetComponent<CanvasGroup>();
			if (_introCanvas == null)
				_introCanvas = panel.gameObject.AddComponent<CanvasGroup>();
			_introElapsed = 0f;
			_introCanvas.alpha = 0f;
			panel.localScale = Vector3.one * PanelIntroScaleFrom;
		}

		/// <summary>
		///     Popup open for any panel MenuUi pops up (the settings dropdowns; the online panel's
		///     SortDropdown / SourceMenu / SearchPopup can call this the same way). The popup is
		///     already active when this runs; it only starts below full scale and transparent, and
		///     TickMenuMotion eases it to rest. Closing keeps its immediate SetActive(false) —
		///     CloseDropdown puts the popup back at rest first.
		/// </summary>
		public void AnimatePopupOpen(RectTransform popup)
		{
			if (popup == null)
				return;

			_popupPanel = popup;
			_popupCanvas = popup.gameObject.GetComponent<CanvasGroup>();
			if (_popupCanvas == null)
				_popupCanvas = popup.gameObject.AddComponent<CanvasGroup>();
			_popupElapsed = 0f;
			_popupCanvas.alpha = 0f;
			popup.localScale = Vector3.one * PopupOpenScaleFrom;
		}

		/// <summary>Puts a popup back to rest (full size, opaque) and stops its open animation.</summary>
		void EndPopupAnimation(RectTransform popup)
		{
			if (popup != null)
			{
				popup.localScale = Vector3.one;
				CanvasGroup group = popup.gameObject.GetComponent<CanvasGroup>();
				if (group != null)
					group.alpha = 1f;
			}

			if (_popupPanel == popup)
			{
				_popupPanel = null;
				_popupCanvas = null;
			}
		}

		/// <summary>
		///     Theme grid page flip: the whole theme panel dips to half opacity and eases back
		///     within 0.12 s. It rides the same CanvasGroup the panel intro uses, so a flip that
		///     lands mid-intro takes over the alpha and leaves the panel at full scale.
		/// </summary>
		void BeginThemeGridFade()
		{
			if (_introPanel == _themes)
			{
				_themes.localScale = Vector3.one;
				_introPanel = null;
				_introCanvas = null;
			}

			_themeGridCanvas = _themes.gameObject.GetComponent<CanvasGroup>();
			if (_themeGridCanvas == null)
				_themeGridCanvas = _themes.gameObject.AddComponent<CanvasGroup>();
			_themeGridFadeElapsed = 0f;
			_themeGridFadeActive = true;
			_themeGridCanvas.alpha = ThemeGridFadeFrom;
		}

		/// <summary>
		///     Button press stamp: MenuUi.Button registers this on every button it builds, so a
		///     click pops the button to its peak scale immediately and TickMenuMotion springs it
		///     back to exactly rest within ButtonStampSeconds. Arcade.Button-built controls stay
		///     unstamped by design.
		/// </summary>
		void StampButton(Button button)
		{
			if (button == null)
				return;

			_buttonStamps.RemoveAll(stamp => stamp.Button == button);
			_buttonStamps.Add((button, 0f));
			button.transform.localScale = Vector3.one * ButtonStampPeakScale;
		}

		/// <summary>Advances every menu motion animation; a cheap set of no-ops when nothing is in flight.</summary>
		void TickMenuMotion(float deltaTime)
		{
			TickPanelIntro(deltaTime);
			TickButtonStamps(deltaTime);
			TickPopupOpen(deltaTime);
			TickThemeGridFade(deltaTime);
		}

		/// <summary>Shared quadratic ease-out, the same curve family the results count-up uses.</summary>
		static float MotionEaseOut(float t)
		{
			t = Mathf.Clamp01(t);
			return 1f - (1f - t) * (1f - t);
		}

		void TickPanelIntro(float deltaTime)
		{
			if (_introPanel == null || _introCanvas == null)
				return;

			_introElapsed += deltaTime;
			float t = Mathf.Clamp01(_introElapsed / PanelIntroSeconds);
			float eased = MotionEaseOut(t);
			_introCanvas.alpha = eased;
			_introPanel.localScale = Vector3.one * Mathf.Lerp(PanelIntroScaleFrom, 1f, eased);
			if (t >= 1f)
			{
				_introCanvas.alpha = 1f;
				_introPanel.localScale = Vector3.one;
				_introPanel = null;
				_introCanvas = null;
			}
		}

		void TickButtonStamps(float deltaTime)
		{
			for (int i = _buttonStamps.Count - 1; i >= 0; i--)
			{
				(Button button, float elapsed) = _buttonStamps[i];
				if (button == null)
				{
					_buttonStamps.RemoveAt(i);
					continue;
				}

				elapsed += deltaTime;
				float t = Mathf.Clamp01(elapsed / ButtonStampSeconds);
				button.transform.localScale = Vector3.one * Mathf.Lerp(ButtonStampPeakScale, 1f, MotionEaseOut(t));
				if (t >= 1f)
				{
					button.transform.localScale = Vector3.one;
					_buttonStamps.RemoveAt(i);
				}
				else
				{
					_buttonStamps[i] = (button, elapsed);
				}
			}
		}

		void TickPopupOpen(float deltaTime)
		{
			if (_popupPanel == null || _popupCanvas == null)
				return;

			_popupElapsed += deltaTime;
			float t = Mathf.Clamp01(_popupElapsed / PopupOpenSeconds);
			float eased = MotionEaseOut(t);
			_popupCanvas.alpha = eased;
			_popupPanel.localScale = Vector3.one * Mathf.Lerp(PopupOpenScaleFrom, 1f, eased);
			if (t >= 1f)
			{
				_popupCanvas.alpha = 1f;
				_popupPanel.localScale = Vector3.one;
				_popupPanel = null;
				_popupCanvas = null;
			}
		}

		void TickThemeGridFade(float deltaTime)
		{
			if (!_themeGridFadeActive || _themeGridCanvas == null)
				return;

			_themeGridFadeElapsed += deltaTime;
			float t = Mathf.Clamp01(_themeGridFadeElapsed / ThemeGridFadeSeconds);
			_themeGridCanvas.alpha = Mathf.Lerp(ThemeGridFadeFrom, 1f, MotionEaseOut(t));
			if (t >= 1f)
			{
				_themeGridCanvas.alpha = 1f;
				_themeGridFadeActive = false;
			}
		}

		/// <summary>
		///     Lays the menu on the cabinet panel: the same plane as the board, a little in front of it
		///     toward the player, sized from the playfield so rows stay finger-sized at any board radius.
		/// </summary>
		public void PlaceOnPanel(Transform board, float widthMetres)
		{
			if (board == null)
				return;

			Root.localScale = Vector3.one * (Mathf.Max(0.1f, widthMetres) / UiTheme.DesignWidth);

			// Board-local space is normalised (unit 1 = playfield radius), so the offset is relative to
			// the board size: ~4% of the playfield radius in front of the panel plane.
			Root.position = board.TransformPoint(0f, 0f, -PanelOffsetUnits);

			// Canvas local +Z faces away from the viewer (same convention as the board), which makes the
			// canvas +X axis coincide with the viewer's right → text reads left-to-right correctly.
			Root.rotation = board.rotation;
			_rootBaseRotation = board.rotation;
		}

		// ---------------------------------------------------------------- maimai presentation

		/// <summary>Difficulty accent: the official chip colour a chart index owns.</summary>
		public static Color DifficultyAccent(int index)
		{
			switch (index)
			{
				case 1: return new Color(0.20f, 0.56f, 0.85f, 1f); // EASY
				case 2: return new Color(0.18f, 0.68f, 0.36f, 1f); // BASIC
				case 3: return new Color(0.84f, 0.56f, 0.16f, 1f); // ADVANCED
				case 4: return new Color(0.85f, 0.24f, 0.33f, 1f); // EXPERT
				case 5: return new Color(0.58f, 0.28f, 0.80f, 1f); // MASTER
				case 6: return new Color(0.72f, 0.60f, 0.86f, 1f); // Re:MASTER
				default: return Arcade.Ink;
			}
		}

		/// <summary>Seconds the difficulty chip colour eases into the newly picked chart.</summary>
		public const float DifficultyAccentSeconds = 0.18f;


		Text _cardDifficultyHeader;

		/// <summary>Wires the presentation helpers to the card parts built by BuildLibrary.</summary>
		public void BindCardPresentation(Text difficultyHeader, RectTransform trackCover)
		{
			_cardDifficultyHeader = difficultyHeader;
			_trackCoverRect = trackCover;
		}

		/// <summary>Late binding when only the header is known at build time.</summary>
		public void BindCardDifficultyHeader(Text difficultyHeader)
		{
			_cardDifficultyHeader = difficultyHeader;
		}
		Color _accentFrom, _accentTo;
		float _accentElapsed = 1f;

		void BeginDifficultyAccent(int index)
		{
			if (_cardDifficultyHeader == null)
				return;
			Color target = DifficultyAccent(index);
			_accentFrom = _difficultyTitle.color;
			_accentTo = target;
			_accentElapsed = 0f;
		}

		void TickDifficultyAccent(float deltaTime)
		{
			if (_cardDifficultyHeader == null || _accentElapsed >= 1f)
				return;
			_accentElapsed = Mathf.Min(1f, _accentElapsed + deltaTime / DifficultyAccentSeconds);
			_cardDifficultyHeader.color = Color.Lerp(_accentFrom, _accentTo, _accentElapsed);
		}

		/// <summary>Seconds the jacket slides in after a song change.</summary>
		public const float CoverSlideSeconds = 0.2f;
		public const float CoverSlidePixels = 18f;

		RectTransform _trackCoverRect;
		float _coverSlideElapsed = 1f;
		float _coverSlideFrom;

		void BeginCoverSlide(int direction)
		{
			if (_trackCoverRect == null)
				return;
			_coverSlideFrom = (direction >= 0 ? 1f : -1f) * CoverSlidePixels;
			_coverSlideElapsed = 0f;
			_trackCoverRect.anchoredPosition = new Vector2(_coverSlideFrom, 0f);
			if (_cardCover != null)
			{
				Color color = _cardCover.color;
				color.a = 0f;
				_cardCover.color = color;
			}
		}

		void TickCoverSlide(float deltaTime)
		{
			if (_trackCoverRect == null || _coverSlideElapsed >= 1f)
				return;
			_coverSlideElapsed = Mathf.Min(1f, _coverSlideElapsed + deltaTime / CoverSlideSeconds);
			float eased = MotionEaseOut(_coverSlideElapsed);
			_trackCoverRect.anchoredPosition = new Vector2(Mathf.Lerp(_coverSlideFrom, 0f, eased), 0f);
			if (_cardCover != null)
			{
				if (_cardCover.enabled)
				{
					Color color = _cardCover.color;
					color.a = Mathf.Lerp(0f, 1f, eased);
					_cardCover.color = color;
				}
				else
				{
					_trackCoverRect.anchoredPosition = Vector2.zero;
					_coverSlideElapsed = 1f;
				}
			}
		}

		/// <summary>Seconds of menu idleness before the cabinet starts to breathe.</summary>
		public const float IdleBreathSeconds = 5f;
		public const float IdleBreathDegrees = 0.15f;
		public const float IdleBreathDelay = 2f;

		Quaternion _rootBaseRotation = Quaternion.identity;
		float _idleSeconds;
		bool _idleBreathApplied;

		bool MenuIsIdle =>
			_activeDropdown == null && _buttonStamps.Count == 0 &&
			_scalePulses.Count == 0 && _textPulses.Count == 0 && _rowStagger.Count == 0;

		void TickIdleBreath(float deltaTime)
		{
			bool supportsBreath = Current == UiPanel.Library || Current == UiPanel.Skins ||
			                     Current == UiPanel.Difficulty;
			if (!supportsBreath || !MenuIsIdle)
			{
				_idleSeconds = 0f;
				if (_idleBreathApplied)
				{
					Root.rotation = _rootBaseRotation;
					_idleBreathApplied = false;
				}
				return;
			}

			_idleSeconds += deltaTime;
			if (_idleSeconds < IdleBreathDelay)
				return;

			float phase = (_idleSeconds - IdleBreathDelay) * Mathf.PI * 2f / IdleBreathSeconds;
			float angle = Mathf.Sin(phase) * IdleBreathDegrees;
			Root.rotation = _rootBaseRotation * Quaternion.Euler(0f, 0f, angle);
			_idleBreathApplied = true;
		}
		// ---------------------------------------------------------------- micro feedback

		/// <summary>
		///     Small reactions that make the arcade menus feel handled: the chosen difficulty
		///     chip bounces, a changed setting value pulses, and the results DX stars land one
		///     beat after another. All ride TickMenuAnimations; nothing allocates per frame.
		/// </summary>
		public const float ChipBouncePeakScale = 1.12f;
		public const float ChipBounceSeconds = 0.14f;
		public const float ValuePulseSeconds = 0.18f;
		public const float ValuePulseLowAlpha = 0.45f;
		public const float DxStarBeatSeconds = 0.1f;
		public const float DxStarBeatDelay = 0.25f;
		public const float DxStarBeatSpacing = 0.06f;
		public const float DxStarBeatPeakScale = 1.35f;
		public const float ClearBadgePeakScale = 1.22f;
		public const float ClearBadgePopSeconds = 0.22f;

		sealed class ScalePulse
		{
			public Transform Target;
			public float Elapsed;
			public float Delay;
			public float Gap;
			public float Peak;
			public float Duration;
			public int Beats;
		}

		readonly System.Collections.Generic.List<ScalePulse> _scalePulses = new();
		readonly System.Collections.Generic.List<(Text Target, float Elapsed, float RestAlpha)> _textPulses = new();
		int _stampedSongIndex = -1;
		int _stampedDifficultyIndex = -1;

		void PulseScale(Transform target, float peak, float duration, int beats = 1,
			float delay = 0f, float gap = 0f)
		{
			if (target == null)
				return;
			_scalePulses.RemoveAll(pulse => pulse.Target == target);
			_scalePulses.Add(new ScalePulse
			{
				Target = target, Peak = peak, Duration = duration,
				Beats = Mathf.Max(1, beats), Delay = delay, Gap = gap
			});
		}

		void PulseValueText(Text label)
		{
			if (label == null)
				return;
			for (int i = 0; i < _textPulses.Count; i++)
			{
				var pulse = _textPulses[i];
				if (pulse.Target != label)
					continue;
				_textPulses[i] = (label, 0f, pulse.RestAlpha);
				return;
			}
			_textPulses.Add((label, 0f, label.color.a));
		}

		/// <summary>Bounces the chip that just became the chosen difficulty (once per change).</summary>
		void StampSelectedDifficultyChip()
		{
			if (_selectedSongIndex < 0 || _selectedDiffIndex < 0 ||
			    (_selectedSongIndex == _stampedSongIndex && _selectedDiffIndex == _stampedDifficultyIndex))
				return;
			_stampedSongIndex = _selectedSongIndex;
			_stampedDifficultyIndex = _selectedDiffIndex;
			int slot = _selectedDiffIndex - _selectedDiffIndex / MaxInlineDiffs * MaxInlineDiffs;
			if (slot >= 0 && slot < _inlineDiffButtons.Length && _inlineDiffButtons[slot] != null)
				PulseScale(_inlineDiffButtons[slot].transform, ChipBouncePeakScale, ChipBounceSeconds);
		}

		void TickMicroPulses(float deltaTime)
		{
			TickRowStagger(deltaTime);
			for (int i = _scalePulses.Count - 1; i >= 0; i--)
			{
				ScalePulse pulse = _scalePulses[i];
				if (pulse.Target == null)
				{
					_scalePulses.RemoveAt(i);
					continue;
				}

				if (pulse.Delay > 0f)
				{
					pulse.Delay -= deltaTime;
					continue;
				}

				pulse.Elapsed += deltaTime;
				if (pulse.Elapsed < 0f)
					continue; // between beats, resting at full size
				float raw = Mathf.Clamp01(pulse.Elapsed / pulse.Duration);
				pulse.Target.localScale = Vector3.one * Mathf.Lerp(pulse.Peak, 1f, MotionEaseOut(raw));
				if (raw < 1f)
					continue;

				pulse.Target.localScale = Vector3.one;
				pulse.Beats--;
				if (pulse.Beats <= 0)
					_scalePulses.RemoveAt(i);
				else
					pulse.Elapsed = -pulse.Gap;
			}

			for (int i = _textPulses.Count - 1; i >= 0; i--)
			{
				(Text target, float elapsed, float restAlpha) = _textPulses[i];
				if (target == null)
				{
					_textPulses.RemoveAt(i);
					continue;
				}

				elapsed += deltaTime;
				float raw = Mathf.Clamp01(elapsed / ValuePulseSeconds);
				Color color = target.color;
				color.a = Mathf.Lerp(restAlpha * ValuePulseLowAlpha, restAlpha, MotionEaseOut(raw));
				target.color = color;
				if (raw >= 1f)
					_textPulses.RemoveAt(i);
				else
					_textPulses[i] = (target, elapsed, restAlpha);
			}
		}

		// ---------------------------------------------------------------- maimai list presentation

		/// <summary>
		///     The song list breathes in the way the arcade cabinet's does: each row fades up one
		///     beat after the row above it. Only the alpha moves - a row keeps its resting rect, so
			///     finger targets and layout tests see final geometry from the first frame.
		/// </summary>
		public const float RowStaggerSeconds = 0.18f;
		public const float RowStaggerDelay = 0.03f;

		readonly System.Collections.Generic.List<(CanvasGroup Group, float Delay, float Elapsed)> _rowStagger = new();

		/// <summary>Starts the staggered fade-in for any row list (song list, skins list).</summary>
		void BeginRowStagger(Button[] rows)
		{
			foreach (var item in _rowStagger)
				if (item.Group != null) item.Group.alpha = 1f;
			_rowStagger.Clear();
			int beat = 0;
			for (int i = 0; i < rows.Length; i++)
			{
				Button row = rows[i];
				if (row == null || !row.gameObject.activeSelf)
					continue;
				CanvasGroup group = row.GetComponent<CanvasGroup>();
				if (group == null)
					group = row.gameObject.AddComponent<CanvasGroup>();
				group.alpha = 0f;
				_rowStagger.Add((group, beat * RowStaggerDelay, 0f));
				beat++;
			}
		}

		/// <summary>Starts the staggered fade-in for the song rows that are currently visible.</summary>
		void BeginRowStagger() => BeginRowStagger(_songRows);

		void TickRowStagger(float deltaTime)
		{
			for (int i = _rowStagger.Count - 1; i >= 0; i--)
			{
				(CanvasGroup group, float delay, float elapsed) = _rowStagger[i];
				if (group == null)
				{
					_rowStagger.RemoveAt(i);
					continue;
				}

				if (delay > 0f)
				{
					delay = Mathf.Max(0f, delay - deltaTime);
					if (delay > 0f)
					{
						_rowStagger[i] = (group, delay, elapsed);
						continue;
					}
				}

				elapsed += deltaTime;
				float raw = Mathf.Clamp01(elapsed / RowStaggerSeconds);
				group.alpha = MotionEaseOut(raw);
				if (raw >= 1f)
				{
					group.alpha = 1f;
					_rowStagger.RemoveAt(i);
				}
				else
				{
					_rowStagger[i] = (group, 0f, elapsed);
				}
			}
		}
		/// <summary>Board-local offset of the canvas in front of the panel plane (1 = playfield radius).</summary>
		const float PanelOffsetUnits = 0.24f;
	}
}
