using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arcade = AstroDX.Runtime.Presentation.ArcadeMenuStyle;
using AstroDX.Runtime.Content;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Networking;
using System.IO;

namespace AstroDX.Runtime.Presentation
{
	internal sealed class OnlineCatalogPanel
	{
		const int RowsPerPage = 7;
		const int DifficultySlots = 8;
		readonly RawImage _detailCover;

		readonly Action<Guid> _request;
		readonly Action<OnlineCatalog.Entry> _requestCommunity;
		readonly UiTextBindings _labels;
		readonly Button[] _rows = new Button[RowsPerPage];
		readonly Text[] _rowTitles = new Text[RowsPerPage];
		readonly Text[] _rowArtists = new Text[RowsPerPage];
		readonly RawImage[] _rowCovers = new RawImage[RowsPerPage];
		readonly string[] _visibleCoverUrls = new string[RowsPerPage];
		readonly Dictionary<string, Texture2D> _coverTextures = new(StringComparer.Ordinal);
		readonly Queue<string> _coverAge = new();
		UnityWebRequest _coverRequest;
		string _coverRequestUrl;
		const int CoverCacheLimit = 28;
		const int CoverByteLimit = 2 * 1024 * 1024;

		readonly Image[] _rowMarkers = new Image[RowsPerPage];
		readonly Image[] _difficultyChips = new Image[DifficultySlots];
		readonly Text[] _difficultyLabels = new Text[DifficultySlots];
		readonly Text _pageLabel;
		readonly Button _previousPage;
		readonly Button _nextPage;
		readonly Text _trackTitle;
		readonly Text _trackArtist;
		readonly Button _download;
		readonly Text _status;
		readonly GameObject _statusRail;
		readonly Image _progressTrack;
		readonly Image _progressFill;
		readonly Button _sourceButton;
		readonly RectTransform _sourceMenu;
		readonly Button[] _sourceMenuItems = new Button[6];
		readonly Text[] _sourceMenuDescriptions = new Text[6];
		readonly Button _sourceMenuBack;
		readonly Text _catalogTitle;
		readonly Text _difficultyMissing;
		readonly RectTransform _panel;
		readonly ChartBrowseQuery _query = new();
		readonly Button _difficultyFilter;
		readonly Button _levelFilter;
		readonly RectTransform _levelDropdown;
		readonly Button[] _levelOptions = new Button[8];
		readonly Button _sortFilter;
		readonly Button _sortDirection;
		readonly RectTransform _sortDropdown;
		readonly Button[] _sortOptions = new Button[7];
		readonly Func<int, string, string, Task<OnlineCatalog.Entry[]>> _loadMajdata;
		readonly Func<int, Task<IReadOnlyList<OnlineCatalog.Entry>>> _loadCommunity;
		readonly HashSet<Guid> _majdataIds = new();
		bool _majdataLoaded;
		bool _liveStarted;
		bool _searchPending;
		float _searchDebounce;
		string _majdataSearch = string.Empty;
		string _majdataSort = string.Empty;
		internal Task PendingRequest { get; private set; } = Task.CompletedTask;
		readonly Dictionary<int, IReadOnlyList<OnlineCatalog.Entry>> _sourceItems = new();
		// The Majdata.Net tab browses the site's own directory instead of the curated list:
		// 30 charts per request, extended as the player pages past the fetched window, and
		// searched server-side so a query reaches the whole 20k-chart catalogue.
		readonly List<OnlineCatalog.Entry> _majdataEntries = new();
		int _majdataNextPage;
		bool _majdataHasMore = true;
		bool _majdataLoading;
		int _majdataGeneration;
		IReadOnlyList<OnlineCatalog.Entry> _entries = OnlineCatalog.Entries;
		int _source;
		int _sourceRequest;
		bool _sourceLoading;
		bool _sourceFailed;
		HashSet<Guid> _installed = new();
		HashSet<string> _installedCommunity = new();
		int _stage = -1;
		long _received;
		long _total;

		readonly InputField _search;
		Button _searchButton;
		RectTransform _searchPopup;
		readonly Button _searchClear;
		string _searchText = string.Empty;
		bool _searchDirty;
		bool _sourceMenuOpen;
		bool _sortDropdownOpen;
		bool _sortAscending = true;

		int _page;
		int _selectedRow;

		/// <summary>Let the menu apply its shared popup-open motion to this panel's layers.</summary>
		internal System.Action<RectTransform> PopupOpened;
		bool _busy;
		string _message;

		IReadOnlyList<OnlineCatalog.Entry> _visible = OnlineCatalog.Entries;

		/// <summary>The filtered chart list of the current source; recomputed when the search changes.</summary>
		IReadOnlyList<OnlineCatalog.Entry> Visible
		{
			get
			{
				if (_searchDirty)
				{
					_visible = VisibleEntries();
					_searchDirty = false;
					if (_page > 0 && _page * RowsPerPage >= _visible.Count)
						_page = 0;
				}
				return _visible;
			}
		}

		int PageCount => (Visible.Count + RowsPerPage - 1) / RowsPerPage;
		int FirstEntry => _page * RowsPerPage;
		OnlineCatalog.Entry SelectedEntry => FirstEntry + _selectedRow < Visible.Count &&
			FirstEntry + _selectedRow >= 0
			? Visible[FirstEntry + _selectedRow] : null;

