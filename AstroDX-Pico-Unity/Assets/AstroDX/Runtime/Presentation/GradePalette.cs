using System;
using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Deterministic grade colors used by judgement popups and results. Original palette-reconstructed:
	///     these are presentation colors chosen to match arcade-style feedback, NOT paid art.
	/// </summary>
	public static class GradePalette
	{
		public static readonly Color CriticalPerfect = new(1.00f, 0.84f, 0.22f, 1f); // bright gold
		public static readonly Color Perfect         = new(1.00f, 0.72f, 0.28f, 1f); // warm amber-yellow
		public static readonly Color Great           = new(1.00f, 0.45f, 0.78f, 1f); // maimai pink-magenta
		public static readonly Color Good            = new(0.45f, 0.96f, 0.52f, 1f); // green
		public static readonly Color Miss            = new(0.75f, 0.36f, 0.40f, 1f); // muted red-grey

		public static Color Get(JudgeGrade grade) => grade switch
		{
			JudgeGrade.CriticalPerfect => CriticalPerfect,
			JudgeGrade.Perfect         => Perfect,
			JudgeGrade.Great           => Great,
			JudgeGrade.Good            => Good,
			_                          => Miss
		};

		public static Color Get(NoteFlags flags, JudgeGrade grade)
		{
			// Breaks get their distinct fiery bronze/amber tint at Perfect and below per arcade convention.
			if ((flags & NoteFlags.Break) != 0)
				return grade switch
				{
					JudgeGrade.CriticalPerfect => CriticalPerfect,
					JudgeGrade.Perfect         => new Color(1.00f, 0.52f, 0.18f, 1f),
					JudgeGrade.Great           => Great,
					JudgeGrade.Good            => Good,
					_                          => Miss
				};
			return Get(grade);
		}

		public static string GetRank(double achievement)
		{
			if (achievement >= 100.5) return "SSS+";
			if (achievement >= 100.0) return "SSS";
			if (achievement >= 99.5) return "SS+";
			if (achievement >= 99.0) return "SS";
			if (achievement >= 98.0) return "S+";
			if (achievement >= 97.0) return "S";
			if (achievement >= 94.0) return "AAA";
			if (achievement >= 90.0) return "AA";
			if (achievement >= 80.0) return "A";
			if (achievement >= 75.0) return "BBB";
			if (achievement >= 70.0) return "BB";
			if (achievement >= 60.0) return "B";
			if (achievement >= 50.0) return "C";
			return "D";
		}

		public static Color GetRankColor(double achievement)
		{
			if (achievement >= 100.0) return new Color(1.00f, 0.86f, 0.25f, 1f); // SSS / SSS+ gold
			if (achievement >= 97.0)  return new Color(1.00f, 0.72f, 0.22f, 1f); // S ~ SS+ amber-gold
			if (achievement >= 80.0)  return new Color(1.00f, 0.45f, 0.76f, 1f); // A ~ AAA maimai pink
			return new Color(0.62f, 0.70f, 0.85f, 1f); // B/C/D cool slate
		}

		public static int GetDxStars(int dxScore, int maxDxScore)
		{
			if (maxDxScore <= 0 || dxScore <= 0)
				return 0;
			double ratio = (double)dxScore / maxDxScore;
			if (ratio >= 0.97) return 5;
			if (ratio >= 0.95) return 4;
			if (ratio >= 0.93) return 3;
			if (ratio >= 0.90) return 2;
			if (ratio >= 0.85) return 1;
			return 0;
		}

		static readonly string[] DxStarStrings = { "", "★", "★★", "★★★", "★★★★", "★★★★★" };

		public static string FormatDxStars(int stars)
		{
			if (stars <= 0) return DxStarStrings[0];
			if (stars >= 5) return DxStarStrings[5];
			return DxStarStrings[stars];
		}
	}

	/// <summary>Named palette for each note family used by the procedural renderer.</summary>
	public static class NotePalette
	{
		// Authentic maimai DX family hues: vibrant pink tap/hold, cyan star/slide/touch, pure gold each, fiery orange-red break.
		public static readonly Color TapBase   = new(1.00f, 0.32f, 0.59f, 1.00f);
		public static readonly Color TapAlt    = new(1.00f, 0.32f, 0.59f, 1.00f);
		public static readonly Color HoldBody  = new(1.00f, 0.36f, 0.65f, 0.85f);
		public static readonly Color HoldEdge  = new(1.00f, 0.32f, 0.59f, 1.00f);
		public static readonly Color Touch     = new(0.16f, 0.85f, 1.00f, 1.00f);
		public static readonly Color TouchHold = new(0.20f, 0.88f, 1.00f, 1.00f);
		public static readonly Color Slide     = new(0.16f, 0.85f, 1.00f, 1.00f);
		public static readonly Color BreakTint = new(1.00f, 0.27f, 0.10f, 1.00f);
		public static readonly Color EachTint  = new(1.00f, 0.90f, 0.16f, 1.00f);
		public static readonly Color MineTint  = new(0.45f, 0.45f, 0.50f, 0.92f);
		public static readonly Color Star      = new(0.16f, 0.85f, 1.00f, 1.00f);
		public static readonly Color ExHalo    = new(0.92f, 0.98f, 1.00f, 0.95f);

		/// <summary>Iconic maimai DX 4-quadrant petal colors for TouchHold notes.</summary>
		public static readonly Color[] TouchHoldQuadrants =
		{
			new(1.00f, 0.28f, 0.45f, 1.00f), // Pink/Red
			new(1.00f, 0.88f, 0.20f, 1.00f), // Yellow
			new(0.24f, 0.90f, 0.42f, 1.00f), // Green
			new(0.16f, 0.85f, 1.00f, 1.00f), // Cyan
		};
	}
}
