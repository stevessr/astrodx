using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Board calibration and recenter logic: positions/rotates the board transform relative to the
	///     head (camera) with default radius .32m, distance .80m, vertical -.45m, panel tilt 20° and a
	///     smooth 2s travel with a small ease-out-back dock overshoot. Recenter aligns board local XY
	///     with the current camera yaw (front = -Z toward the viewer) and leans the panel back by the
	///     cabinet's screen angle, and does NOT follow every head frame — only on explicit recenter
	///     or settings change.
	/// </summary>
	public sealed class BoardCalibration
	{
		public Transform Board;
		public Transform TrackingRoot;
		public Camera    Camera;

		public AstroDXSettings Settings;

		Vector3    _fromPos;
		Quaternion _fromRot;
		Vector3    _toPos;
		Quaternion _toRot;
		float      _travelT        = 1f;
		float      _travelDuration = 1f;

		public bool IsTraveling => _travelT < 1f;

		/// <summary>
		///     Peak overshoot of the recenter dock as a fraction of the travel distance. The official
		///     cabinet glides a touch past its home pose and settles back; a pure ease-out reads as
		///     stopping short.
		/// </summary>
		public const float DockOvershoot = 0.03f;

		/// <summary>Hard safety ceiling for the dock curve's overshoot (5%), kept below the visible knob.</summary>
		public const float DockOvershootLimit = 0.05f;

		// Screen stance expressed against the radius knob: at the 0.32 m default face the board
		// stands 0.62 m ahead and 0.16 m below the eyes, upright. Both follow the radius so the
		// same calibration page keeps both layouts at one hand reach.
		const float ScreenDistancePerRadius = 1.9375f;
		const float ScreenDistanceMin = 0.34f;
		const float ScreenDistanceMax = 1.10f;
		const float ScreenDropPerRadius = 0.5f;
		const float ScreenDropMin = 0.08f;
		const float ScreenDropMax = 0.30f;
		const float ScreenTiltDegrees = 0f;

		public void Configure(Transform board, Transform trackingRoot, Camera camera, AstroDXSettings settings)
		{
			Board        = board;
			TrackingRoot = trackingRoot;
			Camera       = camera;
			Settings     = settings;
			_travelT     = 1f;
		}

		/// <summary>
		///     Ease-out-back curve used by the recenter dock: exactly 0 at the start, exactly 1 at
		///     the end, and a ~3% overshoot in between that settles back onto the target pose. The
		///     endpoint branches keep a finished travel bit-exact instead of leaving float dust.
		/// </summary>
		public static float EaseOutBack(float t)
		{
			if (t <= 0f)
				return 0f;
			if (t >= 1f)
				return 1f;

			// c1 = 0.9 gives the classic back curve a ~3% peak overshoot.
			const float c1 = 0.9f;
			const float c3 = c1 + 1f;
			float u      = t - 1f;
			float eased  = 1f + c3 * u * u * u + c1 * u * u;
			return Mathf.Clamp(eased, 0f, 1f + DockOvershootLimit);
		}

		/// <summary>
		///     Computes target pose: camera yaw around vertical axis; board center at distance in front,
		///     vertical offset below head, board front face away from viewer per contract (+Z away).
		/// </summary>
		public void Recenter(bool animate = true, float travelSeconds = -1f)
		{
			if (Board == null || Camera == null)
				return;

			var headPos = Camera.transform.position;
			var forward = Camera.transform.forward;
			forward.y   = 0f;
			if (forward.sqrMagnitude < 1e-6f)
				forward = Vector3.forward;
			forward.Normalize();

			var radius   = Settings != null ? Settings.BoardRadius : 0.32f;
			var travel   = Settings != null ? Mathf.Max(0.05f, Settings.RecenterTravelSeconds) : 2f;
			if (travelSeconds > 0f)
				travel = travelSeconds;

			// One owner, two target poses. Panel is the table-top machine the calibration page
			// describes. Screen stands the same playfield upright in front of the eyes - the arcade
			// cabinet stance - with both offsets scaled by the radius knob, so one page calibrates
			// both layouts and neither mode can leave the board somewhere the other expects it.
			bool screen = Settings != null && Settings.DisplayMode == 1;
			Vector3 center;
			Quaternion rot;
			if (screen)
			{
				var screenDistance = Mathf.Clamp(radius * ScreenDistancePerRadius,
					ScreenDistanceMin, ScreenDistanceMax);
				var screenDrop = Mathf.Clamp(radius * ScreenDropPerRadius,
					ScreenDropMin, ScreenDropMax);
				center = headPos + forward * screenDistance - Vector3.up * screenDrop;
				// Upright: local +Z away from the player, same convention as the panel pose below.
				rot = Quaternion.LookRotation(forward, Vector3.up) *
					Quaternion.Euler(ScreenTiltDegrees, 0f, 0f);
			}
			else
			{
				var distance = Settings != null ? Settings.BoardDistance : 0.80f;
				var vertical = Settings != null ? Settings.BoardVerticalOffset : -0.45f;
				var tilt = Settings != null ? Settings.BoardTiltDegrees : 20f;
				center = headPos + forward * distance + new Vector3(0f, vertical, 0f);
				// The local X rotation leans the panel back by the cabinet's screen angle (top away
				// from the player), which is how the model's playfield panel is built.
				rot = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(tilt, 0f, 0f);
			}

			_fromPos = Board.position;
			_fromRot = Board.rotation;
			_toPos   = center;
			_toRot   = rot;

			if (!animate)
			{
				Board.position   = center;
				Board.rotation   = rot;
				Board.localScale = Vector3.one * radius;
				_travelT         = 1f;
				return;
			}

			_travelT        = 0f;
			_travelDuration = travel;
			// Scale applied immediately (animating scale would distort note sizes).
			Board.localScale = Vector3.one * radius;
		}

		/// <summary>Per-frame travel update; cheap, no allocations.</summary>
		public void Tick() => Tick(Time.deltaTime);

		/// <summary>
		///     Deterministic travel update for callers that already own a frame delta. The dock curve
		///     springs ~3% past the target and settles, but the final step writes the exact target pose and
		///     zero/negative/NaN deltas are ignored, so a finished travel never jitters.
		/// </summary>
		public void Tick(float deltaTime)
		{
			if (Board == null || _travelT >= 1f)
				return;
			if (!(deltaTime > 0f))
				return;

			_travelT = Mathf.Min(1f, _travelT + deltaTime / _travelDuration);
			var t    = EaseOutBack(_travelT);

			// Unclamped interpolation lets the back curve carry the board past its home pose.
			Board.position = Vector3.LerpUnclamped(_fromPos, _toPos, t);
			Board.rotation = Quaternion.SlerpUnclamped(_fromRot, _toRot, t);

			if (_travelT >= 1f)
			{
				// Land on the computed pose itself, not on float dust left by the curve.
				Board.position = _toPos;
				Board.rotation = _toRot;
			}
		}

		/// <summary>
		///     Stops an in-flight travel exactly where the board is now, so a player grab takes
		///     ownership of the pose instead of fighting the remaining lerp frames.
		/// </summary>
		public void CancelTravel()
		{
			if (Board == null)
				return;
			_fromPos = _toPos = Board.position;
			_fromRot = _toRot = Board.rotation;
			_travelT = 1f;
		}

		/// <summary>Applies scale from settings without moving the board.</summary>
		public void ApplyScale()
		{
			if (Board == null || Settings == null)
				return;
			Board.localScale = Vector3.one * Settings.BoardRadius;
		}
	}
}