		public OnlineCatalogPanel(RectTransform panel, UiTextBindings labels, Action<Guid> request,
			Action<OnlineCatalog.Entry> requestCommunity, Action back,
			Func<int, string, string, Task<OnlineCatalog.Entry[]>> majdataLoader = null,
			Func<int, Task<IReadOnlyList<OnlineCatalog.Entry>>> communityLoader = null)
		{
			_panel = panel;
			_loadMajdata = majdataLoader ?? ((page, search, sort) => Task.Run(() => CommunityChartCatalog.LoadMajdata(page, search, sort)));
			_loadCommunity = communityLoader ?? (source => Task.Run<IReadOnlyList<OnlineCatalog.Entry>>(() => source switch
			{
				1 => CommunityChartCatalog.LoadInote(), 2 => CommunityChartCatalog.LoadWmc(),
				4 => CommunityChartCatalog.LoadTalo(), 5 => CommunityChartCatalog.LoadMai2(), _ => Array.Empty<OnlineCatalog.Entry>()
			}));
			_request = request;
			_requestCommunity = requestCommunity;
			_labels = labels;
			_labels.Bind(Arcade.Display(panel, "Title", string.Empty, 42, TextAnchor.MiddleLeft,
				new Vector2(242f, 70f), new Vector2(-623f, 367f), Arcade.Ink, 24), UiText.OnlineImport);
			var backButton = Arcade.Button(panel, "Back", string.Empty, new Vector2(218f, 72f), new Vector2(634f, 367f), back, 35);
			BindButton(backButton, UiText.Back);

			// One Source button replaces the five side-by-side tabs: it opens an overlay
			// submenu (ToggleSourceMenu) that lists every source with a description, so the
			// header keeps room for the title and back button on the narrow catalog rail.
			var sources = Arcade.Panel(panel, "ChartSources", Arcade.Ink, new Vector2(950f, 78f),
				new Vector2(0f, 367f)).rectTransform;
			_sourceButton = Arcade.Button(sources, "SourceButton", string.Empty, new Vector2(240f, 60f),
				new Vector2(-325f, 0f), ToggleSourceMenu, 28);
			BindButton(_sourceButton, UiText.ChartSource);

			// Source submenu: an overlay covering the song list while open. Each row names a
			// source and its description; picking one switches the catalog (SelectSource, which
			// keeps the paging and late-response guards) and returns to the list.
			_sourceMenu = Arcade.Panel(panel, "SourceMenu", Arcade.Paper, new Vector2(1000f, 620f),
				new Vector2(0f, 20f)).rectTransform;
			_sourceMenu.GetComponent<Image>().raycastTarget = true;
			_sourceMenuBack = Arcade.Button(_sourceMenu, "SourceMenuBack", string.Empty, new Vector2(200f, 60f),
				new Vector2(360f, 254f), CloseSourceMenu, 30);
			BindButton(_sourceMenuBack, UiText.Back);
			// The menu lists the sources in the old tab order; TaloBot is source 4 and the
			// web-source hub is source 3, matching SelectSourceAsync's indices.
			(string name, string desc, int index)[] sourceInfo = {
				("Majdata.Net", "20k+ charts · server search & sorting", 0),
				("INOTE", "Community curated collection", 1),
				("AWMC", "AWMC-MaiArchive community charts", 2),
				("TaloBot", "TaloBot community collection", 4),
				("Mai2 / OneCat", "Direct HTTPS · chart catalog", 5),
				("WebSources", "External links & web sources", 3)
			};
			for (int i = 0; i < sourceInfo.Length; i++)
			{
				int sourceIndex = sourceInfo[i].index;
				float y = 166f - i * 76f;
				_sourceMenuItems[i] = Arcade.Button(_sourceMenu, "Source" + i, sourceInfo[i].name,
					new Vector2(880f, 64f), new Vector2(-40f, y), () => SelectSourceFromMenu(sourceIndex), 28);
				Text name = _sourceMenuItems[i].transform.Find("Label").GetComponent<Text>();
				name.alignment = TextAnchor.MiddleLeft;
				name.rectTransform.sizeDelta = new Vector2(840f, 26f);
				name.rectTransform.anchoredPosition = new Vector2(0f, 12f);
				_sourceMenuDescriptions[i] = Arcade.Display(_sourceMenuItems[i].transform, "Desc", sourceInfo[i].desc,
					22, TextAnchor.MiddleLeft, new Vector2(840f, 24f), new Vector2(0f, -16f), Arcade.Muted, 16);
			}
			BindButton(_sourceMenuItems[5], UiText.MoreSources);
			_sourceMenu.SetAsLastSibling();
			_sourceMenu.gameObject.SetActive(false);

			// Search is a button, not a permanent box: the shops list thousands of charts, but the
			// filter is used intermittently and a permanent field ate a whole row of the panel.
			// Pressing it pops an input bar over the list; the headset opens its system keyboard
			// for the focused field (PICO: system keyboard).
			_searchButton = Arcade.Button(panel, "SearchButton", "", new Vector2(140f, 50f), new Vector2(-43f, 275f),
				ToggleSearchPopup, 30);
			BindButton(_searchButton, UiText.Search);
			_searchPopup = Arcade.Panel(panel, "SearchPopup", Arcade.Paper, new Vector2(1000f, 88f), new Vector2(0f, 506f)).rectTransform;
			_searchPopup.GetComponent<Image>().raycastTarget = true;
			_search = CreateSearchField(_searchPopup, 0f);
			((RectTransform)_search.transform).sizeDelta = new Vector2(770f, 56f);
			((RectTransform)_search.transform).anchoredPosition = new Vector2(-100f, 0f);
			_labels.Bind(_search.placeholder as Text ?? _search.transform.Find("Placeholder").GetComponent<Text>(), UiText.SearchCharts);
			_search.onValueChanged.AddListener(ApplySearch);
			_search.onEndEdit.AddListener(_ => CloseSearchPopup());
			var sync = panel.gameObject.AddComponent<SearchSync>();
			sync.Owner = this;
			sync.Field = _search;
			_searchClear = Arcade.Button(_searchPopup, "SearchClear", "", new Vector2(68f, 56f), new Vector2(342f, 0f),
				() => { ClearSearch(); CloseSearchPopup(); }, 30);
			BindButton(_searchClear, UiText.SearchClear);
			_searchPopup.SetAsLastSibling();
			_searchPopup.gameObject.SetActive(false);
			Button done = Arcade.Button(_searchPopup, "SearchDone", "", new Vector2(104f, 56f),
				new Vector2(444f, 0f), CloseSearchPopup, 28);
			BindButton(done, UiText.SearchDone);
			_difficultyFilter = Arcade.Button(panel, "DifficultyFilter", "", new Vector2(195f, 50f),
				new Vector2(-628f, 275f), () => ChangeFilter(0), 25);
			_levelFilter = Arcade.Button(panel, "LevelFilter", "", new Vector2(135f, 50f),
				new Vector2(-443f, 275f), ToggleLevelDropdown, 25);
			_levelDropdown = MenuUi.MakeLevelDropdown(panel, new Vector2(-443f, 57f), _levelOptions,
				() => _query.LevelBand, band =>
				{
					CloseLevelDropdown();
					if (!_busy) SetFilters(_query.Difficulty, band, _query.Sort);
				}, _labels);
			// Sort is a dropdown now: the button shows the current sort and opens the list;
			// a separate direction toggle flips ASC/DESC for the local sorts.
			_sortFilter = Arcade.Button(panel, "SortFilter", "", new Vector2(150f, 50f),
				new Vector2(-276f, 275f), ToggleSortDropdown, 25);
			_sortDirection = Arcade.Button(panel, "SortDirection", "", new Vector2(70f, 50f),
				new Vector2(-158f, 275f), ToggleSortDirection, 20);
			_sortDropdown = Arcade.Panel(panel, "SortDropdown", Arcade.Paper, new Vector2(320f, 330f),
				new Vector2(-276f, 80f)).rectTransform;
			_sortDropdown.GetComponent<Image>().raycastTarget = true;
			// One entry per sort family: Level is one entry because its direction comes from
			// the ASC/DESC toggle, and the server orders the popularity sorts themselves.
			UiText[] sortLabels = { UiText.SortSource, UiText.SortTitle, UiText.SortArtist,
				UiText.LevelFilter, UiText.SortRated, UiText.SortDownloaded, UiText.SortCommented };
			for (int i = 0; i < sortLabels.Length; i++)
			{
				int sortIndex = i;
				float y = 130f - i * 44f;
				_sortOptions[i] = Arcade.Button(_sortDropdown, "Sort" + i, "",
					new Vector2(300f, 40f), new Vector2(0f, y), () => SelectSort(sortIndex), 24);
				BindButton(_sortOptions[i], sortLabels[i]);
			}
			_sortDropdown.SetAsLastSibling();
			_sortDropdown.gameObject.SetActive(false);

			Arcade.Panel(panel, "SongListSurface", Arcade.Tint, new Vector2(798f, 588f), new Vector2(-356f, -48f));
			_catalogTitle = Arcade.Display(panel, "CatalogTitle", string.Empty, 34, TextAnchor.MiddleLeft,
				new Vector2(744f, 42f), new Vector2(-356f, 224f), Arcade.Ink);

			for (int i = 0; i < RowsPerPage; i++)
			{
				int row = i;
				Button button = Arcade.Button(panel, "SongRow" + i, "", new Vector2(744f, 60f),
					new Vector2(-356f, 170f - i * 65f), () => SelectRow(row), 31);
				_rows[i] = button;
				_rowCovers[i] = MenuUi.CreateRowCover(button.transform, -313f);
				Text title = button.transform.Find("Label").GetComponent<Text>();
				title.alignment = TextAnchor.MiddleLeft;
				title.rectTransform.sizeDelta = new Vector2(628f, 32f);
				title.rectTransform.anchoredPosition = new Vector2(39f, 10f);
				_rowTitles[i] = title;
				_rowArtists[i] = Arcade.Display(button.transform, "Artist", "", 23, TextAnchor.MiddleLeft,
					new Vector2(628f, 22f), new Vector2(39f, -18f), Arcade.Muted, 19);
				_rowMarkers[i] = Arcade.Panel(button.transform, "SelectedMarker", Arcade.Cyan,
					new Vector2(8f, 40f), new Vector2(-348f, 0f));
			}

			_previousPage = Arcade.Button(panel, "PrevPage", string.Empty, new Vector2(190f, 62f),
				new Vector2(-633f, -301f), () => ChangePage(-1), 31);
			_nextPage = Arcade.Button(panel, "NextPage", string.Empty, new Vector2(190f, 62f),
				new Vector2(-79f, -301f), () => ChangePage(1), 31);
			BindButton(_previousPage, UiText.Previous);
			BindButton(_nextPage, UiText.Next);
			_pageLabel = Arcade.Display(panel, "Page", "", 31, TextAnchor.MiddleCenter,
				new Vector2(152f, 62f), new Vector2(-356f, -301f), Arcade.Muted);

			RectTransform card = Arcade.Panel(panel, "TrackCard", Arcade.Paper, new Vector2(702f, 640f),
				new Vector2(404f, -49f)).rectTransform;
			Arcade.Panel(card, "TrackHeader", Arcade.Lilac, new Vector2(660f, 222f), new Vector2(0f, 186f));
			_detailCover = MenuUi.CreateRowCover(card, -217f);
			_detailCover.rectTransform.anchoredPosition = new Vector2(-217f, 186f);
			_detailCover.rectTransform.sizeDelta = new Vector2(170f, 170f);
			_trackTitle = Arcade.Display(card, "TrackTitle", "", 50, TextAnchor.MiddleLeft,
				new Vector2(420f, 112f), new Vector2(101f, 218f), Arcade.Ink, 26);
			_trackArtist = Arcade.Display(card, "TrackArtist", "", 30, TextAnchor.MiddleLeft,
				new Vector2(420f, 52f), new Vector2(101f, 139f), Arcade.Muted, 20);
			_labels.Bind(Arcade.Display(card, "DifficultyTitle", string.Empty, 31, TextAnchor.MiddleLeft,
				new Vector2(620f, 45f), new Vector2(0f, 39f), Arcade.Ink), UiText.Difficulties);

			for (int i = 0; i < DifficultySlots; i++)
			{
				Vector2 position = new Vector2(-157f + (i % 2) * 314f, -10f - (i / 2) * 48f);
				Image chip = Arcade.Panel(card, "Difficulty" + i, Arcade.Tint, new Vector2(302f, 44f), position);
				_difficultyChips[i] = chip;
				_difficultyLabels[i] = Arcade.Display(chip.transform, "Label", "", 32, TextAnchor.MiddleCenter,
					new Vector2(278f, 42f), Vector2.zero, Arcade.Ink, 20);
			}

			_difficultyMissing = Arcade.Display(card, "DifficultyMissing", "", 28, TextAnchor.MiddleCenter,
				new Vector2(620f, 60f), new Vector2(0f, -65f), Arcade.Muted, 21);
			_labels.Bind(_difficultyMissing, UiText.UnknownDifficulties);

			_download = Arcade.Button(card, "DownloadAndImport", string.Empty, new Vector2(620f, 88f),
				new Vector2(0f, -231f), RequestSelected, 43);
			Arcade.Paint(_download, Arcade.Yellow, Arcade.Ink);

			_labels.Bind(Arcade.Display(card, "ExternalImportHint", "", 25, TextAnchor.MiddleCenter,
				new Vector2(630f, 35f), new Vector2(0f, -288f), Arcade.Muted, 19), UiText.ExternalImportHint);

			_statusRail = Arcade.Panel(panel, "StatusRail", Arcade.Ink, new Vector2(1510f, 64f),
				new Vector2(0f, -418f)).gameObject;
			_status = Arcade.Display(panel, "Status", "", 27, TextAnchor.MiddleCenter,
				new Vector2(1440f, 59f), new Vector2(0f, -418f), Arcade.White, 19);

			_progressTrack = Arcade.Panel(panel, "ProgressTrack", Arcade.Muted, new Vector2(1440f, 8f),
				new Vector2(0f, -443f));
			_progressFill = Arcade.Panel(_progressTrack.transform, "ProgressFill", Arcade.Cyan, new Vector2(1440f, 8f), Vector2.zero);
			_progressFill.type = Image.Type.Filled;
			_progressFill.fillMethod = Image.FillMethod.Horizontal;
			// Every other child of the panel was created after the popup, so re-assert the
			// popup's place at the end of the sibling order: it must draw above the content.
			_searchPopup.SetAsLastSibling();
			RefreshPage();
			SetStatus(string.Empty, false);
		}

