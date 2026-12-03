using System;
using System.Collections.Generic;
using System.IO;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AstroDX.Tests
{
	/// <summary>
	///     Regressions for maimai-style chart rendering (<see cref="NoteFieldRenderer"/>), controller
	///     board ray focus (<see cref="MenuTouchRouter.SetPlayBoard"/>), and menu tab/difficulty
	///     switching (<see cref="MenuUi"/>).
	/// </summary>
	public sealed class NoteFieldAndMenuRegressionTests
	{
		GameObject root;
		Transform board;
		Camera camera;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("NoteField and Menu regression");
			board = new GameObject("Board").transform;
			board.SetParent(root.transform, false);
			board.position = new Vector3(0f, 1.2f, 1.0f);
			board.localScale = Vector3.one * 0.32f;

			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
			camera.transform.SetParent(root.transform, false);
			camera.transform.position = new Vector3(0f, 1.4f, 0f);
		}

		[TearDown]
		public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

		[Test]
		public void EditPausePlacesHudButtonButNormalClicksOnlyPause()
		{
			const string x = "AstroDX.PauseX", y = "AstroDX.PauseY";
			bool hx = PlayerPrefs.HasKey(x), hy = PlayerPrefs.HasKey(y);
			float ox = PlayerPrefs.GetFloat(x), oy = PlayerPrefs.GetFloat(y);
			try
			{
				var menu = new MenuUi(root.transform, camera);
				menu.ShowPanel(UiPanel.Settings);
				menu.Root.position = camera.transform.position + camera.transform.forward * 2;
				menu.Root.Find("SettingsPanel/EditPause").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				var surface = menu.Root.Find("SettingsPanel/LayoutEditor").GetComponent<PausePlacementSurface>();
				Assert.IsTrue(surface.gameObject.activeInHierarchy);
				var local = new Vector3(-312, 221, 0);
				var pixels = camera.WorldToScreenPoint(surface.Content.TransformPoint(local));
				// A click is a press and release that never travel: the router reports it on pointer up.
				surface.OnPointerUp(new PointerEventData(null) { position = pixels });
				surface.transform.Find("Done").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				Assert.IsFalse(surface.gameObject.activeSelf);
				var hud = new HudUi(root.transform, camera);
				hud.SetVisible(true);
				hud.PlacePauseOnBoard(board);
				var button = hud.PauseButton;
				Vector3 pauseLocal = board.InverseTransformPoint(button.transform.position);
				Assert.That(pauseLocal.x, Is.EqualTo(local.x * 2.35f / UiTheme.DesignWidth).Within(0.003f));
				Assert.That(pauseLocal.y, Is.EqualTo(local.y * 2.25f / UiTheme.DesignHeight).Within(0.003f));
				Assert.That(pauseLocal.z, Is.LessThan(0f));
				Assert.That(hud.PauseCanvas, Is.Not.SameAs(hud.Canvas));
				Assert.That(Vector3.Dot(board.position - button.transform.position, board.forward), Is.EqualTo(0.15f).Within(0.001f));
				hud.SetPauseVisible(false);
				hud.ShowResumeCount(3);
				var countdown = root.transform.Find("AstroDXResumeCountdown");
				Assert.That(countdown.gameObject.activeSelf, Is.True);
				Assert.That(hud.PauseCanvas.gameObject.activeSelf, Is.False);
				hud.ShowResumeCount(1);
				Assert.That(countdown.Find("CountdownNumber").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("1"));
				hud.ShowResumeCount(0);
				Assert.That(countdown.gameObject.activeSelf, Is.False);
				int pauses = 0;
				hud.PauseRequested = () => pauses++;
				button.onClick.Invoke();
				Assert.AreEqual(1, pauses);
				Assert.AreEqual(local.x, PlayerPrefs.GetFloat(x), 1f);
			}
			finally
			{
				if (hx) PlayerPrefs.SetFloat(x, ox); else PlayerPrefs.DeleteKey(x);
				if (hy) PlayerPrefs.SetFloat(y, oy); else PlayerPrefs.DeleteKey(y);
				PlayerPrefs.Save();
			}
		}

		[Test]
		public void TouchDraggingThePausePreviewMovesItAndSavesOnRelease()
		{
			const string x = "AstroDX.PauseX", y = "AstroDX.PauseY";
			bool hx = PlayerPrefs.HasKey(x), hy = PlayerPrefs.HasKey(y);
			float ox = PlayerPrefs.GetFloat(x), oy = PlayerPrefs.GetFloat(y);
			try
			{
				PlayerPrefs.SetFloat(x, 640f);
				PlayerPrefs.SetFloat(y, -413f);
				var menu = new MenuUi(root.transform, camera);
				menu.ShowPanel(UiPanel.Settings);
				menu.Root.position = camera.transform.position + camera.transform.forward * 2;
				menu.Root.localScale = Vector3.one * 0.001f;
				menu.Root.Find("SettingsPanel/EditPause").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				var surface = menu.Root.Find("SettingsPanel/LayoutEditor").GetComponent<PausePlacementSurface>();
				var marker = (RectTransform)surface.Marker;
				Vector2 before = marker.anchoredPosition;
				Vector2 target = before + new Vector2(-300f, 0f);

				var events = new GameObject("Drag events", typeof(EventSystem)).GetComponent<EventSystem>();
				events.transform.SetParent(root.transform);
				Canvas.ForceUpdateCanvases();
				camera.Render();
				var router = new MenuTouchRouter(events, camera, new[] { menu.Canvas }, null);
				Vector3 WorldAt(Vector2 anchor) => surface.Content.TransformPoint(new Vector3(anchor.x, anchor.y, 0f));

				router.Process(1, new Vector3(0f, -3f, 0f), true);                      // arm far from the panel
				router.Process(1, WorldAt(before) - Vector3.forward * 0.005f, true);    // press on the preview
				router.Process(1, WorldAt(target) - Vector3.forward * 0.005f, true);    // drag to the target
				Assert.IsTrue(surface.Dragging, "a travelling press must light the grabbed preview");
				router.Process(1, WorldAt(target) - Vector3.forward * 0.12f, true);     // release
				router.Dispose();

				Assert.IsFalse(surface.Dragging, "the highlight must drop with the pointer");
				Assert.That(marker.anchoredPosition.x, Is.EqualTo(target.x).Within(1f));
				Assert.AreEqual(target.x, PlayerPrefs.GetFloat(x), 1f);
				Assert.AreEqual(before.y, marker.anchoredPosition.y, 1f);
			}
			finally
			{
				if (hx) PlayerPrefs.SetFloat(x, ox); else PlayerPrefs.DeleteKey(x);
				if (hy) PlayerPrefs.SetFloat(y, oy); else PlayerPrefs.DeleteKey(y);
				PlayerPrefs.Save();
			}
		}

		[Test]
		public void PausePresetsSlidersAndResetAllMoveTheSameButton()
		{
			const string x = "AstroDX.PauseX", y = "AstroDX.PauseY";
			bool hx = PlayerPrefs.HasKey(x), hy = PlayerPrefs.HasKey(y);
			float ox = PlayerPrefs.GetFloat(x), oy = PlayerPrefs.GetFloat(y);
			try
			{
				PlayerPrefs.SetFloat(x, PausePlacement.Default.x);
				PlayerPrefs.SetFloat(y, PausePlacement.Default.y);
				var menu = new MenuUi(root.transform, camera);
				menu.ShowPanel(UiPanel.Settings);
				menu.Root.position = camera.transform.position + camera.transform.forward * 2;
				menu.Root.localScale = Vector3.one * 0.001f;
				Canvas.ForceUpdateCanvases();
				camera.Render();

				var editor = menu.Root.Find("SettingsPanel/LayoutEditor");
				menu.Root.Find("SettingsPanel/EditPause").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				var surface = editor.GetComponent<PausePlacementSurface>();
				var marker = (RectTransform)surface.Marker;

				// A preset cell snaps the marker to its corner and is remembered at once.
				editor.Find("Preset0").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				Assert.Less(Vector2.Distance(marker.anchoredPosition, PausePlacement.Presets[0]), 1f);
				Assert.AreEqual(PausePlacement.Presets[0].x, PlayerPrefs.GetFloat(x), 1f);
				Assert.AreEqual(PausePlacement.Presets[0].y, PlayerPrefs.GetFloat(y), 1f);

				// The plus beside a track nudges that axis by one step.
				editor.Find("PauseXTrackPlus").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				Assert.AreEqual(PausePlacement.Presets[0].x + PausePlacement.NudgeStep,
					marker.anchoredPosition.x, 0.5f);

				// Dragging the X track to its right edge puts the button on the HUD's right edge.
				var track = (RectTransform)editor.Find("PauseXTrack");
				var slider = track.GetComponent<PausePlacementSlider>();
				Assert.IsNotNull(slider, "the X track carries the drag slider");
				Vector3 rightEdge = camera.WorldToScreenPoint(
					track.TransformPoint(new Vector3(track.rect.xMax, 0f, 0f)));
				slider.OnPointerDown(new PointerEventData(null) { position = rightEdge });
				Assert.AreEqual(PausePlacement.HorizontalLimit, marker.anchoredPosition.x, 1f);
				slider.OnPointerUp(new PointerEventData(null));
				Assert.AreEqual(PausePlacement.HorizontalLimit, PlayerPrefs.GetFloat(x), 1f);

				// Reset returns the button to where it ships, for the editor and for the HUD.
				editor.Find("PauseReset").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				Assert.Less(Vector2.Distance(marker.anchoredPosition, PausePlacement.Default), 1f);
				var hud = new HudUi(root.transform, camera);
				hud.SetVisible(true);
				hud.PlacePauseOnBoard(board);
				var local = board.InverseTransformPoint(hud.PauseButton.transform.position);
				Assert.That(local.x, Is.EqualTo(PausePlacement.Default.x * 2.35f / UiTheme.DesignWidth).Within(0.003f));
				Assert.That(local.y, Is.EqualTo(PausePlacement.Default.y * 2.25f / UiTheme.DesignHeight).Within(0.003f));
			}
			finally
			{
				if (hx) PlayerPrefs.SetFloat(x, ox); else PlayerPrefs.DeleteKey(x);
				if (hy) PlayerPrefs.SetFloat(y, oy); else PlayerPrefs.DeleteKey(y);
				PlayerPrefs.Save();
			}
		}

		public void PaidStartConsumesOnlyWhenEnoughCoinsAreAvailable()
		{
			const string key = "AstroDX.CoinCost";
			bool had = PlayerPrefs.HasKey(key);
			int old = PlayerPrefs.GetInt(key);
			try
			{
				PlayerPrefs.SetInt(key, 1);
				var menu = new MenuUi(root.transform, camera);
				void Click(string path) => menu.Root.Find(path).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
				Click("SettingsPanel/Coins");
				Click("SettingsPanel/CoinMenu/CoinCost");
				Assert.AreEqual(2, PlayerPrefs.GetInt(key));
				menu.SetLibrary(new ContentIndex { Songs = new[] { new SongRecord { Id = "coin", Title = "Coin",
					Difficulties = new[] { new DifficultyRecord { Index = 1, Name = "Chart" } } } } }, "/tmp", "");
				int starts = 0;
				menu.StartChartRequested = (_, _) => starts++;
				string card = "LibraryPanel/TrackCard/";
				Click(card + "InsertCoin"); Click(card + "StartButton"); Assert.AreEqual(0, starts);
				Click(card + "InsertCoin"); Click(card + "StartButton"); Assert.AreEqual(1, starts);
				Click(card + "StartButton"); Assert.AreEqual(1, starts);
			}
			finally { if (had) PlayerPrefs.SetInt(key, old); else PlayerPrefs.DeleteKey(key); PlayerPrefs.Save(); }
		}

		[Test]
		public void TwoPinchesRotateAboutMidpointAndOpeningOneHandStopsTheMove()
		{
			var grab = new CabinetGrabController();
			var samples = new MenuTouchSample[4];
			Vector3 pivot = new Vector3(0.25f, 1.3f, 0.4f);
			void Pose(Quaternion yaw, float leftGap)
			{
				for (int i = 0; i < 4; i++)
				{
					float side = i < 2 ? -0.2f : 0.2f;
					float gap = i < 2 ? leftGap : 0;
					var local = new Vector3(side, (i % 2 == 0 ? -0.5f : 0.5f) * gap, 0);
					samples[i] = new MenuTouchSample { Id = i < 2 ? i : i + 3, Tracked = true,
						WorldPoint = pivot + yaw * local };
				}
			}
			var initialPos = board.position;
			var initialRot = board.rotation;
			var turn = Quaternion.AngleAxis(55f, Vector3.up);
			Pose(Quaternion.identity, 0.01f);
			Assert.IsTrue(grab.TickPinches(board, samples, 4, true));
			Pose(turn, 0.033f); // Relaxing a previously closed pinch must not cause jitter.
			Assert.IsTrue(grab.TickPinches(board, samples, 4, true));
			var expected = pivot + turn * (initialPos - pivot);
			Assert.Less(Vector3.Distance(board.position, expected), 0.001f);
			Assert.Less(Quaternion.Angle(board.rotation, turn * initialRot), 0.05f);
			Pose(Quaternion.identity, 0.07f);
			Assert.IsFalse(grab.TickPinches(board, samples, 4, true));
			Pose(Quaternion.identity, 0.033f); // Must deliberately re-pinch to reacquire.
			Assert.IsFalse(grab.TickPinches(board, samples, 4, true));
			Assert.Less(Vector3.Distance(board.position, expected), 0.001f);
			Assert.Less(Quaternion.Angle(board.rotation, turn * initialRot), 0.05f);
		}

		[Test]
		public void TwoPinchesTranslateAndTrackingLossReanchors()
		{
			var grab = new CabinetGrabController();
			var samples = new MenuTouchSample[4];
			void Pose(float x)
			{
				for (int i = 0; i < 4; i++)
					samples[i] = new MenuTouchSample { Id = i < 2 ? i : i + 3, Tracked = true,
						WorldPoint = Vector3.right * (x + (i < 2 ? -0.2f : 0.2f)) };
			}
			var initial = board.position;
			Pose(0); Assert.IsTrue(grab.TickPinches(board, samples, 4, true));
			Pose(1); grab.TickPinches(board, samples, 4, true);
			Assert.Less(Vector3.Distance(board.position, initial + Vector3.right), 0.001f);
			Assert.IsFalse(grab.TickPinches(board, samples, 3, true));
			Pose(3); grab.TickPinches(board, samples, 4, true);
			Assert.Less(Vector3.Distance(board.position, initial + Vector3.right), 0.001f);
			Assert.IsFalse(grab.TickPinches(board, samples, 4, false));
		}

		[Test]
		public void TapNotesApproachRadiallyFromCenterToOuterRingWithUrpMaterial()
		{
			var materials = new VisualMaterialCache();
			var field = new NoteFieldRenderer(board, new SkinService(), UiTheme.Font, materials);

			var chart = new RhythmChart
			{
				Notes = new[]
				{
					new NoteDefinition
					{
						Id = 0,
						Kind = NoteKind.Tap,
						Location = new BoardLocation(SensorGroup.Tap, 0),
						Time = 2.0
					}
				},
				EndTime = 2.5
			};

			field.Prepare(chart);
			// Early fade-in window: spawned near inner ring (< 0.3 radius).
			field.Tick(1.20, new NoteState[] { new NoteState() }, 0.016f);

			Transform noteFieldRoot = board.Find("NoteField");
			Assert.That(noteFieldRoot, Is.Not.Null);
			SpriteRenderer head = FindActiveSprite(noteFieldRoot, "Head");
			Assert.That(head, Is.Not.Null);
			Assert.That(head.sharedMaterial, Is.EqualTo(materials.Solid));

			float earlyRadius = new Vector2(head.transform.localPosition.x, head.transform.localPosition.y).magnitude;
			Assert.That(earlyRadius, Is.LessThan(0.35f));

			// Mid-approach: moves substantially outward.
			field.Tick(1.65, new NoteState[] { new NoteState() }, 0.016f);
			float midRadius = new Vector2(head.transform.localPosition.x, head.transform.localPosition.y).magnitude;
			Assert.That(midRadius, Is.GreaterThan(earlyRadius + 0.25f));
			Assert.That(midRadius, Is.LessThan(0.95f));

			// At hit time: lands on outer tap ring (r ≈ 1.0).
			field.Tick(2.00, new NoteState[] { new NoteState() }, 0.016f);
			float hitRadius = new Vector2(head.transform.localPosition.x, head.transform.localPosition.y).magnitude;
			Assert.That(hitRadius, Is.EqualTo(1.0f).Within(0.02f));
		}

		[TestCase(false)]
		[TestCase(true)]
		public void HoldNotesRenderAnElongatedRadialBodyBetweenTailAndHead(bool cabinet)
		{
			var materials = new VisualMaterialCache();
			var field = new NoteFieldRenderer(board, new SkinService(), UiTheme.Font, materials) { UseCabinetNoteArt = cabinet };

			var chart = new RhythmChart
			{
				Notes = new[]
				{
					new NoteDefinition
					{
						Id = 0,
						Kind = NoteKind.Hold,
						Location = new BoardLocation(SensorGroup.Tap, 2),
						Time = 2.0,
						Duration = 1.0
					}
				},
				EndTime = 3.5
			};

			field.Prepare(chart);
			field.Tick(2.0, new NoteState[] { new NoteState { Engaged = true, Progress = 0.1f } }, 0.016f);

			Transform noteFieldRoot = board.Find("NoteField");
			int activeSprites = 0;
			float maxLength = 0f;
			int sliced = 0;
			for (int i = 0; i < noteFieldRoot.childCount; i++)
			{
				var sr = noteFieldRoot.GetChild(i).GetComponent<SpriteRenderer>();
				if (sr != null && sr.enabled)
				{
					activeSprites++;
					if (sr.drawMode == SpriteDrawMode.Sliced)
					{
						sliced++;
						Assert.That(sr.sprite.border.y, Is.GreaterThan(0f));
					}
					maxLength = Mathf.Max(maxLength, sr.transform.localScale.y *
						(sr.drawMode == SpriteDrawMode.Sliced ? sr.size.y : 1f));
				}
			}

			Assert.That(sliced, Is.EqualTo(cabinet ? 2 : 0));
			Assert.That(activeSprites, Is.GreaterThanOrEqualTo(3)); // Head + Body + Progress
			Assert.That(maxLength, Is.GreaterThan(0.6f)); // Elongated radial body along the lane
		}

		[Test]
		public void MenuUiSwitchesTabsAndInlineDifficultiesWithoutLosingLibrary()
		{
			var uiRoot = new GameObject("UiRoot").transform;
			uiRoot.SetParent(root.transform, false);
			var menu = new MenuUi(uiRoot, camera);

			int startedSong = -1;
			int startedDiff = -1;
			int skinsClicked = 0;
			int settingsClicked = 0;
			int libraryClicked = 0;

			menu.StartChartRequested = (s, d) => { startedSong = s; startedDiff = d; };
			menu.SkinsRequested = () => skinsClicked++;
			menu.SettingsRequested = () => settingsClicked++;
			menu.LibraryRequested = () => libraryClicked++;

			var index = new ContentIndex
			{
				Songs = new[]
				{
					new SongRecord
					{
						Title = "Song A",
						Artist = "Artist A",
						Difficulties = new[]
						{
							new DifficultyRecord { Index = 3, Name = "ADVANCED", Level = "7" },
							new DifficultyRecord { Index = 5, Name = "MASTER", Level = "12" }
						}
					},
					new SongRecord
					{
						Title = "Song B",
						Artist = "Artist B",
						Difficulties = new[]
						{
							new DifficultyRecord { Index = 4, Name = "EXPERT", Level = "10" }
						}
					}
				}
			};

			menu.SetLibrary(index, "/tmp", "ok");
			menu.ShowPanel(UiPanel.Library);

			// Selecting Song B + pressing START launches Song B diff 0.
			Transform libraryPanel = menu.Root.Find("LibraryPanel");
			libraryPanel.Find("SongRow1").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			libraryPanel.Find("TrackCard/InsertCoin").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			libraryPanel.Find("TrackCard/StartButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(startedSong, Is.EqualTo(1));
			Assert.That(startedDiff, Is.EqualTo(0));

			// Top navigation tabs exist on Skins and Settings too.
			menu.Root.Find("SkinPanel/TopTabs/TabSongs").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			menu.Root.Find("SettingsPanel/TopTabs/TabSkins").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			menu.Root.Find("LibraryPanel/TopTabs/TabSettings").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(libraryClicked, Is.EqualTo(1));
			Assert.That(skinsClicked, Is.EqualTo(1));
			Assert.That(settingsClicked, Is.EqualTo(1));
		}

		[Test]
		public void LibraryCanStartAnyChartAndRetainsItsSelectionAcrossRescans()
		{
			var menu = new MenuUi(root.transform, camera);
			var songs = new SongRecord[7];
			for (int i = 0; i < songs.Length; i++)
				songs[i] = new SongRecord { Id = i.ToString(), Title = "Song " + i };
			songs[6].Difficulties = new DifficultyRecord[7];
			for (int i = 0; i < songs[6].Difficulties.Length; i++)
				songs[6].Difficulties[i] = new DifficultyRecord { Index = i + 1, Name = "Chart " + (i + 1) };

			(int song, int chart) started = (-1, -1);
			menu.StartChartRequested = (s, d) => started = (s, d);
			menu.SetLibrary(new ContentIndex { Songs = songs }, "/tmp", "Ready");
			menu.ShowPanel(UiPanel.Library);
			Transform library = menu.Root.Find("LibraryPanel");
			Transform card = library.Find("TrackCard");
			library.Find("NextPage").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(card.Find("TrackTitle").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("Song 6"));
			card.Find("NextDifficultyPage").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(card.Find("DifficultyPage").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("2 / 2"));
			card.Find("InlineDiff1").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			card.Find("InsertCoin").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			card.Find("StartButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(started, Is.EqualTo((6, 6)));

			var updated = new SongRecord
			{
				Id = songs[6].Id,
				Title = songs[6].Title,
				Difficulties = new[] { songs[6].Difficulties[0], songs[6].Difficulties[6] }
			};
			menu.SetLibrary(new ContentIndex { Songs = new[] { updated, songs[0] } }, "/tmp", "Ready");
			Assert.That(card.Find("NextDifficultyPage").gameObject.activeSelf, Is.False);
			card.Find("InsertCoin").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			card.Find("StartButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(started, Is.EqualTo((0, 1)));
		}

#if UNITY_ANDROID
		[Test]
		public void OnlineCatalogOpensInTheGameAndImportsTheSelectedSong()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.OnlineImportRequested = () => menu.ShowPanel(UiPanel.OnlineCatalog);
			menu.BackRequested = () => menu.ShowPanel(UiPanel.Library);
			System.Guid requested = System.Guid.Empty;
			menu.OnlineSongRequested = id => requested = id;
			menu.ShowPanel(UiPanel.Library);
			var panel = menu.Root.Find("OnlineCatalogPanel");
			UnityEngine.UI.Button Button(Transform parent, string name) => parent.Find(name).GetComponent<UnityEngine.UI.Button>();
			var events = new GameObject("Online menu input", typeof(EventSystem)).GetComponent<EventSystem>();
			events.transform.SetParent(root.transform);
			menu.Root.position = new Vector3(0f, 1.4f, 2f);
			menu.Root.localScale = Vector3.one * 0.001f;
			using var router = new MenuTouchRouter(events, camera, new[] { menu.Canvas }, null);
			void Touch(Transform control)
			{
				Canvas.ForceUpdateCanvases();
				camera.Render();
				router.Process(1, Vector3.down * 3f, true);
				router.Process(1, control.position - Vector3.forward * 0.005f, true); // first tap
				router.Process(1, control.position - Vector3.forward * 0.12f, true);  // lift
				router.Tick(0.05f);
				router.Process(1, control.position - Vector3.forward * 0.005f, true); // second tap confirms
				router.Process(1, control.position - Vector3.forward * 0.12f, true);  // lift
			}

			Assert.That(panel.gameObject.activeSelf, Is.False);
			Touch(menu.Root.Find("LibraryPanel/DownloadMenu/OpenOnlineCatalog"));
			Assert.That(menu.Current, Is.EqualTo(UiPanel.OnlineCatalog));
			Assert.That(panel.gameObject.activeInHierarchy, Is.True);
			Assert.That(menu.Root.Find("LibraryPanel").gameObject.activeSelf, Is.False);

			// The search field must sit in its own row: it used to be drawn over the title and the
			// source tabs, hiding both and swallowing their touches.
			Rect LocalRect(RectTransform rect)
			{
				var corners = new Vector3[4];
				rect.GetWorldCorners(corners);
				Vector3 a = panel.InverseTransformPoint(corners[0]);
				Vector3 b = panel.InverseTransformPoint(corners[2]);
				return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
			}
			// The search bar is a popup now: it floats above the panel content by design, so instead of
			// the old non-overlap assertions it must simply be the last sibling (drawn on top).
			Assert.That(panel.Find("SearchPopup").GetSiblingIndex(),
				Is.EqualTo(panel.childCount - 1), "the search popup must draw above the panel content");

			Transform card = panel.Find("TrackCard");
			var title = card.Find("TrackTitle").GetComponent<UnityEngine.UI.Text>();
			var import = Button(card, "DownloadAndImport");
			Assert.That(title.text, Is.EqualTo("Transcend My Love"));
			Touch(import.transform);
			Assert.That(requested, Is.EqualTo(System.Guid.Parse("3c6c9eff-2bc1-491a-a63f-eee8b72ef714")));

			Button(panel, "NextPage").onClick.Invoke();
			Assert.That(title.text, Is.Not.EqualTo("Transcend My Love"));
			menu.SetOnlineCatalogStatus("Downloading…", true);
			Assert.That(import.interactable, Is.False);
			Assert.That(Button(panel, "Back").interactable, Is.True);
			menu.SetOnlineCatalogStatus("Failed. Try again.", false);
			Assert.That(import.interactable, Is.True);
			menu.SetOnlineCatalogStatus("Downloading…", true);
			menu.SetOnlineCatalogProgress(1, 512, 1024);
			var progress = panel.Find("ProgressTrack/ProgressFill").GetComponent<UnityEngine.UI.Image>();
			Assert.That(progress.gameObject.activeInHierarchy, Is.True);
			Assert.That(progress.fillAmount, Is.EqualTo(0.5f));
			menu.SetOnlineCatalogProgress(1, 1024, -1);
			Assert.That(progress.gameObject.activeInHierarchy, Is.False);
			menu.SetInstalledOnlineSongs(new System.Collections.Generic.HashSet<System.Guid> { System.Guid.Parse("3c6c9eff-2bc1-491a-a63f-eee8b72ef714") });
			menu.SetOnlineCatalogStatus("", false);
			Button(panel, "PrevPage").onClick.Invoke();
			Assert.That(import.interactable, Is.False);
			Assert.That(import.transform.Find("Label").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("Downloaded"));
			Assert.That(panel.Find("SongRow0/Artist").GetComponent<UnityEngine.UI.Text>().text, Does.StartWith("Downloaded"));
			// Sources live in an enterable submenu now: the header shows one button, and the five
			// shops are listed inside the overlay it opens.
			var sources = panel.Find("ChartSources");
			Assert.That(Button(sources, "SourceButton").interactable, Is.True);
			Button(sources, "SourceButton").onClick.Invoke();
			var sourceMenu = panel.Find("SourceMenu");
			Assert.That(sourceMenu.gameObject.activeSelf, Is.True, "the source button opens the submenu");
			Assert.That(Button(sourceMenu, "Source0").interactable, Is.True);
			Assert.That(Button(sourceMenu, "Source1").interactable, Is.True);
			Assert.That(Button(sourceMenu, "Source2").interactable, Is.True);
			Assert.That(Button(sourceMenu, "Source4").interactable, Is.True);
			Button(sourceMenu, "SourceMenuBack").onClick.Invoke();
			Assert.That(sourceMenu.gameObject.activeSelf, Is.False);

			// The search box exists, is localized, and filters the shop list live.
			Assert.That(panel.Find("SearchButton").gameObject.activeSelf, Is.True);
			Assert.That(panel.Find("SearchPopup").gameObject.activeSelf, Is.False, "the popup starts closed");
			panel.Find("SearchButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(panel.Find("SearchPopup").gameObject.activeSelf, Is.True, "the button opens the popup");
			var search = panel.Find("SearchPopup/SearchBox").GetComponent<UnityEngine.UI.InputField>();
			Assert.That(search, Is.Not.Null);
			Assert.That(search.placeholder.GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("Search charts…"));
			search.text = "Ex-AID";
			Assert.That(panel.Find("SongRow0/Label").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("EX-AID"));
			Assert.That(panel.Find("SearchPopup/SearchClear").gameObject.activeSelf, Is.True);
			panel.Find("SearchPopup/SearchClear").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(search.text, Is.Empty);
			Assert.That(panel.Find("SearchPopup/SearchClear").gameObject.activeSelf, Is.False);

			// The More sources entry (inside the source submenu) hides the whole search popup:
			// a browser-only source has no native list to filter.
			Button(sources, "SourceButton").onClick.Invoke();
			Button(panel.Find("SourceMenu"), "Source5").onClick.Invoke();
			Assert.That(panel.Find("SearchPopup").gameObject.activeInHierarchy, Is.False);

			Button(panel, "Back").onClick.Invoke();
			Assert.That(menu.Current, Is.EqualTo(UiPanel.Library));
		}

		[Test]
		public void CommunityShopCatalogParsersReadTheLivePayloadShapes()
		{
			// The INOTE page embeds the catalog in a Next.js flight chunk, i.e. inside a JSON string
			// literal, so the chunk body carries backslash-escaped quotes. The extractor decodes those
			// back to plain quotes and then cuts the entries object out with a brace scan.
			// The INOTE page embeds the catalog inside a JSON string literal (a Next.js flight
			// chunk), so the chunk body carries backslash-escaped quotes. The extractor decodes
			// the chunk back to plain JSON before cutting the entries object out with a brace scan.
			string inotePage = FlightChunk("2d:", InoteCatalogBody());

			// Parse with an empty spec table first: a chart without a verified file pair keeps the
			// browser fallback instead of claiming a download plan it cannot honour.
			var noSpecs = new Dictionary<string, CommunityChartCatalog.InoteSpec>();
			var inote = CommunityChartCatalog.ParseInotePage(inotePage, noSpecs);
			Assert.That(inote.Count, Is.EqualTo(2));
			Assert.That(inote[0].Title, Is.EqualTo("LOVE & JOY"));
			Assert.That(inote[0].Artist, Is.EqualTo("Yoko"));
			Assert.That(inote[0].BrowserUrl, Is.EqualTo("https://adxdls.saop.cc/en/charts/10"));
			Assert.That(inote[1].BrowserUrl, Is.EqualTo("https://adxdls.saop.cc/en/charts/12061"));
			Assert.That(inote[0].Plan, Is.EqualTo(AstroDX.Runtime.Content.OnlineCatalog.DownloadPlan.None));

			// specs.json mixes numeric-slug keys with full-id keys. Both shapes must produce a native
			// INOTE download; otherwise half of the shop silently falls back to the browser.
			var specs = new Dictionary<string, CommunityChartCatalog.InoteSpec>
			{
				["10-love-joy"] = new()
				{
					files = new[]
					{
						new CommunityChartCatalog.InoteSpecFile { name = "maidata.txt", url = "/adxcs/10-love-joy/maidata.txt" },
						new CommunityChartCatalog.InoteSpecFile { name = "track.mp3", url = "https://astrodx-charts.saop.cc/0/10-love-joy/track.mp3" }
					}
				},
				["12061"] = new()
				{
					files = new[]
					{
						new CommunityChartCatalog.InoteSpecFile { name = "maidata.txt", url = "/adxcs/12061/maidata.txt" },
						new CommunityChartCatalog.InoteSpecFile { name = "track.mp3", url = "https://astrodx-charts.saop.cc/1/12061/track.mp3" }
					}
				}
			};
			var nativeInote = CommunityChartCatalog.ParseInotePage(inotePage, specs);
			Assert.That(nativeInote[0].Plan, Is.EqualTo(AstroDX.Runtime.Content.OnlineCatalog.DownloadPlan.MaidataTrack));
			Assert.That(nativeInote[0].Key, Is.EqualTo("inote:10"));
			Assert.That(nativeInote[0].DownloadUrl, Is.EqualTo(
				"https://adxdls.saop.cc/adxcs/10-love-joy/maidata.txt|https://astrodx-charts.saop.cc/0/10-love-joy/track.mp3"));
			Assert.That(nativeInote[1].Plan, Is.EqualTo(AstroDX.Runtime.Content.OnlineCatalog.DownloadPlan.MaidataTrack));
			Assert.That(nativeInote[1].Key, Is.EqualTo("inote:12061"));

			const string taloJson = "[{\"title\":\"True Love Song\",\"type\":\"SD\",\"_chartFile\":\"True Love Song\","
				+ "\"basic_info\":{\"artist\":\"Kai\"}},{\"title\":\"Dup\",\"type\":\"DX\",\"_chartFile\":\"True Love Song\",\"basic_info\":{\"artist\":\"Kai\"}}]";
			var talo = CommunityChartCatalog.ParseTalo(taloJson);
			Assert.That(talo.Count, Is.EqualTo(1));
			Assert.That(talo[0].Title, Is.EqualTo("True Love Song"));
			Assert.That(talo[0].Artist, Is.EqualTo("SD Kai"));
			Assert.That(talo[0].BrowserUrl, Does.StartWith("https://adx.talobot.top/?q="));

			const string wmcJson = "[{\"title\":\"1000\",\"displayName\":\"[DX] 1000\",\"artist\":\"いよわ\",\"shortid\":\"011630\",\"versionFolder\":\"BUDDiES\",\"folderName\":\"1000 [DX]\"},"
				+ "{\"title\":\"bad\",\"displayName\":\"\",\"artist\":\"x\",\"shortid\":\"abc\"}]";
			var wmc = CommunityChartCatalog.ParseWmc(wmcJson);
			Assert.That(wmc.Count, Is.EqualTo(1));
			Assert.That(wmc[0].Title, Is.EqualTo("[DX] 1000"));
			Assert.That(wmc[0].Artist, Is.EqualTo("いよわ"));
			Assert.That(wmc[0].BrowserUrl, Is.EqualTo("https://download.wmc.pub/en/song/011630"));

			// Shops that publish direct files carry a download plan; the game imports those itself.
			Assert.That(talo[0].Plan, Is.EqualTo(AstroDX.Runtime.Content.OnlineCatalog.DownloadPlan.Archive));
			Assert.That(talo[0].DownloadUrl, Is.EqualTo(
				"https://cnb.cool/sulieripple/mai-charts/-/git/raw/main/charts/True%20Love%20Song.adx?download=true"));
			Assert.That(inote[0].Plan, Is.EqualTo(AstroDX.Runtime.Content.OnlineCatalog.DownloadPlan.None),
				"charts absent from specs.json stay browser-only");
			Assert.That(wmc[0].Plan, Is.EqualTo(AstroDX.Runtime.Content.OnlineCatalog.DownloadPlan.ShopArchive));
			Assert.That(wmc[0].DownloadUrl, Is.EqualTo(
				"https://download.wmc.pub/api/download/BUDDiES/1000%20%5BDX%5D/adx"));
		}
#endif

		[Test]
		public void SkinSelectionChangesPreviewAndNotesAndRestoresOriginal()
		{
			using var skin = new SkinService();
			var menu = new MenuUi(root.transform, camera);
			var field = new NoteFieldRenderer(board, skin, UiTheme.Font);
			var chart = new RhythmChart { Notes = new[] { new NoteDefinition
			{
				Id = 0, Kind = NoteKind.Tap, Location = new BoardLocation(SensorGroup.Tap, 0), Time = 2.0
			} }, EndTime = 2.5 };
			var preview = menu.Root.Find("SkinPanel/SkinPreview/Sample0").GetComponent<Image>();

			(Color preview, Color note) Apply(string id)
			{
				skin.Apply(id == null ? null : new SkinRecord { BuiltInId = id, Name = id });
				menu.SetSkinPreview(skin);
				field.Prepare(chart);
				field.Tick(1.8, new[] { new NoteState() }, 0.016f);
				foreach (var renderer in board.Find("NoteField").GetComponentsInChildren<SpriteRenderer>())
					if (renderer.enabled && renderer.sortingOrder == 5)
						return (preview.color, renderer.color);
				throw new InvalidOperationException("Active tap head not found");
			}

			var original = Apply(null);
			var aurora = Apply("Aurora");
			var ember = Apply("Ember");
			Assert.That((Color32)aurora.preview, Is.EqualTo(new Color32(106, 255, 210, 255)));
			Assert.That((Color32)ember.preview, Is.EqualTo(new Color32(255, 135, 173, 255)));
			Assert.That(aurora.note.g, Is.GreaterThan(ember.note.g));
			Assert.That(Apply(null), Is.EqualTo(original));
		}

		[Test]
		public void RecenterKeyRequiresHoldAndOnlyFiresOnceUntilRelease()
		{
			var policy = new RecenterPolicy();
			Assert.That(policy.PollHold(true, 1), Is.False);
			Assert.That(policy.PollHold(true, 1.5), Is.False);
			Assert.That(policy.PollHold(false, 1.6), Is.False);
			Assert.That(policy.PollHold(true, 2), Is.False);
			Assert.That(policy.PollHold(true, 2.7), Is.True);
			Assert.That(policy.PollHold(true, 4), Is.False);
			Assert.That(policy.PollHold(false, 4.1), Is.False);
			Assert.That(policy.PollHold(true, 5), Is.False);
			Assert.That(policy.PollHold(true, 5.7), Is.True);
		}

		[TestCase("DXNoteEffects", HitEffectStyle.Star, ProceduralArt.Shape.Star)]
		[TestCase("PrismRush", HitEffectStyle.Prism, ProceduralArt.Shape.Square)]
		[TestCase("GoldCircuit", HitEffectStyle.Star, ProceduralArt.Shape.Star)]
		[TestCase("MidnightPulse", HitEffectStyle.Pulse, ProceduralArt.Shape.RingThin)]
		public void BuiltInEffectSkinSelectsPooledEffect(string id, HitEffectStyle effect, ProceduralArt.Shape shape)
		{
			using var skin = new SkinService();
			skin.Apply(new SkinRecord { BuiltInId = id, Name = id });
			Assert.That(skin.Diagnostics, Is.Empty);
			Assert.That(skin.HitEffect, Is.EqualTo(effect));
			var pool = new FeedbackPool(board);
			var note = new Judgement(0, NoteKind.Tap, NoteFlags.None, JudgeGrade.Perfect, 0);
			pool.Push(in note, Vector2.zero, skin.HitEffect);
			Assert.That(board.GetComponentsInChildren<SpriteRenderer>(), Has.Some.Matches<SpriteRenderer>(
				sprite => sprite.sortingOrder == 9 && sprite.sprite == ProceduralArt.Get(shape)));
			skin.Apply(null);
			Assert.That(skin.HitEffect, Is.EqualTo(HitEffectStyle.Standard));
		}

		[TestCase("Aurora", "#6AFFD2")]
		[TestCase("Ember", "#FF87AD")]
		public void BuiltInSkinManifestUsesOfficialColorFields(string skinName, string tapColor)
		{
			var asset = Resources.Load<TextAsset>("AstroDXSkins/" + skinName);
			Assert.That(asset, Is.Not.Null);
			var manifest = JsonUtility.FromJson<AstroDX.Runtime.Content.SkinManifest>(asset.text);
			Assert.That(manifest.name, Is.EqualTo(skinName));
			Assert.That(manifest.tap_color, Is.EqualTo(tapColor));
			Assert.That(ColorUtility.TryParseHtmlString(manifest.slide_color, out _), Is.True);
		}

		[Test]
		public void ArcadeMenuKeepsDifficultyButtonsSeparateAndDisplaysResultValues()
		{
			var menu = new MenuUi(root.transform, camera);
			var difficulties = new DifficultyRecord[5];
			for (int i = 0; i < difficulties.Length; i++)
				difficulties[i] = new DifficultyRecord { Index = i + 2, Name = "Chart " + i, Level = "11+" };
			var song = new SongRecord { Title = "Local song", Difficulties = difficulties };
			menu.SetLibrary(new ContentIndex { Songs = new[] { song } }, "/tmp", "Ready");
			menu.ShowPanel(UiPanel.Library);
			var card = menu.Root.Find("LibraryPanel/TrackCard");
			var cover = card.Find("CoverFrame/TrackCover");
			Assert.That(cover.parent.GetComponent<UnityEngine.UI.Mask>(), Is.Not.Null);
			Assert.That(cover.GetComponent<UnityEngine.UI.RawImage>().raycastTarget, Is.False);
			Rect nextTo = default;
			for (int i = 0; i < difficulties.Length; i++)
			{
				var tile = (RectTransform)card.Find("InlineDiff" + i);
				Rect bounds = tile.rect;
				bounds.position += tile.anchoredPosition;
				if (i > 0)
					Assert.That(bounds.Overlaps(nextTo), Is.False);
				nextTo = bounds;
				Assert.That(tile.Find("Level").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("11+"));
			}

			var events = new GameObject("Menu touch events", typeof(EventSystem)).GetComponent<EventSystem>();
			events.transform.SetParent(root.transform);
			menu.Root.position = new Vector3(0f, 1.4f, 2f);
			menu.Root.localScale = Vector3.one * 0.001f;
			Canvas.ForceUpdateCanvases();
			camera.Render();
			using var router = new MenuTouchRouter(events, camera, new[] { menu.Canvas }, null);
			int startedDifficulty = -1;
			menu.StartChartRequested = (_, difficulty) => startedDifficulty = difficulty;
			void TouchButton(string name)
			{
				Vector3 center = card.Find(name).position;
				router.Process(1, Vector3.down * 3f, true);
				router.Process(1, center - Vector3.forward * 0.005f, true); // first tap
				router.Process(1, center - Vector3.forward * 0.12f, true);  // lift
				router.Tick(0.05f);
				router.Process(1, center - Vector3.forward * 0.005f, true); // second tap confirms
				router.Process(1, center - Vector3.forward * 0.12f, true);  // lift
			}
			TouchButton("InlineDiff1");
			TouchButton("InsertCoin");
			TouchButton("StartButton");
			Assert.That(startedDifficulty, Is.EqualTo(1));

			var score = new ScoreSnapshot { DxScore = 195, MaxDxScore = 200, ClearStatus = ClearStatus.FullCombo };
			menu.SetResults("Local song", in score, 100.0000);
			menu.ShowPanel(UiPanel.Results);
			var results = menu.Root.Find("ResultsPanel");
			Assert.That(results.Find("Achievement").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo(100.0.ToString("F4") + "%"));
			Assert.That(results.Find("ClearStatus").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("FULL COMBO"));
			Assert.That(results.Find("DxScore").GetComponent<UnityEngine.UI.Text>().text, Does.Contain("195 / 200"));
			Assert.That(card.gameObject.activeInHierarchy, Is.False);
		}

		[Test]
		public void RayIntersectsPlayBoardAndDrawsFocusReticleDuringGameplay()
		{
			var es = new GameObject("Events", typeof(EventSystem)).GetComponent<EventSystem>();
			es.transform.SetParent(root.transform);
			var canvasGo = new GameObject("EmptyMenu", typeof(RectTransform), typeof(Canvas));
			canvasGo.transform.SetParent(root.transform);
			var canvas = canvasGo.GetComponent<Canvas>();
			canvasGo.SetActive(false);

			var router = new MenuTouchRouter(es, camera, new[] { canvas }, root.transform);
			try
			{
				router.SetPlayBoard(board);
				Vector3 origin = new Vector3(0f, 1.2f, 0f);
				router.ProcessRay(0, origin, Vector3.forward, triggerDown: true, tracked: true);

				Transform rayVisual = root.transform.Find("MenuRay0");
				Assert.That(rayVisual, Is.Not.Null);
				Assert.That(rayVisual.gameObject.activeSelf, Is.True);
				Assert.That(rayVisual.Find("FocusDot").GetComponent<SpriteRenderer>().enabled, Is.True);
				Assert.That(rayVisual.Find("FocusRing").GetComponent<SpriteRenderer>().enabled, Is.True);
			}
			finally
			{
				router.Dispose();
			}
		}

		[Test]
		public void TouchNotesSpawnFourConvergingPetalsAndEachNotesDrawGoldenArc()
		{
			var materials = new VisualMaterialCache();
			var field = new NoteFieldRenderer(board, new SkinService(), UiTheme.Font, materials);

			var chart = new RhythmChart
			{
				Notes = new[]
				{
					new NoteDefinition
					{
						Id = 0,
						Kind = NoteKind.Tap,
						Location = new BoardLocation(SensorGroup.Tap, 0),
						Flags = NoteFlags.Each,
						Time = 2.0
					},
					new NoteDefinition
					{
						Id = 1,
						Kind = NoteKind.Tap,
						Location = new BoardLocation(SensorGroup.Tap, 2),
						Flags = NoteFlags.Each,
						Time = 2.0
					},
					new NoteDefinition
					{
						Id = 2,
						Kind = NoteKind.Touch,
						Location = new BoardLocation(SensorGroup.C, 0),
						Time = 2.0
					}
				},
				EndTime = 2.5
			};

			field.Prepare(chart);
			field.Tick(1.65, new[] { new NoteState(), new NoteState(), new NoteState() }, 0.016f);

			Transform noteFieldRoot = board.Find("NoteField");
			LineRenderer arc = noteFieldRoot.Find("EachArc0").GetComponent<LineRenderer>();
			Assert.That(arc.enabled, Is.True);

			int enabledArrows = 0;
			for (int i = 0; i < noteFieldRoot.childCount; i++)
			{
				Transform c = noteFieldRoot.GetChild(i);
				if (c.name.StartsWith("Arrow", StringComparison.Ordinal))
				{
					var sr = c.GetComponent<SpriteRenderer>();
					if (sr != null && sr.enabled)
						enabledArrows++;
				}
			}
			Assert.That(enabledArrows, Is.EqualTo(4));
		}

		[Test]
		public void InitialRecenterIsInstantAndCabinetGrabMovesAndRotatesBoard()
		{
			var calibration = new BoardCalibration();
			calibration.Configure(board, root.transform, camera, new AstroDXSettings());
			var policy = new RecenterPolicy();
			policy.Tick(calibration, camera, null, xrDeviceActive: false);
			Assert.That(policy.InitialRecenterDone, Is.True);
			Assert.That(calibration.IsTraveling, Is.False);

			var grab = new CabinetGrabController();
			Vector3 beforePos = board.position;
			grab.BeginGrab(UnityEngine.XR.XRNode.RightHand, board, root.transform, Vector3.zero, 0f);
			Assert.That(board.position, Is.EqualTo(beforePos));

			// Sweeping controller right + pushing stick X turns and moves the cabinet.
			grab.StepGrab(board, root.transform, new Vector3(0.5f, 0f, 0f), 0f, new Vector2(1f, 0f), 1f);
			Assert.That(board.position.x, Is.EqualTo(beforePos.x + 0.5f).Within(0.01f));
			Assert.That(board.eulerAngles.y, Is.GreaterThan(45f));
		}

		[Test]
		public void BoardVisualDisplaysBottomCoverArtAndClearsCleanly()
		{
			var materials = new VisualMaterialCache();
			var visual = new BoardVisual(board, materials);

			var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
			try
			{
				visual.SetCoverArt(tex);
				Transform cover = visual.Root.Find("BottomCoverArt");
				Assert.That(cover, Is.Not.Null);
				Assert.That(cover.gameObject.activeSelf, Is.True);
				Assert.That(cover.localPosition.y, Is.LessThan(-1.0f));

				var art = cover.Find("Art")?.GetComponent<SpriteRenderer>();
				Assert.That(art, Is.Not.Null);
				Assert.That(art.sprite, Is.Not.Null);

				visual.ClearCoverArt();
				Assert.That(cover.gameObject.activeSelf, Is.False);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(tex);
			}
		}

		[Test]
		public void BoardVisualFitsWideCoverArtWithoutStretchingIt()
		{
			var materials = new VisualMaterialCache();
			var visual = new BoardVisual(board, materials);

			var tex = new Texture2D(128, 64, TextureFormat.RGBA32, false);
			try
			{
				visual.SetCoverArt(tex);
				var art = visual.Root.Find("BottomCoverArt/Art").GetComponent<SpriteRenderer>();
				Vector3 scale = art.transform.localScale;
				// A 2:1 jacket keeps its proportion: the wide side stays square-sized, the tall side halves.
				Assert.That(scale.x / scale.y, Is.EqualTo(2f).Within(0.01f));
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(tex);
			}
		}

		[Test]
		public void ScoreRecordsKeepTheBestRunAndSurviveReloadAndCorruption()
		{
			string root = Path.Combine(Path.GetTempPath(), "astrodx-records-test-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(root);
			try
			{
				var records = new ScoreRecords();
				records.Load(root);
				Assert.That(records.Best("SongMaster", "Master").Exists, Is.False);

				var run = new ScoreSnapshot { DxScore = 1000, MaxDxScore = 1250, MaxCombo = 500, TotalNotes = 500 };
				Assert.That(records.Submit("SongMaster", "Master", in run, 98.5, true, false), Is.True);

				// A worse run leaves the stored best alone.
				var worse = new ScoreSnapshot { DxScore = 800, MaxDxScore = 1250, MaxCombo = 300, TotalNotes = 500 };
				Assert.That(records.Submit("SongMaster", "Master", in worse, 90.0, false, false), Is.False);

				var better = new ScoreSnapshot { DxScore = 2000, MaxDxScore = 1250, MaxCombo = 500, TotalNotes = 500 };
				Assert.That(records.Submit("SongMaster", "Master", in better, 100.25, true, true), Is.True);

				// A second chart is stored alongside the first, not instead of it.
				var other = new ScoreSnapshot { DxScore = 700, MaxDxScore = 900, MaxCombo = 300, TotalNotes = 300 };
				Assert.That(records.Submit("SongExpert", "Expert", in other, 91.0, false, false), Is.True);

				var reloaded = new ScoreRecords();
				reloaded.Load(root);
				Assert.That(reloaded.Count, Is.EqualTo(2));
				var saved = reloaded.Best("SongMaster", "Master");
				Assert.That(saved.Exists, Is.True);
				Assert.That(saved.Achievement, Is.EqualTo(100.25).Within(1e-9));
				Assert.That(saved.DxScore, Is.EqualTo(2000));
				Assert.That(saved.FullCombo, Is.True);
				Assert.That(saved.AllPerfect, Is.True);

				// A broken file must not strand the player: it reads as an empty table.
				File.WriteAllText(Path.Combine(root, ScoreRecords.FileName), "{ corrupt");
				var broken = new ScoreRecords();
				broken.Load(root);
				Assert.That(broken.Count, Is.EqualTo(0));
				Assert.That(broken.Best("SongMaster", "Master").Exists, Is.False);
			}
			finally
			{
				if (Directory.Exists(root))
					Directory.Delete(root, recursive: true);
			}
		}

		[Test]
		public void HitSoundPlayerSynthesizesAllClipsAndPlaysWithoutError()
		{
			var sourceGo = new GameObject("Audio", typeof(AudioSource));
			sourceGo.transform.SetParent(root.transform, false);
			var source = sourceGo.GetComponent<AudioSource>();

			using var player = new HitSoundPlayer(source, _ => null);
			Assert.That(player.TapClip, Is.Not.Null);
			Assert.That(player.ExClip, Is.Not.Null);
			Assert.That(player.BreakClip, Is.Not.Null);
			Assert.That(player.TouchClip, Is.Not.Null);
			Assert.That(player.SlideClip, Is.Not.Null);
			Assert.That(player.ButtonTickClip, Is.Not.Null);
			foreach (CabinetCue cue in Enum.GetValues(typeof(CabinetCue)))
			{
				var clip = player.CabinetCueClip(cue);
				Assert.That(clip.name, Is.EqualTo("Cabinet_" + cue));
				var samples = new float[clip.samples];
				Assert.That(clip.GetData(samples, 0), Is.True);
				Assert.That(Array.Exists(samples, sample => Mathf.Abs(sample) > 0.05f), Is.True);
				Assert.That(Array.TrueForAll(samples, sample => Mathf.Abs(sample) <= 1f), Is.True);
			}

			player.PlayJudgement(new Judgement(0, NoteKind.Tap, NoteFlags.None, JudgeGrade.CriticalPerfect, 0.0), 0.85f);
			player.PlayJudgement(new Judgement(1, NoteKind.Tap, NoteFlags.Break, JudgeGrade.Perfect, 0.02), 0.85f);
			player.PlayJudgement(new Judgement(2, NoteKind.Touch, NoteFlags.None, JudgeGrade.Great, -0.04), 0.85f);
			player.PlayJudgement(new Judgement(3, NoteKind.Slide, NoteFlags.None, JudgeGrade.Miss, 0.20), 0.85f);
			player.PlayButtonTick(0.85f);
		}

		[TestCase(true, AppPhase.Library, UiPanel.Library, CabinetMusic.MenuResource)]
		[TestCase(true, AppPhase.Library, UiPanel.ArcadeBrowse, CabinetMusic.MenuResource)]
		[TestCase(true, AppPhase.Results, UiPanel.Results, CabinetMusic.ResultsResource)]
		[TestCase(true, AppPhase.Paused, UiPanel.Pause, null)]
		[TestCase(true, AppPhase.Playing, UiPanel.None, null)]
		[TestCase(true, AppPhase.Library, UiPanel.Loading, null)]
		[TestCase(false, AppPhase.Results, UiPanel.Results, null)]
		public void CabinetMusicIsIsolatedFromChartPlayback(bool cabinet, AppPhase phase, UiPanel panel, string resource)
		{
			Assert.That(CabinetMusic.ResourceFor(cabinet, phase, panel), Is.EqualTo(resource));
		}

		[TestCase(NoteKind.Touch, NoteFlags.Fireworks, JudgeGrade.Perfect, true, true)]
		[TestCase(NoteKind.TouchHold, NoteFlags.Fireworks, JudgeGrade.Good, true, true)]
		[TestCase(NoteKind.Touch, NoteFlags.Fireworks, JudgeGrade.Miss, true, false)]
		[TestCase(NoteKind.Touch, NoteFlags.Fireworks, JudgeGrade.Perfect, false, false)]
		[TestCase(NoteKind.Touch, NoteFlags.None, JudgeGrade.Perfect, true, false)]
		[TestCase(NoteKind.Tap, NoteFlags.Fireworks, JudgeGrade.Perfect, true, false)]
		public void CabinetFireworksCueRequiresFlaggedSuccessfulTouch(NoteKind kind, NoteFlags flags, JudgeGrade grade,
			bool cabinet, bool audible)
		{
			using var player = new HitSoundPlayer(null, _ => null);
			var hit = new Judgement(0, kind, flags, grade, 0);
			Assert.That(player.ResolveTouchFireworks(in hit, cabinet), Is.SameAs(audible ? player.TouchFireworksClip : null));
		}

		[TestCase(ClearStatus.Failed, null)]
		[TestCase(ClearStatus.Clear, null)]
		[TestCase(ClearStatus.FullCombo, CabinetCue.FullCombo)]
		[TestCase(ClearStatus.FullComboPlus, CabinetCue.FullCombo)]
		[TestCase(ClearStatus.AllPerfect, CabinetCue.AllPerfect)]
		[TestCase(ClearStatus.AllPerfectPlus, CabinetCue.AllPerfect)]
		public void CabinetFinishCuesFollowTheEarnedCelebration(ClearStatus status, CabinetCue? cue)
		{
			Assert.That(HitSoundPlayer.CabinetFinishCue(status), Is.EqualTo(cue));
		}

		[Test]
		public void CabinetAudioOverridesAreModeScopedAndMissingCuesFallBack()
		{
			var licensedClip = AudioClip.Create("Fixture", 32, 1, 44100, false);
			try
			{
				using (var player = new HitSoundPlayer(null, key =>
					key == HitSoundPlayer.CabinetAudioResourceFolder + "HitTap"
					|| key == HitSoundPlayer.CabinetAudioResourceFolder + "Cabinet_Confirm" ? licensedClip : null))
				{
					Assert.That(player.ResolveClip(player.TapClip, true), Is.SameAs(licensedClip));
					Assert.That(player.ResolveClip(player.TapClip, false), Is.SameAs(player.TapClip));
					Assert.That(player.ResolveClip(player.SlideClip, true), Is.SameAs(player.SlideClip));
					Assert.That(player.CabinetCueClip(CabinetCue.Confirm), Is.SameAs(licensedClip));
					Assert.That(player.CabinetCueClip(CabinetCue.Result).name, Is.EqualTo("Cabinet_Result"));
				}
				Assert.That(licensedClip != null, Is.True, "The player does not own replacement assets");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(licensedClip);
			}
		}

		[Test]
		public void LibraryUsesEachSongsOwnCoverAndAPlaceholderForMissingArt()
		{
			var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".png");
			var image = new Texture2D(8, 4);
			var covers = new CoverArtLoader();
			try
			{
				File.WriteAllBytes(file, image.EncodeToPNG());
				var menu = new MenuUi(root.transform, camera);
				menu.SetCoverLoader(covers);
				menu.SetLibrary(new ContentIndex { Songs = new[] {
					new SongRecord { Title = "A", CoverPath = file }, new SongRecord { Title = "B" }
				} }, Path.GetTempPath(), "");
				menu.ShowPanel(UiPanel.Library);
				var first = menu.Root.Find("LibraryPanel/SongRow0/Cover").GetComponent<RawImage>();
				var second = menu.Root.Find("LibraryPanel/SongRow1/Cover").GetComponent<RawImage>();
				Assert.That(first.texture, Is.SameAs(covers.Load(file)));
				Assert.That(first.uvRect.width, Is.EqualTo(0.5f));
				Assert.That(second.texture, Is.Not.Null.And.Not.SameAs(first.texture));
			}
			finally
			{
				covers.Dispose();
				UnityEngine.Object.DestroyImmediate(image);
				File.Delete(file);
			}
		}

		[Test]
		public void MenuUiExposesHitSoundSettingAndTrackCoverFrame()
		{
			var uiRoot = new GameObject("UiRoot").transform;
			uiRoot.SetParent(root.transform, false);
			var menu = new MenuUi(uiRoot, camera);

			float deltaReceived = 0f;
			menu.HitSoundVolumeDelta = d => deltaReceived += d;

			Transform plusBtn = menu.Root.Find("SettingsPanel/Hit soundsPlus");
			Assert.That(plusBtn, Is.Not.Null);
			plusBtn.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Assert.That(deltaReceived, Is.GreaterThan(0f));

			Transform cover = menu.Root.Find("LibraryPanel/TrackCard/CoverFrame/TrackCover");
			Assert.That(cover, Is.Not.Null);
		}

		[Test]
		public void LanguageChangesTheActiveMenuAndKeepsSeparateButtonSoundAndMirrorControls()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Settings);
			var settingsPanel = menu.Root.Find("SettingsPanel");
			var songsTab = settingsPanel.Find("TopTabs/TabSongs/Label").GetComponent<UnityEngine.UI.Text>();
			string english = songsTab.text;
			menu.SetLanguage(1);
			Assert.That(songsTab.text, Is.Not.Empty.And.Not.EqualTo(english));
			string chinese = songsTab.text;
			foreach (char character in chinese)
				Assert.That(songsTab.font.HasCharacter(character), Is.True, $"Chinese glyph {character}");
			menu.SetLanguage(2);
			Assert.That(songsTab.text, Is.Not.Empty.And.Not.EqualTo(english).And.Not.EqualTo(chinese));
			foreach (char character in songsTab.text)
				Assert.That(songsTab.font.HasCharacter(character), Is.True, $"Japanese glyph {character}");
			Assert.That(menu.Current, Is.EqualTo(UiPanel.Settings));
			menu.SetLanguage(0);
			Assert.That(songsTab.text, Is.EqualTo(english));

			int languageDelta = 0;
			int mirrorToggles = 0;
			float keyVolumeDelta = 0f;
			float judgementVolumeDelta = 0f;
			menu.LanguageCycle = change => languageDelta += change;
			menu.MirrorRightToggle = () => mirrorToggles++;
			menu.ButtonSoundVolumeDelta = change => keyVolumeDelta += change;
			menu.HitSoundVolumeDelta = change => judgementVolumeDelta += change;
			void Click(string name) => settingsPanel.Find(name).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			Click("LanguagePlus");
			Click("Button volumeMinus");
			Click("Mirror right cabinetPlus");
			Assert.That(languageDelta, Is.EqualTo(1));
			Assert.That(mirrorToggles, Is.EqualTo(1));
			Assert.That(keyVolumeDelta, Is.LessThan(0f));
			Assert.That(judgementVolumeDelta, Is.Zero);
		}

		[Test]
		public void MaimaiRankAndDxStarsMatchOfficialThresholds()
		{
			Assert.That(GradePalette.GetRank(100.5000), Is.EqualTo("SSS+"));
			Assert.That(GradePalette.GetRank(100.0000), Is.EqualTo("SSS"));
			Assert.That(GradePalette.GetRank(99.5000), Is.EqualTo("SS+"));
			Assert.That(GradePalette.GetRank(97.0000), Is.EqualTo("S"));
			Assert.That(GradePalette.GetRank(94.0000), Is.EqualTo("AAA"));
			Assert.That(GradePalette.GetRank(80.0000), Is.EqualTo("A"));
			Assert.That(GradePalette.GetRank(45.0000), Is.EqualTo("D"));

			Assert.That(GradePalette.GetDxStars(97, 100), Is.EqualTo(5));
			Assert.That(GradePalette.GetDxStars(95, 100), Is.EqualTo(4));
			Assert.That(GradePalette.GetDxStars(93, 100), Is.EqualTo(3));
			Assert.That(GradePalette.GetDxStars(90, 100), Is.EqualTo(2));
			Assert.That(GradePalette.GetDxStars(85, 100), Is.EqualTo(1));
			Assert.That(GradePalette.GetDxStars(80, 100), Is.EqualTo(0));
			Assert.That(GradePalette.FormatDxStars(5), Is.EqualTo("★★★★★"));
		}

		[Test]
		public void NoteSpeedSettingControlsApproachDurationAndTouchHoldSpawnsFourPetals()
		{
			var materials = new VisualMaterialCache();
			var field = new NoteFieldRenderer(board, new SkinService(), UiTheme.Font, materials);
			// Slow speed (2.0 -> approach = 2.0s, fadeIn = 0.5s, lead = 2.5s) spawns earlier than default.
			field.SetSpeed(2.0f, 2.0f);

			var chart = new RhythmChart
			{
				Notes = new[]
				{
					new NoteDefinition
					{
						Id = 0,
						Kind = NoteKind.TouchHold,
						Location = new BoardLocation(SensorGroup.C, 0),
						Time = 3.0,
						Duration = 1.0
					}
				},
				EndTime = 4.5
			};

			field.Prepare(chart);
			field.Tick(1.2, new[] { new NoteState() }, 0.016f); // 1.8s before hit -> already spawned at speed 2.0

			Transform noteFieldRoot = board.Find("NoteField");
			int enabledPetals = 0;
			for (int i = 0; i < noteFieldRoot.childCount; i++)
			{
				Transform c = noteFieldRoot.GetChild(i);
				if (c.name.StartsWith("Arrow", StringComparison.Ordinal))
				{
					var sr = c.GetComponent<SpriteRenderer>();
					if (sr != null && sr.enabled)
						enabledPetals++;
				}
			}
			Assert.That(enabledPetals, Is.EqualTo(4));
		}

		[Test]
		public void ExTapPreservesExHaloOutlineDuringUpdate()
		{
			var materials = new VisualMaterialCache();
			var field = new NoteFieldRenderer(board, new SkinService(), UiTheme.Font, materials);

			var chart = new RhythmChart
			{
				Notes = new[]
				{
					new NoteDefinition
					{
						Id = 0,
						Kind = NoteKind.Tap,
						Location = new BoardLocation(SensorGroup.Tap, 0),
						Flags = NoteFlags.Ex,
						Time = 2.0
					}
				},
				EndTime = 2.5
			};

			field.Prepare(chart);
			field.Tick(1.9, new[] { new NoteState() }, 0.016f);

			Transform noteFieldRoot = board.Find("NoteField");
			SpriteRenderer outline = null;
			for (int i = 0; i < noteFieldRoot.childCount; i++)
			{
				var sr = noteFieldRoot.GetChild(i).GetComponent<SpriteRenderer>();
				if (sr != null && sr.enabled && sr.sortingOrder == 4)
				{
					outline = sr;
					break;
				}
			}
			Assert.That(outline, Is.Not.Null);
			Assert.That(outline.color.r, Is.EqualTo(NotePalette.ExHalo.r).Within(0.02f));
			Assert.That(outline.color.g, Is.EqualTo(NotePalette.ExHalo.g).Within(0.02f));
		}

		[Test]
		public void CabinetHudHidesDuplicateScoreButKeepsStatusAndPause()
		{
			var hud = new HudUi(root.transform, camera);
			hud.SetVisible(true);
			hud.SetCabinetHud(true);
			foreach (var name in new[] { "Title", "Achievement", "AchievementLabel", "Rank", "Dx", "Combo", "ComboMax" })
				Assert.That(hud.Root.Find(name).gameObject.activeSelf, Is.False, name);
			Assert.That(hud.Root.Find("Status").gameObject.activeInHierarchy, Is.True);
			Assert.That(hud.PauseCanvas.gameObject.activeInHierarchy, Is.True);
			hud.SetCabinetHud(false);
			Assert.That(hud.Root.Find("Achievement").gameObject.activeInHierarchy, Is.True);
		}

		[Test]
		public void CabinetFinishBannerReplacesComboOnlyForEarnedStreaks()
		{
			var visual = new BoardVisual(board);
			var banner = visual.Root.Find("CabinetFinish");
			Assert.That(visual.ShowCabinetFinishBanner(ClearStatus.Clear), Is.False);
			Assert.That(banner.gameObject.activeSelf, Is.False);
			Assert.That(visual.ShowCabinetFinishBanner(ClearStatus.FullCombo), Is.True);
			Assert.That(banner.GetComponent<TextMesh>().text, Is.EqualTo("FULL\nCOMBO"));
			var wave = visual.Root.Find("CabinetFinishWave0").GetComponent<MeshRenderer>();
			Assert.That(wave.enabled, Is.False);
			visual.AnimateCabinetFinishBanner(0.95f);
			Assert.That(wave.enabled, Is.True);
			visual.AnimateCabinetFinishBanner(2.2f);
			Assert.That(wave.enabled, Is.False);
			visual.UpdateCenterDisplay(default, true, true);
			Assert.That(visual.Root.Find("CenterDisplay").gameObject.activeSelf, Is.False);
			visual.HideCabinetFinishBanner();
			visual.UpdateCenterDisplay(default, true, true);
			Assert.That(banner.gameObject.activeSelf, Is.False);
			Assert.That(visual.Root.Find("CenterDisplay").gameObject.activeSelf, Is.True);
		}

		[Test]
		public void CabinetJudgementStripTracksLiveCountsAndHidesOffPlay()
		{
			var visual = new BoardVisual(board);
			var strip = visual.Root.Find("CabinetJudgementStrip");
			var score = new ScoreSnapshot { CriticalPerfect = 12, Perfect = 11, Great = 3, Good = 2, Miss = 1 };
			visual.UpdateCenterDisplay(in score, true);
			Assert.That(strip.gameObject.activeSelf, Is.False);
			visual.SetCabinetPlayfield(true);
			visual.UpdateCenterDisplay(in score, true, true, CabinetCenterMode.Off);
			Assert.That(strip.gameObject.activeInHierarchy, Is.True);
			var expected = new[] { "12", "11", "3", "2", "1" };
			for (int i = 0; i < expected.Length; i++)
				Assert.That(strip.Find($"Grade{i}/Count").GetComponent<TextMesh>().text, Is.EqualTo(expected[i]));
			visual.UpdateCenterDisplay(in score, false, true);
			Assert.That(strip.gameObject.activeSelf, Is.False);
			visual.UpdateCenterDisplay(in score, true, true);
			visual.ShowCabinetFinishBanner(ClearStatus.FullCombo);
			Assert.That(strip.gameObject.activeSelf, Is.False);
		}

		[Test]
		public void CabinetCenterModesDoNotReplaceTheNormalModeHud()
		{
			var visual = new BoardVisual(board);
			var center = visual.Root.Find("CenterDisplay");
			var sub = center.Find("CenterSub").GetComponent<TextMesh>();
			var score = new ScoreSnapshot { Combo = 16, Achievement = 30, AchievementFrom100 = 99.5,
				AchievementFrom101 = 100.5, DxScore = 43 };
			visual.UpdateCenterDisplay(in score, true, true, CabinetCenterMode.Type1);
			Assert.That(sub.text, Is.EqualTo("99.5000%"));
			Assert.That(center.Find("CenterCombo").gameObject.activeSelf, Is.False);
			visual.UpdateCenterDisplay(in score, true, true, CabinetCenterMode.Type2);
			Assert.That(sub.text, Is.EqualTo("100.5000%"));
			visual.UpdateCenterDisplay(in score, true, true, CabinetCenterMode.DxScore);
			Assert.That(sub.text, Is.EqualTo("DX 43"));
			visual.UpdateCenterDisplay(in score, true, true, CabinetCenterMode.Off);
			Assert.That(center.gameObject.activeSelf, Is.False);
			visual.UpdateCenterDisplay(in score, true, false, CabinetCenterMode.Off);
			Assert.That(center.gameObject.activeSelf, Is.True);
		}

		[Test]
		public void CabinetRimReplacesTheWideGuideButRespectsSkinArt()
		{
			var visual = new BoardVisual(board);
			var wide = visual.Root.Find("TapRing").GetComponent<MeshRenderer>();
			var thin = visual.Root.Find("CabinetJudgementRim").GetComponent<MeshRenderer>();
			Assert.That(wide.enabled && !thin.enabled, Is.True);
			visual.SetCabinetPlayfield(true);
			Assert.That(thin.enabled && !wide.enabled, Is.True);
			var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
			try
			{
				visual.SetSkinRing(sprite);
				Assert.That(!thin.enabled && !wide.enabled, Is.True);
				visual.SetSkinRing(null);
				Assert.That(thin.enabled && !wide.enabled, Is.True);
				visual.SetCabinetPlayfield(false);
				Assert.That(wide.enabled && !thin.enabled, Is.True);
			}
			finally { UnityEngine.Object.DestroyImmediate(sprite); }
		}

		[Test]
		public void BoardVisualUpdatesBackdropDimLedsAndCenterComboDisplayWithoutErrors()
		{
			var materials = new VisualMaterialCache();
			var visual = new BoardVisual(board, materials);
			visual.SetBackgroundDim(0.82f);
			visual.SetCenterDisplayVisible(true);
			visual.TriggerButtonLed(0, GradePalette.CriticalPerfect);
			visual.SetGlows(1UL << 8);
			visual.Tick(0.05f);

			var snapshot = new ScoreSnapshot { Combo = 42, Achievement = 100.25 };
			visual.UpdateCenterDisplay(in snapshot, playing: true);

			Transform center = visual.Root.Find("CenterDisplay");
			Assert.That(center, Is.Not.Null);
			Assert.That(center.gameObject.activeSelf, Is.True);
			Assert.That(center.Find("CenterCombo").GetComponent<TextMesh>().text, Is.EqualTo("42"));
			Assert.That(center.Find("CenterSub").GetComponent<TextMesh>().text, Does.Contain("SSS"));

			visual.UpdateCenterDisplay(in snapshot, playing: false);
			Assert.That(center.gameObject.activeSelf, Is.False);
		}

		[Test]
		public void SlideArrowsClearFromPlayerCheckpointProgress()
		{
			var materials = new VisualMaterialCache();
			var field = new NoteFieldRenderer(board, new SkinService(), UiTheme.Font, materials);

			var note = new NoteDefinition
			{
				Id = 0,
				Kind = NoteKind.Slide,
				Location = new BoardLocation(SensorGroup.Tap, 0),
				Time = 1.0,
				Duration = 2.0,
				Segments = new[]
				{
					new SlideSegmentDefinition
					{
						Shape = SlideShape.StraightLine,
						Vertices = new[] { new BoardLocation(SensorGroup.Tap, 4) }
					}
				}
			};
			AstroDX.Runtime.Geometry.SlidePathBaker.Bake(note);
			var chart = new RhythmChart { Notes = new[] { note }, EndTime = 3.5 };
			var state = new NoteState { Status = NoteStatus.Active, CheckpointIndex = 0 };

			field.Prepare(chart);
			// Even at time 2.5 (75% through duration), CheckpointIndex=0 keeps arrows visible for the player.
			field.Tick(2.5, new[] { state }, 0.016f);

			Transform noteFieldRoot = board.Find("NoteField");
			int visibleAtZero = CountActiveArrows(noteFieldRoot);
			Assert.That(visibleAtZero, Is.GreaterThan(3));

			// Advancing CheckpointIndex clears traversed arrows.
			state.CheckpointIndex = note.Geometry.Checkpoints.Length - 1;
			field.Tick(2.6, new[] { state }, 0.016f);
			int visibleAfterAdvance = CountActiveArrows(noteFieldRoot);
			Assert.That(visibleAfterAdvance, Is.LessThan(visibleAtZero));
		}

		[Test]
		public void ProceduralArtPacksAllShapesIntoSingleSharedAtlas()
		{
			Assert.That(ProceduralArt.AtlasTexture, Is.Not.Null);
			foreach (ProceduralArt.Shape shape in Enum.GetValues(typeof(ProceduralArt.Shape)))
			{
				Sprite sprite = ProceduralArt.Get(shape);
				Assert.That(sprite, Is.Not.Null, "Missing sprite for " + shape);
				Assert.That(sprite.texture, Is.SameAs(ProceduralArt.AtlasTexture), shape + " should share the single atlas texture");
				Assert.That(sprite.rect.width, Is.GreaterThan(0f));
				Assert.That(sprite.rect.height, Is.GreaterThan(0f));
			}
		}

		[Test]
		public void GraphicsQualityPresetsCustomTuningAndMenuWiringWork()
		{
			var settings = new AstroDXSettings();
			settings.ApplyGraphicsPreset((int)GraphicsQualityPreset.Low);
			Assert.That(settings.GraphicsQuality, Is.EqualTo((int)GraphicsQualityPreset.Low));
			Assert.That(settings.RenderScale, Is.EqualTo(0.85f).Within(0.001f));
			Assert.That(settings.MsaaLevel, Is.EqualTo(2));
			Assert.That(settings.FoveationLevel, Is.EqualTo(3));

			settings.ApplyGraphicsPreset((int)GraphicsQualityPreset.Ultra);
			Assert.That(settings.RenderScale, Is.EqualTo(1.15f).Within(0.001f));
			Assert.That(settings.MsaaLevel, Is.EqualTo(4));
			Assert.That(settings.FoveationLevel, Is.EqualTo(1));

			settings.RenderScale = 0.90f;
			settings.SyncGraphicsPresetFromValues();
			Assert.That(settings.GraphicsQuality, Is.EqualTo((int)GraphicsQualityPreset.Custom));

			Assert.That(AstroDXSettings.StepMsaa(4, 1), Is.EqualTo(1));
			Assert.That(AstroDXSettings.StepMsaa(1, 1), Is.EqualTo(2));
			Assert.That(AstroDXSettings.StepMsaa(2, 1), Is.EqualTo(4));

			var urpAsset = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
			try
			{
				settings.RenderScale = 0.95f;
				settings.MsaaLevel = 2;
				GraphicsQualityController.ApplyToPipelineAsset(urpAsset, settings);
				Assert.That(urpAsset.renderScale, Is.EqualTo(0.95f).Within(0.001f));
				Assert.That(urpAsset.msaaSampleCount, Is.EqualTo(2));
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(urpAsset);
			}

			var uiRoot = new GameObject("UiRootGraphicsTest").transform;
			uiRoot.SetParent(root.transform, false);
			var menu = new MenuUi(uiRoot, camera);
			int qualityDelta = 0, msaaDelta = 0, fovDelta = 0;
			float scaleDelta = 0f;
			menu.GraphicsQualityCycle = d => qualityDelta += d;
			menu.RenderScaleDelta = d => scaleDelta += d;
			menu.MsaaCycle = d => msaaDelta += d;
			menu.FoveationCycle = d => fovDelta += d;

			menu.Root.Find("SettingsPanel/GraphicsPlus").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			menu.Root.Find("SettingsPanel/Render scalePlus").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			menu.Root.Find("SettingsPanel/MSAAPlus").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
			menu.Root.Find("SettingsPanel/FoveationPlus").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();

			Assert.That(qualityDelta, Is.EqualTo(1));
			Assert.That(scaleDelta, Is.GreaterThan(0f));
			Assert.That(msaaDelta, Is.EqualTo(1));
			Assert.That(fovDelta, Is.EqualTo(1));
		}

		[Test]
		public void MajdataDirectoryPayloadBecomesNativeShopEntries()
		{
			// Shape taken from the live /api3/api/maichart/list payload: a bare JSON array of charts,
			// seven level slots each (0 and 6 reserved and empty), descriptions that contain braces and
			// escaped quotes, plus one unusable id that must be skipped without losing the rest.
			string payload = "[" +
				"{\"id\":\"3c6c9eff-2bc1-491a-a63f-eee8b72ef714\",\"title\":\"Transcend My Love\"," +
				"\"artist\":\"Sephid feat. aria\",\"designer\":\"Dororo\",\"description\":\"a {b} \\u0022c\\u0022 d\"," +
				"\"levels\":[\"\",\"4\",\"10\",\"11+\",\"13+\",\"\",\"\"],\"tags\":[\"DX\"],\"hash\":\"x\"}," +
				"{\"id\":\"a794accd-3c2e-4f5f-a2ab-ec2feadcea58\",\"title\":\"Clock Island\",\"artist\":\"\"," +
				"\"designer\":\"bbben\",\"levels\":[\"\",\"\",\"\",\"\",\"13\",\"14\",\"\"]}," +
				"{\"id\":\"not-a-guid\",\"title\":\"Broken\",\"artist\":\"x\",\"levels\":[]}]";

			var entries = CommunityChartCatalog.ParseMajdata(payload);

			Assert.That(entries, Has.Length.EqualTo(2), "charts with an unusable id are skipped");
			Assert.That(entries[0].Title, Is.EqualTo("Transcend My Love"));
			Assert.That(entries[0].Artist, Is.EqualTo("Sephid feat. aria"));
			Assert.That(entries[0].Id, Is.EqualTo(System.Guid.Parse("3c6c9eff-2bc1-491a-a63f-eee8b72ef714")));
			Assert.That(entries[0].Plan, Is.EqualTo(OnlineCatalog.DownloadPlan.None),
				"Majdata charts download through the recommendation id, not a shop plan");
			Assert.That(entries[0].Difficulties, Has.Count.EqualTo(4), "empty level slots are not difficulties");
			Assert.That(entries[0].Difficulties[0].Name, Is.EqualTo("Basic"));
			Assert.That(entries[0].Difficulties[0].Level, Is.EqualTo("4"));
			Assert.That(entries[0].Difficulties[3].Name, Is.EqualTo("Master"));
			Assert.That(entries[0].Difficulties[3].Level, Is.EqualTo("13+"));
			// An empty artist falls back to the charter's designer rather than an empty line.
			Assert.That(entries[1].Artist, Is.EqualTo("bbben"));
			Assert.That(entries[1].Difficulties[0].Name, Is.EqualTo("Master"));
			Assert.That(entries[1].Difficulties[1].Name, Is.EqualTo("Re:Master"));
			Assert.That(entries[1].Difficulties[1].Level, Is.EqualTo("14"));
		}

		[Test]
		public void ScreenSectorsLightTheJudgementLaneAndBootInSequence()
		{
			var materials = new VisualMaterialCache();
			var visual = new BoardVisual(board, materials);
			Transform overlay = visual.Root.Find("ScreenOverlay");

			var sector3 = overlay.Find("ScreenSector3").GetComponent<MeshRenderer>();
			Assert.That(sector3.enabled, Is.False, "panel mode has no judgement lanes");
			visual.FlashScreenSector(3, new Color(1f, 0.9f, 0.3f, 1f));
			visual.Tick(0.02f);
			Assert.That(sector3.enabled, Is.False, "a judgement cannot light a lane that is not up");

			visual.SetScreenMode(true);
			var lane0 = overlay.Find("ScreenSector0").GetComponent<MeshRenderer>();
			var lane7 = overlay.Find("ScreenSector7").GetComponent<MeshRenderer>();
			visual.Tick(0.02f);
			Assert.That(lane0.enabled, Is.True, "boot lights the first lane");
			Assert.That(lane7.enabled, Is.False, "and walks the ring rather than flashing it all");
			visual.Tick(0.70f);
			Assert.That(lane0.enabled, Is.False, "the self-test parks every lane when done");

			visual.FlashScreenSector(3, new Color(1f, 0.9f, 0.3f, 1f));
			visual.Tick(0.01f);
			Assert.That(sector3.enabled, Is.True, "a judgement lights its own lane");
			visual.Tick(0.40f);
			Assert.That(sector3.enabled, Is.False, "and the lane fades");
		}

		[Test]
		public void FloatingMenuUsesAnIndependentConsolePlane()
		{
			var menu = new MenuUi(root.transform, camera);
			var quickNav = menu.Root.Find("QuickNav").gameObject;
			Assert.That(quickNav.activeSelf, Is.False);
			Assert.That(quickNav.transform.Find("Navigation/QuickSongs"), Is.Not.Null);
			Assert.That(quickNav.transform.Find("Navigation/QuickSkins"), Is.Not.Null);
			Assert.That(quickNav.transform.Find("Navigation/QuickSettings"), Is.Not.Null);
			Assert.That(quickNav.transform.Find("Navigation/QuickBack"), Is.Not.Null);
			Assert.That(menu.ConsoleCanvas, Is.Not.SameAs(menu.Canvas));
			Assert.That(quickNav.transform.localRotation.eulerAngles.x, Is.EqualTo(54f).Within(0.01f));
			Assert.That(quickNav.transform.localPosition.z, Is.LessThan(0f), "console sits nearer the player");

			menu.ShowPanel(UiPanel.Settings);
			menu.SetSpatialMenu(true);
			Assert.That(quickNav.activeSelf, Is.True);
			var audio = quickNav.transform.Find("SettingsActions/Category1").GetComponent<Button>();
			audio.onClick.Invoke();
			Assert.That(menu.Root.Find("SettingsPanel/CategoryTitle").GetComponent<Text>().text, Is.EqualTo("Audio"));

			menu.Root.Find("SettingsPanel/EditPause").GetComponent<Button>().onClick.Invoke();
			Assert.That(quickNav.activeSelf, Is.False, "the placement editor is modal");
			menu.Root.Find("SettingsPanel/LayoutEditor/Done").GetComponent<Button>().onClick.Invoke();
			Assert.That(quickNav.activeSelf, Is.True);

			menu.ShowPanel(UiPanel.None);
			Assert.That(quickNav.activeSelf, Is.False, "no floating buttons during a song");
			menu.ShowPanel(UiPanel.Library);
			Assert.That(quickNav.activeSelf, Is.True);
			Assert.That(quickNav.transform.Find("LibraryActions").gameObject.activeSelf, Is.True);
			Assert.That(quickNav.transform.Find("SettingsActions").gameObject.activeSelf, Is.False);
			menu.SetSpatialMenu(false);
			Assert.That(quickNav.activeSelf, Is.False, "the maimai display stays on one plane");

			// The setting is a two-stop stepper and the row names the current stop.
			var settings = new AstroDXSettings { DisplayMode = 0, BoardRadius = 0.5f };
			menu.ShowPanel(UiPanel.Settings);
			menu.SetSettingsValues(settings, string.Empty);
			Transform row = menu.Root.Find("SettingsPanel/Display modeSurface");
			Assert.That(row, Is.Not.Null, "the display mode row exists");
			Assert.That(menu.Root.Find("SettingsPanel/Display modeValue/Label").GetComponent<UnityEngine.UI.Text>().text,
				Is.EqualTo("Panel"));
			settings.DisplayMode = 1;
			menu.SetSettingsValues(settings, string.Empty);
			Assert.That(menu.Root.Find("SettingsPanel/Display modeValue/Label").GetComponent<UnityEngine.UI.Text>().text,
				Is.EqualTo("Screen"));
		}

		[Test]
		public void ConsoleCoinAndStartShareTheMainPanelsCredits()
		{
			const string costKey = "AstroDX.CoinCost";
			const string valueKey = "AstroDX.CoinValue";
			bool hadCost = PlayerPrefs.HasKey(costKey), hadValue = PlayerPrefs.HasKey(valueKey);
			int oldCost = PlayerPrefs.GetInt(costKey), oldValue = PlayerPrefs.GetInt(valueKey);
			try
			{
				PlayerPrefs.SetInt(costKey, 2);
				PlayerPrefs.SetInt(valueKey, 1);
				var menu = new MenuUi(root.transform, camera);
				menu.SetSpatialMenu(true);
				menu.ShowPanel(UiPanel.Library);
				menu.SetLibrary(new ContentIndex { Songs = new[] { new SongRecord
				{
					Id = "console-chart", Title = "Console chart",
					Difficulties = new[] { new DifficultyRecord { Index = 1, Name = "Basic" } }
				} } }, "/tmp", "");
				menu.Root.Find("LibraryPanel/SongRow0").GetComponent<Button>().onClick.Invoke();
				var main = menu.Root.Find("LibraryPanel/TrackCard");
				var console = menu.ConsoleCanvas.transform.Find("LibraryActions");
				var start = console.Find("Start").GetComponent<Button>();
				Assert.That(start.interactable, Is.False);
				console.Find("InsertCoin").GetComponent<Button>().onClick.Invoke();
				Assert.That(menu.Credits, Is.EqualTo(1));
				Assert.That(start.interactable, Is.False);
				main.Find("InsertCoin").GetComponent<Button>().onClick.Invoke();
				Assert.That(start.interactable, Is.True);
				Assert.That(console.Find("InsertCoin/Label").GetComponent<Text>().text,
					Is.EqualTo(main.Find("InsertCoin/Label").GetComponent<Text>().text));

				int starts = 0;
				menu.StartChartRequested = (_, _) => starts++;
				start.onClick.Invoke();
				Assert.That(starts, Is.EqualTo(1));
				Assert.That(menu.Credits, Is.Zero);
				Assert.That(start.interactable, Is.False);
			}
			finally
			{
				if (hadCost) PlayerPrefs.SetInt(costKey, oldCost); else PlayerPrefs.DeleteKey(costKey);
				if (hadValue) PlayerPrefs.SetInt(valueKey, oldValue); else PlayerPrefs.DeleteKey(valueKey);
			}
		}

		[Test]
		public void ScreenModeDressesThePlayfieldAsADisplayAndAnimatesTheDeck()
		{
			var materials = new VisualMaterialCache();
			var visual = new BoardVisual(board, materials);

			Transform overlay = visual.Root.Find("ScreenOverlay");
			Assert.That(overlay, Is.Not.Null, "the playfield owns the screen furniture");
			Assert.That(overlay.gameObject.activeSelf, Is.False, "panel mode shows no display rim or banner");

			visual.SetScreenMode(true);
			Assert.That(overlay.gameObject.activeSelf, Is.True);
			Assert.That(overlay.Find("ScreenRim"), Is.Not.Null, "a display has a rim");
			Assert.That(overlay.Find("ScreenFlash"), Is.Not.Null, "judgements wash the face");
			Assert.That(overlay.Find("ScreenSweep"), Is.Not.Null, "breaks sweep a scan band");
			Assert.That(overlay.Find("ScreenBannerBack"), Is.Not.Null, "a track banner needs a plate");
			Assert.That(overlay.Find("ScreenBanner"), Is.Not.Null);

			// Boot: the scan band starts below the field and travels up it.
			Transform sweep = overlay.Find("ScreenSweep");
			visual.Tick(0.01f);
			float startY = sweep.localPosition.y;
			Assert.That(startY, Is.LessThan(-1f), "the boot sweep starts under the field");
			visual.Tick(0.20f);
			Assert.That(sweep.localPosition.y, Is.GreaterThan(startY), "and climbs");
			visual.Tick(0.30f);
			Assert.That(sweep.GetComponent<MeshRenderer>().enabled, Is.False, "then parks off-screen");

			// A judgement flashes the rim; the flash must land and then clear.
			var rim = (MeshRenderer)overlay.Find("ScreenRim").GetComponent<MeshRenderer>();
			visual.FlashScreenEdge(new Color(1f, 0.85f, 0.25f, 1f));
			visual.Tick(0.01f);
			Assert.That(rim.enabled, Is.True, "the rim answers the judgement");
			visual.Tick(1.0f);
			Assert.That(rim.enabled, Is.True, "and keeps its idle breath instead of vanishing");

			// The track banner names what just took the screen, then leaves.
			var banner = (MeshRenderer)overlay.Find("ScreenBanner").GetComponent<MeshRenderer>();
			visual.PlayScreenBanner("True Love Song", "Master 13+", new Color(0.2f, 0.45f, 0.85f, 1f));
			Assert.That(overlay.Find("ScreenBanner").GetComponent<TextMesh>().text,
				Is.EqualTo("True Love Song\nMaster 13+"));
			visual.Tick(0.05f);
			Assert.That(banner.enabled, Is.True);
			visual.Tick(1.80f);
			Assert.That(banner.enabled, Is.False, "the banner clears itself");


			// Reduced effects: no breath, a much smaller pulse, and no whole-face wash at all.
			var rimRenderer = overlay.Find("ScreenRim").GetComponent<MeshRenderer>();
			var props = new MaterialPropertyBlock();
			visual.SetScreenMode(true);
			visual.SetReducedEffects(true);
			visual.FlashScreenEdge(new Color(1f, 0.2f, 0.2f, 1f), 1f);
			visual.Tick(0.02f);
			rimRenderer.GetPropertyBlock(props);
			float reducedAlpha = props.GetColor(ShaderProperty.Color).a;
			Assert.That(reducedAlpha, Is.InRange(0.30f, 0.45f), "reduced effects dims the judgement pulse");
			Assert.That(overlay.Find("ScreenFlash").GetComponent<MeshRenderer>().enabled, Is.False,
				"reduced effects drops the whole-face wash");

			visual.SetReducedEffects(false);
			visual.FlashScreenEdge(new Color(1f, 0.2f, 0.2f, 1f), 1f);
			visual.Tick(0.02f);
			rimRenderer.GetPropertyBlock(props);
			Assert.That(props.GetColor(ShaderProperty.Color).a, Is.GreaterThan(0.55f),
				"the full pulse answers a hit when effects are on");
			Assert.That(overlay.Find("ScreenFlash").GetComponent<MeshRenderer>().enabled, Is.True);
			visual.SetScreenMode(false);
			Assert.That(overlay.gameObject.activeSelf, Is.False, "panel mode puts the display away");
		}

		[Test]
		public void SettingsRowsStayInsideTheirCardsAndTheSizeShowsTheOfficialFactor()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.ShowPanel(UiPanel.Settings);

			// Every stepper row is laid out from one y per column; a row that grows past the
			// card's lower edge silently overlaps the status text underneath it.
			var card = (RectTransform)menu.Root.Find("SettingsPanel/CabinetSettingsCard");
			Rect cardBox = card.rect;
			cardBox.position += card.anchoredPosition;
			int rows = 0;
			foreach (Transform child in menu.Root.Find("SettingsPanel"))
			{
				if (!child.name.EndsWith("Surface", StringComparison.Ordinal))
					continue;
				var row = (RectTransform)child;
				Rect box = row.rect;
				box.position += row.anchoredPosition;
				rows++;
				Assert.That(box.yMin, Is.GreaterThanOrEqualTo(cardBox.yMin),
					$"row {child.name} hangs below the settings card");
				Assert.That(box.yMax, Is.LessThanOrEqualTo(cardBox.yMax),
					$"row {child.name} pokes above the settings card");
			}
			Assert.That(rows, Is.GreaterThan(0), "no setting rows were built");

			var settings = new AstroDXSettings { BoardRadius = 0.5f };
			menu.SetSettingsValues(settings, "ok");
			string size = menu.Root.Find("SettingsPanel/Board radiusValue/Label").GetComponent<UnityEngine.UI.Text>().text;
			// Metres plus the factor against the real cabinet: 0.5 m / 0.3226 m ~= 1.55.
			Assert.That(size, Does.Contain("m").And.Contain("×"));
			Assert.That(size, Does.Contain("1.55"));
			Assert.That(menu.Root.Find("SettingsPanel/Board radiusMinus"), Is.Not.Null);
			Assert.That(menu.Root.Find("SettingsPanel/Board radiusPlus"), Is.Not.Null);
		}


		[Test]
		public void SelectedCardShowsTheStoredPersonalBestForThatDifficulty()
		{
			string dir = Path.Combine(Path.GetTempPath(), "astrodx-best-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			try
			{
				var diffs = new[] { new DifficultyRecord { Index = 5, Name = "Master", Level = "13" } };
				var song = new SongRecord { Id = "best", Directory = "/tmp/best-song", Title = "Best song", Artist = "A", Difficulties = diffs };

				var menu = new MenuUi(root.transform, camera);
				menu.SetLibrary(new ContentIndex { Songs = new[] { song } }, "/tmp", "Ready");
				menu.ShowPanel(UiPanel.Library);
				Transform summary = menu.Root.Find("LibraryPanel/TrackCard/SelectedChart");
				Assert.That(summary, Is.Not.Null);
				// Nothing stored yet: the card must not invent a record.
				Assert.That(summary.GetComponent<UnityEngine.UI.Text>().text, Does.Not.Contain("BEST"));

				// Store one for exactly this song directory and difficulty name, then reload it.
				var scores = new ScoreRecords();
				scores.Load(dir);
				var run = new ScoreSnapshot { DxScore = 1000, MaxDxScore = 1000, MaxCombo = 100, TotalNotes = 100 };
				Assert.That(scores.Submit(song.Directory, diffs[0].Name, in run, 98.75, true, false), Is.True);

				var reloaded = new ScoreRecords();
				reloaded.Load(dir);
				menu.SetRecords(reloaded);
				Assert.That(summary.GetComponent<UnityEngine.UI.Text>().text, Does.Contain("BEST 98.75%"));

				// A record on another chart must not leak into this one.
				var other = new MenuUi(root.transform, camera);
				other.SetLibrary(new ContentIndex { Songs = new[] { song } }, "/tmp", "Ready");
				other.ShowPanel(UiPanel.Library);
				var empty = new ScoreRecords();
				empty.Load(Path.Combine(dir, "empty"));
				other.SetRecords(empty);
				Assert.That(other.Root.Find("LibraryPanel/TrackCard/SelectedChart").GetComponent<UnityEngine.UI.Text>().text,
					Does.Not.Contain("BEST"));
			}
			finally
			{
				if (Directory.Exists(dir))
					Directory.Delete(dir, recursive: true);
			}
		}


		static int CountActiveArrows(Transform noteFieldRoot)
		{
			int count = 0;
			for (int i = 0; i < noteFieldRoot.childCount; i++)
			{
				Transform c = noteFieldRoot.GetChild(i);
				if (c.name.StartsWith("Arrow", StringComparison.Ordinal))
				{
					var sr = c.GetComponent<SpriteRenderer>();
					if (sr != null && sr.enabled)
						count++;
				}
			}
			return count;
		}

		static SpriteRenderer FindActiveSprite(Transform parent, string namePrefix)
		{
			for (int i = 0; i < parent.childCount; i++)
			{
				Transform c = parent.GetChild(i);
				if (c.name.StartsWith(namePrefix, StringComparison.Ordinal))
				{
					var sr = c.GetComponent<SpriteRenderer>();
					if (sr != null && sr.enabled)
						return sr;
				}
			}
			return null;
		}
	
		/// <summary>
		///     The catalog body exactly as the INOTE page ships it: a JSON string literal, so every
		///     quote inside it is backslash-escaped and the extractor decodes it before the brace scan.
		/// </summary>
		static string InoteCatalogBody() => "{\"entries\":[{\"id\":\"10-love-joy\",\"slug\":\"10\",\"title\":\"LOVE & JOY\",\"artist\":\"Yoko\"},{\"id\":\"58-wq2z-av7\",\"slug\":\"12061\",\"title\":\"XODUS\",\"artist\":\"SECRET\"}]}";


		/// <summary>Wraps a body in the escaped flight-chunk string literal the page emits.</summary>
		static string FlightChunk(string label, string body)
		{
			const char Esc = (char)92, Q = (char)34;
			// Same shape as the page: push([1,"2d:[\"<escaped body>\"]")
			return "<script>self.__next_f.push([1," + Q + label + "[" +
				body.Replace(Q.ToString(), Esc.ToString() + Q) + "]" + Q + "])" + "</script>";
		}
	
	
	
	
	
}
}
