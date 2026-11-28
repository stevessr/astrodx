using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Judgement burst feedback (break gold burst, EX tint, mine red, plain hit pop) rendered as
	///     pooled sprites. Per-frame work touches only slots currently animating; no allocations.
	/// </summary>
	public sealed class FeedbackPool
	{
		struct Entry
		{
			public SpriteRenderer Glow;
			public SpriteRenderer Ring;
			public float T;
			public float Duration;
			public Vector2 Position;
			public Color Color;
			public float Scale;
			public bool Active;
		}

		const int PoolSize = 64;
		const float Duration = 0.42f;

		readonly Entry[]  _entries;
		readonly SpritePool _pool;
		int _next;

		public FeedbackPool(Transform parent, int sortingOrder = 7, Material spriteMaterial = null)
		{
			_pool    = new SpritePool(parent, "Burst", sortingOrder, spriteMaterial);
			_entries = new Entry[PoolSize];
		}

		public void Push(in Judgement judgement, in Vector2 position)
		{
			if (judgement.Grade == JudgeGrade.Miss && (judgement.Flags & NoteFlags.Mine) == 0)
				return;

			bool isBreak = (judgement.Flags & NoteFlags.Break) != 0;
			bool isFireworks = (judgement.Flags & NoteFlags.Fireworks) != 0;
			float scale = isBreak ? 0.36f : isFireworks ? 0.40f : 0.24f;
			Color color = (judgement.Flags & NoteFlags.Mine) != 0
				? new Color(1f, 0.28f, 0.30f, 1f)
				: GradePalette.Get(judgement.Flags, judgement.Grade);

			SpawnEntry(position, color, scale, Duration);

			if ((isBreak || isFireworks) && judgement.Grade != JudgeGrade.Miss)
			{
				Color outerColor = isFireworks
					? new Color(1.00f, 0.72f, 0.25f, 1f)
					: Color.Lerp(color, Color.white, 0.30f);
				SpawnEntry(position, outerColor, isFireworks ? 0.56f : 0.46f, isFireworks ? 0.56f : 0.48f);
			}
		}

		void SpawnEntry(in Vector2 position, in Color color, float scale, float duration)
		{
			var index = _next++ % PoolSize;
			ref var entry = ref _entries[index];

			entry.T        = 0f;
			entry.Duration = duration;
			entry.Position = position;
			entry.Color    = color;
			entry.Scale    = scale;

			var glow = entry.Glow ?? (entry.Glow = _pool.Get());
			var ring = entry.Ring ?? (entry.Ring = _pool.Get());
			entry.Active = true;

			glow.enabled = true;
			glow.sprite  = ProceduralArt.Get(ProceduralArt.Shape.Glow);
			glow.color   = entry.Color;
			glow.sortingOrder = 7;

			ring.enabled = true;
			ring.sprite  = ProceduralArt.Get(ProceduralArt.Shape.RingThin);
			ring.color   = Color.Lerp(entry.Color, Color.white, 0.45f);
			ring.sortingOrder = 8;

			var pos3 = new Vector3(position.x, position.y, -0.03f);
			glow.transform.localPosition = pos3;
			glow.transform.localScale    = new Vector3(entry.Scale, entry.Scale, 1f);

			ring.transform.localPosition = new Vector3(position.x, position.y, -0.031f);
			ring.transform.localScale    = new Vector3(entry.Scale * 0.7f, entry.Scale * 0.7f, 1f);
		}

		public void Tick(float deltaTime)
		{
			for (var i = 0; i < PoolSize; i++)
			{
				ref var entry = ref _entries[i];
				if (!entry.Active)
					continue;

				entry.T += deltaTime;
				var progress = entry.T / entry.Duration;
				if (progress >= 1f)
				{
					entry.Active = false;
					if (entry.Glow != null) entry.Glow.enabled = false;
					if (entry.Ring != null) entry.Ring.enabled = false;
					continue;
				}

				var glowScale = entry.Scale * (1f + progress * 1.7f);
				entry.Glow.transform.localScale = new Vector3(glowScale, glowScale, 1f);
				var color = entry.Color;
				color.a = (1f - progress) * 0.9f;
				entry.Glow.color = color;

				var ringScale = entry.Scale * (0.7f + progress * 2.1f);
				entry.Ring.transform.localScale = new Vector3(ringScale, ringScale, 1f);
				var rc = Color.Lerp(entry.Color, Color.white, 0.45f);
				rc.a = (1f - progress * progress) * 0.85f;
				entry.Ring.color = rc;
			}
		}

		public void Clear()
		{
			for (var i = 0; i < PoolSize; i++)
			{
				_entries[i].Active = false;
				if (_entries[i].Glow != null) _entries[i].Glow.enabled = false;
				if (_entries[i].Ring != null) _entries[i].Ring.enabled = false;
			}
			_next = 0;
		}
	}
}
