using System;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Clean-room procedural hit-sound synthesizer and player for maimai-style key/note sounds
	///     (Tap, Ex, Break, Touch, Slide, and soft physical button tick). Zero external audio assets;
	///     all clips are synthesized once at startup and disposed on teardown.
	/// </summary>
	public sealed class HitSoundPlayer : IDisposable
	{
		const int SampleRate = 44100;

		readonly AudioSource _source;
		readonly AudioClip _tapClip;
		readonly AudioClip _exClip;
		readonly AudioClip _breakClip;
		readonly AudioClip _breakGreatClip;
		readonly AudioClip _touchClip;
		readonly AudioClip _slideClip;
		readonly AudioClip _slideTickClip;
		readonly AudioClip _buttonTickClip;
		readonly AudioClip _coinClip;
		readonly AudioClip _screenChimeClip;

		public HitSoundPlayer(AudioSource source)
		{
			_source = source;
			_tapClip        = CreateTapClip();
			_exClip         = CreateExClip();
			_breakClip      = CreateBreakClip(bright: true);
			_breakGreatClip = CreateBreakClip(bright: false);
			_touchClip      = CreateTouchClip();
			_slideClip      = CreateSlideClip();
			_slideTickClip  = CreateSlideTickClip();
			_buttonTickClip = CreateButtonTickClip();
			_coinClip       = CreateCoinClip();
			_screenChimeClip = CreateScreenChimeClip();
		}

		public AudioClip TapClip        => _tapClip;
		public AudioClip ExClip         => _exClip;
		public AudioClip BreakClip      => _breakClip;
		public AudioClip TouchClip      => _touchClip;
		public AudioClip SlideClip      => _slideClip;
		public AudioClip SlideTickClip  => _slideTickClip;
		public AudioClip ButtonTickClip => _buttonTickClip;
		public AudioClip CoinClip       => _coinClip;
		public AudioClip ScreenChimeClip => _screenChimeClip;

		public void PlayJudgement(in Judgement judgement, float volume)
		{
			if (_source == null || volume <= 0.001f)
				return;

			if (judgement.Grade == JudgeGrade.Miss)
				return;

			AudioClip clip;
			float scale = 1f;

			if ((judgement.Flags & NoteFlags.Break) != 0)
			{
				bool top = judgement.Grade == JudgeGrade.CriticalPerfect || judgement.Grade == JudgeGrade.Perfect;
				clip  = top ? _breakClip : _breakGreatClip;
				scale = top ? 1.0f : 0.82f;
			}
			else if (judgement.Kind == NoteKind.Touch || judgement.Kind == NoteKind.TouchHold)
			{
				clip  = _touchClip;
				scale = 0.90f;
			}
			else if (judgement.Kind == NoteKind.Slide)
			{
				clip  = _slideClip;
				scale = 0.80f;
			}
			else if ((judgement.Flags & NoteFlags.Ex) != 0)
			{
				clip  = _exClip;
				scale = 0.95f;
			}
			else
			{
				clip  = _tapClip;
				scale = 0.90f;
			}

			if (clip != null)
				_source.PlayOneShot(clip, Mathf.Clamp01(volume * scale));
		}

		public void PlayButtonTick(float volume)
		{
			if (_source == null || _buttonTickClip == null || volume <= 0.001f)
				return;

			_source.PlayOneShot(_buttonTickClip, Mathf.Clamp01(volume * 0.25f));
		}

		/// <summary>Metallic coin drop for the cabinet's centre slot.</summary>
		public void PlayCoinInsert(float volume)
		{
			if (_source == null || _coinClip == null || volume <= 0.001f)
				return;

			_source.PlayOneShot(_coinClip, Mathf.Clamp01(volume * 0.7f));
		}

		public void PlaySlideTick(float volume)
		{
			if (_source == null || _slideTickClip == null || volume <= 0.001f)
				return;

			_source.PlayOneShot(_slideTickClip, Mathf.Clamp01(volume * 0.35f));
		}

		public void Dispose()
		{
			DestroyClip(_tapClip);
			DestroyClip(_exClip);
			DestroyClip(_breakClip);
			DestroyClip(_breakGreatClip);
			DestroyClip(_touchClip);
			DestroyClip(_slideClip);
			DestroyClip(_slideTickClip);
			DestroyClip(_buttonTickClip);
			DestroyClip(_coinClip);
			DestroyClip(_screenChimeClip);
		}

		static void DestroyClip(AudioClip clip)
		{
			if (clip != null)
				UnityEngine.Object.DestroyImmediate(clip);
		}

		static AudioClip CreateTapClip()
		{
			const float duration = 0.065f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];
			uint rng = 0x12345678u;

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float envBody = Mathf.Exp(-t * 85f);
				float envSnap = Mathf.Exp(-t * 190f);
				float freq = Mathf.Lerp(980f, 310f, Mathf.Clamp01(t / 0.032f));
				float body = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.55f;
				float click = Mathf.Sin(2f * Mathf.PI * 2450f * t) * 0.25f * envSnap;
				float noise = NextNoise(ref rng) * 0.35f * envSnap;
				data[i] = Mathf.Clamp((body * envBody + click + noise) * 0.85f, -1f, 1f);
			}

			return BuildClip("HitTap", data);
		}

		static AudioClip CreateExClip()
		{
			const float duration = 0.095f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];
			uint rng = 0x2468ACE0u;

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float envBody = Mathf.Exp(-t * 68f);
				float envShimmer = Mathf.Exp(-t * 48f);
				float freq = Mathf.Lerp(1100f, 380f, Mathf.Clamp01(t / 0.030f));
				float body = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.45f * envBody;
				float chime = (Mathf.Sin(2f * Mathf.PI * 1760f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 2640f * t)) * 0.25f * envShimmer;
				float noise = NextNoise(ref rng) * 0.28f * Mathf.Exp(-t * 170f);
				data[i] = Mathf.Clamp((body + chime + noise) * 0.85f, -1f, 1f);
			}

			return BuildClip("HitEx", data);
		}

		static AudioClip CreateBreakClip(bool bright)
		{
			const float duration = 0.22f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];
			uint rng = 0x9E3779B9u;

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float envPunch = Mathf.Exp(-t * 55f);
				float envBell = Mathf.Exp(-t * (bright ? 22f : 32f));
				float envSnap = Mathf.Exp(-t * 110f);

				float punchFreq = Mathf.Lerp(260f, 82f, Mathf.Clamp01(t / 0.045f));
				float punch = Mathf.Sin(2f * Mathf.PI * punchFreq * t) * 0.50f * envPunch;

				float f1 = bright ? 1046.5f : 880f;
				float f2 = bright ? 1568.0f : 1318.5f;
				float f3 = bright ? 2093.0f : 1760.0f;
				float bell = (Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.45f
				              + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.32f
				              + Mathf.Sin(2f * Mathf.PI * f3 * t) * 0.22f) * 0.45f * envBell;

				float noise = NextNoise(ref rng) * 0.35f * envSnap;
				data[i] = Mathf.Clamp((punch + bell + noise) * 0.90f, -1f, 1f);
			}

			return BuildClip(bright ? "HitBreak" : "HitBreakGreat", data);
		}

		static AudioClip CreateTouchClip()
		{
			const float duration = 0.080f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float env = Mathf.Exp(-t * 58f);
				float attack = Mathf.Clamp01(t / 0.002f);
				float freq = Mathf.Lerp(1250f, 1880f, Mathf.Clamp01(t / 0.015f));
				float tone = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.60f
				             + Mathf.Sin(2f * Mathf.PI * freq * 1.5f * t) * 0.22f;
				data[i] = Mathf.Clamp(tone * env * attack * 0.85f, -1f, 1f);
			}

			return BuildClip("HitTouch", data);
		}

		static AudioClip CreateSlideClip()
		{
			const float duration = 0.11f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];
			uint rng = 0xCAFEBABEu;
			float lp = 0f;

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float env = Mathf.Exp(-t * 42f);
				float ping = Mathf.Sin(2f * Mathf.PI * 1396.9f * t) * 0.32f * Mathf.Exp(-t * 48f);
				float n = NextNoise(ref rng);
				lp += (n - lp) * 0.35f;
				float whoosh = lp * 0.40f * env;
				data[i] = Mathf.Clamp((ping + whoosh) * 0.85f, -1f, 1f);
			}

			return BuildClip("HitSlide", data);
		}

		static AudioClip CreateSlideTickClip()
		{
			const float duration = 0.028f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float env = Mathf.Exp(-t * 165f);
				float tone = Mathf.Sin(2f * Mathf.PI * 1980f * t) * 0.45f
				             + Mathf.Sin(2f * Mathf.PI * 2960f * t) * 0.25f;
				data[i] = Mathf.Clamp(tone * env, -1f, 1f);
			}

			return BuildClip("SlideTick", data);
		}

		static AudioClip CreateButtonTickClip()
		{
			const float duration = 0.025f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float env = Mathf.Exp(-t * 220f);
				float tone = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.65f;
				data[i] = Mathf.Clamp(tone * env, -1f, 1f);
			}

			return BuildClip("ButtonTick", data);
		}

		/// <summary>Ready tone for the screen plane: two rising bell strikes.</summary>
		public void PlayScreenChime(float volume)
		{
			if (_source == null || _screenChimeClip == null || volume <= 0.001f)
				return;

			_source.PlayOneShot(_screenChimeClip, Mathf.Clamp01(volume * 0.55f));
		}

		static AudioClip CreateCoinClip()
		{
			// Two-stage coin drop: a bright metallic "tink" as the coin strikes the chute,
			// then a softer second bounce 45 ms later, with a short noise tail.
			const float duration = 0.34f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];
			uint rng = 0x5EED1234u;

			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float first  = Mathf.Exp(-t * 38f);
				float second = t >= 0.045f ? Mathf.Exp(-(t - 0.045f) * 52f) : 0f;
				float tone =
					(Mathf.Sin(2f * Mathf.PI * 2360f * t) * 0.55f +
					 Mathf.Sin(2f * Mathf.PI * 3170f * t) * 0.30f +
					 Mathf.Sin(2f * Mathf.PI * 4680f * t) * 0.15f) * first
					+ (Mathf.Sin(2f * Mathf.PI * 1980f * t) * 0.45f +
					   Mathf.Sin(2f * Mathf.PI * 2890f * t) * 0.22f) * second * 0.7f;
				float clink = NextNoise(ref rng) * 0.22f * Mathf.Exp(-t * 130f);
				data[i] = Mathf.Clamp((tone + clink) * 0.80f, -1f, 1f);
			}

			return BuildClip("CoinInsert", data);
		}
		static AudioClip CreateScreenChimeClip()
		{
			const float duration = 0.46f;
			int len = Mathf.CeilToInt(SampleRate * duration);
			var data = new float[len];
			for (int i = 0; i < len; i++)
			{
				float t = i / (float)SampleRate;
				float value = 0f;
				if (t < 0.18f)
				{
					float env = Mathf.Clamp01(t * 200f) * Mathf.Exp(-t * 8.5f);
					value += env * (Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.45f +
						Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.12f);
				}
				if (t >= 0.18f)
				{
					float local = t - 0.18f;
					float env = Mathf.Clamp01(local * 200f) * Mathf.Exp(-local * 8.0f);
					value += env * (Mathf.Sin(2f * Mathf.PI * 1318.5f * local) * 0.40f +
						Mathf.Sin(2f * Mathf.PI * 2637f * local) * 0.09f);
				}
				data[i] = Mathf.Clamp(value * 0.85f, -1f, 1f);
			}
			return BuildClip("ScreenChime", data);
		}
		static float NextNoise(ref uint state)
		{
			state ^= state << 13;
			state ^= state >> 17;
			state ^= state << 5;
			return (state / (float)uint.MaxValue) * 2f - 1f;
		}

		static AudioClip BuildClip(string name, float[] samples)
		{
			var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
			clip.SetData(samples, 0);
			return clip;
		}
	}
}