		static readonly OnlineCatalog.Entry[] WebSources =
		{
			new("Mai2 / OneCat", "dw.moant.cn", CommunityChartCatalog.Mai2Site),
			new("TaloBot", "adx.talobot.top", "https://adx.talobot.top/"),
			new("INOTE", "adxdls.saop.cc", "https://adxdls.saop.cc/charts"),
			new("Majdata.Net", "majdata.net", "https://majdata.net/"),
			new("Fanmade Portal", "fanmadeportal.com", "https://fanmadeportal.com/top/"),
			new("SimaiHub", "simaihub.dev", "https://simaihub.dev/")
		};

		static bool HasNativePlan(IReadOnlyList<OnlineCatalog.Entry> entries)
		{
			foreach (var entry in entries)
				if (entry.Plan != OnlineCatalog.DownloadPlan.None)
					return true;
			return false;
		}

		void SelectSource(int source) => _ = SelectSourceAsync(source);

		internal async Task SelectSourceAsync(int source)
		{
			if (_busy || source < 0 || source > 5) return;
			if (_source == source && !_sourceFailed &&
			    ((source == 0 && _majdataLoaded) || source == 3 || HasNativePlan(_entries))) return;
			int request = ++_sourceRequest;
			++_majdataGeneration;
			_liveStarted = true;
			_searchPending = _majdataLoading = false;
			_source = source;
			_page = _selectedRow = 0;
			_sourceLoading = _sourceFailed = false;
			_message = string.Empty;
			CloseSearchPopup();
			_search.SetTextWithoutNotify(string.Empty);
			_searchText = _query.Search = string.Empty;
			_searchDirty = true;
			if (source == 0)
			{
				if (_majdataLoaded && _majdataSearch.Length == 0 && _majdataSort == ServerSortToken)
				{
					_entries = _majdataEntries;
					RefreshPage();
					return;
				}
				await LoadMajdataPageAsync(0, replace: true);
				return;
			}
			if (source == 3) _entries = WebSources;
			else if (_sourceItems.TryGetValue(source, out var cached) && HasNativePlan(cached)) _entries = cached;
			else
			{
				_entries = Array.Empty<OnlineCatalog.Entry>();
				_sourceLoading = true;
				RefreshPage();
				try
				{
					var entries = await _loadCommunity(source);
					if (request != _sourceRequest || _panel == null) return;
					_sourceItems[source] = entries ?? Array.Empty<OnlineCatalog.Entry>();
					_sourceLoading = false;
					_entries = _sourceItems[source];
				}
				catch (Exception error)
				{
					if (request != _sourceRequest || _panel == null) return;
					_sourceLoading = false;
					_sourceFailed = true;
					Debug.LogWarning("[AstroDX] Community catalog: " + error.Message);
				}
			}
			_searchDirty = true;
			RefreshPage();
		}

