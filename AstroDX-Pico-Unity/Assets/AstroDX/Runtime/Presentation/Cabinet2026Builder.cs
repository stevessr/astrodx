using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Procedural 3D 2026 maimai DX cabinet hardware upgrade kit mounted onto the base Twin cabinet:
	///     <list type="bullet">
	///         <item><c>Marquee2026</c>: backlit overhead 2026 marquee sign + angled left/right wing POPs.</item>
	///         <item><c>LedStrips2026</c>: outer edge neon tubes, center pillar strips, canopy arch, and underglow bar.</item>
	///         <item><c>CardReaderP1</c> / <c>CardReaderP2</c>: angled Aime/IC pads, QR windows, and headphone/volume hardware.</item>
	///         <item><c>CenterCameraPod</c>: twin overhead camera lenses + upper stereo speaker grilles.</item>
	///         <item><c>RingHaloP1</c> / <c>RingHaloP2</c>: 2026 outer circular glowing bezel halos.</item>
	///         <item><c>ButtonLedPodsP1</c>: 8 physical button perimeter LED pods synced to gameplay.</item>
	///     </list>
	///     Every renderer uses the caller-supplied URP pipeline material and updates via a single
	///     <see cref="MaterialPropertyBlock"/> with zero per-frame allocations.
	/// </summary>
	public sealed class Cabinet2026Kit : IDisposable
	{
		static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
		static readonly int ColorId = Shader.PropertyToID("_Color");

		public readonly GameObject Root;

		readonly List<Mesh> _ownedMeshes = new(16);
		readonly List<Material> _ownedMaterials = new(16);
		readonly Material[] _buttonPodMats = new Material[BoardLayout.TapCount];
		readonly float[] _buttonFlashTimers = new float[BoardLayout.TapCount];
		readonly Color[] _buttonFlashColors = new Color[BoardLayout.TapCount];

		readonly Material _marqueeFaceMat;
		readonly Material _cardFaceMat;
		readonly Material _ambientLedEvenMat;
		readonly Material _ambientLedOddMat;
		readonly Material _ringHaloP1Mat;
		readonly Material _ringHaloP2Mat;
		readonly Material _coinLedMat;
		readonly Material[] _coinPipMats = new Material[3];

		CabinetTheme2026 _theme = CabinetTheme2026.Circle2026;
		float _phaseTime;
		float _pulseTimer;
		Color _pulseColor;
		ulong _heldMask;
		ulong _lastAppliedHeldMask;
		readonly bool[] _buttonWasFlashing = new bool[BoardLayout.TapCount];
		float _ambientUpdateAccum;
		bool _lowPowerMode;

		const float ButtonFlashDuration = 0.26f;
		const float PulseDuration = 0.36f;
		const float CoinFlashDuration = 0.55f;
		const float RainbowWaveSeconds = 2.4f;   // official full-combo / clear celebration wave length
		const float JudgementWaveSeconds = 0.55f; // official per-note ring flash sweep
		const int RingSegments = 8;

		float _coinFlashTimer;
		int _credits;
		int _creditCost = 1;

		// Official ring animations: a colour sweep travels around the bezel, blending over the theme
		// ambient. Rainbow mode cycles hue per segment (full-combo / clear), judgement mode sweeps the
		// grade colour outward from the hit lane.
		float _ringWaveTimer;
		Color _ringWaveColor;
		int _ringWaveLane = -1;
		bool _ringRainbow;
		float _ringWaveRainbowProgress;
		int _rainbowTurn;

		internal Cabinet2026Kit(
			GameObject root,
			Material marqueeFaceMat,
			Material cardFaceMat,
			Material ambientLedEvenMat,
			Material ambientLedOddMat,
			Material ringHaloP1Mat,
			Material ringHaloP2Mat,
			Material coinLedMat)
		{
			Root = root;
			_marqueeFaceMat = marqueeFaceMat;
			_cardFaceMat = cardFaceMat;
			_ambientLedEvenMat = ambientLedEvenMat;
			_ambientLedOddMat = ambientLedOddMat;
			_ringHaloP1Mat = ringHaloP1Mat;
			_ringHaloP2Mat = ringHaloP2Mat;
			_coinLedMat = coinLedMat;
		}

		internal void SetCoinPipMaterial(int index, Material material)
		{
			if ((uint)index < (uint)_coinPipMats.Length)
				_coinPipMats[index] = material;
		}

		internal void RegisterMesh(Mesh mesh) => _ownedMeshes.Add(mesh);
		internal void RegisterMaterial(Material mat) => _ownedMaterials.Add(mat);
		internal void SetButtonPodMaterial(int lane, Material mat) => _buttonPodMats[lane] = mat;

		public void SetLowPowerMode(bool lowPower)
		{
			if (_lowPowerMode == lowPower)
				return;
			_lowPowerMode = lowPower;
			_ambientUpdateAccum = 1f;
			if (!lowPower)
				RefreshAmbientLeds(playing: false);
		}

		public void ApplyTheme(CabinetTheme2026 theme)
		{
			_theme = theme;

			if (_marqueeFaceMat != null)
			{
				Texture2D tex = Cabinet2026Textures.GetMarqueeTexture(theme);
				if (_marqueeFaceMat.HasProperty("_BaseMap")) _marqueeFaceMat.SetTexture("_BaseMap", tex);
				if (_marqueeFaceMat.HasProperty("_MainTex")) _marqueeFaceMat.SetTexture("_MainTex", tex);
				SetMaterialColor(_marqueeFaceMat, Color.white);
			}

			if (_cardFaceMat != null)
			{
				Texture2D cardTex = Cabinet2026Textures.GetCardReaderTexture(theme);
				if (_cardFaceMat.HasProperty("_BaseMap")) _cardFaceMat.SetTexture("_BaseMap", cardTex);
				if (_cardFaceMat.HasProperty("_MainTex")) _cardFaceMat.SetTexture("_MainTex", cardTex);
				SetMaterialColor(_cardFaceMat, Color.white);
			}

			RefreshAllLeds();
			RefreshCoinSlot();
		}

		public void TriggerButtonLed(int laneIndex, in Color gradeColor)
		{
			if ((uint)laneIndex >= BoardLayout.TapCount)
				return;

			_buttonFlashTimers[laneIndex] = ButtonFlashDuration;
			_buttonFlashColors[laneIndex] = gradeColor;
			_buttonWasFlashing[laneIndex] = true;
			ApplyButtonPodColor(laneIndex);
		}

		public void TriggerCabinetPulse(in Color color, float intensity = 1f)
		{
			_pulseTimer = PulseDuration * Mathf.Clamp(intensity, 0.25f, 1.5f);
			_pulseColor = color;
		}

		/// <summary>
		///     Official per-note ring flash: the judgement colour sweeps around the bezel, starting from
		///     the lane that was hit. Stronger for Break notes.
		/// </summary>
		public void TriggerRingJudgementWave(int laneIndex, in Color gradeColor)
		{
			_ringRainbow = false;
			_ringWaveLane = Mathf.Clamp(laneIndex, 0, RingSegments - 1);
			_ringWaveColor = gradeColor;
			_ringWaveTimer = JudgementWaveSeconds;
		}

		/// <summary>Official full-combo / clear celebration: a rainbow wave cycles around the bezel.</summary>
		public void TriggerRingRainbow(float seconds = RainbowWaveSeconds)
		{
			_ringRainbow = true;
			_ringWaveTimer = seconds;
		}

		public void CancelRingAnimation()
		{
			_ringWaveTimer = 0f;
			_ringRainbow = false;
		}

		/// <summary>Flashes the centre coin slot and refreshes its credit pips.</summary>
		public void TriggerCoinInsert(int credits, int creditCost)
		{
			_coinFlashTimer = CoinFlashDuration;
			_credits = Mathf.Max(0, credits);
			_creditCost = Mathf.Max(0, creditCost);
			RefreshCoinSlot();
		}

		/// <summary>Updates the centre coin slot's credit pips without flashing the bezel.</summary>
		public void SetCredits(int credits, int creditCost)
		{
			if (_credits == credits && _creditCost == creditCost)
				return;
			_credits = Mathf.Max(0, credits);
			_creditCost = Mathf.Max(0, creditCost);
			RefreshCoinSlot();
		}

		void RefreshCoinSlot()
		{
			CabinetThemeColors c = Cabinet2026Textures.GetColors(_theme);

			// Pips: how many plays are already paid for. A free-play machine lights all three.
			int lit = _creditCost <= 0
				? _coinPipMats.Length
				: Mathf.Clamp(_credits / Mathf.Max(1, _creditCost), 0, _coinPipMats.Length);
			for (int i = 0; i < _coinPipMats.Length; i++)
			{
				Material pip = _coinPipMats[i];
				if (pip == null)
					continue;
				SetMaterialColor(pip, i < lit ? ScaleRgb(c.Accent, 1f) : new Color(0.10f, 0.12f, 0.16f, 1f));
			}

			if (_coinLedMat == null)
				return;
			float flash = _coinFlashTimer > 0f ? _coinFlashTimer / CoinFlashDuration : 0f;
			Color idle = _creditCost <= 0 ? c.Secondary : c.Primary;
			SetMaterialColor(_coinLedMat, ScaleRgb(Color.Lerp(idle, Color.white, flash), 0.75f + flash * 0.9f));
		}

		public void Tick(float deltaTime, ulong heldMask, bool playing)
		{
			_heldMask = heldMask;
			float dt = Mathf.Max(0f, deltaTime);
			_phaseTime += dt;

			bool pulsing = _pulseTimer > 0f;
			if (pulsing)
				_pulseTimer = Mathf.Max(0f, _pulseTimer - deltaTime);

			if (_coinFlashTimer > 0f)
			{
				_coinFlashTimer = Mathf.Max(0f, _coinFlashTimer - deltaTime);
				RefreshCoinSlot();
			}

			ulong heldChanged = heldMask ^ _lastAppliedHeldMask;
			_lastAppliedHeldMask = heldMask;

			for (int i = 0; i < BoardLayout.TapCount; i++)
			{
				bool isFlashing = _buttonFlashTimers[i] > 0f;
				if (isFlashing)
					_buttonFlashTimers[i] = Mathf.Max(0f, _buttonFlashTimers[i] - deltaTime);
				bool stillFlashing = _buttonFlashTimers[i] > 0f;
				bool bitChanged = (heldChanged & (1UL << i)) != 0;

				if (bitChanged || isFlashing || _buttonWasFlashing[i])
					ApplyButtonPodColor(i);

				_buttonWasFlashing[i] = stillFlashing;
			}

			if (_ringWaveTimer > 0f)
			{
				_ringWaveTimer = Mathf.Max(0f, _ringWaveTimer - dt);
				if (_ringRainbow)
				{
					_ringWaveRainbowProgress = Mathf.Repeat(_ringWaveRainbowProgress + dt / RainbowWaveSeconds, 1f);
					if (_ringWaveTimer <= 0f)
						_rainbowTurn++;
				}
			}

			_ambientUpdateAccum += dt;
			if (pulsing || _pulseTimer > 0f || _ringWaveTimer > 0f || (!_lowPowerMode && _ambientUpdateAccum >= 1f / 30f))
			{
				_ambientUpdateAccum = 0f;
				RefreshAmbientLeds(playing);
			}
		}

		void RefreshAllLeds()
		{
			_lastAppliedHeldMask = _heldMask;
			_ambientUpdateAccum = 0f;
			for (int i = 0; i < BoardLayout.TapCount; i++)
				ApplyButtonPodColor(i);
			RefreshAmbientLeds(playing: false);
		}

		void RefreshAmbientLeds(bool playing)
		{
			CabinetThemeColors c = Cabinet2026Textures.GetColors(_theme);
			float wave = 0.5f + 0.5f * Mathf.Sin(_phaseTime * (playing ? 3.2f : 1.6f));
			Color baseAmbient = Color.Lerp(c.Primary, c.Accent, wave * 0.55f);
			Color altAmbient = Color.Lerp(c.Secondary, c.Primary, wave);

			float pulseNorm = _pulseTimer > 0f ? Mathf.Clamp01(_pulseTimer / PulseDuration) : 0f;
			if (pulseNorm > 0f)
			{
				baseAmbient = Color.Lerp(baseAmbient, _pulseColor, pulseNorm * 0.85f);
				altAmbient = Color.Lerp(altAmbient, _pulseColor, pulseNorm * 0.70f);
			}

			float emissionGain = (playing ? (0.90f + 0.25f * wave) : (0.75f + 0.20f * wave)) + pulseNorm * 0.35f;
			if (_ambientLedEvenMat != null)
				SetMaterialColor(_ambientLedEvenMat, ScaleRgb(baseAmbient, emissionGain));
			if (_ambientLedOddMat != null)
				SetMaterialColor(_ambientLedOddMat, ScaleRgb(altAmbient, emissionGain));

			Color haloP1 = Color.Lerp(c.Primary, c.Secondary, 0.25f + 0.25f * wave);
			Color haloP2 = Color.Lerp(c.Accent, c.Primary, 0.25f + 0.25f * (1f - wave));
			if (_ringWaveTimer > 0f)
				RingWaveColors(c, wave, ref haloP1, ref haloP2);
			if (_ringHaloP1Mat != null)
				SetMaterialColor(_ringHaloP1Mat, ScaleRgb(haloP1, playing ? 1.0f : 0.80f));
			if (_ringHaloP2Mat != null)
				SetMaterialColor(_ringHaloP2Mat, ScaleRgb(haloP2, 0.70f));
		}

		void ApplyButtonPodColor(int lane)
		{
			Material mat = _buttonPodMats[lane];
			if (mat == null)
				return;

			bool held = (_heldMask & (1UL << lane)) != 0;
			float flashT = _buttonFlashTimers[lane] / ButtonFlashDuration;
			CabinetThemeColors c = Cabinet2026Textures.GetColors(_theme);

			Color baseCol;
			float gain;
			if (flashT > 0.01f)
			{
				baseCol = Color.Lerp(c.Primary, _buttonFlashColors[lane], Mathf.Clamp01(flashT * 1.2f));
				gain = 0.85f + flashT * 0.40f;
			}
			else if (held)
			{
				baseCol = new Color(0.55f, 0.98f, 1.00f, 1f);
				gain = 1.0f;
			}
			else
			{
				baseCol = Color.Lerp(c.Primary, Color.white, 0.25f);
				gain = 0.62f;
			}

			SetMaterialColor(mat, ScaleRgb(baseCol, gain));
		}

		/// <summary>
		///     Ring wave colour pair: rainbow mode cycles hues per turn (full-combo celebration),
		///     judgement mode sweeps the grade colour outward from the hit lane.
		/// </summary>
		void RingWaveColors(in CabinetThemeColors theme, float wave, ref Color haloP1, ref Color haloP2)
		{
			float wave01 = _ringRainbow
				? _ringWaveRainbowProgress
				: Mathf.Repeat(_phaseTime / JudgementWaveSeconds, 1f);
			float blend = Mathf.Clamp01(_ringWaveTimer / (_ringRainbow ? RainbowWaveSeconds : JudgementWaveSeconds));

			for (int segment = 0; segment < RingSegments; segment++)
			{
				float segmentPhase = (segment + wave01) % 1f;
				float brightness = 1f - Mathf.Abs(segmentPhase - 0.5f) * 2f;
				Color waveColor = _ringRainbow
					? Color.HSVToRGB((_rainbowTurn * 0.125f + segmentPhase) % 1f, 0.80f, 1f)
					: _ringWaveColor;

				// Alternate segments on each bezel so both sides read the sweep travelling around.
				Color p1 = Color.Lerp(haloP1, waveColor, brightness * blend);
				Color p2 = Color.Lerp(haloP2, waveColor, (1f - brightness) * blend * 0.9f);
				haloP1 = segment % 2 == 0 ? Color.Lerp(haloP1, p1, 0.8f) : haloP1;
				haloP2 = segment % 2 == 1 ? Color.Lerp(haloP2, p2, 0.8f) : haloP2;
			}
		}

		static Color ScaleRgb(in Color color, float scale)
		{
			return new Color(
				Mathf.Clamp01(color.r * scale),
				Mathf.Clamp01(color.g * scale),
				Mathf.Clamp01(color.b * scale),
				1f);
		}

		static void SetMaterialColor(Material mat, in Color color)
		{
			if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, color);
			if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, color);
		}

		public void Dispose()
		{
			for (int i = 0; i < _ownedMeshes.Count; i++)
				DestroyObject(_ownedMeshes[i]);
			_ownedMeshes.Clear();

			for (int i = 0; i < _ownedMaterials.Count; i++)
				DestroyObject(_ownedMaterials[i]);
			_ownedMaterials.Clear();

			for (int i = 0; i < _buttonPodMats.Length; i++)
			{
				DestroyObject(_buttonPodMats[i]);
				_buttonPodMats[i] = null;
			}

			DestroyObject(_ambientLedEvenMat);
			DestroyObject(_ambientLedOddMat);
			DestroyObject(_ringHaloP1Mat);
			DestroyObject(_ringHaloP2Mat);
		}

		static void DestroyObject(UnityEngine.Object obj)
		{
			if (obj == null)
				return;
			if (Application.isPlaying)
				UnityEngine.Object.Destroy(obj);
			else
				UnityEngine.Object.DestroyImmediate(obj);
		}
	}

	/// <summary>
	///     Constructs the 2026 hardware attachment meshes around the DX Twin cabinet model.
	/// </summary>
	internal static class Cabinet2026Builder
	{
		// Measured from DX Unity.fbx in Unity model space (metres).
		const float P1X = CabinetVisual.ModelPlayfieldCentreX; // +0.5113
		const float P2X = -0.5165f;
		const float PlayY = CabinetVisual.ModelPlayfieldCentreY; // +1.1896
		const float PlayZ = CabinetVisual.ModelPlayfieldCentreZ; // +0.0179
		const float TiltDeg = CabinetVisual.ModelPanelTiltDegrees; // 20.0

		public static Cabinet2026Kit Build(
			Transform cabinetRoot,
			Material pearlWhiteMat,
			Material gunmetalMat,
			Material chromeMat,
			Func<string, Color, bool, Material> createLitMaterial,
			Func<string, Color, Material> createUnlitMaterial)
		{
			var kitRoot = new GameObject("Cabinet2026Kit");
			kitRoot.transform.SetParent(cabinetRoot, false);

			Material marqueeFaceMat = createUnlitMaterial("AstroDX.Marquee2026Face", Color.white);
			Material cardFaceMat = createUnlitMaterial("AstroDX.CardReader2026Face", Color.white);
			Material ambientLedEvenMat = createUnlitMaterial("AstroDX.Led2026Even", Color.white);
			Material ambientLedOddMat = createUnlitMaterial("AstroDX.Led2026Odd", Color.white);
			Material ringHaloP1Mat = createUnlitMaterial("AstroDX.RingHalo2026P1", Color.white);
			Material ringHaloP2Mat = createUnlitMaterial("AstroDX.RingHalo2026P2", Color.white);
			Material coinLedMat = createUnlitMaterial("AstroDX.CoinSlot2026Led", Color.white);
			Material darkGlassMat = createLitMaterial("AstroDX.CameraLens2026", new Color(0.03f, 0.04f, 0.06f, 1f), false);
			if (darkGlassMat.HasProperty("_Smoothness"))
				darkGlassMat.SetFloat("_Smoothness", 0.92f);

			Mesh boxMesh = CreateBoxMesh("Cabinet2026.Box");
			Mesh cylMesh = CreateCylinderMesh("Cabinet2026.Cyl", 12);
			Mesh ringHaloMesh = CreateRingMesh("Cabinet2026.RingHalo", 0.354f, 0.376f, 0.016f, 48);
			Mesh podMesh = CreateArcMesh("Cabinet2026.ButtonPod", 0.324f, 0.348f, 0.014f, 12f * Mathf.Deg2Rad, 6);

			Quaternion panelRot = Quaternion.Euler(-TiltDeg, 0f, 0f);
			Vector3 panelNormal = panelRot * Vector3.forward;

			// P1 & P2 outer glowing ring halos behind the physical button ring plane.
			Vector3 p1HaloPos = new Vector3(P1X, PlayY, PlayZ) + panelNormal * 0.140f;
			Vector3 p2HaloPos = new Vector3(P2X, PlayY, PlayZ) + panelNormal * 0.140f;
			AddPart(kitRoot.transform, "RingHaloP1", ringHaloMesh, ringHaloP1Mat, p1HaloPos, panelRot, Vector3.one);
			AddPart(kitRoot.transform, "RingHaloP2", ringHaloMesh, ringHaloP2Mat, p2HaloPos, panelRot, Vector3.one);

			var kit = new Cabinet2026Kit(kitRoot, marqueeFaceMat, cardFaceMat, ambientLedEvenMat, ambientLedOddMat, ringHaloP1Mat, ringHaloP2Mat, coinLedMat);
			kit.RegisterMesh(boxMesh);
			kit.RegisterMesh(cylMesh);
			kit.RegisterMesh(ringHaloMesh);
			kit.RegisterMesh(podMesh);
			kit.RegisterMaterial(marqueeFaceMat);
			kit.RegisterMaterial(cardFaceMat);
			kit.RegisterMaterial(darkGlassMat);
			kit.RegisterMaterial(coinLedMat);

			var pearlInstances = new List<CombineInstance>(4);
			var gunmetalInstances = new List<CombineInstance>(8);
			var chromeInstances = new List<CombineInstance>(10);
			var darkGlassInstances = new List<CombineInstance>(4);
			var evenLedInstances = new List<CombineInstance>(8);
			var oddLedInstances = new List<CombineInstance>(8);
			int ledIndex = 0;

			// 1. Marquee2026 (top overhead display + glowing wing POPs)
			var marquee = new GameObject("Marquee2026");
			marquee.transform.SetParent(kitRoot.transform, false);
			Vector3 marqueePos = new Vector3(0f, 2.28f, 0.04f);
			Quaternion marqueeRot = Quaternion.Euler(6f, 0f, 0f);
			marquee.transform.localPosition = marqueePos;
			marquee.transform.localRotation = marqueeRot;
			Matrix4x4 marqueeMtx = Matrix4x4.TRS(marqueePos, marqueeRot, Vector3.one);

			QueueCombine(pearlInstances, boxMesh, marqueeMtx, Vector3.zero, Quaternion.identity, new Vector3(1.74f, 0.34f, 0.07f));
			QueueCombine(chromeInstances, boxMesh, marqueeMtx, new Vector3(0f, 0f, 0.032f), Quaternion.identity, new Vector3(1.69f, 0.305f, 0.018f));
			AddPart(marquee.transform, "MarqueeFace", boxMesh, marqueeFaceMat, new Vector3(0f, 0f, 0.041f), Quaternion.identity, new Vector3(1.63f, 0.27f, 0.008f));

			// Rounded end caps follow the canopy instead of sticking out as thin flat plates.
			Mesh wingMesh = CreateCylinderMesh("Cabinet2026.CanopyCap", 24);
			kit.RegisterMesh(wingMesh);
			for (int side = -1; side <= 1; side += 2)
			{
				Quaternion capRot = Quaternion.Euler(90f, side * -10f, 0f);
				Vector3 cap = new Vector3(side * 0.855f, 0f, 0.015f);
				QueueCombine(pearlInstances, wingMesh, marqueeMtx, cap, capRot, new Vector3(0.26f, 0.075f, 0.34f));
				QueueCombine(gunmetalInstances, wingMesh, marqueeMtx, cap + Vector3.forward * 0.047f,
					capRot, new Vector3(0.194f, 0.028f, 0.272f));
				var accent = side < 0 ? evenLedInstances : oddLedInstances;
				QueueCombine(accent, wingMesh, marqueeMtx, cap + Vector3.forward * 0.067f,
					capRot, new Vector3(0.137f, 0.017f, 0.202f));
				QueueCombine(chromeInstances, boxMesh, marqueeMtx, new Vector3(side * 0.867f, -0.193f, -0.015f),
					Quaternion.Euler(0f, 0f, side * -9f), new Vector3(0.12f, 0.13f, 0.09f));
			}
			// Body-colour spine and a slim access panel connect the canopy and both stations.
			// The detail stays in the gap, leaving the playfields and card readers unobstructed.
			QueueCombine(pearlInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 1.13f, 0.140f),
				Quaternion.identity, new Vector3(0.188f, 1.72f, 0.15f));
			QueueCombine(gunmetalInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 1.11f, 0.219f),
				Quaternion.identity, new Vector3(0.133f, 1.40f, 0.024f));
			QueueCombine(darkGlassInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 1.32f, 0.236f),
				Quaternion.identity, new Vector3(0.106f, 0.20f, 0.013f));
			for (int i = 0; i < 4; i++)
				QueueCombine(chromeInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 1.38f - i * 0.032f, 0.245f),
					Quaternion.identity, new Vector3(0.072f, 0.007f, 0.007f));
			QueueCombine(gunmetalInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 0.52f, 0.235f),
				Quaternion.identity, new Vector3(0.14f, 0.255f, 0.048f));
			QueueCombine(chromeInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 0.57f, 0.264f),
				Quaternion.identity, new Vector3(0.084f, 0.018f, 0.010f));

			// 2. LedStrips2026 (outer vertical neon tubes, center pillar strips, canopy bar, underglow)
			var leds = new GameObject("LedStrips2026");
			leds.transform.SetParent(kitRoot.transform, false);

			QueueCombine((ledIndex++ & 1) == 0 ? evenLedInstances : oddLedInstances, boxMesh, Matrix4x4.identity, new Vector3(0.055f, 1.16f, 0.16f), Quaternion.identity, new Vector3(0.020f, 1.32f, 0.024f));
			QueueCombine((ledIndex++ & 1) == 0 ? evenLedInstances : oddLedInstances, boxMesh, Matrix4x4.identity, new Vector3(-0.055f, 1.16f, 0.16f), Quaternion.identity, new Vector3(0.020f, 1.32f, 0.024f));
			QueueCombine((ledIndex++ & 1) == 0 ? evenLedInstances : oddLedInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 2.04f, 0.19f), Quaternion.identity, new Vector3(1.76f, 0.026f, 0.028f));
			QueueCombine((ledIndex++ & 1) == 0 ? evenLedInstances : oddLedInstances, boxMesh, Matrix4x4.identity, new Vector3(0f, 0.035f, 0.28f), Quaternion.identity, new Vector3(1.66f, 0.024f, 0.030f));

			// 3. CardReaderP1 & CardReaderP2 (Aime/IC pad + QR scanner bezel + headphone jack)
			BuildCardReader(kitRoot.transform, "CardReaderP1", P1X, boxMesh, cylMesh, cardFaceMat, gunmetalInstances, chromeInstances, darkGlassInstances, evenLedInstances, oddLedInstances, ref ledIndex);
			BuildCardReader(kitRoot.transform, "CardReaderP2", P2X, boxMesh, cylMesh, cardFaceMat, gunmetalInstances, chromeInstances, darkGlassInstances, evenLedInstances, oddLedInstances, ref ledIndex);

			// 3b. CoinSlot2026 — the centre coin mechanism between both stations. The imported
			// model has no coin geometry of its own, so the middle of the cabinet read as a
			// blank dark panel. This assembly always renders: bezel, chrome face, slot, and
			// credit pips that light up as virtual coins are inserted.
			var coinSlot = new GameObject("CoinSlot2026");
			coinSlot.transform.SetParent(kitRoot.transform, false);
			Vector3 coinPos = new Vector3(0f, 0.86f, 0.255f);
			coinSlot.transform.localPosition = coinPos;
			Matrix4x4 coinMtx = Matrix4x4.TRS(coinPos, Quaternion.identity, Vector3.one);

			QueueCombine(gunmetalInstances, boxMesh, coinMtx, Vector3.zero, Quaternion.identity, new Vector3(0.186f, 0.18f, 0.055f));
			QueueCombine(chromeInstances, boxMesh, coinMtx, new Vector3(0f, 0f, 0.030f), Quaternion.identity, new Vector3(0.164f, 0.145f, 0.014f));
			QueueCombine(darkGlassInstances, boxMesh, coinMtx, new Vector3(0f, 0.026f, 0.039f), Quaternion.identity, new Vector3(0.155f, 0.021f, 0.007f));
			AddPart(coinSlot.transform, "CoinSlotLed", boxMesh, coinLedMat, new Vector3(0f, -0.016f, 0.039f), Quaternion.identity, new Vector3(0.14f, 0.013f, 0.006f));

			// Credit pips under the slot: one per prepaid play (up to three).
			for (int pip = 0; pip < 3; pip++)
			{
				Material pipMat = createUnlitMaterial("AstroDX.CoinPip2026_" + pip, Color.white);
				kit.RegisterMaterial(pipMat);
				kit.SetCoinPipMaterial(pip, pipMat);
				AddPart(coinSlot.transform, "CoinPip" + pip, boxMesh, pipMat,
					new Vector3(-0.052f + pip * 0.052f, -0.049f, 0.039f), Quaternion.identity, new Vector3(0.024f, 0.024f, 0.005f));
			}

			// Recessed surround so the slot reads as an opening, not a painted stripe.
			QueueCombine(gunmetalInstances, boxMesh, coinMtx, new Vector3(0f, 0.026f, 0.033f), Quaternion.identity, new Vector3(0.175f, 0.040f, 0.012f));
			// 4. CenterCameraPod (twin overhead cameras + status LEDs + stereo speaker grilles)
			var camPod = new GameObject("CenterCameraPod");
			camPod.transform.SetParent(kitRoot.transform, false);
			Vector3 camPos = new Vector3(0f, 1.84f, 0.192f);
			camPod.transform.localPosition = camPos;
			Matrix4x4 camMtx = Matrix4x4.TRS(camPos, Quaternion.identity, Vector3.one);

			QueueCombine(gunmetalInstances, boxMesh, camMtx, Vector3.zero, Quaternion.identity, new Vector3(0.173f, 0.145f, 0.066f));
			QueueCombine(chromeInstances, boxMesh, camMtx, new Vector3(0f, 0.060f, 0.025f), Quaternion.identity, new Vector3(0.180f, 0.019f, 0.06f));
			for (int s = -1; s <= 1; s += 2)
			{
				Quaternion lensRot = Quaternion.Euler(78f, s * -16f, 0f);
				Vector3 lensPos = new Vector3(s * 0.058f, 0.015f, 0.046f);
				QueueCombine(chromeInstances, cylMesh, camMtx, lensPos, lensRot, new Vector3(0.054f, 0.026f, 0.054f));
				QueueCombine(darkGlassInstances, cylMesh, camMtx, lensPos + lensRot * new Vector3(0f, 0.012f, 0f), lensRot, new Vector3(0.042f, 0.008f, 0.042f));
				QueueCombine((ledIndex++ & 1) == 0 ? evenLedInstances : oddLedInstances, boxMesh, camMtx, new Vector3(s * 0.058f, -0.055f, 0.046f), Quaternion.identity, new Vector3(0.036f, 0.010f, 0.008f));
			}

			// Upper stereo speaker grilles above P1 and P2.
			QueueCombine(gunmetalInstances, boxMesh, Matrix4x4.identity, new Vector3(P1X, 1.96f, 0.14f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.36f, 0.08f, 0.03f));
			QueueCombine(gunmetalInstances, boxMesh, Matrix4x4.identity, new Vector3(P2X, 1.96f, 0.14f), Quaternion.Euler(14f, 0f, 0f), new Vector3(0.36f, 0.08f, 0.03f));

			// Emit merged static hardware & ambient LED meshes (single draw call per material, zero MPB).
			BuildCombinedPart(kitRoot.transform, "StaticPearlWhite", pearlInstances, pearlWhiteMat, kit);
			BuildCombinedPart(kitRoot.transform, "StaticGunmetal", gunmetalInstances, gunmetalMat, kit);
			BuildCombinedPart(kitRoot.transform, "StaticChrome", chromeInstances, chromeMat, kit);
			BuildCombinedPart(kitRoot.transform, "StaticDarkGlass", darkGlassInstances, darkGlassMat, kit);
			BuildCombinedPart(leds.transform, "LedStripsEven", evenLedInstances, ambientLedEvenMat, kit);
			BuildCombinedPart(leds.transform, "LedStripsOdd", oddLedInstances, ambientLedOddMat, kit);

			// 5. ButtonLedPodsP1 (8 outer button LED segments aligned with BoardLayout Tap 0..7)
			var podsRoot = new GameObject("ButtonLedPodsP1");
			podsRoot.transform.SetParent(kitRoot.transform, false);
			podsRoot.transform.localPosition = new Vector3(P1X, PlayY, PlayZ) + panelNormal * 0.144f;
			podsRoot.transform.localRotation = panelRot;

			for (int lane = 0; lane < BoardLayout.TapCount; lane++)
			{
				// In cabinet local XY (+X = player left), board angle maps to (-cos, sin) -> mirrored angle = PI - boardAngle.
				float boardAngle = BoardLayout.GetAngle(new BoardLocation(SensorGroup.Tap, lane));
				float cabinetAngle = Mathf.PI - boardAngle;
				Quaternion podRot = Quaternion.Euler(0f, 0f, cabinetAngle * Mathf.Rad2Deg);
				Material podMat = createUnlitMaterial("AstroDX.ButtonPod2026_" + lane, Color.white);
				AddPart(podsRoot.transform, "ButtonPod" + lane, podMesh, podMat, Vector3.zero, podRot, Vector3.one);
				kit.SetButtonPodMaterial(lane, podMat);
			}

			kit.ApplyTheme(CabinetTheme2026.Circle2026);
			return kit;
		}

		static void QueueCombine(
			List<CombineInstance> target,
			Mesh mesh,
			in Matrix4x4 parentMatrix,
			Vector3 localPos,
			Quaternion localRot,
			Vector3 localScale)
		{
			target.Add(new CombineInstance
			{
				mesh = mesh,
				transform = parentMatrix * Matrix4x4.TRS(localPos, localRot, localScale)
			});
		}

		static void BuildCombinedPart(
			Transform parent,
			string name,
			List<CombineInstance> instances,
			Material material,
			Cabinet2026Kit kit)
		{
			if (instances.Count == 0)
				return;

			var combined = new Mesh { name = "Cabinet2026." + name };
			combined.CombineMeshes(instances.ToArray(), mergeSubMeshes: true, useMatrices: true);
			combined.RecalculateBounds();
			kit.RegisterMesh(combined);
			AddPart(parent, name, combined, material, Vector3.zero, Quaternion.identity, Vector3.one);
		}

		static void BuildCardReader(
			Transform kitRoot,
			string name,
			float centerX,
			Mesh boxMesh,
			Mesh cylMesh,
			Material cardFaceMat,
			List<CombineInstance> gunmetalInstances,
			List<CombineInstance> chromeInstances,
			List<CombineInstance> darkGlassInstances,
			List<CombineInstance> evenLedInstances,
			List<CombineInstance> oddLedInstances,
			ref int ledIndex)
		{
			var reader = new GameObject(name);
			reader.transform.SetParent(kitRoot, false);
			Vector3 readerPos = new Vector3(centerX, 0.72f, 0.25f);
			Quaternion readerRot = Quaternion.Euler(-34f, 0f, 0f);
			reader.transform.localPosition = readerPos;
			reader.transform.localRotation = readerRot;
			Matrix4x4 readerMtx = Matrix4x4.TRS(readerPos, readerRot, Vector3.one);

			QueueCombine(gunmetalInstances, boxMesh, readerMtx, Vector3.zero, Quaternion.identity, new Vector3(0.24f, 0.13f, 0.042f));
			AddPart(reader.transform, "AimePadFace", boxMesh, cardFaceMat, new Vector3(-0.045f, 0.005f, 0.023f), Quaternion.identity, new Vector3(0.11f, 0.095f, 0.008f));
			QueueCombine(chromeInstances, boxMesh, readerMtx, new Vector3(0.065f, 0.005f, 0.022f), Quaternion.identity, new Vector3(0.075f, 0.085f, 0.010f));
			QueueCombine(darkGlassInstances, boxMesh, readerMtx, new Vector3(0.065f, 0.005f, 0.026f), Quaternion.identity, new Vector3(0.058f, 0.068f, 0.006f));
			QueueCombine((ledIndex++ & 1) == 0 ? evenLedInstances : oddLedInstances, boxMesh, readerMtx, new Vector3(0f, 0.062f, 0.024f), Quaternion.identity, new Vector3(0.22f, 0.010f, 0.010f));

			// Headphone jack & volume dial beside the reader.
			QueueCombine(chromeInstances, cylMesh, readerMtx, new Vector3(-0.15f, -0.02f, 0.018f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.022f, 0.016f, 0.022f));
			QueueCombine(chromeInstances, cylMesh, readerMtx, new Vector3(-0.15f, 0.025f, 0.020f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.028f, 0.022f, 0.028f));
		}

		static Renderer AddPart(
			Transform parent,
			string name,
			Mesh mesh,
			Material material,
			Vector3 localPos,
			Quaternion localRot,
			Vector3 localScale)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			go.transform.localPosition = localPos;
			go.transform.localRotation = localRot;
			go.transform.localScale = localScale;

			var mf = go.AddComponent<MeshFilter>();
			mf.sharedMesh = mesh;
			var mr = go.AddComponent<MeshRenderer>();
			mr.sharedMaterial = material;
			mr.shadowCastingMode = ShadowCastingMode.Off;
			mr.receiveShadows = false;
			mr.lightProbeUsage = LightProbeUsage.Off;
			mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
			return mr;
		}

		static Mesh CreateBoxMesh(string name)
		{
			var mesh = new Mesh { name = name };
			const float h = 0.5f;
			Vector3[] v =
			{
				// Front (+Z)
				new(-h, -h, h), new(h, -h, h), new(h, h, h), new(-h, h, h),
				// Back (-Z)
				new(h, -h, -h), new(-h, -h, -h), new(-h, h, -h), new(h, h, -h),
				// Top (+Y)
				new(-h, h, h), new(h, h, h), new(h, h, -h), new(-h, h, -h),
				// Bottom (-Y)
				new(-h, -h, -h), new(h, -h, -h), new(h, -h, h), new(-h, -h, h),
				// Right (+X)
				new(h, -h, h), new(h, -h, -h), new(h, h, -h), new(h, h, h),
				// Left (-X)
				new(-h, -h, -h), new(-h, -h, h), new(-h, h, h), new(-h, h, -h)
			};
			Vector3[] n =
			{
				Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
				Vector3.back, Vector3.back, Vector3.back, Vector3.back,
				Vector3.up, Vector3.up, Vector3.up, Vector3.up,
				Vector3.down, Vector3.down, Vector3.down, Vector3.down,
				Vector3.right, Vector3.right, Vector3.right, Vector3.right,
				Vector3.left, Vector3.left, Vector3.left, Vector3.left
			};
			Vector2[] uv = new Vector2[24];
			for (int f = 0; f < 6; f++)
			{
				uv[f * 4 + 0] = new Vector2(0f, 0f);
				uv[f * 4 + 1] = new Vector2(1f, 0f);
				uv[f * 4 + 2] = new Vector2(1f, 1f);
				uv[f * 4 + 3] = new Vector2(0f, 1f);
			}
			int[] tris = new int[36];
			for (int f = 0; f < 6; f++)
			{
				int b = f * 4;
				int t = f * 6;
				tris[t + 0] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 2;
				tris[t + 3] = b; tris[t + 4] = b + 2; tris[t + 5] = b + 3;
			}
			mesh.vertices = v;
			mesh.normals = n;
			mesh.uv = uv;
			mesh.triangles = tris;
			mesh.RecalculateBounds();
			return mesh;
		}

		static Mesh CreateCylinderMesh(string name, int sides)
		{
			var mesh = new Mesh { name = name };
			var verts = new List<Vector3>(sides * 4 + 2);
			var norms = new List<Vector3>(sides * 4 + 2);
			var tris = new List<int>(sides * 12);

			for (int i = 0; i < sides; i++)
			{
				float a0 = (float)(Math.PI * 2.0 * i / sides);
				float a1 = (float)(Math.PI * 2.0 * (i + 1) / sides);
				Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
				Vector3 n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
				int baseIdx = verts.Count;
				verts.Add(new Vector3(n0.x * 0.5f, -0.5f, n0.z * 0.5f));
				verts.Add(new Vector3(n0.x * 0.5f, 0.5f, n0.z * 0.5f));
				verts.Add(new Vector3(n1.x * 0.5f, 0.5f, n1.z * 0.5f));
				verts.Add(new Vector3(n1.x * 0.5f, -0.5f, n1.z * 0.5f));
				norms.Add(n0); norms.Add(n0); norms.Add(n1); norms.Add(n1);
				tris.Add(baseIdx); tris.Add(baseIdx + 1); tris.Add(baseIdx + 2);
				tris.Add(baseIdx); tris.Add(baseIdx + 2); tris.Add(baseIdx + 3);
			}

			int topCenter = verts.Count;
			verts.Add(new Vector3(0f, 0.5f, 0f)); norms.Add(Vector3.up);
			int botCenter = verts.Count;
			verts.Add(new Vector3(0f, -0.5f, 0f)); norms.Add(Vector3.down);
			for (int i = 0; i < sides; i++)
			{
				float a0 = (float)(Math.PI * 2.0 * i / sides);
				float a1 = (float)(Math.PI * 2.0 * (i + 1) / sides);
				int ti = verts.Count;
				verts.Add(new Vector3(Mathf.Cos(a0) * 0.5f, 0.5f, Mathf.Sin(a0) * 0.5f)); norms.Add(Vector3.up);
				verts.Add(new Vector3(Mathf.Cos(a1) * 0.5f, 0.5f, Mathf.Sin(a1) * 0.5f)); norms.Add(Vector3.up);
				tris.Add(topCenter); tris.Add(ti + 1); tris.Add(ti);

				int bi = verts.Count;
				verts.Add(new Vector3(Mathf.Cos(a0) * 0.5f, -0.5f, Mathf.Sin(a0) * 0.5f)); norms.Add(Vector3.down);
				verts.Add(new Vector3(Mathf.Cos(a1) * 0.5f, -0.5f, Mathf.Sin(a1) * 0.5f)); norms.Add(Vector3.down);
				tris.Add(botCenter); tris.Add(bi); tris.Add(bi + 1);
			}

			mesh.SetVertices(verts);
			mesh.SetNormals(norms);
			mesh.SetUVs(0, new Vector2[verts.Count]);
			mesh.SetTriangles(tris, 0);
			mesh.RecalculateBounds();
			return mesh;
		}

		static Mesh CreateRingMesh(string name, float innerR, float outerR, float thickness, int segments)
		{
			return CreateArcMesh(name, innerR, outerR, thickness, Mathf.PI, segments);
		}

		static Mesh CreateArcMesh(string name, float innerR, float outerR, float thickness, float halfAngleRad, int segments)
		{
			var mesh = new Mesh { name = name };
			float halfZ = thickness * 0.5f;
			var verts = new List<Vector3>(segments * 8);
			var norms = new List<Vector3>(segments * 8);
			var tris = new List<int>(segments * 24);

			for (int i = 0; i < segments; i++)
			{
				float a0 = Mathf.Lerp(-halfAngleRad, halfAngleRad, i / (float)segments);
				float a1 = Mathf.Lerp(-halfAngleRad, halfAngleRad, (i + 1) / (float)segments);
				float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
				float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

				// Front face (+Z)
				AddQuad(verts, norms, tris,
					new Vector3(c0 * innerR, s0 * innerR, halfZ),
					new Vector3(c0 * outerR, s0 * outerR, halfZ),
					new Vector3(c1 * outerR, s1 * outerR, halfZ),
					new Vector3(c1 * innerR, s1 * innerR, halfZ),
					Vector3.forward);
				// Back face (-Z)
				AddQuad(verts, norms, tris,
					new Vector3(c1 * innerR, s1 * innerR, -halfZ),
					new Vector3(c1 * outerR, s1 * outerR, -halfZ),
					new Vector3(c0 * outerR, s0 * outerR, -halfZ),
					new Vector3(c0 * innerR, s0 * innerR, -halfZ),
					Vector3.back);
				// Outer rim
				Vector3 nOut = new Vector3((c0 + c1) * 0.5f, (s0 + s1) * 0.5f, 0f).normalized;
				AddQuad(verts, norms, tris,
					new Vector3(c0 * outerR, s0 * outerR, -halfZ),
					new Vector3(c0 * outerR, s0 * outerR, halfZ),
					new Vector3(c1 * outerR, s1 * outerR, halfZ),
					new Vector3(c1 * outerR, s1 * outerR, -halfZ),
					nOut);
				// Inner rim
				AddQuad(verts, norms, tris,
					new Vector3(c1 * innerR, s1 * innerR, -halfZ),
					new Vector3(c1 * innerR, s1 * innerR, halfZ),
					new Vector3(c0 * innerR, s0 * innerR, halfZ),
					new Vector3(c0 * innerR, s0 * innerR, -halfZ),
					-nOut);
			}

			mesh.SetVertices(verts);
			mesh.SetNormals(norms);
			mesh.SetUVs(0, new Vector2[verts.Count]);
			mesh.SetTriangles(tris, 0);
			mesh.RecalculateBounds();
			return mesh;
		}

		static void AddQuad(List<Vector3> verts, List<Vector3> norms, List<int> tris,
			Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
		{
			int idx = verts.Count;
			verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
			norms.Add(normal); norms.Add(normal); norms.Add(normal); norms.Add(normal);
			tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
			tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
		}
	}
}
