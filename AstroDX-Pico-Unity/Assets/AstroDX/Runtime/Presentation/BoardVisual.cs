using System;
using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	public enum CabinetCenterMode { ComboAndType2, Combo, Additive, Type1, Type2, DxScore, Off }

	/// <summary>
	///     Sensor-rig visual: the physical ring, 8 lane separators, A/B/D/E area outlines, and the
	///     center C button, all in normalized board coordinates (radius 1 = tap ring).
	///     Built from BoardLayout geometry; outer targets follow held tap lanes and contact glows fade on release.
	/// </summary>
	public sealed class BoardVisual
	{
		public readonly Transform Root;

		const int RingSegments = 128;
		const int LedArcSegments = 10;
		const int TapTargetSegments = 24;
		const int TapTargetVertexCount = TapTargetSegments * 2;
		const float TapTargetTravel = CabinetButtonAnimation.PressDepthModelMetres / CabinetVisual.ModelButtonRingRadius;
		const float LedFlashDuration = 0.24f;
		const float GlowFadeOutSpeed = 7.5f;

		readonly VisualMaterialCache _materials;
		readonly Material            _screenBackdropMat;
		readonly ProceduralMesh      _screenBackdrop;
		readonly ProceduralMesh      _tapRing;
		readonly ProceduralMesh      _cabinetRim;
		readonly ProceduralMesh      _staticOverlay;
		readonly ProceduralMesh      _tapTargets;
		readonly ButtonTravel[]      _tapTargetTravel = new ButtonTravel[BoardLayout.TapCount];
		readonly Vector2[]           _tapTargetCentres = new Vector2[BoardLayout.TapCount];
		readonly Vector2[]           _tapTargetShape = new Vector2[TapTargetVertexCount];
		readonly Vector3[]           _tapTargetVertices = new Vector3[BoardLayout.TapCount * TapTargetVertexCount];
		readonly ProceduralMesh[]    _sensorGlows;
		readonly float[]             _sensorIntensity = new float[BoardLayout.SensorCount];
		readonly float[]             _ledFlashTimer   = new float[BoardLayout.TapCount];
		readonly Color[]             _ledFlashColor   = new Color[BoardLayout.TapCount];
		ulong                        _heldMask;
		float                        _backgroundDim = 0.78f;

		GameObject     _centerDisplayRoot;
		TextMesh       _centerComboText;
		GameObject _cabinetJudgementStrip;
		readonly TextMesh[] _cabinetLiveGrades = new TextMesh[5];
		readonly int[] _cabinetLiveCounts = { -1, -1, -1, -1, -1 };
		TextMesh       _centerSubText;
		bool _centerUseSingleLine;
		TextMesh       _cabinetFinishText;
		readonly ProceduralMesh[] _cabinetFinishWaves = new ProceduralMesh[3];
		public const float CabinetFinishSeconds = 2.45f;
		MeshRenderer   _centerComboRenderer;
		MeshRenderer   _centerSubRenderer;
		bool           _showCenterDisplay = true;
		bool           _centerPlaying;
		int            _lastCenterCombo = -1;
		int            _lastCenterAchBasis = -1;
		float          _centerPopT = 1f;
		// Official combo pop: the counter punches straight to the peak, then eases back to rest.
		const float    ComboPopPeakScale = 1.25f;
		const float    ComboPopSeconds = 0.15f;

		// Combo milestones: every 100 hits the centre number jumps higher and holds the
		// flourish a little longer, the beat the arcade cabinet plays on round hundreds.
		const int      ComboMilestoneStep = 100;
		const float    ComboMilestonePeakScale = 1.45f;
		const float    ComboMilestoneSeconds = 0.25f;

		// Combo break: a missed note shakes the centre count red for a beat.
		const float    ComboBreakSeconds = 0.25f;
		const float    ComboBreakShakeUnits = 0.03f;
		static readonly Color ComboBreakColor = new Color(1f, 0.32f, 0.36f, 0.96f);
		float          _centerPopDuration = ComboPopSeconds;
		float          _comboBreakT = 1f;
		Vector3        _centerComboRest = new Vector3(0f, 0f, 0f);

		// Screen mode furniture, drawn in the playfield's own space: the rim of the display, a
		// sweep band that reads as a scan line, and the track banner under the field.
		GameObject     _screenOverlayRoot;
		ProceduralMesh _screenRim;
		ProceduralMesh _screenFlash;
		ProceduralMesh _screenSweep;
		ProceduralMesh _screenBannerBack;
		TextMesh       _screenBanner;
		MeshRenderer   _screenBannerRenderer;
		bool           _screenMode;
		float          _screenClock;
		float          _rimPulseT = 1f;
		float          _flashT = 1f;
		float          _flashStrength = 1f;
		float          _lastFlashClock = float.NegativeInfinity;
		float          _lastRimClock = float.NegativeInfinity;
		float          _lastSweepClock = float.NegativeInfinity;
		bool           _reducedEffects;
		float          _sweepT = 1f;
		float          _bannerT = 1f;
		Color          _rimColor = Color.white;
		Color          _flashColor = Color.white;
		Color          _sweepColor = Color.white;
		Color          _bannerColor = Color.white;
		const float    RimPulseSeconds = 0.34f;
		const float    FlashSeconds = 0.20f;
		const float    SweepSeconds = 0.46f;
		const float    BannerSeconds = 1.70f;

		// Rate floors. A busy chart judges tens of notes a second and every one would otherwise
		// restart the whole-face flash and pin the rim at full brightness; W3C's flash guidance for
		// screens is three flashes in any second, and a headset display sits much closer than that.
		const float    FlashMinInterval = 0.55f;
		const float    RimMinInterval   = 0.10f;
		const float    SweepMinInterval = 0.90f;
		const float    BreathPeriod     = 2f * Mathf.PI / 1.7f;
		GameObject     _coverRoot;
		SpriteRenderer _coverFrame;
		SpriteRenderer _coverRenderer;
		Sprite         _coverSprite;

		public BoardVisual(Transform boardRoot, VisualMaterialCache materials = null)
		{
			_materials = materials ?? new VisualMaterialCache();

			Root = new GameObject("BoardVisual").transform;
			Root.SetParent(boardRoot, false);

			_screenBackdropMat = new Material(_materials.Solid) { name = "AstroDX.ScreenBackdrop" };
			_screenBackdropMat.SetTexture(ShaderProperty.MainTex, TextureCache.White);
			_screenBackdrop = new ProceduralMesh(Root, _screenBackdropMat, "ScreenBackdrop");
			_screenBackdrop.Renderer.transform.localPosition = new Vector3(0f, 0f, 0.008f);
			_screenBackdrop.Renderer.sortingOrder = -5;

			_staticOverlay  = CreateMesh("StaticOverlay", 0f, 0);
			_tapRing        = CreateMesh("TapRing", 0.002f, 0);
			_cabinetRim    = CreateMesh("CabinetJudgementRim", 0.002f, 0);
			_tapTargets     = CreateMesh("TapTargets", 0.001f, 0);

			_sensorGlows = new ProceduralMesh[BoardLayout.SensorCount];
			for (var i = 0; i < BoardLayout.SensorCount; i++)
			{
				_sensorGlows[i] = CreateMesh("SensorGlow" + i, -0.004f, 2);
				BuildSensorGlowMesh(i, _sensorGlows[i]);
			}

			BuildStatic();
			BuildCabinetJudgementRim();
			BuildCabinetSensorGuide();
			BuildTapTargets();
			BuildCenterDisplay();
			BuildCabinetJudgementStrip();
			BuildCabinetFinishBanner();
			BuildScreenOverlay();
			SetBackgroundDim(_backgroundDim);
			SetGlows(0);
		}

		ProceduralMesh CreateMesh(string name, float zOffset, int sortingOrder)
		{
			var pm = new ProceduralMesh(Root, _materials.Solid, name);
			pm.Renderer.transform.localPosition = new Vector3(0f, 0f, zOffset);
			pm.Renderer.sortingOrder = sortingOrder;
			return pm;
		}

		void BuildStatic()
		{
			{
				const int seg = 64;
				var verts = new Vector2[seg];
				var tris  = new int[(seg - 2) * 3];
				MeshShapes.Circle(verts, tris, Vector2.zero, 1.015f, seg);
				ApplyMesh(_screenBackdrop, verts, tris, Color.white);
			}

			BuildRingMesh(_tapRing, 0.980f, 1.022f, new Color(0.95f, 0.98f, 1f, 0.92f));

			var staticVerts  = new System.Collections.Generic.List<Vector3>(1600);
			var staticUvs    = new System.Collections.Generic.List<Vector2>(1600);
			var staticColors = new System.Collections.Generic.List<Color>(1600);
			var staticTris   = new System.Collections.Generic.List<int>(3600);

			{
				// Inner spawn ring.
				var seg   = RingSegments;
				var verts = new Vector2[seg * 2];
				var tris  = new int[seg * 6];
				MeshShapes.Ring(verts, tris, Vector2.zero, 0.194f, 0.206f, seg);
				AppendStaticLayer(staticVerts, staticUvs, staticColors, staticTris, verts, tris, 0.003f, new Color(0.45f, 0.88f, 1f, 0.28f));
			}

			{
				const int seg = 64;
				var radii = new[]
				{
					BoardLayout.AreaARadius, BoardLayout.AreaBRadius,
					BoardLayout.AreaDRadius, BoardLayout.AreaERadius
				};
				var verts = new Vector2[4 * seg * 4];
				var tris  = new int[4 * seg * 6];
				var idx   = 0;
				var tIdx  = 0;
				var tint  = new Color(0.65f, 0.85f, 1.0f, 0.12f);
				for (var r = 0; r < 4; r++)
				{
					var inner = radii[r] - 0.004f;
					var outer = radii[r] + 0.004f;
					for (var i = 0; i < seg; i++)
					{
						var a = (float)(Math.PI * 2.0 * i / seg);
						var b = (float)(Math.PI * 2.0 * (i + 1) / seg);
						verts[idx++] = new Vector2(Mathf.Cos(a) * inner, Mathf.Sin(a) * inner);
						verts[idx++] = new Vector2(Mathf.Cos(a) * outer, Mathf.Sin(a) * outer);
						verts[idx++] = new Vector2(Mathf.Cos(b) * inner, Mathf.Sin(b) * inner);
						verts[idx++] = new Vector2(Mathf.Cos(b) * outer, Mathf.Sin(b) * outer);

						tris[tIdx++] = idx - 4; tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 2;
						tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 1; tris[tIdx++] = idx - 2;
					}
				}
				AppendStaticLayer(staticVerts, staticUvs, staticColors, staticTris, verts, tris, 0.005f, tint);
			}

			{
				var seg   = 32;
				var verts = new Vector2[seg];
				var tris  = new int[(seg - 2) * 3];
				MeshShapes.Circle(verts, tris, Vector2.zero, BoardLayout.CenterRadius * 0.65f, seg);
				AppendStaticLayer(staticVerts, staticUvs, staticColors, staticTris, verts, tris, 0.005f, new Color(0.75f, 0.90f, 1.0f, 0.10f));
			}

			{
				// Crisp outer sensor ticks on the 8 tap lanes.
				var verts = new Vector2[8 * 4];
				var tris  = new int[8 * 6];
				var idx   = 0;
				var tIdx  = 0;
				for (var lane = 0; lane < 8; lane++)
				{
					var angle = BoardLayout.GetAngle(new BoardLocation(SensorGroup.Tap, lane));
					var cos   = Mathf.Cos(angle);
					var sin   = Mathf.Sin(angle);

					var inner = 0.93f;
					var outer = 1.07f;

					var dir  = new Vector2(cos, sin);
					var norm = new Vector2(-sin, cos) * 0.015f;

					verts[idx++] = dir * inner + norm;
					verts[idx++] = dir * inner - norm;
					verts[idx++] = dir * outer + norm;
					verts[idx++] = dir * outer - norm;

					tris[tIdx++] = idx - 4; tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 2;
					tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 1; tris[tIdx++] = idx - 2;
				}
				AppendStaticLayer(staticVerts, staticUvs, staticColors, staticTris, verts, tris, 0.001f, new Color(0.92f, 0.97f, 1f, 0.72f));
			}

			{
				// Subtle radial guide lines from inner spawn ring to outer judge ring.
				var verts = new Vector2[8 * 4];
				var tris  = new int[8 * 6];
				var idx   = 0;
				var tIdx  = 0;
				for (var lane = 0; lane < 8; lane++)
				{
					var angle = BoardLayout.GetAngle(new BoardLocation(SensorGroup.Tap, lane));
					var dir   = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
					var norm  = new Vector2(-dir.y, dir.x) * 0.004f;

					verts[idx++] = dir * 0.21f + norm;
					verts[idx++] = dir * 0.21f - norm;
					verts[idx++] = dir * 0.93f + norm;
					verts[idx++] = dir * 0.93f - norm;

					tris[tIdx++] = idx - 4; tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 2;
					tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 1; tris[tIdx++] = idx - 2;
				}
				AppendStaticLayer(staticVerts, staticUvs, staticColors, staticTris, verts, tris, 0.004f, new Color(0.75f, 0.90f, 1f, 0.07f));
			}

			var merged = _staticOverlay.Mesh;
			merged.Clear();
			merged.SetVertices(staticVerts);
			merged.SetUVs(0, staticUvs);
			merged.SetColors(staticColors);
			merged.SetTriangles(staticTris, 0);
			_staticOverlay.Upload();
			_staticOverlay.SetVisible(true);
		}

		bool _cabinetPlayfield;
		ProceduralMesh _cabinetSensorGuide;

		/// <summary>Suppress simulator guides in arcade play; keep the judgement rim and hit feedback.</summary>
		public void SetCabinetPlayfield(bool enabled, bool sensorGuide = false)
		{
			_cabinetSensorGuide.SetVisible(enabled && sensorGuide);
			if (_cabinetPlayfield == enabled)
				return;
			_cabinetPlayfield = enabled;
			_staticOverlay.SetVisible(!enabled);
			_tapTargets.SetVisible(!enabled);
			RefreshJudgementRim();
		}

		void BuildCabinetSensorGuide()
		{
			_cabinetSensorGuide = CreateMesh("CabinetSensorGuide", -0.006f, 1);
			var vertices = new System.Collections.Generic.List<Vector2>();
			var triangles = new System.Collections.Generic.List<int>();
			void Stroke(Vector2 a, Vector2 b)
			{
				var delta = (b - a).normalized;
				var normal = new Vector2(-delta.y, delta.x) * 0.0018f;
				int i = vertices.Count;
				vertices.Add(a + normal); vertices.Add(a - normal);
				vertices.Add(b + normal); vertices.Add(b - normal);
				triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
				triangles.Add(i + 2); triangles.Add(i + 1); triangles.Add(i + 3);
			}
			void Polygon(Vector2 center, int sides, float radius, float rotation)
			{
				for (int k = 0; k < sides; k++)
				{
					float angle = rotation + k * 2f * Mathf.PI / sides;
					float next = angle + 2f * Mathf.PI / sides;
					Stroke(center + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
						center + radius * new Vector2(Mathf.Cos(next), Mathf.Sin(next)));
				}
			}
			Polygon(Vector2.zero, 8, 0.17f, Mathf.PI / 8f);
			for (int lane = 0; lane < BoardLayout.TapCount; lane++)
			{
				var inner = new BoardLocation(SensorGroup.B, lane);
				var mid = new BoardLocation(SensorGroup.E, lane);
				Polygon(BoardLayout.GetPosition(inner), 5, 0.12f, BoardLayout.GetAngle(inner));
				Polygon(BoardLayout.GetPosition(mid), 4, 0.11f, BoardLayout.GetAngle(mid));
				float angle = BoardLayout.GetAngle(new BoardLocation(SensorGroup.D, lane));
				var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
				for (int dash = 0; dash < 9; dash++)
					Stroke(dir * (0.73f + dash * 0.028f), dir * (0.74f + dash * 0.028f));
			}
			ApplyMesh(_cabinetSensorGuide, vertices.ToArray(), triangles.ToArray(), new Color(0.91f, 0.93f, 0.97f, 0.38f));
			_cabinetSensorGuide.SetVisible(false);
		}

		void RefreshJudgementRim()
		{
			bool procedural = _skinRingSprite == null;
			_tapRing.SetVisible(procedural && !_cabinetPlayfield);
			_cabinetRim.SetVisible(procedural && _cabinetPlayfield);
		}

		void BuildCabinetJudgementRim()
		{
			const int ringSegments = 160;
			const int dotSegments = 16;
			var verts = new Vector2[ringSegments * 2 + BoardLayout.TapCount * dotSegments];
			var tris = new int[ringSegments * 6 + BoardLayout.TapCount * (dotSegments - 2) * 3];
			MeshShapes.Ring(verts, tris, Vector2.zero, 0.995f, 1.005f, ringSegments);
			var dot = new Vector2[dotSegments];
			var dotTriangles = new int[(dotSegments - 2) * 3];
			for (int lane = 0; lane < BoardLayout.TapCount; lane++)
			{
				float angle = BoardLayout.GetAngle(new BoardLocation(SensorGroup.Tap, lane));
				var center = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
				MeshShapes.Circle(dot, dotTriangles, center, 0.018f, dotSegments);
				int vertexStart = ringSegments * 2 + lane * dotSegments;
				int triangleStart = ringSegments * 6 + lane * dotTriangles.Length;
				Array.Copy(dot, 0, verts, vertexStart, dot.Length);
				for (int i = 0; i < dotTriangles.Length; i++)
					tris[triangleStart + i] = vertexStart + dotTriangles[i];
			}
			ApplyMesh(_cabinetRim, verts, tris, new Color(0.89f, 0.94f, 1f, 0.9f));
			RefreshJudgementRim();
		}

		void BuildTapTargets()
		{
			var targetTriangles = new int[TapTargetSegments * 6];
			MeshShapes.Ring(_tapTargetShape, targetTriangles, Vector2.zero, 0.052f, 0.068f, TapTargetSegments);

			var vertices = new Vector2[_tapTargetVertices.Length];
			var triangles = new int[BoardLayout.TapCount * targetTriangles.Length];
			for (int lane = 0; lane < BoardLayout.TapCount; lane++)
			{
				_tapTargetCentres[lane] = BoardLayout.GetPosition(new BoardLocation(SensorGroup.Tap, lane));
				UpdateTapTargetVertices(lane);
				int vertexStart = lane * TapTargetVertexCount;
				for (int i = 0; i < TapTargetVertexCount; i++)
					vertices[vertexStart + i] = _tapTargetVertices[vertexStart + i];

				int triangleStart = lane * targetTriangles.Length;
				for (int i = 0; i < targetTriangles.Length; i++)
					triangles[triangleStart + i] = vertexStart + targetTriangles[i];
			}

			ApplyMesh(_tapTargets, vertices, triangles, new Color(1f, 1f, 1f, 0.45f));
			Bounds bounds = _tapTargets.Mesh.bounds;
			bounds.Encapsulate(bounds.max + Vector3.forward * TapTargetTravel);
			_tapTargets.Mesh.bounds = bounds;
		}

		void TickTapTargets(float deltaTime)
		{
			bool verticesChanged = false;
			for (int lane = 0; lane < BoardLayout.TapCount; lane++)
			{
				bool held = (_heldMask & (1UL << lane)) != 0;
				if (_tapTargetTravel[lane].Advance(deltaTime, held))
				{
					UpdateTapTargetVertices(lane);
					verticesChanged = true;
				}
			}

			if (verticesChanged)
				_tapTargets.Mesh.SetVertices(_tapTargetVertices, 0, _tapTargetVertices.Length,
				                             UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
		}

		void UpdateTapTargetVertices(int lane)
		{
			float depth = _tapTargetTravel[lane].Depth;
			float scale = Mathf.Lerp(1f, 0.82f, depth);
			float z = TapTargetTravel * depth;
			Vector2 centre = _tapTargetCentres[lane];
			int start = lane * TapTargetVertexCount;
			for (int i = 0; i < TapTargetVertexCount; i++)
			{
				Vector2 position = centre + _tapTargetShape[i] * scale;
				_tapTargetVertices[start + i] = new Vector3(position.x, position.y, z);
			}
		}

		static void AppendStaticLayer(
			System.Collections.Generic.List<Vector3> dstVerts,
			System.Collections.Generic.List<Vector2> dstUvs,
			System.Collections.Generic.List<Color> dstColors,
			System.Collections.Generic.List<int> dstTris,
			Vector2[] verts,
			int[] tris,
			float zOffset,
			in Color color)
		{
			int baseVertex = dstVerts.Count;
			for (var i = 0; i < verts.Length; i++)
			{
				dstVerts.Add(new Vector3(verts[i].x, verts[i].y, zOffset));
				dstUvs.Add(verts[i] * 0.5f + Vector2.one * 0.5f);
				dstColors.Add(color);
			}
			for (var i = 0; i < tris.Length; i++)
				dstTris.Add(baseVertex + tris[i]);
		}

		void BuildRingMesh(ProceduralMesh target, float inner, float outer, in Color color)
		{
			var seg   = RingSegments;
			var verts = new Vector2[seg * 2];
			var tris  = new int[seg * 6];
			MeshShapes.Ring(verts, tris, Vector2.zero, inner, outer, seg);
			ApplyMesh(target, verts, tris, color);
		}

		static void ApplyMesh(ProceduralMesh target, Vector2[] verts, int[] tris, in Color color)
		{
			var mesh = target.Mesh;
			mesh.Clear();

			var vertices = new Vector3[verts.Length];
			var uv       = new Vector2[verts.Length];
			var colors   = new Color[verts.Length];
			for (var i = 0; i < verts.Length; i++)
			{
				vertices[i] = new Vector3(verts[i].x, verts[i].y, 0f);
				uv[i]       = verts[i] * 0.5f + Vector2.one * 0.5f;
				colors[i]   = color;
			}
			mesh.vertices  = vertices;
			mesh.uv        = uv;
			mesh.colors    = colors;
			mesh.triangles = tris;
			target.Upload();
			target.SetVisible(true);
		}

		void BuildSensorGlowMesh(int sensorIndex, ProceduralMesh glow)
		{
			var sensor = BoardLayout.GetLocation(sensorIndex);
			if (sensor.Group == SensorGroup.Tap)
			{
				// Authentic maimai DX outer ring LED arc around each physical button.
				float centerAngle = BoardLayout.GetAngle(sensor);
				float halfArc = 15f * Mathf.Deg2Rad;
				const float inner = 0.960f;
				const float outer = 1.055f;
				var verts = new Vector2[LedArcSegments * 4];
				var tris  = new int[LedArcSegments * 6];
				var idx   = 0;
				var tIdx  = 0;
				for (var s = 0; s < LedArcSegments; s++)
				{
					float a0 = Mathf.Lerp(centerAngle - halfArc, centerAngle + halfArc, s / (float)LedArcSegments);
					float a1 = Mathf.Lerp(centerAngle - halfArc, centerAngle + halfArc, (s + 1) / (float)LedArcSegments);
					verts[idx++] = new Vector2(Mathf.Cos(a0) * inner, Mathf.Sin(a0) * inner);
					verts[idx++] = new Vector2(Mathf.Cos(a0) * outer, Mathf.Sin(a0) * outer);
					verts[idx++] = new Vector2(Mathf.Cos(a1) * inner, Mathf.Sin(a1) * inner);
					verts[idx++] = new Vector2(Mathf.Cos(a1) * outer, Mathf.Sin(a1) * outer);

					tris[tIdx++] = idx - 4; tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 2;
					tris[tIdx++] = idx - 3; tris[tIdx++] = idx - 1; tris[tIdx++] = idx - 2;
				}
				ApplyMesh(glow, verts, tris, Color.white);
			}
			else
			{
				const int seg = 20;
				var pos   = BoardLayout.GetPosition(sensor);
				var verts = new Vector2[seg];
				var tris  = new int[(seg - 2) * 3];
				MeshShapes.Circle(verts, tris, pos, 0.062f, seg);
				ApplyMesh(glow, verts, tris, Color.white);
			}

			glow.SetColor(new Color(0.45f, 0.95f, 1.0f, 0.0f));
			glow.SetVisible(false);
		}

		void BuildCabinetJudgementStrip()
		{
			_cabinetJudgementStrip = new GameObject("CabinetJudgementStrip");
			_cabinetJudgementStrip.transform.SetParent(Root, false);
			Color[] ink = { new(1f, 0.84f, 0.32f), new(1f, 0.69f, 0.40f), new(1f, 0.53f, 0.80f),
				new(0.64f, 0.93f, 0.53f), new(0.83f, 0.85f, 0.91f) };
			void Plate(Transform parent, string name, Vector2 size, Color color, int order)
			{
				var plate = new GameObject(name).AddComponent<SpriteRenderer>();
				plate.transform.SetParent(parent, false);
				plate.transform.localScale = new Vector3(size.x, size.y, 1f);
				plate.sprite = ProceduralArt.Get(ProceduralArt.Shape.Square);
				plate.color = color;
				plate.sortingOrder = order;
			}
			for (int i = 0; i < _cabinetLiveGrades.Length; i++)
			{
				int offset = i - 2;
				var cell = new GameObject("Grade" + i).transform;
				cell.SetParent(_cabinetJudgementStrip.transform, false);
				cell.localPosition = new Vector3(offset * 0.121f, 1.033f - offset * offset * 0.006f, -0.025f);
				cell.localRotation = Quaternion.Euler(0f, 0f, -offset * 6f);
				Plate(cell, "Frame", new Vector2(0.126f, 0.055f), new Color(0.91f, 0.78f, 0.96f), 7);
				Plate(cell, "Inset", new Vector2(0.119f, 0.047f), new Color(0.055f, 0.055f, 0.09f), 8);
				var label = new GameObject("Count").AddComponent<TextMesh>();
				label.transform.SetParent(cell, false);
				label.font = UiTheme.Font;
				label.fontSize = 48;
				label.characterSize = 0.0062f;
				label.anchor = TextAnchor.MiddleCenter;
				label.alignment = TextAlignment.Center;
				label.color = ink[i];
				var renderer = label.GetComponent<MeshRenderer>();
				renderer.sharedMaterial = UiTheme.Font.material;
				renderer.sortingOrder = 9;
				_cabinetLiveGrades[i] = label;
			}
			_cabinetJudgementStrip.SetActive(false);
		}

		void UpdateCabinetJudgementStrip(in ScoreSnapshot score, bool playing)
		{
			bool show = _cabinetPlayfield && playing && !_cabinetFinishText.gameObject.activeSelf;
			UiBuilder.SetActive(_cabinetJudgementStrip, show);
			if (!show) return;
			for (int i = 0; i < _cabinetLiveCounts.Length; i++)
			{
				int value = i switch
				{
					0 => score.CriticalPerfect, 1 => score.Perfect, 2 => score.Great, 3 => score.Good, _ => score.Miss
				};
				if (value == _cabinetLiveCounts[i]) continue;
				_cabinetLiveCounts[i] = value;
				_cabinetLiveGrades[i].text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
			}
		}

		void BuildCenterDisplay()
		{
			_centerDisplayRoot = new GameObject("CenterDisplay");
			_centerDisplayRoot.transform.SetParent(Root, false);
			_centerDisplayRoot.transform.localPosition = new Vector3(0f, 0f, 0.0015f);

			var comboGo = new GameObject("CenterCombo");
			comboGo.transform.SetParent(_centerDisplayRoot.transform, false);
			comboGo.transform.localPosition = new Vector3(0f, 0.025f, 0f);
			_centerComboText = comboGo.AddComponent<TextMesh>();
			_centerComboText.font = UiTheme.Font;
			_centerComboText.fontSize = 84;
			_centerComboText.characterSize = 0.0095f;
			_centerComboText.anchor = TextAnchor.MiddleCenter;
			_centerComboText.alignment = TextAlignment.Center;
			_centerComboText.richText = false;
			_centerComboText.color = new Color(1f, 1f, 1f, 0.90f);
			_centerComboRenderer = comboGo.GetComponent<MeshRenderer>();
			_centerComboRest = comboGo.transform.localPosition;
			_centerComboRenderer.sharedMaterial = UiTheme.Font.material;
			_centerComboRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			_centerComboRenderer.receiveShadows = false;
			_centerComboRenderer.sortingOrder = 1;

			var subGo = new GameObject("CenterSub");
			subGo.transform.SetParent(_centerDisplayRoot.transform, false);
			subGo.transform.localPosition = new Vector3(0f, -0.095f, 0f);
			_centerSubText = subGo.AddComponent<TextMesh>();
			_centerSubText.font = UiTheme.Font;
			_centerSubText.fontSize = 42;
			_centerSubText.characterSize = 0.0052f;
			_centerSubText.anchor = TextAnchor.MiddleCenter;
			_centerSubText.alignment = TextAlignment.Center;
			_centerSubText.richText = false;
			_centerSubText.color = new Color(0.75f, 0.92f, 1f, 0.85f);
			_centerSubRenderer = subGo.GetComponent<MeshRenderer>();
			_centerSubRenderer.sharedMaterial = UiTheme.Font.material;
			_centerSubRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			_centerSubRenderer.receiveShadows = false;
			_centerSubRenderer.sortingOrder = 1;

			_centerDisplayRoot.SetActive(false);
		}

		public void SetBackgroundDim(float dim)
		{
			_backgroundDim = Mathf.Clamp(dim, 0f, 0.95f);
			_screenBackdropMat.SetColor(ShaderProperty.Color, new Color(0.02f, 0.03f, 0.06f, _backgroundDim));
			_screenBackdrop.SetVisible(_backgroundDim > 0.005f);
		}

		public void SetCenterDisplayVisible(bool visible)
		{
			_showCenterDisplay = visible;
			if (_centerDisplayRoot != null)
				_centerDisplayRoot.SetActive(visible && _centerPlaying);
		}

		void BuildCabinetFinishBanner()
		{
			var banner = new GameObject("CabinetFinish");
			banner.transform.SetParent(Root, false);
			banner.transform.localPosition = new Vector3(0f, 0f, -0.016f);
			_cabinetFinishText = banner.AddComponent<TextMesh>();
			_cabinetFinishText.font = UiTheme.Font;
			_cabinetFinishText.fontStyle = FontStyle.Bold;
			_cabinetFinishText.fontSize = 96;
			_cabinetFinishText.characterSize = 0.036f;
			_cabinetFinishText.anchor = TextAnchor.MiddleCenter;
			_cabinetFinishText.alignment = TextAlignment.Center;
			_cabinetFinishText.richText = false;
			var renderer = banner.GetComponent<MeshRenderer>();
			renderer.sharedMaterial = UiTheme.Font.material;
			renderer.sortingOrder = 20;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			banner.SetActive(false);
			for (int i = 0; i < _cabinetFinishWaves.Length; i++)
			{
				var wave = CreateMesh("CabinetFinishWave" + i, -0.009f, 5);
				BuildRingMesh(wave, 0.969f, 0.993f, Color.white);
				wave.SetVisible(false);
				_cabinetFinishWaves[i] = wave;
			}
		}

		public bool ShowCabinetFinishBanner(ClearStatus status)
		{
			var caption = status switch
			{
				ClearStatus.FullCombo => "FULL\nCOMBO",
				ClearStatus.FullComboPlus => "FULL\nCOMBO+",
				ClearStatus.AllPerfect => "ALL\nPERFECT",
				ClearStatus.AllPerfectPlus => "ALL\nPERFECT+",
				_ => null
			};
			if (caption == null)
			{
				HideCabinetFinishBanner();
				return false;
			}
			_cabinetFinishText.text = caption;
			_cabinetFinishText.color = status >= ClearStatus.AllPerfect
				? new Color(1f, 0.89f, 0.34f) : new Color(0.47f, 1f, 0.54f);
			_cabinetFinishText.gameObject.SetActive(true);
			UiBuilder.SetActive(_cabinetJudgementStrip, false);
			_centerDisplayRoot.SetActive(false);
			AnimateCabinetFinishBanner(0);
			return true;
		}

		public void AnimateCabinetFinishBanner(float elapsed)
		{
			if (!_cabinetFinishText.gameObject.activeSelf)
				return;
			float pop = Mathf.Clamp01(elapsed / 0.23f);
			float size = 1f - 0.23f * (1f - pop) * (1f - pop);
			_cabinetFinishText.transform.localScale = Vector3.one * size;
			var textColor = _cabinetFinishText.color;
			textColor.a = Mathf.Clamp01((CabinetFinishSeconds - elapsed) / 0.18f);
			_cabinetFinishText.color = textColor;

			for (int i = 0; i < _cabinetFinishWaves.Length; i++)
			{
				float progress = (elapsed - 0.14f - i * 0.21f) / 1.58f;
				bool visible = progress > 0f && progress < 1f;
				var wave = _cabinetFinishWaves[i];
				wave.SetVisible(visible);
				if (!visible) continue;
				float reach = 0.31f + 0.68f * progress;
				wave.Renderer.transform.localScale = new Vector3(reach, reach, 1f);
				Color color = i % 2 == 0 ? textColor : new Color(0.28f, 0.91f, 0.77f);
				color.a = 0.68f * Mathf.Sin(Mathf.PI * progress);
				wave.SetColor(color);
			}
		}

		public void HideCabinetFinishBanner()
		{
			UiBuilder.SetActive(_cabinetFinishText.gameObject, false);
			foreach (var wave in _cabinetFinishWaves)
				wave.SetVisible(false);
		}

		public void UpdateCenterDisplay(in ScoreSnapshot snapshot, bool playing, bool from101 = false,
			CabinetCenterMode mode = CabinetCenterMode.ComboAndType2)
		{
			_centerPlaying = playing;
			UpdateCabinetJudgementStrip(in snapshot, playing);
			bool shouldShow = playing && _showCenterDisplay && !_cabinetFinishText.gameObject.activeSelf &&
			                  (!from101 || mode != CabinetCenterMode.Off);
			if (_centerDisplayRoot != null && _centerDisplayRoot.activeSelf != shouldShow)
				_centerDisplayRoot.SetActive(shouldShow);

			if (!shouldShow)
				return;

			bool single = from101 && mode != CabinetCenterMode.ComboAndType2;
			bool combo = !single || mode == CabinetCenterMode.Combo;
			UiBuilder.SetActive(_centerComboText.gameObject, combo);
			UiBuilder.SetActive(_centerSubText.gameObject, !single || !combo);
			if (_centerUseSingleLine != single)
			{
				_centerUseSingleLine = single;
				_centerSubText.transform.localPosition = new Vector3(0f, single ? 0f : -0.095f, 0f);
				_centerSubText.characterSize = single ? 0.011f : 0.0052f;
			}
			if (single && !combo)
			{
				double number = mode switch
				{
					CabinetCenterMode.Additive => snapshot.Achievement,
					CabinetCenterMode.Type1 => snapshot.AchievementFrom100,
					CabinetCenterMode.Type2 => snapshot.AchievementFrom101,
					_ => snapshot.DxScore
				};
				int key = (int)Math.Round(number * (mode == CabinetCenterMode.DxScore ? 1.0 : 10000.0));
				// Include display mode in the cache key, even when the numeric values coincide.
				key += (3 + (int)mode) * 2000000;
				if (key != _lastCenterAchBasis)
				{
					_lastCenterAchBasis = key;
					_centerSubText.text = mode == CabinetCenterMode.DxScore
						? "DX " + snapshot.DxScore
						: number.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) + "%";
					_centerSubText.color = GradePalette.CriticalPerfect;
				}
				return;
			}

			if (snapshot.Combo != _lastCenterCombo)
			{
				int previousCombo = _lastCenterCombo;
				_lastCenterCombo = snapshot.Combo;
				_centerComboText.text = snapshot.Combo > 0 ? snapshot.Combo.ToString() : string.Empty;
				_centerComboText.color = snapshot.Combo >= 100
					? new Color(1f, 0.86f, 0.30f, 0.96f)
					: snapshot.Combo >= 50
						? new Color(0.72f, 0.96f, 1f, 0.94f)
						: new Color(1f, 1f, 1f, 0.90f);
				if (snapshot.Combo > 0)
				{
					// Official combo pop: stand on the peak immediately, then ease back in Tick.
					// Round hundreds get the taller, longer flourish the cabinet cheers for.
					bool milestone = snapshot.Combo % ComboMilestoneStep == 0;
					float peak = milestone ? ComboMilestonePeakScale : ComboPopPeakScale;
					_centerPopDuration = milestone ? ComboMilestoneSeconds : ComboPopSeconds;
					_centerPopT = 0f;
					_centerComboText.transform.localScale = new Vector3(peak, peak, 1f);
				}
				else
				{
					// MISS resets the counter: no bounce, snap any leftover pop back to rest,
					// and shake the number red for a beat - the cabinet's combo break.
					_centerPopT = 1f;
					_centerComboText.transform.localScale = Vector3.one;
					if (previousCombo > 0)
					{
						_comboBreakT = 0f;
						_centerComboText.color = ComboBreakColor;
					}
				}
			}

			if (single) return;
			double value = from101 ? snapshot.AchievementFrom101 : snapshot.Achievement;
			int achBasis = (int)Math.Round(value * 10000.0) + (from101 ? 2000000 : 0);
			if (achBasis != _lastCenterAchBasis)
			{
				_lastCenterAchBasis = achBasis;
				_centerSubText.text = (from101 ? "−2" : GradePalette.GetRank(value)) + "  " + value.ToString("F4") + "%";
				_centerSubText.color = GradePalette.GetRankColor(value);
			}
		}

		/// <summary>Triggers a bright outer button LED flash in the judgement's grade color.</summary>
		public void TriggerButtonLed(int laneIndex, in Color gradeColor)
		{
			if ((uint)laneIndex >= BoardLayout.TapCount)
				return;

			_ledFlashTimer[laneIndex] = LedFlashDuration;
			_ledFlashColor[laneIndex] = gradeColor;
			ApplySensorVisual(laneIndex);
		}

		/// <summary>Updates contact glows from the held mask without allocating mesh arrays.</summary>
		public void SetGlows(ulong heldMask)
		{
			if (heldMask == _heldMask)
				return;

			var changed = heldMask ^ _heldMask;
			_heldMask = heldMask;

			for (var idx = 0; idx < _sensorGlows.Length && changed != 0; idx++)
			{
				var bit = 1UL << idx;
				if ((changed & bit) == 0)
					continue;

				changed &= ~bit;
				if ((heldMask & bit) != 0)
					_sensorIntensity[idx] = 1f;
				else if (_sensorIntensity[idx] < 0.01f)
					_sensorIntensity[idx] = 0f;

				ApplySensorVisual(idx);
			}
		}

		/// <summary>Updates held button travel, LED flashes, sensor release trails, and center combo pop.</summary>
		public void Tick(float deltaTime)
		{
			if (deltaTime <= 0f)
				return;

			TickTapTargets(deltaTime);

			for (var idx = 0; idx < BoardLayout.SensorCount; idx++)
			{
				bool held = (_heldMask & (1UL << idx)) != 0;
				bool dirty = false;

				if (idx < BoardLayout.TapCount && _ledFlashTimer[idx] > 0f)
				{
					_ledFlashTimer[idx] = Mathf.Max(0f, _ledFlashTimer[idx] - deltaTime);
					dirty = true;
				}

				if (held)
				{
					if (_sensorIntensity[idx] < 1f)
					{
						_sensorIntensity[idx] = 1f;
						dirty = true;
					}
				}
				else if (_sensorIntensity[idx] > 0f)
				{
					_sensorIntensity[idx] = Mathf.Max(0f, _sensorIntensity[idx] - deltaTime * GlowFadeOutSpeed);
					dirty = true;
				}

				if (dirty)
					ApplySensorVisual(idx);
			}

			if (_centerPopT < 1f && _centerComboText != null)
			{
				_centerPopT = Mathf.Min(1f, _centerPopT + deltaTime / _centerPopDuration);
				// Ease-out: the punch falls gently and lands exactly on the rest scale.
				float fall = 1f - _centerPopT;
				float s = 1f + (ComboPopPeakScale - 1f) * fall * fall;
				_centerComboText.transform.localScale = new Vector3(s, s, 1f);
			}

			if (_comboBreakT < 1f && _centerComboText != null)
			{
				_comboBreakT = Mathf.Min(1f, _comboBreakT + deltaTime / ComboBreakSeconds);
				float decay = 1f - _comboBreakT;
				float shake = Mathf.Sin(_comboBreakT * Mathf.PI * 6f) * ComboBreakShakeUnits * decay;
				_centerComboText.transform.localPosition = _centerComboRest + new Vector3(shake, 0f, 0f);
				if (_comboBreakT >= 1f)
				{
					_centerComboText.transform.localPosition = _centerComboRest;
					_centerComboText.color = new Color(1f, 1f, 1f, 0.90f);
				}
			}

			TickDiscCoverFade(deltaTime);
			TickPlaySectors(deltaTime);
			TickScreenOverlay(deltaTime);
		}

		void ApplySensorVisual(int idx)
		{
			var glow = _sensorGlows[idx];
			bool held = (_heldMask & (1UL << idx)) != 0;
			float intensity = held ? 1f : _sensorIntensity[idx];

			if (idx < BoardLayout.TapCount && _ledFlashTimer[idx] > 0f)
			{
				float flashNorm = _ledFlashTimer[idx] / LedFlashDuration;
				Color flash = _ledFlashColor[idx];
				flash.a = Mathf.Max(intensity * 0.90f, flashNorm * 0.98f);
				glow.SetColor(in flash);
				glow.SetVisible(true);
				return;
			}

			if (intensity <= 0.005f)
			{
				glow.SetVisible(false);
				return;
			}

			var color = new Color(0.45f, 0.95f, 1.0f, intensity * (idx < BoardLayout.TapCount ? 0.92f : 0.78f));
			glow.SetColor(in color);
			glow.SetVisible(true);
		}


		// ---------------------------------------------------------------- panel judgement accents

		/// <summary>One sector in each lane, behind the notes, reused for panel-mode judgements.</summary>
		void BuildPlaySectors()
		{
			for (int i = 0; i < ScreenSectorCount; i++)
			{
				var mesh = new ProceduralMesh(Root, _materials.Solid, "PlayJudgementSector" + i);
				mesh.Renderer.transform.localPosition = new Vector3(0f, 0f, -0.004f);
				ApplyMesh(mesh, PlaySectorVertices(i), SectorTriangles(), new Color(1f, 1f, 1f, 0f));
				mesh.SetVisible(false);
				_playSectors[i] = mesh;
				_playSectorT[i] = 1f;
			}
		}

		Vector2[] PlaySectorVertices(int sector)
		{
			const int Step = 12;
			var verts = new Vector2[(Step + 1) * 2];
			float centre = SectorCentreDegrees(sector) * Mathf.Deg2Rad;
			float half = 11f * Mathf.Deg2Rad;
			for (int i = 0; i <= Step; i++)
			{
				float a = centre - half + half * 2f * i / Step;
				var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
				verts[i * 2] = dir * 0.62f;
				verts[i * 2 + 1] = dir * 1.0f;
			}
			return verts;
		}

		/// <summary>Flash one playfield lane in its judgement grade color (Panel mode only).</summary>
		public void FlashPlaySector(int sensorId, in Color gradeColor)
		{
			if (sensorId < 0 || sensorId >= ScreenSectorCount)
				return;
			_playSectorColor[sensorId] = gradeColor;
			_playSectorT[sensorId] = 0f;
			_playSectorAlpha[sensorId] = PlaySectorPeakAlpha;
			_playSectors[sensorId].SetColor(new Color(gradeColor.r, gradeColor.g, gradeColor.b, PlaySectorPeakAlpha));
			_playSectors[sensorId].SetVisible(true);
		}

		/// <summary>Current panel-sector flash opacity, exposed for diagnostics and edit-mode coverage.</summary>
		public float GetPlaySectorAlpha(int sensorId) =>
			(uint)sensorId < ScreenSectorCount ? _playSectorAlpha[sensorId] : 0f;

		void TickPlaySectors(float deltaTime)
		{
			for (int i = 0; i < ScreenSectorCount; i++)
			{
				if (_playSectorT[i] >= 1f)
					continue;
				_playSectorT[i] = Mathf.Min(1f, _playSectorT[i] + deltaTime / PlaySectorFadeSeconds);
				float fade = 1f - _playSectorT[i];
				Color grade = _playSectorColor[i];
				grade.a = PlaySectorPeakAlpha * fade * fade;
				_playSectorAlpha[i] = grade.a;
				_playSectors[i].SetColor(in grade);
				if (_playSectorT[i] >= 1f)
					_playSectors[i].SetVisible(false);
			}
		}

		// ---------------------------------------------------------------- screen overlay

		/// <summary>
		///     The display furniture of Screen mode: a rim around the playfield face, a full-face
		///     flash, a sweep band for scan lines and breaks, and the track banner that slides under
		///     the field when a chart takes the screen. All of it is drawn in the graphic the board
		///     already owns, so it costs no extra canvas and no extra plane.
		/// </summary>
		void BuildScreenOverlay()
		{
			_screenOverlayRoot = new GameObject("ScreenOverlay");
			_screenOverlayRoot.transform.SetParent(Root, false);

			var rim = new ProceduralMesh(_screenOverlayRoot.transform, _materials.Solid, "ScreenRim");
			rim.Renderer.transform.localPosition = new Vector3(0f, 0f, -0.006f);
			BuildRingMesh(rim, 0.955f, 1.075f, Color.white);
			_screenRim = rim;

			var flash = new ProceduralMesh(_screenOverlayRoot.transform, _materials.Solid, "ScreenFlash");
			flash.Renderer.transform.localPosition = new Vector3(0f, 0f, 0.0065f);
			var seg = 64;
			var flashVerts = new Vector2[seg];
			var flashTris = new int[(seg - 2) * 3];
			MeshShapes.Circle(flashVerts, flashTris, Vector2.zero, 1.010f, seg);
			ApplyMesh(flash, flashVerts, flashTris, Color.white);
			_screenFlash = flash;

			var sweep = new ProceduralMesh(_screenOverlayRoot.transform, _materials.Solid, "ScreenSweep");
			sweep.Renderer.transform.localPosition = new Vector3(0f, 0f, 0.0072f);
			ApplyQuad(sweep, 1.10f, 0.055f, Vector2.zero, Color.white);
			_screenSweep = sweep;

			var bannerBack = new ProceduralMesh(_screenOverlayRoot.transform, _materials.Solid, "ScreenBannerBack");
			bannerBack.Renderer.transform.localPosition = new Vector3(0f, 0f, -0.020f);
			ApplyQuad(bannerBack, 0.92f, 0.105f, new Vector2(0f, -0.66f), Color.white);
			_screenBannerBack = bannerBack;

			BuildScreenSectors();
			BuildPlaySectors();

			var bannerGo = new GameObject("ScreenBanner");
			bannerGo.transform.SetParent(_screenOverlayRoot.transform, false);
			bannerGo.transform.localPosition = new Vector3(0f, -0.66f, -0.022f);
			_screenBanner = bannerGo.AddComponent<TextMesh>();
			_screenBanner.font = UiTheme.Font;
			_screenBanner.fontSize = 48;
			_screenBanner.characterSize = 0.0055f;
			_screenBanner.anchor = TextAnchor.MiddleCenter;
			_screenBanner.alignment = TextAlignment.Center;
			_screenBanner.richText = false;
			_screenBanner.color = new Color(1f, 1f, 1f, 0.95f);
			_screenBannerRenderer = bannerGo.GetComponent<MeshRenderer>();
			_screenBannerRenderer.sharedMaterial = UiTheme.Font.material;
			_screenBannerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			_screenBannerRenderer.receiveShadows = false;
			_screenBannerRenderer.sortingOrder = 3;

			_screenOverlayRoot.SetActive(false);
		}

		static void ApplyQuad(ProceduralMesh target, float halfW, float halfH, Vector2 centre, in Color color)
		{
			var verts = new[]
			{
				new Vector2(centre.x - halfW, centre.y - halfH),
				new Vector2(centre.x - halfW, centre.y + halfH),
				new Vector2(centre.x + halfW, centre.y + halfH),
				new Vector2(centre.x + halfW, centre.y - halfH),
			};
			var tris = new[] { 0, 1, 2, 0, 2, 3 };
			ApplyMesh(target, verts, tris, color);
		}

		const int ScreenSectorCount = 8;
		const float SectorFadeSeconds = 0.30f;
		const float SectorInnerRadius = 0.52f;
		const float SectorOuterRadius = 1.10f;
		const float SectorHalfWidthDegrees = 21.5f;
		const float BootSectorInterval = 0.075f;
		const float BootSectorSeconds = 0.62f;

		readonly ProceduralMesh[] _screenSectors = new ProceduralMesh[ScreenSectorCount];

		// Panel-mode judgement accents use their own reusable meshes and timers; Screen mode has
		// the scan overlay sectors above, so the two presentations never double-flash.
		readonly ProceduralMesh[] _playSectors = new ProceduralMesh[ScreenSectorCount];
		readonly float[] _playSectorT = new float[ScreenSectorCount];
		readonly float[] _playSectorAlpha = new float[ScreenSectorCount];
		readonly Color[] _playSectorColor = new Color[ScreenSectorCount];
		const float PlaySectorFadeSeconds = 0.22f;
		const float PlaySectorPeakAlpha = 0.55f;
		readonly float[] _screenSectorT = new float[ScreenSectorCount];
		readonly Color[] _screenSectorColor = new Color[ScreenSectorCount];
		float _screenBootT = 1f;

		void BuildScreenSectors()
		{
			for (int i = 0; i < ScreenSectorCount; i++)
			{
				var m = new ProceduralMesh(_screenOverlayRoot.transform, _materials.Solid, "ScreenSector" + i);
				m.Renderer.transform.localPosition = new Vector3(0f, 0f, 0.0068f);
				ApplyMesh(m, SectorVertices(i), SectorTriangles(), Color.white);
				m.SetVisible(false);
				_screenSectorT[i] = 1f;
				_screenSectors[i] = m;
			}
		}

		static float SectorCentreDegrees(int sector)
		{
			return 90f - sector * (360f / ScreenSectorCount);
		}

		static Vector2[] SectorVertices(int sector)
		{
			const int Step = 12;
			var verts = new Vector2[(Step + 1) * 2];
			float centre = SectorCentreDegrees(sector) * Mathf.Deg2Rad;
			float half = SectorHalfWidthDegrees * Mathf.Deg2Rad;
			for (int i = 0; i <= Step; i++)
			{
				float a = centre - half + half * 2f * i / Step;
				var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
				verts[i * 2] = dir * SectorInnerRadius;
				verts[i * 2 + 1] = dir * SectorOuterRadius;
			}
			return verts;
		}

		static int[] SectorTriangles()
		{
			const int Step = 12;
			var tris = new int[Step * 6];
			for (int i = 0; i < Step; i++)
			{
				int a = i * 2;
				tris[i * 6] = a;
				tris[i * 6 + 1] = a + 1;
				tris[i * 6 + 2] = a + 2;
				tris[i * 6 + 3] = a + 1;
				tris[i * 6 + 4] = a + 3;
				tris[i * 6 + 5] = a + 2;
			}
			return tris;
		}

		/// <summary>Cuts the boot self-test short so a starting chart never waits behind it.</summary>
		public void SkipScreenBoot()
		{
			if (_screenBootT >= 1f)
				return;
			ResetScreenSectors();
		}

		public void FlashScreenSector(int sector, in Color color, float strength = 1f)
		{
			if (!_screenMode)
				return;
			int index = ((sector % ScreenSectorCount) + ScreenSectorCount) % ScreenSectorCount;
			var mesh = _screenSectors[index];
			if (mesh == null)
				return;
			_screenSectorT[index] = 0f;
			var tint = color;
			tint.a = Mathf.Clamp01(strength) * (_reducedEffects ? 0.24f : 0.62f);
			_screenSectorColor[index] = tint;
			mesh.SetColor(tint);
			mesh.SetVisible(true);
		}

		void ResetScreenSectors()
		{
			for (int i = 0; i < ScreenSectorCount; i++)
			{
				_screenSectorT[i] = 1f;
				if (_screenSectors[i] != null)
					_screenSectors[i].SetVisible(false);
			}
			_screenBootT = 1f;
		}

		void TickScreenSectors(float deltaTime)
		{
			if (_screenSectors[0] == null)
				return;

			bool booting = _screenBootT < 1f;
			if (booting)
			{
				_screenBootT = Mathf.Min(1f, _screenBootT + deltaTime / BootSectorSeconds);
				for (int i = 0; i < ScreenSectorCount; i++)
				{
					var mesh = _screenSectors[i];
					if (mesh == null)
						continue;
					if (_screenBootT < i * BootSectorInterval)
						continue;
					var boot = new Color(0.55f, 0.95f, 1f, 0.55f);
					mesh.SetColor(boot);
					mesh.SetVisible(true);
				}
				if (!booting)
					ResetScreenSectors();
				else if (_screenBootT >= 1f)
					ResetScreenSectors();
			}

			for (int i = 0; i < ScreenSectorCount; i++)
			{
				if (booting)
					continue;
				var mesh = _screenSectors[i];
				if (mesh == null || _screenSectorT[i] >= 1f)
					continue;
				_screenSectorT[i] = Mathf.Min(1f, _screenSectorT[i] + deltaTime / SectorFadeSeconds);
				Color c = _screenSectorColor[i];
				float k = 1f - _screenSectorT[i];
				c.a = _screenSectorColor[i].a * k * k;
				mesh.SetColor(c);
				mesh.SetVisible(c.a > 0.01f);
			}
		}
		/// <summary>Switches the display furniture on or off; entering Screen mode boots it.</summary>
		public void SetScreenMode(bool screen)
		{
			if (_screenMode == screen)
				return;
			_screenMode = screen;
			if (_screenOverlayRoot != null)
				_screenOverlayRoot.SetActive(screen);
			if (screen)
			{
				PlayScreenBoot();
				_screenBanner.text = string.Empty;
			}
			else
			{
				ResetScreenOverlay();
			}
		}

		/// <summary>
		///     Accessibility switch: keeps the rim at a steady low level and drops breathing, sweeps
		///     and the whole-face wash. Judgement feedback still reaches the rim pulse, at reduced
		///     strength, so timing information is not lost.
		/// </summary>
		public void SetReducedEffects(bool reduced)
		{
			_reducedEffects = reduced;
			if (!_screenMode)
				return;
			if (reduced)
			{
				_sweepT = 1f;
				_flashT = 1f;
			}
			_screenSweep?.SetVisible(false);
			_screenFlash?.SetVisible(false);
		}

		/// <summary>Clears every screen-mode effect so leaving the mode cannot leave residue behind.</summary>
		void ResetScreenOverlay()
		{
			_rimPulseT = 1f;
			_flashT = 1f;
			_sweepT = 1f;
			_bannerT = 1f;
			if (_screenRim != null)
				_screenRim.SetVisible(false);
			if (_screenFlash != null)
				_screenFlash.SetVisible(false);
			if (_screenSweep != null)
				_screenSweep.SetVisible(false);
			if (_screenBannerBack != null)
				_screenBannerBack.SetVisible(false);
			if (_screenBannerRenderer != null)
				_screenBannerRenderer.enabled = false;
			if (_screenBanner != null)
				_screenBanner.text = string.Empty;
			ResetScreenSectors();
		}

		/// <summary>Boot sweep: the scan band crosses the field once and the rim answers it.</summary>
		public void PlayScreenBoot()
		{
			if (!_screenMode || _reducedEffects)
				return;
			if (_screenClock - _lastSweepClock < SweepMinInterval)
				return;
			_lastSweepClock = _screenClock;
			_sweepT = 0f;
			_sweepColor = new Color(0.55f, 0.95f, 1f, 1f);
			_screenBootT = _reducedEffects ? 1f : 0f;
			_rimPulseT = 0f;
			_rimColor = new Color(0.55f, 0.95f, 1f, 1f);
		}

		/// <summary>Edge glow in the judgement's colour.</summary>
		public void FlashScreenEdge(in Color color, float strength = 1f)
		{
			if (!_screenMode)
				return;
			if (_screenClock - _lastRimClock >= RimMinInterval)
			{
				_lastRimClock = _screenClock;
				_rimColor = color;
				_rimPulseT = 0f;
			}
			if (_reducedEffects)
				return;
			if (_screenClock - _lastFlashClock < FlashMinInterval)
				return;
			_lastFlashClock = _screenClock;
			_flashColor = color;
			_flashStrength = Mathf.Clamp01(strength);
			_flashT = 0f;
		}

		/// <summary>Vertical colour sweep, for breaks and mode changes.</summary>
		public void SweepScreen(in Color color)
		{
			if (!_screenMode)
				return;
			if (_reducedEffects)
				return;
			if (_screenClock - _lastSweepClock < SweepMinInterval)
				return;
			_lastSweepClock = _screenClock;
			_sweepColor = color;
			_sweepT = 0f;
		}

		/// <summary>Track banner under the field: title over difficulty, fading in and out.</summary>
		public void PlayScreenBanner(string title, string subtitle, in Color color)
		{
			if (_screenBanner == null || _screenBannerBack == null)
				return;
			_screenBanner.text = string.IsNullOrEmpty(subtitle) ? title : title + "\n" + subtitle;
			_bannerColor = color;
			_bannerT = 0f;
		}

		void TickScreenOverlay(float deltaTime)
		{
			if (_screenOverlayRoot == null)
				return;

			// Wrap at exactly one breath period instead of accumulating forever: a multi-hour
			// session keeps sine precision, and the phase is continuous across the wrap.
			_screenClock = Mathf.Repeat(_screenClock + deltaTime, BreathPeriod);

			// Rim: a slow breath while the screen is up, plus a hard pulse after a judgement.
			float breath = 0.5f + 0.5f * Mathf.Sin(_screenClock * 1.7f);
			float rim = _screenMode && !_reducedEffects ? 0.16f + breath * 0.10f : (_screenMode ? 0.22f : 0f);
			if (_rimPulseT < 1f)
			{
				_rimPulseT = Mathf.Min(1f, _rimPulseT + deltaTime / RimPulseSeconds);
				float pulseGain = _reducedEffects ? 0.18f : 0.55f;
				rim += (1f - _rimPulseT) * (1f - _rimPulseT) * pulseGain;
			}
			Color rimColor = _rimColor;
			rimColor.a = Mathf.Clamp01(rim);
			if (_screenRim != null)
			{
				_screenRim.SetColor(rimColor);
				_screenRim.SetVisible(rim > 0.01f);
			}

			// Full-face flash: a short wash behind the notes in the judgement colour.
			if (_screenFlash != null)
			{
				if (_flashT < 1f)
				{
					_flashT = Mathf.Min(1f, _flashT + deltaTime / FlashSeconds);
					Color flash = _flashColor;
					float wash = _reducedEffects ? 0.45f : 1f;
					flash.a = (1f - _flashT) * (1f - _flashT) * 0.20f * _flashStrength * wash;
					_screenFlash.SetColor(flash);
					_screenFlash.SetVisible(true);
				}
				else
				{
					_screenFlash.SetVisible(false);
				}
			}

			TickScreenSectors(deltaTime);

			// Sweep band: travels from under the field to over it once.
			if (_screenSweep != null)
			{
				if (_sweepT < 1f)
				{
					_sweepT = Mathf.Min(1f, _sweepT + deltaTime / SweepSeconds);
					float y = Mathf.Lerp(-1.12f, 1.12f, _sweepT);
					_screenSweep.Renderer.transform.localPosition = new Vector3(0f, y, 0.0072f);
					Color sweep = _sweepColor;
					sweep.a = Mathf.Sin(_sweepT * Mathf.PI) * (_reducedEffects ? 0.20f : 0.50f);
					_screenSweep.SetColor(sweep);
				}
				_screenSweep.SetVisible(_sweepT < 1f);
			}

			// Track banner: fade in, hold, fade out.
			if (_bannerT < 1f)
			{
				_bannerT = Mathf.Min(1f, _bannerT + deltaTime / BannerSeconds);
				float fade = _bannerT < 0.16f ? _bannerT / 0.16f
					: _bannerT > 0.72f ? (1f - _bannerT) / 0.28f
					: 1f;
				fade = Mathf.Clamp01(fade);
				Color back = _bannerColor;
				back.a = fade * 0.72f;
				if (_screenBannerBack != null)
				{
					_screenBannerBack.SetColor(back);
					_screenBannerBack.SetVisible(true);
				}
				if (_screenBannerRenderer != null)
					_screenBannerRenderer.enabled = true;
				if (_screenBanner != null)
					_screenBanner.color = new Color(1f, 1f, 1f, fade * 0.95f);
				if (_bannerT >= 1f)
				{
					if (_screenBannerBack != null)
						_screenBannerBack.SetVisible(false);
					if (_screenBannerRenderer != null)
						_screenBannerRenderer.enabled = false;
				}
			}
			else
			{
				if (_screenBannerBack != null)
					_screenBannerBack.SetVisible(false);
				if (_screenBannerRenderer != null)
					_screenBannerRenderer.enabled = false;
			}
		}
		public void SetVisible(bool visible) => Root.gameObject.SetActive(visible);

		/// <summary>
		///     Applies an optional user-skin ring sprite, replacing the procedural ring band. Passing null
		///     restores the procedural ring. Skin art is scaled by the legacy 1/4.5 factor.
		/// </summary>
		public void SetSkinRing(Sprite ringSprite)
		{
			if (ReferenceEquals(_skinRingSprite, ringSprite))
				return;

			_skinRingSprite = ringSprite;

			if (ringSprite == null)
			{
				if (_skinRing != null)
					_skinRing.enabled = false;
				RefreshJudgementRim();
				return;
			}

			if (_skinRing == null)
			{
				var go = new GameObject("SkinRing");
				go.transform.SetParent(Root, false);
				_skinRing = go.AddComponent<SpriteRenderer>();
				_skinRing.sortingOrder = 1;
			}

			_skinRing.enabled = true;
			_skinRing.sprite  = ringSprite;
			_skinRing.color   = Color.white;
			_skinRing.transform.localPosition = new Vector3(0f, 0f, -0.001f);
			_skinRing.transform.localScale    = Vector3.one * SkinRingArtScale;

			RefreshJudgementRim();
		}

		const float SkinRingArtScale = 1f / 4.5f;
		const float CoverSize = 0.34f;
		const float CoverY    = -1.25f;

		// The jacket on the playfield's centre disc during play, like the cabinet's own centre
		// screen: drawn behind the combo readout, faded by the cover-opacity setting.
		SpriteRenderer _discCoverRenderer;
		SpriteRenderer _discCoverFrame;
		float _coverOpacity = 0.9f;
		// Fade-in of a freshly set disc cover: the art appears fully transparent and Tick walks
		// its alpha up to the configured opacity. An explicit SetCoverArtOpacity lands at once.
		bool _discCoverFadeActive;
		float _discCoverFadeElapsed;

		SpriteRenderer _skinRing;
		Sprite _skinRingSprite;

		/// <summary>
		///     Displays the current song's cover art at the bottom of the playfield (below the tap ring).
		///     Passing null hides the bottom cover art cleanly.
		/// </summary>
		public void SetCoverArt(Texture2D coverTexture)
		{
			if (_playfieldCoverSprite != null)
			{
				UnityEngine.Object.DestroyImmediate(_playfieldCoverSprite);
				_playfieldCoverSprite = null;
			}
			if (_coverSprite != null)
			{
				UnityEngine.Object.DestroyImmediate(_coverSprite);
				_coverSprite = null;
			}

			if (coverTexture == null)
			{
				// Clearing hides immediately: never leave a fade running for a hidden cover.
				_discCoverFadeActive = false;
				if (_coverRoot != null)
					_coverRoot.SetActive(false);
				if (_discCoverRenderer != null)
					_discCoverRenderer.gameObject.SetActive(false);
				if (_discCoverFrame != null)
					_discCoverFrame.gameObject.SetActive(false);
				return;
			}

			EnsureCoverObjects();
			EnsureDiscCoverObjects();

			var w = coverTexture.width;
			var h = coverTexture.height;
			var ppu = Mathf.Max(w, h);
			_coverSprite = Sprite.Create(
				coverTexture,
				new Rect(0f, 0f, w, h),
				new Vector2(0.5f, 0.5f),
				ppu,
				0,
				SpriteMeshType.FullRect);

			_coverRenderer.sprite = _coverSprite;
			// Fit the art inside the square slot instead of stretching it to fill: shop covers are not
			// all square (PV stills and wide jackets are common), and a stretched jacket reads as a
			// rendering bug. The tall side keeps CoverSize and the other follows the source aspect,
			// so the art looks like the original does.
			float aspect = h > 0 ? (float)w / h : 1f;
			float fittedHeight = aspect >= 1f ? CoverSize / aspect : CoverSize;
			float fittedWidth = aspect >= 1f ? CoverSize : CoverSize * aspect;
			_coverRenderer.transform.localScale = new Vector3(fittedWidth, fittedHeight, 1f);
			_coverRoot.SetActive(true);

			_playfieldCoverSprite = CreateCircularJacket(coverTexture);
			BindCircularJacket(_discCoverRenderer, _playfieldCoverSprite);
			_discCoverRenderer.transform.localScale = Vector3.one * DiscCoverSize;
			StartDiscCoverFade();
			_discCoverRenderer.gameObject.SetActive(true);
			if (_discCoverFrame != null)
				_discCoverFrame.gameObject.SetActive(true);
		}

		/// <summary>0 hides the jacket on the disc, 1 shows it at full strength.</summary>
		public void SetCoverArtOpacity(float opacity)
		{
			_coverOpacity = Mathf.Clamp01(opacity);
			// An explicit opacity setting lands immediately; only a freshly set cover fades in.
			_discCoverFadeActive = false;
			ApplyCoverOpacity();
		}

		void ApplyCoverOpacity()
		{
			if (_discCoverRenderer != null)
				_discCoverRenderer.color = new Color(1f, 1f, 1f, _coverOpacity);
			if (_discCoverFrame != null)
				_discCoverFrame.color = new Color(1f, 1f, 1f, 0.12f * _coverOpacity);
		}

		/// <summary>Length of the disc-cover fade-in from transparent to the configured opacity.</summary>
		public const float DiscCoverFadeSeconds = 0.3f;

		/// <summary>
		///     Starts the disc-cover fade-in: the art appears fully transparent and Tick walks its
		///     alpha up to the configured <see cref="SetCoverArtOpacity" /> target.
		/// </summary>
		void StartDiscCoverFade()
		{
			_discCoverFadeActive = true;
			_discCoverFadeElapsed = 0f;
			ApplyDiscCoverFade(0f);
		}

		void ApplyDiscCoverFade(float fade)
		{
			if (_discCoverRenderer != null)
				_discCoverRenderer.color = new Color(1f, 1f, 1f, _coverOpacity * fade);
			if (_discCoverFrame != null)
				_discCoverFrame.color = new Color(1f, 1f, 1f, (0.12f * _coverOpacity) * fade);
		}

		/// <summary>Walks the fresh cover's alpha up to the configured opacity; called from Tick.</summary>
		void TickDiscCoverFade(float deltaTime)
		{
			if (!_discCoverFadeActive)
				return;

			_discCoverFadeElapsed += deltaTime;
			if (_discCoverFadeElapsed >= DiscCoverFadeSeconds)
			{
				_discCoverFadeActive = false;
				ApplyCoverOpacity();
				return;
			}

			ApplyDiscCoverFade(_discCoverFadeElapsed / DiscCoverFadeSeconds);
		}

		const float DiscCoverSize = 1.86f;
		Sprite _playfieldCoverSprite;
		Texture2D _previewTexture;
		Sprite _previewSprite;
		SpriteRenderer _rightPreview;

		static readonly int JacketUv = Shader.PropertyToID("_JacketUV");
		MaterialPropertyBlock _jacketProperties;

		static Sprite CreateCircularJacket(Texture2D texture)
		{
			float side = Mathf.Min(texture.width, texture.height);
			var crop = new Rect((texture.width - side) * 0.5f, (texture.height - side) * 0.5f, side, side);
			return Sprite.Create(texture, crop, new Vector2(0.5f, 0.5f), side, 0, SpriteMeshType.FullRect);
		}

		void BindCircularJacket(SpriteRenderer renderer, Sprite sprite)
		{
			renderer.sprite = sprite;
			_jacketProperties ??= new MaterialPropertyBlock();
			var r = sprite.rect;
			var t = sprite.texture;
			_jacketProperties.SetVector(JacketUv, new Vector4(r.x / t.width, r.y / t.height,
				t.width / r.width, t.height / r.height));
			renderer.SetPropertyBlock(_jacketProperties);
		}

		public void SetRightCoverPreview(Texture2D cover, float opacity)
		{
			if (cover == null)
			{
				if (_rightPreview != null) _rightPreview.enabled = false;
				return;
			}
			if (_rightPreview == null)
			{
				var root = new GameObject("RightCabinetCoverPreview");
				root.transform.SetParent(Root.parent.parent, false);
				_rightPreview = root.AddComponent<SpriteRenderer>();
				_rightPreview.sharedMaterial = _materials.Solid;
				_rightPreview.sortingOrder = 0;
			}
			var board = Root.parent;
			float offset = (CabinetVisual.ModelPlayfieldCentreX - CabinetVisual.ModelRightPlayfieldCentreX) /
				CabinetVisual.ModelButtonRingRadius;
			_rightPreview.transform.SetPositionAndRotation(board.TransformPoint(offset, 0f, 0.001f), board.rotation);
			_rightPreview.transform.localScale = board.localScale * DiscCoverSize;
			if (_previewTexture != cover || _previewSprite == null)
			{
				if (_previewSprite != null) UnityEngine.Object.Destroy(_previewSprite);
				_previewTexture = cover;
				_previewSprite = CreateCircularJacket(cover);
			}
			if (_rightPreview.sprite != _previewSprite) BindCircularJacket(_rightPreview, _previewSprite);
			_rightPreview.color = new Color(1f, 1f, 1f, Mathf.Clamp01(opacity));
			_rightPreview.enabled = true;
		}

		public void ReleaseRightCoverPreview()
		{
			if (_rightPreview != null) UnityEngine.Object.Destroy(_rightPreview.gameObject);
			if (_previewSprite != null) UnityEngine.Object.Destroy(_previewSprite);
		}

		void EnsureDiscCoverObjects()
		{
			if (_discCoverRenderer != null)
				return;

			var frameGo = new GameObject("DiscCoverFrame");
			frameGo.transform.SetParent(Root, false);
			// Behind the centre display's combo readout but above the playfield chrome.
			frameGo.transform.localPosition = new Vector3(0f, 0f, 0.0006f);
			_discCoverFrame = frameGo.AddComponent<SpriteRenderer>();
			_discCoverFrame.sprite = ProceduralArt.Get(ProceduralArt.Shape.Circle);
			_discCoverFrame.color = new Color(1f, 1f, 1f, 0.4f);
			_discCoverFrame.sortingOrder = 0;
			_discCoverFrame.sharedMaterial = _materials.Solid;
			frameGo.transform.localScale = Vector3.one * (DiscCoverSize + 0.05f);

			var artGo = new GameObject("DiscCoverArt");
			artGo.transform.SetParent(Root, false);
			artGo.transform.localPosition = new Vector3(0f, 0f, 0.001f);
			_discCoverRenderer = artGo.AddComponent<SpriteRenderer>();
			_discCoverRenderer.color = Color.white;
			_discCoverRenderer.sortingOrder = 0;
			_discCoverRenderer.sharedMaterial = _materials.Solid;
		}
		// (kept below: the bottom jacket slot the menu card uses)

		public void ClearCoverArt() => SetCoverArt(null);

		void EnsureCoverObjects()
		{
			if (_coverRoot != null)
				return;

			_coverRoot = new GameObject("BottomCoverArt");
			_coverRoot.transform.SetParent(Root, false);
			_coverRoot.transform.localPosition = new Vector3(0f, CoverY, -0.015f);

			var frameGo = new GameObject("Frame");
			frameGo.transform.SetParent(_coverRoot.transform, false);
			frameGo.transform.localPosition = new Vector3(0f, 0f, 0.002f);
			frameGo.transform.localScale = new Vector3(CoverSize + 0.035f, CoverSize + 0.035f, 1f);
			_coverFrame = frameGo.AddComponent<SpriteRenderer>();
			_coverFrame.sprite = ProceduralArt.Get(ProceduralArt.Shape.Square);
			_coverFrame.color = new Color(0.08f, 0.11f, 0.18f, 0.92f);
			_coverFrame.sortingOrder = 1;
			_coverFrame.sharedMaterial = _materials.Solid;

			var artGo = new GameObject("Art");
			artGo.transform.SetParent(_coverRoot.transform, false);
			_coverRenderer = artGo.AddComponent<SpriteRenderer>();
			_coverRenderer.color = Color.white;
			_coverRenderer.sortingOrder = 2;
			_coverRenderer.sharedMaterial = _materials.Solid;
		}
	}
}
