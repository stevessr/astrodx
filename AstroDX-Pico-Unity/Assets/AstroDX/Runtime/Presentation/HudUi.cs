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

		readonly RectTransform _pauseRect;
		internal static Vector2 PausePosition => new Vector2(
			PlayerPrefs.GetFloat("AstroDX.PauseX", 640f), PlayerPrefs.GetFloat("AstroDX.PauseY", -413f));
		readonly Text _title;
		readonly Text _achievement;
		readonly Text _rank;
		readonly Text _dx;
		readonly Text _combo;
		readonly Text _comboMax;
		readonly Text _status;
		readonly UiTextBindings _labels = new();
		int _lastMaxCombo = -1;
		string _songTitle;
		string _difficulty;
		string _level;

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
			_title.supportRichText = false;
			_title.resizeTextForBestFit = true;
			_title.resizeTextMinSize = 26;
			_title.resizeTextMaxSize = 44;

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

			var pauseButton = UiBuilder.CreateButton(Root, "PauseButton", string.Empty, new Vector2(240f, 72f),
				new Vector2(640f, -413f), () => PauseRequested?.Invoke(), 34);
			_pauseRect = (RectTransform)pauseButton.transform;
			// Touching the pause button pauses at once; it never waits for the spin loader.
			pauseButton.gameObject.AddComponent<MenuInstantClick>();
			_labels.Bind(pauseButton.transform.Find("Label").GetComponent<Text>(), UiText.Pause);

			_model.AchievementChanged += OnAchievementChanged;
			_model.DxChanged          += () => _dx.text          = _model.DxText.ToString();
			_model.ComboChanged       += OnComboChanged;

			_labels.ApplyFont(Root);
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
				_comboMax.text = _labels.Format(UiText.MaxCombo, max);
			}

			// Combo emphasis: brighten as it grows (deterministic, no allocation).
			_combo.color = combo >= 100 ? new Color(1f, 0.85f, 0.35f, 1f)
				: combo >= 50 ? new Color(0.75f, 0.95f, 1f, 1f)
				: UiTheme.TextPrimary;
		}

		public void Reset(string title, string difficulty, string level)
		{
			_lastMaxCombo = -1;
			_songTitle = title;
			_difficulty = difficulty;
			_level = level;
			_model.Reset(title, LocalizedDifficulty(), level);
			_title.text = _model.ScoreTitleText.ToString();
		}

		string LocalizedDifficulty() => UiLocalization.DifficultyName(_labels.Language, _difficulty);

		public void SetLanguage(int language)
		{
			if (!_labels.SetLanguage(Root, language))
				return;

			string difficulty = LocalizedDifficulty();
			_title.text = string.IsNullOrEmpty(difficulty) ? _songTitle : $"{_songTitle}  [{difficulty} {_level}]";
			if (_lastMaxCombo >= 0)
				_comboMax.text = _labels.Format(UiText.MaxCombo, _lastMaxCombo);
		}

		public void ApplyScore(in ScoreSnapshot snapshot) => _model.Apply(in snapshot);

		public void SetStatus(string status)
		{
			if (_status.text != status)
				_status.text = status ?? string.Empty;
		}

		public void SetVisible(bool visible)
		{
			if (visible) _pauseRect.anchoredPosition = PausePosition;
			if (Canvas.gameObject.activeSelf != visible)
				Canvas.gameObject.SetActive(visible);
		}

		public void ApplyTheme(bool compact)
		{
			Root.localScale = Vector3.one * (UiTheme.WorldScale * (compact ? 0.62f : 0.8f));
		}
	}
}
