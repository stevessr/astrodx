using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Direct-touch router regressions: a tracked fingertip/controller point presses a control when
	///     it comes within the press band of the panel plane, clicks only when released over the pressed
	///     control, and never phantom-clicks across tracking loss, panel disable or missing sources.
	/// </summary>
	public sealed class MenuTouchRegressionTests
	{
		GameObject root;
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
			root = new GameObject("Menu touch regression");
			firstClicks = secondClicks = 0;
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

		void Click(int id, Button button)
		{
			Touch(id, Away());
			Touch(id, At(button, 0.005f));
			Touch(id, Lift(button));
		}

		[Test]
		public void TouchingAButtonClicksItOnceOnLift()
		{
			Click(2, first);
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void TouchingThePanelOutsideAnyControlDoesNothing()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.02f) + new Vector3(2f, 0f, 0f)); // near the plane but far outside the panel
			Touch(2, new Vector3(0f, 0f, 1.995f));                // on the panel between the two buttons
			Touch(2, Away());
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void HoldingWithoutLiftingDoesNotClickRepeatedly()
		{
			Touch(2, Away());
			Touch(2, At(first, 0.005f));
			for (int i = 0; i < 20; i++)
				Touch(2, At(first, 0.005f));
			Assert.That(firstClicks, Is.Zero);
			Touch(2, Lift(first));
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void SlidingOffTheButtonBeforeLiftingCancelsTheClick()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			Touch(0, new Vector3(0f, 0f, 1.995f)); // slid onto the panel between the buttons
			Touch(0, new Vector3(0f, 0f, 1.88f));  // lifted there, away from the pressed button
			Assert.That(firstClicks, Is.Zero);
			Assert.That(secondClicks, Is.Zero);
		}

		[Test]
		public void FingerBeyondThePressBandNeverPresses()
		{
			Touch(1, Away());
			Touch(1, At(first, 0.10f));
			Touch(1, Away());
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void PressHoldsUntilTheWiderReleaseBandIsLeft()
		{
			Touch(1, Away());
			Touch(1, At(first, 0.005f)); // pressed
			Touch(1, At(first, 0.030f)); // outside the press band but inside the release band
			Assert.That(firstClicks, Is.Zero);
			Touch(1, Lift(first));       // released over the same button
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void TrackingLossAndRetouchCannotClick()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			router.Process(0, default, false);
			Touch(0, At(first, 0.005f));
			Touch(0, Lift(first));
			Assert.That(firstClicks, Is.Zero);
			Touch(0, At(first, 0.005f));
			Touch(0, Lift(first));
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void MissingSourceCancelsThePressedFinger()
		{
			Touch(3, Away());
			Touch(3, At(first, 0.005f));
			router.BeginFrame();
			router.EndFrame();
			Touch(3, At(first, 0.005f));
			Touch(3, Away());
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void DisablingPanelDuringTouchPreventsClickAfterItReturns()
		{
			Touch(1, Away());
			Touch(1, At(first, 0.005f));
			canvas.gameObject.SetActive(false);
			Touch(1, At(first, 0.005f));
			canvas.gameObject.SetActive(true);
			Canvas.ForceUpdateCanvases();
			Touch(1, Away());
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void DisabledButtonAndCanvasGroupCannotBeSelected()
		{
			first.interactable = false;
			Click(2, first);
			Assert.That(firstClicks, Is.Zero);

			first.interactable = true;
			var group = canvas.gameObject.AddComponent<CanvasGroup>();
			group.blocksRaycasts = false;
			Click(2, first);
			Assert.That(firstClicks, Is.Zero);

			group.blocksRaycasts = true;
			group.interactable = false;
			Click(2, first);
			Assert.That(firstClicks, Is.Zero);
		}

		[Test]
		public void IndependentFingersPressIndependentButtons()
		{
			Touch(0, Away());
			Touch(3, Away());
			Touch(0, At(first, 0.005f));
			Touch(3, At(second, 0.005f));
			Touch(0, Lift(first));
			Assert.That(firstClicks, Is.EqualTo(1));
			Assert.That(secondClicks, Is.Zero);
			Touch(3, Lift(second));
			Assert.That(secondClicks, Is.EqualTo(1));
		}

		[Test]
		public void PushingSlightlyPastTheVirtualPanelAndPullingBackStillClicks()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			Touch(0, At(first, -0.025f)); // finger naturally overshoots 2.5cm behind the panel
			Assert.That(firstClicks, Is.Zero);
			Touch(0, Lift(first));
			Assert.That(firstClicks, Is.EqualTo(1));
		}

		[Test]
		public void PushingFarBehindThePanelCancelsAndRequiresFrontSideRearm()
		{
			Touch(0, Away());
			Touch(0, At(first, 0.005f));
			Touch(0, At(first, -0.10f)); // pushed 10cm behind the panel
			Touch(0, At(first, -0.01f)); // pulling back through the back side must not phantom-press
			Touch(0, Lift(first));
			Assert.That(firstClicks, Is.Zero);
		}
	}
}
