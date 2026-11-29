using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     One drag track of the pause layout editor: pressing anywhere on the track jumps the knob there
	///     and dragging follows the fingertip, the controller ray or the desktop mouse.
	///     <para>
	///     A UGUI <c>Slider</c> would ask the input module for a press camera and run its own event
	///     plumbing, and the direct-touch router provides neither; this track projects the pointer itself
	///     onto its own rect, so all three pointers drive it the same way.
	///     </para>
	/// </summary>
	public sealed class PausePlacementSlider : MonoBehaviour,
		IPointerDownHandler, IPointerUpHandler, IDragHandler, IPointerClickHandler
	{
		public RectTransform Knob;
		public RectTransform Fill;

		public float Min = -1f;
		public float Max = 1f;

		/// <summary>Raised on every change, while the finger or ray is still on the track.</summary>
		public Action<float> ValueChanged;

		/// <summary>Raised when the pointer lifts, so the caller persists once per interaction.</summary>
		public Action Committed;

		public float Value { get; private set; }

		public void OnPointerDown(PointerEventData data) => Apply(data);

		public void OnDrag(PointerEventData data) => Apply(data);

		/// <summary>A controller-ray click lands on release; a fingertip already jumped on pointer down.</summary>
		public void OnPointerClick(PointerEventData data) => Apply(data);

		public void OnPointerUp(PointerEventData data) => Committed?.Invoke();

		/// <summary>Sets the value and moves the knob without raising <see cref="ValueChanged" />.</summary>
		public void SetValue(float value)
		{
			Value = Mathf.Clamp(value, Min, Max);
			Layout();
		}

		void Apply(PointerEventData data)
		{
			var track = (RectTransform)transform;
			Camera camera = data.pressEventCamera;
			if (camera == null)
			{
				Canvas canvas = GetComponentInParent<Canvas>();
				camera = canvas != null ? canvas.worldCamera : null;
			}

			if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(track, data.position, camera, out Vector2 local))
				return;

			Rect rect = track.rect;
			if (rect.width <= 0f)
				return;

			float t = (local.x - rect.xMin) / rect.width;
			float next = Mathf.Lerp(Min, Max, Mathf.Clamp01(t));
			if (Mathf.Abs(next - Value) < 0.001f)
				return;

			SetValue(next);
			ValueChanged?.Invoke(Value);
		}

		void Layout()
		{
			var track = (RectTransform)transform;
			Rect rect = track.rect;
			float t = Max > Min ? Mathf.InverseLerp(Min, Max, Value) : 0f;

			if (Knob != null)
				Knob.anchoredPosition = new Vector2(Mathf.Lerp(-rect.width * 0.5f, rect.width * 0.5f, t), 0f);

			if (Fill != null)
				Fill.sizeDelta = new Vector2(rect.width * t, Fill.sizeDelta.y);
		}
	}
}
