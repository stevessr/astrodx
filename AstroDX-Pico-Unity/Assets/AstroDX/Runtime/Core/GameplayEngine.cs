using System;
using AstroDX.Runtime.Geometry;

namespace AstroDX.Runtime
{
	/// <summary>
	///     Per-note judgement, slide progression and scoring for one play attempt.
	///
	///     Public formulas ported from the AstroDX public core-dump (commit 4cfd3a3):
	///     - Partition weights Tap/Touch 1, Hold 2, Slide 3, Break 5; grade points 1 / 1 / 0.8 / 0.5 / 0
	///       (NoteRecord / AchievementStats).
	///     - DX weights Critical 3, Perfect 2, Great 1, Good 0, Miss 0; max DX = notes * 3
	///       (DxScoreStats).
	///     - Break extras Critical 1, Perfect {|offset| &lt;= 0.033335 ? 0.75 : 0.5}, Great 0.4,
	///       Good 0.3, Miss 0, divided by the break note count (JudgementStats)
	///     - Max achievement 100 without breaks, 101 with all-critical breaks (AchievementStats).
	///     - Clear classification ordering (AchievementStats.EvaluateClearType).
	///
	///     Reconstructed (not binary-parity) semantics, documented for integration:
	///     - Notes are judged on fresh press edges only; one edge judges at most one note, so a single
	///       hit cannot drain overlapping same-lane taps. Already-held input never auto-hits a tap.
	///     - Holds invest the head press, then require held coverage until the end; continuous gaps
	///       longer than <see cref="GameplayOptions.HoldReleaseGrace"/> finalize the hold as a miss.
	///     - Slides progress through the baked ordered checkpoints: a checkpoint clears when its
	///       sensors are touched inside its activation window (the star's arrival at its path
	///       position minus a lead of <c>min(SlideGoodWindow, Duration/2)</c>), regular checkpoints
	///       per single sensor, fan groups require every sensor of the group. Completion is graded
	///       against the real slide end (symmetric slide windows), so traversing everything far early
	///       cannot award Critical/Perfect. Untraversed slides miss at end + SlideGoodWindow.
	///     - Mines are hit (miss + combo break) while their sensor is touched inside the judgement
	///       window; avoiding one is full credit.
	///     - EX notes are judged Critical Perfect when hit inside the Good window (simai notation
	///       reference, "EX Notes"); hits inside the tighter windows are already Critical Perfect, so
	///       the flag upgrades Perfect/Great/Good-window hits. The flag stays surfaced through
	///       <see cref="Judgement"/>.
	///     - Touch holds score in the hold partition, matching the simai notation reference ("TOUCH
	///       HOLD ... counted as HOLD in the play result; the awarded score is also the same as HOLD").
	///     - Each / Fireworks / star and fade flags have no scoring effect in this reconstruction;
	///       they are surfaced unchanged through <see cref="Judgement"/> for the presentation layer.
	/// </summary>
	public sealed class GameplayEngine
	{
		private const int PartitionTap   = 0;
		private const int PartitionTouch = 1;
		private const int PartitionHold  = 2;
		private const int PartitionSlide = 3;
		private const int PartitionBreak = 4;
		private const int PartitionCount = 5;

		private static readonly int[]    PartitionWeights = { 1, 1, 2, 3, 5 };
		private static readonly double[] GradePoints      = { 1.0, 1.0, 0.8, 0.5, 0.0 };
		private static readonly int[]    DxWeights        = { 3, 2, 1, 0, 0 };

		private const byte StyleSlideLadder = 1 << 0;
		private const byte StyleTouchScale  = 1 << 1;
		private const byte StyleMine        = 1 << 2;
		private const byte StyleEx          = 1 << 3;

		/// <summary>JudgementStats break perfect-extra threshold (seconds).</summary>
		private const double BreakPerfectTightOffset = 0.033335;

		public RhythmChart Chart { get; }

		/// <summary>One state per chart note, index-aligned with <see cref="RhythmChart.Notes"/>.</summary>
		public NoteState[] States { get; }

		public bool IsComplete => _judgedNotes >= _count;

		/// <summary>Chart time of the most recent tick.</summary>
		public double Time { get; private set; }

		public ScoreSnapshot Score => _score;

