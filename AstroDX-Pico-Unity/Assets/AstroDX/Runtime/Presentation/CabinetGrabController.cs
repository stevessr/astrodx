using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Lets the player reposition the entire cabinet (<c>board</c>, which drives
	///     <see cref="CabinetVisual"/>, <see cref="MenuUi"/>, and <see cref="HudUi"/>) two ways, both
	///     disabled during active song playback (a grabbed handle must never steal a hand mid-chart):
	///     <list type="bullet">
	///         <item>
	///             <b>Move handles</b> — physical handles rendered on the cabinet's front and four sides
	///             (<see cref="CabinetHandleRig"/>). A controller Grip or hand pinch inside a handle's
	///             grab volume moves the cabinet with the hand; sweeping moves it smoothly without an
	///             initial jump, thumbstick up/down adjusts distance. A two-handed grip moves and yaw-
	///             rotates together, as before.
	///         </item>
	///         <item>
	///             <b>Turn handle</b> — a dedicated vertical wheel on the right side, plus controller
	///             grip on it: turning rotates the cabinet's yaw only. Exposed as
	///             <see cref="TickTurnHandle"/> so the app can give it priority over the move handles.
	///         </item>
	///     </list>
	public sealed class CabinetGrabController
	{
		const float MinGrabDistance = 0.35f;
		const float MaxGrabDistance = 3.20f;
		const float DistanceSpeed = 1.60f;
		const float YawSpeedDegrees = 90f;
		const float GripThreshold = 0.55f;

		bool _grabbing;
		bool _twoHands;
		Vector3 _previousMidpoint, _previousSpan;
		XRNode _grabHand;
		float _grabDistance;
		Vector3 _grabOffset;
		Vector3 _smoothedPos;
		bool _hasSmoothedPos;

		public bool IsGrabbing => _grabbing;

		/// <summary>
		///     Updates cabinet grab/move state from XR controllers. Returns true while the grip is
		///     actively moving the cabinet so locomotion does not double-consume the thumbstick.
		///     <para>
		///     A held grip only <b>touches</b> the cabinet (<see cref="Touched" />). It starts moving it
		///     (<see cref="IsGrabbing" />) once the hand has travelled <see cref="EngageDistanceMetres" />
		///     from where the grip closed. A hand resting at the side, or a finger resting on the
		///     trigger, therefore publishes the grab highlight without dragging the cabinet, and the
		///     cabinet never jumps to a newly gripped hand: engagement re-anchors at the current
		///     position and only subsequent motion is applied.
		///     </para>
		/// </summary>
		public bool Tick(Transform board, Transform trackingRoot, float deltaTime, bool allowed)
		{
			if (!allowed || board == null || trackingRoot == null || deltaTime <= 0f)
			{
				_twoHands = _grabbing = _engaged = false;
				_hasSmoothedPos = false;
				Touched = false;
				return false;
			}

			bool leftHeld = TryReadGripController(XRNode.LeftHand, trackingRoot, out var l, out _, out _, out var lh) && lh;
			bool rightHeld = TryReadGripController(XRNode.RightHand, trackingRoot, out var r, out _, out _, out var rh) && rh;
			Touched = leftHeld || rightHeld;

			if (leftHeld && rightHeld)
			{
				Vector3 midpoint = (l + r) * 0.5f;
				if (!_twoHands)
				{
					if (!_engaged)
						Engage(board, midpoint);
					else
						MovePair(board, l, r, true, ref _previousMidpoint, ref _previousSpan);
				}
				else
					MovePair(board, l, r, true, ref _previousMidpoint, ref _previousSpan);

				_twoHands = true;
				return _engaged;
			}

			if (_twoHands)
			{
				_twoHands = _grabbing = _engaged = false;
				_hasSmoothedPos = false;
			}

			float clampedDt = Mathf.Min(deltaTime, 0.05f);

			if (_grabbing)
			{
				if (TryReadGripController(_grabHand, trackingRoot, out Vector3 origin, out Vector3 forward, out Vector2 stick, out bool gripHeld)
				    && gripHeld)
				{
					StepGrab(board, origin, forward, stick, clampedDt);
					return true;
				}

				_grabbing = _engaged = false;
				_hasSmoothedPos = false;
			}

			// Touch-only until the gripped hand actually travels.
			XRNode hand = rightHeld ? XRNode.RightHand : XRNode.LeftHand;
			Vector3 current = rightHeld ? r : l;
			if (!_engaged)
			{
				Engage(board, current);
				return false;
			}

			if (Vector3.Distance(current, _engageReference) < EngageDistanceMetres)
				return false;

			BeginGrab(hand, board, current, Vector3.forward);
			_engaged = true;
			return true;
		}

		/// <summary>True while a controller grip is held (the cabinet shows its grab highlight).</summary>
		public bool Touched { get; private set; }

		/// <summary>Grip must travel this far before it starts moving the cabinet.</summary>
		public const float EngageDistanceMetres = 0.035f;

		bool _engaged;
		Vector3 _engageReference;
		bool _pinching;
		Vector3 _handMid, _handSpan;

		bool _turning;
		Vector3 _turnPrevious;
		Vector3 _turnHand;
		bool _turnHasHand;
		long _turnStamp = -1;

		public bool TickPinches(Transform board, MenuTouchSample[] samples, int count, bool allowed)
		{
			Vector3 lt = default, li = default, rt = default, ri = default;
			int mask = 0;
			for (int i = 0; allowed && i < count; i++)
			{
				var p = samples[i];
				if (!p.Tracked) continue;
				switch (p.Id) // PICO: thumb and index fingertips of each hand.
				{
					case 0: lt = p.WorldPoint; mask |= 1; break;
					case 1: li = p.WorldPoint; mask |= 2; break;
					case 5: rt = p.WorldPoint; mask |= 4; break;
					case 6: ri = p.WorldPoint; mask |= 8; break;
				}
			}
			float threshold = _pinching ? 0.042f : 0.025f;
			bool held = mask == 15 && Vector3.Distance(lt, li) < threshold && Vector3.Distance(rt, ri) < threshold;
			if (held) MovePair(board, (lt + li) * 0.5f, (rt + ri) * 0.5f, _pinching, ref _handMid, ref _handSpan);
			return _pinching = held;
		}


		/// <summary>
		///     Advances the dedicated turn handle: while a controller grip or a hand pinch is held
		///     inside the wheel's volume on the cabinet's right side, moving the hand around the
		///     cabinet's vertical axis rotates its yaw only - position and tilt never change.
		///     Returns true while the handle is actively turning so the app can suppress locomotion.
		/// </summary>
		public bool TickTurnHandle(Transform board, Transform trackingRoot, float deltaTime, bool allowed, Vector3? pinchPoint = null)
		{
			Vector3 hand;
			bool touched = TryReadTurnHand(trackingRoot, out hand);
			if (pinchPoint.HasValue)
			{
				hand = pinchPoint.Value;
				touched = true;
			}

			bool active = allowed && touched && board != null &&
				InTurnHandleVolume(board, hand) && deltaTime > 0f;
			if (!active)
			{
				_turning = false;
				return false;
			}

			if (_turning)
			{
				Vector3 centre = board.position;
				Vector2 previous = new Vector2(_turnPrevious.x - centre.x, _turnPrevious.z - centre.z);
				Vector2 current = new Vector2(hand.x - centre.x, hand.z - centre.z);
				if (previous.sqrMagnitude > 0.0016f && current.sqrMagnitude > 0.0016f)
				{
					float yaw = Mathf.Atan2(previous.x * current.y - previous.y * current.x,
					previous.x * current.x + previous.y * current.y) * Mathf.Rad2Deg;
					board.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * board.rotation;
				}
			}

			_turnPrevious = hand;
			_turning = true;
			return true;
		}

		/// <summary>Latest grip-holding controller tip in world space; false when no grip is held.</summary>
		bool TryReadTurnHand(Transform trackingRoot, out Vector3 hand)
		{
			long stamp = Time.frameCount;
			if (_turnStamp != stamp)
			{
				_turnStamp = stamp;
				_turnHasHand = false;
				if (TryReadGripController(XRNode.RightHand, trackingRoot, out Vector3 right, out _, out _, out bool rightGrip) && rightGrip)
				{
					_turnHand = right;
					_turnHasHand = true;
				}
				else if (TryReadGripController(XRNode.LeftHand, trackingRoot, out Vector3 left, out _, out _, out bool leftGrip) && leftGrip)
				{
					_turnHand = left;
					_turnHasHand = true;
				}
			}

			hand = _turnHand;
			return _turnHasHand;
		}


		/// <summary>True when a world point is inside the turn wheel's grab volume (right side of the cabinet).</summary>
		public static bool InTurnHandleVolume(Transform board, Vector3 worldPoint)
		{
			Vector3 local = board.InverseTransformPoint(worldPoint);
			return CabinetHandleRig.InTurnWheelVolume(local);
		}

		static void MovePair(Transform board, Vector3 l, Vector3 r, bool active, ref Vector3 prevMid, ref Vector3 prevSpan)
		{
			Vector3 midpoint = (l + r) * 0.5f;
			Vector3 span = Vector3.ProjectOnPlane(r - l, Vector3.up);
			if (active)
			{
				float yaw = span.sqrMagnitude > 0.01f && prevSpan.sqrMagnitude > 0.01f
					? Vector3.SignedAngle(prevSpan, span, Vector3.up) : 0f;
				Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);
				board.position = midpoint + turn * (board.position - prevMid);
				board.rotation = turn * board.rotation;
			}
			prevMid = midpoint;
			prevSpan = span;
		}

		bool TryBeginFromHand(XRNode hand, Transform board, Transform trackingRoot)
		{
			if (!TryReadGripController(hand, trackingRoot, out Vector3 origin, out Vector3 forward, out _, out bool gripHeld) || !gripHeld)
				return false;

			BeginGrab(hand, board, origin, forward);
			return true;
		}

		/// <summary>
		///     Marks a grip as "touched" without moving anything. The reference point lets
		///     <see cref="Tick" /> measure how far the hand travels before the grab engages.
		/// </summary>
		void Engage(Transform board, Vector3 hand)
		{
			_engageReference = hand;
			_engaged = true;
			_hasSmoothedPos = false;
		}

		/// <summary>Begins a grab session cleanly without snapping the cabinet position.</summary>
		public void BeginGrab(XRNode hand, Transform board, Vector3 rayOrigin, Vector3 rayForward)
		{
			_grabbing = true;
			_grabHand = hand;
			_grabDistance = Mathf.Clamp(Vector3.Distance(rayOrigin, board.position), MinGrabDistance, MaxGrabDistance);
			Vector3 pivot = rayOrigin + rayForward.normalized * _grabDistance;
			_grabOffset = board.position - pivot;
			_smoothedPos = board.position;
			_hasSmoothedPos = true;
		}

		/// <summary>Advances an active grab step (deterministic for both runtime and unit tests).</summary>
		public void StepGrab(Transform board, Vector3 rayOrigin, Vector3 rayForward, Vector2 stick, float deltaTime)
		{
			if (!_grabbing || board == null || deltaTime <= 0f)
				return;

			Vector2 cleanStick = XrJoystickLocomotion.ApplyRadialDeadzone(stick, XrJoystickLocomotion.DefaultDeadzone);
			if (Mathf.Abs(cleanStick.y) > 0f)
				_grabDistance = Mathf.Clamp(_grabDistance + cleanStick.y * DistanceSpeed * deltaTime, MinGrabDistance, MaxGrabDistance);

			if (Mathf.Abs(cleanStick.x) > 0f)
			{
				float yawDelta = cleanStick.x * YawSpeedDegrees * deltaTime;
				board.rotation = Quaternion.AngleAxis(yawDelta, Vector3.up) * board.rotation;
			}

			Vector3 pivot = rayOrigin + rayForward.normalized * _grabDistance;
			Vector3 targetPos = pivot + _grabOffset;
			if (!_hasSmoothedPos)
			{
				_smoothedPos = targetPos;
				_hasSmoothedPos = true;
			}
			else
			{
				float moveDist = Vector3.Distance(_smoothedPos, targetPos);
				float speed = Mathf.Lerp(12f, 80f, Mathf.InverseLerp(0.002f, 0.05f, moveDist));
				float alpha = 1f - Mathf.Exp(-speed * deltaTime);
				_smoothedPos = Vector3.Lerp(_smoothedPos, targetPos, alpha);
			}
			board.position = _smoothedPos;
		}

		/// <summary>
		///     True while either controller's grip is held. Exposed so other menu actions can share this
		///     component's grip threshold (button or analogue travel) instead of picking their own.
		/// </summary>
		public static bool AnyGripHeld(Transform root)
		{
			if (root == null)
				return false;

			for (int hand = 0; hand < 2; hand++)
			{
				XRNode node = hand == 0 ? XRNode.LeftHand : XRNode.RightHand;
				if (TryReadGripController(node, root, out _, out _, out _, out bool gripHeld) && gripHeld)
					return true;
			}
			return false;
		}

		static bool TryReadGripController(
			XRNode node,
			Transform root,
			out Vector3 rayOrigin,
			out Vector3 rayForward,
			out Vector2 stick,
			out bool gripHeld)
		{
			rayOrigin = default;
			rayForward = Vector3.forward;
			stick = Vector2.zero;
			gripHeld = false;

			InputDevice device = InputDevices.GetDeviceAtXRNode(node);
			if (!device.isValid || (device.characteristics & InputDeviceCharacteristics.Controller) == 0)
				return false;

			if (!device.TryGetFeatureValue(CommonUsages.isTracked, out bool isTracked) || !isTracked)
				return false;

			if (!device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position)
			    || !device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
				return false;

			gripHeld = (device.TryGetFeatureValue(CommonUsages.gripButton, out bool gripBtn) && gripBtn) ||
			           (device.TryGetFeatureValue(CommonUsages.grip, out float gripVal) && gripVal >= GripThreshold);

			Quaternion worldRot = root.rotation * rotation;
			rayForward = worldRot * Vector3.forward;
			rayOrigin = root.TransformPoint(position) + rayForward * 0.04f;
			device.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick);
			return true;
		}
	}
}
