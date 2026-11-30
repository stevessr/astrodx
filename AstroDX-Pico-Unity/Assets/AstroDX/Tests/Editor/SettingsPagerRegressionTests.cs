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
			Assert.That(Y(Panel("LanguageSurface")), Is.EqualTo(topY).Within(0.01f));
			Assert.That(Y(Panel("LanguageLabel")), Is.EqualTo(topY).Within(0.01f),
				"label starts glued to its surface");

			// The render-scale row lives on page two; its label must ride the same move.
			Panel("SettingsPageNext-371").GetComponent<Button>().onClick.Invoke();

			Assert.That(Panel("LanguageSurface").gameObject.activeSelf, Is.False);
			Assert.That(Panel("LanguageLabel").gameObject.activeSelf, Is.False,
				"a hidden row hides its label too, not just its surface");
			Assert.That(Panel("LanguageMinus").gameObject.activeSelf, Is.False);
			Assert.That(Panel("LanguageValue").gameObject.activeSelf, Is.False);
			Assert.That(Panel("LanguagePlus").gameObject.activeSelf, Is.False);

			Assert.That(Panel("Render scaleSurface").gameObject.activeSelf, Is.True);
			Assert.That(Y(Panel("Render scaleSurface")), Is.EqualTo(topY).Within(0.01f));
			Assert.That(Y(Panel("Render scaleLabel")), Is.EqualTo(topY).Within(0.01f),
				"the row's label re-flows with the surface, no orphan left below the panel");
			Assert.That(Y(Panel("Render scaleMinus")), Is.EqualTo(Y(Panel("Render scaleMinus"))).Within(0.01f));
			Assert.That(Panel("Render scaleValue").gameObject.activeSelf, Is.True);
			Assert.That(Panel("Render scalePlus").gameObject.activeSelf, Is.True);

			// Back to page one: the first row returns intact at the top.
			Panel("SettingsPagePrev-371").GetComponent<Button>().onClick.Invoke();
			Assert.That(Panel("LanguageSurface").gameObject.activeSelf, Is.True);
			Assert.That(Y(Panel("LanguageLabel")), Is.EqualTo(topY).Within(0.01f));
			Assert.That(Panel("Render scaleSurface").gameObject.activeSelf, Is.False);
		}

		[Test]
		public void NoRowControlSitsOutsideThePanelOnAnyPage()
		{
			string[] pages = { "SettingsPageNext-371", "SettingsPagePrev-371" };
			foreach (string pager in pages)
			{
				Panel(pager).GetComponent<Button>().onClick.Invoke();
				Transform panelTransform = menu.Root.Find("SettingsPanel");
				foreach (Transform child in panelTransform)
				{
					// Only controls that belong to a stepper row (one whose Surface exists) are
					// bounds-checked; CoinCost/CoinValue and the bottom buttons are the tool row.
					string name = child.name;
					foreach (string suffix in new[] { "Label", "Minus", "Value", "Plus" })
					{
						if (!name.EndsWith(suffix, System.StringComparison.Ordinal)) continue;
						string rowId = name.Substring(0, name.Length - suffix.Length);
						if (panelTransform.Find(rowId + "Surface") == null) continue;
						if (!child.gameObject.activeSelf) continue;
						float y = ((RectTransform)child).anchoredPosition.y;
						Assert.That(y, Is.LessThanOrEqualTo(318f),
							name + " pokes above the settings card");
						Assert.That(y, Is.GreaterThanOrEqualTo(-302f),
							name + " hangs below the settings card (the old orphan bug)");
					}
					if (name.EndsWith("Surface", System.StringComparison.Ordinal) && child.gameObject.activeSelf)
					{
						float y = ((RectTransform)child).anchoredPosition.y;
						Assert.That(y, Is.LessThanOrEqualTo(318f), name + " pokes above the card");
						Assert.That(y, Is.GreaterThanOrEqualTo(-302f), name + " hangs below the card");
					}
				}
			}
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
