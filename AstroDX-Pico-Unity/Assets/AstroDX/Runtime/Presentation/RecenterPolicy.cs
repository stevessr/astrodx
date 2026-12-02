using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Recenter policy: the board is recentered exactly once against the first valid tracked head
	///     pose, and afterwards only on explicit user action (menu button) or settings change.
	///     XR validity comes from HeadPoseTracker.HasEverTracked (latched by the input layer) so the
	///     serialized desktop camera pose is never mistaken for an XR origin. When no XR device is
	///     active (editor/desktop), the current camera pose is authoritative and recenter happens
	///     immediately. Never per-head-frame.
	/// </summary>
	public sealed class RecenterPolicy
	{
		const double HoldSeconds = 0.65;
		double _holdStarted = -1;
		bool _holdFired;

		/// <summary>Emits one recenter per deliberate key hold; a release resets it.</summary>
		public bool PollHold(bool pressed, double now)
		{
			if (!pressed)
			{
				_holdStarted = -1;
				_holdFired = false;
				return false;
			}
			if (_holdStarted < 0)
				_holdStarted = now;
			if (_holdFired || now - _holdStarted < HoldSeconds)
				return false;
			_holdFired = true;
			return true;
		}

		bool _initialRecenterDone;

		public bool InitialRecenterDone => _initialRecenterDone;

		public void Tick(BoardCalibration calibration, Camera camera, HeadPoseTracker headTracker, bool xrDeviceActive)
		{
			if (calibration == null || camera == null || _initialRecenterDone)
				return;

			if (camera.transform.position.sqrMagnitude < 1e-8f)
				return;

			if (xrDeviceActive)
			{
				// On device: wait for a real tracked head pose before anchoring the board.
				if (headTracker != null && !headTracker.HasEverTracked)
					return;
			}

			// Anchor immediately without a jarring 2-second drift across the player's view.
			calibration.Recenter(animate: false);
			_initialRecenterDone = true;
		}

		/// <summary>Explicit recenter (user gesture, first song start); allowed after the initial one.</summary>
		public void ForceRecenter(BoardCalibration calibration, bool animate = true)
		{
			calibration?.Recenter(animate);
			_initialRecenterDone = true;
		}
	}
}
