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
		IReadOnlyList<OnlineCatalog.Entry> _entries = OnlineCatalog.Entries;
		int _source;
		int _sourceRequest;
		bool _sourceLoading;
		bool _sourceFailed;
		HashSet<Guid> _installed = new();
		int _stage = -1;
		long _received;
		long _total;

		int _page;
		int _selectedRow;
		bool _busy;
		string _message;

		int PageCount => (_entries.Count + RowsPerPage - 1) / RowsPerPage;
		int FirstEntry => _page * RowsPerPage;
		OnlineCatalog.Entry SelectedEntry => FirstEntry + _selectedRow < _entries.Count
			? _entries[FirstEntry + _selectedRow] : null;

		public OnlineCatalogPanel(RectTransform panel, UiTextBindings labels, Action<Guid> request, Action back)
		{
			_request = request;
			_labels = labels;
			_labels.Bind(Arcade.Display(panel, "Title", string.Empty, 42, TextAnchor.MiddleLeft,
				new Vector2(288f, 84f), new Vector2(-604f, 367f), Arcade.Ink), UiText.OnlineImport);
			var backButton = Arcade.Button(panel, "Back", string.Empty, new Vector2(220f, 72f), new Vector2(610f, 367f), back, 35);
			BindButton(backButton, UiText.Back);

			var sources = Arcade.Panel(panel, "ChartSources", Arcade.Ink, new Vector2(949f, 78f),
				new Vector2(22f, 367f)).rectTransform;
			_sourceTabs[0] = SourceButton(sources, "Majdata.Net", -375f, () => SelectSource(0));
			_sourceTabs[1] = SourceButton(sources, "INOTE", -187.5f, () => SelectSource(1));
			_sourceTabs[2] = SourceButton(sources, "AWMC", 0f, () => SelectSource(2));
			_sourceTabs[4] = SourceButton(sources, "TaloBot", 187.5f, () => SelectSource(4));
			_sourceTabs[3] = SourceButton(sources, "WebSources", 375f, () => SelectSource(3));
			BindButton(_sourceTabs[3], UiText.MoreSources);

			Arcade.Panel(panel, "SongListSurface", Arcade.Tint, new Vector2(798f, 640f), new Vector2(-356f, -22f));
			_catalogTitle = Arcade.Display(panel, "CatalogTitle", string.Empty, 34, TextAnchor.MiddleLeft,
				new Vector2(744f, 42f), new Vector2(-356f, 266f), Arcade.Ink);

			for (int i = 0; i < RowsPerPage; i++)
			{
				int row = i;
				Button button = Arcade.Button(panel, "SongRow" + i, "", new Vector2(744f, 62f),
					new Vector2(-356f, 208f - i * 65f), () => SelectRow(row), 31);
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
				new Vector2(-633f, -274f), () => ChangePage(-1), 31);
			_nextPage = Arcade.Button(panel, "NextPage", string.Empty, new Vector2(190f, 62f),
				new Vector2(-79f, -274f), () => ChangePage(1), 31);
			BindButton(_previousPage, UiText.Previous);
			BindButton(_nextPage, UiText.Next);
			_pageLabel = Arcade.Display(panel, "Page", "", 31, TextAnchor.MiddleCenter,
				new Vector2(152f, 62f), new Vector2(-356f, -274f), Arcade.Muted);

			RectTransform card = Arcade.Panel(panel, "TrackCard", Arcade.Paper, new Vector2(702f, 640f),
				new Vector2(404f, -22f)).rectTransform;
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
				new Vector2(0f, -391f)).gameObject;
			_status = Arcade.Display(panel, "Status", "", 27, TextAnchor.MiddleCenter,
				new Vector2(1440f, 59f), new Vector2(0f, -391f), Arcade.White, 19);

			_progressTrack = Arcade.Panel(panel, "ProgressTrack", Arcade.Muted, new Vector2(1440f, 8f),
				new Vector2(0f, -416f));
			_progressFill = Arcade.Panel(_progressTrack.transform, "ProgressFill", Arcade.Cyan, new Vector2(1440f, 8f), Vector2.zero);
			_progressFill.type = Image.Type.Filled;
			_progressFill.fillMethod = Image.FillMethod.Horizontal;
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

		async void SelectSource(int source)
		{
			if (_busy || (_source == source && !_sourceFailed)) return;
			int request = ++_sourceRequest;
			_source = source;
			_page = _selectedRow = 0;
			_sourceLoading = _sourceFailed = false;
			if (source == 0)
				_entries = OnlineCatalog.Entries;
			else if (source == 3)
				_entries = WebSources;
			else if (_sourceItems.TryGetValue(source, out var cached))
				_entries = cached;
			else
			{
				_entries = Array.Empty<OnlineCatalog.Entry>();
				_sourceLoading = true;
				RefreshPage();
				try
				{
					var entries = await Task.Run(() => source == 4 ? CommunityChartCatalog.LoadTalo() : CommunityChartCatalog.Load(source == 1));
					_sourceItems[source] = entries;
					if (request != _sourceRequest || _status == null) return;
					_entries = entries;
				}
				catch (Exception error)
				{
					if (request != _sourceRequest || _status == null) return;
					_sourceFailed = true;
					Debug.LogWarning("[AstroDX] Community catalog: " + error.Message);
				}
				_sourceLoading = false;
			}
			RefreshPage();
		}

		bool IsInstalled(OnlineCatalog.Entry entry) => entry != null &&
			entry.BrowserUrl == null && _installed.Contains(entry.Id);

		public void SetInstalled(HashSet<Guid> ids)
		{
			_installed = ids;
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
			if (_source != 0)
				_status.text = _sourceLoading ? _labels.Get(UiText.SourceLoading) :
					_sourceFailed ? _labels.Get(UiText.SourceFailed) : string.Empty;
			bool determinate = _source == 0 && _busy && (_stage == 0 || _stage == 1) && _total > 0;
			if (_source == 0 && _busy && _stage >= 0)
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
			UiBuilder.SetButtonLabel(_download, _labels.Get(_source != 0 ? UiText.OpenChartPage : IsInstalled(SelectedEntry) ?
				UiText.CatalogDownloaded : _busy ? UiText.ImportInProgress : UiText.DownloadImport));
		}

		void ChangePage(int delta)
		{
			int page = _page + delta;
			if (_busy || page < 0 || page >= PageCount)
				return;

			_page = page;
			_selectedRow = 0;
			RefreshPage();
		}

		void SelectRow(int row)
		{
			if (_busy || FirstEntry + row >= _entries.Count)
				return;

			_selectedRow = row;
			RefreshSelection();
			RefreshStatus();
			RefreshControls();
		}

		void RequestSelected()
		{
			if (_busy || IsInstalled(SelectedEntry)) return;
			if (_source != 0)
			{
				Application.OpenURL(SelectedEntry?.BrowserUrl ??
					(_source == 4 ? CommunityChartCatalog.Talo : _source == 1 ? CommunityChartCatalog.Inote : CommunityChartCatalog.Wmc));
			}
			else if (SelectedEntry != null)
				_request?.Invoke(SelectedEntry.Id);
		}

		void RefreshPage()
		{
			for (int i = 0; i < RowsPerPage; i++)
			{
				int entryIndex = FirstEntry + i;
				bool visible = entryIndex < _entries.Count;
				UiBuilder.SetActive(_rows[i].gameObject, visible);
				if (!visible)
					continue;

				OnlineCatalog.Entry entry = _entries[entryIndex];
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
			_download.interactable = !_busy && (_source != 0 || (_request != null && SelectedEntry != null && !IsInstalled(SelectedEntry)));
		}
	}
}
