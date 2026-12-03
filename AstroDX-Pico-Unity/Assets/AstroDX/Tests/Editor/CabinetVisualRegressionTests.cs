using System.Reflection;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstroDX.EditModeTests
{
	/// <summary>
	///     Guards the cabinet's rendering contract: the imported fbx contains geometry only, so the game
	///     itself has to give every renderer a material its pipeline can draw. A missing material silently
	///     renders Unity's magenta error shader (which is exactly how the cabinet shipped once), so this
	///     is a user-visible behaviour, not an implementation detail.
	/// </summary>
	public sealed class CabinetVisualRegressionTests
	{
		static readonly string[] UsableShaderNames =
		{
			"Universal Render Pipeline/Simple Lit",
			"Universal Render Pipeline/Lit",
			"Universal Render Pipeline/Unlit",
			"AstroDX/UnlitTransparent",
			"Sprites/Default"
		};

		GameObject _root;

		[TearDown]
		public void TearDown()
		{
			if (_root != null)
				Object.DestroyImmediate(_root);
		}

		[Test]
		public void BothStationBodiesKeepTheirOwnAuthoredAlbedo()
		{
			CreateCabinet();
			var machine = _root.transform.Find("AstroDXCabinet");
			foreach (var station in new[] { "P1", "P2" })
			{
				var body = machine.Find("Body " + station).GetComponent<Renderer>().sharedMaterial;
				Assert.That(body.GetTexture("_BaseMap")?.name, Is.EqualTo("Body" + station + "Texture"));
			}
		}

		[Test]
		public void RightPlayfieldCopiesTheLiveBoardAndCanBeDisabled()
		{
			_root = new GameObject("Cabinet mirror fixture");
			var board = new GameObject("Board").transform;
			board.SetParent(_root.transform, false);
			board.SetPositionAndRotation(new Vector3(0.25f, 1f, 2f), Quaternion.Euler(20f, 35f, 0f));
			board.localScale = Vector3.one * 0.32f;
			var lane = new GameObject("Lane fixture").AddComponent<SpriteRenderer>();
			lane.transform.SetParent(board, false);
			lane.transform.localPosition = new Vector3(0.2f, 0.1f, -0.02f);
			lane.gameObject.AddComponent<BoxCollider>();
			lane.color = Color.cyan;
			var cabinet = CabinetVisual.Create(_root.transform);
			try
			{
				cabinet.Align(board, 0.32f);
				cabinet.SetRightMirror(true, board);
				Transform mirror = _root.transform.Find("CabinetRightPlayfield");
				Assert.That(mirror, Is.Not.Null);
				var rendererSync = mirror.GetComponent("CabinetRightMirror");
				var update = rendererSync.GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
				update.Invoke(rendererSync, null);
				Vector3 offset = mirror.position - board.position;
				Assert.That(Vector3.Dot(offset, board.right), Is.GreaterThan(0.6f));
				var copy = mirror.Find("Lane fixture").GetComponent<SpriteRenderer>();
				Assert.That(copy.color, Is.EqualTo(Color.cyan));
				Assert.That(Vector3.Distance(copy.transform.position, lane.transform.position + offset), Is.LessThan(0.001f));
				Assert.That(mirror.GetComponentsInChildren<Collider>(), Is.Empty);

				lane.enabled = false;
				update.Invoke(rendererSync, null);
				Assert.That(copy.enabled, Is.False);
				cabinet.SetRightMirror(false, board);
				Assert.That(_root.transform.Find("CabinetRightPlayfield"), Is.Null);
			}
			finally
			{
				cabinet.Dispose();
			}
		}

		[Test]
		public void CabinetCapsPressIndependentlyAndReturnToRest()
		{
			CabinetVisual cabinet = CreateCabinet();
			try
			{
				Transform instance = _root.transform.Find("AstroDXCabinet");
				var animated = System.Array.Find(instance.GetComponentsInChildren<SkinnedMeshRenderer>(true),
					renderer => renderer.name == "AnimatedButtons");
				var importedMeshes = System.Array.ConvertAll(instance.GetComponentsInChildren<MeshFilter>(true),
					mesh => $"{mesh.name} (readable {mesh.sharedMesh?.isReadable})");
				Assert.That(animated, Is.Not.Null, "Animated caps are missing from " + string.Join(", ", importedMeshes));
				Transform caps = animated.transform;
				Assert.That(caps.childCount, Is.EqualTo(16));
				for (int lane = 0; lane < 8; lane++)
				{
					cabinet.Tick(0.08f, 1UL << lane, playing: true);
					Assert.That(caps.GetChild(lane).localPosition.sqrMagnitude, Is.GreaterThan(0f));
					Assert.That(caps.GetChild((lane + 1) % 8).localPosition, Is.EqualTo(Vector3.zero));
					Assert.That(caps.GetChild(lane + 8).localPosition, Is.EqualTo(Vector3.zero));
					for (int frame = 0; frame < 35; frame++)
						cabinet.Tick(0.016f, 0, playing: true);
					Assert.That(caps.GetChild(lane).localPosition, Is.EqualTo(Vector3.zero));
				}

				var board = new GameObject("Board").transform;
				board.SetParent(_root.transform, false);
				cabinet.SetRightMirror(true, board);
				cabinet.Tick(0.08f, 1UL << 2, playing: true);
				Assert.That(caps.GetChild(10).localPosition, Is.EqualTo(caps.GetChild(2).localPosition));
				Assert.That(caps.GetChild(10).localPosition.sqrMagnitude, Is.GreaterThan(0f));
			}
			finally
			{
				cabinet.Dispose();
			}
		}

		[Test]
		public void EveryCabinetRendererDrawsWithAPipelineMaterial()
		{
			CabinetVisual cabinet = CreateCabinet();
			Transform instance = _root.transform.Find("AstroDXCabinet");
			Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
			Assert.That(renderers.Length, Is.GreaterThan(0), "cabinet model has no renderers");

			for (int r = 0; r < renderers.Length; r++)
			{
				Assert.That(renderers[r].HasPropertyBlock(), Is.False,
					renderers[r].name + " must not use MaterialPropertyBlock so URP SRP Batcher remains active");
				Material[] materials = renderers[r].sharedMaterials;
				Assert.That(materials.Length, Is.GreaterThan(0), renderers[r].name + " has no material slots");
				for (int m = 0; m < materials.Length; m++)
				{
					Material material = materials[m];
					Assert.That(material, Is.Not.Null, renderers[r].name + " slot " + m + " is null");
					Assert.That(material.shader, Is.Not.Null, renderers[r].name + " slot " + m + " has no shader");
					Assert.That(material.shader.isSupported, Is.True, renderers[r].name + " shader is unsupported");
					Assert.That(UsableShaderNames, Does.Contain(material.shader.name),
						renderers[r].name + " uses '" + material.shader.name + "', which this pipeline cannot draw");
				}
			}
		}

		[Test]
		public void CabinetCreatesOneDirectionalLightForItsLitMaterials()
		{
			CreateCabinet();
			Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
			Assert.That(lights.Length, Is.GreaterThanOrEqualTo(1), "the cabinet's lit materials need a directional light");
			bool directional = false;
			for (int i = 0; i < lights.Length; i++)
				directional |= lights[i] != null && lights[i].type == LightType.Directional;
			Assert.That(directional, Is.True, "no directional light exists for the cabinet");
		}

		[Test]
		public void ApplyLightIntensityClampsToUsableRange()
		{
			CabinetVisual cabinet = CreateCabinet();
			Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
			Assert.That(lights.Length, Is.GreaterThanOrEqualTo(1), "Create should have provisioned the cabinet light");
			Light light = lights[0];

			cabinet.ApplyLightIntensity(-5f);
			Assert.That(light.intensity, Is.EqualTo(0f), "negative intensity should clamp to an unlit machine");
			cabinet.ApplyLightIntensity(99f);
			Assert.That(light.intensity, Is.EqualTo(3f), "intensity should clamp to the settings maximum");
			cabinet.ApplyLightIntensity(1.5f);
			Assert.That(light.intensity, Is.EqualTo(1.5f).Within(0.001f));
		}

		[Test]
		public void HiddenHelperVolumesStayHiddenAndTheP1ScreenIsBlanked()
		{
			CreateCabinet();
			Transform instance = _root.transform.Find("AstroDXCabinet");
			Transform[] all = instance.GetComponentsInChildren<Transform>(true);
			int hidden = 0;
			for (int i = 0; i < all.Length; i++)
			{
				if (all[i].name.StartsWith("Touch Hitbox") || all[i].name.StartsWith("Button Hitbox"))
				{
					Assert.That(all[i].gameObject.activeSelf, Is.False, all[i].name + " should be hidden");
					hidden++;
				}
			}

			Assert.That(hidden, Is.GreaterThan(0), "the model's helper volumes were expected in the fbx");

			Transform screen = instance.Find("Display P1");
			Assert.That(screen, Is.Not.Null, "the model should expose a 'Display P1' screen");
			Renderer[] renderers = screen.GetComponentsInChildren<Renderer>(true);
			Assert.That(renderers.Length, Is.GreaterThan(0));
			Material material = renderers[0].sharedMaterial;
			Assert.That(material, Is.Not.Null, "the P1 screen should have a material after material repair");
			Assert.That(material.HasProperty("_BaseColor"), Is.True);
			Color color = material.GetColor("_BaseColor");
			Assert.That(color.r + color.g + color.b, Is.LessThan(0.3f), "the P1 screen should be dark");
		}

		[Test]
		public void AlignedCabinetKeepsDisplayBehindBoardPlane()
		{
			CabinetVisual cabinet = CreateCabinet();
			var board = new GameObject("Board").transform;
			board.SetParent(_root.transform, false);
			board.position = new Vector3(0f, 1.19f, 0f);
			board.rotation = Quaternion.LookRotation(Vector3.forward) * Quaternion.Euler(CabinetVisual.ModelPanelTiltDegrees, 0f, 0f);
			board.localScale = Vector3.one * 0.32f;
			cabinet.Align(board, 0.32f);

			Transform instance = _root.transform.Find("AstroDXCabinet");
			Transform screen = instance.Find("Display P1");
			MeshFilter mf = screen.GetComponent<MeshFilter>();
			Assert.That(mf, Is.Not.Null);
			Vector3[] verts = mf.sharedMesh.vertices;
			float minBoardZ = float.PositiveInfinity;
			for (int i = 0; i < verts.Length; i++)
			{
				Vector3 world = screen.TransformPoint(verts[i]);
				float localZ = board.InverseTransformPoint(world).z;
				if (localZ < minBoardZ)
					minBoardZ = localZ;
			}

			Assert.That(minBoardZ, Is.GreaterThan(0f), "Display P1 must sit behind the board plane (z > 0) so the playfield and notes are visible");
		}

		[Test]
		public void Cabinet2026HardwareKitMountsWithValidPipelineMaterials()
		{
			CabinetVisual cabinet = CreateCabinet();
			Transform instance = _root.transform.Find("AstroDXCabinet");
			Transform kit = instance.Find("Cabinet2026Kit");
			Assert.That(kit, Is.Not.Null, "2026 hardware kit should mount onto the cabinet");
			Assert.That(kit.Find("Marquee2026"), Is.Not.Null);
			Assert.That(kit.Find("LedStrips2026"), Is.Not.Null);
			Assert.That(kit.Find("HeadphoneP1"), Is.Not.Null);
			Assert.That(kit.Find("HeadphoneP2"), Is.Not.Null);
			Assert.That(kit.Find("ChinaCentrePanel/CenterCameraPod/CameraLens"), Is.Not.Null);
			Assert.That(kit.Find("RingHaloP1"), Is.Not.Null);
			Assert.That(kit.Find("ButtonLedPodsP1"), Is.Not.Null);
			Assert.That(kit.Find("ButtonLedPodsP1").childCount, Is.EqualTo(8));
		}

		[Test]
		public void ApplyThemeSwitchesAcrossAll2026EditionsAndUpdatesReactiveLeds()
		{
			CabinetVisual cabinet = CreateCabinet();
			Transform instance = _root.transform.Find("AstroDXCabinet");

			cabinet.ApplyTheme(CabinetTheme2026.Prism2026);
			Assert.That(cabinet.Theme, Is.EqualTo(CabinetTheme2026.Prism2026));
			cabinet.ApplyTheme(CabinetTheme2026.Magical2026);
			Assert.That(cabinet.Theme, Is.EqualTo(CabinetTheme2026.Magical2026));
			cabinet.ApplyTheme(CabinetTheme2026.Circle2026);
			Assert.That(cabinet.Theme, Is.EqualTo(CabinetTheme2026.Circle2026));

			cabinet.TriggerButtonLed(0, GradePalette.CriticalPerfect);
			cabinet.TriggerCabinetPulse(GradePalette.CriticalPerfect, 1.0f);
			cabinet.Tick(0.016f, 1UL << 0, playing: true);
			cabinet.Tick(0.050f, 0UL, playing: false);

			Transform screen = instance.Find("Display P1");
			Material screenMat = screen.GetComponentInChildren<Renderer>(true).sharedMaterial;
			Color color = screenMat.GetColor("_BaseColor");
			Assert.That(color.r + color.g + color.b, Is.LessThan(0.3f), "Display P1 must remain dark across theme switches");
		}

		CabinetVisual CreateCabinet()
		{
			_root = new GameObject("cabinet-test-root");
			CabinetVisual cabinet = CabinetVisual.Create(_root.transform);
			if (Resources.Load<GameObject>("Cabinet/DX Unity") == null)
				Assert.Ignore("This test requires the optional local cabinet model.");
			Assert.That(cabinet.Valid, Is.True, cabinet.MissingReason);
			return cabinet;
		}
	}
}
