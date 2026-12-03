using System;
using System.Collections.Generic;
using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Renders every note family in the playfield:
	///     <list type="bullet">
	///         <item>Taps &amp; Stars: white-rimmed notes that fade in at the inner spawn ring and fly radially outward.</item>
	///         <item>Holds: bordered capsule bar (<see cref="ProceduralArt.Shape.Bar"/>) spanning tail to head.</item>
	///         <item>Touches &amp; TouchHolds: center target + 4 inward-converging <see cref="ProceduralArt.Shape.TouchPetal"/> markers.</item>
	///         <item>Each chords: golden circular guide arcs connecting simultaneous approaching notes.</item>
	///         <item>Slides: baked arrow guides that clear sequentially behind the travelling star(s).</item>
	///     </list>
	///     All visuals are pooled and use URP stereo-safe materials (<see cref="VisualMaterialCache.Solid"/>).
	/// </summary>
	public sealed class NoteFieldRenderer
	{
		const float TapDiameter           = 0.21f;
		const float StarDiameter          = 0.25f;
		const float TouchDiameter         = 0.10f;
		const float TouchPetalSize        = 0.11f;
		const float TouchPetalStartOffset = 0.145f;
		const float TouchPetalEndOffset   = 0.032f;
		const float TouchHoldDiameter     = 0.26f;
		const float HoldDiameter          = 0.19f;
		const float HoldBodyWidth         = 0.175f;
		const float ArrowLength           = 0.155f;
		const float SlideStarDiameter     = 0.18f;

		const float CenterSpawnRadius     = 0.20f;
		const float DefaultApproachSpeed  = 5.5f;
		const float SlideArrowFadeSeconds = 0.50f;
		const float ExitSeconds           = 0.16f;
		const float OverdueGuard          = 0.75f;

		const int EachArcPoolSize = 16;
		const int EachArcSegments = 16;
		const float SkinArtScale  = 1f / 4.5f;
		const float ZOffset       = -0.02f;

		float _fadeInSeconds        = 4.0f / DefaultApproachSpeed * 0.25f;
		float _approachSeconds      = 4.0f / DefaultApproachSpeed;
		float _touchFadeInSeconds   = 4.0f / DefaultApproachSpeed * 0.25f;
		float _touchApproachSeconds = 4.0f / DefaultApproachSpeed;
		float _spawnLeadSeconds     = (4.0f / DefaultApproachSpeed) * 1.25f;

		sealed class NoteView
		{
			public int PoolIndex   = -1;
			public int ActiveIndex = -1;
			public int NoteId      = -1;
			public SpriteRenderer Head;
			public SpriteRenderer Outline;
			public SpriteRenderer Body;
			public SpriteRenderer Tail;
			public SpriteRenderer Progress;
			public SpriteRenderer[] Arrows = Array.Empty<SpriteRenderer>();
			public int ArrowCount;
			public SpriteRenderer[] Stars = Array.Empty<SpriteRenderer>();
			public int StarCount;
			public Color BaseColor;
			public float LaneAngleDeg;
			public float CurrentRadius;
			public float CurrentAlpha;
			public bool ApproachVisible;
			public bool Active;
			public bool Judged;
			public float ExitT = -1f;
			public float BaseHeadScale = 1f;
			public float OutlineRatio = 1.15f;
			public float SlideStarBaseScale = SlideStarDiameter;
		}

		readonly Transform _root;
		readonly SkinService _skin;
		readonly FeedbackPool _bursts;
		readonly JudgementPopupPool _texts;
		readonly SpritePool _headPool;
		readonly SpritePool _arrowPool;
		readonly SpritePool _starPool;
		readonly LineRenderer[] _eachArcs;
		readonly Vector3[] _arcPointBuffer = new Vector3[EachArcSegments + 1];

		readonly List<NoteView> _views = new(160);
		readonly List<int>      _active = new(160);

		NoteDefinition[] _notes = Array.Empty<NoteDefinition>();
		int _noteCount;

		SlidePathBake[] _slideBakes = Array.Empty<SlidePathBake>();
		Vector2[] _headPos   = Array.Empty<Vector2>();
		Vector2[] _endPos    = Array.Empty<Vector2>();
		double[]  _headTime  = Array.Empty<double>();
		double[]  _endTime   = Array.Empty<double>();
		double[]  _moveStart = Array.Empty<double>();
		double[]  _duration  = Array.Empty<double>();
		byte[]    _families  = Array.Empty<byte>();
		NoteFlags[] _flags   = Array.Empty<NoteFlags>();
		bool[]    _doubleStar = Array.Empty<bool>();
		int[]     _viewOf    = Array.Empty<int>();

		readonly int[]    _eachScratchIndices = new int[32];
		readonly float[]  _eachScratchAngles  = new float[32];
		readonly double[] _eachProcessedTimes = new double[16];

		int _spawnCursor;

		readonly Dictionary<int, SlidePathBake> _bakeCache = new(128);
		RhythmChart _bakeCacheChart;
		int _bakeCacheSkinRevision;

		public NoteFieldRenderer(Transform boardRoot, SkinService skin, Font popupFont, VisualMaterialCache materials = null)
		{
			_root = new GameObject("NoteField").transform;
			_root.SetParent(boardRoot, false);

			_skin = skin;
			var spriteMat = (materials ?? new VisualMaterialCache()).Solid;

			_bursts = new FeedbackPool(_root, 7, spriteMat);
			_texts  = new JudgementPopupPool(_root, popupFont);

			_headPool  = new SpritePool(_root, "Head", 5, spriteMat);
			_arrowPool = new SpritePool(_root, "Arrow", 3, spriteMat);
			_starPool  = new SpritePool(_root, "Star", 6, spriteMat);

			_eachArcs = new LineRenderer[EachArcPoolSize];
			for (var i = 0; i < EachArcPoolSize; i++)
			{
				var go = new GameObject("EachArc" + i);
				go.transform.SetParent(_root, false);
				var lr = go.AddComponent<LineRenderer>();
				lr.useWorldSpace = false;
				lr.positionCount = EachArcSegments + 1;
				lr.widthMultiplier = 0.014f;
				lr.numCapVertices = 2;
				lr.sortingOrder = 2;
				lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				lr.receiveShadows = false;
				lr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				lr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
				lr.sharedMaterial = spriteMat;
				lr.startColor = NotePalette.EachTint;
				lr.endColor = NotePalette.EachTint;
				lr.enabled = false;
				_eachArcs[i] = lr;
			}
		}

		// Motion styles, after the various maimai DX recreations. The official cabinet grows a
		// note 30% on approach; MaiDXR keeps a lighter pulse because the whole display is a screen
		// rather than a head-sized ring; some players prefer none at all for a clean read.
		/// <summary>0 = official pulse (30%), 1 = subtle (12%), 2 = flat (no motion).</summary>
		float _motionGrow = 0.30f;
		bool _useCabinetNoteArt;
		public bool UseCabinetNoteArt
		{
			get => _useCabinetNoteArt;
			set
			{
				if (_useCabinetNoteArt == value) return;
				_useCabinetNoteArt = value;
				_bakeCacheChart = null;
			}
		}

		public void SetSpeed(float noteSpeed, float touchSpeed)
		{
			float ns = Mathf.Clamp(noteSpeed, 1f, 10f);
			float ts = Mathf.Clamp(touchSpeed, 1f, 10f);
			_approachSeconds      = 4.0f / ns;
			_fadeInSeconds        = _approachSeconds * 0.25f;
			_touchApproachSeconds = 4.0f / ts;
			_touchFadeInSeconds   = _touchApproachSeconds * 0.25f;
			_spawnLeadSeconds     = Mathf.Max(_approachSeconds + _fadeInSeconds, _touchApproachSeconds + _touchFadeInSeconds);
		}

		/// <summary>Sets the approach-motion style: 0 official, 1 subtle, 2 flat.</summary>
		public void SetMotionStyle(int style) =>
			_motionGrow = style switch { 1 => 0.12f, 2 => 0f, _ => 0.30f };

		// ------------------------------------------------------------------ prepare

		public void Prepare(RhythmChart chart)
		{
			Clear();

			if (!ReferenceEquals(_bakeCacheChart, chart) || _bakeCacheSkinRevision != _skin.Revision)
			{
				_bakeCache.Clear();
				_bakeCacheChart = chart;
				_bakeCacheSkinRevision = _skin.Revision;
			}

			_notes     = chart?.Notes ?? Array.Empty<NoteDefinition>();
			_noteCount = _notes.Length;

			_slideBakes = new SlidePathBake[_noteCount];
			_headPos    = new Vector2[_noteCount];
			_endPos     = new Vector2[_noteCount];
			_headTime   = new double[_noteCount];
			_endTime    = new double[_noteCount];
			_moveStart  = new double[_noteCount];
			_duration   = new double[_noteCount];
			_families   = new byte[_noteCount];
			_flags      = new NoteFlags[_noteCount];
			_doubleStar = new bool[_noteCount];
			_viewOf     = new int[_noteCount];

			for (var i = 0; i < _noteCount; i++)
			{
				var note = _notes[i];
				_viewOf[i] = -1;
				if (note == null)
					continue;

				_headPos[i]   = BoardLayout.GetPosition(note.Location);
				_families[i]  = (byte)note.Kind;
				_flags[i]     = note.Flags;
				_headTime[i]  = note.Time;
				_moveStart[i] = note.Time + note.SlideDelay;
				_duration[i]  = note.Duration;
				_endTime[i]   = note.EndTime;

				if (note.Kind == NoteKind.Slide)
				{
					if (!_bakeCache.TryGetValue(i, out var bake))
					{
						bake = SlidePathBake.Build(note.Geometry, UseCabinetNoteArt &&
							_skin.GetSprite(SkinKeys.ArrowFor(note.Flags)) == null && _skin.GetSprite(SkinKeys.Arrow) == null);
						_bakeCache[i] = bake;
					}

					_slideBakes[i] = bake;
					_endPos[i]     = bake.BranchTotal > 0 ? bake.EndPoint : _headPos[i];
				}
				else
				{
					_endPos[i] = _headPos[i];
				}
			}

			// Detect double stars: a star tap sharing time & location with 2+ slide paths.
			for (var i = 0; i < _noteCount; i++)
			{
				var note = _notes[i];
				if (note == null || note.Kind != NoteKind.Tap ||
				    (note.Flags & (NoteFlags.Star | NoteFlags.SpinningStar)) == 0)
					continue;

				int matchingSlides = 0;
				for (var j = i - 1; j >= 0 && Math.Abs(_headTime[j] - note.Time) <= 0.001; j--)
				{
					var other = _notes[j];
					if (other != null && other.Kind == NoteKind.Slide &&
					    other.Location.Group == note.Location.Group &&
					    other.Location.Index == note.Location.Index)
						matchingSlides++;
				}
				for (var j = i + 1; j < _noteCount && Math.Abs(_headTime[j] - note.Time) <= 0.001; j++)
				{
					var other = _notes[j];
					if (other != null && other.Kind == NoteKind.Slide &&
					    other.Location.Group == note.Location.Group &&
					    other.Location.Index == note.Location.Index)
						matchingSlides++;
				}
				if (matchingSlides >= 2)
					_doubleStar[i] = true;
			}

			_spawnCursor = 0;
		}

		public void Clear()
		{
			for (var i = _active.Count - 1; i >= 0; i--)
				ReleaseView(_views[_active[i]]);

			for (var i = 0; i < _eachArcs.Length; i++)
				_eachArcs[i].enabled = false;

			_active.Clear();
			_bursts.Clear();
			_texts.Clear();
			_spawnCursor = 0;

			for (var i = 0; i < _viewOf.Length; i++)
				_viewOf[i] = -1;
		}

		// ------------------------------------------------------------------ judgement

		public void HandleNoteEngaged(in Judgement judgement)
		{
			var id = judgement.NoteId;
			if (id < 0 || id >= _noteCount)
				return;

			_bursts.Push(in judgement, _headPos[id], _skin.HitEffect);
		}

		public void HandleJudgement(in Judgement judgement)
		{
			var id = judgement.NoteId;
			if (id < 0 || id >= _noteCount)
				return;

			var popupPos = _endPos[id];

			_texts.Push(in judgement, popupPos);
			_bursts.Push(in judgement, popupPos, _skin.HitEffect);
			if (UseCabinetNoteArt && FeedbackPool.IsSuccessfulTouchFirework(in judgement))
				_bursts.PushCabinetFirework(in popupPos);

			var activeIndex = _viewOf[id];
			if (activeIndex < 0 || activeIndex >= _active.Count)
				return;

			var view = _views[_active[activeIndex]];
			view.Judged = true;
			view.ApproachVisible = false;
			view.ExitT  = 0f;
		}

		// ------------------------------------------------------------------ tick

		public void Tick(double chartTime, NoteState[] states, float deltaTime)
		{
			while (_spawnCursor < _noteCount)
			{
				if (_headTime[_spawnCursor] - chartTime > _spawnLeadSeconds)
					break;

				SpawnView(_spawnCursor);
				_spawnCursor++;
			}

			for (var i = _active.Count - 1; i >= 0; i--)
			{
				var view = _views[_active[i]];
				if (UpdateView(view, chartTime, states, deltaTime))
					continue;

				var lastIndex = _active.Count - 1;
				var moved     = _views[_active[lastIndex]];

				if (view.NoteId >= 0 && _viewOf[view.NoteId] == i)
					_viewOf[view.NoteId] = -1;

				_active.RemoveAt(lastIndex);

				if (!ReferenceEquals(moved, view))
				{
					_active[i]        = moved.PoolIndex;
					moved.ActiveIndex = i;
					if (moved.NoteId >= 0)
						_viewOf[moved.NoteId] = i;
				}

				view.ActiveIndex = -1;
				ReleaseView(view);
			}

			UpdateEachGuideArcs();
			_bursts.Tick(deltaTime);
			_texts.Tick(deltaTime);
		}

		bool UpdateView(NoteView view, double chartTime, NoteState[] states, float deltaTime)
		{
			var id    = view.NoteId;
			var head  = _headTime[id];
			var end   = _endTime[id];
			var move  = _moveStart[id];
			var dur   = _duration[id];

			view.ApproachVisible = false;

			if (view.Judged || chartTime > end + OverdueGuard)
			{
				if (view.ExitT < 0f)
					view.ExitT = 0f;

				view.ExitT += deltaTime;
				var t = view.ExitT / ExitSeconds;
				if (t >= 1f)
					return false;

				var fade = 1f - t;
				SetAlpha(view, fade);

				if (view.Head != null && view.Head.enabled)
				{
					var s = view.BaseHeadScale * (1f + t * _motionGrow);
					view.Head.transform.localScale = new Vector3(s, s, 1f);
					if (view.Outline != null && view.Outline.enabled)
					{
						var os = s * view.OutlineRatio;
						view.Outline.transform.localScale = new Vector3(os, os, 1f);
					}
				}

				return true;
			}

			var state = states != null && id < states.Length ? states[id] : null;
			var flags = _flags[id];
			var targetPos = _headPos[id];

			switch ((NoteKind)_families[id])
			{
				case NoteKind.Tap:
				{
					EvalApproach(chartTime, head, _fadeInSeconds, _approachSeconds, clampAtRing: false, out float alpha, out float radius, out float fadeScale);
					Vector2 pos = targetPos * radius;
					view.CurrentRadius = radius;
					view.CurrentAlpha = alpha;
					view.ApproachVisible = (flags & NoteFlags.Each) != 0 && radius <= 1.02f;

					if (view.Head != null)
					{
						view.Head.transform.localPosition = new Vector3(pos.x, pos.y, ZOffset);
						Color c = view.BaseColor;
						c.a *= alpha;
						view.Head.color = c;
						ScaleHead(view, fadeScale);

						if ((flags & (NoteFlags.Star | NoteFlags.SpinningStar)) != 0)
						{
							float spinDeg = (flags & NoteFlags.SpinningStar) != 0 ? 360f : 160f;
							Quaternion rot = Quaternion.Euler(0f, 0f, (float)(chartTime * spinDeg));
							view.Head.transform.localRotation = rot;
							if (view.Outline != null)
								view.Outline.transform.localRotation = rot;
						}
					}

					if (view.Outline != null && view.Outline.enabled)
					{
						view.Outline.transform.localPosition = new Vector3(pos.x, pos.y, ZOffset + 0.001f);
						bool isEx = (flags & NoteFlags.Ex) != 0;
						Color oc = isEx ? NotePalette.ExHalo : (_doubleStar[id] ? NotePalette.EachTint : Color.white);
						oc.a = alpha * (isEx ? 0.98f : 0.92f);
						view.Outline.color = oc;
					}
					break;
				}

				case NoteKind.Touch:
				{
					EvalApproach(chartTime, head, _touchFadeInSeconds, _touchApproachSeconds, clampAtRing: true, out float alpha, out float approach, out float fadeScale);
					float approachNorm = Mathf.InverseLerp(CenterSpawnRadius, 1.0f, approach);

					if (view.Head != null)
					{
						Color c = view.BaseColor;
						c.a *= alpha;
						view.Head.color = c;
						ScaleHead(view, fadeScale);
					}

					// 4 inward-converging petals around the touch center.
					float petalOffset = Mathf.Lerp(TouchPetalStartOffset, TouchPetalEndOffset, approachNorm);
					for (var p = 0; p < view.ArrowCount; p++)
					{
						var petal = view.Arrows[p];
						float angleRad = (45f + p * 90f) * Mathf.Deg2Rad;
						Vector2 dir = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));
						Vector2 petalPos = targetPos + dir * petalOffset;
						petal.transform.localPosition = new Vector3(petalPos.x, petalPos.y, ZOffset - 0.002f);
						petal.transform.localRotation = Quaternion.Euler(0f, 0f, angleRad * Mathf.Rad2Deg - 90f);
						Color pc = view.BaseColor;
						pc.a = alpha * 0.95f;
						petal.color = pc;
					}
					break;
				}

				case NoteKind.Hold:
				{
					EvalApproach(chartTime, head, _fadeInSeconds, _approachSeconds, clampAtRing: true, out float headAlpha, out float rHead, out float fadeScale);
					EvalApproach(chartTime, end, _fadeInSeconds, _approachSeconds, clampAtRing: true, out float tailAlpha, out float rTail, out _);
					view.CurrentRadius = rHead;
					view.CurrentAlpha = headAlpha;
					view.ApproachVisible = (flags & NoteFlags.Each) != 0 && chartTime < head;

					Vector2 dir = targetPos.sqrMagnitude > 1e-6f ? targetPos.normalized : Vector2.up;
					float bodyLength = Mathf.Max(0.01f, rHead - rTail);
					Vector2 bodyCenter = dir * ((rHead + rTail) * 0.5f);
					bool engaged = state != null && state.Engaged;
					bool missedHead = chartTime > head && state != null && !state.Engaged;
					Color effectiveBase = missedHead
						? Color.Lerp(view.BaseColor, new Color(0.45f, 0.45f, 0.50f, 1f), 0.65f)
						: view.BaseColor;
					float dimAlpha = missedHead ? headAlpha * 0.55f : headAlpha;

					if (view.Head != null)
					{
						Vector2 headP = dir * rHead;
						view.Head.transform.localPosition = new Vector3(headP.x, headP.y, ZOffset);
						Color hc = engaged
							? Color.Lerp(effectiveBase, new Color(1f, 0.96f, 0.72f, 1f), 0.65f)
							: effectiveBase;
						hc.a *= dimAlpha;
						view.Head.color = hc;
						ScaleHead(view, engaged ? fadeScale * 1.06f : fadeScale);
						if (view.Head.drawMode == SpriteDrawMode.Sliced)
							StretchCabinetHold(view.Head, bodyCenter, rHead - rTail, ZOffset);


						if (view.Outline != null && view.Outline.enabled)
						{
							view.Outline.transform.localPosition = new Vector3(headP.x, headP.y, ZOffset + 0.001f);
							Color oc = (flags & NoteFlags.Ex) != 0 ? NotePalette.ExHalo : Color.white;
							oc.a = dimAlpha * ((flags & NoteFlags.Ex) != 0 ? 0.98f : 0.92f);
							view.Outline.color = oc;
							if (view.Outline.drawMode == SpriteDrawMode.Sliced)
								StretchCabinetHold(view.Outline, bodyCenter, rHead - rTail, ZOffset + 0.001f);
						}
					}

					if (view.Body != null)
					{
						view.Body.enabled = bodyLength > 0.015f;
						view.Body.transform.localPosition = new Vector3(bodyCenter.x, bodyCenter.y, ZOffset + 0.002f);
						view.Body.transform.localRotation = Quaternion.Euler(0f, 0f, view.LaneAngleDeg);
						view.Body.transform.localScale = new Vector3(HoldBodyWidth, bodyLength, 1f);
						Color bc = engaged
							? Color.Lerp(effectiveBase, new Color(1f, 0.95f, 0.65f, 1f), 0.55f)
							: effectiveBase;
						bc.a = (engaged ? 0.96f : 0.84f) * dimAlpha;
						view.Body.color = bc;
					}

					if (view.Tail != null)
					{
						bool showTail = chartTime >= end - (_approachSeconds + _fadeInSeconds);
						view.Tail.enabled = showTail;
						if (showTail)
						{
							Vector2 tailP = dir * rTail;
							view.Tail.transform.localPosition = new Vector3(tailP.x, tailP.y, ZOffset + 0.001f);
							Color tc = effectiveBase;
							tc.a *= tailAlpha * (missedHead ? 0.55f : 1f);
							view.Tail.color = tc;
						}
					}

					if (view.Progress != null && view.Progress.enabled)
					{
						Vector2 headP = dir * rHead;
						view.Progress.transform.localPosition = new Vector3(headP.x, headP.y, ZOffset - 0.001f);
						var progress = Mathf.Clamp01(state?.Progress ?? 0f);
						var s = Mathf.Max(0.001f, progress * HoldDiameter);
						view.Progress.transform.localScale = new Vector3(s, s, 1f);
						view.Progress.color = engaged
							? new Color(1f, 0.96f, 0.55f, 0.92f)
							: new Color(1f, 1f, 1f, 0.35f * dimAlpha);
					}
					break;
				}

				case NoteKind.TouchHold:
				{
					EvalApproach(chartTime, head, _touchFadeInSeconds, _touchApproachSeconds, clampAtRing: true, out float alpha, out float approach, out float fadeScale);
					float approachNorm = Mathf.InverseLerp(CenterSpawnRadius, 1.0f, approach);
					bool engaged = state != null && state.Engaged;
					bool missedHead = chartTime > head && state != null && !state.Engaged;
					float dimAlpha = missedHead ? alpha * 0.55f : alpha;

					if (view.Head != null)
					{
						Color hc = missedHead ? Color.Lerp(view.BaseColor, Color.gray, 0.6f) : view.BaseColor;
						hc.a *= dimAlpha;
						view.Head.color = hc;
						ScaleHead(view, engaged ? fadeScale * 1.05f : fadeScale);
					}

					if (view.Body != null)
					{
						bool preHit = chartTime < head;
						view.Body.enabled = preHit;
						if (preHit)
						{
							float ringSize = TouchHoldDiameter * Mathf.Lerp(1.80f, 1.0f, approachNorm);
							view.Body.transform.localPosition = new Vector3(targetPos.x, targetPos.y, ZOffset - 0.001f);
							view.Body.transform.localRotation = Quaternion.identity;
							view.Body.transform.localScale = new Vector3(ringSize, ringSize, 1f);
							Color bc = view.BaseColor;
							bc.a = alpha * 0.85f;
							view.Body.color = bc;
						}
					}

					// Iconic 4-color converging TouchHold quadrant petals.
					float petalOffset = Mathf.Lerp(TouchPetalStartOffset * 1.35f, TouchPetalEndOffset * 1.45f, approachNorm);
					for (var p = 0; p < view.ArrowCount; p++)
					{
						var petal = view.Arrows[p];
						float angleRad = (45f + p * 90f) * Mathf.Deg2Rad;
						Vector2 dir = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));
						Vector2 petalPos = targetPos + dir * petalOffset;
						petal.transform.localPosition = new Vector3(petalPos.x, petalPos.y, ZOffset - 0.002f);
						petal.transform.localRotation = Quaternion.Euler(0f, 0f, angleRad * Mathf.Rad2Deg - 90f);
						Color pc = (flags & NoteFlags.Break) != 0
							? NotePalette.BreakTint
							: (flags & NoteFlags.Mine) != 0
								? NotePalette.MineTint
								: NotePalette.TouchHoldQuadrants[p & 3];
						pc.a = dimAlpha * (engaged ? 1.0f : 0.92f);
						petal.color = pc;
					}

					if (view.Progress != null && view.Progress.enabled)
					{
						var progress = Mathf.Clamp01(state?.Progress ?? 0f);
						var s = Mathf.Max(0.001f, progress * TouchHoldDiameter * 0.85f);
						view.Progress.transform.localScale = new Vector3(s, s, 1f);
						view.Progress.color = engaged
							? new Color(1f, 0.96f, 0.55f, 0.95f)
							: new Color(1f, 1f, 1f, 0.45f * dimAlpha);
					}
					break;
				}

				case NoteKind.Slide:
				{
					var moveT  = SlideArrowFadeSeconds <= 0f ? 1f : Mathf.Clamp01((float)((chartTime - (move - SlideArrowFadeSeconds)) / SlideArrowFadeSeconds));
					var arrowA = moveT * 0.95f;

					var bake     = _slideBakes[id];
					var progress = dur > 0.0 ? Mathf.Clamp01((float)((chartTime - move) / dur)) : (chartTime >= move ? 1f : 0f);
					var started  = chartTime >= move;

					var checkpoints = _notes[id]?.Geometry?.Checkpoints;
					float clearedProgress = (state != null && checkpoints != null && checkpoints.Length > 0)
						? (float)state.CheckpointIndex / checkpoints.Length
						: progress;

					for (var a = 0; a < view.ArrowCount; a++)
					{
						var arrow = view.Arrows[a];
						var arrowProg = bake != null && a < bake.ArrowProgress.Length ? bake.ArrowProgress[a] : 0f;
						bool consumed = (state != null || started) && bake != null && a < bake.ArrowProgress.Length && arrowProg <= clearedProgress - 0.02f;
						arrow.enabled = !consumed;
						if (!consumed)
						{
							// Sequential wave reveal before departure; keep unconsumed lagging arrows gently dimmed.
							float wave = started ? (arrowProg < progress ? 0.72f : 1f) : Mathf.Clamp01((moveT - arrowProg * 0.45f) / 0.55f);
							var c = arrow.color;
							c.a = arrowA * wave;
							arrow.color = c;
						}
					}

					float starAlpha;
					float starScaleFactor = 1f;
					if ((flags & NoteFlags.SuddenIn) != 0)
					{
						starAlpha = started ? 1f : 0f;
					}
					else if (move > head)
					{
						starAlpha = Mathf.Clamp01((float)((chartTime - head) / (move - head)));
						starScaleFactor = Mathf.Lerp(0.38f, 1.0f, starAlpha);
					}
					else
					{
						starAlpha = chartTime >= head ? 1f : 0f;
					}

					float starScale = view.SlideStarBaseScale * starScaleFactor;
					for (var s = 0; s < view.StarCount; s++)
					{
						var star = view.Stars[s];
						if (bake == null || bake.BranchTotal == 0)
							continue;

						var branch = Mathf.Min(s, bake.BranchTotal - 1);
						SlidePathBake.SampleBranch(bake, branch, started ? progress : 0f, out var pos, out var angle);

						star.transform.localPosition = new Vector3(pos.x, pos.y, ZOffset - 0.01f);
						star.transform.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg - 90f);
						star.transform.localScale    = new Vector3(starScale, starScale, 1f);

						var c = star.color;
						c.a = starAlpha;
						star.color = c;
					}
					break;
				}
			}

			return true;
		}

		void UpdateEachGuideArcs()
		{
			int arcUsed = 0;
			int processedTimesCount = 0;
			int activeCount = _active.Count;

			for (var i = 0; i < activeCount && arcUsed < EachArcPoolSize; i++)
			{
				var vA = _views[_active[i]];
				if (!vA.ApproachVisible)
					continue;

				var noteA = _notes[vA.NoteId];
				if (noteA.Location.Group != SensorGroup.Tap)
					continue;

				double tA = _headTime[vA.NoteId];
				bool alreadyProcessed = false;
				for (var p = 0; p < processedTimesCount; p++)
				{
					if (Math.Abs(_eachProcessedTimes[p] - tA) <= 0.002)
					{
						alreadyProcessed = true;
						break;
					}
				}
				if (alreadyProcessed)
					continue;

				if (processedTimesCount < _eachProcessedTimes.Length)
					_eachProcessedTimes[processedTimesCount++] = tA;

				int groupCount = 0;
				_eachScratchIndices[groupCount] = i;
				_eachScratchAngles[groupCount] = NormalizeAnglePositive(BoardLayout.GetAngle(noteA.Location));
				groupCount++;

				for (var j = i + 1; j < activeCount && groupCount < _eachScratchIndices.Length; j++)
				{
					var vB = _views[_active[j]];
					if (!vB.ApproachVisible)
						continue;
					if (Math.Abs(_headTime[vB.NoteId] - tA) > 0.002)
						continue;

					var noteB = _notes[vB.NoteId];
					if (noteB.Location.Group != SensorGroup.Tap)
						continue;

					_eachScratchIndices[groupCount] = j;
					_eachScratchAngles[groupCount] = NormalizeAnglePositive(BoardLayout.GetAngle(noteB.Location));
					groupCount++;
				}

				if (groupCount < 2)
					continue;

				if (groupCount == 2)
				{
					var v0 = _views[_active[_eachScratchIndices[0]]];
					var v1 = _views[_active[_eachScratchIndices[1]]];
					float a1 = _eachScratchAngles[0];
					float a2 = _eachScratchAngles[1];
					float delta = Mathf.DeltaAngle(a1 * Mathf.Rad2Deg, a2 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
					DrawEachArcSegment(arcUsed++, a1, delta, v0.CurrentRadius, Mathf.Min(v0.CurrentAlpha, v1.CurrentAlpha));
					continue;
				}

				// Insertion sort chord members by positive angle [0, 2*PI).
				for (int a = 1; a < groupCount; a++)
				{
					float keyAngle = _eachScratchAngles[a];
					int keyIdx = _eachScratchIndices[a];
					int b = a - 1;
					while (b >= 0 && _eachScratchAngles[b] > keyAngle)
					{
						_eachScratchAngles[b + 1] = _eachScratchAngles[b];
						_eachScratchIndices[b + 1] = _eachScratchIndices[b];
						b--;
					}
					_eachScratchAngles[b + 1] = keyAngle;
					_eachScratchIndices[b + 1] = keyIdx;
				}

				// Skip the single largest gap around the circle so chords of 3+ notes form a clean open arc.
				int skipEdge = 0;
				float maxGap = -1f;
				const float twoPi = Mathf.PI * 2f;
				for (int k = 0; k < groupCount; k++)
				{
					int next = (k + 1) % groupCount;
					float gap = next == 0
						? (twoPi - _eachScratchAngles[k]) + _eachScratchAngles[0]
						: _eachScratchAngles[next] - _eachScratchAngles[k];
					if (gap > maxGap)
					{
						maxGap = gap;
						skipEdge = k;
					}
				}

				for (int k = 0; k < groupCount && arcUsed < EachArcPoolSize; k++)
				{
					if (k == skipEdge)
						continue;

					int next = (k + 1) % groupCount;
					float a1 = _eachScratchAngles[k];
					float delta = next == 0
						? (twoPi - a1) + _eachScratchAngles[0]
						: _eachScratchAngles[next] - a1;
					if (delta < 0.01f)
						continue;

					var v0 = _views[_active[_eachScratchIndices[k]]];
					var v1 = _views[_active[_eachScratchIndices[next]]];
					DrawEachArcSegment(arcUsed++, a1, delta, v0.CurrentRadius, Mathf.Min(v0.CurrentAlpha, v1.CurrentAlpha));
				}
			}

			for (int i = arcUsed; i < EachArcPoolSize; i++)
			{
				if (_eachArcs[i].enabled)
					_eachArcs[i].enabled = false;
			}
		}

		void DrawEachArcSegment(int poolIndex, float startAngle, float delta, float radius, float alpha)
		{
			var lr = _eachArcs[poolIndex];
			Color arcColor = NotePalette.EachTint;
			arcColor.a = alpha * 0.85f;
			lr.startColor = arcColor;
			lr.endColor = arcColor;

			for (int s = 0; s <= EachArcSegments; s++)
			{
				float ang = startAngle + delta * ((float)s / EachArcSegments);
				_arcPointBuffer[s] = new Vector3(Mathf.Cos(ang) * radius, Mathf.Sin(ang) * radius, ZOffset + 0.004f);
			}
			lr.SetPositions(_arcPointBuffer);
			lr.enabled = true;
		}

		static float NormalizeAnglePositive(float rad)
		{
			const float twoPi = Mathf.PI * 2f;
			float r = rad % twoPi;
			return r < 0f ? r + twoPi : r;
		}

		static void EvalApproach(
			double chartTime,
			double targetTime,
			float fadeInSeconds,
			float approachSeconds,
			bool clampAtRing,
			out float alpha,
			out float radius,
			out float fadeScale)
		{
			float leadSeconds = fadeInSeconds + approachSeconds;
			float elapsed = leadSeconds - (float)(targetTime - chartTime);
			alpha = fadeInSeconds <= 0f ? 1f : Mathf.Clamp01(elapsed / fadeInSeconds);
			fadeScale = Mathf.Lerp(0.60f, 1f, alpha);

			float rawT = approachSeconds <= 0f ? 1f : (elapsed - fadeInSeconds) / approachSeconds;
			float clampedT = clampAtRing ? Mathf.Clamp01(rawT) : Mathf.Clamp(rawT, 0f, 1.12f);
			radius = Mathf.LerpUnclamped(CenterSpawnRadius, 1.0f, clampedT);
		}

		// ------------------------------------------------------------------ spawn/release

		void SpawnView(int noteId)
		{
			var note = _notes[noteId];
			if (note == null)
				return;

			var kind     = (NoteKind)_families[noteId];
			var flags    = _flags[noteId];
			var view     = AcquireView();
			var pos      = _headPos[noteId];
			var color    = _skin.GetColor(
				(flags & NoteFlags.Break) != 0 ? "break" :
				(flags & NoteFlags.Mine) != 0 ? "mine" :
				(flags & NoteFlags.Each) != 0 ? "each" :
				kind == NoteKind.Slide ? "slide" : "tap",
				NoteColorResolver.Resolve(note, note.Location.Index));
			var starLike = (flags & (NoteFlags.Star | NoteFlags.SpinningStar)) != 0;

			view.NoteId          = noteId;
			view.Active          = true;
			view.Judged          = false;
			view.ApproachVisible = false;
			view.ExitT           = -1f;
			view.ActiveIndex     = _active.Count;
			view.BaseColor       = color;
			view.LaneAngleDeg    = pos.sqrMagnitude > 1e-6f ? Mathf.Atan2(pos.y, pos.x) * Mathf.Rad2Deg - 90f : 0f;
			view.OutlineRatio    = (flags & NoteFlags.Ex) != 0 ? 1.26f : (_doubleStar[noteId] ? 1.24f : 1.15f);

			if (kind == NoteKind.Slide)
				SpawnSlide(view, noteId, flags, pos, color);
			else
				SpawnSimple(view, kind, flags, starLike, _doubleStar[noteId], pos, color);

			_active.Add(view.PoolIndex);
			_viewOf[noteId] = view.ActiveIndex;
		}

		void SpawnSimple(NoteView view, NoteKind kind, NoteFlags flags, bool starLike, bool doubleStar, in Vector2 pos, in Color color)
		{
			string key;
			ProceduralArt.Shape fallbackShape;
			float fallbackSize;
			Color tint = color;
			Vector2 initialPos = pos;

			switch (kind)
			{
				case NoteKind.Tap:
					key           = starLike ? SkinKeys.StarFor(flags) : SkinKeys.TapFor(flags);
					fallbackShape = starLike ? ProceduralArt.Shape.Star : ProceduralArt.Shape.Ring;
					fallbackSize  = starLike ? StarDiameter : TapDiameter;
					initialPos    = pos * CenterSpawnRadius;
					break;
				case NoteKind.Touch:
					key           = SkinKeys.TouchDotFor(flags);
					fallbackShape = ProceduralArt.Shape.Circle;
					fallbackSize  = TouchDiameter;
					break;
				case NoteKind.Hold:
					key           = SkinKeys.HoldFor(flags);
					fallbackShape = UseCabinetNoteArt ? ProceduralArt.Shape.CabinetHoldCap : ProceduralArt.Shape.Ring;
					fallbackSize  = HoldDiameter;
					initialPos    = pos * CenterSpawnRadius;
					break;
				default:
					key           = SkinKeys.TouchHoldFor(flags);
					fallbackShape = ProceduralArt.Shape.Ring;
					fallbackSize  = TouchHoldDiameter;
					break;
			}

			var art     = _skin.GetSprite(key);
			var baseKey = kind switch
			{
				NoteKind.Tap   => starLike ? SkinKeys.Star : SkinKeys.Tap,
				NoteKind.Touch => SkinKeys.TouchDot,
				NoteKind.Hold  => SkinKeys.Hold,
				_              => SkinKeys.TouchHoldBg
			};
			if (art == null)
				art = _skin.GetSprite(baseKey);

			var useSkin = art != null;
			if (!useSkin)
				art = ProceduralArt.Get(fallbackShape);

			var head = view.Head ?? (view.Head = _headPool.Get());
			head.sortingOrder = 5;
			float capAngle = !useSkin && kind == NoteKind.Hold && UseCabinetNoteArt ? view.LaneAngleDeg : 0f;
			ConfigureSprite(head, art, fallbackSize, tint, initialPos, capAngle, useSkin);
			view.BaseHeadScale = head.transform.localScale.x;

			if (!useSkin && (kind == NoteKind.Tap || kind == NoteKind.Hold))
			{
				var outline = view.Outline ?? (view.Outline = _headPool.Get());
				outline.sortingOrder = 4;
				bool isEx = (flags & NoteFlags.Ex) != 0;
				var outlineScale = fallbackSize * view.OutlineRatio;
				var outlineColor = isEx ? NotePalette.ExHalo : (doubleStar ? NotePalette.EachTint : Color.white);
				ConfigureSprite(outline, ProceduralArt.Get(fallbackShape), outlineScale, outlineColor, initialPos, capAngle, false);
			}
			else if (((flags & NoteFlags.Ex) != 0 || doubleStar) && (kind == NoteKind.Tap || kind == NoteKind.Hold))
			{
				var outline = view.Outline ?? (view.Outline = _headPool.Get());
				outline.sortingOrder = 4;
				var outlineShape = starLike ? ProceduralArt.Shape.Star : ProceduralArt.Shape.RingThin;
				var outlineColor = (flags & NoteFlags.Ex) != 0 ? NotePalette.ExHalo : NotePalette.EachTint;
				ConfigureSprite(outline, ProceduralArt.Get(outlineShape), fallbackSize * view.OutlineRatio, outlineColor, initialPos, 0f, false);
			}
			else
			{
				ReleasePoolSlot(ref view.Outline);
			}

			if (kind == NoteKind.Hold)
			{
				if (!useSkin && UseCabinetNoteArt)
				{
					head.drawMode = SpriteDrawMode.Sliced;
					view.Outline.drawMode = SpriteDrawMode.Sliced;
					ReleasePoolSlot(ref view.Body);
					ReleasePoolSlot(ref view.Tail);
				}
				else
				{
					var body = view.Body ?? (view.Body = _headPool.Get());
					body.sortingOrder = 4;
					ConfigureSprite(body, ProceduralArt.Get(ProceduralArt.Shape.Bar), HoldBodyWidth, tint, initialPos, view.LaneAngleDeg, false);

					var tail = view.Tail ?? (view.Tail = _headPool.Get());
					tail.sortingOrder = 5;
					ConfigureSprite(tail, ProceduralArt.Get(ProceduralArt.Shape.Ring), HoldDiameter * 0.86f, tint, initialPos, capAngle, false);
					tail.enabled = false;
				}

				var progress = view.Progress ?? (view.Progress = _headPool.Get());
				progress.sortingOrder = 6;
				ConfigureSprite(progress, ProceduralArt.Get(ProceduralArt.Shape.Circle), 0.001f, new Color(1f, 1f, 1f, 0.55f), initialPos, 0f, false);

				ReleaseArrows(view);
			}
			else if (kind == NoteKind.Touch)
			{
				ReleasePoolSlot(ref view.Body);
				ReleasePoolSlot(ref view.Tail);
				ReleasePoolSlot(ref view.Progress);

				// 4 inward-pointing petals around the touch center.
				EnsureArrows(view, 4);
				var petalArt = ProceduralArt.Get(ProceduralArt.Shape.TouchPetal);
				for (var p = 0; p < 4; p++)
				{
					float angleRad = (45f + p * 90f) * Mathf.Deg2Rad;
					Vector2 dir = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));
					Vector2 petalPos = pos + dir * TouchPetalStartOffset;
					var petal = view.Arrows[p];
					petal.sortingOrder = 6;
					ConfigureSprite(petal, petalArt, TouchPetalSize, tint, petalPos, angleRad * Mathf.Rad2Deg - 90f, false);
				}
			}
			else if (kind == NoteKind.TouchHold)
			{
				ReleasePoolSlot(ref view.Tail);

				var preRing = view.Body ?? (view.Body = _headPool.Get());
				preRing.sortingOrder = 6;
				ConfigureSprite(preRing, ProceduralArt.Get(ProceduralArt.Shape.RingThin), TouchHoldDiameter * 1.80f, tint, pos, 0f, false);

				var progress = view.Progress ?? (view.Progress = _headPool.Get());
				progress.sortingOrder = 4;
				ConfigureSprite(progress, ProceduralArt.Get(ProceduralArt.Shape.Circle), 0.001f, new Color(1f, 1f, 1f, 0.55f), pos, 0f, false);

				EnsureArrows(view, 4);
				var petalArt = ProceduralArt.Get(ProceduralArt.Shape.TouchPetal);
				for (var p = 0; p < 4; p++)
				{
					float angleRad = (45f + p * 90f) * Mathf.Deg2Rad;
					Vector2 dir = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));
					Vector2 petalPos = pos + dir * (TouchPetalStartOffset * 1.35f);
					Color pc = (flags & NoteFlags.Break) != 0
						? NotePalette.BreakTint
						: (flags & NoteFlags.Mine) != 0
							? NotePalette.MineTint
							: NotePalette.TouchHoldQuadrants[p & 3];
					var petal = view.Arrows[p];
					petal.sortingOrder = 6;
					ConfigureSprite(petal, petalArt, TouchPetalSize * 1.25f, pc, petalPos, angleRad * Mathf.Rad2Deg - 90f, false);
				}
			}
			else
			{
				ReleasePoolSlot(ref view.Body);
				ReleasePoolSlot(ref view.Tail);
				ReleasePoolSlot(ref view.Progress);
				ReleaseArrows(view);
			}

			ReleaseStars(view);
		}

		void SpawnSlide(NoteView view, int noteId, NoteFlags flags, in Vector2 pos, in Color color)
		{
			var bake = _slideBakes[noteId];

			ReleasePoolSlot(ref view.Head);
			ReleasePoolSlot(ref view.Outline);
			ReleasePoolSlot(ref view.Body);
			ReleasePoolSlot(ref view.Tail);
			ReleasePoolSlot(ref view.Progress);

			var arrowCount = bake?.ArrowPoints.Length ?? 0;
			var variantKey = SkinKeys.ArrowFor(flags);
			var arrowArt   = _skin.GetSprite(variantKey) ?? _skin.GetSprite(SkinKeys.Arrow);
			var arrowSkin  = arrowArt != null;
			if (arrowArt == null)
				arrowArt = ProceduralArt.Get(UseCabinetNoteArt
					? ProceduralArt.Shape.CabinetChevron : ProceduralArt.Shape.Arrow);

			EnsureArrows(view, arrowCount);
			for (var i = 0; i < arrowCount; i++)
			{
				var angle = bake.ArrowAngles[i] - Mathf.PI * 0.5f;
				var arrow = view.Arrows[i];
				arrow.sortingOrder = 3;
				ConfigureSprite(arrow, arrowArt, ArrowLength, color, bake.ArrowPoints[i], angle * Mathf.Rad2Deg, arrowSkin);
				arrow.transform.localPosition = new Vector3(bake.ArrowPoints[i].x, bake.ArrowPoints[i].y, ZOffset + 0.005f);
			}

			var starCount = Mathf.Clamp(bake?.BranchTotal ?? 1, 1, 3);
			var starKey   = (flags & NoteFlags.Break) != 0 ? SkinKeys.StarBreak : SkinKeys.Star;
			var starArt   = _skin.GetSprite(starKey) ?? _skin.GetSprite(SkinKeys.Star);
			var starSkin  = starArt != null;
			if (starArt == null)
				starArt = ProceduralArt.Get(ProceduralArt.Shape.StarSmall);

			var starTint = (flags & NoteFlags.Mine) != 0
				? Color.Lerp(color, NotePalette.MineTint, 0.7f)
				: (flags & NoteFlags.Break) != 0
					? Color.Lerp(color, NotePalette.BreakTint, 0.5f)
					: NotePalette.Star;
			if ((flags & NoteFlags.Each) != 0)
				starTint = NotePalette.EachTint;
			starTint = _skin.GetColor(
				(flags & NoteFlags.Break) != 0 ? "break" :
				(flags & NoteFlags.Mine) != 0 ? "mine" :
				(flags & NoteFlags.Each) != 0 ? "each" : "slide", starTint);

			EnsureStars(view, starCount);
			for (var s = 0; s < starCount; s++)
			{
				var star = view.Stars[s];
				star.sortingOrder = 6;

				var startPos   = pos;
				var startAngle = 0f;
				if (bake != null && bake.BranchTotal > 0)
				{
					var branch = Mathf.Min(s, bake.BranchTotal - 1);
					SlidePathBake.SampleBranch(bake, branch, 0f, out startPos, out startAngle);
				}

				ConfigureSprite(star, starArt, SlideStarDiameter, starTint, startPos, startAngle * Mathf.Rad2Deg - 90f, starSkin);
				if (s == 0)
					view.SlideStarBaseScale = star.transform.localScale.x;
			}
		}

		void ReleasePoolSlot(ref SpriteRenderer slot)
		{
			if (slot != null)
			{
				slot.enabled = false;
				_headPool.Release(slot);
				slot = null;
			}
		}

		void EnsureArrows(NoteView view, int count)
		{
			if (count > view.Arrows.Length)
			{
				var next = Mathf.NextPowerOfTwo(Mathf.Max(count, 16));
				var arr  = new SpriteRenderer[next];
				Array.Copy(view.Arrows, arr, view.ArrowCount);
				view.Arrows = arr;
			}

			for (var i = view.ArrowCount; i < count; i++)
				view.Arrows[i] = _arrowPool.Get();

			for (var i = count; i < view.ArrowCount; i++)
				_arrowPool.Release(view.Arrows[i]);

			view.ArrowCount = count;
		}

		void EnsureStars(NoteView view, int count)
		{
			if (count > view.Stars.Length)
			{
				var next = Mathf.NextPowerOfTwo(Mathf.Max(count, 4));
				var arr  = new SpriteRenderer[next];
				Array.Copy(view.Stars, arr, view.StarCount);
				view.Stars = arr;
			}

			for (var i = view.StarCount; i < count; i++)
				view.Stars[i] = _starPool.Get();

			for (var i = count; i < view.StarCount; i++)
				_starPool.Release(view.Stars[i]);

			view.StarCount = count;
		}

		void ReleaseArrows(NoteView view)
		{
			for (var i = 0; i < view.ArrowCount; i++)
				_arrowPool.Release(view.Arrows[i]);
			view.ArrowCount = 0;
		}

		void ReleaseStars(NoteView view)
		{
			for (var i = 0; i < view.StarCount; i++)
				_starPool.Release(view.Stars[i]);
			view.StarCount = 0;
		}

		static void StretchCabinetHold(SpriteRenderer sprite, Vector2 center, float travel, float z)
		{
			var transform = sprite.transform;
			transform.localPosition = new Vector3(center.x, center.y, z);
			sprite.size = new Vector2(1f, 1f + Mathf.Max(0f, travel) / Mathf.Max(0.001f, transform.localScale.y));
		}

		static void ConfigureSprite(SpriteRenderer sprite, Sprite art, float size, in Color color, in Vector2 position, float rotationDeg, bool useSkinScale)
		{
			sprite.enabled = true;
			sprite.drawMode = SpriteDrawMode.Simple;
			if (sprite.sprite != art)
				sprite.sprite = art;
			sprite.color = color;

			var scale = useSkinScale ? SkinArtScale : size;
			var tf    = sprite.transform;
			tf.localScale    = new Vector3(scale, scale, 1f);
			tf.localPosition = new Vector3(position.x, position.y, ZOffset);
			tf.localRotation = Quaternion.Euler(0f, 0f, rotationDeg);
		}

		NoteView AcquireView()
		{
			for (var i = 0; i < _views.Count; i++)
			{
				if (!_views[i].Active)
				{
					_views[i].PoolIndex = i;
					return _views[i];
				}
			}

			var view = new NoteView { PoolIndex = _views.Count };
			_views.Add(view);
			return view;
		}

		void ReleaseView(NoteView view)
		{
			view.Active = false;
			view.ApproachVisible = false;
			view.NoteId = -1;

			ReleasePoolSlot(ref view.Head);
			ReleasePoolSlot(ref view.Outline);
			ReleasePoolSlot(ref view.Body);
			ReleasePoolSlot(ref view.Tail);
			ReleasePoolSlot(ref view.Progress);

			ReleaseArrows(view);
			ReleaseStars(view);

			view.Judged = false;
			view.ExitT  = -1f;
		}

		static void SetAlpha(NoteView view, float alpha)
		{
			FadeSlot(view.Head, alpha);
			FadeSlot(view.Outline, alpha * 0.92f);
			FadeSlot(view.Body, alpha * 0.70f);
			FadeSlot(view.Tail, alpha);
			FadeSlot(view.Progress, alpha * 0.55f);

			for (var i = 0; i < view.ArrowCount; i++)
				if (view.Arrows[i].enabled)
					FadeSlot(view.Arrows[i], alpha * 0.95f);

			for (var i = 0; i < view.StarCount; i++)
				FadeSlot(view.Stars[i], alpha);
		}

		static void FadeSlot(SpriteRenderer sr, float alpha)
		{
			if (sr == null || !sr.enabled)
				return;
			var c = sr.color;
			c.a = alpha;
			sr.color = c;
		}

		static void ScaleHead(NoteView view, float scale)
		{
			if (view.Head == null || !view.Head.enabled)
				return;
			var s = view.BaseHeadScale * scale;
			view.Head.transform.localScale = new Vector3(s, s, 1f);
			if (view.Outline != null && view.Outline.enabled)
			{
				var os = s * view.OutlineRatio;
				view.Outline.transform.localScale = new Vector3(os, os, 1f);
			}
		}
	}

	/// <summary>Pool of SpriteRenderers reusing GameObjects; disabled while free, never destroyed.</summary>
	public sealed class SpritePool
	{
		readonly Transform _parent;
		readonly string    _name;
		readonly int       _sortingOrder;
		readonly Material  _material;
		readonly List<SpriteRenderer> _free;
		int _created;

		public SpritePool(Transform parent, string name, int sortingOrder, Material spriteMaterial = null)
		{
			_parent       = parent;
			_name         = name;
			_sortingOrder = sortingOrder;
			_material     = spriteMaterial;
			_free         = new List<SpriteRenderer>(32);
		}

		public SpriteRenderer Get()
		{
			if (_free.Count > 0)
			{
				var item = _free[^1];
				_free.RemoveAt(_free.Count - 1);
				item.enabled = true;
				return item;
			}

			var go = new GameObject(_name + _created++);
			go.transform.SetParent(_parent, false);
			var sr = go.AddComponent<SpriteRenderer>();
			sr.sortingOrder = _sortingOrder;
			sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			sr.receiveShadows = false;
			sr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			sr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
			if (_material != null)
				sr.sharedMaterial = _material;
			return sr;
		}

		public void Release(SpriteRenderer renderer)
		{
			if (renderer == null)
				return;
			renderer.enabled = false;
			_free.Add(renderer);
		}
	}
}
