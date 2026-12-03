using System;
using System.Globalization;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the official dynamics pass: the track-card vinyl disc keeps spinning
	///     through <see cref="MenuUi.TickMenuAnimations" /> while the song card and the difficulty
	///     card share the one disc, the results achievement counts up from 0.0 and freezes on the
	///     real value, the center combo pops to 1.25x and eases back to rest with no pop on a MISS
	///     reset, and CRITICAL PERFECT popups cycle a rainbow hue while PERFECT keeps its color.
	/// </summary>
	public sealed class OfficialDynamicsRegressionTests
	{
		GameObject root;
		Camera camera;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Official dynamics regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(root.transform, false);
		}

		[TearDown]
		public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

		// ---------------------------------------------------------------- vinyl disc

		[Test]
		public void TrackCardDiscSpinsOnEveryTickAndSharesTheDifficultyCard()
		{
			var menu = BuildMenu(Song("Spinner", "Artist", Chart(1, "Easy", "5"), Chart(2, "Basic", "7"),
				Chart(3, "Advanced", "9"), Chart(4, "Expert", "12"), Chart(5, "Master", "13"),
				Chart(7, "Original", "14")));
			Click(menu.Root, "LibraryPanel/SongRow0");

			Transform disc = menu.Root.Find("LibraryPanel/TrackCard/CoverFrame/Disc");
			Assert.That(disc, Is.Not.Null, "the vinyl disc must live on its own pivot in the track card");
			Assert.That(disc.Find("DiscTrack"), Is.Not.Null);
			Assert.That(disc.Find("DiscLabel"), Is.Not.Null);
			Assert.That(disc.Find("DiscSpindle"), Is.Not.Null);
			Assert.That(disc.Find("DiscDot0"), Is.Not.Null);
			Assert.That(menu.Root.Find("LibraryPanel/TrackCard/CoverFrame/TrackCover").parent,
				Is.EqualTo(disc.parent), "the jacket stays on the cover frame while the disc spins");
			Assert.That(Label(menu.Root, "LibraryPanel/TrackCard/TrackTitle"), Is.EqualTo("Spinner"));

			// The angle only grows with time, at the turntable rate.
			float before = disc.localEulerAngles.z;
			Assert.That(before, Is.EqualTo(0f).Within(0.0001f), "the disc starts at rest");
			menu.TickMenuAnimations(0.5f);
			Assert.That(disc.localEulerAngles.z,
				Is.EqualTo(before + MenuUi.DiscSpinDegreesPerSecond * 0.5f).Within(0.01f),
				"one tick advances the disc by the turntable rate");

			// The difficulty card is the same track card, so paging it keeps the shared disc turning.
			Assert.That(Label(menu.Root, "LibraryPanel/TrackCard/DifficultyPage"), Is.EqualTo("1 / 2"),
				"the selection must expose two difficulty pages");
			Click(menu.Root, "LibraryPanel/TrackCard/NextDifficultyPage");
			Assert.That(Label(menu.Root, "LibraryPanel/TrackCard/DifficultyPage"), Is.EqualTo("2 / 2"));
			menu.TickMenuAnimations(0.5f);
			Assert.That(disc.localEulerAngles.z,
				Is.EqualTo(before + MenuUi.DiscSpinDegreesPerSecond).Within(0.02f),
				"the shared disc keeps its angle across difficulty pages");

			menu.TickMenuAnimations(1f);
			Assert.That(disc.localEulerAngles.z, Is.GreaterThan(before + MenuUi.DiscSpinDegreesPerSecond),
				"the disc keeps rotating as time passes");
		}

		[Test]
		public void HiddenDiscSkipsTransformWritesAndResumesAtTheSharedTime()
		{
			var menu = new MenuUi(root.transform, camera);
			Transform disc = menu.Root.Find("LibraryPanel/TrackCard/CoverFrame/Disc");

			menu.ShowPanel(UiPanel.Settings);
			Assert.That(disc.gameObject.activeInHierarchy, Is.False);
			menu.TickMenuAnimations(0.25f);
			Assert.That(disc.localEulerAngles.z, Is.EqualTo(0f).Within(0.0001f));

			menu.ShowPanel(UiPanel.Library);
			Assert.That(disc.gameObject.activeInHierarchy, Is.True);
			menu.TickMenuAnimations(0.25f);
			Assert.That(disc.localEulerAngles.z,
				Is.EqualTo(MenuUi.DiscSpinDegreesPerSecond * 0.50f).Within(0.01f));

			// No result has been shown yet, so the counter must stay untouched.
			Assert.That(menu.Root.Find("ResultsPanel/Achievement").GetComponent<Text>().text,
				Is.EqualTo(string.Empty));
		}

		// ---------------------------------------------------------------- results count-up

		[Test]
		public void ResultsAchievementCountsUpFromZeroAndFreezesOnTheRealValue()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Results);
			var achievement = menu.Root.Find("ResultsPanel/Achievement").GetComponent<Text>();

			var score = new ScoreSnapshot { DxScore = 195, MaxDxScore = 200, ClearStatus = ClearStatus.FullCombo };
			menu.SetResults("Counting song", in score, 97.5432);

			// Callers that never tick (other regressions, language refreshes) read the real value.
			Assert.That(achievement.text, Is.EqualTo(97.5432.ToString("F4") + "%"));

			menu.TickMenuAnimations(1f / 60f);
			double first = ParsePercent(achievement.text);
			Assert.That(first, Is.GreaterThan(0.0).And.LessThan(9.75432),
				"the count-up starts from zero on the first frame");

			menu.TickMenuAnimations(0.1f);
			double midway = ParsePercent(achievement.text);
			Assert.That(midway, Is.GreaterThan(first), "the counter keeps climbing");
			Assert.That(achievement.text, Is.Not.EqualTo(97.5432.ToString("F4") + "%"),
				"mid-count the label still shows an intermediate value");

			menu.TickMenuAnimations(1.1f); // past the 1.2 s window
			Assert.That(achievement.text, Is.EqualTo(97.5432.ToString("F4") + "%"),
				"the count-up ends frozen on the real value after ~1.2 s");

			menu.TickMenuAnimations(0.1f);
			Assert.That(achievement.text, Is.EqualTo(97.5432.ToString("F4") + "%"),
				"the frozen value stays after the count-up ends");
		}

		// ---------------------------------------------------------------- combo pop

		[Test]
		public void CenterComboPopsToPeakEasesBackAndSkipsTheBounceOnMissReset()
		{
			var board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			var visual = new BoardVisual(board, new VisualMaterialCache());
			Transform combo = visual.Root.Find("CenterDisplay/CenterCombo");
			var comboText = combo.GetComponent<TextMesh>();

			var hit = new ScoreSnapshot { Combo = 7, Achievement = 100.25 };
			visual.UpdateCenterDisplay(in hit, playing: true);
			Assert.That(comboText.text, Is.EqualTo("7"));
			Assert.That(combo.localScale.x, Is.EqualTo(1.25f).Within(0.0001f),
				"the combo punches straight to the 1.25x peak on the hit");
			Assert.That(combo.localScale.y, Is.EqualTo(1.25f).Within(0.0001f));

			visual.Tick(0.05f);
			float midway = combo.localScale.x;
			Assert.That(midway, Is.GreaterThan(1f).And.LessThan(1.25f), "the pop eases back toward rest");
			visual.Tick(0.05f);
			Assert.That(combo.localScale.x, Is.LessThan(midway), "the pop keeps falling");
			visual.Tick(0.05f); // 0.15 s in total
			Assert.That(combo.localScale.x, Is.EqualTo(1f).Within(0.0001f), "the pop lands exactly on rest");

			// A MISS resets the counter: the text clears with no bounce at all.
			var miss = new ScoreSnapshot { Combo = 0, Achievement = 100.25 };
			visual.UpdateCenterDisplay(in miss, playing: true);
			Assert.That(comboText.text, Is.Empty);
			Assert.That(combo.localScale.x, Is.EqualTo(1f).Within(0.0001f), "a MISS reset never pops");

			// The next hit pops again from the peak.
			var nextHit = new ScoreSnapshot { Combo = 1, Achievement = 100.25 };
			visual.UpdateCenterDisplay(in nextHit, playing: true);
			Assert.That(combo.localScale.x, Is.EqualTo(1.25f).Within(0.0001f));
		}

		// ---------------------------------------------------------------- judgement rainbow

		[Test]
		public void CriticalPerfectCyclesARainbowWhilePerfectKeepsItsGradeColor()
		{
			var pool = new JudgementPopupPool(root.transform, UiTheme.Font);
			var critical = root.transform.Find("JudgeText0").GetComponent<TextMesh>();
			pool.Push(new Judgement(1, NoteKind.Tap, NoteFlags.None, JudgeGrade.CriticalPerfect, 0.0),
				Vector2.zero);

			Assert.That(critical.text, Is.EqualTo("CRITICAL\nPERFECT"));
			Color start = critical.color;
			// The rainbow re-encodes through HSV every frame, so assert per channel with a
			// tolerance instead of exact float equality on the round-tripped value.
			Assert.That(start.r, Is.EqualTo(GradePalette.CriticalPerfect.r).Within(0.01f),
				"the CRITICAL PERFECT popup still starts from the official gold");
			Assert.That(start.g, Is.EqualTo(GradePalette.CriticalPerfect.g).Within(0.01f));
			Assert.That(start.b, Is.EqualTo(GradePalette.CriticalPerfect.b).Within(0.01f));

			// TextMesh.color stores bytes, so a 1/60 tick fades 0.999 -> rounds back to 1.0.
			// 50ms frames drop the quantized alpha visibly while the hue still advances.
			pool.Tick(0.05f);
			Color frame1 = critical.color;
			Assert.That(SameRgb(frame1, start), Is.False, "the rainbow hue moves on the first frame");
			Assert.That(frame1.a, Is.LessThan(1f), "the fade still applies to the rainbow popup");

			pool.Tick(0.05f);
			Color frame2 = critical.color;
			Assert.That(SameRgb(frame2, frame1), Is.False, "the hue keeps cycling frame to frame");
			Assert.That(frame2.a, Is.LessThan(frame1.a), "the fade keeps deepening");

			// PERFECT keeps its official color: only the fade alpha moves, never the hue.
			pool.Push(new Judgement(2, NoteKind.Tap, NoteFlags.None, JudgeGrade.Perfect, 0.0), Vector2.zero);
			var perfect = root.transform.Find("JudgeText1").GetComponent<TextMesh>();
			Color official = GradePalette.Perfect;
			// TextMesh stores bytes, so read-back quantizes each channel to 1/255 steps.
			Assert.That(perfect.color.r, Is.EqualTo(official.r).Within(0.005f), "PERFECT starts from its official color");
			Assert.That(perfect.color.g, Is.EqualTo(official.g).Within(0.005f));
			Assert.That(perfect.color.b, Is.EqualTo(official.b).Within(0.005f));
			pool.Tick(0.05f);
			// Byte quantization: the channels keep their official value within one 1/255 step.
			Assert.That(perfect.color.r, Is.EqualTo(official.r).Within(0.005f), "the red channel never moves");
			Assert.That(perfect.color.g, Is.EqualTo(official.g).Within(0.005f), "the green channel never moves");
			Assert.That(perfect.color.b, Is.EqualTo(official.b).Within(0.005f), "the blue channel never moves");
			Assert.That(perfect.color.a, Is.LessThan(1f), "only the fade touches PERFECT");
		}

		// ---------------------------------------------------------------- helpers

		static bool SameRgb(Color a, Color b) =>
			Mathf.Approximately(a.r, b.r) && Mathf.Approximately(a.g, b.g) && Mathf.Approximately(a.b, b.b);

		static double ParsePercent(string text)
		{
			string digits = text.TrimEnd('%').Replace(',', '.');
			return double.Parse(digits, CultureInfo.InvariantCulture);
		}

		static SongRecord Song(string title, string artist, params DifficultyRecord[] diffs) => new()
		{
			Id = title,
			Title = title,
			Artist = artist,
			Difficulties = diffs
		};

		static DifficultyRecord Chart(int index, string name, string level) => new()
		{
			Index = index,
			Name = name,
			Level = level
		};

		MenuUi BuildMenu(params SongRecord[] songs)
		{
			var menu = new MenuUi(root.transform, camera);
			menu.SetLibrary(new ContentIndex { Songs = songs }, "/tmp", "Ready");
			menu.ShowPanel(UiPanel.Library);
			return menu;
		}

		static void Click(Transform root, string path) =>
			root.Find(path).GetComponent<Button>().onClick.Invoke();

		static string Label(Transform root, string path) =>
			root.Find(path).GetComponent<Text>().text;
	}
}
