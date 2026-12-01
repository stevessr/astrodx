using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for the gameplay HUD/presentation motion pass: the DX score counter rolls
	///     toward each new snapshot at a fixed points-per-second pace and lands on it exactly, and
	///     the cabinet's recenter travel docks with a small ease-out-back overshoot without ever
	///     leaving the board off its computed pose.
	/// </summary>
	public sealed class PlayHudMotionRegressionTests
	{
		GameObject root;
		Camera camera;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Play HUD motion regression");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(root.transform, false);
		}

		[TearDown]
		public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

		static ScoreSnapshot Score(int dxScore, int maxDxScore)
			=> new ScoreSnapshot { DxScore = dxScore, MaxDxScore = maxDxScore };

		static Text DxLabel(HudUi hud) => hud.Root.Find("Dx").GetComponent<Text>();

		// ---------------------------------------------------------------- HUD DX score roll

		[Test]
		public void DxScoreRollsUpAtTheConfiguredPaceAndLandsExactly()
		{
			var hud = new HudUi(root.transform, camera);
			hud.SetVisible(true);
			Text label = DxLabel(hud);

			hud.ApplyScore(Score(600, 3000));
			Assert.That(hud.TargetDxScore, Is.EqualTo(600), "the snapshot becomes the target at once");
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(0),
				"the visible counter rolls from its old value instead of jumping to the target");
			Assert.That(hud.IsScoreRolling, Is.True);
			Assert.That(label.text, Is.EqualTo("DX 0 / 3000"));

			// 1200 points per second: a tenth of a second is 120 points.
			hud.TickHud(0.1f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(120).Within(1));
			Assert.That(label.text, Is.EqualTo("DX 120 / 3000"));

			hud.TickHud(0.1f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(240).Within(1));
			Assert.That(label.text, Is.EqualTo("DX 240 / 3000"));

			// The exponential tail settles the last points and snaps onto the target exactly.
			hud.TickHud(5f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(600));
			Assert.That(hud.IsScoreRolling, Is.False, "the roll finishes rather than approaching forever");
			Assert.That(label.text, Is.EqualTo("DX 600 / 3000"));
		}

		[Test]
		public void DxScoreRollsDownQuicklyAndLandsExactly()
		{
			var hud = new HudUi(root.transform, camera);
			hud.SetVisible(true);
			Text label = DxLabel(hud);

			hud.ApplyScore(Score(3000, 3000));
			hud.TickHud(10f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(3000));
			Assert.That(hud.IsScoreRolling, Is.False);

			hud.ApplyScore(Score(1200, 3000));
			Assert.That(hud.TargetDxScore, Is.EqualTo(1200));
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(3000),
				"a lower snapshot is rolled down, never jumped");

			hud.TickHud(0.1f);
			Assert.That(hud.DisplayedDxScore, Is.InRange(2400, 2600),
				"the fall runs at the quicker down pace (~4800 points/s)");

			hud.TickHud(10f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(1200));
			Assert.That(hud.IsScoreRolling, Is.False);
			Assert.That(label.text, Is.EqualTo("DX 1200 / 3000"));
		}

		[Test]
		public void MatchingScoreAndNonPositiveDeltasAreNoOps()
		{
			var hud = new HudUi(root.transform, camera);
			hud.SetVisible(true);
			Text label = DxLabel(hud);

			hud.ApplyScore(Score(600, 3000));
			hud.TickHud(10f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(600));
			Assert.That(hud.IsScoreRolling, Is.False);

			// Only the denominator changed: the settled numerator does not move, the label refreshes.
			hud.ApplyScore(Score(600, 4000));
			Assert.That(hud.TargetDxScore, Is.EqualTo(600));
			Assert.That(label.text, Is.EqualTo("DX 600 / 4000"));
			hud.TickHud(1f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(600));

			// A rising target followed by zero/negative/NaN deltas must not roll at all.
			hud.ApplyScore(Score(1200, 4000));
			int before = hud.DisplayedDxScore;
			hud.TickHud(0f);
			hud.TickHud(-1f);
			hud.TickHud(float.NaN);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(before),
				"zero, negative and NaN frame deltas are safe no-ops");
			Assert.That(hud.TargetDxScore, Is.EqualTo(1200));

			hud.TickHud(1f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(1200));
		}

		[Test]
		public void RestartAndResetSnapTheVisibleScoreToZero()
		{
			var hud = new HudUi(root.transform, camera);
			hud.SetVisible(true);
			Text label = DxLabel(hud);

			hud.ApplyScore(Score(2500, 3000));
			hud.TickHud(0.5f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(600));
			Assert.That(hud.IsScoreRolling, Is.True);

			// A retry/reload feeds the HUD an empty snapshot: the old run's score must not drain visibly.
			hud.ApplyScore(default(ScoreSnapshot));
			Assert.That(hud.TargetDxScore, Is.EqualTo(0));
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(0));
			Assert.That(hud.IsScoreRolling, Is.False);
			Assert.That(label.text, Is.EqualTo("DX 0 / 0"));

			hud.ApplyScore(Score(900, 3000));
			hud.TickHud(5f);
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(900));

			hud.Reset("Song", "Master", "13");
			Assert.That(hud.DisplayedDxScore, Is.EqualTo(0));
			Assert.That(hud.TargetDxScore, Is.EqualTo(0));
			Assert.That(hud.IsScoreRolling, Is.False);
			Assert.That(label.text, Is.EqualTo("DX 0 / 0"));
		}

		[Test]
		public void DxScoreRollIsFrameRateIndependentAndNeverOvershoots()
		{
			var coarse = new HudUi(root.transform, camera);
			var fine = new HudUi(root.transform, camera);
			coarse.SetVisible(true);
			fine.SetVisible(true);
			coarse.ApplyScore(Score(3000, 3000));
			fine.ApplyScore(Score(3000, 3000));

			// Half a second of roll is 600 points no matter how the frames are sliced.
			coarse.TickHud(0.5f);
			for (int i = 0; i < 10; i++)
				fine.TickHud(0.05f);
			Assert.That(coarse.DisplayedDxScore, Is.EqualTo(600));
			Assert.That(fine.DisplayedDxScore, Is.EqualTo(600));

			int previous = fine.DisplayedDxScore;
			for (int i = 0; i < 300; i++)
			{
				fine.TickHud(1f / 60f);
				int current = fine.DisplayedDxScore;
				Assert.That(current, Is.GreaterThanOrEqualTo(previous), "the roll never moves backwards");
				Assert.That(current, Is.LessThanOrEqualTo(3000), "the roll never passes its target");
				previous = current;
			}

			Assert.That(fine.DisplayedDxScore, Is.EqualTo(3000));
			Assert.That(fine.IsScoreRolling, Is.False);
			Assert.That(DxLabel(fine).text,
				Is.EqualTo("DX 3000 / 3000 " + GradePalette.FormatDxStars(5)));
		}

		// ---------------------------------------------------------------- cabinet dock easing

		[Test]
		public void DockCurveStartsAndEndsExactlyAndOvershootsWithinFivePercent()
		{
			Assert.That(BoardCalibration.EaseOutBack(0f), Is.EqualTo(0f),
				"an unstarted dock sits exactly on its start pose");
			Assert.That(BoardCalibration.EaseOutBack(1f), Is.EqualTo(1f),
				"a finished dock sits exactly on its target pose");
			Assert.That(BoardCalibration.EaseOutBack(-2f), Is.EqualTo(0f));
			Assert.That(BoardCalibration.EaseOutBack(2f), Is.EqualTo(1f));

			float peak = float.MinValue;
			float peakAt = 0f;
			float lowest = float.MaxValue;
			const int samples = 1000;
			for (int i = 0; i <= samples; i++)
			{
				float t = i / (float)samples;
				float eased = BoardCalibration.EaseOutBack(t);
				lowest = Mathf.Min(lowest, eased);
				if (eased > peak)
				{
					peak = eased;
					peakAt = t;
				}
			}

			Assert.That(lowest, Is.GreaterThanOrEqualTo(0f), "the dock never travels behind its start");
			Assert.That(peak, Is.GreaterThan(1f), "the cabinet glides past home for the official settle");
			Assert.That(peak, Is.LessThanOrEqualTo(1f + BoardCalibration.DockOvershootLimit),
				"overshoot stays under the 5% safety ceiling");
			Assert.That(peak - 1f, Is.EqualTo(BoardCalibration.DockOvershoot).Within(0.005f),
				"the overshoot knob is the advertised ~3%");
			Assert.That(peakAt, Is.GreaterThan(0.05f).And.LessThan(0.95f),
				"the peak is mid-travel, never at an endpoint");
		}

		[Test]
		public void AnimatedRecenterDocksExactlyOnTheTargetPoseAndKeepsTravelingSemantics()
		{
			var board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			board.position = new Vector3(-1.5f, 0.2f, -0.4f);
			board.rotation = Quaternion.Euler(10f, -25f, 5f);

			var targetBoard = new GameObject("TargetBoard").transform;
			targetBoard.SetParent(root.transform, false);

			camera.transform.position = new Vector3(0.4f, 1.6f, -0.8f);
			camera.transform.rotation = Quaternion.Euler(0f, 28f, 0f);

			var settings = new AstroDXSettings
			{
				BoardRadius = 0.32f,
				BoardDistance = 0.8f,
				BoardVerticalOffset = -0.45f,
				BoardTiltDegrees = 20f,
				DisplayMode = 0
			};

			var calibration = new BoardCalibration();
			calibration.Configure(board, root.transform, camera, settings);
			var expected = new BoardCalibration();
			expected.Configure(targetBoard, root.transform, camera, settings);
			expected.Recenter(animate: false);

			Vector3 start = board.position;
			calibration.Recenter(animate: true, travelSeconds: 0.4f);
			Assert.That(calibration.IsTraveling, Is.True, "an animated recenter is in flight from the first frame");

			calibration.Tick(0.1f);
			Assert.That(calibration.IsTraveling, Is.True,
				"the board is still in flight while the travel clock is filling");
			float total = Vector3.Distance(start, targetBoard.position);
			float travelled = Vector3.Distance(start, board.position);
			Assert.That(travelled, Is.GreaterThan(0f).And.LessThan(total),
				"the board glides toward home instead of teleporting");

			calibration.Tick(0.4f);
			Assert.That(calibration.IsTraveling, Is.False,
				"the travel ends exactly when its clock fills");
			Assert.That(Vector3.Distance(board.position, targetBoard.position), Is.EqualTo(0f).Within(1e-6f),
				"the dock lands exactly on the computed pose");
			Assert.That(Quaternion.Angle(board.rotation, targetBoard.rotation), Is.LessThan(1e-4f),
				"the dock lands exactly on the computed rotation");
			Assert.That(board.localScale.x, Is.EqualTo(0.32f).Within(1e-5f));

			Vector3 landed = board.position;
			calibration.Tick(0.25f);
			calibration.Tick(10f);
			Assert.That(Vector3.Distance(board.position, landed), Is.EqualTo(0f),
				"a landed dock holds the target pose on later frames");
			Assert.That(calibration.IsTraveling, Is.False);
		}

		[Test]
		public void CancelTravelFreezesTheDockMidOvershootWithoutAJump()
		{
			var board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			board.position = new Vector3(-1.5f, 0.2f, -0.4f);
			board.rotation = Quaternion.Euler(10f, -25f, 5f);

			var targetBoard = new GameObject("TargetBoard").transform;
			targetBoard.SetParent(root.transform, false);

			camera.transform.position = new Vector3(0.4f, 1.6f, -0.8f);
			camera.transform.rotation = Quaternion.Euler(0f, 28f, 0f);

			var settings = new AstroDXSettings
			{
				BoardRadius = 0.32f,
				BoardDistance = 0.8f,
				BoardVerticalOffset = -0.45f,
				BoardTiltDegrees = 20f,
				DisplayMode = 0
			};

			var calibration = new BoardCalibration();
			calibration.Configure(board, root.transform, camera, settings);
			var expected = new BoardCalibration();
			expected.Configure(targetBoard, root.transform, camera, settings);
			expected.Recenter(animate: false);

			calibration.Recenter(animate: true, travelSeconds: 0.4f);
			// 67.5% of the travel is just past the ease-out-back peak: the board is ahead of home.
			calibration.Tick(0.27f);
			Assert.That(calibration.IsTraveling, Is.True);
			Assert.That(Vector3.Distance(board.position, expected.Board.position), Is.GreaterThan(0f),
				"the sampled pose is the overshoot, not the resting pose");

			Vector3 frozen = board.position;
			Quaternion frozenRotation = board.rotation;
			calibration.CancelTravel();

			Assert.That(calibration.IsTraveling, Is.False, "the grab takes ownership of the travel");
			Assert.That(Vector3.Distance(board.position, frozen), Is.EqualTo(0f),
				"cancelling freezes the pose where it is; it does not snap home");
			Assert.That(Quaternion.Angle(board.rotation, frozenRotation), Is.LessThan(1e-6f));

			calibration.Tick(1f);
			Assert.That(Vector3.Distance(board.position, frozen), Is.EqualTo(0f),
				"no travel remains to fight the grab");
			Assert.That(Quaternion.Angle(board.rotation, frozenRotation), Is.LessThan(1e-6f));
		}
	}
}
