using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Direct-touch router regressions. A fingertip resting on a control shows the rotating loader
	///     and clicks once a full revolution completes; controls marked <see cref="MenuInstantClick"/>
	///     (the pause button) act on contact. Tracking loss, panel disable and missing sources never
	///     phantom-click.
	/// </summary>
	public sealed class MenuTouchRegressionTests
	{
		GameObject root;
		Camera camera;
		Canvas canvas;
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
			Canvas.ForceUpdateCanvases();
			camera.Render();
			router = new MenuTouchRouter(eventSystem, camera, new[] { canvas }, null);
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

		/// <summary>Rest a fingertip on a control long enough for one loader revolution.</summary>
		void Spin(int id, Button button)
		{
			Touch(id, Away());
			Touch(id, At(button, 0.005f));
			router.Tick(router.SpinSeconds + 0.02f);
		}

		[Test]
		public void RestingAFingerForOneRevolutionClicksOnce()
		{
			Spin(2, first);
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.Zero);
			Assert.That(instantClicks, Is.Zero);
		}

		[Test]
		public void AShortTouchShowsTheLoaderButDoesNotClick()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.5f);
			Assert.That(firstClicks, Is.Zero, "half a revolution must not confirm");
			router.Tick(router.SpinSeconds * 0.6f);
			Assert.That(firstClicks, Is.EqualTo(1), "the second half completes the revolution");
		}

		[Test]
		public void PauseStyleControlsActOnContactWithoutTheLoader()
		{
			Touch(4, Away());
			Touch(4, At(instant, 0.005f));
			Assert.That(instantClicks, Is.EqualTo(1), "pause must fire on touch, not after a revolution");

			// Keeping the finger down must not repeat the click.
			router.Tick(router.SpinSeconds * 3f);
			Touch(4, At(instant, 0.005f));
			Assert.That(instantClicks, Is.EqualTo(1));

			// Lifting and touching again pauses again.
			Touch(4, Lift(instant));
			Touch(4, At(instant, 0.005f));
			Assert.That(instantClicks, Is.EqualTo(2));
		}

		[Test]
		public void TheLoaderDoesNotRepeatWhileTheFingerStaysDown()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.005f));
			for (int i = 0; i < 20; i++)
				router.Tick(router.SpinSeconds * 0.3f);
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void TouchingThePanelOutsideAnyControlDoesNothing()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.02f) + new Vector3(2f, 0f, 0f)); // near the plane but far outside the panel
			Touch(2, new Vector3(0f, 0f, 1.995f));                // on the panel between the buttons
			router.Tick(router.SpinSeconds * 2f);
			Touch(2, Away());
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void SlidingOffTheButtonResetsTheLoader()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.8f);
			Touch(0, new Vector3(0f, 0f, 1.995f)); // slid onto the panel between the buttons
			router.Tick(router.SpinSeconds * 2f);
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void FingerBeyondThePressBandNeverCharges()
		{
			Touch(1, Away());
			Touch(1, At(first, 0.10f));
			router.Tick(router.SpinSeconds * 2f);
			Touch(1, Away());
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void TrackingLossResetsTheLoader()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.7f);
			router.Process(0, default, false);
			Touch(0, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.7f);
			Assert.That(firstClicks, Is.Zero, "the interrupted revolution must start over");

			router.Tick(router.SpinSeconds * 0.5f);
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void MissingSourceCancelsTheCharge()
		{
			Touch(3, Away());
			Touch(3, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.9f);
			router.BeginFrame();
			router.EndFrame();
			router.Tick(router.SpinSeconds * 2f);
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void DisablingPanelDuringTouchPreventsClickAfterItReturns()
		{
			Touch(1, Away());
			Touch(1, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.9f);
			canvas.gameObject.SetActive(false);
			Touch(1, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 2f);
			canvas.gameObject.SetActive(true);
			Canvas.ForceUpdateCanvases();
			Touch(1, Away());
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void DisabledButtonAndCanvasGroupCannotBeSelected()
		{
			first.interactable = false;
			Spin(2, first);
			Assert.That(firstClicks, Is.Zero);

			first.interactable = true;
			var group = canvas.gameObject.AddComponent<CanvasGroup>();
			group.blocksRaycasts = false;
			Spin(2, first);
			Assert.That(firstClicks, Is.Zero);

			group.blocksRaycasts = true;
			group.interactable = false;
			Spin(2, first);
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void IndependentFingersChargeIndependentButtons()
		{
			Touch(0, Away());
			Touch(3, Away());
			Touch(0, At(first, 0.005f));
			Touch(3, At(second, 0.005f));
			router.Tick(router.SpinSeconds * 0.6f);
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);
			router.Tick(router.SpinSeconds * 0.5f);
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.EqualTo(1));
		}

		[Test]
		public void SensitivityChangesTheRevolutionTime()
		{
			router.SpinSeconds = router.SpinSeconds * 2f;
			Touch(2, Away());
			Touch(2, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.75f);
			Assert.That(firstClicks, Is.Zero, "a slower loader needs the whole revolution");
			router.Tick(router.SpinSeconds * 0.3f);
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void PushingSlightlyPastTheVirtualPanelKeepsCharging()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.5f);
			Touch(0, At(first, -0.025f)); // finger naturally overshoots 2.5cm behind the panel
			router.Tick(router.SpinSeconds * 0.6f);
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void PushingFarBehindThePanelCancelsTheCharge()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			router.Tick(router.SpinSeconds * 0.8f);
			Touch(0, At(first, -0.10f)); // pushed 10cm behind the panel
			router.Tick(router.SpinSeconds * 2f);
			Touch(0, At(first, -0.01f));
			Assert.That(firstClicks, Is.Zero);
		}
	}
}
