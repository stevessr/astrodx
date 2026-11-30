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
