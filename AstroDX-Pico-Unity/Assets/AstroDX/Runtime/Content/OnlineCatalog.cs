using System;
using System.Collections.Generic;
using System.Globalization;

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

		/// <summary>
		///     One shop chart. The factories are the only places that fill the table in, so every
		///     constructor keeps returning a non-null <see cref="Difficulties"/> list.
		/// </summary>
		internal sealed class Entry
		{
			public readonly Guid Id;
			public readonly string Title;
			public readonly string Artist;
			public readonly string BrowserUrl;
			public string CoverUrl { get; private set; }

			internal Entry WithCover(string url)
			{
				if (Uri.TryCreate(url, UriKind.Absolute, out var image) &&
				    image.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(image.UserInfo))
					CoverUrl = image.AbsoluteUri;
				return this;
			}

			/// <summary>Stable identity across rescans, e.g. "inote:12061" or "talobot:True Love Song".</summary>
			public readonly string Key;
			/// <summary>Where the game downloads the chart, when <see cref="Plan"/> is not <see cref="DownloadPlan.None"/>.</summary>
			public readonly string DownloadUrl;
			/// <summary>The shop's own difficulty table, in its slot order, never null.</summary>
			public IReadOnlyList<Difficulty> Difficulties;
			public readonly DownloadPlan Plan;

			public Entry(string id, string title, string artist, params Difficulty[] difficulties)
			{
				Id = Guid.Parse(id);
				CoverUrl = MajdataOnlineDownload.CoverUrl(Id);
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

			/// <summary>A browser-handled shop entry that still knows its difficulties.</summary>
			internal static Entry Browser(string title, string artist, string browserUrl,
				IReadOnlyList<Difficulty> difficulties)
			{
				var entry = new Entry(title, artist, browserUrl);
				entry.Difficulties = difficulties ?? Array.Empty<Difficulty>();
				return entry;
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

			/// <summary>A shop chart the game fetches itself, carrying the shop's difficulty table.</summary>
			internal static Entry Catalog(string key, string title, string artist, string browserUrl,
				DownloadPlan plan, string downloadUrl, IReadOnlyList<Difficulty> difficulties)
			{
				var entry = new Entry(key, title, artist, browserUrl, plan, downloadUrl);
				entry.Difficulties = difficulties ?? Array.Empty<Difficulty>();
				return entry;
			}
		}

		/// <summary>
		///     Numeric weight of a maimai level string, used only for ordering and band filters -
		///     never shown. "13" is 13.0, "13+" is 13.6 (a plus sits above every plain decimal, so
		///     it maps to the next integer's .6), "13?" sorts as 13.2, and anything without a
		///     finite non-negative base number - blank, garbage, negative, NaN, infinity - is 0.0:
		///     the unknown sentinel, which both browse sorts park last and every band rejects.
		///     Trailing markers are decoration: at most one counts, and a plus outranks a question
		///     mark, so "13+?" keeps the 13.6 plus weight and a question mark never invents a plus.
		/// </summary>
		internal static double LevelValue(string level)
		{
			if (string.IsNullOrWhiteSpace(level))
				return 0.0;
			string text = level.Trim();
			int end = text.Length;
			while (end > 0 && (text[end - 1] == '+' || text[end - 1] == '?'))
				end--;
			string markers = text.Substring(end);
			if (!double.TryParse(text.Substring(0, end).TrimEnd(), NumberStyles.Float,
				    CultureInfo.InvariantCulture, out double value) ||
			    !IsFinite(value) || value < 0.0)
				return 0.0;
			if (markers.IndexOf('+', StringComparison.Ordinal) >= 0)
				return Math.Floor(value) + 0.6;
			return markers.IndexOf('?', StringComparison.Ordinal) >= 0 ? value + 0.2 : value;
		}

		static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

		/// <summary>Level bands the shop lists and the library can be filtered by; 0 is everything.</summary>
		internal const int MaxLevelBand = 7;

		/// <summary>
		///     The filter bands behind <see cref="BandLabel"/>. The edges follow maimai's display levels:
		///     a chart rated 14.0-14.5 shows "14" and 14.6-14.9 shows "14+", so <see cref="LevelValue"/>
		///     maps a plain decimal straight into its band. Keep in sync with the UI's own band list in
		///     Presentation/ChartBrowseQuery. 0 is the unknown weight and no band but 0 may claim it.
		/// </summary>
		internal static bool InLevelBand(double value, int band) => band switch
		{
			0 => true,
			1 => value >= 1.0 && value < 7.0,
			2 => value >= 7.0 && value < 10.0,
			3 => value >= 10.0 && value < 12.0,
			4 => value >= 12.0 && value < 13.0,
			5 => value >= 13.0 && value < 14.0,
			6 => value >= 14.0 && value < 14.6,
			7 => value >= 14.6,
			_ => true,
		};

		internal static string BandLabel(int band) => band switch
		{
			0 => "ALL",
			1 => "1-6",
			2 => "7-9",
			3 => "10-11",
			4 => "12",
			5 => "13",
			6 => "14",
			7 => "14+",
			_ => "ALL",
		};

		/// <summary>
		///     Display name for a difficulty slot, shared by every shop: Easy is 1 and Re:Master 6, as
		///     in maidata's &amp;lv_N keys; 7 is the design's own Original slot. Unknown slots keep a
		///     readable "SlotN" label instead of an empty one. The name travels with the payload, so it
		///     wins over this table wherever the shop sends one.
		/// </summary>
		internal static string SlotName(int slot) => slot switch
		{
			1 => "Easy",
			2 => "Basic",
			3 => "Advanced",
			4 => "Expert",
			5 => "Master",
			6 => "Re:Master",
			7 => "Original",
			_ => "Slot" + slot,
		};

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
