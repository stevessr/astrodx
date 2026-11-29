using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Worldspace UGUI interaction for both direct-touch points (fingertips) and controller aim rays
	///     with focus indicators.
	///     <para>
	///     Direct touch (<see cref="Process"/>): a tracked fingertip touches a control when it comes
	///     within <see cref="PressDepthMetres"/> of a canvas plane inside the plane's rect, and lifts
	///     when it moves further than <see cref="ReleaseDepthMetres"/> away or its owner stops being
	///     tracked. A touch click is confirmed by two contacts on the same control inside
	///     <see cref="DoubleTapSeconds"/> - the same finger twice, or two fingers once each - so a
	///     fingertip can never fire a button by merely resting on it. Controls marked
	///     <see cref="MenuInstantClick"/> (pause) act on the first contact.
	///     </para>
	///     <para>
	///     Controller ray (<see cref="ProcessRay"/>): a tracked controller ray intersects the nearest
	///     active canvas plane in front of the player within <see cref="MaxRayDistance"/>, drives hover
	///     focus (<c>pointerEnter</c>/<c>pointerExit</c>), renders a laser line + focus reticle on the
	///     panel, and clicks via trigger pull/release.
	///     </para>
	///     <para>No per-frame managed allocations: states, event data and visuals are pooled.</para>
	/// </summary>
	public sealed class MenuTouchRouter : IDisposable
	{
		/// <summary>Twelve hand joints per hand (0..23) plus the two controller bodies (24/25).</summary>
		public const int TouchPointCount = 26;
		public const int RayPointCount = 2;

		/// <summary>Default time between the two contact events that confirm a touch click.</summary>
		public const float DefaultDoubleTapSeconds = 0.50f;

		/// <summary>
		///     Touch confirmation is a double tap: two fingertip contacts on the same control within
		///     <see cref="DoubleTapSeconds"/>.
		///     <para>
		///     Both contacts may come from one finger (touch, lift, touch again) or from two fingers
		///     touching the control at nearly the same time. A single held fingertip never clicks, so a
		///     hand resting on the panel cannot fire a control. Controls marked
		///     <see cref="MenuInstantClick"/> (pause) act on contact instead.
		///     </para>
		/// </summary>
		public bool DoubleTapToClick { get; set; } = true;

		float _doubleTapSeconds = DefaultDoubleTapSeconds;

		/// <summary>
		///     Maximum seconds between the first and the second contact. The default 0.5 s matches the
		///     gesture players are told to use; values below 0.05 s are ignored.
		/// </summary>
		public float DoubleTapSeconds
		{
			get => _doubleTapSeconds;
			set => _doubleTapSeconds = Mathf.Max(0.05f, value);
		}

		/// <summary>Optional feedback hook: (pointId, isInstant).</summary>
		public Action<int, bool> TouchClickFeedback;
		public const float PressDepthMetres = 0.022f;
		public const float ReleaseDepthMetres = 0.055f;
		public const float DefaultRayLengthMetres = 2.0f;
		public const float MaxRayDistanceMetres = 4.0f;

		/// <summary>
		///     Maximum push-through behind the canvas plane (metres) that still counts as touching the
		///     panel. Because a virtual panel has no physical glass to stop a finger, poking a button
		///     naturally overshoots past <c>local.z == 0</c> before pulling back.
		/// </summary>
		public const float BackOvershootMetres = 0.040f;

		/// <summary>Touch points further than this from every panel plane are ignored entirely.</summary>
		const float MaxPlaneDistance = 0.40f;

		/// <summary>Extra in-plane slack (metres) so edge controls are not harder to touch.</summary>
		const float EdgeMarginMetres = 0.02f;

		const int TapPulseCount = TouchPointCount;
		const float ConfirmPulseSeconds = 0.16f;

		readonly Camera camera;
		readonly EventSystem eventSystem;
		readonly Canvas[] canvases;
		readonly TouchState[] points = new TouchState[TouchPointCount];
		readonly RayState[] rays = new RayState[RayPointCount];
		readonly TapPulse[] pulses = new TapPulse[TapPulseCount];
		readonly Material rayMaterial;
		Transform playBoard;
		Transform tapFeedbackRoot;
		int nextPulse;
		float now;

		/// <summary>Optional UI feedback hook: (rayId, isClick).</summary>
		public Action<int, bool> RayFeedback;

		/// <summary>
		///     Optional fresh-pose provider used for the final render pass: (rayId) -> controller aim
		///     ray in world space, or tracked=false when the controller is not tracked this frame.
		///     Menu interaction runs during Update; the visible beam is redrawn in
		///     <see cref="Application.onBeforeRender"/> with the newest pose so it matches the
		///     rendered controller model instead of trailing a frame behind.
		/// </summary>
		public Func<int, (Vector3 origin, Vector3 direction, bool tracked)> LatePose;

		public void SetPlayBoard(Transform board) => playBoard = board;

		abstract class PointerState
		{
			public PointerEventData Event;
			public GameObject Hover;
			public GameObject Press;
			public bool Armed;
			public bool Held;
			public bool Seen;
			public GameObject Visual;

			/// <summary>True while a press past the drag threshold is streaming drag events.</summary>
			public bool Dragging;

			/// <summary>True while this point is in the panel's press band (direct touch only).</summary>
			public bool Contact;

			/// <summary>Control the first tap of an unfinished double tap landed on.</summary>
			public GameObject TapTarget;

			/// <summary>Router time (<see cref="now"/>) of that first tap.</summary>
			public float TapAt;

			/// <summary>The amber ring shown while this point waits for its second tap.</summary>
			public TapPulse PendingPulse;

			/// <summary>Set after this contact has already clicked, so it can never click twice.</summary>
			public bool Latched;

			public Vector3 LastPoint;
			public bool HasLastPoint;
		}

		/// <summary>A short-lived ring drawn at the fingertip to confirm a double-tap contact.</summary>
		sealed class TapPulse
		{
			public GameObject Go;
			public SpriteRenderer Renderer;
			public float Started;
			public float Duration;
			public float StartScale;
			public float EndScale;
			public Color Color;
			public bool Active;
		}

		sealed class TouchState : PointerState
		{
			public SpriteRenderer Dot;
		}

		sealed class RayState : PointerState
		{
			public LineRenderer Line;
			public SpriteRenderer Dot;
			public SpriteRenderer Ring;
			public bool HasFiltered;
			public Vector3 FilteredOrigin;
			public Vector3 FilteredDir;
			public double LastFilterTime;
			public bool LastTriggerDown;
		}

		public MenuTouchRouter(EventSystem eventSystem, Camera camera, Canvas[] canvases, Transform visualParent)
		{
			this.camera = camera;
			this.eventSystem = eventSystem;
			this.canvases = canvases ?? throw new ArgumentNullException(nameof(canvases));
			HookBeforeRender();

			if (visualParent != null)
			{
				rayMaterial = CreateRayMaterial();
				BuildTapFeedback(visualParent);
			}

			for (int i = 0; i < points.Length; i++)
			{
				var state = new TouchState { Event = NewPointerEvent(eventSystem, 9700 + i) };
				points[i] = state;
				if (visualParent != null)
					BuildTouchVisual(state, visualParent, i);
			}

			for (int i = 0; i < rays.Length; i++)
			{
				var state = new RayState { Event = NewPointerEvent(eventSystem, 9800 + i) };
				rays[i] = state;
				if (visualParent != null)
					BuildRayVisual(state, visualParent, i);
			}
		}

		static PointerEventData NewPointerEvent(EventSystem eventSystem, int pointerId)
		{
			return new PointerEventData(eventSystem)
			{
				pointerId = pointerId,
				button = PointerEventData.InputButton.Left
			};
		}

		static Material CreateRayMaterial()
		{
			Shader shader = Resources.Load<Shader>(VisualMaterialCache.ShaderResourceName);
			if (shader == null)
				shader = Shader.Find("AstroDX/UnlitTransparent");
			if (shader == null)
				shader = Shader.Find("Sprites/Default");

			var material = new Material(shader) { name = "AstroDX.ControllerRay" };
			material.SetTexture(ShaderProperty.MainTex, TextureCache.White);
			return material;
		}

		void BuildTouchVisual(TouchState state, Transform visualParent, int index)
		{
			state.Visual = new GameObject("MenuTouch" + index);
			state.Visual.transform.SetParent(visualParent, false);
			var dot = new GameObject("Point");
			dot.transform.SetParent(state.Visual.transform, false);
			state.Dot = dot.AddComponent<SpriteRenderer>();
			state.Dot.sprite = ProceduralArt.Get(ProceduralArt.Shape.Circle);
			if (rayMaterial != null)
				state.Dot.sharedMaterial = rayMaterial;
			state.Dot.sortingOrder = 1001;
			state.Dot.transform.localScale = Vector3.one * 0.014f;

			state.Visual.SetActive(false);
		}

		/// <summary>
		///     Builds the pooled fingertip rings shown by a double-tap gesture. The pool is shared by every
		///     touch point, so two fingertips and fast repeats never allocate a GameObject at runtime.
		/// </summary>
		void BuildTapFeedback(Transform visualParent)
		{
			var root = new GameObject("MenuTapFeedback");
			root.transform.SetParent(visualParent, false);
			tapFeedbackRoot = root.transform;

			for (int i = 0; i < pulses.Length; i++)
			{
				var pulseGo = new GameObject("Pulse" + i);
				pulseGo.transform.SetParent(tapFeedbackRoot, false);
				var renderer = pulseGo.AddComponent<SpriteRenderer>();
				renderer.sprite = ProceduralArt.Get(ProceduralArt.Shape.RingThin);
				if (rayMaterial != null)
					renderer.sharedMaterial = rayMaterial;
				renderer.sortingOrder = 1004;
				renderer.enabled = false;
				pulseGo.SetActive(false);
				pulses[i] = new TapPulse { Go = pulseGo, Renderer = renderer };
			}
		}

		/// <summary>Test hook: number of currently visible tap-confirmation rings.</summary>
		internal int ActiveTapPulseCount
		{
			get
			{
				int count = 0;
				for (int i = 0; i < pulses.Length; i++)
					if (pulses[i] != null && pulses[i].Active) count++;
				return count;
			}
		}

		/// <summary>Test hook: confirmation roots created under the visual parent.</summary>
		internal Transform TapFeedbackRoot => tapFeedbackRoot;

		void BuildRayVisual(RayState state, Transform visualParent, int index)
		{
			state.Visual = new GameObject("MenuRay" + index);
			state.Visual.transform.SetParent(visualParent, false);

			var lineGo = new GameObject("Beam");
			lineGo.transform.SetParent(state.Visual.transform, false);
			var line = lineGo.AddComponent<LineRenderer>();
			line.useWorldSpace = true;
			line.positionCount = 2;
			line.startWidth = 0.0035f;
			line.endWidth = 0.0015f;
			line.numCapVertices = 2;
			line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			line.receiveShadows = false;
			line.sharedMaterial = rayMaterial;
			state.Line = line;

			var dotGo = new GameObject("FocusDot");
			dotGo.transform.SetParent(state.Visual.transform, false);
			state.Dot = dotGo.AddComponent<SpriteRenderer>();
			state.Dot.sprite = ProceduralArt.Get(ProceduralArt.Shape.Circle);
			if (rayMaterial != null)
				state.Dot.sharedMaterial = rayMaterial;
			state.Dot.sortingOrder = 1002;
			state.Dot.transform.localScale = Vector3.one * 0.012f;

			var ringGo = new GameObject("FocusRing");
			ringGo.transform.SetParent(state.Visual.transform, false);
			state.Ring = ringGo.AddComponent<SpriteRenderer>();
			state.Ring.sprite = ProceduralArt.Get(ProceduralArt.Shape.Ring);
			if (rayMaterial != null)
				state.Ring.sharedMaterial = rayMaterial;
			state.Ring.sortingOrder = 1002;
			state.Ring.transform.localScale = Vector3.one * 0.024f;

			state.Visual.SetActive(false);
		}

		public void BeginFrame()
		{
			for (int i = 0; i < points.Length; i++)
				points[i].Seen = false;
			for (int i = 0; i < rays.Length; i++)
				rays[i].Seen = false;
		}

		public void EndFrame()
		{
			for (int i = 0; i < points.Length; i++)
				if (!points[i].Seen)
					Cancel(points[i]);
			for (int i = 0; i < rays.Length; i++)
				if (!rays[i].Seen)
					Cancel(rays[i]);
		}

		/// <summary>
		///     Processes one direct-touch point for this frame. <paramref name="worldPoint"/> is the
		///     tracked world position of a fingertip; <paramref name="tracked"/> false cancels any press
		///     without a click.
		/// </summary>
		public void Process(int pointId, Vector3 worldPoint, bool tracked)
		{
			if ((uint)pointId >= points.Length)
				throw new ArgumentOutOfRangeException(nameof(pointId));

			TouchState state = points[pointId];
			state.Seen = true;

			if (!tracked || !Finite(worldPoint))
			{
				Cancel(state);
				return;
			}

			bool hit = Raycast(worldPoint, out RaycastResult result, out float depth, out bool inPlane, out bool playerSide);
			GameObject target = hit ? result.gameObject : null;
			UpdateHover(state, target, hit, in result);

			// Contact exists while the point is within the press band in front of the panel (or, once
			// held, within the wider release band) or within the small mid-air push-through tolerance
			// behind the plane, while still horizontally inside the panel rect.
			float frontBand = state.Held ? ReleaseDepthMetres : PressDepthMetres;
			bool contact = inPlane && (playerSide ? depth <= frontBand : depth <= BackOvershootMetres);
			// A streaming drag outlives the narrow press band (the finger lifts as it drags), but a
			// point past the release band is a lift: close the drag there instead of holding it.
			bool dragging = state.Dragging;
			if (dragging) contact = inPlane && depth <= ReleaseDepthMetres;

			// A double tap counts contacts, not held time: the first touch arms the control and only a
			// second touch that starts after the finger lifted can confirm it. A resting finger therefore
			// never clicks, however long it stays in the band.
			bool pressed = contact && !state.Contact;
			state.Contact = contact;

			GameObject clickTarget = target != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(target) : null;
			// Drag-only controls (the pause layout editor) have no click handler on the page; treat
			// the drag handler as the interaction target so presses and drags reach them.
			GameObject dragTarget = target != null ? ExecuteEvents.GetEventHandler<IDragHandler>(target) : null;
			GameObject touchTarget = clickTarget != null ? clickTarget : dragTarget;
			bool selectable = touchTarget != null && CanSelect(touchTarget);

			if (!contact)
			{
				state.Latched = false;
				// Pushing completely past the back of the panel cancels without clicking and disarms
				// until the finger returns to the front side or leaves the panel rect.
				if (!inPlane || playerSide)
				{
					ReleaseAndMaybeClick(state, clickTarget);
					state.Armed = true;
				}
				else
				{
					ReleaseWithoutClick(state);
					state.Armed = false;
				}
			}
			else if (selectable && MenuInstantClick.IsInstant(clickTarget) && !Draggable(clickTarget))
			{
				// Pause-style controls answer on contact: no double tap, no release requirement. The
				// latch keeps one touch to one click; it clears when the finger leaves the control. A
				// draggable control (the layout editor's pause preview) is dragged instead.
				if (!state.Latched)
				{
					state.Latched = true;
					ClickNow(state, clickTarget);
					TouchClickFeedback?.Invoke(pointId, true);
				}
			}
			else if (selectable && Draggable(touchTarget))
			{
				// Drag-capable controls (the pause layout editor, the search field) press like desktop
				// pointers so contact-dragging and keyboard focus work without waiting for a second tap.
				state.Armed = true;
				if (!state.Held && playerSide)
					BeginPress(state, target, touchTarget, in result);
			}
			else if (selectable && DoubleTapToClick)
			{
				state.Armed = true;
				if (pressed)
				{
					Vector3 point = FeedbackPoint(worldPoint, hit, in result);
					if (TryConfirmDoubleTap(state, pointId, clickTarget, point))
						TouchClickFeedback?.Invoke(pointId, false);
					else
					{
						state.TapTarget = clickTarget;
						state.TapAt = now;
						state.PendingPulse = ShowTapPulse(point, confirm: false);
					}
				}
			}
			else if (selectable && !DoubleTapToClick)
			{
				// A single-tap menu (desktop-style release click) still works when the double tap is off.
				state.Armed = true;
				if (!state.Held && playerSide)
					BeginPress(state, target, clickTarget, in result);
			}
			else
			{
				// Contact without a selectable control (a gap, a disabled button or a hidden panel)
				// must not fire later; the latch stays until the finger actually lifts.
				state.Armed = false;
			}

			UpdateDrag(state);
			DrawTouch(state, worldPoint, inPlane, hit, result, depth, clickTarget != null && CanSelect(clickTarget));
		}

		/// <summary>
		///     Processes one controller aim ray for this frame: updates panel focus/hover, clicks the
		///     focused control on trigger release, and draws the ray beam + focus reticle.
		/// </summary>
		public void ProcessRay(int rayId, Vector3 origin, Vector3 direction, bool triggerDown, bool tracked)
		{
			if ((uint)rayId >= rays.Length)
				throw new ArgumentOutOfRangeException(nameof(rayId));

			RayState state = rays[rayId];
			state.Seen = true;

			if (!tracked || !Finite(origin) || !Finite(direction) || direction.sqrMagnitude < 1e-6f)
			{
				Cancel(state);
				return;
			}

			Vector3 rawDir = direction.normalized;
			FilterRay(state, origin, rawDir, out Vector3 smoothOrigin, out Vector3 dir);
			state.LastTriggerDown = triggerDown;
			bool hitPanel = RaycastRay(
				smoothOrigin, dir, out bool hitGraphic, out RaycastResult result, out Vector3 hitPoint, out Transform hitPlane, out bool hitBoard);
			GameObject target = hitGraphic ? result.gameObject : null;
			bool hoverChanged = state.Hover != target;
			UpdateHover(state, target, hitGraphic, in result);

			GameObject clickTarget = target != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(target) : null;
			bool selectable = clickTarget != null && CanSelect(clickTarget);
			if (hoverChanged && selectable)
				RayFeedback?.Invoke(rayId, false);

			if (!triggerDown)
			{
				if (ReleaseAndMaybeClick(state, clickTarget))
					RayFeedback?.Invoke(rayId, true);
				state.Armed = true;
			}
			else if (!state.Held && state.Armed && selectable)
			{
				BeginPress(state, target, clickTarget, in result);
			}

			UpdateDrag(state);
			DrawRay(state, smoothOrigin, dir, hitPanel, hitPoint, hitPlane, selectable, hitBoard, triggerDown);
		}

		/// <summary>
		///     Light jitter filter: joints the beam to the newest pose each frame (origin snaps
		///     immediately, so the beam never lags the hand), and smooths only the direction with a
		///     critically-damped spring whose strength scales with angular velocity — fast flicks land
		///     on target at once while resting hands stop the dot from swimming.
		/// </summary>
		static void FilterRay(RayState state, Vector3 origin, Vector3 dir, out Vector3 smoothOrigin, out Vector3 smoothDir)
		{
			double now = Time.realtimeSinceStartupAsDouble;
			float dt = state.HasFiltered ? Mathf.Clamp((float)(now - state.LastFilterTime), 0f, 0.05f) : 0f;
			state.LastFilterTime = now;

			float angle = state.HasFiltered ? Vector3.Angle(state.FilteredDir, dir) : 0f;

			// Snap on big jumps (recenter, tracking re-acquisition) and after any pause in updates.
			if (!state.HasFiltered || dt <= 1e-4f || angle >= 12f || (state.FilteredOrigin - origin).sqrMagnitude >= 0.0144f)
			{
				smoothOrigin = origin;
				smoothDir = dir;
			}
			else
			{
				smoothOrigin = origin;

				// Angular velocity (deg/s) selects the response: slow drift smooths hard, fast
				// flicks track almost 1:1 so the reticle keeps up with the hand.
				float angularSpeed = dt > 0f ? angle / dt : 0f;
				float blend = Mathf.Clamp01(angularSpeed / 240f);
				float speed = Mathf.Lerp(26f, 120f, blend);
				float alpha = 1f - Mathf.Exp(-dt * speed);
				smoothDir = Vector3.Slerp(state.FilteredDir, dir, alpha).normalized;
				if (smoothDir.sqrMagnitude < 1e-6f)
					smoothDir = dir;
			}

			state.FilteredOrigin = smoothOrigin;
			state.FilteredDir = smoothDir;
			state.HasFiltered = true;
		}

		void UpdateHover(PointerState state, GameObject target, bool hit, in RaycastResult result)
		{
			var data = state.Event;
			if (hit)
			{
				data.pointerCurrentRaycast = result;
				data.position = camera.WorldToScreenPoint(result.worldPosition, Camera.MonoOrStereoscopicEye.Mono);
			}
			else if (state.Dragging)
			{
				// Off-graphic drags keep the last projected screen point so the drag continues.
				data.pointerCurrentRaycast = default;
			}

			if (state.Hover != target)
			{
				if (state.Hover != null)
					ExecuteEvents.ExecuteHierarchy(state.Hover, data, ExecuteEvents.pointerExitHandler);
				state.Hover = target;
				data.pointerEnter = target;
				if (target != null)
					ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerEnterHandler);
			}

			if (state.Press != null && !CanSelect(state.Press))
			{
				ReleaseWithoutClick(state);
				state.Armed = false;
			}
		}

		static void BeginPress(PointerState state, GameObject target, GameObject clickTarget, in RaycastResult result)
		{
			var data = state.Event;
			state.Press = clickTarget;
			data.pressPosition = data.position;
			data.pointerPressRaycast = result;
			data.pointerPress = clickTarget;
			data.rawPointerPress = target;
			data.eligibleForClick = true;
			// Drag-capable controls (the pause layout editor) start tracking a potential drag here.
			data.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(clickTarget);
			data.dragging = false;
			if (data.pointerDrag != null)
				ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.initializePotentialDrag);
			ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerDownHandler);
			state.Held = true;
		}

		/// <summary>
		///     Streams drag events to the pressed control once the pointer moves past the drag threshold
		///     while held. Touch points only get here for controls that implement IDragHandler, so
		///     double-tap buttons are untouched; controller rays press everything, as before.
		/// </summary>
		void UpdateDrag(PointerState state)
		{
			var data = state.Event;
			if (!state.Held || data.pointerDrag == null)
				return;

			if (!state.Dragging && (data.pressPosition - data.position).sqrMagnitude >=
				DragThresholdSquared(this.eventSystem))
			{
				state.Dragging = true;
				data.dragging = true;
				ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.beginDragHandler);
			}

			if (state.Dragging)
				ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler);
		}

		static float DragThresholdSquared(EventSystem eventSystem) =>
			eventSystem != null ? eventSystem.pixelDragThreshold * eventSystem.pixelDragThreshold : 100f;

		static bool ReleaseAndMaybeClick(PointerState state, GameObject clickTarget)
		{
			if (!state.Held || state.Press == null)
				return false;

			GameObject pressed = state.Press;
			var data = state.Event;
			bool click = pressed == clickTarget && CanSelect(pressed);
			ReleaseWithoutClick(state);
			if (click)
			{
				data.eligibleForClick = true;
				ExecuteEvents.Execute(pressed, data, ExecuteEvents.pointerClickHandler);
				data.eligibleForClick = false;
			}
			// uGUI order: pointer up, click, then end drag — a drag that survived to the release still
			// gets its final OnEndDrag thread (the pause editor saves there). Run it even when the click
			// itself ended the drag, so every release closes the drag cleanly.
			if (state.Dragging && data.pointerDrag != null)
				ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler);
			state.Dragging = false;
			data.dragging = false;
			data.pointerDrag = null;
			return click;
		}

		/// <summary>
		///     Projects <paramref name="worldPoint"/> onto every canvas plane and returns the front-most
		///     graphic under the projected point.
		/// </summary>
		bool Raycast(Vector3 worldPoint, out RaycastResult result, out float depth, out bool inPlane, out bool playerSide)
		{
			result = default;
			depth = float.PositiveInfinity;
			inPlane = false;
			playerSide = true;
			bool found = false;
			int bestOrder = int.MinValue;
			int bestGraphicDepth = int.MinValue;
			float bestPlane = float.PositiveInfinity;

			for (int canvasIndex = 0; canvasIndex < canvases.Length; canvasIndex++)
			{
				Canvas canvas = canvases[canvasIndex];
				if (canvas == null || !canvas.isActiveAndEnabled)
					continue;

				var rectTransform = (RectTransform)canvas.transform;
				Vector3 local = canvas.transform.InverseTransformPoint(worldPoint);
				float scale = canvas.transform.lossyScale.z;
				if (scale <= 0f)
					continue;

				float planeDepth = Mathf.Abs(local.z) * scale;
				if (planeDepth > MaxPlaneDistance)
					continue;

				if (!IsInsideCanvasRect(rectTransform, local, scale))
					continue;

				// The contact band uses the nearest panel the point hovers over, even when that panel
				// has no graphic under the point (e.g. a gap between buttons).
				if (planeDepth < depth)
				{
					depth = planeDepth;
					inPlane = true;
					playerSide = local.z <= 0f;
				}

				if (local.z > BackOvershootMetres / Mathf.Max(scale, 0.000001f))
					continue;

				Vector3 planeWorld = canvas.transform.TransformPoint(local.x, local.y, 0f);
				if (!TryPickGraphicInCanvas(canvas, planeWorld, planeDepth, out RaycastResult candidate))
					continue;

				int order = canvas.sortingOrder;
				if (found && (planeDepth > bestPlane + 0.0001f ||
				              (Mathf.Abs(planeDepth - bestPlane) < 0.0001f &&
				               (order < bestOrder || (order == bestOrder && candidate.depth <= bestGraphicDepth)))))
					continue;

				found = true;
				result = candidate;
				bestPlane = planeDepth;
				bestOrder = order;
				bestGraphicDepth = candidate.depth;
			}

			return found;
		}

		bool RaycastRay(
			Vector3 origin,
			Vector3 direction,
			out bool hitGraphic,
			out RaycastResult result,
			out Vector3 hitPoint,
			out Transform hitPlane,
			out bool hitBoard)
		{
			hitGraphic = false;
			result = default;
			hitPoint = default;
			hitPlane = null;
			hitBoard = false;

			float bestDistance = MaxRayDistanceMetres;
			int bestOrder = int.MinValue;

			for (int canvasIndex = 0; canvasIndex < canvases.Length; canvasIndex++)
			{
				Canvas canvas = canvases[canvasIndex];
				if (canvas == null || !canvas.isActiveAndEnabled)
					continue;

				Transform ct = canvas.transform;
				Vector3 planeNormal = ct.forward;
				float denom = Vector3.Dot(direction, planeNormal);
				if (denom <= 0.001f)
					continue;

				float signedDist = Vector3.Dot(origin - ct.position, planeNormal);
				if (signedDist > 0f)
					continue;

				float t = -signedDist / denom;
				if (t < 0f || t > bestDistance)
					continue;

				Vector3 planeWorld = origin + direction * t;
				Vector3 local = ct.InverseTransformPoint(planeWorld);
				float scale = ct.lossyScale.z;
				if (scale <= 0f || !IsInsideCanvasRect((RectTransform)ct, local, scale))
					continue;

				int order = canvas.sortingOrder;
				if (hitPlane != null && Mathf.Abs(t - bestDistance) < 0.0001f && order < bestOrder)
					continue;

				bestDistance = t;
				bestOrder = order;
				hitPoint = planeWorld;
				hitPlane = ct;
				hitGraphic = TryPickGraphicInCanvas(canvas, planeWorld, t, out result);
			}

			if (hitPlane != null)
				return true;

			if (playBoard != null && playBoard.gameObject.activeInHierarchy &&
			    XrControllerTouchSource.TryIntersectPlayBoard(origin, direction, playBoard, bestDistance, 1.25f, out Vector3 boardWorld, out _))
			{
				hitPoint = boardWorld;
				hitPlane = playBoard;
				hitBoard = true;
				return true;
			}

			return false;
		}

		static bool IsInsideCanvasRect(RectTransform rectTransform, Vector3 local, float scaleZ)
		{
			float margin = EdgeMarginMetres / Mathf.Max(scaleZ, 0.000001f);
			Rect rect = rectTransform.rect;
			return local.x >= rect.xMin - margin && local.x <= rect.xMax + margin &&
			       local.y >= rect.yMin - margin && local.y <= rect.yMax + margin;
		}

		bool TryPickGraphicInCanvas(Canvas canvas, Vector3 planeWorld, float planeDistance, out RaycastResult result)
		{
			result = default;
			var graphics = GraphicRegistry.GetGraphicsForCanvas(canvas);
			if (graphics == null)
				return false;

			var rectTransform = (RectTransform)canvas.transform;
			Vector2 screen = camera.WorldToScreenPoint(planeWorld, Camera.MonoOrStereoscopicEye.Mono);
			bool found = false;
			int bestDepth = int.MinValue;

			for (int i = 0; i < graphics.Count; i++)
			{
				Graphic graphic = graphics[i];
				if (graphic == null || !graphic.IsActive() || !graphic.raycastTarget || graphic.depth < 0 ||
				    graphic.canvasRenderer.cull)
					continue;

				RectTransform graphicRect = graphic.rectTransform;
				Vector3 graphicLocal = graphicRect.InverseTransformPoint(planeWorld);
				if (!graphicRect.rect.Contains(new Vector2(graphicLocal.x, graphicLocal.y)))
					continue;

				// Graphic.Raycast applies CanvasGroup, Mask and RectMask2D filters.
				if (!graphic.Raycast(screen, camera))
					continue;

				if (found && graphic.depth <= bestDepth)
					continue;

				found = true;
				bestDepth = graphic.depth;
				result = new RaycastResult
				{
					gameObject = graphic.gameObject,
					distance = planeDistance,
					worldPosition = planeWorld,
					worldNormal = rectTransform.forward,
					depth = graphic.depth,
					sortingOrder = canvas.sortingOrder,
					sortingLayer = canvas.sortingLayerID
				};
			}

			return found;
		}

		static bool CanSelect(GameObject target)
		{
			if (target == null || !target.activeInHierarchy)
				return false;
			var selectable = target.GetComponent<Selectable>();
			return selectable == null || (selectable.IsActive() && selectable.IsInteractable());
		}

		/// <summary>True when <paramref name="target"/> or an ancestor handles drags (the layout editor).</summary>
		static bool Draggable(GameObject target) =>
			target != null && ExecuteEvents.GetEventHandler<IDragHandler>(target) != null;

		static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

		bool _beforeRenderHooked;

		void HookBeforeRender()
		{
			if (_beforeRenderHooked)
				return;
			Application.onBeforeRender += OnBeforeRender;
			_beforeRenderHooked = true;
		}

		void UnhookBeforeRender()
		{
			if (!_beforeRenderHooked)
				return;
			Application.onBeforeRender -= OnBeforeRender;
			_beforeRenderHooked = false;
		}

		void OnBeforeRender()
		{
			LatePoseRefresh();
		}

		static void ReleaseWithoutClick(PointerState state)
		{
			if (state.Press != null)
				ExecuteEvents.Execute(state.Press, state.Event, ExecuteEvents.pointerUpHandler);
			state.Press = null;
			state.Event.pointerPress = null;
			state.Event.rawPointerPress = null;
			state.Event.eligibleForClick = false;
			state.Held = false;
		}

		/// <summary>
		///     Advances router time, which drives the double-tap window and the fingertip pulse rings.
		///     Called once per frame by the application with the frame delta.
		/// </summary>
		public void Tick(float deltaTime)
		{
			if (deltaTime > 0f)
				now += deltaTime;

			ExpireTapCandidates();
			UpdateTapPulses();
		}

		void ExpireTapCandidates()
		{
			for (int i = 0; i < points.Length; i++)
			{
				TouchState state = points[i];
				if (state.TapTarget != null && now - state.TapAt > DoubleTapSeconds)
				{
					state.TapTarget = null;
					state.TapAt = 0f;
					HideTapPulse(state.PendingPulse);
					state.PendingPulse = null;
				}
			}
		}

		/// <summary>
		///     Confirms a double tap when a new contact lands on <paramref name="clickTarget"/> and an
		///     earlier contact on that same control is still inside the window. The earlier contact can
		///     belong to this same finger (its first tap lifted) or to another fingertip (two fingers
		///     poking the same control). Returns false when this contact is the first tap.
		/// </summary>
		bool TryConfirmDoubleTap(TouchState state, int pointId, GameObject clickTarget, Vector3 point)
		{
			if (!DoubleTapToClick || clickTarget == null)
				return false;

			for (int i = 0; i < points.Length; i++)
			{
				TouchState candidate = points[i];
				if (candidate.TapTarget != clickTarget)
					continue;
				float age = now - candidate.TapAt;
				if (age < 0f || age > DoubleTapSeconds)
					continue;

				// Two different points may confirm each other only when both are deliberate touch
				// points (fingertips or controller bodies). The broad hand-contact source also emits
				// palm, wrist and finger-root joints; letting those pair with a fingertip would turn a
				// single palm touch into an instant double tap.
				if (i != pointId && (!IsTapCapablePoint(i) || !IsTapCapablePoint(pointId)))
					continue;

				ClearTapCandidates(clickTarget);
				state.Latched = true;
				ClickNow(state, clickTarget);
				ShowTapPulse(point, confirm: true);
				return true;
			}

			return false;
		}

		/// <summary>
		///     Menu ids that represent an intentional touch point: the five fingertips of each hand
		///     (0..4 and 12..16) and the two controller bodies (24/25).
		/// </summary>
		static bool IsTapCapablePoint(int pointId) =>
			pointId < 5 || (pointId >= 12 && pointId < 17) || pointId == 24 || pointId == 25;

		void ClearTapCandidates(GameObject clickTarget)
		{
			for (int i = 0; i < points.Length; i++)
			{
				TouchState state = points[i];
				if (state.TapTarget != clickTarget)
					continue;
				state.TapTarget = null;
				state.TapAt = 0f;
				HideTapPulse(state.PendingPulse);
				state.PendingPulse = null;
			}
		}

		Vector3 FeedbackPoint(Vector3 worldPoint, bool hit, in RaycastResult result)
		{
			Vector3 point = hit && Finite(result.worldPosition) ? result.worldPosition : worldPoint;
			return point - camera.transform.forward * 0.006f;
		}

		/// <summary>
		///     Shows one pooled fingertip ring: a thin amber ring while the first tap waits for its
		///     partner, and a brighter cyan burst when the second tap confirms. Reusing the pool keeps the
		///     gesture free of per-frame allocations.
		/// </summary>
		TapPulse ShowTapPulse(Vector3 position, bool confirm)
		{
			if (tapFeedbackRoot == null)
				return null;

			TapPulse pulse = null;
			for (int i = 0; i < pulses.Length; i++)
			{
				if (pulses[i].Active)
					continue;
				pulse = pulses[i];
				break;
			}

			if (pulse == null)
			{
				pulse = pulses[nextPulse];
				nextPulse = (nextPulse + 1) % pulses.Length;
				// The recycled slot may still be the pending ring of another fingertip; drop that
				// owner so it cannot hide the slot once it is reused for a different tap.
				for (int i = 0; i < points.Length; i++)
					if (points[i].PendingPulse == pulse)
						points[i].PendingPulse = null;
			}

			pulse.Active = true;
			pulse.Go.SetActive(true);
			pulse.Renderer.enabled = true;
			pulse.Renderer.sprite = ProceduralArt.Get(confirm ? ProceduralArt.Shape.Ring : ProceduralArt.Shape.RingThin);
			pulse.Renderer.sortingOrder = confirm ? 1006 : 1004;
			pulse.Started = now;
			pulse.Duration = confirm ? ConfirmPulseSeconds : Mathf.Max(0.12f, DoubleTapSeconds);
			pulse.StartScale = confirm ? 0.014f : 0.010f;
			pulse.EndScale = confirm ? 0.050f : 0.038f;
			pulse.Color = confirm ? new Color(0.35f, 0.95f, 1f, 1f) : new Color(1f, 0.82f, 0.28f, 1f);
			pulse.Go.transform.SetPositionAndRotation(position, camera.transform.rotation);
			ApplyTapPulse(pulse, 0f);
			return pulse;
		}

		void HideTapPulse(TapPulse pulse)
		{
			if (pulse == null)
				return;
			pulse.Active = false;
			pulse.Renderer.enabled = false;
			pulse.Go.SetActive(false);
		}

		void UpdateTapPulses()
		{
			for (int i = 0; i < pulses.Length; i++)
			{
				TapPulse pulse = pulses[i];
				if (pulse == null || !pulse.Active)
					continue;

				float t = pulse.Duration > 0f ? (now - pulse.Started) / pulse.Duration : 1f;
				if (t >= 1f)
				{
					pulse.Active = false;
					pulse.Renderer.enabled = false;
					pulse.Go.SetActive(false);
					continue;
				}

				ApplyTapPulse(pulse, t);
			}
		}

		void ApplyTapPulse(TapPulse pulse, float t)
		{
			t = Mathf.Clamp01(t);
			float ease = 1f - Mathf.Pow(1f - t, 3f);
			float scale = Mathf.Lerp(pulse.StartScale, pulse.EndScale, ease);
			float alpha = Mathf.Pow(1f - t, 1.6f) * 0.95f;
			pulse.Renderer.color = new Color(pulse.Color.r, pulse.Color.g, pulse.Color.b, alpha);
			pulse.Go.transform.localScale = Vector3.one * scale;
			pulse.Go.transform.rotation = camera.transform.rotation;
		}

		/// <summary>Fires a click without the press/release pair (instant controls and double taps).</summary>
		static void ClickNow(PointerState state, GameObject target)
		{
			if (target == null || !CanSelect(target))
				return;

			var data = state.Event;
			data.eligibleForClick = true;
			ExecuteEvents.Execute(target, data, ExecuteEvents.pointerClickHandler);
			data.eligibleForClick = false;
		}

		void DrawTouch(TouchState state, Vector3 worldPoint, bool inPlane, bool hit, RaycastResult result, float depth,
		               bool selectable)
		{
			Vector3 point = hit ? result.worldPosition : worldPoint;
			if (Finite(point))
			{
				state.LastPoint = point - camera.transform.forward * 0.005f;
				state.HasLastPoint = true;
			}

			if (state.Visual == null)
				return;

			bool visible = depth <= MaxPlaneDistance && Finite(worldPoint);
			state.Visual.SetActive(visible);
			if (!visible)
				return;

			bool waitingForSecondTap = state.Contact && state.TapTarget != null &&
				now - state.TapAt <= DoubleTapSeconds;
			Color color = waitingForSecondTap
				? new Color(1f, 0.82f, 0.28f, 1f)
				: state.Held ? new Color(1f, 0.8f, 0.25f, 1f)
				: selectable ? new Color(0.35f, 0.95f, 1f, 0.95f) : new Color(0.8f, 0.85f, 1f, 0.6f);
			state.Dot.color = color;
			state.Dot.enabled = hit || inPlane;
			state.Dot.transform.position = state.LastPoint;
			state.Dot.transform.rotation = camera.transform.rotation;
		}

		static void DrawRay(
			RayState state,
			Vector3 origin,
			Vector3 direction,
			bool hitSurface,
			Vector3 hitPoint,
			Transform hitPlane,
			bool selectable,
			bool hitBoard,
			bool triggerDown)
		{
			if (state.Visual == null)
				return;

			state.Visual.SetActive(true);

			Vector3 endPoint = hitSurface ? hitPoint : origin + direction * DefaultRayLengthMetres;
			state.Line.SetPosition(0, origin);
			state.Line.SetPosition(1, endPoint);

			bool activeHighlight = state.Held || (hitBoard && triggerDown);
			bool focusHighlight = selectable || hitBoard;

			Color beamStart;
			Color beamEnd;
			if (activeHighlight)
			{
				beamStart = new Color(1f, 0.82f, 0.25f, 0.95f);
				beamEnd = beamStart;
			}
			else if (focusHighlight)
			{
				beamStart = new Color(0.35f, 0.95f, 1f, 0.92f);
				beamEnd = beamStart;
			}
			else if (hitSurface)
			{
				beamStart = new Color(0.8f, 0.88f, 1f, 0.55f);
				beamEnd = new Color(0.8f, 0.88f, 1f, 0.72f);
			}
			else
			{
				beamStart = new Color(0.75f, 0.85f, 1f, 0.35f);
				beamEnd = new Color(0.75f, 0.85f, 1f, 0.0f);
			}

			state.Line.startColor = beamStart;
			state.Line.endColor = beamEnd;

			state.Dot.enabled = hitSurface;
			state.Ring.enabled = hitSurface && (focusHighlight || activeHighlight);
			if (hitSurface && hitPlane != null)
			{
				Vector3 reticlePos = hitPoint - hitPlane.forward * (hitBoard ? 0.008f : 0.004f);
				Quaternion reticleRot = hitPlane.rotation;

				Color reticleColor = activeHighlight
					? new Color(1f, 0.82f, 0.25f, 1f)
					: focusHighlight ? new Color(0.35f, 0.95f, 1f, 1f) : new Color(0.82f, 0.88f, 1f, 0.75f);

				state.Dot.color = reticleColor;
				state.Dot.transform.SetPositionAndRotation(reticlePos, reticleRot);
				state.Dot.transform.localScale = Vector3.one * (focusHighlight || activeHighlight ? 0.014f : 0.009f);

				if (state.Ring.enabled)
				{
					state.Ring.color = reticleColor;
					state.Ring.transform.SetPositionAndRotation(reticlePos, reticleRot);
					state.Ring.transform.localScale = Vector3.one * (activeHighlight ? 0.022f : 0.028f);
				}
			}
		}

		void Cancel(PointerState state)
		{
			ReleaseWithoutClick(state);
			// Tracking loss or a hidden panel ends the gesture: a half-finished double tap must not be
			// completed by a hand that reappears later. A normal lift keeps the candidate alive.
			state.Contact = false;
			state.TapTarget = null;
			state.TapAt = 0f;
			state.Latched = false;
			HideTapPulse(state.PendingPulse);
			state.PendingPulse = null;
			// Tracking loss or panel disable ends a drag without events: the marker keeps the last
			// dragged position, and the next press starts a fresh one.
			state.Dragging = false;
			state.Event.dragging = false;
			state.Event.pointerDrag = null;
			if (state.Hover != null)
				ExecuteEvents.ExecuteHierarchy(state.Hover, state.Event, ExecuteEvents.pointerExitHandler);
			state.Hover = null;
			state.Event.pointerEnter = null;
			state.Armed = false;
			state.Held = false;
			if (state is RayState rayState)
				rayState.HasFiltered = false;
			if (state.Visual != null)
				state.Visual.SetActive(false);
		}


		/// <summary>
		///     Redraws every controller beam with the freshest pose available, right before the frame
		///     is rendered. The headset re-poses controller models in <c>Application.onBeforeRender</c>;
		///     without this hook the beams kept the Update-time pose and visibly trailed the models.
		///     Purely cosmetic: hover/press/click state is decided in <see cref="ProcessRay"/> and the
		///     hit test is re-run here only to place the reticle on the right spot.
		/// </summary>
		public void LatePoseRefresh()
		{
			if (LatePose == null)
				return;

			for (int i = 0; i < rays.Length; i++)
			{
				RayState state = rays[i];
				if (state.Visual == null || !state.Visual.activeSelf)
					continue;

				(Vector3 origin, Vector3 direction, bool tracked) = LatePose(i);
				if (!tracked || !Finite(origin) || !Finite(direction) || direction.sqrMagnitude < 1e-6f)
					continue;

				Vector3 dir = direction.normalized;
				bool hitPanel = RaycastRay(
					origin, dir, out bool hitGraphic, out RaycastResult result, out Vector3 hitPoint, out Transform hitPlane, out bool hitBoard);
				DrawRay(state, origin, dir, hitPanel, hitPoint, hitPlane,
					hitGraphic && CanSelect(result.gameObject), hitBoard, state.LastTriggerDown);
			}
		}
		public void CancelAll()
		{
			for (int i = 0; i < points.Length; i++)
				Cancel(points[i]);
			for (int i = 0; i < rays.Length; i++)
				Cancel(rays[i]);
		}

		public void Dispose()
		{
			UnhookBeforeRender();
			CancelAll();
			for (int i = 0; i < points.Length; i++)
				if (points[i].Visual != null)
					DestroyObject(points[i].Visual);
			for (int i = 0; i < rays.Length; i++)
				if (rays[i].Visual != null)
					DestroyObject(rays[i].Visual);
			if (tapFeedbackRoot != null)
				DestroyObject(tapFeedbackRoot.gameObject);
			if (rayMaterial != null)
				DestroyObject(rayMaterial);
		}

		static void DestroyObject(UnityEngine.Object target)
		{
			if (target == null)
				return;
			if (Application.isPlaying)
				UnityEngine.Object.Destroy(target);
			else
				UnityEngine.Object.DestroyImmediate(target);
		}
	}
}
