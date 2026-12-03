using System.Text;
using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Runtime
{
	/// <summary>
	///     Gameplay and menu input source for the two XR controllers, built on the legacy XR input API
	///     (<see cref="InputDevices"/>) and living entirely in the runtime assembly (no PICO dependency).
	///     <para>
	///     Supports two complementary ways to play charts with controllers:
	///     <list type="bullet">
	///         <item>Physical contact (separate gameplay IDs, <c>UsesDepth = true</c>): tapping/swiping the panel directly with the controller tip.</item>
	///         <item>Remote ray + button (separate gameplay IDs, <c>UsesDepth = false</c>): aiming the controller ray at the board and pressing trigger, primary button (A/X), or grip.</item>
	///     </list>
	///     </para>
	///     <para>
	///     Emits controller aim rays via <see cref="IMenuRaySource"/> (left id 0, right id 1) for UI
	///     focus/clicking and board aiming. When <see cref="RaysEnabled"/> is false (e.g. while hand
	///     tracking is active on device), both gameplay contacts and ray samples are suppressed so idle
	///     controllers never trigger unintended hits.
	///     </para>
	/// </summary>
	public enum ControllerPlayMode
	{
		AutoHybrid = 0,
		PhysicalOnly = 1,
		RaySweep = 2,
		RayTrigger = 3
	}

	public sealed class XrControllerTouchSource : MonoBehaviour, IContactSource, IMenuTouchSource, IMenuRaySource
	{
		public const float AutoPhysicalProximityMetres = 0.22f;

		private const int LeftControllerTouchId = 24;
		private const int RightControllerTouchId = 25;
		private const int LeftControllerRayId = 0;
		private const int RightControllerRayId = 1;

		private const int LeftPhysicalContactId = InputHub.LeftPhysicalContact;
		private const int RightPhysicalContactId = InputHub.RightPhysicalContact;
		private const int LeftRayContactId = InputHub.LeftRayContact;
		private const int RightRayContactId = InputHub.RightRayContact;

		private const float RayOriginForwardOffsetMetres = 0.040f;
		private const float TipContactOffsetMetres = 0.045f;
		private const float TriggerPressThreshold = 0.55f;
		private const float MaxBoardRayDistanceMetres = 4.0f;
		private const float BoardHitNormalizedRadius = 1.12f;

		private InputContext _context;
		private bool _configured;

		private bool _leftPresent;
		private bool _rightPresent;
		private bool _leftTracked;
		private bool _rightTracked;

		private readonly StringBuilder _statusBuilder = new StringBuilder(96);
		private int _statusFlags = -1;
		private string _status = "Controllers: not configured";

		/// <summary>
		///     Controls whether controller rays, gameplay hits, and locomotion are active. Native platform
		///     bridges set this based on the active input modality; defaults to true outside device gating.
		/// </summary>
		public bool RaysEnabled { get; set; } = true;

		/// <summary>
		///     When true (active gameplay), sweeping a controller focus ray across a board sensor
		///     triggers that sensor immediately without requiring Trigger to be pulled.
		/// </summary>
		public bool GameplayRaySweepEnabled { get; set; } = true;

		/// <summary>Controller gameplay mode (AutoHybrid disables passive ray sweep when close to the panel).</summary>
		public ControllerPlayMode PlayMode { get; set; } = ControllerPlayMode.AutoHybrid;

		public static bool ShouldEmitRayGameplayContact(
			ControllerPlayMode mode,
			bool gameplayRaySweepEnabled,
			bool playHitDown,
			float tipDistanceToBoardPlane)
		{
			switch (mode)
			{
				case ControllerPlayMode.PhysicalOnly:
					return false;
				case ControllerPlayMode.RayTrigger:
					return playHitDown;
				case ControllerPlayMode.RaySweep:
					return gameplayRaySweepEnabled || playHitDown;
				default:
					if (playHitDown)
						return true;
					if (!gameplayRaySweepEnabled)
						return false;
					return Mathf.Abs(tipDistanceToBoardPlane) > AutoPhysicalProximityMetres;
			}
		}

		/// <summary>Caches the shared input context (board, tracking root, camera).</summary>
		public void Configure(InputContext context)
		{
			_context = context;
			_configured = true;
			RefreshStatus(force: true);
		}

		private void OnEnable() => RefreshStatus(force: true);

		private void OnDisable()
		{
			ClearState();
			RefreshStatus(force: true);
		}

		/// <summary>
		///     Emits controller gameplay contacts when <see cref="RaysEnabled"/> is true: physical depth
		///     contacts at each controller tip plus ray-projected surface contacts while trigger/primary/grip
		///     is held on the board.
		/// </summary>
		public int Collect(ContactSample[] destination, int offset)
		{
			if (!IsAvailable || !RaysEnabled || destination == null)
				return 0;

			int capacity = destination.Length - offset;
			if (capacity <= 0)
				return 0;

			Transform root = _context.TrackingRoot;
			Transform board = _context.Board;
			int count = 0;

			count += CollectControllerGameplayContacts(
				XRNode.LeftHand, LeftPhysicalContactId, LeftRayContactId,
				root, board, PlayMode, GameplayRaySweepEnabled, destination, offset + count, capacity - count,
				out _leftPresent, out _leftTracked);

			count += CollectControllerGameplayContacts(
				XRNode.RightHand, RightPhysicalContactId, RightRayContactId,
				root, board, PlayMode, GameplayRaySweepEnabled, destination, offset + count, capacity - count,
				out _rightPresent, out _rightTracked);

			RefreshStatus(false);
			return count;
		}

		/// <summary>Controllers never drive board sensors without spatial hit testing.</summary>
		public ulong DirectHeldSensors => 0UL;

		public bool IsAvailable => isActiveAndEnabled
		                           && _context != null
		                           && _context.TrackingRoot != null;

		/// <summary>Cached from the last poll: true while either controller pose was fully tracked.</summary>
		public bool IsTracked => _leftTracked || _rightTracked;

		public string Status => _status;

		/// <summary>
		///     Direct proximity touch points for menus are omitted while <see cref="RaysEnabled"/> is true
		///     so the controller ray and focus reticle act as the single unambiguous UI pointer.
		/// </summary>
		public int CollectMenuTouches(MenuTouchSample[] destination, int offset)
		{
			if (RaysEnabled || destination == null)
				return 0;

			int capacity = destination.Length - offset;
			if (capacity <= 0)
				return 0;

			if (!IsAvailable)
			{
				ClearState();
				RefreshStatus(false);
				return 0;
			}

			Transform root = _context.TrackingRoot;
			int count = 0;

			_leftPresent = TryReadControllerPose(
				XRNode.LeftHand, root, out Vector3 leftPos, out Quaternion leftRot, out _, out _, out _leftTracked);
			if (_leftPresent && count < capacity)
			{
				destination[offset + count] = new MenuTouchSample
				{
					Id = LeftControllerTouchId,
					WorldPoint = _leftTracked ? leftPos + leftRot * new Vector3(0f, 0f, TipContactOffsetMetres) : default,
					Tracked = _leftTracked,
				};
				count++;
			}

			_rightPresent = TryReadControllerPose(
				XRNode.RightHand, root, out Vector3 rightPos, out Quaternion rightRot, out _, out _, out _rightTracked);
			if (_rightPresent && count < capacity)
			{
				destination[offset + count] = new MenuTouchSample
				{
					Id = RightControllerTouchId,
					WorldPoint = _rightTracked ? rightPos + rightRot * new Vector3(0f, 0f, TipContactOffsetMetres) : default,
					Tracked = _rightTracked,
				};
				count++;
			}

			RefreshStatus(false);
			return count;
		}

		/// <summary>
		///     Writes up to two controller ray samples (left id 0, right id 1). When
		///     <see cref="RaysEnabled"/> is false, returns 0 so the ray router cancels any active ray cleanly.
		/// </summary>
		public int CollectMenuRays(MenuRaySample[] destination, int offset)
		{
			if (destination == null || !RaysEnabled)
				return 0;

			int capacity = destination.Length - offset;
			if (capacity <= 0)
				return 0;

			if (!IsAvailable)
			{
				ClearState();
				RefreshStatus(false);
				return 0;
			}

			Transform root = _context.TrackingRoot;
			int count = 0;

			_leftPresent = TryReadControllerPose(
				XRNode.LeftHand, root, out Vector3 leftPos, out Quaternion leftRot,
				out bool leftUiTrigger, out _, out _leftTracked);
			if (_leftPresent && count < capacity)
			{
				Vector3 forward = leftRot * Vector3.forward;
				destination[offset + count] = new MenuRaySample
				{
					Id = LeftControllerRayId,
					Origin = _leftTracked ? leftPos + forward * RayOriginForwardOffsetMetres : default,
					Direction = _leftTracked ? forward : Vector3.forward,
					TriggerDown = _leftTracked && leftUiTrigger,
					Tracked = _leftTracked,
				};
				count++;
			}

			_rightPresent = TryReadControllerPose(
				XRNode.RightHand, root, out Vector3 rightPos, out Quaternion rightRot,
				out bool rightUiTrigger, out _, out _rightTracked);
			if (_rightPresent && count < capacity)
			{
				Vector3 forward = rightRot * Vector3.forward;
				destination[offset + count] = new MenuRaySample
				{
					Id = RightControllerRayId,
					Origin = _rightTracked ? rightPos + forward * RayOriginForwardOffsetMetres : default,
					Direction = _rightTracked ? forward : Vector3.forward,
					TriggerDown = _rightTracked && rightUiTrigger,
					Tracked = _rightTracked,
				};
				count++;
			}

			RefreshStatus(false);
			return count;
		}

		private static int CollectControllerGameplayContacts(
			XRNode node,
			int physicalId,
			int rayId,
			Transform root,
			Transform board,
			ControllerPlayMode playMode,
			bool raySweepEnabled,
			ContactSample[] destination,
			int offset,
			int capacity,
			out bool present,
			out bool tracked)
		{
			present = TryReadControllerPose(
				node, root, out Vector3 worldPos, out Quaternion worldRot,
				out _, out bool playHitDown, out tracked);
			if (!present || !tracked || capacity <= 0)
				return 0;

			int written = 0;
			Vector3 forward = worldRot * Vector3.forward;
			Vector3 tipWorld = worldPos + forward * TipContactOffsetMetres;

			// 1. Physical strike/swipe at the front tip of the controller.
			if (playMode == ControllerPlayMode.AutoHybrid || playMode == ControllerPlayMode.PhysicalOnly)
			{
				destination[offset + written++] = new ContactSample
				{
					Id = physicalId,
					WorldPosition = tipWorld,
					IsDown = true,
					UsesDepth = true,
				};
			}

			// 2. Focus ray sweep or trigger over the board.
			if (written < capacity && board != null)
			{
				float tipDistToPlane = Vector3.Dot(tipWorld - board.position, board.forward);
				if (ShouldEmitRayGameplayContact(playMode, raySweepEnabled, playHitDown, tipDistToPlane))
				{
					Vector3 rayOrigin = worldPos + forward * RayOriginForwardOffsetMetres;
					if (TryIntersectPlayBoard(rayOrigin, forward, board, MaxBoardRayDistanceMetres, BoardHitNormalizedRadius, out Vector3 boardHitWorld, out _))
					{
						destination[offset + written++] = new ContactSample
						{
							Id = rayId,
							WorldPosition = boardHitWorld,
							IsDown = true,
							UsesDepth = false,
						};
					}
				}
			}

			return written;
		}

		/// <summary>
		///     Intersects a world ray with the front side of <paramref name="board"/> within
		///     <paramref name="maxNormalizedRadius"/> of board centre.
		/// </summary>
		public static bool TryIntersectPlayBoard(
			Vector3 origin,
			Vector3 direction,
			Transform board,
			float maxDistance,
			float maxNormalizedRadius,
			out Vector3 hitWorld,
			out float distance)
		{
			hitWorld = default;
			distance = 0f;
			if (board == null)
				return false;

			Vector3 planeNormal = board.forward;
			float denom = Vector3.Dot(direction, planeNormal);
			if (denom <= 0.001f)
				return false;

			float signedDist = Vector3.Dot(origin - board.position, planeNormal);
			if (signedDist > 0f)
				return false;

			float t = -signedDist / denom;
			if (t < 0f || t > maxDistance)
				return false;

			Vector3 candidate = origin + direction * t;
			Vector3 local = board.InverseTransformPoint(candidate);
			if (local.x * local.x + local.y * local.y > maxNormalizedRadius * maxNormalizedRadius)
				return false;

			hitWorld = candidate;
			distance = t;
			return true;
		}

		private void ClearState()
		{
			_leftPresent = false;
			_rightPresent = false;
			_leftTracked = false;
			_rightTracked = false;
		}

		private static bool TryReadControllerPose(
			XRNode node,
			Transform root,
			out Vector3 worldPosition,
			out Quaternion worldRotation,
			out bool uiTriggerDown,
			out bool playHitDown,
			out bool tracked)
		{
			worldPosition = default;
			worldRotation = Quaternion.identity;
			uiTriggerDown = false;
			playHitDown = false;
			tracked = false;

			InputDevice device = InputDevices.GetDeviceAtXRNode(node);
			if (!device.isValid || (device.characteristics & InputDeviceCharacteristics.Controller) == 0)
				return false;

			if (!device.TryGetFeatureValue(CommonUsages.isTracked, out bool isTracked) || !isTracked)
				return true;

			if (!device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position)
			    || !device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation))
				return true;

			worldPosition = root.TransformPoint(position);
			worldRotation = root.rotation * rotation;

			if ((device.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigBtn) && trigBtn) ||
			    (device.TryGetFeatureValue(CommonUsages.trigger, out float trigVal) && trigVal >= TriggerPressThreshold))
			{
				uiTriggerDown = true;
				playHitDown = true;
			}

			if (!playHitDown &&
			    ((device.TryGetFeatureValue(CommonUsages.primaryButton, out bool primaryDown) && primaryDown) ||
			     (device.TryGetFeatureValue(CommonUsages.gripButton, out bool gripBtn) && gripBtn) ||
			     (device.TryGetFeatureValue(CommonUsages.grip, out float gripVal) && gripVal >= TriggerPressThreshold)))
			{
				playHitDown = true;
			}

			tracked = true;
			return true;
		}

		/// <summary>Rebuilds the cached status string only when the per-side presence/tracking state changes.</summary>
		private void RefreshStatus(bool force)
		{
			int flags = 0;
			if (_configured) flags |= 1 << 0;
			if (_context != null) flags |= 1 << 1;
			if (_context != null && _context.TrackingRoot != null) flags |= 1 << 2;
			if (isActiveAndEnabled) flags |= 1 << 3;
			if (_leftPresent) flags |= 1 << 4;
			if (_leftTracked) flags |= 1 << 5;
			if (_rightPresent) flags |= 1 << 6;
			if (_rightTracked) flags |= 1 << 7;
			if (RaysEnabled) flags |= 1 << 8;

			if (!force && flags == _statusFlags)
				return;

			_statusFlags = flags;

			if (!_configured)
			{
				_status = "Controllers: not configured";
				return;
			}

			var builder = _statusBuilder;
			builder.Clear();
			builder.Append("Controllers: L=").Append(StateLabel(_leftPresent, _leftTracked));
			builder.Append(" R=").Append(StateLabel(_rightPresent, _rightTracked));
			builder.Append(RaysEnabled ? " (ray+play)" : " (idle)");
			_status = builder.ToString();
		}

		private static string StateLabel(bool present, bool tracked)
		{
			if (!present)
				return "absent";
			return tracked ? "tracked" : "untracked";
		}
	}
}
