using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Arcade = AstroDX.Runtime.Presentation.ArcadeMenuStyle;
using AstroDX.Runtime.Content;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	internal sealed class OnlineCatalogPanel
	{
		const int RowsPerPage = 7;
		const int DifficultySlots = 4;

		readonly Action<Guid> _request;
		readonly Action<OnlineCatalog.Entry> _requestCommunity;
		readonly UiTextBindings _labels;
		readonly Button[] _rows = new Button[RowsPerPage];
		readonly Text[] _rowTitles = new Text[RowsPerPage];
		readonly Text[] _rowArtists = new Text[RowsPerPage];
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
		readonly Button[] _sourceTabs = new Button[5];
		readonly Text _catalogTitle;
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

		int _page;
		int _selectedRow;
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
			Action<OnlineCatalog.Entry> requestCommunity, Action back)
		{
			_request = request;
			_requestCommunity = requestCommunity;
			_labels = labels;
			_labels.Bind(Arcade.Display(panel, "Title", string.Empty, 42, TextAnchor.MiddleLeft,
				new Vector2(288f, 84f), new Vector2(-604f, 367f), Arcade.Ink), UiText.OnlineImport);
			var backButton = Arcade.Button(panel, "Back", string.Empty, new Vector2(220f, 72f), new Vector2(610f, 367f), back, 35);
			BindButton(backButton, UiText.Back);

			var sources = Arcade.Panel(panel, "ChartSources", Arcade.Ink, new Vector2(949f, 78f),
				new Vector2(22f, 408f)).rectTransform;
			_sourceTabs[0] = SourceButton(sources, "Majdata.Net", -375f, () => SelectSource(0));
			_sourceTabs[1] = SourceButton(sources, "INOTE", -187.5f, () => SelectSource(1));
			_sourceTabs[2] = SourceButton(sources, "AWMC", 0f, () => SelectSource(2));
			_sourceTabs[4] = SourceButton(sources, "TaloBot", 187.5f, () => SelectSource(4));
			_sourceTabs[3] = SourceButton(sources, "WebSources", 375f, () => SelectSource(3));
			BindButton(_sourceTabs[3], UiText.MoreSources);

			// Search is a button, not a permanent box: the shops list thousands of charts, but the
			// filter is used intermittently and a permanent field ate a whole row of the panel.
			// Pressing it pops an input bar over the list; the headset opens its system keyboard
			// for the focused field (PICO: system keyboard).
			_searchButton = Arcade.Button(panel, "SearchButton", "", new Vector2(300f, 54f), new Vector2(-356f, 296f),
				ToggleSearchPopup, 30);
			BindButton(_searchButton, UiText.Search);
			_searchPopup = Arcade.Panel(panel, "SearchPopup", Arcade.Paper, new Vector2(820f, 96f), new Vector2(-356f, 296f)).rectTransform;
			_searchPopup.GetComponent<Image>().raycastTarget = true;
			_search = CreateSearchField(_searchPopup, 0f);
			((RectTransform)_search.transform).sizeDelta = new Vector2(560f, 50f);
			_labels.Bind(_search.placeholder as Text ?? _search.transform.Find("Placeholder").GetComponent<Text>(), UiText.SearchCharts);
			_search.onValueChanged.AddListener(ApplySearch);
			var sync = _search.gameObject.AddComponent<SearchSync>();
			sync.Owner = this;
			sync.Field = _search;
			_searchClear = Arcade.Button(_searchPopup, "SearchClear", "", new Vector2(72f, 56f), new Vector2(330f, 0f),
				() => { ClearSearch(); ToggleSearchPopup(); }, 30);
			BindButton(_searchClear, UiText.SearchClear);
			_searchPopup.SetAsLastSibling();
			_searchPopup.gameObject.SetActive(false);

			Arcade.Panel(panel, "SongListSurface", Arcade.Tint, new Vector2(798f, 588f), new Vector2(-356f, -48f));
			_catalogTitle = Arcade.Display(panel, "CatalogTitle", string.Empty, 34, TextAnchor.MiddleLeft,
				new Vector2(744f, 42f), new Vector2(-356f, 239f), Arcade.Ink);

			for (int i = 0; i < RowsPerPage; i++)
			{
				int row = i;
				Button button = Arcade.Button(panel, "SongRow" + i, "", new Vector2(744f, 62f),
					new Vector2(-356f, 181f - i * 65f), () => SelectRow(row), 31);
				_rows[i] = button;
				Text title = button.transform.Find("Label").GetComponent<Text>();
				title.alignment = TextAnchor.MiddleLeft;
				title.rectTransform.sizeDelta = new Vector2(672f, 37f);
				title.rectTransform.anchoredPosition = new Vector2(13f, 10f);
				_rowTitles[i] = title;
				_rowArtists[i] = Arcade.Display(button.transform, "Artist", "", 23, TextAnchor.MiddleLeft,
					new Vector2(672f, 25f), new Vector2(13f, -16f), Arcade.Muted, 19);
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
			_trackTitle = Arcade.Display(card, "TrackTitle", "", 56, TextAnchor.MiddleCenter,
				new Vector2(610f, 108f), new Vector2(0f, 213f), Arcade.Ink, 32);
			_trackArtist = Arcade.Display(card, "TrackArtist", "", 32, TextAnchor.MiddleCenter,
				new Vector2(610f, 49f), new Vector2(0f, 135f), Arcade.Muted, 22);
			_labels.Bind(Arcade.Display(card, "DifficultyTitle", string.Empty, 31, TextAnchor.MiddleLeft,
				new Vector2(620f, 45f), new Vector2(0f, 39f), Arcade.Ink), UiText.Difficulties);

			for (int i = 0; i < DifficultySlots; i++)
			{
				Vector2 position = new Vector2(-157f + (i % 2) * 314f, -19f - (i / 2) * 80f);
				Image chip = Arcade.Panel(card, "Difficulty" + i, Arcade.Tint, new Vector2(302f, 66f), position);
				_difficultyChips[i] = chip;
				_difficultyLabels[i] = Arcade.Display(chip.transform, "Label", "", 32, TextAnchor.MiddleCenter,
					new Vector2(278f, 60f), Vector2.zero, Arcade.Ink, 26);
			}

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
			new("Mai2", "mai2.moant.cn", "https://mai2.moant.cn/"),
			new("TaloBot", "adx.talobot.top", "https://adx.talobot.top/"),
			new("INOTE", "adxdls.saop.cc", "https://adxdls.saop.cc/charts"),
			new("Majdata.Net", "majdata.net", "https://majdata.net/"),
			new("Fanmade Portal", "fanmadeportal.com", "https://fanmadeportal.com/top/"),
			new("SimaiHub", "simaihub.dev", "https://simaihub.dev/")
		};

		static Button SourceButton(Transform parent, string name, float x, Action action) =>
			Arcade.Button(parent, name, name, new Vector2(179f, 60f), new Vector2(x, 0f), action, 27);

		static bool HasNativePlan(IReadOnlyList<OnlineCatalog.Entry> entries)
		{
			foreach (var entry in entries)
				if (entry.Plan != OnlineCatalog.DownloadPlan.None)
					return true;
			return false;
		}

		async void SelectSource(int source)
		{
			if (_busy || _sourceLoading) return;
			// Re-selecting a shop that loaded only browser fallbacks retries its catalog instead of
			// leaving the tab stuck on the browser flow for the rest of the session.
			if (_source == source && !_sourceFailed && (source == 0 || source == 3 || HasNativePlan(_entries)))
				return;
			int request = ++_sourceRequest;
			_source = source;
			_page = _selectedRow = 0;
			_sourceLoading = _sourceFailed = false;
			_message = string.Empty;
			if (_search != null && _search.text.Length != 0)
				_search.SetTextWithoutNotify(string.Empty);
			_searchText = string.Empty;
			_searchDirty = true;
			if (source == 0)
			{
				// The curated recommendations show at once; the live directory replaces them
				// as its first page arrives, so the tab is never empty while it loads.
				_entries = _majdataEntries.Count != 0 ? _majdataEntries.ToArray() : OnlineCatalog.Entries;
				RefreshPage();
				LoadMajdataPage(_majdataEntries.Count == 0 ? 0 : _majdataNextPage);
				return;
			}
			else if (source == 3)
				_entries = WebSources;
			else if (_sourceItems.TryGetValue(source, out var cached) && HasNativePlan(cached))
				_entries = cached;
			else
			{
				_entries = Array.Empty<OnlineCatalog.Entry>();
				_sourceLoading = true;
				RefreshPage();
				try
				{
					var entries = await Task.Run(() => source switch
					{
						1 => CommunityChartCatalog.LoadInote(),
						2 => CommunityChartCatalog.LoadWmc(),
						4 => CommunityChartCatalog.LoadTalo(),
						_ => Array.Empty<OnlineCatalog.Entry>(),
					});
					// A slower request must not overwrite the source the player has since picked.
					if (request != _sourceRequest || _status == null) return;
					_sourceItems[source] = entries;
					_sourceLoading = false;
					_entries = entries;
				}
				catch (Exception error)
				{
					if (request != _sourceRequest || _status == null) return;
					_sourceLoading = false;
					_sourceFailed = true;
					Debug.LogWarning("[AstroDX] Community catalog: " + error.Message);
				}
			}
			RefreshPage();
		}

		bool IsInstalled(OnlineCatalog.Entry entry) => entry != null &&
			entry.Plan == OnlineCatalog.DownloadPlan.None && (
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
			if (_source != 0)
			{
				if (_sourceLoading)
					_status.text = _labels.Get(UiText.SourceLoading);
				else if (_sourceFailed)
					_status.text = _labels.Get(UiText.SourceFailed);
				else if (!_busy && string.IsNullOrWhiteSpace(_message))
					_status.text = string.Empty;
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
			_searchDirty = true;
			_page = _selectedRow = 0;
			RefreshPage();
		}

		/// <summary>
		///     Keeps the filter in step with the field: the system keyboard takes input focus while it is
		///     up and the field can lose its text on close, so the filter is driven from the field itself.
		/// </summary>
		sealed class SearchSync : MonoBehaviour
		{
			internal OnlineCatalogPanel Owner;
			internal InputField Field;

			void LateUpdate()
			{
				if (Field == null || Owner == null || !Field.gameObject.activeInHierarchy) return;
				string current = Field.text ?? string.Empty;
				if (current != Owner.SearchText)
					Owner.ApplySearch(current);
			}
		}

		/// <summary>Opens or closes the search bar. Opening focuses the field, which summons the system keyboard.</summary>
		public void ToggleSearchPopup()
		{
			bool show = !_searchPopup.gameObject.activeSelf;
			_searchPopup.gameObject.SetActive(show);
			if (show)
			{
				_searchPopup.SetAsLastSibling();
				_search.ActivateInputField();
			}
			else
			{
				_search.DeactivateInputField();
			}
			RefreshControls();
		}

		void ClearSearch()
		{
			if (_search != null && _search.text.Length != 0)
				_search.text = string.Empty;
			else
				ApplySearch(string.Empty);
		}

		/// <summary>The current source's charts that match every word of the search text.</summary>
		IReadOnlyList<OnlineCatalog.Entry> VisibleEntries()
		{
			if (!SourceSearches(_source) || _searchText.Length == 0)
				return _entries;

			string[] terms = _searchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			var hits = new List<OnlineCatalog.Entry>();
			foreach (var entry in _entries)
			{
				bool all = true;
				foreach (string term in terms)
					if (!Contains(entry.Title, term) && !Contains(entry.Artist, term))
					{
						all = false;
						break;
					}

				if (all)
					hits.Add(entry);
			}
			return hits;
		}

		static bool Contains(string text, string term) =>
			!string.IsNullOrEmpty(text) &&
			text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;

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

			var field = box.gameObject.AddComponent<InputField>();
			field.textComponent = text;
			field.placeholder = placeholder;
			field.targetGraphic = box;
			field.lineType = InputField.LineType.SingleLine;
			field.characterLimit = 48;
			return field;
		}


		/// <summary>
		///     Fetches one page of the Majdata.Net directory (30 charts) and appends it to the tab;
		///     <paramref name="replace"/> starts over for a new query. Stale responses - a page the
		///     player paged past, or results for a query they have since typed - are dropped.
		/// </summary>
		async void LoadMajdataPage(int page, bool replace = false)
		{
			if (!replace && (_majdataLoading || !_majdataHasMore)) return;
			int generation = ++_majdataGeneration;
			_majdataLoading = true;
			if (replace)
			{
				_majdataEntries.Clear();
				_majdataNextPage = 0;
				_majdataHasMore = true;
				_entries = _majdataEntries;
			}
			if (_majdataEntries.Count == 0)
			{
				_sourceLoading = true;
				_sourceFailed = false;
			}
			RefreshPage();
			OnlineCatalog.Entry[] items = null;
			string failure = null;
			try { items = await Task.Run(() => CommunityChartCatalog.LoadMajdata(page, string.Empty)); }
			catch (Exception error) { failure = error.Message; }
			if (generation != _majdataGeneration || _status == null) return;
			_majdataLoading = false;
			_sourceLoading = false;
			if (failure != null)
			{
				_sourceFailed = _majdataEntries.Count == 0;
				Debug.LogWarning("[AstroDX] Majdata directory: " + failure);
				RefreshPage();
				return;
			}
			_majdataNextPage = page + 1;
			_majdataHasMore = items.Length != 0;
			_majdataEntries.AddRange(items);
			_entries = _majdataEntries.ToArray();
			RefreshPage();
		}

		void ChangePage(int delta)
		{
			int page = _page + delta;
			if (_busy || page < 0)
				return;
			// The Majdata directory only arrives a page at a time, and its 30-chart pages never
			// line up with the eight-row window: stepping past the fetched part asks for the next
			// directory page instead of refusing the move.
			if (_source == 0 && page >= PageCount && _majdataHasMore)
			{
				_page = page;
				_selectedRow = 0;
				LoadMajdataPage(_majdataNextPage);
				RefreshPage();
				return;
			}
			if (page >= PageCount)
				return;

			_page = page;
			_selectedRow = 0;
			RefreshPage();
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

		void RefreshPage()
		{
			for (int i = 0; i < RowsPerPage; i++)
			{
				int entryIndex = FirstEntry + i;
				bool visible = entryIndex < Visible.Count;
				UiBuilder.SetActive(_rows[i].gameObject, visible);
				if (!visible)
					continue;

				OnlineCatalog.Entry entry = Visible[entryIndex];
				_rowTitles[i].text = entry.Title;
				_rowArtists[i].text = IsInstalled(entry)
					? $"{_labels.Get(UiText.CatalogDownloaded)} · {entry.Artist}" : entry.Artist;
			}

			_pageLabel.text = PageCount > 0 ? $"{_page + 1} / {PageCount}" : "";
			_catalogTitle.text = _source == 0 ? _labels.Get(UiText.MajdataCatalog) :
				_source == 1 ? "INOTE" : _source == 2 ? "AWMC-MaiArchive" : _source == 4 ? "TaloBot" : _labels.Get(UiText.MoreSources);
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
			_trackTitle.text = entry?.Title ?? _catalogTitle.text;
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
				_difficultyChips[i].color = difficulty.Name switch
				{
					"Basic" => Arcade.Cyan,
					"Advanced" => Arcade.Yellow,
					"Expert" => Arcade.Pink,
					"Master" => Arcade.Lilac,
					_ => Arcade.Tint
				};
			}
		}

		void RefreshControls()
		{
			foreach (Button row in _rows)
				row.interactable = !_busy;
			_previousPage.interactable = !_busy && _page > 0;
			_nextPage.interactable = !_busy && _page < PageCount - 1;
			for (int i = 0; i < _sourceTabs.Length; i++)
			{
				_sourceTabs[i].interactable = !_busy;
				Arcade.SetSelected(_sourceTabs[i], i == _source);
			}
			_download.interactable = !_busy && SelectedEntry != null &&
				(SelectedEntry.Plan != OnlineCatalog.DownloadPlan.None ||
					(_source == 0 && _request != null && !IsInstalled(SelectedEntry)));

			bool search = SourceSearches(_source) && !_sourceLoading && !_sourceFailed && _entries.Count != 0;
			_searchButton.gameObject.SetActive(search);
			_searchButton.interactable = !_busy;
			// The popup hides whenever it loses its reason to exist: a source without a list
			// or a reload.
			if (!search && _searchPopup.gameObject.activeSelf)
				_searchPopup.gameObject.SetActive(false);
			_searchClear.gameObject.SetActive(_searchPopup.gameObject.activeSelf && _search.text.Length != 0);
		}
	}
}