		/// <summary>Result table in row-major order: TAP, HOLD, SLIDE, TOUCH, BREAK × JudgeGrade.</summary>
		public int[] BuildResultJudgementTable()
		{
			const int grades = 5;
			var cells = new int[PartitionCount * grades];
			for (int i = 0; i < _count; i++)
			{
				if (States[i].Status != NoteStatus.Completed)
					continue;
				int row = _partition[i] switch
				{
					PartitionTap => 0,
					PartitionHold => 1,
					PartitionSlide => 2,
					PartitionTouch => 3,
					_ => 4
				};
				cells[row * grades + (int)States[i].Grade]++;
			}
			return cells;
		}

		public event Action<Judgement> Judged;
		public event Action<Judgement> NoteEngaged;
		public event Action<int, int, int> SlideCheckpointAdvanced;

		private readonly GameplayOptions _options;

		public const double MaxWideWindowScale = 1.45;
		private readonly double _wide;
		private readonly NoteDefinition[] _notes;
		private readonly int _count;

		private readonly byte[]   _sensorId;
		private readonly ulong[]  _sensorBit;
		private readonly byte[]   _style;
		private readonly byte[]   _partition;
		private readonly double[] _noteTime;
		private readonly double[] _endTime;
		private readonly double[] _bestWindow;
		private readonly double[] _holdLastCovered;
		private readonly double[] _slideStart;
		private readonly double[] _slideLead;
		private readonly double[] _preferredSensorTime = new double[BoardLayout.SensorCount];
		private readonly double[] _preferredSensorDistance = new double[BoardLayout.SensorCount];
		private readonly double[] _consumedSensorTime = new double[BoardLayout.SensorCount];

		private readonly int[]    _maxCount;
		private readonly double[] _points;
		private readonly int[]    _gradeCounts;
		private int    _judgedNotes;
		private int    _combo;
		private int    _maxCombo;
		private int    _dxScore;
		private int    _fastCount;
		private int    _lateCount;
		private double _breakExtras;
		private int _judgedBaseWeight;
		private int    _breakCritical;
		private int    _breakPassed;
		private double _totalPoints;
		private ScoreSnapshot _score;

		private int    _cursor;
		private int    _scanLimit;
		private double _leadHorizon;

