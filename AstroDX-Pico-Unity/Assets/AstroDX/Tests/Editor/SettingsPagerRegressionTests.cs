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
	}
}
