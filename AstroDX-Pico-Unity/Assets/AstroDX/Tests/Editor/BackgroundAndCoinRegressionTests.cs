using System.IO;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstroDX.Tests
{
	/// <summary>
	///     The centre coin mechanism, the 360° backdrop and the touch double-tap sensitivity are
	///     user-visible behaviour: the middle of the cabinet must draw a coin slot, a custom
	///     background must appear and disappear cleanly, and higher sensitivity must tighten the
	///     window between the two taps.
	/// </summary>
	public sealed class BackgroundAndCoinRegressionTests
	{
		GameObject _root;

		[TearDown]
		public void TearDown()
		{
			if (_root != null)
				Object.DestroyImmediate(_root);
		}

		[Test]
		public void CoinPickupSnapsThenPaysOnceOnTrackedRelease()
		{
			var pickup = new CoinPickup.Interaction();
			Vector3 box = Vector3.zero, inlet = Vector3.right;
			Assert.That(pickup.Step(true, false, box, box, inlet), Is.False);
			Assert.That(pickup.Step(true, true, box, box, inlet), Is.False);
			Assert.That(pickup.Held, Is.True);
			Assert.That(pickup.Step(true, true, inlet, box, inlet), Is.False);
			Assert.That(pickup.Snapped, Is.True);
			Assert.That(pickup.Step(true, false, inlet, box, inlet), Is.True);
			Assert.That(pickup.Step(true, false, inlet, box, inlet), Is.False);
		}

		[Test]
		public void CoinTrackingLossCannotPayOrRegrabWithoutOpening()
		{
			var pickup = new CoinPickup.Interaction();
			Vector3 box = Vector3.zero, inlet = Vector3.right;
			pickup.Step(true, true, box, box, inlet);
			pickup.Step(true, true, inlet, box, inlet);
			Assert.That(pickup.Snapped, Is.True);
			Assert.That(pickup.Step(false, false, inlet, box, inlet), Is.False);
			Assert.That(pickup.Step(true, true, box, box, inlet), Is.False);
			Assert.That(pickup.Held, Is.False);
			pickup.Step(true, false, box, box, inlet);
			pickup.Step(true, true, box, box, inlet);
			Assert.That(pickup.Held, Is.True);
			Assert.That(pickup.Step(true, false, box, box, inlet), Is.False);
		}

		[Test]
		public void CabinetDrawsSharedChinaQrControlsAboveTheVerticalCoinDoor()
		{
			_root = new GameObject("coin fixture");
			var cabinet = CabinetVisual.Create(_root.transform);
			if (Resources.Load<GameObject>("Cabinet/DX Unity") == null)
				Assert.Ignore("This test requires the optional local cabinet model.");
			try
			{
				Assert.That(cabinet.Valid, Is.True, cabinet.MissingReason);
				Transform kit = _root.transform.Find("AstroDXCabinet/Cabinet2026Kit");
				Assert.That(kit, Is.Not.Null);
				Transform slot = kit.Find("ChinaCentrePanel/CoinSlot2026");
				Assert.That(slot, Is.Not.Null, "the middle of the cabinet needs its coin slot");
				var centre = slot.parent;
				var qr = centre.Find("SharedQrReader");
				Assert.That(centre.Find("WhiteServicePlate"), Is.Not.Null);
				Assert.That(qr, Is.Not.Null);
				Assert.That(qr.localPosition.x, Is.EqualTo(0f));
				Assert.That(qr.localPosition.y, Is.GreaterThan(slot.localPosition.y));
				Assert.That(qr.Find("ScanWindow"), Is.Not.Null);
				Assert.That(qr.Find("LeftSelectKey").localPosition.x, Is.GreaterThan(0f));
				Assert.That(qr.Find("RightSelectKey").localPosition.x, Is.LessThan(0f));
				Assert.That(kit.parent.Find("Side Box Front").GetComponent<Renderer>().enabled, Is.False);
				Assert.That(kit.Find("CardReaderP1"), Is.Null);
				Assert.That(kit.Find("CardReaderP2"), Is.Null);
				var door = slot.Find("VerticalCoinDoor");
				Assert.That(door.localScale.y, Is.GreaterThan(door.localScale.x));
				Assert.That(slot.Find("CoinInlet").localPosition.y,
					Is.GreaterThan(slot.Find("CoinReturn").localPosition.y));

				Assert.That(slot.Find("CoinSlotLed"), Is.Not.Null, "the slot needs its LED bar");
				Assert.That(slot.Find("CoinPip0"), Is.Not.Null);
				Assert.That(slot.Find("CoinPip1"), Is.Not.Null);
				Assert.That(slot.Find("CoinPip2"), Is.Not.Null);

				Assert.DoesNotThrow(() => cabinet.TriggerCoinInsert(2, 1));
				cabinet.Tick(0.016f, 0UL, playing: false);
				cabinet.Tick(1f, 0UL, playing: false);
				Assert.DoesNotThrow(() => cabinet.SetCredits(0, 0));
			}
			finally
			{
				cabinet.Dispose();
			}
		}

		[Test]
		public void BackgroundDomeShowsAnImageAndHidesCleanly()
		{
			_root = new GameObject("background fixture");
			Shader shader = Shader.Find("Sprites/Default");
			Assert.That(shader, Is.Not.Null);

			string path = Path.Combine(Path.GetTempPath(), "astrodx-background-test.png");
			var source = new Texture2D(8, 4, TextureFormat.RGBA32, false);
			source.SetPixels32(new Color32[32].Fill(Color.magenta));
			File.WriteAllBytes(path, source.EncodeToPNG());
			Object.DestroyImmediate(source);

			var dome = new BackgroundDome(_root.transform, shader);
			try
			{
				Assert.That(dome.Visible, Is.False, "a dome without a selection stays hidden");

				Assert.That(dome.Show(path), Is.True);
				Assert.That(dome.Visible, Is.True);
				Assert.That(_root.transform.Find("AstroDXBackgroundDome"), Is.Not.Null);

				dome.Hide();
				Assert.That(dome.Visible, Is.False);

				Assert.That(dome.Show(Path.Combine(Path.GetTempPath(), "astrodx-missing.png")), Is.False);
				Assert.That(dome.Visible, Is.False);
			}
			finally
			{
				dome.Dispose();
				if (File.Exists(path))
					File.Delete(path);
			}
		}

		[Test]
		public void HigherMenuSensitivityTightensTheDoubleTapWindow()
		{
			var settings = new AstroDXSettings { MenuSensitivity = 1f };
			Assert.That(settings.MenuDoubleTapSeconds, Is.EqualTo(0.50f).Within(0.0001f));
			settings.MenuSensitivity = 2f;
			Assert.That(settings.MenuDoubleTapSeconds, Is.LessThan(0.50f));

			// Lower sensitivity never stretches the gesture past the documented 0.5 s window.
			settings.MenuSensitivity = 0.5f;
			Assert.That(settings.MenuDoubleTapSeconds, Is.EqualTo(0.50f).Within(0.0001f));

			// Clamped to the documented range: the fastest setting is a 0.2 s window.
			settings.MenuSensitivity = 99f;
			Assert.That(settings.MenuSensitivity, Is.EqualTo(99f));
			Assert.That(settings.MenuDoubleTapSeconds, Is.EqualTo(0.20f).Within(0.0001f));
		}

		[Test]
		public void BackgroundOptionsCoverDefaultScenesAndImages()
		{
			var scene = new PicoSceneTheme { Package = "com.pvr.CyberRoom.scene", Tag = "CyberRoom", DisplayName = "Cyber Room", IsSystem = true };
			var option = BackgroundOption.Scene(scene);
			Assert.That(option.Kind, Is.EqualTo(BackgroundKind.PicoScene));
			Assert.That(option.Tag, Is.EqualTo("CyberRoom"));
			Assert.That(option.IsSystem, Is.True);

			var image = BackgroundOption.Image("Studio", "/tmp/studio.png");
			Assert.That(image.Kind, Is.EqualTo(BackgroundKind.Image));
			Assert.That(image.Path, Is.EqualTo("/tmp/studio.png"));

			var fallback = BackgroundOption.Default("Default");
			Assert.That(fallback.Kind, Is.EqualTo(BackgroundKind.Default));
		}

		[Test]
		public void ContentStorageExposesABackgroundsFolder()
		{
			string root = Path.Combine(Path.GetTempPath(), "astrodx-bg-store-" + System.Guid.NewGuid().ToString("N"));
			try
			{
				var storage = new ContentStorage(root);
				Assert.That(storage.BackgroundsDirectory, Is.EqualTo(Path.Combine(Path.GetFullPath(root), "Backgrounds")));
				storage.EnsureDirectories();
				Assert.That(Directory.Exists(storage.BackgroundsDirectory), Is.True);
			}
			finally
			{
				if (Directory.Exists(root))
					Directory.Delete(root, recursive: true);
			}
		}
	}

	internal static class Color32ArrayExtensions
	{
		public static Color32[] Fill(this Color32[] array, Color color)
		{
			var value = (Color32)color;
			for (int i = 0; i < array.Length; i++)
				array[i] = value;
			return array;
		}
	}
}
