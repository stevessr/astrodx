using System.Linq;
using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the settings pager and the developer entry: a page flip must carry a
	///     row's whole control group (label and steppers were left behind as orphans, some of
	///     them outside the panel), and the hidden developer page entry must sit inside the panel
	///     with the wide-window mode reachable from the settings card itself.
	/// </summary>
	public sealed class SettingsPagerRegressionTests
	{
		GameObject root;
		Camera camera;
		MenuUi menu;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Settings pager regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			root.transform.position = Vector3.zero;
			menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Settings);
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(root);
			Object.DestroyImmediate(camera.gameObject);
		}

		Transform Panel(string path) => menu.Root.Find("SettingsPanel/" + path);

		static float Y(Transform t) => ((RectTransform)t).anchoredPosition.y;

		[Test]
		public void PageFlipCarriesLabelAndSteppersWithTheirSurface()
		{
			const float topY = 229f;
			Panel("Category4").GetComponent<Button>().onClick.Invoke();
			Assert.That(Y(Panel("LanguageSurface")), Is.EqualTo(topY).Within(0.01f));
			Assert.That(Y(Panel("LanguageLabel")), Is.EqualTo(topY).Within(0.01f),
				"label starts glued to its surface");

			// The render-scale row lives on page two; its label must ride the same move.
			Panel("Category2").GetComponent<Button>().onClick.Invoke();

			Assert.That(Panel("LanguageSurface").gameObject.activeSelf, Is.False);
			Assert.That(Panel("LanguageLabel").gameObject.activeSelf, Is.False,
				"a hidden row hides its label too, not just its surface");
			Assert.That(Panel("LanguageMinus").gameObject.activeSelf, Is.False);
			Assert.That(Panel("LanguageValue").gameObject.activeSelf, Is.False);
			Assert.That(Panel("LanguagePlus").gameObject.activeSelf, Is.False);

			Assert.That(Panel("Render scaleSurface").gameObject.activeSelf, Is.True);
			Assert.That(Y(Panel("Render scaleSurface")), Is.EqualTo(topY - 58f).Within(0.01f));
			Assert.That(Y(Panel("Render scaleLabel")), Is.EqualTo(topY - 58f).Within(0.01f),
				"the row's label re-flows with the surface, no orphan left below the panel");
			Assert.That(Y(Panel("Render scaleMinus")), Is.EqualTo(Y(Panel("Render scaleSurface"))).Within(0.01f));
			Assert.That(Panel("Render scaleValue").gameObject.activeSelf, Is.True);
			Assert.That(Panel("Render scalePlus").gameObject.activeSelf, Is.True);

			// Back to page one: the first row returns intact at the top.
			Panel("Category4").GetComponent<Button>().onClick.Invoke();
			Assert.That(Panel("LanguageSurface").gameObject.activeSelf, Is.True);
			Assert.That(Y(Panel("LanguageLabel")), Is.EqualTo(topY).Within(0.01f));
			Assert.That(Panel("Render scaleSurface").gameObject.activeSelf, Is.False);
		}

		static Rect BoundsInParent(RectTransform rect)
		{
			var bounds = rect.rect;
			bounds.position += rect.anchoredPosition;
			return bounds;
		}

		static void AssertInside(Rect inner, Rect outer, string name)
		{
			Assert.That(inner.xMin, Is.GreaterThanOrEqualTo(outer.xMin), name + " left");
			Assert.That(inner.xMax, Is.LessThanOrEqualTo(outer.xMax), name + " right");
			Assert.That(inner.yMin, Is.GreaterThanOrEqualTo(outer.yMin), name + " bottom");
			Assert.That(inner.yMax, Is.LessThanOrEqualTo(outer.yMax), name + " top");
		}

		[Test]
		public void EveryPageKeepsRowsAndOpenedDropdownsInsideTheirCard()
		{
			var settings = (RectTransform)menu.Root.Find("SettingsPanel");
			string[] suffixes = { "Surface", "Label", "Minus", "Value", "Plus" };
			for (int page = 0; page < 5; page++)
			{
				Panel("Category" + page).GetComponent<Button>().onClick.Invoke();
				foreach (var surface in settings.Cast<RectTransform>().ToArray())
				{
					const string suffix = "Surface";
					if (!surface.gameObject.activeSelf || !surface.name.EndsWith(suffix, System.StringComparison.Ordinal))
						continue;
					string rowId = surface.name.Substring(0, surface.name.Length - suffix.Length);
					var card = (RectTransform)Panel(surface.anchoredPosition.x < 0 ? "PlaySettingsCard" : "CabinetSettingsCard");
					Rect cardBounds = BoundsInParent(card);
					AssertInside(BoundsInParent(surface), cardBounds, surface.name);
					var parts = rowId == "Cover opacity" ? new[] { "Surface", "Label", "Slider", "Value" } : suffixes;
					for (int i = 1; i < parts.Length; i++)
					{
						string part = rowId + parts[i];
						Rect bounds = BoundsInParent((RectTransform)Panel(part));
						AssertInside(bounds, cardBounds, part);
						for (int j = 1; j < i; j++)
							Assert.That(bounds.Overlaps(BoundsInParent((RectTransform)Panel(rowId + parts[j]))), Is.False,
								part + " overlaps " + rowId + parts[j]);
					}

					var dropdown = (RectTransform)Panel(rowId + "Dropdown");
					if (dropdown == null) continue;
					var value = Panel(rowId + "Value").GetComponent<Button>();
					value.onClick.Invoke();
					Assert.That(dropdown.gameObject.activeSelf, Is.True);
					menu.TickMenuAnimations(1f);
					AssertInside(BoundsInParent(dropdown), cardBounds, dropdown.name);
					value.onClick.Invoke();
					// Opening the dropdown moves it to the end of the child list. It is not a row.
				}
			}
		}

		[TestCase(0.20f, 1)]
		[TestCase(0.32f, 0)]
		[TestCase(1.20f, 2)]
		public void CabinetSettingsAndCoinPopupStayInsideTheRoundScreen(float radius, int language)
		{
			var board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			board.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(20, 43, 0));
			board.localScale = Vector3.one * radius;
			menu.SetSettingsValues(new AstroDXSettings { Language = language, BoardRadius = radius }, "");
			menu.SetCabinetMenuMode(true);
			menu.PlaceCabinetMenu(board, radius, null);
			menu.TickMenuAnimations(1f);

			var disc = (RectTransform)menu.ArcadeDiscCanvas.transform;
			float limit = disc.rect.width * 0.5f;
			var corners = new Vector3[4];
			void AssertInDisc(RectTransform rect)
			{
				rect.GetWorldCorners(corners);
				foreach (var point in corners)
					Assert.That(((Vector2)disc.InverseTransformPoint(point)).magnitude,
						Is.LessThan(limit), rect.name);
			}

			AssertInDisc((RectTransform)Panel("ArcadeBackdrop"));
			for (int i = 0; i < 5; i++)
			{
				Panel("Category" + i).GetComponent<Button>().onClick.Invoke();
				foreach (var button in menu.Root.Find("SettingsPanel").GetComponentsInChildren<Button>())
					AssertInDisc((RectTransform)button.transform);
			}
			Panel("Coins").GetComponent<Button>().onClick.Invoke();
			menu.TickMenuAnimations(1f);
			Assert.That(Panel("CoinMenu").gameObject.activeInHierarchy, Is.True);
			AssertInDisc((RectTransform)Panel("CoinMenu"));

			Panel("Category0").GetComponent<Button>().onClick.Invoke();
			Panel("Play inputValue").GetComponent<Button>().onClick.Invoke();
			menu.TickMenuAnimations(1f);
			var inputDropdown = (RectTransform)Panel("Play inputDropdown");
			Assert.That(inputDropdown.gameObject.activeInHierarchy, Is.True);
			AssertInDisc(inputDropdown);
			Panel("Play inputValue").GetComponent<Button>().onClick.Invoke();

			Panel("EditPause").GetComponent<Button>().onClick.Invoke();
			menu.TickMenuAnimations(1f);
			var editor = (RectTransform)Panel("LayoutEditor");
			Assert.That(editor.gameObject.activeInHierarchy, Is.True);
			AssertInDisc(editor);
			foreach (var button in editor.GetComponentsInChildren<Button>())
				AssertInDisc((RectTransform)button.transform);
			editor.Find("Done").GetComponent<Button>().onClick.Invoke();

			Panel("DeveloperPage").GetComponent<Button>().onClick.Invoke();
			menu.TickMenuAnimations(1f);
			var developer = menu.Root.Find("DeveloperPanel");
			Assert.That(developer.gameObject.activeInHierarchy, Is.True);
			foreach (var button in developer.GetComponentsInChildren<Button>())
				AssertInDisc((RectTransform)button.transform);
		}

		[Test]
		public void CabinetUtilityChromeReplacesCarouselAndRestoresSpatialPalette()
		{
			var disc = menu.ArcadeDiscCanvas.transform;
			var backdrop = Panel("ArcadeBackdrop").GetComponent<RawImage>();
			var header = Panel("HeaderStripe").GetComponent<Image>();
			var original = header.color;
			menu.SetCabinetMenuMode(true);
			Assert.That(disc.Find("UtilityChrome").gameObject.activeInHierarchy, Is.True);
			Assert.That(disc.Find("BrowseChrome").gameObject.activeSelf, Is.False);
			Assert.That(backdrop.enabled, Is.False);
			Assert.That(header.color, Is.Not.EqualTo(original));
			Panel("Category3").GetComponent<Button>().onClick.Invoke();
			Assert.That(menu.ArcadeUpperCanvas.transform.Find("Details").GetComponent<Text>().text,
				Is.EqualTo(Panel("CategoryTitle").GetComponent<Text>().text));

			menu.ShowPanel(UiPanel.Library);
			Assert.That(disc.Find("UtilityChrome").gameObject.activeSelf, Is.False);
			Assert.That(disc.Find("BrowseChrome").gameObject.activeInHierarchy, Is.True);
			menu.SetCabinetMenuMode(false);
			Assert.That(backdrop.enabled, Is.True);
			Assert.That(header.color, Is.EqualTo(original));
		}

		[Test]
		public void CabinetTransitionDoesNotReplaceErrorOrSpatialLayout()
		{
			var loading = menu.Root.Find("LoadingPanel");
			menu.SetLoading("Preparing the chart", cabinetTransition: true);
			menu.ShowPanel(UiPanel.Loading);
			Assert.That(loading.Find("CabinetLoadingArt").gameObject.activeSelf, Is.False);
			menu.SetCabinetMenuMode(true);
			Assert.That(loading.Find("CabinetLoadingArt").gameObject.activeInHierarchy, Is.True);
			Assert.That(loading.Find("MessageCard").gameObject.activeSelf, Is.False);
			menu.SetLoading("File not found");
			Assert.That(loading.Find("CabinetLoadingArt").gameObject.activeSelf, Is.False);
			Assert.That(loading.Find("MessageCard").gameObject.activeInHierarchy, Is.True);
			Assert.That(loading.Find("Label").GetComponent<Text>().text, Is.EqualTo("File not found"));
		}

		[Test]
		public void CabinetLiveScoreUsesUpperDisplayOnlyWhilePlaying()
		{
			menu.SetCabinetMenuMode(true);
			menu.ShowPanel(UiPanel.None);
			var live = menu.ArcadeUpperCanvas.transform.Find("LiveScore");
			var score = new ScoreSnapshot { Achievement = 42.125, AchievementFrom101 = 100.75, DxScore = 5, MaxDxScore = 6 };
			var cover = new Texture2D(4, 2);
			var jacket = live.Find("Cover").GetComponent<RawImage>();
			try
			{
				menu.ShowCabinetLiveScore("Track", "Expert", "11+", in score, cover);
				Assert.That(jacket.texture, Is.SameAs(cover));
				Assert.That(jacket.uvRect.width, Is.EqualTo(0.5f));
				Assert.That(live.Find("Level").GetComponent<Text>().text, Is.EqualTo("11+"));
			}
			finally
			{
				Object.DestroyImmediate(cover);
			}
			Color expert = live.Find("DifficultyBand").GetComponent<Image>().color;
			menu.ShowCabinetLiveScore("Track", "Master", "13", in score);
			Assert.That(jacket.texture, Is.SameAs(ProceduralArt.AtlasTexture));
			Assert.That(live.Find("DifficultyBand").GetComponent<Image>().color, Is.Not.EqualTo(expert));
			Assert.That(live.gameObject.activeInHierarchy, Is.True);
			Assert.That(menu.ArcadeDiscCanvas.gameObject.activeSelf, Is.False);
			Assert.That(live.Find("Percentage").GetComponent<Text>().text, Is.EqualTo("100.7500"));
			Assert.That(live.Find("PercentSign").GetComponent<Text>().text, Is.EqualTo("%"));
			menu.SetCabinetUpperAdditive(true);
			menu.UpdateCabinetLiveScore(in score);
			Assert.That(live.Find("Percentage").GetComponent<Text>().text, Is.EqualTo("42.1250"));
			Assert.That(live.Find("DxScore").GetComponent<Text>().text, Does.Contain("5 / 6"));
			menu.ShowPanel(UiPanel.Pause);
			Assert.That(live.gameObject.activeSelf, Is.False);
			menu.ShowPanel(UiPanel.None);
			Assert.That(menu.ArcadeUpperCanvas.gameObject.activeSelf, Is.False,
				"the pause countdown must not re-enable the live display before playback resumes");
		}

		[Test]
		public void CabinetResultSeparatesClearBannerFromComboMedal()
		{
			var results = menu.Root.Find("ResultsPanel");
			var banner = results.Find("ClearStatus").GetComponent<Text>();
			var medal = results.Find("CabinetResultArt/ComboMedal").GetComponent<Text>();
			var score = new ScoreSnapshot { ClearStatus = ClearStatus.AllPerfect, Achievement = 100.75 };
			menu.SetResults("Track", in score, score.Achievement);
			string standard = banner.text;
			menu.SetCabinetMenuMode(true);
			Assert.That(banner.text, Is.EqualTo("CLEAR!"));
			Assert.That(medal.text, Is.EqualTo(standard).And.Not.Empty);
			score.ClearStatus = ClearStatus.Failed;
			menu.SetResults("Track", in score, 1.0);
			Assert.That(banner.text, Is.EqualTo("FAILED"));
			Assert.That(medal.text, Is.Empty);
			menu.SetCabinetMenuMode(false);
			Assert.That(results.Find("RankDisc").GetComponent<Image>().enabled, Is.True);
		}

		[Test]
		public void CabinetResultTrackStripClearsMetadataBetweenRuns()
		{
			var score = new ScoreSnapshot();
			menu.SetCabinetMenuMode(true);
			menu.ShowPanel(UiPanel.Results);
			var results = menu.Root.Find("ResultsPanel");
			var art = results.Find("CabinetResultArt");
			var level = art.Find("TrackLevel").GetComponent<Text>();
			var cover = art.Find("Cover").GetComponent<RawImage>();
			menu.SetResults("One [Expert 11+]", in score, 0, false, false, 0,
				"One", "Expert", "11+", Texture2D.whiteTexture);
			Assert.That(level.text, Is.EqualTo("11+"));
			Assert.That(cover.texture, Is.SameAs(Texture2D.whiteTexture));
			Assert.That(art.Find("TrackName").GetComponent<Text>().text, Is.EqualTo("One"));
			menu.SetResults("Two", in score, 0);
			Assert.That(level.gameObject.activeSelf, Is.False);
			Assert.That(cover.texture, Is.Not.SameAs(Texture2D.whiteTexture));
			menu.SetCabinetMenuMode(false);
			Assert.That(results.Find("SongTitle").gameObject.activeInHierarchy, Is.True);
		}

		[Test]
		public void FooterActionsStayInsideBackdropAndNeverOverlap()
		{
			string[] names = { "Coins", "Status", "Back", "Background", "Recenter", "DeveloperPage" };
			Rect backdrop = BoundsInParent((RectTransform)Panel("ArcadeBackdrop"));
			for (int i = 0; i < names.Length; i++)
			{
				Rect bounds = BoundsInParent((RectTransform)Panel(names[i]));
				AssertInside(bounds, backdrop, names[i]);
				for (int j = 0; j < i; j++)
					Assert.That(bounds.Overlaps(BoundsInParent((RectTransform)Panel(names[j]))), Is.False,
						names[i] + " overlaps " + names[j]);
			}
		}

		[Test]
		public void CoinPopupOpensUpwardAndCategoriesCloseIt()
		{
			var trigger = (RectTransform)Panel("Coins");
			var popup = (RectTransform)Panel("CoinMenu");
			Assert.That(popup.gameObject.activeSelf, Is.False);
			trigger.GetComponent<Button>().onClick.Invoke();
			Assert.That(BoundsInParent(popup).yMin, Is.GreaterThan(BoundsInParent(trigger).yMax));
			Assert.That(popup.Find("CoinCost").gameObject.activeInHierarchy, Is.True);
			Panel("Category3").GetComponent<Button>().onClick.Invoke();
			Assert.That(popup.gameObject.activeSelf, Is.False);
		}

		[Test]
		public void CabinetDiagramTracksDistanceHeightAndRadius()
		{
			Panel("Category3").GetComponent<Button>().onClick.Invoke();
			var marker = (RectTransform)Panel("CabinetPositionDiagram/Cabinet");
			var before = marker.anchoredPosition;
			var size = marker.sizeDelta;
			menu.SetSettingsValues(new AstroDXSettings { BoardDistance = 1.6f, BoardVerticalOffset = 0.2f, BoardRadius = 0.8f }, "");
			Assert.That(marker.anchoredPosition.x, Is.GreaterThan(before.x));
			Assert.That(marker.anchoredPosition.y, Is.GreaterThan(before.y));
			Assert.That(marker.sizeDelta.x, Is.GreaterThan(size.x));
			Panel("Category1").GetComponent<Button>().onClick.Invoke();
			Assert.That(marker.gameObject.activeInHierarchy, Is.False);
			Assert.That(Panel("Music volumeSurface").gameObject.activeInHierarchy, Is.True);
			Assert.That(Panel("Board distanceSurface").gameObject.activeInHierarchy, Is.False);
		}

		[Test]
		public void RapidValueChangesRestoreFullContrast()
		{
			var settings = new AstroDXSettings { NoteSpeed = 4f };
			var value = Panel("Note speedValue").GetComponent<Text>();
			float restingAlpha = value.color.a;
			menu.SetSettingsValues(settings, "");
			menu.TickMenuAnimations(MenuUi.ValuePulseSeconds / 4f);
			Assert.That(value.color.a, Is.LessThan(restingAlpha));
			settings.NoteSpeed = 5f;
			menu.SetSettingsValues(settings, "");
			menu.TickMenuAnimations(MenuUi.ValuePulseSeconds);
			Assert.That(value.color.a, Is.EqualTo(restingAlpha).Within(0.001f));
		}

		[Test]
		public void DeveloperEntryStaysInsideThePanelAndWideWindowIsOnTheCard()
		{
			Transform dev = Panel("DeveloperPage");
			Assert.That(dev, Is.Not.Null, "the developer page entry exists");
			float y = ((RectTransform)dev).anchoredPosition.y;
			Assert.That(y, Is.GreaterThan(-430f),
				"the developer entry is inside the panel, not below its bottom edge");

			// The lenient judgement mode is reachable from the play settings card directly.
			Assert.That(Panel("Wide windowSurface"), Is.Not.Null);
			Assert.That(Panel("Wide windowMinus"), Is.Not.Null);
			Assert.That(Panel("Wide windowPlus"), Is.Not.Null);

			var settings = new AstroDXSettings { WideWindow = 2 };
			menu.SetSettingsValues(settings, "ok");
			string value = Panel("Wide windowValue").GetComponent<Text>().text;
			Assert.That(value, Does.Contain("×"), "the value shows the active window multiplier");
		}
		[Test]
		public void DeveloperPageOffersAnOfflineJudgementTestAndShowsTheActiveScale()
		{
			int launches = 0;
			int tutorials = 0;
			menu.TutorialRequested = () => tutorials++;
			menu.JudgementTestRequested = () => launches++;
			Panel("DeveloperPage").GetComponent<Button>().onClick.Invoke();
			Assert.That(menu.Current, Is.EqualTo(UiPanel.DeveloperSettings));
			menu.Root.Find("DeveloperPanel/JudgementTest").GetComponent<Button>().onClick.Invoke();
			Assert.That(launches, Is.EqualTo(1));
			menu.Root.Find("DeveloperPanel/PlayTutorial").GetComponent<Button>().onClick.Invoke();
			Assert.That(tutorials, Is.EqualTo(1));
			Assert.That(AstroDXSettings.WideWindowScaleFor(0), Is.EqualTo(1));
			Assert.That(AstroDXSettings.WideWindowScaleFor(3), Is.EqualTo(1.45));
		}

	}
}
