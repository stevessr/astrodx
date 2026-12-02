using System;
using System.Collections.Generic;
using AstroDX.Runtime.Content;

namespace AstroDX.Runtime.Presentation
{
	internal enum ChartListSort { Source, Title, Artist, LevelAscending, LevelDescending, HighestRated, MostDownloaded, MostCommented }

	/// <summary>
	///     Shared, allocation-on-change query for local and online lists. A song matches when one
	///     of its charts satisfies both the difficulty and the level band: its hardest chart must
	///     not hide an easier playable chart. Returned indices always address the original source.
	/// </summary>
	internal sealed class ChartBrowseQuery
	{
		string _search = string.Empty;
		string[] _terms = Array.Empty<string>();
		public int Difficulty;
		public int LevelBand;
		public ChartListSort Sort;
		public bool HasChartFilter => Difficulty != 0 || LevelBand != 0;
		public string Search
		{
			get => _search;
			set
			{
				_search = (value ?? string.Empty).Trim();
				_terms = _search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
			}
		}

		public bool MatchesText(string title, string artist)
		{
			foreach (string term in _terms)
				if (!Contains(title, term) && !Contains(artist, term)) return false;
			return true;
		}

		static bool Contains(string text, string term) =>
			!string.IsNullOrEmpty(text) && text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;

		internal static int DifficultyId(string name, int fallback = 0)
		{
			name = (name ?? string.Empty).Trim();
			if (string.Equals(name, "Easy", StringComparison.OrdinalIgnoreCase)) return 1;
			if (string.Equals(name, "Basic", StringComparison.OrdinalIgnoreCase)) return 2;
			if (string.Equals(name, "Advanced", StringComparison.OrdinalIgnoreCase)) return 3;
			if (string.Equals(name, "Expert", StringComparison.OrdinalIgnoreCase)) return 4;
			if (string.Equals(name, "Master", StringComparison.OrdinalIgnoreCase)) return 5;
			if (string.Equals(name, "Re:Master", StringComparison.OrdinalIgnoreCase) ||
			    string.Equals(name, "Remaster", StringComparison.OrdinalIgnoreCase)) return 6;
			if (string.Equals(name, "Original", StringComparison.OrdinalIgnoreCase)) return 7;
			return fallback;
		}

		public bool MatchesChart(string name, string level, int fallback = 0)
		{
			if (Difficulty != 0 && DifficultyId(name, fallback) != Difficulty) return false;
			return LevelBand == 0 || InLevelBand(OnlineCatalog.LevelValue(level), LevelBand);
		}

		// The band edges live with LevelValue in Content so a shop card and a library row can
		// never disagree about which band a level belongs to.
		internal static bool InLevelBand(double value, int band) =>
			OnlineCatalog.InLevelBand(value, band);

		public bool Matches(SongRecord song)
		{
			if (song == null || !MatchesText(song.Title, song.Artist)) return false;
			if (!HasChartFilter) return true;
			foreach (var chart in song.Difficulties ?? Array.Empty<DifficultyRecord>())
				if (chart != null && MatchesChart(chart.Name, chart.Level, chart.Index)) return true;
			return false;
		}

		public bool Matches(OnlineCatalog.Entry entry, bool matchText = true)
		{
			if (entry == null || (matchText && !MatchesText(entry.Title, entry.Artist))) return false;
			if (!HasChartFilter) return true;
			foreach (var chart in entry.Difficulties ?? Array.Empty<OnlineCatalog.Difficulty>())
				if (MatchesChart(chart.Name, chart.Level)) return true;
			return false;
		}

		public double Level(SongRecord song)
		{
			double result = 0;
			foreach (var chart in song?.Difficulties ?? Array.Empty<DifficultyRecord>())
				if (chart != null && MatchesChart(chart.Name, chart.Level, chart.Index))
					result = Math.Max(result, OnlineCatalog.LevelValue(chart.Level));
			return result;
		}

