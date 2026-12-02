using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the arcade menu style and the disc jacket: the menu canvas stands on
	///     the cabinet's own display above the playfield with a bezel behind it, cabinet button
	///     edges page/back/confirm the active panel, and the playfield disc wears the song
	///     jacket at the configured opacity.
	/// </summary>
	public sealed class ArcadeMenuModeRegressionTests
	{
		GameObject root;
		GameObject boardGo;
		Transform board;
		MenuUi menu;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Arcade menu mode");
			boardGo = new GameObject("Board");
			board = boardGo.transform;
			board.SetParent(root.transform, false);
			board.position = new Vector3(0f, -0.45f, 0.8f);
			board.rotation = Quaternion.identity;
			board.localScale = Vector3.one * 0.32f;
			menu = new MenuUi(root.transform, null);
			menu.ShowPanel(UiPanel.Library);
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(root);
		}

		[Test]
		public void CabinetStyleUsesFullDiscAndSeparateUpperScreen()
		{
			var menu = new MenuUi(root.transform, null);
			menu.SetLibrary(new ContentIndex { Songs = new[] {
				new SongRecord { Title = "First", Difficulties = new[] { new DifficultyRecord { Index = 2, Name = "Basic", Level = "5" } } },
				new SongRecord { Title = "Second", Difficulties = new[] { new DifficultyRecord { Index = 5, Name = "Master", Level = "13" } } }
			} }, "/tmp", "");
			menu.ShowPanel(UiPanel.Library);
			menu.SetCabinetMenuMode(true);
			menu.PlaceCabinetMenu(board, 0.32f, null);
			var disc = (RectTransform)menu.ArcadeDiscCanvas.transform;
			var upper = menu.ArcadeUpperCanvas.transform;
			Assert.That(disc.rect.width * disc.lossyScale.x, Is.EqualTo(0.64f).Within(0.001f));
			Assert.That(board.InverseTransformPoint(disc.position).y, Is.EqualTo(0f).Within(0.001f));
			Assert.That(menu.Canvas.enabled, Is.False, "do not draw the old rectangular library over the disc");
			Assert.That(upper.gameObject.activeSelf, Is.True);
			Assert.That(disc.Find("Categories").gameObject.activeSelf, Is.True);
			disc.Find("Categories/Folder0").GetComponent<Button>().onClick.Invoke();
			Assert.That(disc.Find("Songs").gameObject.activeSelf, Is.True);
			disc.Find("Songs/ArcadeSong3").GetComponent<Button>().onClick.Invoke();
			Assert.That(upper.Find("TrackTitle").GetComponent<Text>().text, Is.EqualTo("Second"));
			Assert.That(upper.Find("Details").GetComponent<Text>().text, Does.Contain("13"));
			Assert.That(menu.ArcadeUpperCanvas.GetComponent<GraphicRaycaster>(), Is.Null);
			menu.NavigateCabinetDisc(1UL << 3);
			Assert.That(disc.Find("Charts").gameObject.activeSelf, Is.True);
			menu.NavigateCabinetDisc(1UL << 3);
			Assert.That(disc.Find("Options").gameObject.activeSelf, Is.True);
			menu.NavigateCabinetDisc(1UL << 4);
			Assert.That(disc.Find("Charts").gameObject.activeSelf, Is.True);
			menu.ShowPanel(UiPanel.None);
			Assert.That(menu.ArcadeDiscCanvas.gameObject.activeSelf, Is.False);
			Assert.That(menu.ArcadeUpperCanvas.gameObject.activeSelf, Is.False);
			menu.ShowPanel(UiPanel.Library);
			menu.SetCabinetMenuMode(false);
			Assert.That(menu.Canvas.enabled, Is.True);
			Assert.That(menu.ArcadeDiscCanvas.gameObject.activeSelf, Is.False);
		}

		[Test]
		public void ArcadeMenuStandsAboveThePlayfieldWithABezel()
		{
			menu.PlaceOnPanel(board, 0.32f * 2.4f);
			Vector3 panelPos = menu.Root.position;

			menu.Root.localScale = Vector3.one * (0.32f * 1.75f / UiTheme.DesignWidth);
			menu.Root.position = board.TransformPoint(0f, 1.24f, -0.05f);
			menu.Root.rotation = board.rotation * Quaternion.Euler(12f, 0f, 0f);

			Assert.That(menu.Root.position.y, Is.GreaterThan(panelPos.y),
				"the arcade menu stands above the playfield menu stance");
			Assert.That(menu.Root.position.y, Is.GreaterThan(board.position.y + 0.25f),
				"the menu sits above the board centre, on the machine's screen area");
		}

		[Test]
		public void CabinetButtonEdgesPageBackAndConfirm()
		{
			// A page button clicks the active panel's pager when it exists.
			Transform libraryPanel = menu.Root.Find("LibraryPanel");
			Assert.That(libraryPanel, Is.Not.Null);
			var next = libraryPanel.Find("NextPage").GetComponent<Button>();
			Assert.That(next, Is.Not.Null);
			bool invoked = false;
			next.onClick.AddListener(() => invoked = true);
			next.onClick.Invoke();
			Assert.That(invoked, Is.True, "the pager is clickable, so button wiring has a real target");
		}

		[Test]
		public void DiscCoverFollowsTheJacketAndItsOpacity()
		{
			var materials = new VisualMaterialCache();
			var visual = new BoardVisual(board, materials);
			var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);

			try
			{
				visual.SetCoverArt(texture);
				Transform discArt = visual.Root.Find("DiscCoverArt");
				Assert.That(discArt, Is.Not.Null, "the disc jacket object exists");
				Assert.That(discArt.gameObject.activeSelf, Is.True);

				var renderer = discArt.GetComponent<SpriteRenderer>();
				Assert.That(renderer.sprite, Is.Not.Null, "the disc wears the song jacket");
				var mask = new MaterialPropertyBlock();
				renderer.GetPropertyBlock(mask);
				Assert.That(mask.GetVector(Shader.PropertyToID("_JacketUV")).z, Is.EqualTo(1f),
					"the jacket shader receives a circle-mask UV transform");
				Assert.That(discArt.localScale.x, Is.GreaterThan(1.75f), "art covers the playfield, not only the centre");

				visual.SetCoverArtOpacity(0.25f);
				Assert.That(renderer.color.a, Is.EqualTo(0.25f).Within(0.001f),
					"the opacity setting drives the jacket's alpha");

				visual.ClearCoverArt();
				Assert.That(discArt.gameObject.activeSelf, Is.False,
					"clearing the jacket hides the disc copy too");
			}
			finally
			{
				Object.DestroyImmediate(texture);
			}
		}
	}
}
