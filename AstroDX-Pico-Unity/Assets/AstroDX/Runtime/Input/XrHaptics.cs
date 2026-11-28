using UnityEngine;
using UnityEngine.XR;

namespace AstroDX.Runtime
{
	/// <summary>
	///     Allocation-free XR controller haptic feedback helper for maimai DX hits, slides, and UI.
	///     Safely no-ops when XR devices are inactive or do not support impulse haptics.
	/// </summary>
	public static class XrHaptics
	{
		static InputDevice _leftDevice;
		static InputDevice _rightDevice;

		public static void Pulse(XRNode node, float amplitude, float durationSeconds)
		{
			if (amplitude <= 0.001f || durationSeconds <= 0.001f)
				return;

			InputDevice device = GetController(node);
			if (!device.isValid)
				return;

			if (device.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
				device.SendHapticImpulse(0u, Mathf.Clamp01(amplitude), Mathf.Clamp(durationSeconds, 0.005f, 0.25f));
		}

		public static void PulseForSensor(int sensorId, ulong leftHeld, ulong rightHeld, float amplitude, float durationSeconds)
		{
			if (sensorId < 0 || sensorId >= BoardLayout.SensorCount)
				return;

			ulong bit = 1UL << sensorId;
			bool left = (leftHeld & bit) != 0;
			bool right = (rightHeld & bit) != 0;

			if (left)
				Pulse(XRNode.LeftHand, amplitude, durationSeconds);
			if (right)
				Pulse(XRNode.RightHand, amplitude, durationSeconds);
			if (!left && !right)
			{
				// Fallback when contact already released or keyboard/unclassified source triggered.
				if (leftHeld != 0UL)
					Pulse(XRNode.LeftHand, amplitude, durationSeconds);
				if (rightHeld != 0UL)
					Pulse(XRNode.RightHand, amplitude, durationSeconds);
			}
		}

		public static void PulseJudgement(in Judgement judgement, int sensorId, ulong leftHeld, ulong rightHeld, bool enabled)
		{
			if (!enabled || judgement.Grade == JudgeGrade.Miss)
				return;

			float amplitude;
			float duration;

			if ((judgement.Flags & NoteFlags.Break) != 0)
			{
				amplitude = 0.75f;
				duration = 0.045f;
			}
			else if ((judgement.Flags & NoteFlags.Ex) != 0)
			{
				amplitude = 0.55f;
				duration = 0.032f;
			}
			else if (judgement.Kind == NoteKind.Slide)
			{
				amplitude = 0.35f;
				duration = 0.028f;
			}
			else if (judgement.Kind == NoteKind.Touch || judgement.Kind == NoteKind.TouchHold)
			{
				amplitude = 0.30f;
				duration = 0.020f;
			}
			else
			{
				amplitude = 0.40f;
				duration = 0.024f;
			}

			PulseForSensor(sensorId, leftHeld, rightHeld, amplitude, duration);
		}

		public static void PulseUi(int rayId, bool isClick, bool enabled)
		{
			if (!enabled)
				return;

			XRNode node = rayId == 0 ? XRNode.LeftHand : XRNode.RightHand;
			Pulse(node, isClick ? 0.28f : 0.10f, isClick ? 0.018f : 0.010f);
		}

		static InputDevice GetController(XRNode node)
		{
			if (node == XRNode.LeftHand)
			{
				if (!_leftDevice.isValid)
					_leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
				return _leftDevice;
			}

			if (!_rightDevice.isValid)
				_rightDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
			return _rightDevice;
		}
	}
}
