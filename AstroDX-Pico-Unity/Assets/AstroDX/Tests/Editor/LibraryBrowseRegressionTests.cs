using System;
using System.Collections.Generic;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the local library list inside <see cref="MenuUi" />: band layout without
	///     overlaps, filtered paging that selects and starts real songs, difficulty paging that
	///     reaches every chart, stable sorting, and selection retained across empty results and
	///     rescans.
	/// </summary>
	public sealed class LibraryBrowseRegressionTests
	{
		const int LibraryRows = 6;
		const int InlineDiffSlots = 5;

		GameObject root;
		Camera camera;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Library browse regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(root.transform, false);
			camera.transform.position = new Vector3(0f, 1.4f, 0f);
		}

		[TearDown]
		public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

		[Test]
		public void LibraryBandsStayClearOfToolbarPagerAndImport()
		{
			var songs = new SongRecord[20];
			for (int i = 0; i < songs.Length; i++)
				songs[i] = Song("Song " + i.ToString("00"), "Artist " + i, Chart(1, "Easy", "5"));
			var menu = BuildMenu(songs);
			Transform panel = menu.Root.Find("LibraryPanel");

			var names = new List<string>();
			var rects = new List<Rect>();
			void Add(string name, string path)
			{
				names.Add(name);
				rects.Add(LocalRect((RectTransform)panel.Find(path), panel));
			}
			Add("LibraryToolbar", "LibraryToolbar");
			Add("LibraryTitle", "LibraryTitle");
			for (int i = 0; i < LibraryRows; i++)
				Add("SongRow" + i, "SongRow" + i);
			Add("PrevPage", "PrevPage");
			Add("NextPage", "NextPage");
			Add("Page", "Page");
			Add("Import", "Import");
			Add("Refresh", "Refresh");
			Add("StatusRail", "StatusRail");
			AssertNoneOverlap(rects, names);

			// The regression this locks: the last song row used to reach 3px into the pager band.
			Assert.That(rects[names.IndexOf("SongRow5")].yMin,
				Is.GreaterThanOrEqualTo(rects[names.IndexOf("NextPage")].yMax),
				"the last song row must sit fully above the pager");

			// The filter buttons live inside the toolbar band, so they are checked against each
			// other and against every other band, but not against their own container.
			var filterNames = new[] { "DifficultyFilter", "LevelFilter", "SortFilter" };
			var filterRects = new List<Rect>();
			foreach (string filter in filterNames)
				filterRects.Add(LocalRect((RectTransform)panel.Find("LibraryToolbar/" + filter), panel));
			AssertNoneOverlap(filterRects, new List<string>(filterNames));
			int toolbar = names.IndexOf("LibraryToolbar");
			for (int i = 0; i < filterRects.Count; i++)
				for (int j = 0; j < rects.Count; j++)
				{
					if (j == toolbar)
						continue;
					Assert.That(Overlaps(filterRects[i], rects[j]), Is.False,
						$"{filterNames[i]} must not overlap {names[j]}");
				}
		}

		[Test]
		public void FiltersMapRowsAndStartToRealSongsAndMatchingCharts()
		{
			// Eight songs: page 1 holds rows 0-5 and page 2 rows 6-7. Song 3 only has a Master
			// chart and song 6 only an Expert chart, so the filters visibly rearrange both pages.
			var songs = new SongRecord[8];
			for (int i = 0; i < songs.Length; i++)
				songs[i] = i == 3
					? Song("Song " + i, "Artist " + i, Chart(5, "Master", "13"))
					: Song("Song " + i, "Artist " + i, Chart(1, "Easy", "5"), Chart(2, "Basic", "7"), Chart(4, "Expert", "12"));
			songs[6] = Song("Song 6", "Artist 6", Chart(4, "Expert", "12"));

			var menu = BuildMenu(songs);
			Transform panel = menu.Root.Find("LibraryPanel");
			Transform card = panel.Find("TrackCard");
			(int song, int chart) started = (-1, -1);
			menu.StartChartRequested = (s, d) => started = (s, d);

			// Page 2, first row: source order puts raw song 6 there.
			Click(panel, "NextPage");
			Click(panel, "SongRow0");
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo("Song 6"));

			// Expert filter: seven songs match, the selection follows to page 1 and stays Song 6.
			Click(panel, "LibraryToolbar/DifficultyFilter"); // All -> Easy
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Easy -> Basic
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Basic -> Advanced
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Advanced -> Expert
			Assert.That(Label(panel, "Page"), Is.EqualTo("1 / 2"));
			Assert.That(Label(panel, "SongRow5/Label"), Is.EqualTo("Song 6"));
			Assert.That(Label(panel, "LibraryToolbar/DifficultyFilter/Label"), Is.EqualTo("EXPERT"));
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo("Song 6"), "the real selection must survive the filter");
			Assert.That(Label(card, "SelectedChart"), Does.StartWith("Selected: Expert 12"));
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((6, 0)), "start must use the raw song index and the filtered chart index");

			// Rows map through the filtered order: row 4 is raw song 5 with its Expert chart.
			Click(panel, "SongRow4");
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((5, 2)), "row 4 under the Expert filter is raw song 5, Expert chart");

			// Master filter hides the selection: the card clears but the selection survives.
			Click(panel, "SongRow5");
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Expert -> Master
			Assert.That(Label(panel, "SongRow0/Label"), Is.EqualTo("Song 3"));
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo(UiLocalization.Get(0, UiText.SelectSong)));
			Assert.That(card.Find("StartButton").gameObject.activeSelf, Is.False);

			// Back to All: the retained selection returns on its own page.
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Master -> Re:Master
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Re:Master -> Original
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Original -> All
			Assert.That(Label(panel, "Page"), Is.EqualTo("2 / 2"));
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo("Song 6"));
		}

		[Test]
		public void SkinRefreshCannotLeaveInitialLibraryRowsTransparent()
		{
			var menu = BuildMenu(Song("First track", "Artist", Chart(2, "Basic", "5")));
			menu.SetSkins(new ContentIndex(), "", "", "");
			var row = menu.Root.Find("LibraryPanel/SongRow0");
			Assert.That(row.gameObject.activeInHierarchy, Is.True);
			Assert.That(row.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
		}

		[Test]
		public void SelectingAnotherSongOnSamePageDoesNotRestartRowFade()
		{
			var menu = BuildMenu(
				Song("First", "Artist", Chart(2, "Basic", "5")),
				Song("Second", "Artist", Chart(2, "Basic", "6")));
			var panel = menu.Root.Find("LibraryPanel");
			menu.TickMenuAnimations(1f);
			Click(panel, "SongRow1");
			Assert.That(panel.Find("SongRow0").GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
			Assert.That(panel.Find("SongRow1/SelectedMarker").GetComponent<Image>().enabled, Is.True);
			Assert.That(Label(panel, "TrackCard/TrackTitle"), Is.EqualTo("Second"));
		}

		[Test]
		public void CatalogRescanWhileFilterIsEmptyRetainsSongWithoutReadingNegativeChartIndex()
		{
			var song = Song("Track", "Artist", Chart(2, "Basic", "5"));
			var menu = BuildMenu(song);
			var panel = menu.Root.Find("LibraryPanel");
			Click(panel, "LibraryToolbar/LevelFilter");
			Click(panel, "LevelDropdown/Level7");
			Assert.That(panel.Find("SongRow0").gameObject.activeSelf, Is.False);
			menu.SetLibrary(new ContentIndex { Songs = new[] { song } }, "/tmp", "Rescanned");
			Click(panel, "LibraryToolbar/LevelFilter");
			Click(panel, "LevelDropdown/Level0");
			Assert.That(Label(panel, "TrackCard/TrackTitle"), Is.EqualTo("Track"));
		}

		[Test]
		public void EmptyFilterResultClearsCardDisablesStartAndKeepsSelection()
		{
			var menu = BuildMenu(
				Song("Only Easy", "A", Chart(1, "Easy", "5")),
				Song("Second Easy", "B", Chart(1, "Easy", "6")));
			Transform panel = menu.Root.Find("LibraryPanel");
			Transform card = panel.Find("TrackCard");
			(int song, int chart) started = (-1, -1);
			menu.StartChartRequested = (s, d) => started = (s, d);

			// Level band 14+: nothing matches.
			Click(panel, "LibraryToolbar/LevelFilter");
			Click(panel, "LevelDropdown/Level7");
			Assert.That(Label(panel, "LibraryToolbar/LevelFilter/Label"), Is.EqualTo("Level 14+"));
			Assert.That(Label(panel, "Page"), Is.EqualTo("1 / 1"));
			Assert.That(panel.Find("NextPage").GetComponent<Button>().interactable, Is.False);
			Assert.That(panel.Find("PrevPage").GetComponent<Button>().interactable, Is.False);
			for (int i = 0; i < LibraryRows; i++)
				Assert.That(panel.Find("SongRow" + i).gameObject.activeSelf, Is.False, "row " + i + " must hide");
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo(UiLocalization.Get(0, UiText.NoMatchingCharts)));
			Assert.That(card.Find("StartButton").gameObject.activeSelf, Is.False);

			// Even a forced start request must not launch anything while the list is empty.
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((-1, -1)), "start must be unavailable with no visible results");

			// The selection survives the empty page: resetting the level filter restores the card.
			Click(panel, "LibraryToolbar/LevelFilter");
			Click(panel, "LevelDropdown/Level0");
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo("Only Easy"));
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((0, 0)));
		}

		[Test]
		public void RescanKeepsFilteredSelectionAndClampsThePage()
		{
			var songs = new SongRecord[14];
			for (int i = 0; i < songs.Length; i++)
				songs[i] = Song("Song " + i.ToString("00"), "Artist", Chart(4, "Expert", "12"));
			var menu = BuildMenu(songs);
			Transform panel = menu.Root.Find("LibraryPanel");
			Transform card = panel.Find("TrackCard");

			// Last page holds raw songs 12-13; select the second row (raw song 13).
			Click(panel, "NextPage");
			Click(panel, "NextPage");
			Click(panel, "NextPage");
			Click(panel, "SongRow1");
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo("Song 13"));

			// Rescan with the same ids while the Expert filter is active: selection and page stay.
			Click(panel, "LibraryToolbar/DifficultyFilter"); // All -> Easy
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Easy -> Basic
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Basic -> Advanced
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Advanced -> Expert
			menu.SetLibrary(new ContentIndex { Songs = songs }, "/tmp", "Ready");
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo("Song 13"));
			Assert.That(Label(panel, "Page"), Is.EqualTo("3 / 3"));

			// Rescan shrunk to one page: the page clamps and the first visible row takes over.
			menu.SetLibrary(new ContentIndex { Songs = new[] { songs[0], songs[1] } }, "/tmp", "Ready");
			Assert.That(Label(panel, "Page"), Is.EqualTo("1 / 1"));
			Assert.That(Label(card, "TrackTitle"), Is.EqualTo("Song 00"));
		}

		[Test]
		public void SortKeepsSourceOrderByDefaultAndIsStableForTies()
		{
			var menu = BuildMenu(
				Song("Delta", "Zed", Chart(4, "Expert", "12")),
				Song("Alpha", "Yan", Chart(5, "Master", "13")),
				Song("Same", "Xu", Chart(2, "Basic", "7")),
				Song("Same", "Wu", Chart(3, "Advanced", "10")),
				Song("Bravo", "Vik", Chart(1, "Easy", "5")),
				Song("Unknown", "Uma", Chart(9, "Custom", "")),
				Song("Charlie", "Tao", Chart(5, "Master", "13")));
			Transform panel = menu.Root.Find("LibraryPanel");

			// Default: source order, untouched.
			Assert.That(RowTitles(panel), Is.EqualTo(new[] { "Delta", "Alpha", "Same", "Same", "Bravo", "Unknown" }));

			// Title sort: alphabetical, and the two "Same" rows keep their source order.
			Click(panel, "LibraryToolbar/SortFilter"); // Source -> Title
			Assert.That(Label(panel, "LibraryToolbar/SortFilter/Label"), Is.EqualTo("Title A–Z"));
			Assert.That(RowTitles(panel), Is.EqualTo(new[] { "Alpha", "Bravo", "Charlie", "Delta", "Same", "Same" }));

			// Level ascending: known levels first, ties keep source order.
			Click(panel, "LibraryToolbar/SortFilter"); // Title -> Artist
			Click(panel, "LibraryToolbar/SortFilter"); // Artist -> Level ascending
			Assert.That(RowTitles(panel), Is.EqualTo(new[] { "Bravo", "Same", "Same", "Delta", "Alpha", "Charlie" }));

			// Level descending, and unknown levels still last (page 2 row 1).
			Click(panel, "LibraryToolbar/SortFilter"); // Level ascending -> Level descending
			Assert.That(RowTitles(panel), Is.EqualTo(new[] { "Alpha", "Charlie", "Delta", "Same", "Same", "Bravo" }));
			Click(panel, "NextPage");
			Assert.That(RowTitles(panel), Is.EqualTo(new[] { "Unknown", null, null, null, null, null }));

			// Back to source order.
			Click(panel, "LibraryToolbar/SortFilter"); // Level descending -> Source
			Click(panel, "PrevPage");
			Assert.That(RowTitles(panel), Is.EqualTo(new[] { "Delta", "Alpha", "Same", "Same", "Bravo", "Unknown" }));
		}

		[Test]
		public void DifficultyPagerReachesEveryChartWithoutSkipping()
		{
			var diffs = new DifficultyRecord[12];
			for (int i = 0; i < diffs.Length; i++)
				diffs[i] = Chart(i + 1, "Chart " + (i + 1), (5 + i).ToString());
			var menu = BuildMenu(Song("Twelve", "Artist", diffs));
			Transform panel = menu.Root.Find("LibraryPanel");
			Transform card = panel.Find("TrackCard");
			(int song, int chart) started = (-1, -1);
			menu.StartChartRequested = (s, d) => started = (s, d);

			Assert.That(Label(card, "DifficultyPage"), Is.EqualTo("1 / 3"));
			Assert.That(ActiveDiffLabels(card), Is.EqualTo(new[] { "Chart 1", "Chart 2", "Chart 3", "Chart 4", "Chart 5" }));

			Click(panel, "TrackCard/NextDifficultyPage");
			Assert.That(Label(card, "DifficultyPage"), Is.EqualTo("2 / 3"));
			Assert.That(ActiveDiffLabels(card), Is.EqualTo(new[] { "Chart 6", "Chart 7", "Chart 8", "Chart 9", "Chart 10" }));
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/InlineDiff1");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((0, 6)), "the second slot on page 2 is raw chart 6");

			Click(panel, "TrackCard/NextDifficultyPage");
			Assert.That(Label(card, "DifficultyPage"), Is.EqualTo("3 / 3"));
			Assert.That(ActiveDiffLabels(card), Is.EqualTo(new[] { "Chart 11", "Chart 12" }));
			Assert.That(card.Find("InlineDiff2").gameObject.activeSelf, Is.False, "the short last page hides empty slots");
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/InlineDiff1");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((0, 11)), "the last page still reaches the final chart");
		}

		[Test]
		public void ChartFilterSnapsTheSelectedDifficultyToAMatchingChart()
		{
			var menu = BuildMenu(Song("Mixed", "Artist",
				Chart(2, "Basic", "7"), Chart(4, "Expert", "12"), Chart(5, "Master", "13")));
			Transform panel = menu.Root.Find("LibraryPanel");
			Transform card = panel.Find("TrackCard");
			(int song, int chart) started = (-1, -1);
			menu.StartChartRequested = (s, d) => started = (s, d);

			// The default selection is the last inline slot (Master). Filtering to Basic must move
			// the highlighted chart to the Basic one, so Start launches what the list is showing.
			Click(panel, "LibraryToolbar/DifficultyFilter"); // All -> Easy (nothing matches)
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Easy -> Basic
			Assert.That(Label(card, "SelectedChart"), Does.StartWith("Selected: Basic 7"));
			Assert.That(ActiveDiffLabels(card), Is.EqualTo(new[] { "Basic" }),
				"the difficulty card must only list charts the filter matches");
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((0, 0)), "start must launch the Basic chart, not the hidden Master");
		}

		[Test]
		public void DifficultyFilterBrowsesTheSubsetAndDeselectRemapsToSource()
		{
			// Seven charts; the only Original chart is source index 6, i.e. the second slot of the
			// second page of the full list, so the subset -> source mapping is observable both ways.
			var diffs = new[]
			{
				Chart(1, "Easy", "5"), Chart(2, "Basic", "7"), Chart(3, "Advanced", "9"),
				Chart(4, "Expert", "10"), Chart(5, "Master", "13"), Chart(6, "Re:Master", "14"),
				Chart(7, "Original", "14+")
			};
			var menu = BuildMenu(Song("Subset", "Artist", diffs));
			Transform panel = menu.Root.Find("LibraryPanel");
			Transform card = panel.Find("TrackCard");
			(int song, int chart) started = (-1, -1);
			menu.StartChartRequested = (s, d) => started = (s, d);

			// All: the full list pages two pages of five slots.
			Assert.That(ActiveDiffLabels(card), Is.EqualTo(new[] { "Easy", "Basic", "Advanced", "Expert", "Master" }));
			Assert.That(Label(card, "DifficultyPage"), Is.EqualTo("1 / 2"));

			// Original filter leaves one matching chart: the card lists only that subset entry and
			// the pager disappears, while Start still reports source index 6, not subset slot 0.
			for (int i = 0; i < 7; i++)
				Click(panel, "LibraryToolbar/DifficultyFilter");
			Assert.That(ActiveDiffLabels(card), Is.EqualTo(new[] { "Original" }));
			Assert.That(card.Find("InlineDiff1").gameObject.activeSelf, Is.False,
				"the card must only show charts the filter matches");
			Assert.That(card.Find("DifficultyPage").gameObject.activeSelf, Is.False,
				"a one-chart subset needs no pager");
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((0, 6)), "start must report the source chart index, not the subset slot");

			// Deselecting the filter re-resolves the same source chart inside the full list: it sits
			// at page 2, slot 2, so the subset position (0) must not leak into the pager.
			Click(panel, "LibraryToolbar/DifficultyFilter"); // Original -> All
			Assert.That(Label(card, "DifficultyPage"), Is.EqualTo("2 / 2"));
			Assert.That(ActiveDiffLabels(card), Is.EqualTo(new[] { "Re:Master", "Original" }));
			Assert.That(Label(card, "SelectedChart"), Does.StartWith("Selected: Original 14+"));
			Click(panel, "TrackCard/InsertCoin");
			Click(panel, "TrackCard/StartButton");
			Assert.That(started, Is.EqualTo((0, 6)), "deselect must keep the source chart selected");
		}

		// ---------------------------------------------------------------- helpers

		static SongRecord Song(string title, string artist, params DifficultyRecord[] diffs) => new()
		{
			Id = title,
			Title = title,
			Artist = artist,
			Difficulties = diffs
		};

		static DifficultyRecord Chart(int index, string name, string level) => new()
		{
			Index = index,
			Name = name,
			Level = level
		};

		MenuUi BuildMenu(params SongRecord[] songs)
		{
			var menu = new MenuUi(root.transform, camera);
			menu.SetLibrary(new ContentIndex { Songs = songs }, "/tmp", "Ready");
			menu.ShowPanel(UiPanel.Library);
			return menu;
		}

		static void Click(Transform panel, string path) =>
			panel.Find(path).GetComponent<Button>().onClick.Invoke();

		static string Label(Transform panel, string path) =>
			panel.Find(path).GetComponent<Text>().text;

		static string[] RowTitles(Transform panel)
		{
			var titles = new string[LibraryRows];
			for (int i = 0; i < LibraryRows; i++)
			{
				Transform row = panel.Find("SongRow" + i);
				titles[i] = row.gameObject.activeSelf ? row.Find("Label").GetComponent<Text>().text : null;
			}
			return titles;
		}

		static string[] ActiveDiffLabels(Transform card)
		{
			var labels = new List<string>();
			for (int i = 0; i < InlineDiffSlots; i++)
			{
				Transform button = card.Find("InlineDiff" + i);
				if (button.gameObject.activeSelf)
					labels.Add(button.Find("Label").GetComponent<Text>().text);
			}
			return labels.ToArray();
		}

		static Rect LocalRect(RectTransform rect, Transform space)
		{
			var corners = new Vector3[4];
			rect.GetWorldCorners(corners);
			Vector3 a = space.InverseTransformPoint(corners[0]);
			Vector3 b = space.InverseTransformPoint(corners[2]);
			return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
		}

		/// <summary>Strict area overlap: edges that merely touch do not count.</summary>
		static bool Overlaps(Rect a, Rect b) =>
			a.xMin < b.xMax && b.xMin < a.xMax && a.yMin < b.yMax && b.yMin < a.yMax;

		static void AssertNoneOverlap(List<Rect> rects, List<string> names)
		{
			for (int i = 0; i < rects.Count; i++)
				for (int j = i + 1; j < rects.Count; j++)
					Assert.That(Overlaps(rects[i], rects[j]), Is.False,
						$"{names[i]} must not overlap {names[j]}");
		}
	}
}
