using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Tests
{
	/// <summary>
	///     Maimai presentation touches: the card's difficulty header eases into the official
	///     accent of the chart you picked, the jacket slides across the disc in the direction
	///     you moved, and an idle menu breathes on a slow sine instead of standing frozen.
	/// </summary>
	public sealed class MaimaiPresentationRegressionTests
	{
		GameObject root;
		Camera camera;

		[SetUp]
		public void SetUp()
		{
			root = new GameObject("Maimai presentation");
			camera = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(root);
			Object.DestroyImmediate(camera.gameObject);
		}

		static SongRecord[] Songs(int count)
		{
			var songs = new SongRecord[count];
			for (int i = 0; i < count; i++)
				songs[i] = new SongRecord { Id = i.ToString(), Title = "Song " + i.ToString("D2") };
			return songs;
		}

		[Test]
		public void DifficultyHeaderEasesIntoTheOfficialAccent()
		{
			var menu = new MenuUi(root.transform, camera);
			var songs = Songs(2);
			songs[0].Difficulties = new[] { new DifficultyRecord { Index = 5, Name = "Master", Level = "13" } };
			songs[1].Difficulties = new[] { new DifficultyRecord { Index = 2, Name = "Basic", Level = "5" } };
			menu.SetLibrary(new ContentIndex { Songs = songs }, "/tmp", "ok");
			menu.ShowPanel(UiPanel.Library);
			Text header = menu.Root.Find("LibraryPanel/TrackCard/DifficultyTitle").GetComponent<Text>();
			Color ink = header.color;

			menu.SelectSong(0); // Master
			menu.TickMenuAnimations(0.09f); // half the accent time
			Color mid = header.color;
			Assert.That(mid, Is.Not.EqualTo(ink), "the header leaves the ink colour");

			menu.TickMenuAnimations(0.09f);
			Assert.That(header.color, Is.EqualTo(MenuUi.DifficultyAccent(5)),
				"the header lands on the Master accent");

			menu.SelectSong(1); // Basic
			for (int i = 0; i < 20; i++)
				menu.TickMenuAnimations(1f / 60f);
			Assert.That(header.color, Is.EqualTo(MenuUi.DifficultyAccent(2)),
				"picking a Basic chart turns the header Basic green");
		}

		[Test]
		public void CoverSlidesInAndSettlesAtItsRestSlot()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.SetLibrary(new ContentIndex { Songs = Songs(3) }, "/tmp", "ok");
			menu.ShowPanel(UiPanel.Library);
			var cover = (RectTransform)menu.Root.Find("LibraryPanel/TrackCard/CoverFrame/TrackCover");
			menu.SelectSong(0);
			Vector2 rest = cover.anchoredPosition;

			menu.SelectSong(2); // forward
			Assert.That(cover.anchoredPosition.x, Is.GreaterThan(rest.x), "a forward move slides from the right");

			for (int i = 0; i < 20; i++)
				menu.TickMenuAnimations(1f / 60f);
			Assert.That(cover.anchoredPosition, Is.EqualTo(rest), "the jacket settles on its rest slot");

			menu.SelectSong(0); // backward
			Assert.That(cover.anchoredPosition.x, Is.LessThan(rest.x), "a backward move slides from the left");
		}

		[Test]
		public void IdleMenuBreathesAndStopsOnInteraction()
		{
			var menu = new MenuUi(root.transform, camera);
			menu.SetLibrary(new ContentIndex { Songs = Songs(2) }, "/tmp", "ok");
			menu.ShowPanel(UiPanel.Library);
			Quaternion rest = menu.Root.rotation;

			for (int i = 0; i < 195; i++) // delay plus a clear quarter-period sample
				menu.TickMenuAnimations(1f / 60f);
			float angle = Mathf.DeltaAngle(rest.eulerAngles.z, menu.Root.eulerAngles.z);
			Assert.That(Mathf.Abs(angle), Is.GreaterThan(0.05f), "an idle menu starts to breathe");

			menu.SelectSong(1);
			Assert.That(Quaternion.Angle(rest, menu.Root.rotation), Is.EqualTo(0f).Within(0.001f),
				"interaction stops the breath immediately");
		}
	}
}
