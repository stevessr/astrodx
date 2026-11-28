using System;
using AstroDX.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Worldspace gameplay HUD above the board: song title, achievement, DX score and combo.
	///     Strings are rebuilt only when their values change (HudModel events), never per frame.
	/// </summary>
	public sealed class HudUi
	{
		public readonly Canvas Canvas;
		public readonly RectTransform Root;

		readonly Text _title;
		readonly Text _achievement;
		readonly Text _rank;
		readonly Text _dx;
		readonly Text _combo;
		readonly Text _comboMax;
		readonly Text _status;
		readonly Button _pauseButton;
		int _lastMaxCombo = -1;

		readonly HudModel _model = new();

		/// <summary>Invoked when the player selects the on-screen pause button (gaze/pinch or mouse).</summary>
		public Action PauseRequested;

		public HudUi(Transform parent, Camera camera)
		{
			var canvasGo = new GameObject("AstroDXHud", typeof(RectTransform));
			Canvas = canvasGo.AddComponent<Canvas>();
			Canvas.renderMode = RenderMode.WorldSpace;
			Canvas.worldCamera = camera;
			Canvas.sortingOrder = 90;
			canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();

			Root = (RectTransform)canvasGo.transform;
			Root.SetParent(parent, false);
			Root.sizeDelta  = new Vector2(UiTheme.DesignWidth, UiTheme.DesignHeight);
			Root.localScale = Vector3.one * (UiTheme.WorldScale * 0.62f);

			_title = UiBuilder.CreateLabel(Root, "Title", "", 44, TextAnchor.MiddleCenter,
				new Vector2(1400f, 60f), new Vector2(0f, 400f), UiTheme.TextPrimary);

			_rank = UiBuilder.CreateLabel(Root, "Rank", "D", 62, TextAnchor.MiddleRight,
				new Vector2(210f, 76f), new Vector2(260f, 320f), UiTheme.Accent);

			_achievement = UiBuilder.CreateLabel(Root, "Achievement", "0.0000%", 58, TextAnchor.MiddleRight,
				new Vector2(440f, 76f), new Vector2(580f, 320f), UiTheme.Accent);

			_dx = UiBuilder.CreateLabel(Root, "Dx", "DX 0 / 0", 42, TextAnchor.MiddleLeft,
				new Vector2(520f, 76f), new Vector2(-510f, 320f), UiTheme.TextSecondary);

			_combo = UiBuilder.CreateLabel(Root, "Combo", "0", 150, TextAnchor.MiddleCenter,
				new Vector2(700f, 200f), new Vector2(0f, -230f), UiTheme.TextPrimary);

			_comboMax = UiBuilder.CreateLabel(Root, "ComboMax", "", 36, TextAnchor.MiddleCenter,
				new Vector2(700f, 50f), new Vector2(0f, -350f), UiTheme.TextSecondary);

			_status = UiBuilder.CreateLabel(Root, "Status", "", 30, TextAnchor.MiddleCenter,
				new Vector2(1500f, 50f), new Vector2(0f, -420f), UiTheme.TextSecondary);

			_pauseButton = UiBuilder.CreateButton(Root, "PauseButton", "❚❚ Pause", new Vector2(240f, 72f),
				new Vector2(640f, -420f), () => PauseRequested?.Invoke(), 34);

			_model.AchievementChanged += OnAchievementChanged;
			_model.DxChanged          += () => _dx.text          = _model.DxText.ToString();
			_model.ComboChanged       += OnComboChanged;

			SetVisible(false);
		}

		void OnAchievementChanged()
		{
			_achievement.text = _model.AchievementText.ToString();
			_rank.text = _model.RankText.ToString();
			Color c = GradePalette.GetRankColor(_model.Achievement);
			_achievement.color = c;
			_rank.color = c;
		}

		void OnComboChanged()
		{
			_combo.text    = _model.ComboText.ToString();
			var max        = _model.MaxCombo;
			var combo      = _model.Combo;
			if (max != _lastMaxCombo)
			{
				_lastMaxCombo = max;
				_comboMax.text = "max " + max;
			}

			// Combo emphasis: brighten as it grows (deterministic, no allocation).
			_combo.color = combo >= 100 ? new Color(1f, 0.85f, 0.35f, 1f)
				: combo >= 50 ? new Color(0.75f, 0.95f, 1f, 1f)
				: UiTheme.TextPrimary;
		}

		public void Reset(string title, string difficulty, string level)
		{
			_lastMaxCombo = -1;
			_model.Reset(title, difficulty, level);
			_title.text = _model.ScoreTitleText.ToString();
		}

		public void ApplyScore(in ScoreSnapshot snapshot) => _model.Apply(in snapshot);

		public void SetStatus(string status)
		{
			if (_status.text != status)
				_status.text = status ?? string.Empty;
		}

		public void SetVisible(bool visible)
		{
			if (Canvas.gameObject.activeSelf != visible)
				Canvas.gameObject.SetActive(visible);
		}

		public void ApplyTheme(bool compact)
		{
			Root.localScale = Vector3.one * (UiTheme.WorldScale * (compact ? 0.62f : 0.8f));
		}
	}
}
