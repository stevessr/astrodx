using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     The last mile of the maimai stylization: the HUD carries a difficulty chip in the
	///     chart's own accent beside the title, the skins panel breathes its rows in one beat
	///     after another like the song list, and the results panel's clear badge pops when it
	///     names a full combo or better.
	/// </summary>
	public sealed class MaimaiFinishingRegressionTests
	{
		GameObject root;
		Camera camera;
		Transform board;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Maimai finishing");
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

		[Test]
		public void HudShowsADifficultyChipInItsOfficialAccent()
		{
			var hud = new HudUi(root.transform, camera);
			hud.Reset("Title", "Master", "13+");
			hud.SetVisible(true);

			Transform chip = hud.Root.Find("DifficultyChip");
			Assert.That(chip, Is.Not.Null, "the HUD builds a difficulty chip");
			Text label = chip.GetComponentInChildren<Text>();
			Assert.That(label.text, Does.Contain("Master"), "the chip names the chart's difficulty");
			Assert.That(((Image)chip.GetComponent(typeof(Image))).color,
				Is.EqualTo(MenuUi.DifficultyAccent(5)), "the chip wears the Master purple");

			hud.Reset("Title", "Basic", "5");
			Assert.That(((Image)chip.GetComponent(typeof(Image))).color,
				Is.EqualTo(MenuUi.DifficultyAccent(2)), "a new run re-chips the difficulty");
		}

		[Test]
		public void SkinRowsFadeInOneBeatAfterAnother()
		{
			var menu = new MenuUi(root.transform, camera);
			var index = new ContentIndex { Skins = new SkinRecord[]
			{
				new SkinRecord { Name = "A" }, new SkinRecord { Name = "B" }, new SkinRecord { Name = "C" }
			} };
			menu.SetSkins(index, "", "", "");
			menu.ShowPanel(UiPanel.Skins);
			Transform panel = menu.Root.Find("SkinPanel");

			CanvasGroup first = panel.Find("SkinRow0").GetComponent<CanvasGroup>();
			Assert.That(first, Is.Not.Null, "skin rows get the same stagger treatment");
			Assert.That(first.alpha, Is.LessThan(0.01f));

			for (int i = 0; i < 40; i++)
				menu.TickMenuAnimations(1f / 60f);
			Assert.That(first.alpha, Is.EqualTo(1f).Within(0.0001f));
		}

		[Test]
		public void ClearBadgePopsWhenTheRunIsAFullComboOrBetter()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Results);
			Transform badge = menu.Root.Find("ResultsPanel/ClearPill");
			Assert.That(badge, Is.Not.Null);

			var score = new ScoreSnapshot();
			menu.SetResults("Song", score, 88.0);
			Assert.That(badge.localScale, Is.EqualTo(Vector3.one).Within(0.001f),
				"a plain clear stays at rest");

			var fullCombo = new ScoreSnapshot { ClearStatus = ClearStatus.AllPerfect };
			menu.SetResults("Song", fullCombo, 101.0);
			Assert.That(badge.localScale.x, Is.GreaterThan(1.0f),
				"a full combo pops the clear badge");
			for (int i = 0; i < 40; i++)
				menu.TickMenuAnimations(1f / 60f);
			Assert.That(badge.localScale, Is.EqualTo(Vector3.one).Within(0.001f),
				"the pop settles back to rest");
		}
		[Test]
		public void ResultsShowFiveStaggeredStarSlots()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Results);
			Transform panel = menu.Root.Find("ResultsPanel");
			Assert.That(panel.Find("DxStar0"), Is.Not.Null, "the results panel builds a star row");
			Assert.That(panel.Find("DxStar4"), Is.Not.Null, "five slots, one per DX star");

			menu.SetResults("Song", new ScoreSnapshot { DxScore = 300, MaxDxScore = 300 }, 100.0);
			int lit = 0;
			for (int i = 0; i < 5; i++)
				if (panel.Find("DxStar" + i).gameObject.activeSelf)
					lit++;
			Assert.That(lit, Is.EqualTo(5), "a perfect DX score lights every star");
			Assert.That(panel.Find("DxStar0").localScale.x, Is.EqualTo(1f),
				"the stars start at rest, then the beats pop them in order");

			menu.SetResults("Song", new ScoreSnapshot { DxScore = 273, MaxDxScore = 300 }, 96.0);
			lit = 0;
			for (int i = 0; i < 5; i++)
				if (panel.Find("DxStar" + i).gameObject.activeSelf)
					lit++;
			Assert.That(lit, Is.EqualTo(GradePalette.GetDxStars(273, 300)),
				"the row lights exactly as many stars as the ratio earns");
		}

		[Test]
		public void MissBreaksTheCentreComboRedForABeat()
		{
			var visual = new BoardVisual(board, new VisualMaterialCache());
			Transform combo = visual.Root.Find("CenterDisplay/CenterCombo");
			visual.UpdateCenterDisplay(new ScoreSnapshot { Combo = 12 }, true);
			Color healthy = combo.GetComponent<TextMesh>().color;

			visual.UpdateCenterDisplay(new ScoreSnapshot { Combo = 0, Miss = 1 }, true);
			Color broken = combo.GetComponent<TextMesh>().color;
			Assert.That(broken.r, Is.GreaterThan(0.9f), "the break turns the count red");
			Assert.That(broken, Is.Not.EqualTo(healthy));

			for (int i = 0; i < 30; i++)
				visual.Tick(1f / 60f);
			Assert.That(combo.localPosition.x, Is.EqualTo(0f).Within(0.0001f),
				"the shake settles back on the centre line");
		}
	}
}