		bool IsInstalled(OnlineCatalog.Entry entry) => entry != null && (
			(entry.Id != Guid.Empty && _installed.Contains(entry.Id)) ||
			(entry.Key != null && _installedCommunity.Contains(entry.Key)));

		public void SetInstalled(HashSet<Guid> ids)
		{
			_installed = ids;
			RefreshPage();
		}

		/// <summary>Marks the community charts whose packages are already in the library.</summary>
		public void SetInstalledCommunity(HashSet<string> keys)
		{
			_installedCommunity = keys ?? new HashSet<string>();
			RefreshPage();
		}

		public void SetProgress(int stage, long received, long total)
		{
			_stage = stage;
			_received = received;
			_total = total;
			RefreshStatus();
		}

		void BindButton(Button button, UiText key) => _labels.Bind(button.transform.Find("Label").GetComponent<Text>(), key);

		public void SetStatus(string message, bool busy)
		{
			_message = message;
			_busy = busy;
			_stage = -1;
			RefreshStatus();
			RefreshControls();
		}

		public void RefreshLanguage()
		{
			RefreshPage();
		}

		void RefreshStatus()
		{
			_status.text = string.IsNullOrWhiteSpace(_message)
				? (_busy ? _labels.Get(UiText.DownloadingAndImporting) : string.Empty)
				: _message;
			// Source-loading text must not erase the import progress/result of another shop once its
			// catalog is in: a download from INOTE, AWMC or TaloBot reports through this same rail.
			if (!_busy)
			{
				if (_sourceLoading)
					_status.text = _labels.Get(UiText.SourceLoading);
				else if (_sourceFailed)
					_status.text = _labels.Get(UiText.SourceFailed);
				else if (!_busy && string.IsNullOrWhiteSpace(_message))
					_status.text = string.Empty;
				if (_source == 0 && _majdataLoaded && !_sourceLoading && !_sourceFailed && string.IsNullOrWhiteSpace(_message))
					_status.text = _labels.Format(UiText.LoadedCharts, _majdataEntries.Count);
			}
			bool progressVisible = _source != 3 && _busy && _stage >= 0;
			bool determinate = progressVisible && (_stage == 0 || _stage == 1) && _total > 0;
			if (progressVisible)
			{
				string phase = _labels.Get(_stage == 0 ? UiText.ChartTransfer :
					_stage == 1 ? UiText.AudioTransfer : UiText.CheckingChart);
				_status.text = _stage == 2 ? phase : determinate
					? $"{phase} · {100L * _received / _total}%"
					: $"{phase} · {_received / 1024} KiB";
			}
			UiBuilder.SetActive(_statusRail, _status.text.Length > 0);
			UiBuilder.SetActive(_progressTrack.gameObject, determinate);
			_progressFill.fillAmount = determinate ? (float)_received / _total : 0f;
			UiBuilder.SetButtonLabel(_download, _labels.Get(
				SelectedEntry != null && SelectedEntry.Plan != OnlineCatalog.DownloadPlan.None
					? IsInstalled(SelectedEntry) ? UiText.CatalogDownloaded :
						_busy ? UiText.ImportInProgress : UiText.DownloadImport
					: _source != 0 ? UiText.OpenChartPage : IsInstalled(SelectedEntry) ?
						UiText.CatalogDownloaded : _busy ? UiText.ImportInProgress : UiText.DownloadImport));
		}


