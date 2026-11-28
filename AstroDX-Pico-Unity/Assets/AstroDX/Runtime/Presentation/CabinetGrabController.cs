using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Lets the player grab and reposition the entire cabinet (<c>board</c>, which drives
	///     <see cref="CabinetVisual"/>, <see cref="MenuUi"/>, and <see cref="HudUi"/>) using controller
	///     Grip outside active song playback.
	///     <para>
	///     While Grip is held:
	///     <list type="bullet">
	///         <item>Sweeping the controller moves the cabinet smoothly in 3D without an initial jump.</item>
	///         <item>Pushing that controller's thumbstick up/down adjusts distance (closer / further).</item>
	///         <item>Pushing that controller's thumbstick left/right rotates the cabinet's facing yaw.</item>
	///     </list>
	///     </para>
	/// </summary>
	public sealed class CabinetGrabController
	{
		const float MinGrabDistance = 0.35f;
		const float MaxGrabDistance = 3.20f;
		const float DistanceSpeed = 1.60f;
		const float YawSpeedDegrees = 90f;
		const float GripThreshold = 0.55f;

		bool _grabbing;
		XRNode _grabHand;
		float _grabDistance;
		Vector3 _grabOffset;
		Vector3 _smoothedPos;
		bool _hasSmoothedPos;

		public bool IsGrabbing => _grabbing;

		/// <summary>
		///     Updates cabinet grab/move state from XR controllers. Returns true while Grip is actively
		///     moving the cabinet so locomotion does not double-consume the thumbstick.
		/// </summary>
		public bool Tick(Transform board, Transform trackingRoot, float deltaTime, bool allowed)
		{
			if (!allowed || board == null || trackingRoot == null || deltaTime <= 0f)
			{
				_grabbing = false;
				_hasSmoothedPos = false;
				return false;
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

				_grabbing = false;
				_hasSmoothedPos = false;
			}

			if (TryBeginFromHand(XRNode.RightHand, board, trackingRoot) ||
			    TryBeginFromHand(XRNode.LeftHand, board, trackingRoot))
			{
				return true;
			}

			return false;
		}

		bool TryBeginFromHand(XRNode hand, Transform board, Transform trackingRoot)
		{
			if (!TryReadGripController(hand, trackingRoot, out Vector3 origin, out Vector3 forward, out _, out bool gripHeld) || !gripHeld)
				return false;

			BeginGrab(hand, board, origin, forward);
			return true;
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