		public double Level(OnlineCatalog.Entry entry)
		{
			double result = 0;
			foreach (var chart in entry?.Difficulties ?? Array.Empty<OnlineCatalog.Difficulty>())
				if (MatchesChart(chart.Name, chart.Level))
					result = Math.Max(result, OnlineCatalog.LevelValue(chart.Level));
			return result;
		}

		int Compare(string leftTitle, string leftArtist, double leftLevel,
			string rightTitle, string rightArtist, double rightLevel)
		{
			if (Sort == ChartListSort.Title)
				return string.Compare(leftTitle, rightTitle, StringComparison.OrdinalIgnoreCase);
			if (Sort == ChartListSort.Artist)
				return string.Compare(leftArtist, rightArtist, StringComparison.OrdinalIgnoreCase);
			if (Sort == ChartListSort.LevelAscending || Sort == ChartListSort.LevelDescending)
			{
				// Unknown levels always follow known ones, even in descending order.
				if (leftLevel <= 0 || rightLevel <= 0)
					return leftLevel <= 0 ? (rightLevel <= 0 ? 0 : 1) : -1;
				return Sort == ChartListSort.LevelAscending
					? leftLevel.CompareTo(rightLevel) : rightLevel.CompareTo(leftLevel);
			}
			return 0;
		}

		public List<int> SongOrder(SongRecord[] songs)
		{
			songs ??= Array.Empty<SongRecord>();
			var order = new List<int>(songs.Length);
			for (int i = 0; i < songs.Length; i++) if (Matches(songs[i])) order.Add(i);
			if (Sort != ChartListSort.Source)
				order.Sort((a, b) =>
				{
					int compared = Compare(songs[a].Title, songs[a].Artist, Level(songs[a]),
						songs[b].Title, songs[b].Artist, Level(songs[b]));
					return compared != 0 ? compared : a.CompareTo(b);
				});
			return order;
		}

		public List<OnlineCatalog.Entry> Entries(IReadOnlyList<OnlineCatalog.Entry> entries, bool matchText = true)
		{
			entries ??= Array.Empty<OnlineCatalog.Entry>();
			var order = new List<int>(entries.Count);
			for (int i = 0; i < entries.Count; i++) if (Matches(entries[i], matchText)) order.Add(i);
			if (Sort != ChartListSort.Source)
				order.Sort((a, b) =>
				{
					int compared = Compare(entries[a].Title, entries[a].Artist, Level(entries[a]),
						entries[b].Title, entries[b].Artist, Level(entries[b]));
					return compared != 0 ? compared : a.CompareTo(b);
				});
			var result = new List<OnlineCatalog.Entry>(order.Count);
			foreach (int index in order) result.Add(entries[index]);
			return result;
		}

		public UiText DifficultyLabel => Difficulty switch
		{
			1 => UiText.Easy, 2 => UiText.Basic, 3 => UiText.Advanced, 4 => UiText.Expert,
			5 => UiText.Master, 6 => UiText.ReMaster, 7 => UiText.OriginalChart,
			_ => UiText.FilterAll
		};
		public UiText SortLabel => Sort switch
		{
			ChartListSort.Title => UiText.SortTitle, ChartListSort.Artist => UiText.SortArtist,
			ChartListSort.LevelAscending => UiText.SortLevelAscending,
			ChartListSort.LevelDescending => UiText.SortLevelDescending,
			ChartListSort.HighestRated => UiText.SortRated, ChartListSort.MostDownloaded => UiText.SortDownloaded,
			ChartListSort.MostCommented => UiText.SortCommented, _ => UiText.SortSource
		};
		public string LevelLabel => LevelBandLabel(LevelBand);
		internal static string LevelBandLabel(int band) => band switch
		{
			1 => "1–6", 2 => "7–9", 3 => "10–11", 4 => "12", 5 => "13", 6 => "14", 7 => "14+", _ => null
		};
	}
}
