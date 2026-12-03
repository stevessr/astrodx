using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the official DX menu palette option: ArcadeMenuStyle.ApplyPalette
	///     recolors the static style colors (official DX applies, 0 restores, unknown kinds
	///     fall back), and the MenuPalette settings row behaves like the other dropdown rows.
	///     The palette is applied by AstroDXApp before the menu is built, so changing the
	///     setting in-game takes effect on the next launch — that "next startup" behaviour is
	///     deliberate (rebuilding every panel live is too costly) and is noted here rather
	///     than regressed; these tests exercise ApplyPalette and the row directly.
	/// </summary>
	public sealed class OfficialPaletteRegressionTests
	{
		const string KeyMenuPalette = "astrodx.menuPalette";

		GameObject root;
		Camera camera;
		MenuUi menu;
		AstroDXSettings settings;

		[SetUp]
		public void SetUp()
		{
			// Start every test from the standard palette and the standard texture cache.
			ArcadeMenuStyle.ApplyPalette(ArcadeMenuStyle.PaletteStandard);
			root = new GameObject("Official palette regression");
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
			// Restore the standard palette so later fixtures never see official colors.
			ArcadeMenuStyle.ApplyPalette(ArcadeMenuStyle.PaletteStandard);
			Object.DestroyImmediate(root);
			Object.DestroyImmediate(camera.gameObject);
		}

		Transform Panel(string path) => menu.Root.Find("SettingsPanel/" + path);

		[Test]
		public void ApplyOfficialPaletteRecolorsInkBlueCyan()
		{
			ArcadeMenuStyle.ApplyPalette(ArcadeMenuStyle.PaletteOfficialDx);

			Assert.That(ArcadeMenuStyle.PaletteKind, Is.EqualTo(1), "official palette kind is 1");
			// Official DX: maimai pink primary, teal accent, paper white, navy ink.
			Assert.That((Color32)ArcadeMenuStyle.Blue, Is.EqualTo(new Color32(255, 95, 158, 255)),
				"primary becomes maimai pink #FF5F9E");
			Assert.That((Color32)ArcadeMenuStyle.Cyan, Is.EqualTo(new Color32(42, 183, 202, 255)),
				"accent becomes teal #2AB7CA");
			Assert.That((Color32)ArcadeMenuStyle.Paper, Is.EqualTo(new Color32(255, 255, 255, 255)),
				"cards become paper white");
			Assert.That((Color32)ArcadeMenuStyle.Ink, Is.EqualTo(new Color32(31, 42, 91, 255)),
				"ink becomes dark navy");
			Assert.That(ArcadeMenuStyle.Tint, Is.Not.EqualTo(new Color32(236, 246, 255, 255)),
				"tint leaves the standard blue wash");
		}

		[Test]
		public void ApplyStandardPaletteRestoresOriginalColors()
		{
			var ink = ArcadeMenuStyle.Ink;
			var muted = ArcadeMenuStyle.Muted;
			var blue = ArcadeMenuStyle.Blue;
			var cyan = ArcadeMenuStyle.Cyan;
			var paper = ArcadeMenuStyle.Paper;
			var tint = ArcadeMenuStyle.Tint;
			var lilac = ArcadeMenuStyle.Lilac;
			var pink = ArcadeMenuStyle.Pink;
			var yellow = ArcadeMenuStyle.Yellow;
			var white = ArcadeMenuStyle.White;

			ArcadeMenuStyle.ApplyPalette(ArcadeMenuStyle.PaletteOfficialDx);
			Assert.That(ArcadeMenuStyle.Blue, Is.Not.EqualTo(blue), "official palette differs before restore");

			ArcadeMenuStyle.ApplyPalette(ArcadeMenuStyle.PaletteStandard);
			Assert.That(ArcadeMenuStyle.PaletteKind, Is.EqualTo(0), "standard palette kind is 0");
			Assert.That(ArcadeMenuStyle.Ink, Is.EqualTo(ink));
			Assert.That(ArcadeMenuStyle.Muted, Is.EqualTo(muted));
			Assert.That(ArcadeMenuStyle.Blue, Is.EqualTo(blue));
			Assert.That(ArcadeMenuStyle.Cyan, Is.EqualTo(cyan));
			Assert.That(ArcadeMenuStyle.Paper, Is.EqualTo(paper));
			Assert.That(ArcadeMenuStyle.Tint, Is.EqualTo(tint));
			Assert.That(ArcadeMenuStyle.Lilac, Is.EqualTo(lilac));
			Assert.That(ArcadeMenuStyle.Pink, Is.EqualTo(pink));
			Assert.That(ArcadeMenuStyle.Yellow, Is.EqualTo(yellow));
			Assert.That(ArcadeMenuStyle.White, Is.EqualTo(white));
		}

		[Test]
		public void UnknownPaletteKindFallsBackToStandard()
		{
			ArcadeMenuStyle.ApplyPalette(42);
			Assert.That(ArcadeMenuStyle.PaletteKind, Is.EqualTo(0), "unknown kinds clamp to the standard palette");
			Assert.That((Color32)ArcadeMenuStyle.Blue, Is.EqualTo(new Color32(36, 79, 187, 255)),
				"unknown kinds keep the standard deep blue");
		}

		[Test]
		public void MenuPaletteDropdownRowExists()
		{
			Assert.That(Panel("Menu paletteSurface"), Is.Not.Null, "dropdown row has Surface");
			Assert.That(Panel("Menu paletteLabel"), Is.Not.Null);
			Assert.That(Panel("Menu paletteMinus"), Is.Not.Null);
			Assert.That(Panel("Menu paletteValue"), Is.Not.Null);
			Assert.That(Panel("Menu palettePlus"), Is.Not.Null);
		}

		[Test]
		public void MenuPaletteDropdownOpensAndCloses()
		{
			Transform dropdown = Panel("Menu paletteDropdown");
			Assert.That(dropdown, Is.Not.Null, "dropdown panel exists");
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "dropdown starts closed");

			// Click value button opens the dropdown
			Panel("Menu paletteValue").GetComponent<Button>().onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.True, "dropdown opens on value click");

			// Click value again closes it
			Panel("Menu paletteValue").GetComponent<Button>().onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "dropdown toggles closed");
		}

		[Test]
		public void MenuPaletteDropdownHasTwoOptions()
		{
			Transform dropdown = Panel("Menu paletteDropdown");
			Assert.That(dropdown.Find("Menu paletteOption0"), Is.Not.Null, "option 0 (standard) exists");
			Assert.That(dropdown.Find("Menu paletteOption1"), Is.Not.Null, "option 1 (official DX) exists");
		}

		[Test]
		public void SelectingOfficialOptionFiresCycle()
		{
			int invokeCount = 0;
			int lastDelta = 0;
			// The shipped default is the official palette now: start from standard so the
			// selection really is a change (delta +1).
			menu.SetSettingsValues(new AstroDXSettings { MenuPalette = 0 }, "Test");
			menu.MenuPaletteCycle = delta => { invokeCount++; lastDelta = delta; };

			// Open dropdown
			Panel("Menu paletteValue").GetComponent<Button>().onClick.Invoke();
			Transform dropdown = Panel("Menu paletteDropdown");
			Assert.That(dropdown.gameObject.activeSelf, Is.True);

			// Select option 1 (official DX) from current 0 → delta +1
			dropdown.Find("Menu paletteOption1").GetComponent<Button>().onClick.Invoke();
			Assert.That(dropdown.gameObject.activeSelf, Is.False, "dropdown closes after selection");
			Assert.That(invokeCount, Is.EqualTo(1), "MenuPaletteCycle was invoked");
			Assert.That(lastDelta, Is.EqualTo(1), "delta cycles from standard to official");
		}

		[Test]
		public void MenuPaletteValueDisplaysCorrectly()
		{
			settings.MenuPalette = 0;
			menu.SetSettingsValues(settings, "Test");
			Text valueText = Panel("Menu paletteValue/Label").GetComponent<Text>();
			Assert.That(valueText.text, Does.Contain("Standard").Or.Contain("标准").Or.Contain("標準"),
				"MenuPalette 0 displays as Standard");

			settings.MenuPalette = 1;
			menu.SetSettingsValues(settings, "Test");
			Assert.That(valueText.text, Does.Contain("Official DX").Or.Contain("官方").Or.Contain("オフィシャル"),
				"MenuPalette 1 displays as Official DX");
		}

		[Test]
		public void MenuPalettePersistsThroughSaveAndLoad()
		{
			bool had = PlayerPrefs.HasKey(KeyMenuPalette);
			int old = had ? PlayerPrefs.GetInt(KeyMenuPalette) : 0;
			try
			{
				settings.MenuPalette = 1;
				settings.Save();

				var reloaded = new AstroDXSettings();
				reloaded.Load();
				Assert.That(reloaded.MenuPalette, Is.EqualTo(1), "MenuPalette round-trips through PlayerPrefs");
			}
			finally
			{
				if (had) PlayerPrefs.SetInt(KeyMenuPalette, old); else PlayerPrefs.DeleteKey(KeyMenuPalette);
				PlayerPrefs.Save();
			}
		}
	}
}
