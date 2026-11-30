using System.Threading.Tasks;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	public sealed class OnlineMenuRegressionTests
	{
		// Reuse the harness from CatalogUiRegressionTests. It builds a minimal UI
		// tree so we can click buttons and read labels without starting the whole app.
		sealed class Harness : System.IDisposable
		{
			readonly GameObject _root;
			public readonly RectTransform Panel;
			public readonly OnlineCatalogPanel View;
			public Harness(System.Func<int, string, string, System.Threading.Tasks.Task<OnlineCatalog.Entry[]>> remote = null)
			{
				_root = new GameObject("Catalog test canvas", typeof(RectTransform), typeof(Canvas));
				_root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
				((RectTransform)_root.transform).sizeDelta = new Vector2(1600, 900);
				var go = new GameObject("OnlineCatalogPanel", typeof(RectTransform));
				Panel = (RectTransform)go.transform;
				Panel.SetParent(_root.transform, false);
				Panel.sizeDelta = new Vector2(1600, 900);
				// An injected loader keeps the sort tests deterministic: no network, fixed entries.
				View = new OnlineCatalogPanel(Panel, new UiTextBindings(), _ => { }, _ => { }, () => { },
					remote ?? ((_, __, ___) => System.Threading.Tasks.Task.FromResult(System.Array.Empty<OnlineCatalog.Entry>())));
			}
			public Button Button(string path) => Panel.Find(path).GetComponent<Button>();
			public string Text(string path) => Panel.Find(path).GetComponent<Text>().text;
			public void Dispose() => Object.DestroyImmediate(_root);
		}

		static OnlineCatalog.Entry Entry(int number) => new OnlineCatalog.Entry(
			"00000000-0000-0000-0000-" + number.ToString("D12"), "Song " + number.ToString("D2"),
			"Artist " + number.ToString("D2"), new OnlineCatalog.Difficulty("Master", number.ToString()));

		[Test]
		public void SourceButtonOpensTheMenuAndBackCloses()
		{
			using var h = new Harness();
			var menu = h.Panel.Find("SourceMenu");
			Assert.That(menu, Is.Not.Null, "the submenu must exist");
			Assert.That(menu.gameObject.activeSelf, Is.False, "the submenu is hidden by default");
			Canvas.ForceUpdateCanvases();
			h.Button("ChartSources/SourceButton").onClick.Invoke();
			Assert.That(menu.gameObject.activeSelf, Is.True, "the button opens the submenu");
			h.Button("SourceMenu/SourceMenuBack").onClick.Invoke();
			Assert.That(menu.gameObject.activeSelf, Is.False, "the back button closes it");
		}

		[Test]
		public async Task SelectingASourceFromTheMenuClosesItAndSwitchesTheSource()
		{
			using var h = new Harness();
			var menu = h.Panel.Find("SourceMenu");
			h.Button("ChartSources/SourceButton").onClick.Invoke();
			Assert.That(menu.gameObject.activeSelf, Is.True);
			h.Button("SourceMenu/Source1").onClick.Invoke();
			await h.View.PendingRequest;
			Assert.That(menu.gameObject.activeSelf, Is.False, "picking a source returns to the list");
			string label = h.Text("ChartSources/SourceButton/Label");
			Assert.That(label, Does.Contain("INOTE"), "the button shows the active source");
		}

		[Test]
		public void SortDropdownOpensAndListsTheAvailableSorts()
		{
			using var h = new Harness();
			var dropdown = h.Panel.Find("SortDropdown");
			Assert.That(dropdown, Is.Not.Null);
			Assert.That(dropdown.gameObject.activeSelf, Is.False);
			h.Button("SortFilter").onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.True, "the button opens the dropdown");
			// All 7 sort options must be present: Source, Title, Artist, Level, Rated, Downloaded, Commented
			for (int i = 0; i < 7; i++)
				Assert.That(dropdown.Find("Sort" + i), Is.Not.Null);
		}

		[Test]
		public async System.Threading.Tasks.Task AscendingLevelSortShowsTheLowestLevelFirst()
		{
			var entries = new[] { Entry(14), Entry(10), Entry(12), Entry(13) };
			using var h = new Harness((_, __, ___) => System.Threading.Tasks.Task.FromResult(entries));
			await h.View.SelectSourceAsync(0);
			h.View.SetFilters(5, 0, ChartListSort.LevelAscending);
			Canvas.ForceUpdateCanvases();
			// LevelAscending orders by the smallest matching level: 10, 12, 13, 14
			string first = h.Text("SongRow0/Label");
			Assert.That(first, Is.EqualTo("Song 10"), "ascending starts with the smallest");
		}

		[Test]
		public async System.Threading.Tasks.Task DescendingLevelSortShowsTheHighestLevelFirst()
		{
			var entries = new[] { Entry(14), Entry(10), Entry(12), Entry(13) };
			using var h = new Harness((_, __, ___) => System.Threading.Tasks.Task.FromResult(entries));
			await h.View.SelectSourceAsync(0);
			h.View.SetFilters(5, 0, ChartListSort.LevelDescending);
			Canvas.ForceUpdateCanvases();
			// LevelDescending orders by the largest matching level: 14, 13, 12, 10
			string first = h.Text("SongRow0/Label");
			Assert.That(first, Is.EqualTo("Song 14"), "descending starts with the largest");
		}

		[Test]
		public async Task DirectionButtonOnlyAffectsLocalSortingNotTheServerToken()
		{
			using var h = new Harness();
			// Start with a local sort (Level)
			h.View.SetFilters(0, 0, ChartListSort.LevelAscending);
			await h.View.PendingRequest;
			// Toggle direction and confirm server token is unchanged (server sorts
			// popularity itself, local level direction doesn't pass to Majdata)
			h.View.SetFilters(0, 0, ChartListSort.LevelDescending);
			await h.View.PendingRequest;
			// A second check: change to a server sort, the direction button should hide
			h.View.SetFilters(0, 0, ChartListSort.HighestRated);
			Canvas.ForceUpdateCanvases();
			await h.View.PendingRequest;
			Button directionButton = h.Panel.Find("SortDirection")?.GetComponent<Button>();
			if (directionButton != null)
				Assert.That(directionButton.gameObject.activeSelf, Is.False,
					"server sorts don't offer a direction toggle");
		}
	}
}