		static bool SourceSearches(int source) => source != 3;

		internal string SearchText => _searchText;

		internal void ApplySearch(string value)
		{
			_searchText = value ?? string.Empty;
			_query.Search = _searchText;
			_searchDirty = true;
			_page = _selectedRow = 0;
			if (_source == 0)
			{
				++_majdataGeneration; // typing makes an older response obsolete immediately
				_majdataLoading = _sourceLoading = false;
				_searchPending = true;
				_searchDebounce = 0.35f;
			}
			RefreshPage();
		}

		internal void TickRemoteQueries(float dt)
		{
			if (_panel == null || !_panel.gameObject.activeInHierarchy) return;
			TickCovers();
			if (!_liveStarted)
			{
				_liveStarted = true;
				if (_source == 0 && !_majdataLoaded && !_searchPending)
					PendingRequest = LoadMajdataPageAsync(0, replace: true);
			}
			if (!_searchPending || _source != 0) return;
			_searchDebounce -= Mathf.Max(0f, dt);
			if (_searchDebounce > 0f) return;
			_searchPending = false;
			PendingRequest = LoadMajdataPageAsync(0, replace: true);
		}

		void Suspend()
		{
			CloseLevelDropdown();
			CancelCoverRequest();
			CloseSearchPopup();
			++_sourceRequest;
			++_majdataGeneration;
			_sourceLoading = _majdataLoading = false;
			_liveStarted = false;
		}

		sealed class SearchSync : MonoBehaviour
		{
			internal OnlineCatalogPanel Owner;
			internal InputField Field;
			void LateUpdate()
			{
				if (Owner == null) return;
				Owner.TickRemoteQueries(Time.unscaledDeltaTime);
				if (Field != null && Field.gameObject.activeInHierarchy && Field.text != Owner.SearchText)
					Owner.ApplySearch(Field.text);
			}
			void OnDisable() => Owner?.Suspend();
			void OnDestroy() => Owner?.DisposeCovers();
		}

		/// <summary>Opens or closes the search bar. Opening focuses the field, which summons the system keyboard.</summary>
		public void ToggleSearchPopup()
		{
			CloseLevelDropdown();
			if (_searchPopup.gameObject.activeSelf) { CloseSearchPopup(); return; }
			if (_busy || !SourceSearches(_source)) return;
			_searchPopup.SetAsLastSibling();
			_searchPopup.gameObject.SetActive(true);
			PopupOpened?.Invoke(_searchPopup);
			_search.interactable = true;
			_search.ActivateInputField();
			RefreshControls();
		}

		void CloseSearchPopup()
		{
			if (_searchPopup == null || !_searchPopup.gameObject.activeSelf) return;
			_searchPopup.gameObject.SetActive(false);
			_search.DeactivateInputField();
		}

		void ClearSearch()
		{
			if (_search != null && _search.text.Length != 0)
				_search.text = string.Empty;
			else
				ApplySearch(string.Empty);
		}

		IReadOnlyList<OnlineCatalog.Entry> VisibleEntries()
		{
			IReadOnlyList<OnlineCatalog.Entry> entries = _source == 3 ? _entries :
				_query.Entries(_entries, !(_source == 0 && _majdataLoaded && _majdataSearch == _searchText));
			// The shared query always compares titles and artists ascending; the direction
			// toggle lives in this panel, so a descending text sort reverses the result here.
			// Level already carries its direction in the sort itself and the popularity
			// orders are the server's, so only the text sorts are flipped.
			if (!_sortAscending && (_query.Sort == ChartListSort.Title || _query.Sort == ChartListSort.Artist))
			{
				var flipped = new List<OnlineCatalog.Entry>(entries);
				flipped.Reverse();
				return flipped;
			}
			return entries;
		}

		internal void SetFilters(int difficulty, int band, ChartListSort sort)
		{
			string previousSort = ServerSortToken;
			_query.Difficulty = Mathf.Clamp(difficulty, 0, 7);
			_query.LevelBand = Mathf.Clamp(band, 0, 7);
			_query.Sort = sort;
			_searchDirty = true;
			_page = _selectedRow = 0;
			RefreshPage();
			if (_source == 0 && _liveStarted && previousSort != ServerSortToken)
				PendingRequest = LoadMajdataPageAsync(0, replace: true);
		}

		void ChangeFilter(int filter)
		{
			if (_busy) return;
			int difficulty = filter == 0 ? (_query.Difficulty + 1) % 8 : _query.Difficulty;
			int band = filter == 1 ? (_query.LevelBand + 1) % 8 : _query.LevelBand;
			SetFilters(difficulty, band, _query.Sort);
		}

		void ToggleSourceMenu()
		{
			CloseLevelDropdown();
			if (_sourceMenuOpen) { CloseSourceMenu(); return; }
			if (_busy) return;
			_sourceMenuOpen = true;
			_sourceMenu.SetAsLastSibling();
			_sourceMenu.gameObject.SetActive(true);
			PopupOpened?.Invoke(_sourceMenu);
			RefreshControls();
		}

		void CloseSourceMenu()
		{
			if (!_sourceMenuOpen || _sourceMenu == null) return;
			_sourceMenuOpen = false;
			_sourceMenu.gameObject.SetActive(false);
		}

		void SelectSourceFromMenu(int source)
		{
			CloseSourceMenu();
			SelectSource(source);
		}

		void CloseLevelDropdown()
		{
			if (_levelDropdown != null) UiBuilder.SetActive(_levelDropdown.gameObject, false);
		}

		void ToggleLevelDropdown()
		{
			if (_busy || _levelDropdown.gameObject.activeSelf) { CloseLevelDropdown(); return; }
			CloseSortDropdown();
			CloseSearchPopup();
			CloseSourceMenu();
			MenuUi.RefreshLevelDropdown(_levelOptions, _query.LevelBand, _labels);
			_levelDropdown.SetAsLastSibling();
			_levelDropdown.gameObject.SetActive(true);
			PopupOpened?.Invoke(_levelDropdown);
		}