		public GameplayEngine(RhythmChart chart, GameplayOptions options = null)
		{
			Chart   = chart ?? throw new ArgumentNullException(nameof(chart));
			_options = options ?? new GameplayOptions();
			_wide    = Math.Clamp(_options.WideWindowScale, 1.0, MaxWideWindowScale);

			_notes = chart.Notes ?? Array.Empty<NoteDefinition>();
			_count = _notes.Length;

			_sensorId         = new byte[_count];
			_sensorBit        = new ulong[_count];
			_style            = new byte[_count];
			_partition        = new byte[_count];
			_noteTime         = new double[_count];
			_endTime          = new double[_count];
			_bestWindow       = new double[_count];
			_holdLastCovered  = new double[_count];
			_slideStart       = new double[_count];
			_slideLead        = new double[_count];
			_maxCount         = new int[PartitionCount];
			_points           = new double[PartitionCount];
			_gradeCounts      = new int[5];
			States            = new NoteState[_count];

			for (var i = 0; i < _count; i++)
			{
				var note = _notes[i] ?? throw new ArgumentException($"Chart note {i} is null.");

				if (double.IsNaN(note.Time) || double.IsInfinity(note.Time))
					throw new ArgumentException($"Chart note {note.Id} has a non-finite time.");

				if (double.IsNaN(note.Duration) || double.IsInfinity(note.Duration) || note.Duration < 0.0)
					throw new ArgumentException($"Chart note {note.Id} has an invalid duration {note.Duration}.");

				if (double.IsNaN(note.SlideDelay) || double.IsInfinity(note.SlideDelay) || note.SlideDelay < 0.0)
					throw new ArgumentException($"Chart note {note.Id} has an invalid slide delay {note.SlideDelay}.");

				States[i]     = new NoteState();
				_noteTime[i]  = note.Time;
				_endTime[i]   = note.EndTime;
				var sensorId  = BoardLayout.GetSensorId(note.Location);
				_sensorId[i]  = (byte)sensorId;
				_sensorBit[i] = 1UL << sensorId;

				var style = (byte)0;
				if (note.Kind == NoteKind.Slide)
					style |= StyleSlideLadder;
				if (note.Kind == NoteKind.Touch || note.Kind == NoteKind.TouchHold)
					style |= StyleTouchScale;
				if ((note.Flags & NoteFlags.Mine) != 0)
					style |= StyleMine;
				if ((note.Flags & NoteFlags.Ex) != 0)
					style |= StyleEx;
				_style[i] = style;

				var partition = (note.Flags & NoteFlags.Break) != 0
					                ? PartitionBreak
					                : note.Kind switch
					                {
						                NoteKind.Tap       => PartitionTap,
						                NoteKind.Touch     => PartitionTouch,
						                NoteKind.Hold      => PartitionHold,
						                NoteKind.TouchHold => PartitionHold,
						                NoteKind.Slide     => PartitionSlide,
						                _                  => PartitionTap
					                };
				_partition[i] = (byte)partition;
				_maxCount[partition]++;

				var scale = (style & StyleTouchScale) != 0 ? _options.TouchWindowMultiplier : 1.0;
				_bestWindow[i] = _options.GoodWindow * scale * ((style & StyleMine) != 0 ? 1.0 : _wide);

				if (note.Kind == NoteKind.Slide)
				{
					if (note.Segments == null || note.Segments.Length == 0)
						throw new ArgumentException($"Slide note {note.Id} has no segments; refusing an empty path.");

					SlidePathBaker.Bake(note);

					if (note.Geometry == null || note.Geometry.Checkpoints == null ||
					    note.Geometry.Checkpoints.Length == 0)
						throw new ArgumentException($"Slide note {note.Id} baked no checkpoints.");

					_slideStart[i] = note.Time + note.SlideDelay;
					_slideLead[i]  = Math.Min(_options.SlideGoodWindow, note.Duration * 0.5);
					_slideLead[i]  = Math.Max(0.0, _slideLead[i]);
				}
			}

			for (var p = 0; p < PartitionCount; p++)
				_totalPoints += _maxCount[p] * PartitionWeights[p];

			_leadHorizon = Math.Max(_options.GoodWindow * Math.Max(1.0, _options.TouchWindowMultiplier),
			                        _options.SlideGoodWindow) * _wide;

			RefreshScore();
		}

		/// <summary>
		///     Advances judgement to <paramref name="chartTime"/> with the input frame's sensor state.
		///     Deterministic: every consumer-visible transition depends only on the tick sequence.
		/// </summary>
		public void Tick(double chartTime, in SensorFrame sensors)
		{
			Time = chartTime;

			if (_count == 0)
				return;

			var now   = chartTime + _options.TimingOffsetSeconds;
			var press = sensors.Pressed;
			var held  = sensors.Held;

			for (var s = 0; s < BoardLayout.SensorCount; s++)
				_consumedSensorTime[s] = double.NaN;

			var horizon = now + _leadHorizon;
			while (_scanLimit < _count && _noteTime[_scanLimit] <= horizon)
				_scanLimit++;

			if (_wide > 1.0 && press != 0)
				SelectWideEdges(now, press);

			for (var i = _cursor; i < _scanLimit; i++)
			{
				var state = States[i];
				if (state.Status == NoteStatus.Completed)
					continue;

				switch (_notes[i].Kind)
				{
					case NoteKind.Tap:
					case NoteKind.Touch:
						TickTapNote(i, now, ref press, held);
						break;
					case NoteKind.Hold:
					case NoteKind.TouchHold:
						TickHoldNote(i, now, ref press, held | sensors.HoldContinuity);
						break;
					case NoteKind.Slide:
						TickSlideNote(i, now, held);
						break;
				}
			}

			while (_cursor < _count && States[_cursor].Status == NoteStatus.Completed)
				_cursor++;
		}

