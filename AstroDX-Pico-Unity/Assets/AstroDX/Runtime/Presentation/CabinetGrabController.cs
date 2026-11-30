using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Lets the player reposition the entire cabinet (<c>board</c>, which drives
	///     <see cref="CabinetVisual"/>, <see cref="MenuUi"/>, and <see cref="HudUi"/>) with the controller
	///     grip, or with a two-handed pinch, outside active song playback so a grip can never steal a hand
	///     mid-chart. A single grip sweeping moves the cabinet smoothly without an initial jump; its
	///     thumbstick up/down adjusts distance and left/right yaws. Two hands move and rotate together.
	/// </summary>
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
		// Direct drag: the cabinet keeps the offset it had to the hand at grab time and then
		// follows the hand one to one, instead of riding a ray pivot that swings the machine
		// across the room when the wrist turns.
		Vector3 _handStart;          // controller position (tracking space) at grab start
		Vector3 _boardStart;         // board position (tracking space) at grab start
		Quaternion _boardStartRot;
		float _handYaw;              // controller yaw, tracked frame to frame
		float _yawAccum;             // total applied yaw (hand turn + thumbstick)
		float _push;                 // thumbstick travel along the board's own forward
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
					// Seed the pair reference from the hands as they are NOW; leaving it zero made
					// the first two-hand frame fling the cabinet across the room.
					_previousMidpoint = midpoint;
					_previousSpan = Vector3.ProjectOnPlane(r - l, Vector3.up);
					_twoHands = _grabbing = _engaged = true;
					Engage(board, midpoint);
					return true;
				}
				MovePair(board, l, r, true, ref _previousMidpoint, ref _previousSpan);
				return true;
			}

			if (_twoHands)
			{
				_twoHands = _grabbing = _engaged = false;
				_hasSmoothedPos = false;
			}

			float clampedDt = Mathf.Min(deltaTime, 0.05f);

			if (_grabbing)
			{
				if (TryReadGripController(_grabHand, trackingRoot, out _, out _, out Vector2 stick, out bool gripHeld)
				    && gripHeld
				    && TryReadHandPose(_grabHand, trackingRoot, out Vector3 handPos, out float handYaw))
				{
					StepGrab(board, trackingRoot, handPos, handYaw, stick, clampedDt);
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

			if (!TryReadHandPose(hand, trackingRoot, out Vector3 grabPos, out float grabYaw))
				return false;
			BeginGrab(hand, board, trackingRoot, grabPos, grabYaw);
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

		/// <summary>
		///     Begins a grab session cleanly without snapping the cabinet position: the board keeps
		///     the offset it had to the hand, and subsequent hand motion carries it one to one.
		/// </summary>
		public void BeginGrab(XRNode hand, Transform board, Transform trackingRoot,
			Vector3 handWorldPosition, float handYaw)
		{
			_grabbing = true;
			_grabHand = hand;
			_handStart = trackingRoot != null ? trackingRoot.InverseTransformPoint(handWorldPosition) : handWorldPosition;
			_handYaw = handYaw;
			_boardStart = trackingRoot != null ? trackingRoot.InverseTransformPoint(board.position) : board.position;
			_boardStartRot = board.rotation;
			_yawAccum = 0f;
			_push = 0f;
			_smoothedPos = board.position;
			_hasSmoothedPos = true;
		}

		/// <summary>Advances an active grab step (deterministic for both runtime and unit tests).</summary>
		public void StepGrab(Transform board, Transform trackingRoot, Vector3 handWorldPosition,
			float handYaw, Vector2 stick, float deltaTime)
		{
			if (!_grabbing || board == null || trackingRoot == null || deltaTime <= 0f)
				return;

			Vector2 cleanStick = XrJoystickLocomotion.ApplyRadialDeadzone(stick, XrJoystickLocomotion.DefaultDeadzone);
			_yawAccum += cleanStick.x * YawSpeedDegrees * deltaTime;
			_push = Mathf.Clamp(_push + cleanStick.y * DistanceSpeed * deltaTime, -1.2f, 1.2f);

			float yawDelta = Mathf.DeltaAngle(_handYaw, handYaw);
			_handYaw = handYaw;
			_yawAccum += yawDelta;

			// One to one: the hand delta in tracking space, applied to where the board sat when
			// the grip closed. No ray, no lever arm - a wrist turn never flings the machine.
			Vector3 handLocal = trackingRoot.InverseTransformPoint(handWorldPosition);
			Vector3 dragged = trackingRoot.TransformPoint(_boardStart + (handLocal - _handStart));
			Quaternion turn = Quaternion.AngleAxis(_yawAccum, Vector3.up);
			Quaternion rotation = turn * _boardStartRot;
			Vector3 target = dragged + rotation * Vector3.forward * _push;

			if (!_hasSmoothedPos)
			{
				_smoothedPos = target;
				_hasSmoothedPos = true;
			}
			else
			{
				float moveDist = Vector3.Distance(_smoothedPos, target);
				float speed = Mathf.Lerp(14f, 90f, Mathf.InverseLerp(0.002f, 0.05f, moveDist));
				float alpha = 1f - Mathf.Exp(-speed * deltaTime);
				_smoothedPos = Vector3.Lerp(_smoothedPos, target, alpha);
			}
			board.SetPositionAndRotation(_smoothedPos, rotation);
		}

		static float YawOf(Quaternion rotation)
		{
			Vector3 forward = rotation * Vector3.forward;
			return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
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

		/// <summary>Raw tracked hand point (no ray offset) and its yaw, in tracking space terms.</summary>
		static bool TryReadHandPose(XRNode node, Transform root, out Vector3 worldPosition, out float yaw)
		{
			worldPosition = default;
			yaw = 0f;
			InputDevice device = InputDevices.GetDeviceAtXRNode(node);
			if (!device.isValid || !device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position))
				return false;
			worldPosition = root != null ? root.TransformPoint(position) : position;
			if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
				yaw = YawOf(root != null ? root.rotation * rotation : rotation);
			return true;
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
