using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the menu motion pass: ShowPanel keeps its immediate SetActive/Current
	///     semantics while the entering panel fades and scales in over ticks, MenuUi buttons stamp
	///     to a peak scale and spring back to exactly rest (Arcade.Button-built ones stay
	///     unstamped), popups open below full scale and clear to it while closing stays
	///     immediate, and the theme grid dips to half opacity on a page flip and eases back.
	/// </summary>
	public sealed class MenuMotionRegressionTests
	{
		GameObject root;
		Camera camera;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Menu motion regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(root.transform, false);
		}

		[TearDown]
		public void TearDown() => Object.DestroyImmediate(root);

		// ---------------------------------------------------------------- panel intro

		[Test]
		public void EnteringPanelFadesAndScalesInWhileActivationStaysImmediate()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.SetLibrary(new ContentIndex { Songs = new[] { Song("One", "Artist", Chart(1, "Easy", "5")) } },
				"/tmp", "Ready");
			menu.ShowPanel(UiPanel.Library);

			Assert.That(menu.Current, Is.EqualTo(UiPanel.Library), "Current follows the panel immediately");
			var panel = (RectTransform)menu.Root.Find("LibraryPanel");
			Assert.That(panel.gameObject.activeSelf, Is.True, "SetActive stays immediate");
			CanvasGroup group = panel.GetComponent<CanvasGroup>();
			Assert.That(group, Is.Not.Null, "the panel carries a CanvasGroup for the intro");
			Assert.That(group.alpha, Is.EqualTo(0f).Within(0.0001f), "the intro starts fully transparent");
			Assert.That(panel.localScale.x, Is.EqualTo(MenuUi.PanelIntroScaleFrom).Within(0.0001f),
				"the intro starts slightly small");

			menu.TickMenuAnimations(MenuUi.PanelIntroSeconds * 0.5f);
			Assert.That(group.alpha, Is.GreaterThan(0f).And.LessThan(1f), "alpha climbs with ticks");
			Assert.That(panel.localScale.x, Is.GreaterThan(MenuUi.PanelIntroScaleFrom).And.LessThan(1f),
				"scale climbs with ticks");

			menu.TickMenuAnimations(MenuUi.PanelIntroSeconds); // past the intro window
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f));
			Assert.That(panel.localScale.x, Is.EqualTo(1f).Within(0.0001f), "the panel lands exactly on rest");
			Assert.That(panel.localScale.y, Is.EqualTo(1f).Within(0.0001f));

			// Switching again: the old panel hides immediately, the new one restarts its intro.
			menu.ShowPanel(UiPanel.Skins);
			Assert.That(menu.Current, Is.EqualTo(UiPanel.Skins));
			Assert.That(menu.Root.Find("LibraryPanel").gameObject.activeSelf, Is.False,
				"the old panel hides immediately on the switch");
			CanvasGroup skins = menu.Root.Find("SkinPanel").GetComponent<CanvasGroup>();
			Assert.That(skins.alpha, Is.EqualTo(0f).Within(0.0001f), "the new panel restarts from transparent");
		}

		[Test]
		public void PanelIntroSettlesWithinSixtyHertzFrames()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Settings);
			CanvasGroup group = menu.Root.Find("SettingsPanel").GetComponent<CanvasGroup>();

			for (int frame = 0; frame < 10; frame++)
				menu.TickMenuAnimations(1f / 60f);
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f),
				"0.16 s of 60 Hz ticks lands the intro on full alpha");
		}

		// ---------------------------------------------------------------- button stamp

		[Test]
		public void MenuUiButtonStampsToPeakAndSpringsBackToExactRest()
		{
			var menu = BuildLibraryMenu();
			Button button = menu.Root.Find("LibraryPanel/NextPage").GetComponent<Button>();
			Assert.That(button.transform.localScale.x, Is.EqualTo(1f).Within(0.0001f), "buttons start at rest");

			button.onClick.Invoke();
			Assert.That(button.transform.localScale.x, Is.EqualTo(MenuUi.ButtonStampPeakScale).Within(0.0001f),
				"the click stamps the peak immediately");
			Assert.That(button.transform.localScale.y, Is.EqualTo(MenuUi.ButtonStampPeakScale).Within(0.0001f));

			menu.TickMenuAnimations(MenuUi.ButtonStampSeconds * 0.5f);
			float midway = button.transform.localScale.x;
			Assert.That(midway, Is.GreaterThan(1f).And.LessThan(MenuUi.ButtonStampPeakScale),
				"the stamp springs back toward rest");

			menu.TickMenuAnimations(MenuUi.ButtonStampSeconds); // past the stamp window
			Assert.That(button.transform.localScale.x, Is.EqualTo(1f).Within(0.0001f), "the stamp lands on rest");
			Assert.That(button.transform.localScale.y, Is.EqualTo(1f).Within(0.0001f));
			Assert.That(button.transform.localScale.z, Is.EqualTo(1f).Within(0.0001f));
		}

		[Test]
		public void StampedClickStillFiresItsAction()
		{
			var menu = BuildLibraryMenu();
			Button button = menu.Root.Find("LibraryPanel/NextPage").GetComponent<Button>();

			button.onClick.Invoke();
			Assert.That(Label(menu.Root, "LibraryPanel/Page"), Is.EqualTo("2 / 2"),
				"the stamp never swallows the click's action");
		}

		[Test]
		public void ArcadeBuiltButtonsAreNotStamped()
		{
			var menu = BuildLibraryMenu();
			// InsertCoin is built directly through Arcade.Button: no press stamp is registered.
			Button coin = menu.Root.Find("LibraryPanel/TrackCard/InsertCoin").GetComponent<Button>();
			coin.onClick.Invoke();
			Assert.That(coin.transform.localScale.x, Is.EqualTo(1f).Within(0.0001f),
				"Arcade.Button-built controls keep their scale");
		}

		// ---------------------------------------------------------------- popup open

		[Test]
		public void SettingsDropdownOpensSmallAndClearsToFullScale()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Settings);
			RectTransform dropdown = (RectTransform)menu.Root.Find("SettingsPanel/LanguageDropdown");
			Button value = menu.Root.Find("SettingsPanel/LanguageValue").GetComponent<Button>();

			Assert.That(dropdown.gameObject.activeSelf, Is.False);
			value.onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.True, "the popup SetActive stays immediate");
			CanvasGroup group = dropdown.GetComponent<CanvasGroup>();
			Assert.That(group, Is.Not.Null);
			Assert.That(dropdown.localScale.x, Is.EqualTo(MenuUi.PopupOpenScaleFrom).Within(0.0001f),
				"the first open frame is below full scale");
			Assert.That(group.alpha, Is.EqualTo(0f).Within(0.0001f));

			menu.TickMenuAnimations(MenuUi.PopupOpenSeconds * 0.5f);
			Assert.That(dropdown.localScale.x, Is.GreaterThan(MenuUi.PopupOpenScaleFrom).And.LessThan(1f));
			menu.TickMenuAnimations(MenuUi.PopupOpenSeconds);
			Assert.That(dropdown.localScale.x, Is.EqualTo(1f).Within(0.0001f));
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f), "the popup clears to fully opaque");

			value.onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "closing stays an immediate SetActive(false)");
			Assert.That(dropdown.localScale.x, Is.EqualTo(1f).Within(0.0001f),
				"the closed popup is left at rest scale, never stuck small");
		}

		[Test]
		public void ClosingMidAnimationLeavesThePopupAtRest()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Settings);
			RectTransform dropdown = (RectTransform)menu.Root.Find("SettingsPanel/LanguageDropdown");
			Button value = menu.Root.Find("SettingsPanel/LanguageValue").GetComponent<Button>();

			value.onClick.Invoke();
			menu.TickMenuAnimations(MenuUi.PopupOpenSeconds * 0.25f); // mid-open
			value.onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.False);
			Assert.That(dropdown.localScale.x, Is.EqualTo(1f).Within(0.0001f));
			Assert.That(dropdown.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f).Within(0.0001f));

			// Reopening restarts the animation cleanly from the small, transparent start.
			value.onClick.Invoke();
			Assert.That(dropdown.localScale.x, Is.EqualTo(MenuUi.PopupOpenScaleFrom).Within(0.0001f));
			Assert.That(dropdown.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0f).Within(0.0001f));
		}

		// ---------------------------------------------------------------- theme grid fade

		[Test]
		public void ThemeGridDipsOnPageFlipAndEasesBack()
		{
			var menu = new MenuUi(root.transform, camera);
			var options = new System.Collections.Generic.List<BackgroundOption>();
			foreach (var theme in BuiltInThemes.Catalog)
				options.Add(BackgroundOption.BuiltIn(theme.Label, theme.Id));
			menu.SetThemes(options, "");
			menu.ShowPanel(UiPanel.Themes);
			menu.TickMenuAnimations(MenuUi.PanelIntroSeconds + 0.01f); // settle the panel intro first

			CanvasGroup group = menu.Root.Find("ThemePanel").GetComponent<CanvasGroup>();
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f));

			menu.Root.Find("ThemePanel/ThemePageNext").GetComponent<Button>().onClick.Invoke();
			Assert.That(group.alpha, Is.EqualTo(MenuUi.ThemeGridFadeFrom).Within(0.0001f),
				"the flip dips the grid to half opacity immediately");

			menu.TickMenuAnimations(MenuUi.ThemeGridFadeSeconds * 0.5f);
			Assert.That(group.alpha, Is.GreaterThan(MenuUi.ThemeGridFadeFrom).And.LessThan(1f));
			menu.TickMenuAnimations(MenuUi.ThemeGridFadeSeconds);
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f), "the fade lands back on full opacity");

			// A flip that clamps to the same page never re-dips the grid.
			menu.Root.Find("ThemePanel/ThemePageNext").GetComponent<Button>().onClick.Invoke();
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f));
		}

		// ---------------------------------------------------------------- helpers

		MenuUi BuildLibraryMenu()
		{
			var menu = new MenuUi(root.transform, camera);
			var songs = new SongRecord[8];
			for (int i = 0; i < songs.Length; i++)
				songs[i] = Song("Song " + i.ToString("00"), "Artist " + i, Chart(1, "Easy", "5"));
			menu.SetLibrary(new ContentIndex { Songs = songs }, "/tmp", "Ready");
			menu.ShowPanel(UiPanel.Library);
			return menu;
		}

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

		static string Label(Transform root, string path) => root.Find(path).GetComponent<Text>().text;
	}
}
