using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	public sealed class CatalogUiRegressionTests
	{
		sealed class Harness : IDisposable
		{
			readonly GameObject _root;
			public readonly RectTransform Panel;
			public readonly OnlineCatalogPanel View;
			public Guid Downloaded;
			public Harness(Func<int, string, string, Task<OnlineCatalog.Entry[]>> remote = null,
				Func<int, Task<IReadOnlyList<OnlineCatalog.Entry>>> community = null)
			{
				_root = new GameObject("Catalog test canvas", typeof(RectTransform), typeof(Canvas));
				_root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
				((RectTransform)_root.transform).sizeDelta = new Vector2(1600, 900);
				var go = new GameObject("OnlineCatalogPanel", typeof(RectTransform));
				Panel = (RectTransform)go.transform;
				Panel.SetParent(_root.transform, false);
				Panel.sizeDelta = new Vector2(1600, 900);
				View = new OnlineCatalogPanel(Panel, new UiTextBindings(), id => Downloaded = id,
					_ => { }, () => { }, remote ?? ((_, __, ___) => Task.FromResult(Array.Empty<OnlineCatalog.Entry>())),
					community ?? (_ => Task.FromResult<IReadOnlyList<OnlineCatalog.Entry>>(Array.Empty<OnlineCatalog.Entry>())));
			}
			public Button Button(string path) => Panel.Find(path).GetComponent<Button>();
			public string Text(string path) => Panel.Find(path).GetComponent<Text>().text;
			public void Dispose() => UnityEngine.Object.DestroyImmediate(_root);
		}

		static OnlineCatalog.Entry Entry(int number, string title = null, params OnlineCatalog.Difficulty[] difficulties) =>
			new OnlineCatalog.Entry("00000000-0000-0000-0000-" + number.ToString("D12"),
				title ?? "Song " + number.ToString("D2"), "Artist " + number.ToString("D2"), difficulties);

		static Rect Bounds(Transform item, Transform parent)
		{
			var corners = new Vector3[4];
			((RectTransform)item).GetWorldCorners(corners);
			Vector3 a = parent.InverseTransformPoint(corners[0]);
			Vector3 b = parent.InverseTransformPoint(corners[2]);
			return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
		}

		[Test]
		public void SourcesAlignWithBackAndToolbarNeverCoversTheSongs()
		{
			using var h = new Harness();
			Canvas.ForceUpdateCanvases();
			Rect back = Bounds(h.Panel.Find("Back"), h.Panel);
			Rect title = Bounds(h.Panel.Find("Title"), h.Panel);
			Rect sources = Bounds(h.Panel.Find("ChartSources"), h.Panel);
			Assert.That(sources.center.y, Is.EqualTo(back.center.y).Within(0.01f));
			Assert.That(title.Overlaps(sources), Is.False);
			Assert.That(back.Overlaps(sources), Is.False);
			foreach (Transform tab in h.Panel.Find("ChartSources"))
			{
				Rect r = Bounds(tab, h.Panel);
				Assert.That(r.center.y, Is.EqualTo(back.center.y).Within(0.01f));
				Assert.That(r.xMin, Is.GreaterThanOrEqualTo(sources.xMin));
				Assert.That(r.xMax, Is.LessThanOrEqualTo(sources.xMax));
			}
			var tools = new[] { "DifficultyFilter", "LevelFilter", "SortFilter", "SearchButton" };
			for (int i = 0; i < tools.Length; i++)
			{
				Rect r = Bounds(h.Panel.Find(tools[i]), h.Panel);
				Assert.That(r.Overlaps(sources), Is.False, tools[i] + " overlaps the source header");
				Assert.That(r.Overlaps(Bounds(h.Panel.Find("CatalogTitle"), h.Panel)), Is.False);
				for (int j = i + 1; j < tools.Length; j++)
					Assert.That(r.Overlaps(Bounds(h.Panel.Find(tools[j]), h.Panel)), Is.False);
			}
			Rect pager = Bounds(h.Panel.Find("NextPage"), h.Panel);
			for (int i = 0; i < 7; i++)
			{
				Rect row = Bounds(h.Panel.Find("SongRow" + i), h.Panel);
				Assert.That(row.Overlaps(pager), Is.False, "row " + i + " overlaps the pager");
				Assert.That(row.Overlaps(Bounds(h.Panel.Find("CatalogTitle"), h.Panel)), Is.False);
			}
		}

		[Test]
		public void SearchPopupIsAboveThePanelWithTextInsideItsOwnBox()
		{
			using var h = new Harness();
			h.Button("SearchButton").onClick.Invoke();
			Canvas.ForceUpdateCanvases();
			Transform popup = h.Panel.Find("SearchPopup");
			Assert.That(popup.gameObject.activeSelf, Is.True);
			Assert.That(Bounds(popup, h.Panel).yMin, Is.GreaterThan(450f));
			Assert.That(popup.GetSiblingIndex(), Is.EqualTo(h.Panel.childCount - 1));
			Rect outer = Bounds(popup, h.Panel);
			Rect field = Bounds(popup.Find("SearchBox"), h.Panel);
			Assert.That(field.xMin, Is.GreaterThanOrEqualTo(outer.xMin));
			Assert.That(field.xMax, Is.LessThanOrEqualTo(outer.xMax));
			foreach (string child in new[] { "Text", "Placeholder" })
			{
				Rect r = Bounds(popup.Find("SearchBox/" + child), h.Panel);
				Assert.That(r.xMin, Is.GreaterThanOrEqualTo(field.xMin));
				Assert.That(r.xMax, Is.LessThanOrEqualTo(field.xMax));
			}
			Assert.That(field.Overlaps(Bounds(popup.Find("SearchDone"), h.Panel)), Is.False);
			h.Button("SearchPopup/SearchDone").onClick.Invoke();
			Assert.That(popup.gameObject.activeSelf, Is.False);
		}

		[Test]
		public async Task OnlineCardsShowAllSixDifficultySlots()
		{
			var item = Entry(1, "Six charts", new("Easy", "2"), new("Basic", "4"), new("Advanced", "7"),
				new("Expert", "10"), new("Master", "13+"), new("Re:Master", "14"));
			using var h = new Harness(community: _ => Task.FromResult<IReadOnlyList<OnlineCatalog.Entry>>(new[] { item }));
			await h.View.SelectSourceAsync(1);
			for (int i = 0; i < 6; i++) Assert.That(h.Panel.Find("TrackCard/Difficulty" + i).gameObject.activeSelf, Is.True);
			Assert.That(h.Text("TrackCard/Difficulty5/Label"), Is.EqualTo("Re:Master 14"));
			Assert.That(h.Panel.Find("TrackCard/DifficultyMissing").gameObject.activeSelf, Is.False);
		}

		[Test]
		public void ALevelFilterMatchesAnyPlayableChartNotOnlyTheHardest()
		{
			var easySong = new SongRecord { Title = "Easy choice", Difficulties = new[]
				{ new DifficultyRecord { Index = 2, Name = "Basic", Level = "5" },
				  new DifficultyRecord { Index = 5, Name = "Master", Level = "14+" } } };
			var query = new ChartBrowseQuery { Difficulty = 2, LevelBand = 1 };
			Assert.That(query.Matches(easySong), Is.True);
			Assert.That(query.Level(easySong), Is.EqualTo(5));
			query.Difficulty = 5;
			Assert.That(query.Matches(easySong), Is.False, "difficulty and level must match the same chart");
			var online = Entry(1, "Same", new("Basic", "5"), new("Master", "14+"));
			query.Difficulty = 2;
			Assert.That(query.Matches(online), Is.True);
		}

		[Test]
		public async Task SortingAndFilteringStillDownloadTheRealChartId()
		{
			var entries = new[]
			{
				Entry(11, "Zulu", new OnlineCatalog.Difficulty("Master", "14")),
				Entry(22, "Alpha", new OnlineCatalog.Difficulty("Master", "12")),
				Entry(33, "Alpha", new OnlineCatalog.Difficulty("Master", "13+")),
				Entry(44, "Unknown")
			};
			using var h = new Harness((_, __, ___) => Task.FromResult(entries));
			await h.View.SelectSourceAsync(0);
			h.View.SetFilters(5, 0, ChartListSort.Title);
			Assert.That(h.Text("SongRow0/Label"), Is.EqualTo("Alpha"));
			h.Button("SongRow1").onClick.Invoke();
			h.Button("TrackCard/DownloadAndImport").onClick.Invoke();
			Assert.That(h.Downloaded, Is.EqualTo(entries[2].Id), "a sorted row must not address a source index");
			h.View.SetFilters(0, 0, ChartListSort.LevelAscending);
			Assert.That(h.Text("SongRow3/Label"), Is.EqualTo("Unknown"));
			h.View.SetFilters(0, 0, ChartListSort.LevelDescending);
			Assert.That(h.Text("SongRow3/Label"), Is.EqualTo("Unknown"));
			h.View.SetFilters(5, 4, ChartListSort.Source);
			Assert.That(h.Text("SongRow0/Label"), Is.EqualTo("Alpha"));
			Assert.That(h.Panel.Find("SongRow1").gameObject.activeSelf, Is.False);
		}

		[Test]
		public async Task LazyServerPagingDoesNotSkipItemsBetweenThirtyAndSeven()
		{
			var calls = new List<int>();
			using var h = new Harness((page, _, __) =>
			{
				calls.Add(page);
				return Task.FromResult(page < 2 ? Enumerable.Range(page * 30, 30).Select(i => Entry(i + 1)).ToArray()
					: Array.Empty<OnlineCatalog.Entry>());
			});
			await h.View.SelectSourceAsync(0);
			Assert.That(calls, Is.EqualTo(new[] { 0 }), "opening does not fetch the entire site");
			var seen = new HashSet<string>();
			for (int page = 0; page < 12; page++)
			{
				for (int row = 0; row < 7; row++)
					if (h.Panel.Find("SongRow" + row).gameObject.activeSelf) seen.Add(h.Text("SongRow" + row + "/Label"));
				if (!h.Button("NextPage").interactable) break;
				h.Button("NextPage").onClick.Invoke();
				await h.View.PendingRequest;
			}
			Assert.That(seen, Has.Count.EqualTo(60));
			Assert.That(seen, Does.Contain("Song 30").And.Contain("Song 35"));
			Assert.That(calls, Is.EqualTo(new[] { 0, 1, 2 }));
			Assert.That(h.Button("NextPage").interactable, Is.False, "an empty page is the end, not an error");
		}

		[Test]
		public async Task ASlowMajdataResponseCannotReplaceTheSelectedCommunitySource()
		{
			var late = new TaskCompletionSource<OnlineCatalog.Entry[]>();
			using var h = new Harness((_, __, ___) => late.Task,
				_ => Task.FromResult<IReadOnlyList<OnlineCatalog.Entry>>(new[] { Entry(9, "INOTE wins") }));
			Task first = h.View.SelectSourceAsync(0);
			await h.View.SelectSourceAsync(1);
			late.SetResult(new[] { Entry(1, "Late Majdata") });
			await first;
			Assert.That(h.Text("SongRow0/Label"), Is.EqualTo("INOTE wins"));
		}

		[Test]
		public async Task ServerSearchIsDebouncedAndNotFilteredAgainAgainstTitles()
		{
			var searches = new List<string>();
			using var h = new Harness((_, search, __) =>
			{
				searches.Add(search);
				return Task.FromResult(new[] { Entry(1, search.Length == 0 ? "Initial" : "Remote alias match") });
			});
			await h.View.SelectSourceAsync(0);
			h.View.ApplySearch("id:");
			h.View.ApplySearch("id:00000000-0000-0000-0000-000000000001");
			h.View.TickRemoteQueries(0.1f);
			Assert.That(searches, Has.Count.EqualTo(1));
			h.View.TickRemoteQueries(0.3f);
			await h.View.PendingRequest;
			Assert.That(searches, Has.Count.EqualTo(2));
			Assert.That(h.Text("SongRow0/Label"), Is.EqualTo("Remote alias match"));
			Assert.That(h.Panel.Find("SongRow0").gameObject.activeSelf, Is.True);
		}

		[Test]
		public async Task PopularitySortingUsesAPageableServerToken()
		{
			var sorts = new List<string>();
			using var h = new Harness((_, __, sort) => { sorts.Add(sort); return Task.FromResult(new[] { Entry(1) }); });
			await h.View.SelectSourceAsync(0);
			h.View.SetFilters(0, 0, ChartListSort.HighestRated);
			await h.View.PendingRequest;
			Assert.That(sorts.Last(), Is.EqualTo("topp"));
			h.View.SetFilters(0, 0, ChartListSort.MostDownloaded);
			await h.View.PendingRequest;
			Assert.That(sorts.Last(), Is.EqualTo("playp"));
			Assert.That(sorts, Does.Not.Contain("scorep"), "scorep is fixed top ten and ignores pages");
		}
	}
}
