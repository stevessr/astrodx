using System;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     High-level player session: owns GameplayEngine lifecycle for one play attempt. The app feeds
	///     DSP chart time and the input frame; this class ticks the engine only while Playing.
	/// </summary>
	public sealed class PlaySession
	{
		public GameplayEngine Engine { get; private set; }
		public bool Finished { get; private set; }

		public event Action<Judgement> Judged;
		public event Action<Judgement> NoteEngaged;
		public event Action<int, int, int> SlideCheckpointAdvanced;

		public void Start(RhythmChart chart, GameplayOptions options)
		{
			Engine   = new GameplayEngine(chart, options);
			Finished = false;

			if (Engine != null)
			{
				Engine.Judged += OnJudged;
				Engine.NoteEngaged += OnNoteEngaged;
				Engine.SlideCheckpointAdvanced += OnSlideCheckpointAdvanced;
			}
		}

		void OnJudged(Judgement judgement)
		{
			Judged?.Invoke(judgement);
		}

		void OnNoteEngaged(Judgement judgement)
		{
			NoteEngaged?.Invoke(judgement);
		}

		void OnSlideCheckpointAdvanced(int noteId, int checkpointIndex, int totalCheckpoints)
		{
			SlideCheckpointAdvanced?.Invoke(noteId, checkpointIndex, totalCheckpoints);
		}

		/// <summary>Advances judgement; ignored unless active.</summary>
		public void Tick(double chartTime, in SensorFrame frame)
		{
			if (Finished || Engine == null)
				return;

			Engine.Tick(chartTime, in frame);

			if (Engine.IsComplete)
				Finished = true;
		}

		public void Teardown()
		{
			if (Engine != null)
			{
				Engine.Judged -= OnJudged;
				Engine.NoteEngaged -= OnNoteEngaged;
				Engine.SlideCheckpointAdvanced -= OnSlideCheckpointAdvanced;
				Engine = null;
			}
			Finished = false;
		}

		public ScoreSnapshot Score => Engine != null ? Engine.Score : default;
	}
}