		void ToggleSortDropdown()
		{
			CloseLevelDropdown();
			if (_sortDropdownOpen) { CloseSortDropdown(); return; }
			if (_busy) return;
			_sortDropdownOpen = true;
			_sortDropdown.SetAsLastSibling();
			_sortDropdown.gameObject.SetActive(true);
			PopupOpened?.Invoke(_sortDropdown);
			RefreshControls();
		}

		void CloseSortDropdown()
		{
			if (!_sortDropdownOpen || _sortDropdown == null) return;
			_sortDropdownOpen = false;
			_sortDropdown.gameObject.SetActive(false);
		}

		void SelectSort(int sortIndex)
		{
			CloseSortDropdown();
			if (_busy) return;
			ChartListSort newSort = sortIndex switch {
				0 => ChartListSort.Source,
				1 => ChartListSort.Title,
				2 => ChartListSort.Artist,
				3 => _sortAscending ? ChartListSort.LevelAscending : ChartListSort.LevelDescending,
				4 => ChartListSort.HighestRated,
				5 => ChartListSort.MostDownloaded,
				6 => ChartListSort.MostCommented,
				_ => ChartListSort.Source
			};
			SetFilters(_query.Difficulty, _query.LevelBand, newSort);
		}

		void ToggleSortDirection()
		{
			if (_busy) return;
			_sortAscending = !_sortAscending;
			ChartListSort newSort = _query.Sort;
			if (_query.Sort == ChartListSort.LevelAscending || _query.Sort == ChartListSort.LevelDescending)
				newSort = _sortAscending ? ChartListSort.LevelAscending : ChartListSort.LevelDescending;
			SetFilters(_query.Difficulty, _query.LevelBand, newSort);
		}

		string ServerSortToken => _query.Sort switch
		{
			ChartListSort.HighestRated => "topp", ChartListSort.MostDownloaded => "playp",
			ChartListSort.MostCommented => "commp", _ => string.Empty
		};

		/// <summary>
		///     The search box. A UGUI <see cref="InputField" /> hands focus to the platform input method, so
		///     touching it on PICO raises the headset's system keyboard.
		/// </summary>
		static InputField CreateSearchField(RectTransform panel, float y)
		{
			Image box = Arcade.Panel(panel, "SearchBox", Arcade.Tint, new Vector2(690f, 50f), new Vector2(-356f, y));
			box.raycastTarget = true; // the touch router only clicks raycast targets
			Text text = Arcade.Display(box.transform, "Text", string.Empty, 28, TextAnchor.MiddleLeft,
				new Vector2(658f, 44f), Vector2.zero, Arcade.Ink, 20);
			text.horizontalOverflow = HorizontalWrapMode.Overflow;
			Text placeholder = Arcade.Display(box.transform, "Placeholder", string.Empty, 28, TextAnchor.MiddleLeft,
				new Vector2(658f, 44f), Vector2.zero, Arcade.Muted, 20);
			placeholder.horizontalOverflow = HorizontalWrapMode.Overflow;
			foreach (Text label in new[] { text, placeholder })
			{
				label.rectTransform.anchorMin = Vector2.zero;
				label.rectTransform.anchorMax = Vector2.one;
				label.rectTransform.offsetMin = new Vector2(14f, 4f);
				label.rectTransform.offsetMax = new Vector2(-14f, -4f);
			}

			var field = box.gameObject.AddComponent<InputField>();
			field.textComponent = text;
			field.placeholder = placeholder;
			field.targetGraphic = box;
			field.lineType = InputField.LineType.SingleLine;
			field.characterLimit = 48;
			return field;
		}


		/// <summary>Fetch one server page, tied to its source, query and sort. No late response may
		///     replace a different source or a newer query. The last partial UI page is filled before
		///     advancing it, so records 30..34 do not disappear between 30-item server pages.</summary>
		internal async Task LoadMajdataPageAsync(int page, bool replace = false)
		{
			if (_source != 0 || (!replace && (_majdataLoading || !_majdataHasMore))) return;
			int generation = ++_majdataGeneration;
			int request = _sourceRequest;
			string search = _searchText;
			string sort = ServerSortToken;
			_searchPending = false;
			_majdataLoading = _sourceLoading = true;
			_sourceFailed = false;
			if (replace)
			{
				bool recommendations = !_majdataLoaded && _majdataEntries.Count == 0 && search.Length == 0;
				_majdataEntries.Clear();
				_majdataIds.Clear();
				_majdataNextPage = 0;
				_majdataHasMore = true;
				_majdataLoaded = false;
				_entries = recommendations ? OnlineCatalog.Entries : _majdataEntries;
				_page = _selectedRow = 0;
			}
			_majdataSearch = search;
			_majdataSort = sort;
			_searchDirty = true;
			RefreshPage();
			OnlineCatalog.Entry[] items = null;
			string failure = null;
			try { items = await _loadMajdata(page, search, sort); }
			catch (Exception error) { failure = error.Message; }
			if (generation != _majdataGeneration || request != _sourceRequest || _source != 0 ||
			    search != _searchText || sort != ServerSortToken || _panel == null) return;
			_majdataLoading = _sourceLoading = false;
			if (failure != null)
			{
				_sourceFailed = true;
				Debug.LogWarning("[AstroDX] Majdata directory: " + failure);
				RefreshPage();
				return;
			}
			items ??= Array.Empty<OnlineCatalog.Entry>();
			int added = 0;
			foreach (var item in items)
				if (item != null && _majdataIds.Add(item.Id)) { _majdataEntries.Add(item); added++; }
			_majdataNextPage = page + 1;
			_majdataHasMore = items.Length != 0 && added != 0;
			_majdataLoaded = true;
			_entries = _majdataEntries;
			_searchDirty = true;
			RefreshPage();
		}

		void ChangePage(int delta)
		{
			int page = _page + delta;
			if (_busy || _sourceLoading || page < 0) return;
			if (_source == 0 && _majdataHasMore && page >= PageCount)
			{
				// Loading does not advance beyond a partly filled page: show its newly filled slots
				// first, then let the next press advance to the following UI page.
				PendingRequest = LoadMajdataPageAsync(_majdataNextPage);
				return;
			}
			if (page >= PageCount) return;
			_page = page;
			_selectedRow = 0;
			RefreshPage();
			if (_source == 0 && _majdataLoaded && _majdataHasMore &&
			    (page + 1) * RowsPerPage > Visible.Count)
				PendingRequest = LoadMajdataPageAsync(_majdataNextPage);
		}

		void SelectRow(int row)
		{
			if (_busy || FirstEntry + row >= Visible.Count)
				return;

			_selectedRow = row;
			RefreshSelection();
			RefreshStatus();
			RefreshControls();
		}

