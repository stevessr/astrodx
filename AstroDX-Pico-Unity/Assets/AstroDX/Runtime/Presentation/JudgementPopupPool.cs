using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Pooled judgement text popups ("CRITICAL PERFECT", "PERFECT", "GREAT", "GOOD", "MISS")
	///     rendered with TextMesh using the engine built-in font (no bundled/paid fonts).
	///     One text object per pool slot; strings are static constants, so no per-popup string allocation.
	/// </summary>
	public sealed class JudgementPopupPool
	{
		struct Entry
		{
			public TextMesh Text;
			public MeshRenderer Renderer;
			public float T;
			public float Duration;
			public Vector2 Position;
			public Color Color;
			public bool Rainbow;
		}

		const int PoolSize = 24;
		const float Duration = 0.55f;
		/// <summary>Hue revolutions per second of the CRITICAL PERFECT rainbow.</summary>
		const float RainbowHueCyclesPerSecond = 1f;

		static readonly string[] Names =
		{
			"CRITICAL\nPERFECT", "PERFECT", "GREAT", "GOOD", "MISS"
		};

		static readonly string[] FastNames =
		{
			"CRITICAL\nPERFECT", "PERFECT\nFAST", "GREAT\nFAST", "GOOD\nFAST", "MISS"
		};

		static readonly string[] LateNames =
		{
			"CRITICAL\nPERFECT", "PERFECT\nLATE", "GREAT\nLATE", "GOOD\nLATE", "MISS"
		};

		readonly Entry[] _entries;
		readonly Font _font;
		int _next;

		public JudgementPopupPool(Transform parent, Font font)
		{
			_font    = font;
			_entries = new Entry[PoolSize];

			for (var i = 0; i < PoolSize; i++)
			{
				var go = new GameObject("JudgeText" + i);
				go.transform.SetParent(parent, false);

				var text = go.AddComponent<TextMesh>();
				text.font          = font;
				text.fontSize      = 96;
				text.characterSize = 0.006f;
				text.anchor        = TextAnchor.MiddleCenter;
				text.alignment     = TextAlignment.Center;
				text.richText      = false;
				text.text          = string.Empty;

				var renderer = go.GetComponent<MeshRenderer>();
				renderer.sharedMaterial = font.material;
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.sortingOrder = 10;
				renderer.enabled = false;

				_entries[i] = new Entry
				{
					Text = text,
					Renderer = renderer
				};
			}
		}

		public void Push(in Judgement judgement, in Vector2 boardPosition)
		{
			var index = _next++ % PoolSize;
			ref var entry = ref _entries[index];

			// Pull outer-ring popups inward so VR hands/controllers tapping the ring don't occlude them.
			Vector2 displayPos = boardPosition.sqrMagnitude > 0.72f ? boardPosition * 0.78f : boardPosition;

			entry.T        = 0f;
			entry.Duration = Duration;
			entry.Position = displayPos;
			entry.Color    = GradePalette.Get(judgement.Flags, judgement.Grade);

			var isMine = (judgement.Flags & NoteFlags.Mine) != 0;
			if (isMine)
				entry.Color = new Color(1f, 0.30f, 0.30f, 1f);

			string label;
			if (isMine)
			{
				label = "MINE";
			}
			else if (judgement.Grade != JudgeGrade.CriticalPerfect && judgement.Grade != JudgeGrade.Miss && System.Math.Abs(judgement.OffsetSeconds) > 0.017)
			{
				bool isFast = judgement.OffsetSeconds < 0.0;
				label = isFast ? FastNames[(int)judgement.Grade] : LateNames[(int)judgement.Grade];
				entry.Color = Color.Lerp(entry.Color,
					isFast ? new Color(0.40f, 0.88f, 1f, 1f) : new Color(1f, 0.45f, 0.30f, 1f),
					0.25f);
			}
			else
			{
				label = Names[(int)judgement.Grade];
			}

			// Official CRITICAL PERFECT wears a rainbow whose hue cycles frame by frame in
			// Tick; every other judgement keeps its official grade color untouched.
			entry.Rainbow = !isMine && judgement.Grade == JudgeGrade.CriticalPerfect;

			entry.Text.text = label;
			entry.Text.color = entry.Color;

			// Miss popups and mine hits use the note position; slide judgements use provided end position.
			entry.Text.transform.localPosition = new Vector3(entry.Position.x, entry.Position.y, -0.05f);
			entry.Text.transform.localScale    = Vector3.one * 1.24f;

			entry.Renderer.enabled = true;
		}

		public void Tick(float deltaTime)
		{
			for (var i = 0; i < PoolSize; i++)
			{
				ref var entry = ref _entries[i];
				if (entry.Duration <= 0f)
					continue;

				entry.T += deltaTime;
				var progress = entry.T / entry.Duration;
				if (progress >= 1f)
				{
					entry.Duration = 0f;
					entry.Renderer.enabled = false;
					continue;
				}

				// Pop-in scale punch + rise and fade.
				var popScale = progress < 0.16f ? Mathf.Lerp(1.24f, 1.0f, progress / 0.16f) : 1.0f;
				entry.Text.transform.localScale = Vector3.one * popScale;

				var pos = entry.Position + new Vector2(0f, progress * 0.06f);
				entry.Text.transform.localPosition = new Vector3(pos.x, pos.y, -0.05f);

				var color = entry.Color;
				if (entry.Rainbow)
				{
					// The rainbow rides the popup's own clock, so the hue advances every frame.
					Color.RGBToHSV(entry.Color, out float hue, out float sat, out float val);
					color = Color.HSVToRGB(Mathf.Repeat(hue + entry.T * RainbowHueCyclesPerSecond, 1f), sat, val);
				}
				color.a = 1f - progress * progress;
				entry.Text.color = color;
			}
		}

		public void Clear()
		{
			for (var i = 0; i < PoolSize; i++)
			{
				_entries[i].Duration = 0f;
				_entries[i].Renderer.enabled = false;
			}
			_next = 0;
		}
	}
}