		private void TickTapNote(int index, double now, ref ulong press, ulong held)
		{
			var state  = States[index];
			var bit    = _sensorBit[index];
			var window = _bestWindow[index];
			var time   = _noteTime[index];

			if ((_style[index] & StyleMine) != 0)
			{
				if (now >= time - window)
					state.Status = NoteStatus.Active;

				if (now >= time - window && now <= time + window && (held & bit) != 0)
				{
					Finalize(index, JudgeGrade.Miss, now - time);
					return;
				}

				if (now > time + window)
					Finalize(index, JudgeGrade.CriticalPerfect, 0.0);

				return;
			}

			if (now >= time - window)
				state.Status = NoteStatus.Active;

			if (EdgeAvailable(press, _sensorId[index], bit, time))
			{
				var offset = now - time;
				if (offset >= -window && offset <= window)
				{
					ConsumeEdge(ref press, _sensorId[index], bit, time);
					Finalize(index, TapLadder(offset, _style[index]), offset);
					return;
				}
			}

			if (now > time + window)
				Finalize(index, JudgeGrade.Miss, window);
		}

		// A widened window must not let an older off-beat note steal a correctly timed press.
		// Multiple notes on the same sensor at the same chart time keep sharing one edge.
		private void SelectWideEdges(double now, ulong press)
		{
			Array.Fill(_preferredSensorDistance, double.PositiveInfinity);
			for (var i = _cursor; i < _scanLimit; i++)
			{
				if ((press & _sensorBit[i]) == 0 || _notes[i].Kind == NoteKind.Slide ||
				    (_style[i] & StyleMine) != 0 || States[i].Status == NoteStatus.Completed || States[i].Engaged)
					continue;
				int sensor = _sensorId[i];
				double distance = Math.Abs(now - _noteTime[i]);
				if (distance > _bestWindow[i] || distance >= _preferredSensorDistance[sensor])
					continue;
				_preferredSensorDistance[sensor] = distance;
				_preferredSensorTime[sensor] = _noteTime[i];
			}
		}

		private bool EdgeAvailable(ulong press, int sensorId, ulong bit, double time)
		{
			return _consumedSensorTime[sensorId] == time ||
			       ((press & bit) != 0 && (_wide <= 1.0 || _preferredSensorTime[sensorId] == time));
		}

		private void ConsumeEdge(ref ulong press, int sensorId, ulong bit, double time)
		{
			press                         &= ~bit;
			_consumedSensorTime[sensorId]  = time;
		}

		private void TickHoldNote(int index, double now, ref ulong press, ulong held)
		{
			var state  = States[index];
			var bit    = _sensorBit[index];
			var window = _bestWindow[index];
			var time   = _noteTime[index];
			var end    = _endTime[index];
			var isHeld = (held & bit) != 0;

			if (!state.Engaged)
			{
				if (now >= time - window)
					state.Status = NoteStatus.Active;

				if (EdgeAvailable(press, _sensorId[index], bit, time))
				{
					var offset = now - time;
					if (offset >= -window && offset <= window)
					{
						ConsumeEdge(ref press, _sensorId[index], bit, time);
						state.Engaged           = true;
						state.Grade             = TapLadder(offset, _style[index]);
						state.OffsetSeconds     = offset;
						_holdLastCovered[index] = now;
						NoteEngaged?.Invoke(new Judgement(_notes[index].Id, _notes[index].Kind, _notes[index].Flags, state.Grade, offset));
						// Fall through so zero-length holds finalize within this same tick.
					}
					else
					{
						if (now > time + window)
							Finalize(index, JudgeGrade.Miss, window);
						return;
					}
				}
				else
				{
					if (now > time + window)
						Finalize(index, JudgeGrade.Miss, window);
					return;
				}
			}

			if (isHeld)
			{
				_holdLastCovered[index] = now;
			}
			else if (now < end && now - _holdLastCovered[index] > _options.HoldReleaseGrace * _wide)
			{
				Finalize(index, JudgeGrade.Miss, now - end);
				return;
			}

			var duration = end - time;
			if (duration > 0)
			{
				var progress = (now - time) / duration;
				state.Progress = (float)(progress < 0 ? 0 : progress > 1 ? 1 : progress);
			}
			else
			{
				state.Progress = 1f;
			}

			if (now >= end)
			{
				var coveredToEnd = end - _holdLastCovered[index] <= _options.HoldReleaseGrace * _wide;
				Finalize(index,
				         coveredToEnd ? state.Grade : JudgeGrade.Miss,
				         coveredToEnd ? state.OffsetSeconds : now - end);
			}
		}

