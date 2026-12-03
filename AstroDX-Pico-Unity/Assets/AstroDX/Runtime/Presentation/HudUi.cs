using System;
using AstroDX.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Worldspace gameplay HUD above the board: song title, achievement, DX score and combo.
	///     Strings are rebuilt only when their values change (HudModel events); the one exception is
	///     the DX score counter, which animates toward each new snapshot while it rolls.
	/// </summary>
	public sealed class HudUi
	{
		/// <summary>DX points per second the HUD counter rolls toward a higher snapshot.</summary>
		public const float ScoreRollPointsPerSecond = 1200f;

		/// <summary>
		///     DX points per second the counter falls toward a lower snapshot. Restarts jump straight
		///     to zero instead, so a previous run's score never visibly drains while the menu loads.
		/// </summary>
		public const float ScoreRollDownPointsPerSecond = 4800f;

		/// <summary>Time constant of the exponential tail that settles the roll onto the target.</summary>
		public const float ScoreRollEaseSeconds = 0.08f;

		/// <summary>Sub-point gap at which the roll snaps, so the displayed score lands exactly.</summary>
		public const float ScoreRollSnapPoints = 0.05f;

		public readonly Canvas Canvas;
		public readonly Canvas PauseCanvas;
		public readonly Button PauseButton;
		readonly Canvas _resumeCanvas;
		readonly Text _resumeNumber;
		const float PauseFrontMetres = 0.15f;
		Transform _pauseBoard;
		const float PauseBoardWidth = 2.35f;
		const float PauseBoardHeight = 2.25f;
		public readonly RectTransform Root;

		readonly Text _title;
		readonly Text _achievement;
		readonly Text _achievementLabel;
		bool _cabinetHud;
		readonly Text _rank;
		readonly Text _dx;
		readonly Text _combo;
		readonly Text _comboMax;
		readonly Text _status;
		RectTransform _difficultyChip;
		Text _difficultyChipLabel;
		readonly UiTextBindings _labels = new();
		int _lastMaxCombo = -1;
		string _songTitle;
		string _difficulty;
		string _level;

		readonly HudModel _model = new();
		float _displayedDxScore;
		int _targetDxScore;

		/// <summary>Integer DX score currently on screen, counting toward <see cref="TargetDxScore" />.</summary>
		public int DisplayedDxScore => Mathf.RoundToInt(_displayedDxScore);

		/// <summary>Latest DX score from <see cref="ApplyScore" />; the roll lands on it exactly.</summary>
		public int TargetDxScore => _targetDxScore;

		/// <summary>True while the displayed DX score is still travelling to the target.</summary>
		public bool IsScoreRolling => Mathf.Abs(_displayedDxScore - _targetDxScore) > 0.0001f;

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
			// The difficulty chip rides beside the title in the chart's own accent colour, like
			// the arcade's genre plate under the song name.
			var chipGo = UiBuilder.CreateButton(Root, "DifficultyChip", string.Empty, new Vector2(260f, 54f),
				new Vector2(0f, 340f), null, 30);
			_difficultyChip = (RectTransform)chipGo.transform;
			_difficultyChipLabel = chipGo.transform.Find("Label").GetComponent<Text>();
			_difficultyChipLabel.color = Color.white;
			UiBuilder.SetActive(_difficultyChip.gameObject, false);

			_rank = UiBuilder.CreateLabel(Root, "Rank", "D", 62, TextAnchor.MiddleRight,
				new Vector2(210f, 76f), new Vector2(260f, 320f), UiTheme.Accent);

			_achievement = UiBuilder.CreateLabel(Root, "Achievement", "0.0000%", 58, TextAnchor.MiddleRight,
				new Vector2(440f, 76f), new Vector2(580f, 320f), UiTheme.Accent);

			_achievementLabel = UiBuilder.CreateLabel(Root, "AchievementLabel", "", 26, TextAnchor.MiddleRight,
				new Vector2(440f, 32f), new Vector2(580f, 370f), UiTheme.TextSecondary);
			_labels.Bind(_achievementLabel, UiText.Achievement);

			_dx = UiBuilder.CreateLabel(Root, "Dx", "DX 0 / 0", 42, TextAnchor.MiddleLeft,
				new Vector2(520f, 76f), new Vector2(-510f, 320f), UiTheme.TextSecondary);

			_combo = UiBuilder.CreateLabel(Root, "Combo", "0", 150, TextAnchor.MiddleCenter,
				new Vector2(700f, 200f), new Vector2(0f, -230f), UiTheme.TextPrimary);

			_comboMax = UiBuilder.CreateLabel(Root, "ComboMax", "", 36, TextAnchor.MiddleCenter,
				new Vector2(700f, 50f), new Vector2(0f, -350f), UiTheme.TextSecondary);

			_status = UiBuilder.CreateLabel(Root, "Status", "", 30, TextAnchor.MiddleCenter,
				new Vector2(1500f, 50f), new Vector2(0f, -420f), UiTheme.TextSecondary);

			// Separate from the overhead score HUD: the input plane is only the size of the button.
			var pauseRoot = UiBuilder.CreateRect(parent, "AstroDXPauseControl");
			pauseRoot.sizeDelta = PausePlacement.ButtonSize;
			pauseRoot.localScale = Root.localScale;
			PauseCanvas = pauseRoot.gameObject.AddComponent<Canvas>();
			PauseCanvas.renderMode = RenderMode.WorldSpace;
			PauseCanvas.worldCamera = camera;
			PauseCanvas.overrideSorting = true;
			PauseCanvas.sortingOrder = 95;
			pauseRoot.gameObject.AddComponent<GraphicRaycaster>();
			PauseButton = ArcadeMenuStyle.Button(pauseRoot, "PauseButton", "", PausePlacement.ButtonSize,
				Vector2.zero, () => PauseRequested?.Invoke(), 36);
			ArcadeMenuStyle.Paint(PauseButton, ArcadeMenuStyle.Yellow, ArcadeMenuStyle.Ink);
			PauseButton.gameObject.AddComponent<MenuInstantClick>();
			_labels.Bind(PauseButton.transform.Find("Label").GetComponent<Text>(), UiText.Pause);

			var resumeRoot = UiBuilder.CreateRect(parent, "AstroDXResumeCountdown");
			resumeRoot.sizeDelta = new Vector2(300f, 240f);
			_resumeCanvas = resumeRoot.gameObject.AddComponent<Canvas>();
			_resumeCanvas.renderMode = RenderMode.WorldSpace;
			_resumeCanvas.worldCamera = camera;
			_resumeCanvas.overrideSorting = true;
			_resumeCanvas.sortingOrder = 96;
			ArcadeMenuStyle.Circle(resumeRoot, "CountdownDisc", ArcadeMenuStyle.Ink, 220f, Vector2.zero).raycastTarget = false;
			_resumeNumber = UiBuilder.CreateLabel(resumeRoot, "CountdownNumber", "", 132, TextAnchor.MiddleCenter,
				new Vector2(200f, 180f), Vector2.zero, ArcadeMenuStyle.Yellow);
			_resumeNumber.raycastTarget = false;
			ShowResumeCount(0);

			_model.AchievementChanged += OnAchievementChanged;
			_model.DxChanged          += OnDxChanged;
			_model.ComboChanged       += OnComboChanged;

			_labels.ApplyFont(Root);
			_labels.ApplyFont(PauseCanvas.transform);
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
			// A new run owns its DX score from zero: never carry the previous run's roll into it.
			_displayedDxScore = 0f;
			_targetDxScore = 0;
			_model.Reset(title, LocalizedDifficulty(), level);
			ApplyDifficultyChip();
			_title.text = _model.ScoreTitleText.ToString();
		}

		string LocalizedDifficulty() => UiLocalization.DifficultyName(_labels.Language, _difficulty);

		/// <summary>Dresses the chip for the current difficulty; hides it when unknown.</summary>
		void ApplyDifficultyChip()
		{
			string name = _difficulty ?? string.Empty;
			int index;
			if (name.Equals("Easy", StringComparison.OrdinalIgnoreCase)) index = 1;
			else if (name.Equals("Basic", StringComparison.OrdinalIgnoreCase)) index = 2;
			else if (name.Equals("Advanced", StringComparison.OrdinalIgnoreCase)) index = 3;
			else if (name.Equals("Expert", StringComparison.OrdinalIgnoreCase)) index = 4;
			else if (name.Equals("Master", StringComparison.OrdinalIgnoreCase)) index = 5;
			else if (name.Equals("Re:Master", StringComparison.OrdinalIgnoreCase)) index = 6;
			else index = 0;
			if (index <= 0)
			{
				UiBuilder.SetActive(_difficultyChip.gameObject, false);
				return;
			}
			UiBuilder.SetActive(_difficultyChip.gameObject, !_cabinetHud);
			_difficultyChipLabel.text = LocalizedDifficulty();
			Image plate = _difficultyChip.GetComponent<Image>();
			if (plate != null)
				plate.color = MenuUi.DifficultyAccent(index);
		}

		public void SetLanguage(int language)
		{
			if (!_labels.SetLanguage(Root, language))
				return;

			_labels.ApplyFont(PauseCanvas.transform);
			string difficulty = LocalizedDifficulty();
			_title.text = string.IsNullOrEmpty(difficulty) ? _songTitle : $"{_songTitle}  [{difficulty} {_level}]";
			if (_lastMaxCombo >= 0)
				_comboMax.text = _labels.Format(UiText.MaxCombo, _lastMaxCombo);
		}

		public void ApplyScore(in ScoreSnapshot snapshot) => _model.Apply(in snapshot);

		/// <summary>
		///     Retargets the DX counter when a snapshot changes it. The visible number keeps rolling
		///     from where it was instead of jumping; the next <see cref="TickHud" /> frames close the gap.
		/// </summary>
		void OnDxChanged()
		{
			_targetDxScore = _model.DxScore;
			// A restart/retry zeros the run: show zero at once instead of draining the last run's score.
			if (_targetDxScore <= 0)
				_displayedDxScore = 0f;
			RenderDxScore();
		}

		/// <summary>
		///     Advances the DX score roll by <paramref name="deltaTime" /> seconds and repaints only when
		///     the displayed integer changes. Call once per frame from the app's Update with the same
		///     delta the menu ticks use; a zero/negative/NaN delta is a safe no-op.
		/// </summary>
		public void TickHud(float deltaTime)
		{
			if (!(deltaTime > 0f))
				return;

			float diff = _targetDxScore - _displayedDxScore;
			if (diff == 0f)
				return;

			// The counter scrolls at a fixed points-per-second pace for the bulk of the distance and
			// eases exponentially over the last few points, so it settles on the target instead of
			// stopping abruptly. dt drives every step: frame rate never changes where it lands.
			float speed = diff > 0f ? ScoreRollPointsPerSecond : ScoreRollDownPointsPerSecond;
			float easing = 1f - Mathf.Exp(-deltaTime / ScoreRollEaseSeconds);
			float step = Mathf.Min(Mathf.Abs(diff) * easing, speed * deltaTime);
			_displayedDxScore += Mathf.Sign(diff) * step;

			if (Mathf.Abs(_targetDxScore - _displayedDxScore) <= ScoreRollSnapPoints)
				_displayedDxScore = _targetDxScore;

			RenderDxScore();
		}

		void RenderDxScore()
		{
			int shown = Mathf.RoundToInt(_displayedDxScore);
			int stars = GradePalette.GetDxStars(shown, _model.MaxDxScore);
			string starSuffix = stars > 0 ? " " + GradePalette.FormatDxStars(stars) : string.Empty;
			string text = "DX " + shown + " / " + _model.MaxDxScore + starSuffix;
			if (_dx.text != text)
				_dx.text = text;
		}

		public void SetStatus(string status)
		{
			if (_status.text != status)
				_status.text = status ?? string.Empty;
		}

		/// <summary>In cabinet mode the physical upper screen and disc own the score and combo.</summary>
		public void SetCabinetHud(bool enabled)
		{
			if (_cabinetHud == enabled)
				return;
			_cabinetHud = enabled;
			UiBuilder.SetActive(_title.gameObject, !enabled);
			UiBuilder.SetActive(_achievement.gameObject, !enabled);
			UiBuilder.SetActive(_achievementLabel.gameObject, !enabled);
			UiBuilder.SetActive(_rank.gameObject, !enabled);
			UiBuilder.SetActive(_dx.gameObject, !enabled);
			UiBuilder.SetActive(_combo.gameObject, !enabled);
			UiBuilder.SetActive(_comboMax.gameObject, !enabled);
			ApplyDifficultyChip();
		}

		public void PlacePauseOnBoard(Transform board)
		{
			_pauseBoard = board;
			if (board == null) return;
			Vector2 pos = PausePlacement.Current;
			var target = PauseCanvas.transform;
			target.SetPositionAndRotation(board.TransformPoint(
				pos.x * PauseBoardWidth / UiTheme.DesignWidth,
				pos.y * PauseBoardHeight / UiTheme.DesignHeight, 0f) - board.forward * PauseFrontMetres, board.rotation);
			float scale = Mathf.Clamp(board.lossyScale.x * PauseBoardWidth / UiTheme.DesignWidth, 0.00039f, 0.00115f);
			target.localScale = Vector3.one * scale;
			_resumeCanvas.transform.SetPositionAndRotation(board.position - board.forward * PauseFrontMetres, board.rotation);
			_resumeCanvas.transform.localScale = Vector3.one * scale;
		}

		public void SetVisible(bool visible)
		{
			if (visible && _pauseBoard != null) PlacePauseOnBoard(_pauseBoard);
			UiBuilder.SetActive(Canvas.gameObject, visible);
			SetPauseVisible(visible);
			if (!visible) ShowResumeCount(0);
		}

		public void SetPauseVisible(bool visible) => UiBuilder.SetActive(PauseCanvas.gameObject, visible);

		public void ShowResumeCount(int count)
		{
			UiBuilder.SetActive(_resumeCanvas.gameObject, count > 0);
			if (count > 0)
			{
				string number = count >= 3 ? "3" : count == 2 ? "2" : "1";
				if (_resumeNumber.text != number) _resumeNumber.text = number;
			}
		}

		public void ApplyTheme(bool compact)
		{
			Root.localScale = Vector3.one * (UiTheme.WorldScale * (compact ? 0.62f : 0.8f));
		}
	}
}
