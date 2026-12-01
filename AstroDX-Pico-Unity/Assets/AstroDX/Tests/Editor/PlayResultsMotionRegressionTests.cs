using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the play/results motion pass: the result card slides up and fades in
	///     while the rank medallion stamps down with an elastic overshoot, the board's disc cover
	///     fades from transparent to exactly the configured opacity after SetCoverArt (and clears
	///     immediately), and the loading label breathes on a sine between its alpha limits.
	/// </summary>
	public sealed class PlayResultsMotionRegressionTests
	{
		GameObject root;
		Camera camera;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Play results motion regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(root.transform, false);
		}

		[TearDown]
		public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

		// ---------------------------------------------------------------- results entry

		[Test]
		public void ResultCardSlidesUpAndFadesInOnAnEaseOutTrajectory()
		{
			var menu = new MenuUi(root.transform, camera);
			RectTransform card = menu.Root.Find("ResultsPanel/ResultCard") as RectTransform;
			Assert.That(card, Is.Not.Null, "the result card exists on the results panel");
			CanvasGroup group = card.GetComponent<CanvasGroup>();
			Assert.That(group, Is.Not.Null, "the card fades through its own canvas group");
			Vector2 rest = card.anchoredPosition;

			menu.ShowPanel(UiPanel.Results);

			Assert.That(group.alpha, Is.EqualTo(0f).Within(0.0001f),
				"the entry starts fully transparent");
			Assert.That(card.anchoredPosition.y,
				Is.EqualTo(rest.y - MenuUi.ResultsEntrySlidePixels).Within(0.0001f),
				"the card starts a full slide below its resting spot");

			menu.TickMenuAnimations(MenuUi.ResultsEntrySeconds * 0.5f);
			// Ease-out cubic: half the clock in, the fade is already 87.5% done.
			Assert.That(group.alpha, Is.EqualTo(0.875f).Within(0.01f),
				"the fade rushes ahead on the ease-out curve");
			Assert.That(card.anchoredPosition.y,
				Is.GreaterThan(rest.y - MenuUi.ResultsEntrySlidePixels).And.LessThan(rest.y),
				"the card is still travelling up between its start and its rest");

			menu.TickMenuAnimations(MenuUi.ResultsEntrySeconds);
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f),
				"the card lands fully visible");
			Assert.That(card.anchoredPosition.x, Is.EqualTo(rest.x).Within(0.0001f));
			Assert.That(card.anchoredPosition.y, Is.EqualTo(rest.y).Within(0.0001f),
				"the card lands exactly on its resting spot");

			menu.TickMenuAnimations(0.5f);
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f),
				"the landed card holds its final pose");
			Assert.That(card.anchoredPosition.y, Is.EqualTo(rest.y).Within(0.0001f),
				"the landed card stops moving");
		}

		[Test]
		public void LeavingResultsResetsTheEntrySoItReplaysCleanly()
		{
			var menu = new MenuUi(root.transform, camera);
			RectTransform card = menu.Root.Find("ResultsPanel/ResultCard") as RectTransform;
			CanvasGroup group = card.GetComponent<CanvasGroup>();
			Vector2 rest = card.anchoredPosition;

			menu.ShowPanel(UiPanel.Results);
			menu.TickMenuAnimations(MenuUi.ResultsEntrySeconds);
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f));

			menu.ShowPanel(UiPanel.Library);
			Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f),
				"leaving snaps the card back to its resting pose");
			Assert.That(card.anchoredPosition.y, Is.EqualTo(rest.y).Within(0.0001f),
				"leaving puts the card back on its resting spot");

			menu.ShowPanel(UiPanel.Results);
			Assert.That(group.alpha, Is.EqualTo(0f).Within(0.0001f),
				"a later entry restarts the fade from transparent");
			Assert.That(card.anchoredPosition.y,
				Is.EqualTo(rest.y - MenuUi.ResultsEntrySlidePixels).Within(0.0001f),
				"a later entry restarts the slide from below");
		}

		// ---------------------------------------------------------------- rank stamp

		[Test]
		public void RankDiscStampsDownWithAnElasticOvershootPeak()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Results);
			Transform disc = menu.Root.Find("ResultsPanel/RankDisc");
			Assert.That(disc, Is.Not.Null, "the rank medallion lives on the results panel");

			Assert.That(disc.localScale.x,
				Is.EqualTo(MenuUi.RankDiscStampStartScale).Within(0.0001f),
				"the medallion starts oversized, ready to stamp");
			Assert.That(disc.localScale.y, Is.EqualTo(disc.localScale.x).Within(0.0001f),
				"the stamp scales uniformly");

			menu.TickMenuAnimations(MenuUi.RankDiscStampLandSeconds * 0.5f);
			float midway = disc.localScale.x;
			Assert.That(midway, Is.GreaterThan(1f).And.LessThan(MenuUi.RankDiscStampStartScale),
				"the stamp eases down toward the rest scale");

			menu.TickMenuAnimations(MenuUi.RankDiscStampLandSeconds * 0.5f);
			Assert.That(disc.localScale.x, Is.EqualTo(1f).Within(0.0001f),
				"the medallion lands exactly on its rest scale");

			menu.TickMenuAnimations(
				(MenuUi.RankDiscStampSeconds - MenuUi.RankDiscStampLandSeconds) * 0.5f);
			Assert.That(disc.localScale.x,
				Is.EqualTo(MenuUi.RankDiscStampOvershootScale).Within(0.005f),
				"the settle springs past rest to the overshoot peak");

			menu.TickMenuAnimations(
				(MenuUi.RankDiscStampSeconds - MenuUi.RankDiscStampLandSeconds) * 0.5f);
			Assert.That(disc.localScale.x, Is.EqualTo(1f).Within(0.0001f),
				"the overshoot settles back on the rest scale");

			menu.TickMenuAnimations(1f);
			Assert.That(disc.localScale.x, Is.EqualTo(1f).Within(0.0001f),
				"the rest scale holds after the stamp ends");
		}

		// ---------------------------------------------------------------- cover fade

		[Test]
		public void DiscCoverFadesInToExactlyTheConfiguredOpacity()
		{
			var board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			var visual = new BoardVisual(board, new VisualMaterialCache());
			var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
			try
			{
				visual.SetCoverArtOpacity(0.7f);
				visual.SetCoverArt(texture);

				var art = visual.Root.Find("DiscCoverArt").GetComponent<SpriteRenderer>();
				Assert.That(art.gameObject.activeSelf, Is.True);
				Assert.That(art.color.a, Is.EqualTo(0f).Within(0.0001f),
					"a fresh cover starts fully transparent");

				visual.Tick(BoardVisual.DiscCoverFadeSeconds * 0.5f);
				Assert.That(art.color.a, Is.EqualTo(0.35f).Within(0.005f),
					"halfway through the fade the alpha is halfway to the target");

				visual.Tick(BoardVisual.DiscCoverFadeSeconds * 0.5f);
				Assert.That(art.color.a, Is.EqualTo(0.7f).Within(0.001f),
					"the fade ends exactly on the configured opacity");

				visual.Tick(1f);
				Assert.That(art.color.a, Is.EqualTo(0.7f).Within(0.001f),
					"the target opacity holds after the fade ends");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(texture);
			}
		}

		[Test]
		public void ClearingTheCoverHidesItImmediatelyMidFade()
		{
			var board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			var visual = new BoardVisual(board, new VisualMaterialCache());
			var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
			try
			{
				visual.SetCoverArt(texture);
				var art = visual.Root.Find("DiscCoverArt").GetComponent<SpriteRenderer>();
				visual.Tick(BoardVisual.DiscCoverFadeSeconds * 0.5f);
				Assert.That(art.color.a, Is.GreaterThan(0f), "the fade is under way");

				visual.ClearCoverArt();
				Assert.That(art.gameObject.activeSelf, Is.False,
					"clearing hides the disc cover immediately, with no fade-out");
				Assert.That(visual.Root.Find("DiscCoverFrame").gameObject.activeSelf, Is.False,
					"the frame around the cover hides with it");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(texture);
			}
		}

		[Test]
		public void ExplicitOpacityChangeLandsImmediatelyDuringAFade()
		{
			var board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			var visual = new BoardVisual(board, new VisualMaterialCache());
			var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
			try
			{
				visual.SetCoverArt(texture);
				var art = visual.Root.Find("DiscCoverArt").GetComponent<SpriteRenderer>();
				visual.Tick(BoardVisual.DiscCoverFadeSeconds * 0.5f);
				Assert.That(art.color.a, Is.GreaterThan(0f).And.LessThan(1f));

				visual.SetCoverArtOpacity(0.4f);
				Assert.That(art.color.a, Is.EqualTo(0.4f).Within(0.001f),
					"an explicit opacity setting is never deferred by the fade");

				visual.Tick(BoardVisual.DiscCoverFadeSeconds);
				Assert.That(art.color.a, Is.EqualTo(0.4f).Within(0.001f),
					"the cancelled fade no longer moves the alpha");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(texture);
			}
		}

		// ---------------------------------------------------------------- loading breath

		[Test]
		public void LoadingLabelBreathesOnASineBetweenItsAlphaLimits()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Loading);
			Text label = menu.Root.Find("LoadingPanel/Label").GetComponent<Text>();

			Assert.That(label.color.a, Is.EqualTo(0.8f).Within(0.01f),
				"the breath starts mid-rise at the sine's zero crossing");

			menu.TickMenuAnimations(MenuUi.LoadingBreathSeconds * 0.25f);
			Assert.That(label.color.a, Is.EqualTo(MenuUi.LoadingBreathMaxAlpha).Within(0.01f),
				"the breath peaks at full alpha");

			menu.TickMenuAnimations(MenuUi.LoadingBreathSeconds * 0.25f);
			Assert.That(label.color.a, Is.EqualTo(0.8f).Within(0.01f),
				"the breath falls back through the mid alpha");

			menu.TickMenuAnimations(MenuUi.LoadingBreathSeconds * 0.25f);
			Assert.That(label.color.a, Is.EqualTo(MenuUi.LoadingBreathMinAlpha).Within(0.01f),
				"the breath bottoms out at its dimmest alpha");

			menu.TickMenuAnimations(MenuUi.LoadingBreathSeconds * 0.25f);
			Assert.That(label.color.a, Is.EqualTo(0.8f).Within(0.01f),
				"one full cycle lands back on the mid alpha");
		}
	}
}
