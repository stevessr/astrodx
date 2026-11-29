using System;
using System.Collections.Generic;

namespace AstroDX.Runtime.Content
{
	internal static class OnlineCatalog
	{
		internal readonly struct Difficulty
		{
			public readonly string Name;
			public readonly string Level;

			public Difficulty(string name, string level)
			{
				Name = name;
				Level = level;
			}
		}

		/// <summary>How the game fetches one community chart when the shop exposes a direct file.</summary>
		internal enum DownloadPlan
		{
			/// <summary>No direct file: the browser handles the download (Majdata recommended list aside).</summary>
			None,
			/// <summary>A single .adx ZIP archive (TaloBot).</summary>
			Archive,
			/// <summary>maidata.txt plus a separate audio file, packed into an .adx archive (INOTE).</summary>
			MaidataTrack,
			/// <summary>A single-song archive that the shop builds on request (AWMC).</summary>
			ShopArchive,
		}

		internal sealed class Entry
		{
			public readonly Guid Id;
			public readonly string Title;
			public readonly string Artist;
			public readonly string BrowserUrl;
			public readonly IReadOnlyList<Difficulty> Difficulties;

			/// <summary>Stable identity across rescans, e.g. "inote:12061" or "talobot:True Love Song".</summary>
			public readonly string Key;
			/// <summary>Where the game downloads the chart, when <see cref="Plan"/> is not <see cref="DownloadPlan.None"/>.</summary>
			public readonly string DownloadUrl;
			public readonly DownloadPlan Plan;

			public Entry(string id, string title, string artist, params Difficulty[] difficulties)
			{
				Id = Guid.Parse(id);
				Title = title;
				Artist = artist;
				Difficulties = Array.AsReadOnly(difficulties);
			}

			/// <summary>Browser-handled shop entry.</summary>
			public Entry(string title, string artist, string browserUrl)
			{
				Title = title;
				Artist = artist;
				BrowserUrl = browserUrl;
				Difficulties = Array.Empty<Difficulty>();
			}

			/// <summary>Shop entry with a direct download plan.</summary>
			public Entry(string key, string title, string artist, string browserUrl,
				DownloadPlan plan, string downloadUrl)
			{
				Title = title;
				Artist = artist;
				BrowserUrl = browserUrl;
				Key = key;
				Plan = plan;
				DownloadUrl = downloadUrl;
				Difficulties = Array.Empty<Difficulty>();
			}
		}

		// Keep the recommended charts in the same order as docs/online-import/catalog.js.
		public static IReadOnlyList<Entry> Entries { get; } = Array.AsReadOnly(new Entry[]
		{
			new("3c6c9eff-2bc1-491a-a63f-eee8b72ef714", "Transcend My Love", "Sephid feat. aria",
				new("Basic", "4"), new("Advanced", "10"), new("Expert", "11+"), new("Master", "13+")),
			new("a794accd-3c2e-4f5f-a2ab-ec2feadcea58", "时钟流转之岛", "bbben",
				new Difficulty("Master", "13+")),
			new("5f6a85c6-f55a-4583-b610-1cf44c4ebd58", "EX-AID", "DJ MOMO",
				new("Expert", "9+"), new("Master", "14")),
			new("704320ed-3caf-46d1-bcb2-cc9b8bd427c1", "Ποσειδών", "1112 vs. Star",
				new("Basic", "4"), new("Advanced", "8+"), new("Expert", "13"), new("Master", "14")),
			new("85322e22-f502-465c-806a-dce60d3d0922", "宇宙夢中", "汪ワンー feat. 東條空助",
				new Difficulty("Master", "13+")),
			new("c6a074d4-fe49-4c15-ba5d-833049a60abf", "風の種", "KeyLord",
				new Difficulty("Master", "13")),
			new("cc60ff4d-9588-4583-ab98-3053dea43b55", "王道偶像.mp5", "bbben",
				new("Expert", "10+"), new("Master", "13")),
			new("3f3ef214-a14f-48dc-a093-e09998e67b2b", "MajTitle", "bbben",
				new Difficulty("Master", "13")),
			new("1b7b06dc-924c-452d-8e0b-b7d548cb7720", "Sempre Vivacissimo", "Polymath9",
				new("Expert", "13"), new("Master", "14+")),
			new("9c53e5a5-66de-493d-b83d-be2e15f5e4e3", "Memories in the Dusk", "FreshP & DJ Momo",
				new Difficulty("Re:Master", "14")),
			new("529eb3fb-54f6-40fc-ab41-709f40ae7bff", "ずんだオーバーダンス", "魔法使いシラガ",
				new Difficulty("Re:Master", "13+")),
			new("1b6afdc7-77b8-4972-bb63-4c3a1b88fd41", "STELLA★FORTUNA", "Foodbot vs. Kyotsugyon",
				new Difficulty("Expert", "13+")),
			new("48a16cb0-eee2-47a3-a1d9-7c747087c4ce", "epitaxy", "Camellia",
				new Difficulty("Master", "14")),
			new("802b6b06-f2be-4199-abd5-b0d286eb89cb", "Elevator", "Eliminate",
				new Difficulty("Master", "14"))
		});
	}
}
