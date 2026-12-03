using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     The maimai cabinet model ("DX Unity" fbx, imported from the MIT-licensed MaiDXR project —
	///     see <c>Assets/AstroDX/Art/Cabinet/SOURCE.md</c>) placed so the game's play board lands on the
	///     cabinet's player-1 panel.
	///     <para>
	///     The numbers below were measured from the imported model (bounds of the eight outer button
	///     hitboxes and of the touch hitboxes; see the repository notes): the P1 button ring has radius
	///     0.3226 model metres around centre (0.5113, 1.1896, 0.0179) and the panel is tilted back
	///     20.0° from vertical. Because the board's own normalised layout puts its Tap ring (radius 1 of
	///     the playfield) on those buttons, the board playfield radius in metres must equal
	///     <see cref="ModelButtonRingRadius"/> for a 1:1 cabinet; any other radius scales the whole
	///     cabinet by the same factor so the visuals always stay consistent.
	///     </para>
	///     <para>
	///     The cabinet stands upright on the floor (it is never tilted): instead the board plane is
	///     tilted to match the model's panel (<c>AstroDXSettings.BoardTiltDegrees</c>), which is also the
	///     authentic maimai screen angle. Interaction helper volumes that ship inside the model
	///     ("Touch Hitbox", "Button Hitbox") are hidden — they exist for the model author's own touch
	///     setup and would otherwise render as grey boxes over the panel.
	///     </para>
	/// </summary>
	public sealed class CabinetVisual
	{
		/// <summary>Model-space centre of the P1 playfield panel (metres, model units).</summary>
		public const float ModelPlayfieldCentreX = 0.5113f;
		public const float ModelPlayfieldCentreY = 1.1896f;
		public const float ModelPlayfieldCentreZ = 0.0179f;

		/// <summary>Model-space X of the corresponding P2 panel, to the player's right.</summary>
		public const float ModelRightPlayfieldCentreX = -0.5165f;

		/// <summary>Model-space radius of the eight outer buttons = board playfield radius in metres at 1:1.</summary>
		public const float ModelButtonRingRadius = 0.3226f;

		/// <summary>Panel tilt back from vertical, degrees; the board uses the same value.</summary>
		public const float ModelPanelTiltDegrees = 20.0f;

		/// <summary>
		///     Depth offset (model metres, scaled with the cabinet) pushing the model back along
		///     <c>board.forward</c> so <c>Display P1</c> sits ~1 cm behind the board plane (<c>z = 0</c>)
		///     instead of occluding <see cref="BoardVisual"/> and <see cref="NoteFieldRenderer"/>.
		///     Measured from <c>DX Unity.fbx</c>: at zero offset <c>Display P1</c> lies ~0.130 model
		///     metres in front of <c>ModelPlayfieldCentreZ</c>.
		/// </summary>
		const float ScreenBackOffsetModelMetres = 0.140f;

		const string ResourcePath = "Cabinet/DX Unity";

		/// <summary>Name of the resource shader used when URP shaders are unavailable.</summary>
		const string FallbackShaderName = "AstroDX/UnlitTransparent";

		const string UrpSimpleLitShaderName = "Universal Render Pipeline/Simple Lit";
		const string UrpLitShaderName       = "Universal Render Pipeline/Lit";
		const string UrpUnlitShaderName     = "Universal Render Pipeline/Unlit";

		static readonly Color DisplayGlassColor = new(0.03f, 0.04f, 0.06f, 1f);

		static Material _pearlWhite;
		static Material _buttonsPearl;
		static Material _chromeTrim;
		static Material _gunmetal;

		readonly GameObject _instance;
		readonly Light _light;
		readonly Material _displayP1Mat;
		readonly Material _displayP2Mat;
		readonly Material _groundPlateMat;
		readonly Cabinet2026Kit _kit;
		readonly CabinetButtonAnimation _buttonAnimation;
		CabinetRightMirror _rightMirror;

		public bool Valid => _instance != null;
		internal Transform CoinInlet { get; }

		/// <summary>Current 2026 visual edition theme applied to the cabinet.</summary>
		public CabinetTheme2026 Theme { get; private set; } = CabinetTheme2026.Circle2026;

		/// <summary>Scale applied to the model for the last <see cref="Align"/> call (1 = 1:1).</summary>
		public float AppliedScale { get; private set; } = 1f;

		/// <summary>Result of the resource load: null when the cabinet model is present, else the reason.</summary>
		public string MissingReason { get; }

		CabinetVisual(GameObject instance, string missingReason, Light light)
		{
			_instance = instance;
			_light = light;
			MissingReason = missingReason;
			if (instance != null)
			{
				_displayP1Mat = CreateUnlitMaterial("AstroDX.CabinetDisplayP1", DisplayGlassColor);
				_displayP2Mat = CreateUnlitMaterial("AstroDX.CabinetDisplayP2", Color.white);
				_groundPlateMat = CreateLitMaterial("AstroDX.CabinetGround2026", Color.white, emissive: false);
				if (_groundPlateMat.HasProperty("_Smoothness"))
					_groundPlateMat.SetFloat("_Smoothness", 0.25f);

				PrepareHierarchy(instance);
				_buttonAnimation = CabinetButtonAnimation.Create(instance.transform);
				_kit = Cabinet2026Builder.Build(instance.transform, PearlWhite, Gunmetal, ChromeTrim, CreateUnlitMaterial);
				foreach (var child in instance.GetComponentsInChildren<Transform>(true))
					if (child.name == "CoinInlet") { CoinInlet = child; break; }

				ApplyTheme(CabinetTheme2026.Circle2026);
			}
		}

		/// <summary>Applies the user's cabinet light intensity (0 = unlit machine, ambient only).</summary>
		public void ApplyLightIntensity(float intensity)
		{
			if (_light != null)
				_light.intensity = Mathf.Clamp(intensity, 0f, 3f);
		}

		/// <summary>
		///     Instantiates the cabinet model (once) under <paramref name="parent"/>. A missing model is
		///     not fatal: the game runs without the cabinet and reports <see cref="MissingReason"/>.
		/// </summary>
		public static CabinetVisual Create(Transform parent, string name = "AstroDXCabinet")
		{
			GameObject prefab = Resources.Load<GameObject>(ResourcePath);
			if (prefab == null)
				return new CabinetVisual(null, "cabinet model not found at Resources/" + ResourcePath, null);

			Light light = EnsureLight(parent);

			GameObject instance = Object.Instantiate(prefab, parent, false);
			instance.name = name;
			instance.transform.localPosition = Vector3.zero;
			instance.transform.localRotation = Quaternion.identity;
			instance.transform.localScale = Vector3.one;
			instance.SetActive(false);
			return new CabinetVisual(instance, null, light);
		}

		/// <summary>Applies a 2026 edition visual theme (marquee, ground mat, P2 attract, LEDs).</summary>
		public void ApplyTheme(CabinetTheme2026 theme)
		{
			Theme = theme;
			_kit?.ApplyTheme(theme);

			ApplyRightDisplay();

			if (_groundPlateMat != null)
			{
				Texture2D groundTex = Cabinet2026Textures.GetGroundPlateTexture(theme);
				if (_groundPlateMat.HasProperty("_BaseMap")) _groundPlateMat.SetTexture("_BaseMap", groundTex);
				if (_groundPlateMat.HasProperty("_MainTex")) _groundPlateMat.SetTexture("_MainTex", groundTex);
			}
		}

		/// <summary>Shows a live copy of the board at the right station. Only P1 handles play input.</summary>
		public void SetRightMirror(bool enabled, Transform board)
		{
			bool showMirror = enabled && board != null;
			if (_rightMirror == null && !showMirror)
				return;
			if (_rightMirror != null && showMirror && _rightMirror.Board == board)
				return;

			DestroyRightMirror();
			if (showMirror)
				_rightMirror = CabinetRightMirror.Create(board, _instance != null ? _instance.transform : null);
			ApplyRightDisplay();
		}

		void ApplyRightDisplay()
		{
			if (_displayP2Mat == null)
				return;

			bool showMirror = _rightMirror != null;
			Texture2D texture = showMirror ? null : Cabinet2026Textures.GetP2AttractTexture(Theme);
			Color tint = showMirror ? DisplayGlassColor : Color.white;
			if (_displayP2Mat.HasProperty("_BaseMap")) _displayP2Mat.SetTexture("_BaseMap", texture);
			if (_displayP2Mat.HasProperty("_MainTex")) _displayP2Mat.SetTexture("_MainTex", texture);
			if (_displayP2Mat.HasProperty("_BaseColor")) _displayP2Mat.SetColor("_BaseColor", tint);
			if (_displayP2Mat.HasProperty("_Color")) _displayP2Mat.SetColor("_Color", tint);
		}

		void DestroyRightMirror()
		{
			if (_rightMirror == null)
				return;

			GameObject mirror = _rightMirror.gameObject;
			_rightMirror = null;
			mirror.SetActive(false);
			DestroyObject(mirror);
		}

		/// <summary>Flashes P1's 3D physical button LED pod for the given lane in the judgement color.</summary>
		public void TriggerButtonLed(int laneIndex, in Color gradeColor)
		{
			_kit?.TriggerButtonLed(laneIndex, in gradeColor);
		}

		/// <summary>Pulses the cabinet's outer LED pillars and canopy bar (e.g. on Break hits).</summary>
		public void TriggerCabinetPulse(in Color color, float intensity = 1f)
		{
			_kit?.TriggerCabinetPulse(in color, intensity);
		}

		/// <summary>Official per-note ring flash: judgement colour sweeps around the screen bezel.</summary>
		public void TriggerRingJudgementWave(int laneIndex, in Color gradeColor)
		{
			_kit?.TriggerRingJudgementWave(laneIndex, in gradeColor);
		}

		/// <summary>Official full-combo / clear celebration: rainbow wave cycles around the bezel.</summary>
		public void TriggerRingRainbow()
		{
			_kit?.TriggerRingRainbow();
		}

		/// <summary>Flashes the centre coin slot when a virtual coin is inserted.</summary>
		public void TriggerCoinInsert(int credits, int creditCost)
		{
			_kit?.TriggerCoinInsert(credits, creditCost);
		}

		/// <summary>Syncs the centre coin slot's credit pips with the menu balance.</summary>
		public void SetCredits(int credits, int creditCost)
		{
			_kit?.SetCredits(credits, creditCost);
		}

		/// <summary>Animates ambient 2026 cabinet LEDs and reactive button pods per frame (zero GC).</summary>
		public void Tick(float deltaTime, ulong heldMask, bool playing)
		{
			_kit?.Tick(deltaTime, heldMask, playing);
			_buttonAnimation?.Tick(deltaTime, heldMask, _rightMirror != null);
		}

		/// <summary>Toggles low-power mode to throttle idle cabinet LED updates.</summary>
		public void SetLowPowerMode(bool lowPower) => _kit?.SetLowPowerMode(lowPower);

		/// <summary>
		///     Hides the model's own interaction helper volumes, upgrades materials to 2026 arcade PBR
		///     finishes, and blanks the P1 screen so the board's rings and notes read against dark glass.
		/// </summary>
		void PrepareHierarchy(GameObject instance)
		{
			FixMaterials(instance);

			Transform[] all = instance.GetComponentsInChildren<Transform>(true);
			for (int i = 0; i < all.Length; i++)
			{
				string objectName = all[i].name;
				if (objectName.StartsWith("Touch Hitbox") || objectName.StartsWith("Button Hitbox"))
					all[i].gameObject.SetActive(false);
				else if (objectName is "Side Box Front" or "Enter" or "Select" or
				         "Button 1" or "Button 2" or "Button 3" or "Button 4")
				{
					// Replace the imported generic front controls, not the cabinet shell.
					var oldCentre = all[i].GetComponent<Renderer>();
					if (oldCentre != null)
						oldCentre.enabled = false;
				}
				else if (objectName == "Display P1")
				{
					BlankScreen(all[i]);
					MeasureUpperDisplay(all[i]);
				}
			}
		}

		Transform _upperP1;
		Vector3 _upperP1Centre;
		Vector2 _upperP1Size;

		internal bool TryPlaceUpperDisplay(Transform overlay)
		{
			if (_upperP1 == null || _instance == null) return false;
			var model = _instance.transform;
			overlay.SetPositionAndRotation(model.TransformPoint(_upperP1Centre + Vector3.forward * 0.009f),
				model.rotation * Quaternion.Euler(0f, 180f, 0f));
			overlay.localScale = Vector3.one * (model.lossyScale.x *
				Mathf.Min(_upperP1Size.x / 840f, _upperP1Size.y / 320f) * 0.94f);
			return true;
		}

		void MeasureUpperDisplay(Transform display)
		{
			if (!display.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return;
			var model = _instance.transform;
			var bounds = filter.sharedMesh.bounds;
			var local = new Bounds(model.InverseTransformPoint(display.TransformPoint(bounds.center)), Vector3.zero);
			for (int i = 0; i < 8; i++)
			{
				var corner = bounds.center + Vector3.Scale(bounds.extents,
					new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
				local.Encapsulate(model.InverseTransformPoint(display.TransformPoint(corner)));
			}
			if (local.size.x <= 0.01f || local.size.y <= 0.01f) return;
			_upperP1 = display;
			// The FBX combines the circular playfield and upper window in Display P1.
			// The top 24% of the combined mesh is the separate rectangular window.
			float windowHeight = local.size.y * 0.24f;
			_upperP1Centre = new Vector3(local.center.x, local.max.y - windowHeight * 0.5f, local.max.z);
			_upperP1Size = new Vector2(local.size.x, windowHeight);
		}

		readonly System.Collections.Generic.Dictionary<Material, Material> _atlasFinishes = new();
		Material AtlasFinish(Material authored)
		{
			if (_atlasFinishes.TryGetValue(authored, out var finish)) return finish;
			// In passthrough there may be no environment probe. Give the printed shell a
			// neutral diffuse floor, retaining the actual atlas rather than whitening its ink.
			finish = new Material(authored) { name = authored.name + " (arcade finish)" };
			finish.EnableKeyword("_EMISSION");
			finish.SetTexture("_EmissionMap", authored.GetTexture("_BaseMap"));
			finish.SetColor("_EmissionColor", new Color(0.32f, 0.32f, 0.32f));
			_atlasFinishes.Add(authored, finish);
			return finish;
		}

		void FixMaterials(GameObject instance)
		{
			Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				Renderer renderer = renderers[i];
				renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
				renderer.receiveShadows = false;
				renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
				renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

				Material target = MaterialFor(renderer.name);
				Material[] materials = renderer.sharedMaterials;
				if (materials.Length == 0)
				{
					renderer.sharedMaterial = target;
					continue;
				}

				for (int m = 0; m < materials.Length; m++)
					{
					var authored = materials[m];
					bool themed = target == _displayP1Mat || target == _displayP2Mat || target == _groundPlateMat;
					if (themed || authored == null || authored.shader == null ||
					    !authored.shader.name.StartsWith("Universal Render Pipeline/"))
						materials[m] = target;
					else if ((renderer.name == "Body P1" || renderer.name == "Body P2") &&
					         authored.HasProperty("_EmissionMap") && authored.GetTexture("_BaseMap") != null)
						materials[m] = AtlasFinish(authored);
				}
				renderer.sharedMaterials = materials;
			}
		}

		Material MaterialFor(string objectName)
		{
			if (objectName == "Display P1")
				return _displayP1Mat;
			if (objectName == "Display P2")
				return _displayP2Mat;
			if (objectName.StartsWith("GroundPlate"))
				return _groundPlateMat;
			if (objectName == "Ring")
				return ChromeTrim;
			if (objectName == "Buttons")
				return ButtonsPearl;
			if (objectName == "Base"
			    || objectName == "Buttons Base"
			    || objectName.StartsWith("Side Box")
			    || objectName == "Enter"
			    || objectName == "Select"
			    || objectName.StartsWith("Button "))
				return Gunmetal;
			return PearlWhite;
		}

		static Material PearlWhite
		{
			get
			{
				if (_pearlWhite == null)
				{
					_pearlWhite = CreateLitMaterial("AstroDX.CabinetPearlWhite", new Color(0.95f, 0.96f, 0.98f, 1f), false);
					if (_pearlWhite.HasProperty("_Metallic")) _pearlWhite.SetFloat("_Metallic", 0.06f);
					if (_pearlWhite.HasProperty("_Smoothness")) _pearlWhite.SetFloat("_Smoothness", 0.68f);
				}
				return _pearlWhite;
			}
		}

		static Material ButtonsPearl
		{
			get
			{
				if (_buttonsPearl == null)
				{
					_buttonsPearl = CreateLitMaterial("AstroDX.CabinetButtonsPearl", new Color(0.97f, 0.98f, 1.00f, 1f), true);
					if (_buttonsPearl.HasProperty("_Metallic")) _buttonsPearl.SetFloat("_Metallic", 0.02f);
					if (_buttonsPearl.HasProperty("_Smoothness")) _buttonsPearl.SetFloat("_Smoothness", 0.55f);
					if (_buttonsPearl.HasProperty("_EmissionColor"))
						_buttonsPearl.SetColor("_EmissionColor", new Color(0.08f, 0.08f, 0.10f, 1f));
				}
				return _buttonsPearl;
			}
		}

		static Material ChromeTrim
		{
			get
			{
				if (_chromeTrim == null)
				{
					_chromeTrim = CreateLitMaterial("AstroDX.CabinetChromeTrim", new Color(0.86f, 0.89f, 0.94f, 1f), false);
					if (_chromeTrim.HasProperty("_Metallic")) _chromeTrim.SetFloat("_Metallic", 0.38f);
					if (_chromeTrim.HasProperty("_Smoothness")) _chromeTrim.SetFloat("_Smoothness", 0.78f);
					if (_chromeTrim.HasProperty("_SpecColor")) _chromeTrim.SetColor("_SpecColor", new Color(0.90f, 0.92f, 0.96f, 1f));
				}
				return _chromeTrim;
			}
		}

		static Material Gunmetal
		{
			get
			{
				if (_gunmetal == null)
				{
					_gunmetal = CreateLitMaterial("AstroDX.CabinetGunmetal", new Color(0.11f, 0.13f, 0.17f, 1f), false);
					if (_gunmetal.HasProperty("_Metallic")) _gunmetal.SetFloat("_Metallic", 0.22f);
					if (_gunmetal.HasProperty("_Smoothness")) _gunmetal.SetFloat("_Smoothness", 0.42f);
				}
				return _gunmetal;
			}
		}

		/// <summary>Creates one lightweight lit material for the current pipeline, falling back to URP/Lit or the resource shader.</summary>
		static Material CreateLitMaterial(string materialName, Color color, bool emissive)
		{
			Shader shader = Shader.Find(UrpSimpleLitShaderName);
			if (shader == null)
				shader = Shader.Find(UrpLitShaderName);
			if (shader == null)
				shader = Shader.Find(FallbackShaderName);
			if (shader == null)
				shader = Shader.Find("Sprites/Default");

			var material = new Material(shader) { name = materialName };
			if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
			if (material.HasProperty("_Color")) material.SetColor("_Color", color);
			if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.05f);
			if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.45f);
			if (material.HasProperty("_SpecColor")) material.SetColor("_SpecColor", new Color(0.35f, 0.35f, 0.35f, 1f));
			if (emissive)
			{
				material.EnableKeyword("_EMISSION");
				if (material.HasProperty("_EmissionColor"))
					material.SetColor("_EmissionColor", Color.black);
			}
			return material;
		}

		/// <summary>Creates one unlit opaque material for screens, marquees, and reactive LEDs.</summary>
		internal static Material CreateUnlitMaterial(string materialName, Color color)
		{
			Shader shader = Shader.Find(UrpUnlitShaderName);
			if (shader == null)
				shader = Shader.Find(FallbackShaderName);
			if (shader == null)
				shader = Shader.Find("Sprites/Default");

			var material = new Material(shader) { name = materialName };
			if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
			if (material.HasProperty("_Color")) material.SetColor("_Color", color);
			return material;
		}

		/// <summary>
		///     The template scene ships no light and every other visual is unlit, so the cabinet's lit
		///     materials need a directional light. It is created once next to the cabinet's parent (never
		///     under the cabinet itself, which is yawed towards the player) and reused afterwards.
		/// </summary>
		static Light EnsureLight(Transform parent)
		{
			Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
			for (int i = 0; i < lights.Length; i++)
			{
				if (lights[i] != null && lights[i].type == LightType.Directional)
					return lights[i];
			}

			var lightObject = new GameObject("AstroDX Cabinet Light", typeof(Light));
			lightObject.transform.SetParent(parent, false);
			Light light = lightObject.GetComponent<Light>();
			light.type = LightType.Directional;
			light.color = new Color(1f, 0.98f, 0.95f);
			light.intensity = 1.15f;
			light.shadows = LightShadows.None;
			return light;
		}

		/// <summary>
		///     Blanks base/emission maps on the screen's own material slots. Runs after
		///     <see cref="FixMaterials"/> assigned a shared pipeline material per name, so this mutates the
		///     shared cabinet materials (never a per-renderer instance — instantiating materials in edit
		///     mode leaks and logs errors).
		/// </summary>
		static void BlankScreen(Transform screen)
		{
			Renderer[] renderers = screen.GetComponentsInChildren<Renderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				Material[] materials = renderers[i].sharedMaterials;
				bool changed = false;
				for (int m = 0; m < materials.Length; m++)
				{
					Material material = materials[m];
					if (material == null)
						continue;
					if (material.HasProperty("_BaseMap")) { material.SetTexture("_BaseMap", null); changed = true; }
					if (material.HasProperty("_EmissionMap")) { material.SetTexture("_EmissionMap", null); changed = true; }
					if (material.HasProperty("_BaseColor")) { material.SetColor("_BaseColor", DisplayGlassColor); changed = true; }
					if (material.HasProperty("_EmissionColor")) { material.SetColor("_EmissionColor", Color.black); changed = true; }
				}

				if (changed)
					renderers[i].sharedMaterials = materials;
			}
		}

		/// <summary>
		///     Poses the cabinet for the current board: playfield centre onto the board centre, panel
		///     yaw equal to the board yaw flipped 180° (the cabinet faces the player), scale so the
		///     model's button ring matches the board's playfield radius. Cheap enough to call per frame.
		/// </summary>
		public void Align(Transform board, float boardRadiusMetres)
		{
			if (_instance == null || board == null)
				return;

			float scale = Mathf.Max(0.05f, boardRadiusMetres) / ModelButtonRingRadius;
			AppliedScale = scale;

			// Yaw only: the cabinet stands upright while the board carries the panel tilt.
			Vector3 forward = board.forward;
			float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
			Quaternion rotation = Quaternion.Euler(0f, yaw + 180f, 0f);

			var modelCentre = new Vector3(ModelPlayfieldCentreX, ModelPlayfieldCentreY, ModelPlayfieldCentreZ);
			Vector3 position = board.position - rotation * (modelCentre * scale);

			// Push the cabinet behind the board plane so Display P1 sits just behind the board's own
			// visuals and notes (the board's forward is the panel's inward normal).
			position += board.forward * (ScreenBackOffsetModelMetres * scale);

			Transform t = _instance.transform;
			t.SetPositionAndRotation(position, rotation);
			t.localScale = Vector3.one * scale;

			// Keep the room light shining onto the cabinet's front so the lit materials always read
			// from where the player stands, whatever the head yaw is.
			if (_light != null)
			{
				Vector3 front = rotation * Vector3.forward;
				_light.transform.rotation = Quaternion.LookRotation((-front + Vector3.down * 0.7f).normalized, Vector3.up);
			}

			if (!_instance.activeSelf)
				SetVisible(true);
		}

		public void SetVisible(bool visible)
		{
			if (_instance != null)
				_instance.SetActive(visible);
			if (_rightMirror != null)
				_rightMirror.gameObject.SetActive(visible);
		}

		public void Dispose()
		{
			DestroyRightMirror();
			_buttonAnimation?.Dispose();
			_kit?.Dispose();
			DestroyObject(_instance);
			DestroyObject(_displayP1Mat);
			DestroyObject(_displayP2Mat);
			DestroyObject(_groundPlateMat);
			foreach (var finish in _atlasFinishes.Values) DestroyObject(finish);
			_atlasFinishes.Clear();
		}

		static void DestroyObject(Object target)
		{
			if (target == null)
				return;
			if (Application.isPlaying)
				Object.Destroy(target);
			else
				Object.DestroyImmediate(target);
		}
	}
}
