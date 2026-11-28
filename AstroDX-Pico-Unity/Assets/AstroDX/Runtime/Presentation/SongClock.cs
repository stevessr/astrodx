using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     DSP-driven song clock: schedules the user's audio on the audio DSP timeline and exposes
	///     chart time from the same clock (never Time.timeScale).
	///     ChartTime = (dspNow − scheduledAudioStart) − FirstOffset, so chart time zero always coincides
	///     with audio time FirstOffset:
	///     · FirstOffset &gt; 0 (audio intro before the first note): the clip starts immediately and the
	///       chart pre-roll is negative for FirstOffset seconds.
	///     · FirstOffset &lt; 0 (chart begins before the audio): the clip start is delayed by −FirstOffset,
	///       so the early notes play during a silent pre-audio lead-in instead of being instantly missed.
	///     Pause freezes chart time and audio together; resume continues with no timeline jump.
	/// </summary>
	public sealed class SongClock
	{
		const double PreRoll = 0.25; // guaranteed pre-roll before chart time zero

		AudioSource _source;
		double _audioStartDsp;   // DSP time at which the clip begins
		double _pauseDsp;        // DSP time of the last pause
		double _firstOffset;
		bool   _playing;
		bool   _needsReschedule; // paused before the clip actually started

		double _lastRawDsp;
		double _smoothedDsp;
		double _lastRealTime;
		double _lastDspAdvanceRealTime;
		bool   _smoothInitialized;

		public AudioSource Source => _source;

		public void BindSource(AudioSource source) => _source = source;

		public void Start(AudioClip clip, double firstOffset)
		{
			if (_source == null || clip == null)
				return;

			_firstOffset = firstOffset;
			_needsReschedule = false;
			_smoothInitialized = false;

			// Delay the clip when the chart starts before the audio; always keep a small pre-roll.
			var leadIn = (firstOffset < 0 ? -firstOffset : 0) + PreRoll;

			_audioStartDsp = AudioSettings.dspTime + leadIn;

			_source.clip  = clip;
			_source.time  = 0f;
			_source.PlayScheduled(_audioStartDsp);

			_playing = true;
		}

		/// <summary>
		///     Advances smoothed DSP playback time between discrete OS audio buffer callbacks so
		///     approaching notes glide smoothly at 90Hz instead of stepping on ~21ms mixer chunks.
		/// </summary>
		public void Step() => Step(AudioSettings.dspTime, Time.realtimeSinceStartupAsDouble);

		/// <summary>Pure deterministic step over explicit DSP and real-time clocks (unit-testable).</summary>
		public void Step(double dspNow, double realNow)
		{
			if (!_playing)
				return;

			if (!_smoothInitialized)
			{
				_lastRawDsp = dspNow;
				_smoothedDsp = dspNow;
				_lastRealTime = realNow;
				_lastDspAdvanceRealTime = realNow;
				_smoothInitialized = true;
				return;
			}

			double realDt = realNow - _lastRealTime;
			if (realDt < 0.0)
				realDt = 0.0;
			else if (realDt > 0.1)
				realDt = 0.1;
			_lastRealTime = realNow;

			double prev = _smoothedDsp;
			_smoothedDsp += realDt;

			if (dspNow > _lastRawDsp + 1e-6)
			{
				_lastRawDsp = dspNow;
				_lastDspAdvanceRealTime = realNow;
				double err = dspNow - _smoothedDsp;
				if (System.Math.Abs(err) > 0.05)
				{
					_smoothedDsp = dspNow;
				}
				else
				{
					_smoothedDsp += err * 0.25;
					if (_smoothedDsp < prev)
						_smoothedDsp = prev;
				}
			}
			else if (realNow - _lastDspAdvanceRealTime > 0.15)
			{
				// Audio DSP stalled; lock to actual audio clock instead of drifting ahead.
				_smoothedDsp = dspNow;
			}
		}

		/// <summary>Chart time (seconds); negative during pre-roll, frozen while paused.</summary>
		public double ChartTime
		{
			get
			{
				if (!_playing)
					return _pauseDsp - _audioStartDsp - _firstOffset;

				double dsp = _smoothInitialized ? _smoothedDsp : AudioSettings.dspTime;
				return dsp - _audioStartDsp - _firstOffset;
			}
		}

		public void Pause()
		{
			if (!_playing)
				return;

			_pauseDsp = _smoothInitialized ? _smoothedDsp : AudioSettings.dspTime;
			_playing  = false;
			_smoothInitialized = false;

			if (_source == null)
				return;

			if (AudioSettings.dspTime < _audioStartDsp)
			{
				// The clip has not begun: cancel the schedule and remember to re-schedule on resume.
				_needsReschedule = true;
				_source.Stop();
			}
			else
			{
				_source.Pause();
			}
		}

		public void Resume()
		{
			if (_playing)
				return;

			var resumeDsp = AudioSettings.dspTime;

			// Shift the audio anchor by the paused duration so the chart timeline is continuous.
			var pausedDuration = resumeDsp - _pauseDsp;

			if (_needsReschedule)
			{
				_needsReschedule = false;

				// Re-create the pending lead-in window from where the pause happened.
				_audioStartDsp += pausedDuration;

				if (_source != null && _source.clip != null)
					_source.PlayScheduled(_audioStartDsp);
			}
			else
			{
				_audioStartDsp += pausedDuration;
				if (_source != null && _source.clip != null)
					_source.UnPause();
			}

			_smoothInitialized = false;
			_playing = true;
		}

		public void Stop()
		{
			_playing           = false;
			_needsReschedule   = false;
			_smoothInitialized = false;
			_pauseDsp          = 0;

			if (_source == null)
				return;

			_source.Stop();
			_source.clip = null;
		}
	}
}