		void RequestSelected()
		{
			if (_busy || IsInstalled(SelectedEntry)) return;
			var entry = SelectedEntry;
			if (entry == null) return;
			if (entry.Plan != OnlineCatalog.DownloadPlan.None)
			{
				// Direct download: the app fetches the chart itself.
				_requestCommunity?.Invoke(entry);
				return;
			}
			if (_source != 0)
			{
				Application.OpenURL(entry.BrowserUrl ??
					(_source == 4 ? CommunityChartCatalog.Talo :
						_source == 1 ? CommunityChartCatalog.Inote : CommunityChartCatalog.Wmc));
			}
			else if (entry.Id != Guid.Empty)
				_request?.Invoke(entry.Id);
		}

		// Only the currently visible page is fetched: one bounded request in flight and
		// a small cache (including misses) shared by search results and page revisits.
		void TickCovers()
		{
			if (_coverRequest != null)
			{
				if (Array.IndexOf(_visibleCoverUrls, _coverRequestUrl) < 0)
					CancelCoverRequest();
				else if (!_coverRequest.isDone)
					return;
				else
				{
					var bytes = _coverRequest.result == UnityWebRequest.Result.Success
						? ((CoverBuffer)_coverRequest.downloadHandler).Bytes : null;
					string url = _coverRequestUrl;
					string error = _coverRequest.error;
					CancelCoverRequest();
					var texture = DecodeCover(bytes);
					if (texture == null)
						Debug.LogWarning("[AstroDX] Catalog cover unavailable from " + new Uri(url).Host + ": " + (error ?? "unsupported image"));
					if (SelectedEntry?.CoverUrl == url)
						MenuUi.SetRowCover(_detailCover, texture);
					_coverTextures[url] = texture;
					_coverAge.Enqueue(url);
					for (int i = 0; i < RowsPerPage; i++)
						if (_visibleCoverUrls[i] == url)
							MenuUi.SetRowCover(_rowCovers[i], texture);

					while (_coverAge.Count > CoverCacheLimit)
					{
						string old = _coverAge.Dequeue();
						if (Array.IndexOf(_visibleCoverUrls, old) >= 0)
						{
							_coverAge.Enqueue(old);
							continue;
						}
						if (_coverTextures[old] != null)
							UnityEngine.Object.Destroy(_coverTextures[old]);
						_coverTextures.Remove(old);
					}
				}
			}

			string next = SelectedEntry?.CoverUrl;
			if (!NeedsCover(next))
			{
				next = null;
				foreach (string candidate in _visibleCoverUrls)
					if (NeedsCover(candidate)) { next = candidate; break; }
			}
			if (next == null) return;
			_coverRequestUrl = next;
			_coverRequest = new UnityWebRequest(next, "GET", new CoverBuffer(), null)
			{ timeout = 7, redirectLimit = 3 };
			_coverRequest.SendWebRequest();
		}

		bool NeedsCover(string url) => !string.IsNullOrEmpty(url) && !_coverTextures.ContainsKey(url);

		void CancelCoverRequest()
		{
			_coverRequest?.Dispose();
			_coverRequest = null;
			_coverRequestUrl = null;
		}

		void DisposeCovers()
		{
			CancelCoverRequest();
			foreach (var texture in _coverTextures.Values)
				if (texture != null)
					UnityEngine.Object.Destroy(texture);
			_coverTextures.Clear();
			_coverAge.Clear();
		}

		sealed class CoverBuffer : DownloadHandlerScript
		{
			readonly MemoryStream _buffer = new();
			internal byte[] Bytes => _buffer.ToArray();
			internal CoverBuffer() : base(new byte[16384]) { }
			protected override bool ReceiveData(byte[] data, int length)
			{
				if (data == null || length < 0 || _buffer.Length + length > CoverByteLimit)
					return false;
				_buffer.Write(data, 0, length);
				return true;
			}
		}

		static Texture2D DecodeCover(byte[] bytes)
		{
			if (bytes == null || bytes.Length < 12)
				return null;
#if UNITY_ANDROID && !UNITY_EDITOR
			// Decode all Android jackets via BitmapFactory to bound texture size and support WebP.
			{
				try
				{
					using var factory = new AndroidJavaClass("android.graphics.BitmapFactory");
					using var options = new AndroidJavaObject("android.graphics.BitmapFactory$Options");
					options.Set("inJustDecodeBounds", true);
					factory.CallStatic<AndroidJavaObject>("decodeByteArray", bytes, 0, bytes.Length, options)?.Dispose();
					int size = Mathf.Max(options.Get<int>("outWidth"), options.Get<int>("outHeight"));
					if (size <= 0 || size > 8192)
						return null;
					int sample = 1;
					while (size / sample > 384) sample *= 2;
					options.Set("inJustDecodeBounds", false);
					options.Set("inSampleSize", sample);
					using var bitmap = factory.CallStatic<AndroidJavaObject>("decodeByteArray", bytes, 0, bytes.Length, options);
					if (bitmap == null) return null;
					using var stream = new AndroidJavaObject("java.io.ByteArrayOutputStream");
					using var formats = new AndroidJavaClass("android.graphics.Bitmap$CompressFormat");
					using var format = formats.GetStatic<AndroidJavaObject>("PNG");
					if (!bitmap.Call<bool>("compress", format, 100, stream)) return null;
					bytes = stream.Call<byte[]>("toByteArray");
					bitmap.Call("recycle");
				}
				catch (AndroidJavaException) { return null; }
			}
#endif
			var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			if (!ImageConversion.LoadImage(texture, bytes, markNonReadable: true))
			{
				UnityEngine.Object.Destroy(texture);
				return null;
			}
			texture.wrapMode = TextureWrapMode.Clamp;
			return texture;
		}

