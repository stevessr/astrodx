using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Maimai-style presentation motion: the song rows breathe in one beat after another
	///     with their resting rects untouched, and the centre combo throws a taller flourish on
	///     every round hundred hits while an ordinary hit keeps the small pop.
	/// </summary>
	public sealed class MaimaiMotionRegressionTests
	{
		GameObject root;
		Camera camera;
		Transform board;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Maimai motion");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(root);
			Object.DestroyImmediate(camera.gameObject);
		}

		static SongRecord[] Songs(int count)
		{
			var songs = new SongRecord[count];
			for (int i = 0; i < count; i++)
				songs[i] = new SongRecord { Id = i.ToString(), Title = "Song " + i.ToString("D2") };
			return songs;
		}

		[Test]
		public void SongRowsFadeInOneBeatAfterAnotherAndLandOnFullAlpha()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.SetLibrary(new ContentIndex { Songs = Songs(6) }, "/tmp", "ok");
			menu.ShowPanel(UiPanel.Library);
			Transform panel = menu.Root.Find("LibraryPanel");
			CanvasGroup first = panel.Find("SongRow0").GetComponent<CanvasGroup>();
			CanvasGroup third = panel.Find("SongRow2").GetComponent<CanvasGroup>();
			Assert.That(first, Is.Not.Null, "the stagger gives each row a canvas group");
			Assert.That(first.alpha, Is.LessThan(0.01f));
			Assert.That(third.alpha, Is.LessThan(0.01f));

			var row0 = (RectTransform)panel.Find("SongRow0");
			Vector2 rest = row0.anchoredPosition;
			menu.TickMenuAnimations(1f / 60f);
			Assert.That(first.alpha, Is.GreaterThan(third.alpha), "row 0 leads row 2 by two beats");
			Assert.That(row0.anchoredPosition, Is.EqualTo(rest), "only alpha animates: the rect never moves");

			for (int i = 0; i < 40; i++)
				menu.TickMenuAnimations(1f / 60f);
			Assert.That(first.alpha, Is.EqualTo(1f).Within(0.0001f));
			Assert.That(third.alpha, Is.EqualTo(1f).Within(0.0001f), "every row lands fully opaque");
			Assert.That(row0.anchoredPosition, Is.EqualTo(rest));
		}

		[Test]
		public void PanelJudgementFlashesOneSectorAndFadesItAway()
		{
			var visual = new BoardVisual(board, new VisualMaterialCache());
			Assert.That(visual.GetPlaySectorAlpha(3), Is.EqualTo(0f));

			visual.FlashPlaySector(3, Color.green);
			Assert.That(visual.GetPlaySectorAlpha(3), Is.EqualTo(0.55f).Within(0.001f));
			Assert.That(visual.Root.Find("PlayJudgementSector3").GetComponent<MeshRenderer>().enabled, Is.True);
			Assert.That(visual.Root.Find("PlayJudgementSector2").GetComponent<MeshRenderer>().enabled, Is.False);

			visual.Tick(0.11f);
			Assert.That(visual.GetPlaySectorAlpha(3), Is.EqualTo(0.1375f).Within(0.01f));
			visual.Tick(0.11f);
			Assert.That(visual.GetPlaySectorAlpha(3), Is.EqualTo(0f).Within(0.001f));
			Assert.That(visual.Root.Find("PlayJudgementSector3").GetComponent<MeshRenderer>().enabled, Is.False);
		}

		[Test]
		public void ScreenFlashDoesNotTurnOnPanelSectorGeometry()
		{
			var visual = new BoardVisual(board, new VisualMaterialCache());
			visual.SetScreenMode(true);
			visual.FlashScreenSector(3, Color.magenta, 1f);
			Assert.That(visual.Root.Find("ScreenOverlay/ScreenSector3").GetComponent<MeshRenderer>().enabled, Is.True);
			Assert.That(visual.Root.Find("PlayJudgementSector3").GetComponent<MeshRenderer>().enabled, Is.False);
		}
		[Test]
		public void ComboMilestoneThrowsATallerFlourishOnlyOnRoundHundreds()
		{
			var visual = new BoardVisual(board, new VisualMaterialCache());
			Transform combo = visual.Root.Find("CenterDisplay/CenterCombo");
			Assert.That(combo, Is.Not.Null);

			visual.UpdateCenterDisplay(new ScoreSnapshot { Combo = 100 }, true);
			Assert.That(combo.localScale.x, Is.EqualTo(1.45f).Within(0.001f),
				"hitting the 100th note throws the milestone flourish");
			for (int i = 0; i < 20; i++)
				visual.Tick(1f / 60f);
			Assert.That(combo.localScale.x, Is.EqualTo(1f).Within(0.001f), "and it settles back");

			visual.UpdateCenterDisplay(new ScoreSnapshot { Combo = 101 }, true);
			Assert.That(combo.localScale.x, Is.EqualTo(1.25f).Within(0.001f),
				"an ordinary hit keeps the small pop");

			for (int i = 0; i < 20; i++)
				visual.Tick(1f / 60f);
			visual.UpdateCenterDisplay(new ScoreSnapshot { Combo = 500 }, true);
			Assert.That(combo.localScale.x, Is.EqualTo(1.45f).Within(0.001f), "500 is a milestone too");
		}
	}
}
