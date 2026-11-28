using System;
using Arcade = AstroDX.Runtime.Presentation.ArcadeMenuStyle;
using AstroDX.Runtime;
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
		Loading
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

		public readonly Canvas Canvas;
		public readonly RectTransform Root;

		readonly RectTransform _library;
		readonly RectTransform _difficulty;
		readonly RectTransform _skins;
		readonly RectTransform _settings;
		readonly RectTransform _pause;
		readonly RectTransform _results;
		readonly RectTransform _loading;

		readonly Text _libraryStatus;
		readonly Text _libraryPage;
		readonly Button _previousSongPage;
		readonly Button _nextSongPage;
		readonly Button[] _songRows = new Button[LibraryRows];
		readonly Text[] _songTitles = new Text[LibraryRows];
		readonly Text[] _songArtists = new Text[LibraryRows];

		// Inline maimai track/difficulty card inside LibraryPanel.
		readonly RawImage _cardCover;
		readonly Text _cardTitle;
		readonly Text _cardArtist;
		readonly Text _cardDesigner;
		readonly Button[] _inlineDiffButtons = new Button[MaxInlineDiffs];
		readonly Text[] _inlineDiffLevels = new Text[MaxInlineDiffs];
		readonly Button _previousDiffPage;
		readonly Button _nextDiffPage;
		readonly Text _difficultyPage;
		readonly Button _startButton;
		CoverArtLoader _coverLoader;

		readonly Text _difficultyTitle;
		readonly Button[] _difficultyRows = new Button[ListRows];

		readonly Text _skinAttribution;
		readonly Text _skinDiagnostics;
		readonly Button[] _skinRows = new Button[ListRows];

		readonly Text _offsetValue;
		readonly Text _noteSpeedValue;
		readonly Text _touchSpeedValue;
		readonly Text _volumeValue;
		readonly Text _hitSoundValue;
		readonly Text _dimValue;
		readonly Text _radiusValue;
		readonly Text _distanceValue;
		readonly Text _verticalValue;
		readonly Text _lightValue;
		readonly Text _controllerModeValue;
		readonly Text _hapticsValue;
		readonly Text _centerDisplayValue;
		readonly Text _snapTurnValue;
		readonly Text _cabinetThemeValue;
		readonly Text _graphicsQualityValue;
		readonly Text _renderScaleValue;
		readonly Text _msaaValue;
		readonly Text _foveationValue;
		readonly Text _settingsStatus;

		readonly Text _resultsTitle;
		readonly Text _resultsRank;
		readonly Text _resultsAchievement;
		readonly Text _resultsClear;
		readonly Text _resultsDx;
		readonly Text _resultsCounts;
		readonly Text _resultsTiming;

		readonly Text _loadingLabel;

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
		public Action<int> CabinetThemeCycle;
		public Action<int> GraphicsQualityCycle;
		public Action<float> RenderScaleDelta;
		public Action<int> MsaaCycle;
		public Action<int> FoveationCycle;

		ContentIndex _libraryIndex;
		int _songPage;
		int _songCount;
		int _selectedSongIndex = -1;
		int _selectedDiffIndex = 0;
		int _skinPage;
		int _skinCount;
		string _selectedSkin = string.Empty;
		ContentIndex _skinIndex;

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
				out _cardDesigner, out _previousDiffPage, out _nextDiffPage, out _difficultyPage, out _startButton);
			_difficulty = BuildDifficulty(out _difficultyTitle);
			_skins      = BuildSkins(out _skinAttribution, out _skinDiagnostics);
			_settings   = BuildSettings(
				out _offsetValue, out _noteSpeedValue, out _touchSpeedValue, out _volumeValue,
				out _hitSoundValue, out _dimValue, out _radiusValue, out _distanceValue,
				out _verticalValue, out _lightValue, out _controllerModeValue, out _hapticsValue,
				out _centerDisplayValue, out _snapTurnValue, out _cabinetThemeValue,
				out _graphicsQualityValue, out _renderScaleValue, out _msaaValue, out _foveationValue,
				out _settingsStatus);
			_pause      = BuildPause();
			_results    = BuildResults(out _resultsTitle, out _resultsRank, out _resultsAchievement, out _resultsClear,
				out _resultsDx, out _resultsCounts, out _resultsTiming);
			_loading    = BuildLoading(out _loadingLabel);

			ShowPanel(UiPanel.None);
		}

		RectTransform BuildBase(string name, string title)
		{
			var panel = Arcade.Panel(Root, name, Arcade.Blue,
				new Vector2(UiTheme.DesignWidth, UiTheme.DesignHeight), Vector2.zero).rectTransform;

			panel.GetComponent<Image>().raycastTarget = true;
			Arcade.Frame(panel);
			if (!string.IsNullOrEmpty(title))
				Arcade.Display(panel, "Title", title, 62, TextAnchor.MiddleLeft,
					new Vector2(1410f, 84f), new Vector2(0f, 367f), Arcade.Ink);

			return panel;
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
				new Vector2(410f, 76f), new Vector2(-422f, 0f), Arcade.Ink);

			var size = new Vector2(200f, 62f);
			var songs = Arcade.Button(nav, "TabSongs", "Songs", size, new Vector2(182f, 0f), () => LibraryRequested?.Invoke(), 32);
			var skins = Arcade.Button(nav, "TabSkins", "Skins", size, new Vector2(397f, 0f), () => SkinsRequested?.Invoke(), 32);
			var settings = Arcade.Button(nav, "TabSettings", "Settings", size, new Vector2(612f, 0f), () => SettingsRequested?.Invoke(), 32);

			Arcade.SetSelected(songs, activeTab == UiPanel.Library || activeTab == UiPanel.Difficulty);
			Arcade.SetSelected(skins, activeTab == UiPanel.Skins);
			Arcade.SetSelected(settings, activeTab == UiPanel.Settings);
		}

		public void SetCoverLoader(CoverArtLoader loader) => _coverLoader = loader;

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
			out Button startButton)
		{
			var panel = BuildBase("LibraryPanel", "");
			BuildTopNavTabs(panel, UiPanel.Library);

			Arcade.Panel(panel, "SongListSurface", Arcade.Tint, new Vector2(644f, 648f), new Vector2(-426f, -33f));
			Arcade.Display(panel, "LibraryTitle", "Song select", 43, TextAnchor.MiddleLeft,
				new Vector2(395f, 58f), new Vector2(-522f, 250f), Arcade.Ink);
			page = Arcade.Display(panel, "Page", "1 / 1", 28, TextAnchor.MiddleRight,
				new Vector2(134f, 54f), new Vector2(-194f, 250f), Arcade.Muted);

			for (int i = 0; i < LibraryRows; i++)
			{
				var rowIndex = i;
				var button = Arcade.Button(panel, "SongRow" + i, "", new Vector2(592f, 63f),
					new Vector2(-426f, 179f - i * 70f), () => OnSongRowClicked(_songPage * LibraryRows + rowIndex), 31);
				_songRows[i] = button;
				_songTitles[i] = button.transform.Find("Label").GetComponent<Text>();
				_songTitles[i].alignment = TextAnchor.MiddleLeft;
				_songTitles[i].rectTransform.sizeDelta = new Vector2(540f, 37f);
				_songTitles[i].rectTransform.anchoredPosition = new Vector2(0f, 10f);
				_songArtists[i] = Arcade.Display(button.transform, "Artist", "", 22, TextAnchor.MiddleLeft,
					new Vector2(540f, 26f), new Vector2(0f, -16f), Arcade.Muted, 18);
			}

			previousSongPage = Arcade.Button(panel, "PrevPage", "‹", new Vector2(86f, 50f), new Vector2(-654f, -231f),
				() => ChangeSongPage(-1), 40);
			nextSongPage = Arcade.Button(panel, "NextPage", "›", new Vector2(86f, 50f), new Vector2(-198f, -231f),
				() => ChangeSongPage(1), 40);
#if UNITY_ANDROID || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
			Arcade.Paint(Arcade.Button(panel, "OpenOnlineCatalog", "Online Import", new Vector2(198f, 57f),
				new Vector2(-630f, -306f), () => OnlineImportRequested?.Invoke(), 28), Arcade.Cyan, Arcade.Ink);
			Arcade.Paint(Arcade.Button(panel, "Import", "Import Files", new Vector2(192f, 57f),
				new Vector2(-425f, -306f), () => ImportRequested?.Invoke(), 28), Arcade.Lilac, Arcade.Ink);
			Arcade.Button(panel, "Refresh", "Rescan", new Vector2(184f, 57f), new Vector2(-231f, -306f),
				() => RefreshRequested?.Invoke(), 28);
#else
			Arcade.Paint(Arcade.Button(panel, "Import", "Import & Refresh", new Vector2(290f, 57f),
				new Vector2(-576f, -306f), () => ImportRequested?.Invoke(), 28), Arcade.Lilac, Arcade.Ink);
			Arcade.Button(panel, "Refresh", "Rescan", new Vector2(280f, 57f), new Vector2(-283f, -306f),
				() => RefreshRequested?.Invoke(), 28);
#endif

			var card = Arcade.Panel(panel, "TrackCard", Arcade.Paper, new Vector2(808f, 648f), new Vector2(344f, -33f)).rectTransform;
			Arcade.Panel(card, "TrackHeader", Arcade.Lilac, new Vector2(780f, 285f), new Vector2(0f, 169f));
			var coverPosition = new Vector2(-246f, 170f);
			Arcade.Circle(card, "CoverRim", Arcade.Blue, 237f, coverPosition);
			Arcade.Circle(card, "CoverRimHighlight", Arcade.Cyan, 221f, coverPosition);
			var coverFrame = Arcade.Circle(card, "CoverFrame", Arcade.Ink, 209f, coverPosition);
			coverFrame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
			Arcade.Circle(coverFrame.transform, "DiscTrack", Arcade.Blue, 169f, Vector2.zero);
			Arcade.Circle(coverFrame.transform, "DiscLabel", Arcade.Pink, 94f, Vector2.zero);
			Arcade.Circle(coverFrame.transform, "DiscSpindle", Arcade.Ink, 22f, Vector2.zero);
			for (int i = 0; i < 8; i++)
			{
				float angle = i * Mathf.PI / 4f;
				var center = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 68f;
				Arcade.Circle(coverFrame.transform, "DiscDot" + i, Arcade.Cyan, 11f, center);
			}

			var cover = UiBuilder.CreateRect(coverFrame.transform, "TrackCover");
			cover.sizeDelta = new Vector2(209f, 209f);
			cardCover = cover.gameObject.AddComponent<RawImage>();
			cardCover.raycastTarget = false;
			cardCover.enabled = false;

			cardTitle = Arcade.Display(card, "TrackTitle", "Select a song", 54, TextAnchor.MiddleLeft,
				new Vector2(470f, 112f), new Vector2(126f, 218f), Arcade.Ink, 30);
			cardArtist = Arcade.Display(card, "TrackArtist", "", 30, TextAnchor.MiddleLeft,
				new Vector2(470f, 42f), new Vector2(126f, 138f), Arcade.Ink, 22);
			cardDesigner = Arcade.Display(card, "TrackDesigner", "", 24, TextAnchor.MiddleLeft,
				new Vector2(470f, 44f), new Vector2(126f, 91f), Arcade.Muted, 18);

			Arcade.Display(card, "DifficultyTitle", "Difficulty", 31, TextAnchor.MiddleLeft,
				new Vector2(280f, 45f), new Vector2(-225f, -13f), Arcade.Ink);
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

			previousDiffPage = Arcade.Button(card, "PrevDifficultyPage", "‹", new Vector2(70f, 44f),
				new Vector2(139f, -13f), () => ChangeDifficultyPage(-1), 35);
			nextDiffPage = Arcade.Button(card, "NextDifficultyPage", "›", new Vector2(70f, 44f),
				new Vector2(329f, -13f), () => ChangeDifficultyPage(1), 35);
			difficultyPage = Arcade.Display(card, "DifficultyPage", "", 26, TextAnchor.MiddleCenter,
				new Vector2(110f, 42f), new Vector2(234f, -13f), Arcade.Muted);

			Arcade.Panel(card, "StartRail", Arcade.Tint, new Vector2(780f, 131f), new Vector2(0f, -231f));
			startButton = Arcade.Button(card, "StartButton", "START", new Vector2(620f, 84f),
				new Vector2(0f, -230f), OnStartClicked, 51);
			Arcade.Paint(startButton, Arcade.Yellow, Arcade.Ink);
			UiBuilder.SetActive(startButton.gameObject, false);

			Arcade.Panel(panel, "StatusRail", Arcade.Ink, new Vector2(1510f, 57f), new Vector2(0f, -395f));
			status = Arcade.Display(panel, "Status", "", 26, TextAnchor.MiddleCenter,
				new Vector2(1430f, 53f), new Vector2(0f, -395f), Arcade.White, 19);
			return panel;
		}

		void OnSongRowClicked(int songIndex)
		{
			if (_libraryIndex?.Songs == null || songIndex < 0 || songIndex >= _libraryIndex.Songs.Length)
				return;

			SelectSong(songIndex);
		}

		SongRecord SelectedSong => _selectedSongIndex >= 0 && _selectedSongIndex < _songCount
			? _libraryIndex.Songs[_selectedSongIndex]
			: null;

		void ChangeSongPage(int delta)
		{
			int firstSong = (_songPage + delta) * LibraryRows;
			if (firstSong < 0 || firstSong >= _songCount)
				return;

			SelectSong(firstSong);
			SongPageChanged?.Invoke(_songPage);
		}

		void ChangeDifficultyPage(int delta)
		{
			int firstDifficulty = (_selectedDiffIndex / MaxInlineDiffs + delta) * MaxInlineDiffs;
			int count = SelectedSong?.Difficulties?.Length ?? 0;
			if (firstDifficulty < 0 || firstDifficulty >= count)
				return;

			_selectedDiffIndex = firstDifficulty;
			RefreshSelectedCard();
		}

		void OnInlineDifficultyClicked(int slot)
		{
			int diffIndex = _selectedDiffIndex / MaxInlineDiffs * MaxInlineDiffs + slot;
			if (diffIndex >= (SelectedSong?.Difficulties?.Length ?? 0))
				return;

			if (_selectedDiffIndex == diffIndex)
			{
				OnStartClicked();
				return;
			}

			_selectedDiffIndex = diffIndex;
			RefreshSelectedCard();
		}

		void OnStartClicked()
		{
			if (_libraryIndex?.Songs == null || _selectedSongIndex < 0 || _selectedSongIndex >= _libraryIndex.Songs.Length)
				return;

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
			if (songIndex != _selectedSongIndex)
				SetSelection(songIndex);
			RefreshLibraryRows();
			RefreshSelectedCard();
		}

		void SetSelection(int songIndex, int? difficultyIndex = null)
		{
			_selectedSongIndex = songIndex >= 0 && songIndex < _songCount ? songIndex : -1;
			_songPage = Math.Max(0, _selectedSongIndex) / LibraryRows;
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
				int? previousDifficulty = _selectedDiffIndex < (previousDifficulties?.Length ?? 0)
					? previousDifficulties[_selectedDiffIndex].Index
					: null;
				_libraryIndex = index;
				var songs = index?.Songs ?? Array.Empty<SongRecord>();
				_songCount = songs.Length;

				int retained = previousSong == null ? -1 : Array.FindIndex(songs, song =>
					ReferenceEquals(song, previousSong) || (!string.IsNullOrEmpty(previousSong.Id) && song.Id == previousSong.Id));
				if (retained >= 0)
					SetSelection(retained, previousDifficulty);
				else
					SetSelection(Math.Min(_songPage * LibraryRows, _songCount - 1));
			}

			RefreshLibraryRows();
			RefreshSelectedCard();

			if (_songCount == 0)
			{
				_libraryStatus.text =
					"No songs found. Put song folders under " + contentRoot + "/Songs or .adx/.zip in Inbox and press Import & Refresh. " + scanStatus;
			}
			else
			{
				_libraryStatus.text = _songCount + " songs · " + (index.Skins?.Length ?? 0) + " skins · " + scanStatus;
			}
		}

		void RefreshLibraryRows()
		{
			var maxPage = _songCount == 0 ? 0 : (_songCount - 1) / LibraryRows;
			if (_songPage > maxPage)
				_songPage = maxPage;

			for (var i = 0; i < LibraryRows; i++)
			{
				var songIndex = _songPage * LibraryRows + i;
				var visible = _libraryIndex?.Songs != null && songIndex < _songCount;
				UiBuilder.SetActive(_songRows[i].gameObject, visible);

				if (!visible)
					continue;

				var song = _libraryIndex.Songs[songIndex];
				bool selected = songIndex == _selectedSongIndex;
				_songTitles[i].text = string.IsNullOrEmpty(song.Title) ? "Untitled" : song.Title;
				_songArtists[i].text = song.Artist;
				_songArtists[i].color = selected ? Arcade.Cyan : Arcade.Muted;
				Arcade.SetSelected(_songRows[i], selected);
			}

			_previousSongPage.interactable = _songPage > 0;
			_nextSongPage.interactable = _songPage < maxPage;
			_libraryPage.text = (_songPage + 1) + " / " + (maxPage + 1);
		}

		void RefreshSelectedCard()
		{
			if (_libraryIndex?.Songs == null || _selectedSongIndex < 0 || _selectedSongIndex >= _libraryIndex.Songs.Length)
			{
				_cardCover.texture = null;
				_cardCover.enabled = false;
				_cardTitle.text = _songCount == 0 ? "No songs available" : "Select a song";
				_cardArtist.text = string.Empty;
				_cardDesigner.text = string.Empty;
				for (var i = 0; i < MaxInlineDiffs; i++)
					UiBuilder.SetActive(_inlineDiffButtons[i].gameObject, false);
				SetDifficultyPager(0, 0);
				UiBuilder.SetActive(_startButton.gameObject, false);
				return;
			}

			var song = _libraryIndex.Songs[_selectedSongIndex];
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
			_cardTitle.text = string.IsNullOrEmpty(song.Title) ? "Untitled" : song.Title;
			_cardArtist.text = song.Artist ?? string.Empty;

			var diffs = song.Difficulties;
			var count = diffs?.Length ?? 0;
			if (_selectedDiffIndex < 0 || _selectedDiffIndex >= count)
				_selectedDiffIndex = 0;

			if (count > 0)
			{
				var active = diffs[_selectedDiffIndex];
				_cardDesigner.text = string.IsNullOrEmpty(active.Designer)
					? "Chart: " + DifficultyDisplayName(active)
					: "Chart by " + active.Designer;
			}
			else
			{
				_cardDesigner.text = "No difficulties found in maidata.txt";
			}

			int page = _selectedDiffIndex / MaxInlineDiffs;
			for (var i = 0; i < MaxInlineDiffs; i++)
			{
				int chartIndex = page * MaxInlineDiffs + i;
				var visible = chartIndex < count;
				UiBuilder.SetActive(_inlineDiffButtons[i].gameObject, visible);
				if (!visible)
					continue;

				var diff = diffs[chartIndex];
				bool selected = chartIndex == _selectedDiffIndex;
				UiBuilder.SetButtonLabel(_inlineDiffButtons[i], selected ? "• " + DifficultyDisplayName(diff) : DifficultyDisplayName(diff));
				_inlineDiffLevels[i].text = string.IsNullOrEmpty(diff.Level) ? "—" : diff.Level;
				_inlineDiffLevels[i].color = StyleDifficultyButton(_inlineDiffButtons[i], diff.Index, selected);
			}

			SetDifficultyPager(page, count);
			UiBuilder.SetActive(_startButton.gameObject, count > 0);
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

		static string DifficultyDisplayName(DifficultyRecord diff)
		{
			return string.IsNullOrEmpty(diff.Name) ? "Level " + diff.Index : diff.Name;
		}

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
			var panel = BuildBase("DifficultyPanel", "");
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

			Arcade.Button(panel, "Back", "Back", new Vector2(260f, 76f), new Vector2(0f, -385f), () => BackRequested?.Invoke());
			return panel;
		}

		public void SetSong(SongRecord song)
		{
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
				_difficultyTitle.text = (song?.Title ?? "") + "\nNo difficulties in this song.";
		}

		// ---------------------------------------------------------------- skins

		RectTransform BuildSkins(out Text attribution, out Text diagnostics)
		{
			var panel = BuildBase("SkinPanel", "");
			BuildTopNavTabs(panel, UiPanel.Skins);

			for (var i = 0; i < ListRows; i++)
			{
				var rowIndex = i;
				var button = Arcade.Button(panel, "SkinRow" + i, "", new Vector2(1000f, 62f),
					new Vector2(0f, 250f - i * 70f), () => SkinSelected?.Invoke(_skinPage * ListRows + rowIndex - 1), 38);
				_skinRows[i] = button;
			}

			Arcade.Button(panel, "PrevPage", "◀", new Vector2(80f, 62f), new Vector2(-580f, 250f - (ListRows / 2) * 70f),
				() => { if (_skinPage > 0) { _skinPage--; RefreshSkinRows(); } });
			Arcade.Button(panel, "NextPage", "▶", new Vector2(80f, 62f), new Vector2(580f, 250f - (ListRows / 2) * 70f),
				() => { if ((_skinPage + 1) * ListRows - 1 < _skinCount) { _skinPage++; RefreshSkinRows(); } });

			attribution = Arcade.Display(panel, "Attribution", "", 32, TextAnchor.MiddleCenter, new Vector2(1300f, 44f), new Vector2(0f, -260f), Arcade.Muted);
			diagnostics = Arcade.Display(panel, "Diagnostics", "", 28, TextAnchor.UpperCenter, new Vector2(1300f, 90f), new Vector2(0f, -320f), Arcade.Blue);

			Arcade.Button(panel, "Back", "Back to Songs", new Vector2(300f, 72f), new Vector2(0f, -400f), () => BackRequested?.Invoke(), 34);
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
					label    = "Procedural (built-in original art)";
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

		RectTransform BuildSettings(
			out Text offset,
			out Text noteSpeed,
			out Text touchSpeed,
			out Text volume,
			out Text hitSound,
			out Text backgroundDim,
			out Text radius,
			out Text distance,
			out Text vertical,
			out Text lightIntensity,
			out Text controllerMode,
			out Text haptics,
			out Text centerDisplay,
			out Text snapTurn,
			out Text cabinetTheme,
			out Text graphicsQuality,
			out Text renderScale,
			out Text msaa,
			out Text foveation,
			out Text status)
		{
			var panel = BuildBase("SettingsPanel", "");
			BuildTopNavTabs(panel, UiPanel.Settings);

			const float leftX = -371f;
			const float rightX = 371f;
			Arcade.Panel(panel, "PlaySettingsCard", Arcade.Tint, new Vector2(713f, 600f), new Vector2(leftX, -2f));
			Arcade.Panel(panel, "CabinetSettingsCard", Arcade.Tint, new Vector2(713f, 600f), new Vector2(rightX, -2f));
			Arcade.Display(panel, "PlaySettingsTitle", "Play & display", 33, TextAnchor.MiddleLeft,
				new Vector2(628f, 50f), new Vector2(leftX, 280f), Arcade.Ink);
			Arcade.Display(panel, "CabinetSettingsTitle", "Cabinet & input", 33, TextAnchor.MiddleLeft,
				new Vector2(628f, 50f), new Vector2(rightX, 280f), Arcade.Ink);
			const float topY = 238f;
			const float step = 53f;

			float ly = topY;
			offset          = BuildSettingRowAt(panel, "Timing offset", leftX, ly, () => TimingOffsetDelta?.Invoke(-0.005), () => TimingOffsetDelta?.Invoke(0.005)); ly -= step;
			noteSpeed       = BuildSettingRowAt(panel, "Note speed", leftX, ly, () => NoteSpeedDelta?.Invoke(-0.5f), () => NoteSpeedDelta?.Invoke(0.5f)); ly -= step;
			touchSpeed      = BuildSettingRowAt(panel, "Touch speed", leftX, ly, () => TouchSpeedDelta?.Invoke(-0.5f), () => TouchSpeedDelta?.Invoke(0.5f)); ly -= step;
			volume          = BuildSettingRowAt(panel, "Music volume", leftX, ly, () => MusicVolumeDelta?.Invoke(-0.1f), () => MusicVolumeDelta?.Invoke(0.1f)); ly -= step;
			hitSound        = BuildSettingRowAt(panel, "Hit sounds", leftX, ly, () => HitSoundVolumeDelta?.Invoke(-0.15f), () => HitSoundVolumeDelta?.Invoke(0.15f)); ly -= step;
			backgroundDim   = BuildSettingRowAt(panel, "Screen dim", leftX, ly, () => BackgroundDimDelta?.Invoke(-0.10f), () => BackgroundDimDelta?.Invoke(0.10f)); ly -= step;
			graphicsQuality = BuildSettingRowAt(panel, "Graphics", leftX, ly, () => GraphicsQualityCycle?.Invoke(-1), () => GraphicsQualityCycle?.Invoke(1)); ly -= step;
			renderScale     = BuildSettingRowAt(panel, "Render scale", leftX, ly, () => RenderScaleDelta?.Invoke(-0.05f), () => RenderScaleDelta?.Invoke(0.05f)); ly -= step;
			msaa            = BuildSettingRowAt(panel, "MSAA", leftX, ly, () => MsaaCycle?.Invoke(-1), () => MsaaCycle?.Invoke(1)); ly -= step;
			foveation       = BuildSettingRowAt(panel, "Foveation", leftX, ly, () => FoveationCycle?.Invoke(-1), () => FoveationCycle?.Invoke(1));

			float ry = topY;
			cabinetTheme   = BuildSettingRowAt(panel, "Cabinet theme", rightX, ry, () => CabinetThemeCycle?.Invoke(-1), () => CabinetThemeCycle?.Invoke(1)); ry -= step;
			lightIntensity = BuildSettingRowAt(panel, "Cabinet light", rightX, ry, () => CabinetLightDelta?.Invoke(-0.15f), () => CabinetLightDelta?.Invoke(0.15f)); ry -= step;
			radius         = BuildSettingRowAt(panel, "Board radius", rightX, ry, () => BoardRadiusDelta?.Invoke(-0.05f), () => BoardRadiusDelta?.Invoke(0.05f)); ry -= step;
			distance       = BuildSettingRowAt(panel, "Board distance", rightX, ry, () => BoardDistanceDelta?.Invoke(-0.05f), () => BoardDistanceDelta?.Invoke(0.05f)); ry -= step;
			vertical       = BuildSettingRowAt(panel, "Board height", rightX, ry, () => BoardVerticalDelta?.Invoke(-0.05f), () => BoardVerticalDelta?.Invoke(0.05f)); ry -= step;
			controllerMode = BuildSettingRowAt(panel, "Controller", rightX, ry, () => ControllerModeCycle?.Invoke(-1), () => ControllerModeCycle?.Invoke(1)); ry -= step;
			haptics        = BuildSettingRowAt(panel, "Haptics", rightX, ry, () => HapticsToggle?.Invoke(), () => HapticsToggle?.Invoke()); ry -= step;
			centerDisplay  = BuildSettingRowAt(panel, "Center HUD", rightX, ry, () => CenterDisplayToggle?.Invoke(), () => CenterDisplayToggle?.Invoke()); ry -= step;
			snapTurn       = BuildSettingRowAt(panel, "Turn mode", rightX, ry, () => SnapTurnToggle?.Invoke(), () => SnapTurnToggle?.Invoke());

			Arcade.Button(panel, "Recenter", "Recenter board", new Vector2(420f, 56f), new Vector2(rightX, -242f), () => RecenterRequested?.Invoke(), 32);

			status = Arcade.Display(panel, "Status", "", 25, TextAnchor.MiddleCenter, new Vector2(1420f, 72f), new Vector2(0f, -298f), Arcade.Muted);
			Arcade.Button(panel, "Back", "Back to Songs", new Vector2(300f, 64f), new Vector2(0f, -395f), () => BackRequested?.Invoke(), 32);
			return panel;
		}

		Text BuildSettingRowAt(RectTransform panel, string name, float centerX, float y, Action minus, Action plus)
		{
			Arcade.Panel(panel, name + "Surface", Arcade.Paper, new Vector2(650f, 48f), new Vector2(centerX, y));
			Arcade.Display(panel, name + "Label", name, 28, TextAnchor.MiddleLeft,
				new Vector2(260f, 46f), new Vector2(centerX - 168f, y), Arcade.Ink, 22);
			var previous = Arcade.Button(panel, name + "Minus", "−", new Vector2(68f, 45f), new Vector2(centerX - 10f, y), minus, 33);
			Arcade.Paint(previous, Arcade.Lilac, Arcade.Ink);

			var value = Arcade.Display(panel, name + "Value", "", 28, TextAnchor.MiddleCenter,
				new Vector2(180f, 46f), new Vector2(centerX + 120f, y), Arcade.Blue, 20);

			var next = Arcade.Button(panel, name + "Plus", "+", new Vector2(68f, 45f), new Vector2(centerX + 250f, y), plus, 33);
			Arcade.Paint(next, Arcade.Cyan, Arcade.Ink);
			return value;
		}

		public void SetSettingsValues(AstroDXSettings settings, string statusText)
		{
			_offsetValue.text     = (settings.TimingOffsetSeconds * 1000.0).ToString("+0;-0;0") + " ms";
			_noteSpeedValue.text  = settings.NoteSpeed.ToString("F1");
			_touchSpeedValue.text = settings.TouchSpeed.ToString("F1");
			_volumeValue.text     = Mathf.RoundToInt(settings.MusicVolume * 100f) + "%";
			_hitSoundValue.text   = !settings.HitSoundsEnabled || settings.HitSoundVolume <= 0.001f
				? "OFF"
				: Mathf.RoundToInt(settings.HitSoundVolume * 100f) + "%";
			_dimValue.text        = Mathf.RoundToInt(settings.BackgroundDim * 100f) + "%";
			_radiusValue.text     = settings.BoardRadius.ToString("F2") + " m";
			_distanceValue.text   = settings.BoardDistance.ToString("F2") + " m";
			_verticalValue.text   = settings.BoardVerticalOffset.ToString("F2") + " m";
			_lightValue.text      = settings.CabinetLightIntensity == 0f
				? "off"
				: settings.CabinetLightIntensity.ToString("F2");
			_controllerModeValue.text = settings.ControllerPlayMode switch
			{
				1 => "Physical",
				2 => "RaySweep",
				3 => "Trigger",
				_ => "Auto"
			};
			_hapticsValue.text         = settings.HapticsEnabled ? "ON" : "OFF";
			_centerDisplayValue.text   = settings.ShowCenterDisplay ? "ON" : "OFF";
			_snapTurnValue.text        = settings.SnapTurnEnabled ? "Snap 30°" : "Smooth";
			_cabinetThemeValue.text    = Cabinet2026Textures.GetColors((CabinetTheme2026)settings.CabinetTheme).DisplayName;
			_graphicsQualityValue.text = GraphicsQualityController.FormatPreset(settings.GraphicsQuality);
			_renderScaleValue.text     = Mathf.RoundToInt(settings.RenderScale * 100f) + "%";
			_msaaValue.text            = GraphicsQualityController.FormatMsaa(settings.MsaaLevel);
			_foveationValue.text       = GraphicsQualityController.FormatFoveation(settings.FoveationLevel);
			_settingsStatus.text       = statusText ?? string.Empty;
		}

		// ---------------------------------------------------------------- pause

		RectTransform BuildPause()
		{
			var panel = BuildBase("PausePanel", "Paused");
			Arcade.Panel(panel, "PauseCard", Arcade.Paper, new Vector2(1090f, 380f), new Vector2(0f, 36f));
			var size = new Vector2(470f, 98f);
			var resume = Arcade.Button(panel, "Resume", "Resume", size, new Vector2(-254f, 105f), () => ResumeRequested?.Invoke(), 46);
			Arcade.Paint(resume, Arcade.Yellow, Arcade.Ink);
			Arcade.Button(panel, "Retry", "Retry", size, new Vector2(254f, 105f), () => RetryRequested?.Invoke(), 40);
			Arcade.Button(panel, "Recenter", "Recenter board", size, new Vector2(-254f, -33f), () => RecenterRequested?.Invoke(), 38);
			Arcade.Button(panel, "Library", "Back to library", size, new Vector2(254f, -33f), () => BackRequested?.Invoke(), 38);
			return panel;
		}

		// ---------------------------------------------------------------- results

		RectTransform BuildResults(out Text title, out Text rank, out Text achievement, out Text clear,
			out Text dx, out Text counts, out Text timing)
		{
			var panel = BuildBase("ResultsPanel", "Results");
			Arcade.Panel(panel, "ResultCard", Arcade.Paper, new Vector2(1438f, 550f), new Vector2(0f, -2f));
			title = Arcade.Display(panel, "SongTitle", "", 42, TextAnchor.MiddleLeft,
				new Vector2(1320f, 70f), new Vector2(0f, 220f), Arcade.Ink, 24);
			Arcade.Circle(panel, "RankRim", Arcade.Blue, 335f, new Vector2(-456f, -23f));
			var medallion = Arcade.Circle(panel, "RankDisc", Arcade.Yellow, 295f, new Vector2(-456f, -23f));
			rank = Arcade.Display(medallion.transform, "Rank", "", 118, TextAnchor.MiddleCenter,
				new Vector2(268f, 130f), new Vector2(0f, 5f), Arcade.Ink, 66);

			Arcade.Panel(panel, "AchievementCard", Arcade.Tint, new Vector2(846f, 295f), new Vector2(223f, 37f));
			Arcade.Display(panel, "AchievementLabel", "Achievement", 27, TextAnchor.MiddleLeft,
				new Vector2(452f, 42f), new Vector2(73f, 135f), Arcade.Muted);
			achievement = Arcade.Display(panel, "Achievement", "", 87, TextAnchor.MiddleLeft,
				new Vector2(630f, 117f), new Vector2(164f, 61f), Arcade.Ink, 44);
			Arcade.Panel(panel, "ClearPill", Arcade.Cyan, new Vector2(306f, 55f), new Vector2(423f, -55f));
			clear = Arcade.Display(panel, "ClearStatus", "", 34, TextAnchor.MiddleCenter,
				new Vector2(292f, 50f), new Vector2(423f, -55f), Arcade.Ink, 23);
			dx = Arcade.Display(panel, "DxScore", "", 34, TextAnchor.MiddleLeft,
				new Vector2(430f, 55f), new Vector2(62f, -55f), Arcade.Blue, 20);
			counts = Arcade.Display(panel, "Judgements", "", 30, TextAnchor.MiddleLeft,
				new Vector2(846f, 61f), new Vector2(223f, -157f), Arcade.Ink, 18);
			timing = Arcade.Display(panel, "Timing", "", 27, TextAnchor.MiddleLeft,
				new Vector2(846f, 54f), new Vector2(223f, -218f), Arcade.Muted, 18);

			var retry = Arcade.Button(panel, "Retry", "Retry", new Vector2(372f, 78f), new Vector2(-223f, -349f), () => RetryRequested?.Invoke(), 42);
			Arcade.Paint(retry, Arcade.Yellow, Arcade.Ink);
			Arcade.Button(panel, "Library", "Back to library", new Vector2(422f, 78f), new Vector2(224f, -349f), () => BackRequested?.Invoke(), 40);
			return panel;
		}

		public void SetResults(string title, in ScoreSnapshot score, double achievement)
		{
			_resultsTitle.text = title;
			_resultsRank.text = GradePalette.GetRank(achievement);
			_resultsAchievement.text = achievement.ToString("F4") + "%";
			_resultsClear.text = DescribeClear(score.ClearStatus);
			int stars = GradePalette.GetDxStars(score.DxScore, score.MaxDxScore);
			string starSuffix = stars > 0 ? " " + GradePalette.FormatDxStars(stars) : string.Empty;
			_resultsDx.text = "DX " + score.DxScore + " / " + score.MaxDxScore + starSuffix;
			_resultsCounts.text =
				"Critical " + score.CriticalPerfect + "   Perfect " + score.Perfect +
				"   Great " + score.Great + "   Good " + score.Good + "   Miss " + score.Miss;
			_resultsTiming.text =
				"FAST " + score.FastCount + "   LATE " + score.LateCount +
				"   ·   Combo " + score.Combo + " / " + score.MaxCombo +
				"   ·   Notes " + score.JudgedNotes + " / " + score.TotalNotes;
		}

		static string DescribeClear(ClearStatus status) => status switch
		{
			ClearStatus.AllPerfectPlus => "ALL PERFECT+",
			ClearStatus.AllPerfect     => "ALL PERFECT",
			ClearStatus.FullComboPlus  => "FULL COMBO+",
			ClearStatus.FullCombo      => "FULL COMBO",
			ClearStatus.Clear          => "CLEAR",
			_                          => "FAILED"
		};

		// ---------------------------------------------------------------- loading

		RectTransform BuildLoading(out Text label)
		{
			var panel = BuildBase("LoadingPanel", "Loading chart");
			Arcade.Panel(panel, "MessageCard", Arcade.Paper, new Vector2(1300f, 408f), new Vector2(0f, 38f));
			label = Arcade.Display(panel, "Label", "Loading…", 48, TextAnchor.MiddleCenter,
				new Vector2(1180f, 320f), new Vector2(0f, 38f), Arcade.Ink, 24);

			Arcade.Button(panel, "Back", "Back", new Vector2(340f, 80f), new Vector2(0f, -348f), () => BackRequested?.Invoke());
			return panel;
		}

		public void SetLoading(string text) => _loadingLabel.text = text;

		/// <summary>Updates only the library status line (progress/import feedback).</summary>
		public void SetLibraryStatus(string text) => _libraryStatus.text = text ?? string.Empty;

		// ---------------------------------------------------------------- panel switching

		public UiPanel Current { get; private set; } = UiPanel.None;

		public void ShowPanel(UiPanel panel)
		{
			Current = panel;

			UiBuilder.SetActive(_library.gameObject,    panel == UiPanel.Library);
			UiBuilder.SetActive(_difficulty.gameObject, panel == UiPanel.Difficulty);
			UiBuilder.SetActive(_skins.gameObject,      panel == UiPanel.Skins);
			UiBuilder.SetActive(_settings.gameObject,   panel == UiPanel.Settings);
			UiBuilder.SetActive(_pause.gameObject,      panel == UiPanel.Pause);
			UiBuilder.SetActive(_results.gameObject,    panel == UiPanel.Results);
			UiBuilder.SetActive(_loading.gameObject,    panel == UiPanel.Loading);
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
		}

		/// <summary>Board-local offset of the canvas in front of the panel plane (1 = playfield radius).</summary>
		const float PanelOffsetUnits = 0.24f;
	}
}
