using System;
using System.Text;
using AstroDX.Runtime;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Mutable HUD model updated from score snapshots. Strings are rebuilt into preallocated builders
	///     only when values change (dirty flags), never per frame.
	/// </summary>
	public sealed class HudModel
	{
		public readonly StringBuilder AchievementText = new(16);
		public readonly StringBuilder RankText        = new(8);
		public readonly StringBuilder DxText          = new(32);
		public readonly StringBuilder ComboText       = new(16);
		public readonly StringBuilder ScoreTitleText  = new(96);

		public int  Combo;
		public int  MaxCombo;
		public int  DxScore;
		public int  MaxDxScore;
		public int  DxStars;
		public double Achievement;
		public ClearStatus ClearStatus;

		public event Action AchievementChanged;
		public event Action DxChanged;
		public event Action ComboChanged;

		public void Apply(in ScoreSnapshot snapshot)
		{
			var achievementChanged = Math.Abs(snapshot.Achievement - Achievement) > 1e-9;
			var dxChanged          = snapshot.DxScore != DxScore || snapshot.MaxDxScore != MaxDxScore;
			var comboChanged       = snapshot.Combo != Combo || snapshot.MaxCombo != MaxCombo;

			Combo       = snapshot.Combo;
			MaxCombo    = snapshot.MaxCombo;
			DxScore     = snapshot.DxScore;
			MaxDxScore  = snapshot.MaxDxScore;
			DxStars     = GradePalette.GetDxStars(DxScore, MaxDxScore);
			Achievement = snapshot.Achievement;
			ClearStatus = snapshot.ClearStatus;

			if (achievementChanged)
			{
				AchievementText.Clear();
				AchievementText.Append(Achievement.ToString("F4"));
				AchievementText.Append('%');
				RankText.Clear();
				RankText.Append(GradePalette.GetRank(Achievement));
				AchievementChanged?.Invoke();
			}

			if (dxChanged)
			{
				DxText.Clear();
				DxText.Append("DX ");
				DxText.Append(DxScore);
				DxText.Append(" / ");
				DxText.Append(MaxDxScore);
				if (DxStars > 0)
				{
					DxText.Append(' ');
					DxText.Append(GradePalette.FormatDxStars(DxStars));
				}
				DxChanged?.Invoke();
			}

			if (comboChanged)
			{
				ComboText.Clear();
				ComboText.Append(Combo);
				ComboChanged?.Invoke();
			}
		}

		public void Reset(string title, string difficulty, string level)
		{
			Combo = MaxCombo = DxScore = MaxDxScore = DxStars = 0;
			Achievement = 0;
			ClearStatus = ClearStatus.Failed;

			ScoreTitleText.Clear();
			ScoreTitleText.Append(title);
			if (!string.IsNullOrEmpty(difficulty))
			{
				ScoreTitleText.Append("  [");
				ScoreTitleText.Append(difficulty);
				ScoreTitleText.Append(' ');
				ScoreTitleText.Append(level);
				ScoreTitleText.Append(']');
			}

			AchievementText.Clear();
			AchievementText.Append("0.0000%");
			RankText.Clear();
			RankText.Append('D');
			DxText.Clear();
			DxText.Append("DX 0 / 0");
			ComboText.Clear();
			ComboText.Append('0');

			AchievementChanged?.Invoke();
			DxChanged?.Invoke();
			ComboChanged?.Invoke();
		}
	}
}