		private void TickSlideNote(int index, double now, ulong held)
		{
			var note        = _notes[index];
			var state       = States[index];
			var geometry    = note.Geometry;
			var checkpoints = geometry.Checkpoints;
			var start       = _slideStart[index];
			var lead        = _slideLead[index];
			var duration    = note.Duration;
			var end         = _endTime[index];

			if (now < start - lead)
				return;

			state.Status = NoteStatus.Active;

			var current  = state.CheckpointIndex;
			var seen     = state.CheckpointSeenSensors;
			var count    = checkpoints.Length;

			if (current < count && now >= start + checkpoints[current].Progress * duration - lead)
				seen |= held & checkpoints[current].Sensors;

			// Keep path coverage identical to standard play.
			var tolerance = _options.SlideSkipTolerance;
			var newIndex  = current;
			var k         = current;

			while (k < count)
			{
				var checkpoint = checkpoints[k];
				var activate   = start + checkpoint.Progress * duration - lead;
				if (now < activate)
					break;

				var have = k == current ? seen | held : held;
				if ((have & checkpoint.Sensors) == checkpoint.Sensors)
				{
					newIndex  = k + 1;
					k++;
					tolerance = _options.SlideSkipTolerance;
					continue;
				}

				if (checkpoint.RequireAll || tolerance <= 0)
					break;

				tolerance--;
				k++;
			}

			if (newIndex > current)
			{
				state.CheckpointIndex       = newIndex;
				state.CheckpointSeenSensors = 0;
				state.Engaged               = true;
				SlideCheckpointAdvanced?.Invoke(note.Id, newIndex, count);
			}
			else
			{
				state.CheckpointSeenSensors = seen;
			}

			if (duration > 0)
			{
				var progress = (now - start) / duration;
				state.Progress = (float)(progress < 0 ? 0 : progress > 1 ? 1 : progress);
			}
			else
			{
				state.Progress = newIndex > 0 ? 1f : 0f;
			}

			if (newIndex >= count)
			{
				var offset = now - end;
				Finalize(index, SlideLadder(offset), offset);
				return;
			}

			if (now > end + _options.SlideGoodWindow * _wide)
				Finalize(index, JudgeGrade.Miss, _options.SlideGoodWindow * _wide);
		}

		private JudgeGrade TapLadder(double offset, byte style)
		{
			var scale = (style & StyleTouchScale) != 0 ? _options.TouchWindowMultiplier : 1.0;
			var abs   = Math.Abs(offset);

			// simai EX notes: judged Critical Perfect when hit inside the Good window or better
			// (simai notation reference, "EX Notes").
			if ((style & StyleEx) != 0)
				{
				if (abs <= _options.GoodWindow * scale) return JudgeGrade.CriticalPerfect;
				return abs <= _options.GoodWindow * scale * _wide ? JudgeGrade.Good : JudgeGrade.Miss;
			}

			// Wide-window mode only moves the outer edge: a hit that would have missed becomes Good, while
			// the tighter bands keep their shipped offsets so grades still mean what they mean.
			if (abs <= _options.CriticalPerfectWindow * scale) return JudgeGrade.CriticalPerfect;
			if (abs <= _options.PerfectWindow * scale) return JudgeGrade.Perfect;
			if (abs <= _options.GreatWindow * scale) return JudgeGrade.Great;
			if (abs <= _options.GoodWindow * scale * _wide) return JudgeGrade.Good;
			return JudgeGrade.Miss;
		}

		private JudgeGrade SlideLadder(double offset)
		{
			var abs = Math.Abs(offset);

			if (abs <= _options.SlideCriticalPerfectWindow) return JudgeGrade.CriticalPerfect;
			if (abs <= _options.SlidePerfectWindow) return JudgeGrade.Perfect;
			if (abs <= _options.SlideGreatWindow) return JudgeGrade.Great;
			if (abs <= _options.SlideGoodWindow * _wide) return JudgeGrade.Good;
			return JudgeGrade.Miss;
		}

