using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Board calibration and recenter logic: positions/rotates the board transform relative to the
	///     head (camera) with default radius .32m, distance .80m, vertical -.45m, panel tilt 20° and a
	///     smooth 2s travel. Recenter aligns board local XY with the current camera yaw (front = -Z
	///     toward the viewer) and leans the panel back by the cabinet's screen angle, and does NOT
	///     follow every head frame — only on explicit recenter or settings change.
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

		public void Configure(Transform board, Transform trackingRoot, Camera camera, AstroDXSettings settings)
		{
			Board        = board;
			TrackingRoot = trackingRoot;
			Camera       = camera;
			Settings     = settings;
			_travelT     = 1f;
		}

		/// <summary>
		///     Computes target pose: camera yaw around vertical axis; board center at distance in front,
		///     vertical offset below head, board front face away from viewer per contract (+Z away).
		/// </summary>
		public void Recenter(bool animate = true)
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
			var distance = Settings != null ? Settings.BoardDistance : 0.80f;
			var vertical = Settings != null ? Settings.BoardVerticalOffset : -0.45f;
			var tilt     = Settings != null ? Settings.BoardTiltDegrees : 20f;
			var travel   = Settings != null ? Mathf.Max(0.05f, Settings.RecenterTravelSeconds) : 2f;

			var center = headPos + forward * distance + new Vector3(0f, vertical, 0f);

			// Board rotation: local +Z away from viewer = flattened camera forward; local Y up. The extra
			// local X rotation leans the panel back by the cabinet's screen angle (top away from the
			// player), which is how the model's playfield panel is built.
			var rot = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(tilt, 0f, 0f);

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
		public void Tick()
		{
			if (Board == null || _travelT >= 1f)
				return;

			_travelT = Mathf.Min(1f, _travelT + Time.deltaTime / _travelDuration);
			var t    = Mathf.SmoothStep(0f, 1f, _travelT);

			Board.position = Vector3.Lerp(_fromPos, _toPos, t);
			Board.rotation = Quaternion.Slerp(_fromRot, _toRot, t);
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
