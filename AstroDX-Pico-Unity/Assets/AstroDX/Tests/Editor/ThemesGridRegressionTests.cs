using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the theme grid panel: pagination must work correctly with more than 6 themes,
	///     preview components must exist, selection callbacks must map to correct indices, and page
	///     numbers must be clamped within valid ranges.
	/// </summary>
	public sealed class ThemesGridRegressionTests
	{
		GameObject root;
		Camera camera;
		MenuUi menu;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Themes grid regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			root.transform.position = Vector3.zero;
			menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Themes);
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(root);
			Object.DestroyImmediate(camera.gameObject);
		}

		Transform Panel(string path) => menu.Root.Find("ThemePanel/" + path);

		[Test]
		public void BuiltInCatalogHasMoreThanSixThemes()
		{
			// Task requirement: at least 6 arcade themes added, so total > 6
			Assert.That(BuiltInThemes.Catalog.Length, Is.GreaterThan(6),
				"Built-in catalog must have more than 6 themes for pagination testing");
		}

		[Test]
		public void PaginationWorksWithMoreThanSixThemes()
		{
			var options = new System.Collections.Generic.List<BackgroundOption>();
			foreach (var theme in BuiltInThemes.Catalog)
				options.Add(BackgroundOption.BuiltIn(theme.Label, theme.Id));

			menu.SetThemes(options, "");

			// Should have at least 2 pages
			var pageLabel = Panel("ThemePageLabel").GetComponent<Text>();
			Assert.That(pageLabel.text, Does.Contain(" / "), "Page label must show page count");
			string[] parts = pageLabel.text.Split(new[] { " / " }, System.StringSplitOptions.None);
			Assert.That(parts.Length, Is.EqualTo(2));
			int currentPage = int.Parse(parts[0]);
			int totalPages = int.Parse(parts[1]);
			Assert.That(totalPages, Is.GreaterThanOrEqualTo(2), "Should have at least 2 pages with 11+ themes");
			Assert.That(currentPage, Is.EqualTo(1), "Should start on page 1");

			// First 6 cards visible, rest hidden
			for (int i = 0; i < 6; i++)
				Assert.That(Panel("ThemeButton" + i).gameObject.activeSelf, Is.True, $"Card {i} should be visible on page 1");

			// Click next page
			Panel("ThemePageNext").GetComponent<Button>().onClick.Invoke();
			pageLabel = Panel("ThemePageLabel").GetComponent<Text>();
			parts = pageLabel.text.Split(new[] { " / " }, System.StringSplitOptions.None);
			currentPage = int.Parse(parts[0]);
			Assert.That(currentPage, Is.EqualTo(2), "Should advance to page 2");

			// At least one card visible on page 2 (the remaining themes)
			bool anyVisible = false;
			for (int i = 0; i < 6; i++)
			{
				if (Panel("ThemeButton" + i).gameObject.activeSelf)
				{
					anyVisible = true;
					break;
				}
			}
			Assert.That(anyVisible, Is.True, "At least one card should be visible on page 2");

			// Click prev to go back to page 1
			Panel("ThemePagePrev").GetComponent<Button>().onClick.Invoke();
			pageLabel = Panel("ThemePageLabel").GetComponent<Text>();
			parts = pageLabel.text.Split(new[] { " / " }, System.StringSplitOptions.None);
			currentPage = int.Parse(parts[0]);
			Assert.That(currentPage, Is.EqualTo(1), "Should return to page 1");
		}

		[Test]
		public void PreviewComponentsExist()
		{
			var options = new System.Collections.Generic.List<BackgroundOption>();
			foreach (var theme in BuiltInThemes.Catalog)
				options.Add(BackgroundOption.BuiltIn(theme.Label, theme.Id));

			menu.SetThemes(options, "");

			// All 6 preview images should exist
			for (int i = 0; i < 6; i++)
			{
				var preview = Panel("ThemePreview" + i);
				Assert.That(preview, Is.Not.Null, $"Preview {i} should exist");
				var rawImage = preview.GetComponent<RawImage>();
				Assert.That(rawImage, Is.Not.Null, $"Preview {i} should have RawImage component");
			}
		}

		[Test]
		public void SelectionCallbackIndexIsCorrect()
		{
			var options = new System.Collections.Generic.List<BackgroundOption>();
			foreach (var theme in BuiltInThemes.Catalog)
				options.Add(BackgroundOption.BuiltIn(theme.Label, theme.Id));

			int selectedIndex = -1;
			menu.ThemeSelected += index => selectedIndex = index;
			menu.SetThemes(options, "");

			// Click first card on page 1 -> should be index 0
			Panel("ThemeButton0").GetComponent<Button>().onClick.Invoke();
			Assert.That(selectedIndex, Is.EqualTo(0), "First card on page 1 should map to index 0");

			// Go to page 2
			Panel("ThemePageNext").GetComponent<Button>().onClick.Invoke();

			// Click first card on page 2 -> should be index 6
			Panel("ThemeButton0").GetComponent<Button>().onClick.Invoke();
			Assert.That(selectedIndex, Is.EqualTo(6), "First card on page 2 should map to index 6");
		}

		[Test]
		public void PageNumbersClampCorrectly()
		{
			var options = new System.Collections.Generic.List<BackgroundOption>();
			// Only 3 themes (half a page)
			for (int i = 0; i < 3 && i < BuiltInThemes.Catalog.Length; i++)
			{
				var theme = BuiltInThemes.Catalog[i];
				options.Add(BackgroundOption.BuiltIn(theme.Label, theme.Id));
			}

			menu.SetThemes(options, "");

			var pageLabel = Panel("ThemePageLabel").GetComponent<Text>();
			Assert.That(pageLabel.text, Is.EqualTo("1 / 1"), "With 3 themes, should show 1 page");

			// Next button should be disabled
			var nextButton = Panel("ThemePageNext").GetComponent<Button>();
			Assert.That(nextButton.interactable, Is.False, "Next button should be disabled on single page");

			// Prev button should also be disabled (we're on first page)
			var prevButton = Panel("ThemePagePrev").GetComponent<Button>();
			Assert.That(prevButton.interactable, Is.False, "Prev button should be disabled on first page");
		}

		[Test]
		public void EmptyThemeListHandledGracefully()
		{
			var options = new System.Collections.Generic.List<BackgroundOption>();
			menu.SetThemes(options, "No themes available");

			var pageLabel = Panel("ThemePageLabel").GetComponent<Text>();
			Assert.That(pageLabel.text, Is.EqualTo("0 / 0"), "Empty list should show 0 / 0");

			// All cards should be hidden
			for (int i = 0; i < 6; i++)
				Assert.That(Panel("ThemeButton" + i).gameObject.activeSelf, Is.False, $"Card {i} should be hidden with no themes");
		}
	}
}