		void RefreshPage()
		{
			for (int i = 0; i < RowsPerPage; i++)
			{
				int entryIndex = FirstEntry + i;
				bool visible = entryIndex < Visible.Count;
				UiBuilder.SetActive(_rows[i].gameObject, visible);
				_visibleCoverUrls[i] = visible ? Visible[entryIndex].CoverUrl : null;
				if (!visible)
					continue;

				OnlineCatalog.Entry entry = Visible[entryIndex];
				Texture2D jacket = null;
				if (!string.IsNullOrEmpty(entry.CoverUrl))
					_coverTextures.TryGetValue(entry.CoverUrl, out jacket);
				MenuUi.SetRowCover(_rowCovers[i], jacket);
				_rowTitles[i].text = entry.Title;
				_rowArtists[i].text = IsInstalled(entry)
					? $"{_labels.Get(UiText.CatalogDownloaded)} · {entry.Artist}" : entry.Artist;
			}

			_pageLabel.text = PageCount > 0 ? $"{_page + 1} / {PageCount}" +
				(_source == 0 && _majdataLoaded && _majdataHasMore ? "+" : "") : "";
			_catalogTitle.text = _source == 0 ? _labels.Get(UiText.MajdataCatalog) :
				_source == 1 ? "INOTE" : _source == 2 ? "AWMC-MaiArchive" : _source == 4 ? "TaloBot" : _source == 5 ? "Mai2 / OneCat" : _labels.Get(UiText.MoreSources);
			RefreshSelection();
			RefreshStatus();
			RefreshControls();
		}

		void RefreshSelection()
		{
			for (int i = 0; i < RowsPerPage; i++)
			{
				bool selected = i == _selectedRow;
				Arcade.SetSelected(_rows[i], selected);
				_rowArtists[i].color = selected ? Arcade.Cyan : Arcade.Muted;
				_rowMarkers[i].enabled = selected;
			}

			OnlineCatalog.Entry entry = SelectedEntry;
			Texture2D selectedCover = null;
			if (!string.IsNullOrEmpty(entry?.CoverUrl))
				_coverTextures.TryGetValue(entry.CoverUrl, out selectedCover);
			MenuUi.SetRowCover(_detailCover, selectedCover);
			_detailCover.enabled = entry != null;
			_trackTitle.text = entry?.Title ?? (_sourceLoading ? _catalogTitle.text : _labels.Get(UiText.NoMatchingCharts));
			_difficultyMissing.gameObject.SetActive(entry != null && entry.Difficulties.Count == 0);
			_trackArtist.text = entry?.Artist ?? "";
			for (int i = 0; i < DifficultySlots; i++)
			{
				bool visible = entry != null && i < entry.Difficulties.Count;
				UiBuilder.SetActive(_difficultyChips[i].gameObject, visible);
				if (!visible)
					continue;

				OnlineCatalog.Difficulty difficulty = entry.Difficulties[i];
				string name = UiLocalization.DifficultyName(_labels.Language, difficulty.Name);
				_difficultyLabels[i].text = $"{name} {difficulty.Level}";
				_difficultyChips[i].color = ChartBrowseQuery.DifficultyId(difficulty.Name) switch
				{
					2 => Arcade.Cyan, 3 => Arcade.Yellow, 4 => Arcade.Pink, 5 => Arcade.Lilac,
					6 => Color.white, _ => Arcade.Tint
				};
			}
		}

		void RefreshControls()
		{
			bool idle = !_busy && !_sourceLoading && !_searchPending;
			foreach (Button row in _rows) row.interactable = idle;
			_previousPage.interactable = idle && _page > 0;
			bool more = _source == 0 && _majdataHasMore;
			_nextPage.interactable = idle && (_page < PageCount - 1 || more);
			UiBuilder.SetButtonLabel(_nextPage, _labels.Get(more && _page >= PageCount - 1
				? UiText.LoadMoreCharts : UiText.Next));
			// Source button shows current source name
			_sourceButton.interactable = !_busy;
			string sourceName = _source switch {
				0 => "Majdata.Net", 1 => "INOTE", 2 => "AWMC", 4 => "TaloBot", 5 => "Mai2 / OneCat",
				_ => _labels.Get(UiText.MoreSources)
			};
			UiBuilder.SetButtonLabel(_sourceButton, _labels.Get(UiText.ChartSource) + ": " + sourceName);
			// Source menu items highlight the active source; the menu rows list
			// Majdata, INOTE, AWMC, TaloBot (source 4) and the web hub (source 3).
			for (int i = 0; i < _sourceMenuItems.Length; i++)
			{
				int sourceIndex = i == 3 ? 4 : i == 4 ? 5 : i == 5 ? 3 : i;
				_sourceMenuItems[i].interactable = !_busy;
				Arcade.SetSelected(_sourceMenuItems[i], sourceIndex == _source);
			}
			_download.interactable = idle && SelectedEntry != null && !IsInstalled(SelectedEntry) &&
				(SelectedEntry.Plan != OnlineCatalog.DownloadPlan.None || (_source == 0 && _request != null) ||
				 (_source != 0 && !string.IsNullOrEmpty(SelectedEntry.BrowserUrl)));

			bool search = SourceSearches(_source);
			foreach (Button filter in new[] { _difficultyFilter, _levelFilter, _sortFilter, _searchButton })
			{
				filter.gameObject.SetActive(search);
				filter.interactable = !_busy;
			}
			// Sort direction button: only meaningful for local sorts (Title, Artist, Level)
			bool localSort = _query.Sort == ChartListSort.Title || _query.Sort == ChartListSort.Artist ||
				_query.Sort == ChartListSort.LevelAscending || _query.Sort == ChartListSort.LevelDescending;
			_sortDirection.gameObject.SetActive(search && localSort);
			_sortDirection.interactable = !_busy && localSort;
			UiBuilder.SetButtonLabel(_sortDirection, _labels.Get(_sortAscending ? UiText.SortAscending : UiText.SortDescending));
			UiBuilder.SetButtonLabel(_difficultyFilter, _labels.Get(_query.DifficultyLabel));
			UiBuilder.SetButtonLabel(_levelFilter, _labels.Get(UiText.LevelFilter) + " " +
				(_query.LevelLabel ?? _labels.Get(UiText.FilterAll)));
			UiBuilder.SetButtonLabel(_sortFilter, _labels.Get(_query.SortLabel));
			// Dropdown rows: the popularity orders are Majdata-only, matching the
			// community catalogs whose lists arrive unranked; the active row is marked.
			for (int i = 0; i < _sortOptions.Length; i++)
			{
				bool offered = i < 4 || _source == 0;
				_sortOptions[i].gameObject.SetActive(offered);
				if (offered)
				{
					_sortOptions[i].interactable = !_busy;
					bool active = i == 3
						? (_query.Sort == ChartListSort.LevelAscending || _query.Sort == ChartListSort.LevelDescending)
						: i == (int)_query.Sort;
					Arcade.SetSelected(_sortOptions[i], active);
				}
			}
			if (!search) CloseSortDropdown();
			if (!search) CloseSearchPopup();
			_searchClear.gameObject.SetActive(_search.text.Length != 0);
		}
	}
}
