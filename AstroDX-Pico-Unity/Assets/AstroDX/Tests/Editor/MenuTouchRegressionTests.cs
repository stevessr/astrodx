using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Direct-touch router regressions. A control confirms on a double tap: two fingertip contacts
	///     on it inside <see cref="MenuTouchRouter.DoubleTapSeconds"/> (the same finger twice, or two
	///     fingers once each). A resting finger never clicks; controls marked <see cref="MenuInstantClick"/>
	///     (pause) act on the first contact. Tracking loss, hidden panels and missing sources cancel the
	///     pending first tap without a click.
	/// </summary>
	public sealed class MenuTouchRegressionTests
	{
		GameObject root;
		Camera camera;
		Canvas canvas;
		Transform visualParent;
		MenuTouchRouter router;
		Button first;
		Button second;
		Button instant;
		int firstClicks;
		int secondClicks;
		int instantClicks;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Menu touch regression");
			firstClicks = secondClicks = instantClicks = 0;
			var eventSystem = new GameObject("Events", typeof(EventSystem)).GetComponent<EventSystem>();
			eventSystem.transform.SetParent(root.transform);
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(root.transform);
			camera.nearClipPlane = 0.01f;
			var canvasObject = new GameObject("Menu", typeof(RectTransform), typeof(Canvas));
			canvasObject.transform.SetParent(root.transform);
			canvas = canvasObject.GetComponent<Canvas>();
			canvas.renderMode = RenderMode.WorldSpace;
			canvas.worldCamera = camera;
			canvas.transform.position = new Vector3(0, 0, 2);
			canvas.transform.localScale = Vector3.one * 0.001f;
			((RectTransform)canvas.transform).sizeDelta = new Vector2(800, 600);
			first = UiBuilder.CreateButton(canvas.transform, "Off-center first", "First", new Vector2(200, 80), new Vector2(-180, 100), () => firstClicks++);
			second = UiBuilder.CreateButton(canvas.transform, "Second", "Second", new Vector2(200, 80), new Vector2(180, -100), () => secondClicks++);
			instant = UiBuilder.CreateButton(canvas.transform, "PauseButton", "Pause", new Vector2(200, 80), new Vector2(0, 0), () => instantClicks++);
			instant.gameObject.AddComponent<MenuInstantClick>();
			visualParent = new GameObject("Touch visuals").transform;
			visualParent.SetParent(root.transform, false);
			Canvas.ForceUpdateCanvases();
			camera.Render();
			router = new MenuTouchRouter(eventSystem, camera, new[] { canvas }, visualParent);
		}

		[TearDown]
		public void TearDown()
		{
			router?.Dispose();
			Object.DestroyImmediate(root);
		}

		/// <summary>A world point hovering <paramref name="depth"/> metres in front of a button's centre.</summary>
		static Vector3 At(Button button, float depth) => button.transform.position - Vector3.forward * depth;

		/// <summary>Far away from every panel, which re-arms the touch point.</summary>
		Vector3 Away() => new Vector3(0f, -3f, 0f);

		/// <summary>A finger lifted off a button: still over it horizontally, but past the release band.</summary>
		static Vector3 Lift(Button button) => At(button, 0.12f);

		void Touch(int id, Vector3 point) => router.Process(id, point, true);

		/// <summary>One complete tap: touch a control and lift off it again.</summary>
		void Tap(int id, Button button)
		{
			Touch(id, At(button, 0.005f));
			Touch(id, Lift(button));
		}

		/// <summary>Two taps in quick succession, the gesture a menu control now requires.</summary>
		void DoubleTap(int id, Button button)
		{
			Touch(id, Away());
			Tap(id, button);
			router.Tick(router.DoubleTapSeconds * 0.25f);
			Touch(id, At(button, 0.005f));
			Touch(id, Lift(button));
		}

		[Test]
		public void TiltedConsoleAcceptsControllerRayAndFingerOnItsOwnPlane()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.Root.position = new Vector3(0f, 0f, 2f);
			menu.ShowPanel(UiPanel.Library);
			menu.SetSpatialMenu(true);
			menu.TickMenuAnimations(1f);
			var button = menu.ConsoleCanvas.transform.Find("Navigation/QuickSettings");
			int clicks = 0;
			menu.SettingsRequested = () => clicks++;
			Canvas.ForceUpdateCanvases();
			camera.Render();
			using var spatialRouter = new MenuTouchRouter(EventSystem.current, camera,
				new[] { menu.Canvas, menu.ConsoleCanvas }, visualParent) { DoubleTapToClick = false };

			Vector3 center = button.position;
			Vector3 normal = button.forward;
			Vector3 start = center - normal * 0.5f;
			spatialRouter.ProcessRay(0, start, normal, false, true);
			spatialRouter.ProcessRay(0, start, normal, true, true);
			spatialRouter.ProcessRay(0, start, normal, false, true);
			Assert.That(clicks, Is.EqualTo(1), "controller ray clicks the tilted canvas itself");

			spatialRouter.Process(0, center - normal * 0.12f, true);
			spatialRouter.Process(0, center - normal * 0.005f, true);
			spatialRouter.Process(0, center - normal * 0.12f, true);
			Assert.That(clicks, Is.EqualTo(2), "fingertip depth is measured from the angled plane");
		}

		[Test]
		public void OneTapDoesNotClick()
		{
			Touch(2, Away());
			Tap(2, first);
			router.Tick(router.DoubleTapSeconds + 0.1f);

			Assert.That(firstClicks, Is.Zero, "a single fingertip contact is only the first half of a double tap");
			Assert.That(secondClicks, Is.Zero);
			Assert.That(instantClicks, Is.Zero);
		}

		[Test]
		public void TwoTapsWithinTheWindowClickOnce()
		{
			Touch(2, Away());
			Tap(2, first);
			router.Tick(0.1f);
			Touch(2, At(first, 0.005f)); // second contact confirms

			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.Zero);

			// Keeping the second contact down must not repeat the click.
			router.Tick(1f);
			Touch(2, At(first, 0.005f));
			Assert.That(firstClicks, Is.EqualTo(1));

			// A later single tap starts a fresh pair instead of reusing the old one.
			Touch(2, Lift(first));
			router.Tick(1f);
			Tap(2, first);
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void SecondTapAfterTheWindowDoesNotClick()
		{
			Touch(2, Away());
			Tap(2, first);
			router.Tick(router.DoubleTapSeconds + 0.05f);
			Touch(2, At(first, 0.005f));

			Assert.That(firstClicks, Is.Zero, "the first tap expired before the second one landed");
		}

		[Test]
		public void TwoFingersTouchingTheSameButtonClickOnce()
		{
			Touch(0, Away());
			Touch(1, Away());
			Touch(0, At(first, 0.005f));
			Touch(1, At(first, 0.005f));

			Assert.That(firstClicks, Is.EqualTo(1), "two fingertips poking the same control are a double tap");

			// Holding both contacts must not repeat it.
			router.Tick(1f);
			Touch(0, At(first, 0.005f));
			Touch(1, At(first, 0.005f));
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void TwoFingertipsFromDifferentHandsClickOnce()
		{
			Touch(1, Away());
			Touch(13, Away());
			Touch(1, At(first, 0.005f));
			Touch(13, At(first, 0.005f));
			Assert.That(firstClicks, Is.EqualTo(1), "two fingertips on the same control are a double tap");
		}

		[Test]
		public void ExtraHandJointsCannotPairIntoATap()
		{
			// Palm/wrist/finger-root joints share the panel contact but are not deliberate touch
			// points; two of them must not turn a single palm touch into a double tap.
			Touch(5, Away());
			Touch(6, Away());
			Touch(5, At(first, 0.005f));
			Touch(6, At(first, 0.005f));
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void TwoFingersOnDifferentButtonsEachNeedTheirSecondTouch()
		{
			Touch(0, Away());
			Touch(1, Away());
			Touch(0, At(first, 0.005f));
			Touch(1, At(second, 0.005f));
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);

			Touch(0, Lift(first));
			Touch(1, Lift(second));
			router.Tick(0.05f);
			Touch(0, At(first, 0.005f));
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.Zero);
			Touch(1, At(second, 0.005f));
			Assert.That(secondClicks, Is.EqualTo(1));
		}

		[Test]
		public void RestingAFingerOnAControlNeverClicks()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.005f));
			for (int i = 0; i < 20; i++)
				router.Tick(router.DoubleTapSeconds * 0.3f);
			Assert.That(firstClicks, Is.Zero, "a held fingertip must never turn into a click");

			Touch(2, Lift(first));
			router.Tick(router.DoubleTapSeconds + 0.05f);
			Touch(2, At(first, 0.005f));
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void PauseStyleControlsActOnContactWithoutTheDoubleTap()
		{
			Touch(4, Away());
			Touch(4, At(instant, 0.005f));
			Assert.That(instantClicks, Is.EqualTo(1), "pause must fire on touch, not after a second tap");

			// Keeping the finger down must not repeat the click.
			router.Tick(1f);
			Touch(4, At(instant, 0.005f));
			Assert.That(instantClicks, Is.EqualTo(1));

			// Lifting and touching again pauses again.
			Touch(4, Lift(instant));
			Touch(4, At(instant, 0.005f));
			Assert.That(instantClicks, Is.EqualTo(2));
		}

		[Test]
		public void TouchingThePanelOutsideAnyControlDoesNothing()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.02f) + new Vector3(2f, 0f, 0f)); // near the plane but far outside the panel
			Touch(2, new Vector3(0f, 0f, 1.995f));                // on the panel between the buttons
			router.Tick(router.DoubleTapSeconds * 2f);
			Touch(2, Away());
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void SlidingOntoAControlDoesNotCountAsATap()
		{
			Touch(0, Away());
			Touch(0, new Vector3(0f, 0f, 1.995f)); // land on the panel between the buttons
			Touch(0, At(first, 0.005f));           // slide onto the control without lifting
			router.Tick(router.DoubleTapSeconds * 0.25f);
			Touch(0, At(first, 0.005f));
			Assert.That(firstClicks, Is.Zero, "a slide is not a touch-down on the control");
		}

		[Test]
		public void FingerBeyondThePressBandNeverCounts()
		{
			Touch(1, Away());
			Touch(1, At(first, 0.10f));
			router.Tick(router.DoubleTapSeconds * 2f);
			Touch(1, Away());
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void TrackingLossCancelsThePendingFirstTap()
		{
			Touch(0, Away());
			Tap(0, first);
			router.Process(0, default, false); // tracking lost between the taps
			router.Tick(0.05f);
			Touch(0, At(first, 0.005f));
			Assert.That(firstClicks, Is.Zero, "a half-finished double tap must not survive tracking loss");
		}

		[Test]
		public void MissingSourceCancelsThePendingFirstTap()
		{
			Touch(3, Away());
			Tap(3, first);
			router.BeginFrame();
			router.EndFrame(); // the source reported no point this frame
			router.Tick(0.05f);
			Touch(3, At(first, 0.005f));
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void DisablingPanelDuringTouchPreventsClickAfterItReturns()
		{
			Touch(1, Away());
			Tap(1, first);
			canvas.gameObject.SetActive(false);
			Touch(1, At(first, 0.005f));
			router.Tick(router.DoubleTapSeconds * 2f);
			canvas.gameObject.SetActive(true);
			Canvas.ForceUpdateCanvases();
			Touch(1, Away());
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void DisabledButtonAndCanvasGroupCannotBeSelected()
		{
			first.interactable = false;
			DoubleTap(2, first);
			Assert.That(firstClicks, Is.Zero);

			first.interactable = true;
			var group = canvas.gameObject.AddComponent<CanvasGroup>();
			group.blocksRaycasts = false;
			DoubleTap(2, first);
			Assert.That(firstClicks, Is.Zero);

			group.blocksRaycasts = true;
			group.interactable = false;
			DoubleTap(2, first);
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void IndependentFingersDoubleTapIndependentButtons()
		{
			Touch(0, Away());
			Touch(3, Away());
			Tap(0, first);
			Tap(3, second);
			router.Tick(0.05f);
			Touch(0, At(first, 0.005f));
			Touch(3, At(second, 0.005f));
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.EqualTo(1));
		}

		[Test]
		public void SensitivityTightensTheDoubleTapWindow()
		{
			router.DoubleTapSeconds = 0.20f;
			Touch(2, Away());
			Tap(2, first);
			router.Tick(0.25f);
			Touch(2, At(first, 0.005f));
			Assert.That(firstClicks, Is.Zero, "the first tap is already outside the tightened window");
		}

		[Test]
		public void TapPulsesShowTheFirstContactAndTheConfirmation()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.005f));
			Assert.That(router.ActiveTapPulseCount, Is.EqualTo(1), "the first tap shows the waiting ring");
			Touch(2, Lift(first));
			router.Tick(0.05f);
			Touch(2, At(first, 0.005f));
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(router.ActiveTapPulseCount, Is.EqualTo(1), "the confirmation replaces the waiting ring");
			router.Tick(0.25f);
			Assert.That(router.ActiveTapPulseCount, Is.Zero, "the confirmation ring expires");
		}

		[Test]
		public void PushingSlightlyPastTheVirtualPanelStillCounts()
		{
			Touch(0, Away());
			Tap(0, first);
			router.Tick(0.05f);
			Touch(0, At(first, -0.025f)); // the fingertip naturally overshoots behind the panel
			Assert.That(firstClicks, Is.EqualTo(1));
		}
	}
}
