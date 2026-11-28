using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for controller ray UI focus/trigger clicking (<see cref="MenuTouchRouter.ProcessRay"/>)
	///     and thumbstick locomotion (<see cref="XrJoystickLocomotion"/>).
	/// </summary>
	public sealed class ControllerRayAndLocomotionTests
	{
		GameObject root;
		Transform trackingRoot;
		Camera camera;
		Canvas canvas;
		MenuTouchRouter router;
		Button first;
		Button second;
		int firstClicks;
		int secondClicks;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Controller ray and locomotion tests");
			trackingRoot = new GameObject("TrackingRoot").transform;
			trackingRoot.SetParent(root.transform, false);

			firstClicks = secondClicks = 0;
			var eventSystem = new GameObject("Events", typeof(EventSystem)).GetComponent<EventSystem>();
			eventSystem.transform.SetParent(root.transform);
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(trackingRoot, false);
			camera.transform.localPosition = new Vector3(0f, 1.6f, 0f);
			camera.nearClipPlane = 0.01f;

			var canvasObject = new GameObject("Menu", typeof(RectTransform), typeof(Canvas));
			canvasObject.transform.SetParent(root.transform);
			canvas = canvasObject.GetComponent<Canvas>();
			canvas.renderMode = RenderMode.WorldSpace;
			canvas.worldCamera = camera;
			canvas.transform.position = new Vector3(0f, 1.4f, 1.5f);
			canvas.transform.localScale = Vector3.one * 0.001f;
			((RectTransform)canvas.transform).sizeDelta = new Vector2(800f, 600f);

			first = UiBuilder.CreateButton(canvas.transform, "First", "First", new Vector2(200f, 80f), new Vector2(-180f, 100f), () => firstClicks++);
			second = UiBuilder.CreateButton(canvas.transform, "Second", "Second", new Vector2(200f, 80f), new Vector2(180f, -100f), () => secondClicks++);
			Canvas.ForceUpdateCanvases();
			camera.Render();
			router = new MenuTouchRouter(eventSystem, camera, new[] { canvas }, trackingRoot);
		}

		[TearDown]
		public void TearDown()
		{
			router?.Dispose();
			Object.DestroyImmediate(root);
		}

		void AimAt(Button button, bool triggerDown, int rayId = 0)
		{
			Vector3 origin = new Vector3(0f, 1.2f, 0.2f);
			Vector3 dir = (button.transform.position - origin).normalized;
			router.ProcessRay(rayId, origin, dir, triggerDown, true);
		}

		[Test]
		public void ControllerRayFocusesAndClicksButtonOnTriggerRelease()
		{
			AimAt(first, triggerDown: false);
			AimAt(first, triggerDown: true);
			Assert.That(firstClicks, Is.Zero);
			AimAt(first, triggerDown: false);
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void RayDrawsLineAndFocusReticleWhenHittingPanelAndHidesReticleOnMiss()
		{
			AimAt(first, triggerDown: false);
			Transform rayVisual = trackingRoot.Find("MenuRay0");
			Assert.That(rayVisual, Is.Not.Null);
			Assert.That(rayVisual.gameObject.activeSelf, Is.True);

			var dot = rayVisual.Find("FocusDot").GetComponent<SpriteRenderer>();
			var ring = rayVisual.Find("FocusRing").GetComponent<SpriteRenderer>();
			Assert.That(dot.enabled, Is.True);
			Assert.That(ring.enabled, Is.True);

			// Aiming away from every canvas keeps the ray beam visible but hides the focus reticle.
			router.ProcessRay(0, new Vector3(0f, 1.2f, 0.2f), Vector3.left, false, true);
			Assert.That(rayVisual.gameObject.activeSelf, Is.True);
			Assert.That(dot.enabled, Is.False);
			Assert.That(ring.enabled, Is.False);
		}

		[Test]
		public void MovingRayOffButtonBeforeTriggerReleaseCancelsClick()
		{
			AimAt(first, triggerDown: false);
			AimAt(first, triggerDown: true);
			AimAt(second, triggerDown: true);
			AimAt(second, triggerDown: false);
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void HoldingTriggerBeforeAimingCannotPhantomClick()
		{
			router.ProcessRay(0, new Vector3(0f, 1.2f, 0.2f), Vector3.left, triggerDown: true, tracked: true);
			AimAt(first, triggerDown: true);
			AimAt(first, triggerDown: false);
			Assert.That(firstClicks, Is.Zero);

			// Next clean trigger pull clicks normally.
			AimAt(first, triggerDown: true);
			AimAt(first, triggerDown: false);
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void TrackingLossMidTriggerCancelsWithoutClicking()
		{
			AimAt(first, triggerDown: false);
			AimAt(first, triggerDown: true);
			router.ProcessRay(0, default, Vector3.forward, triggerDown: false, tracked: false);
			AimAt(first, triggerDown: true);
			AimAt(first, triggerDown: false);
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void LeftThumbstickMovesTrackingRootAlongCameraHorizontalAxes()
		{
			var locomotion = new XrJoystickLocomotion();
			locomotion.Apply(trackingRoot, camera, new Vector2(0f, 1f), true, Vector2.zero, true, 1f);
			Assert.That(trackingRoot.position.z, Is.EqualTo(XrJoystickLocomotion.DefaultMoveSpeed).Within(0.01f));
			Assert.That(trackingRoot.position.x, Is.EqualTo(0f).Within(0.001f));
			Assert.That(trackingRoot.position.y, Is.EqualTo(0f).Within(0.001f));

			locomotion.Apply(trackingRoot, camera, new Vector2(1f, 0f), true, Vector2.zero, true, 0.5f);
			Assert.That(trackingRoot.position.x, Is.EqualTo(XrJoystickLocomotion.DefaultMoveSpeed * 0.5f).Within(0.01f));
		}

		[Test]
		public void RightThumbstickTurnsAroundCameraWorldPositionAndAdjustsHeight()
		{
			var locomotion = new XrJoystickLocomotion();
			camera.transform.localPosition = new Vector3(0.4f, 1.6f, -0.3f);
			Vector3 camBefore = camera.transform.position;

			locomotion.Apply(trackingRoot, camera, Vector2.zero, true, new Vector2(1f, 0f), true, 1f);
			Assert.That(camera.transform.position.x, Is.EqualTo(camBefore.x).Within(0.001f));
			Assert.That(camera.transform.position.z, Is.EqualTo(camBefore.z).Within(0.001f));
			Assert.That(trackingRoot.eulerAngles.y, Is.EqualTo(XrJoystickLocomotion.DefaultTurnSpeedDegrees).Within(0.1f));

			locomotion.Apply(trackingRoot, camera, Vector2.zero, true, new Vector2(0f, 1f), true, 1f);
			Assert.That(trackingRoot.position.y, Is.EqualTo(XrJoystickLocomotion.DefaultVerticalSpeed).Within(0.01f));

			// Clamped at DefaultMaxVerticalOffset.
			locomotion.Apply(trackingRoot, camera, Vector2.zero, true, new Vector2(0f, 1f), true, 10f);
			Assert.That(trackingRoot.position.y, Is.EqualTo(XrJoystickLocomotion.DefaultMaxVerticalOffset).Within(0.001f));
		}

		[Test]
		public void SingleRightControllerDrivesHorizontalMovementWhenLeftIsAbsent()
		{
			var locomotion = new XrJoystickLocomotion();
			locomotion.Apply(trackingRoot, camera, Vector2.zero, false, new Vector2(0f, 1f), true, 1f);
			Assert.That(trackingRoot.position.z, Is.EqualTo(XrJoystickLocomotion.DefaultMoveSpeed).Within(0.01f));
		}

		[Test]
		public void ThumbstickDeadzoneIgnoresMinorDrift()
		{
			var locomotion = new XrJoystickLocomotion();
			locomotion.Apply(trackingRoot, camera, new Vector2(0.10f, -0.10f), true, new Vector2(0.12f, 0.05f), true, 1f);
			Assert.That(trackingRoot.position, Is.EqualTo(Vector3.zero));
			Assert.That(trackingRoot.rotation, Is.EqualTo(Quaternion.identity));
		}

		[Test]
		public void ControllerAutoHybridSuppressesPassiveRayNearBoardAndAllowsFarRay()
		{
			Assert.That(XrControllerTouchSource.ShouldEmitRayGameplayContact(
				ControllerPlayMode.AutoHybrid, gameplayRaySweepEnabled: true, playHitDown: false, tipDistanceToBoardPlane: 0.10f), Is.False);
			Assert.That(XrControllerTouchSource.ShouldEmitRayGameplayContact(
				ControllerPlayMode.AutoHybrid, gameplayRaySweepEnabled: true, playHitDown: false, tipDistanceToBoardPlane: -0.40f), Is.True);
			Assert.That(XrControllerTouchSource.ShouldEmitRayGameplayContact(
				ControllerPlayMode.AutoHybrid, gameplayRaySweepEnabled: true, playHitDown: true, tipDistanceToBoardPlane: 0.05f), Is.True);
			Assert.That(XrControllerTouchSource.ShouldEmitRayGameplayContact(
				ControllerPlayMode.PhysicalOnly, gameplayRaySweepEnabled: true, playHitDown: true, tipDistanceToBoardPlane: 0.50f), Is.False);
			Assert.That(XrControllerTouchSource.ShouldEmitRayGameplayContact(
				ControllerPlayMode.RayTrigger, gameplayRaySweepEnabled: true, playHitDown: false, tipDistanceToBoardPlane: 0.50f), Is.False);
		}

		[Test]
		public void SnapTurnRotatesByFixedAngleAndRequiresStickReset()
		{
			var locomotion = new XrJoystickLocomotion { SnapTurnEnabled = true, SnapTurnDegrees = 30f };
			locomotion.Apply(trackingRoot, camera, Vector2.zero, true, new Vector2(0.9f, 0f), true, 0.016f);
			Assert.That(trackingRoot.eulerAngles.y, Is.EqualTo(30f).Within(0.1f));

			// Holding the stick keeps yaw fixed without repeating until reset near center.
			locomotion.Apply(trackingRoot, camera, Vector2.zero, true, new Vector2(0.9f, 0f), true, 0.016f);
			Assert.That(trackingRoot.eulerAngles.y, Is.EqualTo(30f).Within(0.1f));

			locomotion.Apply(trackingRoot, camera, Vector2.zero, true, Vector2.zero, true, 0.016f);
			locomotion.Apply(trackingRoot, camera, Vector2.zero, true, new Vector2(0.9f, 0f), true, 0.016f);
			Assert.That(trackingRoot.eulerAngles.y, Is.EqualTo(60f).Within(0.1f));
		}

		[Test]
		public void CabinetGrabWorksAtEyeLevelNegativeBoardHeightWithoutSnappingUpward()
		{
			Transform board = new GameObject("EyeLevelBoard").transform;
			board.SetParent(root.transform, false);
			board.position = new Vector3(0f, -0.45f, 0.80f);
			board.rotation = Quaternion.identity;

			var grab = new CabinetGrabController();
			Vector3 handOrigin = new Vector3(0.20f, -0.15f, 0.30f);
			Vector3 handForward = Vector3.forward;

			grab.BeginGrab(UnityEngine.XR.XRNode.RightHand, board, handOrigin, handForward);
			Assert.That(grab.IsGrabbing, Is.True);

			// Neutral step keeps eye-level board near -0.45m (must never snap up to >= 0.45m).
			grab.StepGrab(board, handOrigin, handForward, Vector2.zero, 0.016f);
			Assert.That(board.position.y, Is.EqualTo(-0.45f).Within(0.01f));

			// Lowering the controller lowers the cabinet smoothly below -0.45m.
			grab.StepGrab(board, handOrigin + Vector3.down * 0.15f, handForward, Vector2.zero, 0.016f);
			Assert.That(board.position.y, Is.LessThan(-0.55f));

			// Pushing thumbstick Y adjusts distance and stick X rotates cabinet yaw.
			float prevZ = board.position.z;
			grab.StepGrab(board, handOrigin + Vector3.down * 0.15f, handForward, new Vector2(0f, 1f), 0.25f);
			Assert.That(board.position.z, Is.GreaterThan(prevZ + 0.15f));

			grab.StepGrab(board, handOrigin + Vector3.down * 0.15f, handForward, new Vector2(1f, 0f), 0.5f);
			Assert.That(board.eulerAngles.y, Is.EqualTo(45f).Within(0.5f));
		}

		[Test]
		public void CabinetGrabDampsMicroTremorWhileTrackingLargeMotion()
		{
			Transform board = new GameObject("DampedBoard").transform;
			board.SetParent(root.transform, false);
			board.position = new Vector3(0f, -0.45f, 0.80f);
			board.rotation = Quaternion.identity;

			var grab = new CabinetGrabController();
			Vector3 handOrigin = new Vector3(0f, -0.15f, 0.30f);
			grab.BeginGrab(UnityEngine.XR.XRNode.RightHand, board, handOrigin, Vector3.forward);

			// 1mm tremor step at 90Hz should be strongly damped (< 35% of raw delta).
			grab.StepGrab(board, handOrigin + new Vector3(0.001f, 0f, 0f), Vector3.forward, Vector2.zero, 1f / 90f);
			Assert.That(board.position.x, Is.GreaterThan(0f).And.LessThan(0.00035f));

			// Deliberate 10cm motion tracks rapidly (> 45% in one 11ms frame).
			grab.StepGrab(board, handOrigin + new Vector3(0.10f, 0f, 0f), Vector3.forward, Vector2.zero, 1f / 90f);
			Assert.That(board.position.x, Is.GreaterThan(0.045f));
		}

		[Test]
		public void SongClockInterpolatesSmoothlyAcrossSteppedAndroidDspChunks()
		{
			var audioGo = new GameObject("ClockAudio");
			audioGo.transform.SetParent(root.transform, false);
			var source = audioGo.AddComponent<AudioSource>();
			var clip = AudioClip.Create("Silence", 44100, 1, 44100, false);

			var clock = new SongClock();
			clock.BindSource(source);
			clock.Start(clip, 0.0);

			double real = 100.0;
			double rawDsp = 10.0;
			clock.Step(rawDsp, real);
			double startChartTime = clock.ChartTime;
			double prev = startChartTime;

			// Simulate ~21.3ms stepped Android DSP callbacks across 90Hz frames (~11.1ms real steps).
			for (int frame = 1; frame <= 20; frame++)
			{
				real += 1.0 / 90.0;
				if ((frame & 1) == 0)
					rawDsp += 2.0 / 90.0;
				clock.Step(rawDsp, real);
				double current = clock.ChartTime;
				Assert.That(current, Is.GreaterThan(prev), "ChartTime must advance smoothly even when raw DSP holds flat.");
				prev = current;
			}

			double expectedElapsed = 20.0 / 90.0;
			Assert.That(prev - startChartTime, Is.EqualTo(expectedElapsed).Within(0.005));

			Object.DestroyImmediate(clip);
		}
	}
}
