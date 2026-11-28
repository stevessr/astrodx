using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Runtime
{
	/// <summary>
	///     XR thumbstick locomotion operating on the shared <c>TrackingRoot</c> transform.
	///     <para>
	///     When both controllers are tracked:
	///     <list type="bullet">
	///         <item>Left thumbstick translates horizontally along the camera's XZ forward/right axes.</item>
	///         <item>Right thumbstick X smoothly rotates yaw around the camera's world XZ position.</item>
	///         <item>Right thumbstick Y adjusts vertical height within a bounded comfort range.</item>
	///     </list>
	///     When only a single controller is tracked (left OR right), its thumbstick drives horizontal XZ
	///     movement so a one-controller user can still reposition freely.
	///     </para>
	/// </summary>
	public sealed class XrJoystickLocomotion
	{
		public const float DefaultMoveSpeed = 1.6f;
		public const float DefaultVerticalSpeed = 0.8f;
		public const float DefaultTurnSpeedDegrees = 90f;
		public const float DefaultDeadzone = 0.18f;
		public const float DefaultMaxVerticalOffset = 1.2f;

		bool _baseYCaptured;
		float _baseY;
		bool _snapTurnArmed = true;

		/// <summary>When true, right-stick X performs discrete comfort snap turns instead of continuous yaw.</summary>
		public bool SnapTurnEnabled { get; set; } = false;

		/// <summary>Snap turn step angle in degrees when <see cref="SnapTurnEnabled"/> is true.</summary>
		public float SnapTurnDegrees { get; set; } = 30f;

		/// <summary>
		///     Samples left and right controller thumbsticks via <see cref="InputDevices"/> and applies
		///     locomotion to <paramref name="trackingRoot"/>.
		/// </summary>
		public void Tick(Transform trackingRoot, Camera camera, float deltaTime, bool enabled = true)
		{
			if (!enabled || trackingRoot == null || camera == null || deltaTime <= 0f)
				return;

			bool leftTracked = TryReadThumbstick(XRNode.LeftHand, out Vector2 leftStick);
			bool rightTracked = TryReadThumbstick(XRNode.RightHand, out Vector2 rightStick);

			Apply(trackingRoot, camera, leftStick, leftTracked, rightStick, rightTracked, deltaTime);
		}

		/// <summary>
		///     Pure, device-independent locomotion step for both runtime polling and deterministic unit tests.
		/// </summary>
		public void Apply(
			Transform trackingRoot,
			Camera camera,
			Vector2 leftStick,
			bool leftTracked,
			Vector2 rightStick,
			bool rightTracked,
			float deltaTime)
		{
			if (trackingRoot == null || camera == null || deltaTime <= 0f)
				return;

			if (!_baseYCaptured)
			{
				_baseY = trackingRoot.position.y;
				_baseYCaptured = true;
			}

			Vector2 moveInput = Vector2.zero;
			float turnInput = 0f;
			float verticalInput = 0f;

			if (leftTracked && rightTracked)
			{
				moveInput = ApplyRadialDeadzone(leftStick, DefaultDeadzone);

				// Dominant-axis lock on the right stick prevents vertical drift while turning and vice versa.
				Vector2 right = ApplyRadialDeadzone(rightStick, DefaultDeadzone);
				if (Mathf.Abs(right.x) >= Mathf.Abs(right.y) * 1.15f)
					turnInput = right.x;
				else
					verticalInput = right.y;
			}
			else if (leftTracked)
			{
				moveInput = ApplyRadialDeadzone(leftStick, DefaultDeadzone);
			}
			else if (rightTracked)
			{
				moveInput = ApplyRadialDeadzone(rightStick, DefaultDeadzone);
			}

			if (SnapTurnEnabled)
			{
				if (Mathf.Abs(turnInput) >= 0.65f)
				{
					if (_snapTurnArmed)
					{
						Vector3 pivot = camera.transform.position;
						trackingRoot.RotateAround(pivot, Vector3.up, Mathf.Sign(turnInput) * SnapTurnDegrees);
						_snapTurnArmed = false;
					}
				}
				else if (Mathf.Abs(turnInput) <= 0.25f)
				{
					_snapTurnArmed = true;
				}
			}
			else if (Mathf.Abs(turnInput) > 0f)
			{
				Vector3 pivot = camera.transform.position;
				trackingRoot.RotateAround(pivot, Vector3.up, turnInput * DefaultTurnSpeedDegrees * deltaTime);
			}

			if (moveInput.sqrMagnitude > 0f)
			{
				Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
				if (forward.sqrMagnitude < 1e-4f)
					forward = Vector3.ProjectOnPlane(trackingRoot.forward, Vector3.up);
				if (forward.sqrMagnitude < 1e-4f)
					forward = Vector3.forward;
				forward.Normalize();

				Vector3 rightAxis = new Vector3(forward.z, 0f, -forward.x);
				Vector3 delta = (forward * moveInput.y + rightAxis * moveInput.x) * (DefaultMoveSpeed * deltaTime);
				trackingRoot.position += delta;
			}

			if (Mathf.Abs(verticalInput) > 0f)
			{
				Vector3 pos = trackingRoot.position;
				pos.y = Mathf.Clamp(
					pos.y + verticalInput * DefaultVerticalSpeed * deltaTime,
					_baseY - DefaultMaxVerticalOffset,
					_baseY + DefaultMaxVerticalOffset);
				trackingRoot.position = pos;
			}
		}

		public static Vector2 ApplyRadialDeadzone(Vector2 stick, float deadzone)
		{
			float mag = stick.magnitude;
			if (mag <= deadzone)
				return Vector2.zero;

			float rescaled = Mathf.Clamp01((mag - deadzone) / (1f - deadzone));
			return stick * (rescaled / mag);
		}

		private static bool TryReadThumbstick(XRNode node, out Vector2 axis)
		{
			axis = Vector2.zero;
			InputDevice device = InputDevices.GetDeviceAtXRNode(node);
			if (!device.isValid || (device.characteristics & InputDeviceCharacteristics.Controller) == 0)
				return false;

			if (!device.TryGetFeatureValue(CommonUsages.isTracked, out bool isTracked) || !isTracked)
				return false;

			device.TryGetFeatureValue(CommonUsages.primary2DAxis, out axis);
			return true;
		}
	}
}
