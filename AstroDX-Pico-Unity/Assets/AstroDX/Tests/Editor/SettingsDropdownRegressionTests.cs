using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for settings dropdown controls: enum rows (Language, Graphics, MSAA,
	///     Foveation, Controller, NoteMotion, DisplayMode, MenuStyle, CabinetTheme) must behave
	///     as proper dropdowns (click value → popup opens → click option → value changes → popup
	///     closes), and all parts must stay within the settings card across pages.
	/// </summary>
	public sealed class SettingsDropdownRegressionTests
	{
		GameObject root;
		Camera camera;
		MenuUi menu;
		AstroDXSettings settings;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Settings dropdown regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			root.transform.position = Vector3.zero;
			menu = new MenuUi(root.transform, camera);
			settings = new AstroDXSettings();
			menu.ShowPanel(UiPanel.Settings);
			menu.SetSettingsValues(settings, "Test");
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(root);
			Object.DestroyImmediate(camera.gameObject);
		}

		Transform Panel(string path) => menu.Root.Find("SettingsPanel/" + path);

		[Test]
		public void LanguageDropdownRowHasFiveParts()
		{
			Assert.That(Panel("LanguageSurface"), Is.Not.Null, "dropdown row has Surface");
			Assert.That(Panel("LanguageLabel"), Is.Not.Null);
			Assert.That(Panel("LanguageMinus"), Is.Not.Null);
			Assert.That(Panel("LanguageValue"), Is.Not.Null);
			Assert.That(Panel("LanguagePlus"), Is.Not.Null);
		}

		[Test]
		public void MenuStyleDropdownRowExists()
		{
			Assert.That(Panel("Menu styleSurface"), Is.Not.Null);
			Assert.That(Panel("Menu styleLabel"), Is.Not.Null);
			Assert.That(Panel("Menu styleMinus"), Is.Not.Null);
			Assert.That(Panel("Menu styleValue"), Is.Not.Null);
			Assert.That(Panel("Menu stylePlus"), Is.Not.Null);
		}

		[Test]
		public void CoverOpacitySliderRowExists()
		{
			Assert.That(Panel("Cover opacitySurface"), Is.Not.Null);
			Assert.That(Panel("Cover opacityLabel"), Is.Not.Null);
			Assert.That(Panel("Cover opacitySlider").GetComponent<PausePlacementSlider>(), Is.Not.Null);
			Assert.That(Panel("Cover opacityValue"), Is.Not.Null);
		}

		[Test]
		public void LanguageDropdownOpensAndCloses()
		{
			Transform dropdown = Panel("LanguageDropdown");
			Assert.That(dropdown, Is.Not.Null, "dropdown panel exists");
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "dropdown starts closed");

			// Click value button opens the dropdown
			Panel("LanguageValue").GetComponent<Button>().onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.True, "dropdown opens on value click");

			// Click value again closes it
			Panel("LanguageValue").GetComponent<Button>().onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "dropdown toggles closed");
		}

		[Test]
		public void LanguageChangesUpdateOpenAndPreviouslyHiddenDropdownOptions()
		{
			Panel("ControllerValue").GetComponent<Button>().onClick.Invoke();
			var controllerOption = Panel("ControllerDropdown/ControllerOption0/Label").GetComponent<Text>();
			var menuStyleOption = Panel("Menu styleDropdown/Menu styleOption0/Label").GetComponent<Text>();
			Assert.That(controllerOption.text, Is.EqualTo("Auto"));
			Assert.That(menuStyleOption.text, Is.EqualTo("Spatial"));

			settings.Language = 1;
			menu.SetSettingsValues(settings, "Test");
			Assert.That(controllerOption.text, Is.EqualTo("自动"));
			Assert.That(menuStyleOption.text, Is.EqualTo("多平面"));
		}

		[Test]
		public void LanguageDropdownHasThreeOptions()
		{
			Transform dropdown = Panel("LanguageDropdown");
			Assert.That(dropdown.Find("LanguageOption0"), Is.Not.Null, "option 0 exists");
			Assert.That(dropdown.Find("LanguageOption1"), Is.Not.Null, "option 1 exists");
			Assert.That(dropdown.Find("LanguageOption2"), Is.Not.Null, "option 2 exists");
		}

		[Test]
		public void SelectingDropdownOptionClosesPopupAndFiresCycle()
		{
			int invokeCount = 0;
			int lastDelta = 0;
			menu.LanguageCycle = delta => { invokeCount++; lastDelta = delta; };

			// Open dropdown
			Panel("LanguageValue").GetComponent<Button>().onClick.Invoke();
			Transform dropdown = Panel("LanguageDropdown");
			Assert.That(dropdown.gameObject.activeSelf, Is.True);

			// Select option 1 (from current 0 → delta +1)
			dropdown.Find("LanguageOption1").GetComponent<Button>().onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "dropdown closes after selection");
			Assert.That(invokeCount, Is.EqualTo(1), "LanguageCycle was invoked");
			Assert.That(lastDelta, Is.EqualTo(1), "delta cycles from 0 to 1");
		}

		[Test]
		public void MenuStyleValueDisplaysCorrectly()
		{
			settings.MenuStyle = 0;
			menu.SetSettingsValues(settings, "Test");
			Text valueText = Panel("Menu styleValue/Label").GetComponent<Text>();
			Assert.That(valueText.text, Does.Contain("Spatial").Or.Contain("面板").Or.Contain("パネル"),
				"MenuStyle 0 displays as Spatial");

			settings.MenuStyle = 1;
			menu.SetSettingsValues(settings, "Test");
			Assert.That(valueText.text, Does.Contain("maimai").Or.Contain("屏幕").Or.Contain("スクリーン"),
				"MenuStyle 1 displays as maimai");
		}

		[Test]
		public void CoverOpacityValueDisplaysAsPercentage()
		{
			settings.CoverArtOpacity = 0.9f;
			menu.SetSettingsValues(settings, "Test");
			Text valueText = Panel("Cover opacityValue").GetComponent<Text>();
			Assert.That(valueText.text, Is.EqualTo("90%"), "CoverOpacity displays as percentage");

			settings.CoverArtOpacity = 0.5f;
			menu.SetSettingsValues(settings, "Test");
			Assert.That(valueText.text, Is.EqualTo("50%"));

			settings.CoverArtOpacity = 1.0f;
			menu.SetSettingsValues(settings, "Test");
			Assert.That(valueText.text, Is.EqualTo("100%"));
		}

		[Test]
		public void CoverOpacitySliderSynchronizesAndCommitsOnRelease()
		{
			Panel("Category4").GetComponent<Button>().onClick.Invoke();
			var slider = Panel("Cover opacitySlider").GetComponent<PausePlacementSlider>();
			settings.CoverArtOpacity = 0.62f;
			menu.SetSettingsValues(settings, "");
			Assert.That(slider.Value, Is.EqualTo(0.62f).Within(0.001f));
			int commits = 0;
			menu.CoverArtOpacityCommitted = () => commits++;
			slider.OnPointerUp(null);
			Assert.That(commits, Is.EqualTo(1));
		}

		[Test]
		public void CabinetRadiusDropdownSupportsPresetAndManualValue()
		{
			float radius = 0f;
			menu.BoardRadiusChanged = value => radius = value;
			Panel("Category3").GetComponent<Button>().onClick.Invoke();
			Panel("Board radiusValue").GetComponent<Button>().onClick.Invoke();
			Panel("Board radiusDropdown/Board radiusOption2").GetComponent<Button>().onClick.Invoke();
			Assert.That(radius, Is.EqualTo(0.45f));
			Panel("Board radiusValue").GetComponent<Button>().onClick.Invoke();
			Panel("Board radiusDropdown/Board radiusOption4").GetComponent<Button>().onClick.Invoke();
			Panel("BoardRadiusInput/Value").GetComponent<InputField>().text = "0.73";
			Panel("BoardRadiusInput/Apply").GetComponent<Button>().onClick.Invoke();
			Assert.That(radius, Is.EqualTo(0.73f));
			Assert.That(Panel("BoardRadiusInput").gameObject.activeSelf, Is.False);
		}

		[Test]
		public void DropdownStaysWithinPanelBounds()
		{
			// Open a dropdown on the first page
			Panel("LanguageValue").GetComponent<Button>().onClick.Invoke();
			Transform dropdown = Panel("LanguageDropdown");
			Assert.That(dropdown.gameObject.activeSelf, Is.True);

			// Check its position is within the card
			float y = ((RectTransform)dropdown).anchoredPosition.y;
			float half = ((RectTransform)dropdown).sizeDelta.y * 0.5f;
			Assert.That(y + half, Is.LessThanOrEqualTo(318f), "dropdown top stays below card top");
			Assert.That(y - half, Is.GreaterThanOrEqualTo(-302f), "dropdown bottom stays above card bottom");
		}

		[Test]
		public void PageFlipClosesDropdown()
		{
			// Open dropdown on page 1
			Panel("LanguageValue").GetComponent<Button>().onClick.Invoke();
			Transform dropdown = Panel("LanguageDropdown");
			Assert.That(dropdown.gameObject.activeSelf, Is.True);

			// Flip to page 2
			Panel("Category2").GetComponent<Button>().onClick.Invoke();

			// Dropdown should be closed
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "page flip closes dropdown");
		}

		[Test]
		public void NoControlExceedsPanelBoundsOnAnyPage()
		{
			string[] pagers = { "Category0", "Category1", "Category2", "Category3", "Category4" };
			foreach (string pager in pagers)
			{
				Transform pagerTransform = Panel(pager);
				if (pagerTransform != null)
					pagerTransform.GetComponent<Button>()?.onClick.Invoke();

				Transform panelTransform = menu.Root.Find("SettingsPanel");
				foreach (Transform child in panelTransform)
				{
					if (!child.gameObject.activeSelf) continue;

					string name = child.name;
					foreach (string suffix in new[] { "Surface", "Label", "Minus", "Value", "Plus" })
					{
						if (!name.EndsWith(suffix, System.StringComparison.Ordinal)) continue;
						// Tool-row buttons (CoinCost/CoinValue) share the suffixes but belong to no row:
						// only controls whose row has a Surface are bounds-checked.
						if (panelTransform.Find(name.Substring(0, name.Length - suffix.Length) + "Surface") == null) continue;

						float y = ((RectTransform)child).anchoredPosition.y;
						Assert.That(y, Is.LessThanOrEqualTo(318f), name + " exceeds top of panel");
						Assert.That(y, Is.GreaterThanOrEqualTo(-302f), name + " exceeds bottom of panel");
					}
				}
			}
		}
	}
}