		private void Finalize(int index, JudgeGrade grade, double offset)
		{
			var note  = _notes[index];
			var state = States[index];

			state.Status        = NoteStatus.Completed;
			state.Grade         = grade;
			state.OffsetSeconds = offset;
			state.Progress      = 1f;

			_judgedNotes++;
			_gradeCounts[(int)grade]++;

			if (grade != JudgeGrade.CriticalPerfect && grade != JudgeGrade.Miss)
			{
				if (offset < -0.001)
					_fastCount++;
				else if (offset > 0.001)
					_lateCount++;
			}

			if (grade == JudgeGrade.Miss)
			{
				_combo = 0;
			}
			else if (++_combo > _maxCombo)
			{
				_maxCombo = _combo;
			}

			var partition = _partition[index];
			_judgedBaseWeight += PartitionWeights[partition];
			_points[partition] += GradePoints[(int)grade];
			_dxScore           += DxWeights[(int)grade];

			if (partition == PartitionBreak)
			{
				_breakPassed++;
				if (grade == JudgeGrade.CriticalPerfect)
					_breakCritical++;
				_breakExtras += BreakExtra(grade, offset);
			}

			RefreshScore();
			Judged?.Invoke(new Judgement(note.Id, note.Kind, note.Flags, grade, offset));
		}

		private static double BreakExtra(JudgeGrade grade, double offset)
		{
			switch (grade)
			{
				case JudgeGrade.CriticalPerfect:
					return 1.0;
				case JudgeGrade.Perfect:
					return Math.Abs(offset) <= BreakPerfectTightOffset ? 0.75 : 0.5;
				case JudgeGrade.Great:
					return 0.4;
				case JudgeGrade.Good:
					return 0.3;
				default:
					return 0.0;
			}
		}

		private void RefreshScore()
		{
			_score.TotalNotes      = _count;
			_score.JudgedNotes     = _judgedNotes;
			_score.CriticalPerfect = _gradeCounts[(int)JudgeGrade.CriticalPerfect];
			_score.Perfect         = _gradeCounts[(int)JudgeGrade.Perfect];
			_score.Great           = _gradeCounts[(int)JudgeGrade.Great];
			_score.Good            = _gradeCounts[(int)JudgeGrade.Good];
			_score.Miss            = _gradeCounts[(int)JudgeGrade.Miss];
			_score.Combo           = _combo;
			_score.MaxCombo        = _maxCombo;
			_score.DxScore         = _dxScore;
			_score.MaxDxScore      = _count * 3;
			_score.FastCount       = _fastCount;
			_score.LateCount       = _lateCount;
			double earnedBase = ComputeBaseAchievement();
			_score.Achievement = earnedBase + (_maxCount[PartitionBreak] > 0 ? _breakExtras / _maxCount[PartitionBreak] : 0.0);
			_score.ClearStatus = ComputeClearStatus();
			double baseLoss = _totalPoints > 0 ? 100.0 * _judgedBaseWeight / _totalPoints - earnedBase : 0.0;
			double bonusLoss = _maxCount[PartitionBreak] > 0
				? (_breakPassed - _breakExtras) / _maxCount[PartitionBreak] : 0.0;
			_score.AchievementFrom101 = Math.Clamp(101.0 - baseLoss - bonusLoss, 0.0, 101.0);
			double earnedBonus = _maxCount[PartitionBreak] > 0 ? _breakExtras / _maxCount[PartitionBreak] : 0.0;
			_score.AchievementFrom100 = Math.Clamp(100.0 - baseLoss + earnedBonus, 0.0, 101.0);
		}

		private double ComputeBaseAchievement()
		{
			if (_totalPoints <= 0)
				return 0.0;

			var baseScore = 100.0 / _totalPoints;
			var total     = 0.0;

			for (var p = 0; p < PartitionCount; p++)
				total += _points[p] * baseScore * PartitionWeights[p];


			return total;
		}

		private ClearStatus ComputeClearStatus()
		{
			var achievement = _score.Achievement;
			var allPassed   = _judgedNotes >= _count;
			var cleared     = achievement >= 80.0 && allPassed;

			// While the song is still running, never report Failed (AchievementStats.EvaluateClearType).
			if (allPassed && !cleared)
				return ClearStatus.Failed;

			if (_gradeCounts[(int)JudgeGrade.Miss] >= 1)
				return ClearStatus.Clear;

			if (_gradeCounts[(int)JudgeGrade.Good] >= 1)
				return ClearStatus.FullCombo;

			if (_gradeCounts[(int)JudgeGrade.Great] >= 1)
				return ClearStatus.FullComboPlus;

			if (_maxCount[PartitionBreak] == 0)
				return ClearStatus.AllPerfect;

			return _breakCritical == _breakPassed ? ClearStatus.AllPerfectPlus : ClearStatus.AllPerfect;
		}
	}
}
