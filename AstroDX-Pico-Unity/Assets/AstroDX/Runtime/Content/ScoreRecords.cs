using System;
using System.Collections.Generic;
using System.IO;
using AstroDX.Runtime.Presentation;
using UnityEngine;

namespace AstroDX.Runtime.Content
{
	/// <summary>
	///     The player's personal bests, remembered across sessions.
	///     <para>
	///     One record is kept per song directory and difficulty name. A record only moves when a run beats
	///     it on achievement; ties keep the old one, so replaying a chart cannot quietly overwrite a lucky
	///     run with an equal-scoring earlier attempt.
		///     </para>
	///     <para>
	///     The table lives in <c>records.json</c> next to the content root and is rewritten through a
	///     temporary file, so a headset dying mid-write leaves the previous table intact instead of a
	///     truncated one. Reads never throw: a missing, unreadable or stale-schema file starts an empty
	///     table, because a broken personal-best file must not stop the player from playing.
	///     </para>
	/// </summary>
	public sealed class ScoreRecords
	{
		public const string FileName = "records.json";

		/// <summary>Bumped whenever the stored shape changes; tables from another version are ignored.</summary>
		const int CurrentVersion = 1;

		[Serializable]
		sealed class Entry
		{
			public string song = string.Empty;
			public string difficulty = string.Empty;
			public double achievement;
			public int dxScore;
			public int maxDxScore;
			public int maxCombo;
			public int totalNotes;
			public bool fullCombo;
			public bool allPerfect;
		}

		[Serializable]
		sealed class Table
		{
			public int version;
			public List<Entry> entries = new List<Entry>();
		}

		readonly Dictionary<string, Record> _records = new Dictionary<string, Record>(64, StringComparer.Ordinal);
		string _path;

		/// <summary>What the player has already achieved on one chart.</summary>
		public readonly struct Record
		{
			public readonly double Achievement;
			public readonly int DxScore;
			public readonly int MaxDxScore;
			public readonly int MaxCombo;
			public readonly int TotalNotes;
			public readonly bool FullCombo;
			public readonly bool AllPerfect;

			public Record(double achievement, int dxScore, int maxDxScore, int maxCombo, int totalNotes,
				bool fullCombo, bool allPerfect)
			{
				Achievement = achievement;
				DxScore = dxScore;
				MaxDxScore = maxDxScore;
				MaxCombo = maxCombo;
				TotalNotes = totalNotes;
				FullCombo = fullCombo;
				AllPerfect = allPerfect;
			}

			public bool Exists => TotalNotes > 0;
		}

		/// <summary>Number of charts with a stored best, for the library summary.</summary>
		public int Count => _records.Count;

		static string Key(string song, string difficulty) => song + (char)31 + (difficulty ?? string.Empty);

		/// <summary>
		///     Reads <see cref="FileName" /> from <paramref name="contentRoot" />. Safe to call more than once;
		///     a failed or missing read leaves an empty table rather than throwing.
		/// </summary>
		public void Load(string contentRoot)
		{
			_records.Clear();
			_path = string.IsNullOrEmpty(contentRoot) ? null : Path.Combine(contentRoot, FileName);
			if (_path == null || !File.Exists(_path))
				return;

			try
			{
				Table table = JsonUtility.FromJson<Table>(File.ReadAllText(_path));
				if (table == null || table.version != CurrentVersion || table.entries == null)
					return;

				foreach (Entry entry in table.entries)
				{
					if (entry == null || string.IsNullOrEmpty(entry.song) || !Finite(entry.achievement))
						continue;
					_records[Key(entry.song, entry.difficulty)] = new Record(
						entry.achievement, entry.dxScore, entry.maxDxScore, entry.maxCombo, entry.totalNotes,
						entry.fullCombo, entry.allPerfect);
				}
			}
			catch (Exception error)
			{
				_records.Clear();
				Debug.LogWarning("[AstroDX] Could not read " + FileName + ": " + error.Message);
			}
		}

		/// <summary>Stored best for one chart, or an empty record when it was never cleared.</summary>
		public Record Best(string song, string difficulty) =>
			_records.TryGetValue(Key(song, difficulty), out Record record) ? record : default;

		/// <summary>
		///     Files a finished run. True when it beat the stored best and replaced it; the first run on a
		///     chart always replaces it.
		/// </summary>
		public bool Submit(string song, string difficulty, in ScoreSnapshot score, double achievement,
			bool fullCombo, bool allPerfect)
		{
			if (string.IsNullOrEmpty(song) || !Finite(achievement))
				return false;

			Record previous = Best(song, difficulty);
			if (previous.Exists && achievement <= previous.Achievement)
				return false;

			_records[Key(song, difficulty)] = new Record(achievement, score.DxScore, score.MaxDxScore,
				score.MaxCombo, score.TotalNotes, fullCombo, allPerfect);
			Save();
			return true;
		}

		void Save()
		{
			if (string.IsNullOrEmpty(_path))
				return;

			var table = new Table { version = CurrentVersion };
			foreach (KeyValuePair<string, Record> pair in _records)
			{
				int split = pair.Key.IndexOf((char)31);
				if (split < 0)
					continue;
				Record record = pair.Value;
				table.entries.Add(new Entry
				{
					song = pair.Key.Substring(0, split),
					difficulty = pair.Key.Substring(split + 1),
					achievement = record.Achievement,
					dxScore = record.DxScore,
					maxDxScore = record.MaxDxScore,
					maxCombo = record.MaxCombo,
					totalNotes = record.TotalNotes,
					fullCombo = record.FullCombo,
					allPerfect = record.AllPerfect,
				});
			}

			string temporary = _path + ".tmp";
			try
			{
				File.WriteAllText(temporary, JsonUtility.ToJson(table, prettyPrint: true));
				if (File.Exists(_path))
					File.Delete(_path);
				File.Move(temporary, _path);
			}
			catch (Exception error)
			{
				Debug.LogWarning("[AstroDX] Could not save " + FileName + ": " + error.Message);
				try
				{
					if (File.Exists(temporary))
						File.Delete(temporary);
				}
				catch (Exception)
				{
					// A leftover temporary is harmless; the table already reads without it.
				}
			}
		}

		static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
	}
}
