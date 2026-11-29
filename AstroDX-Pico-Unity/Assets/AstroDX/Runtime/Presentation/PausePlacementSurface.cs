using UnityEngine;
using UnityEngine.EventSystems;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Pause-button layout editor behind the settings page. Direct-touch routing presses and
	///     drags (see <see cref="MenuTouchRouter"/>); a desktop mouse click and drag behaves the same.
	///     <para>
	///     A press that does not travel is a click: the preview jumps under the fingertip. A press that
	///     travels grabs the preview once and drags it by the grab offset, so a finger that lands
	///     anywhere on the 240 x 72 marker does not teleport it. The grabbed marker is lit for the
	///     whole drag. Releasing stores the position for <see cref="HudUi"/>; a release between
	///     controls puts it back where the drag began.
	///     </para>
	/// </summary>
	public sealed class PausePlacementSurface : MonoBehaviour,
		IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler
	{
		/// <summary>Extra travel (canvas pixels) before a press becomes a drag.</summary>
		public const float DragThresholdPixels = 10f;

		public RectTransform Marker = null;

		/// <summary>Lit while a finger or ray is dragging the preview.</summary>
		public bool Dragging { get; private set; }

		Vector2 _pressPoint;
		Vector2 _pressAnchor;
		bool _dragOnPage;

		public void OnPointerDown(PointerEventData data)
		{
			if (Marker == null)
				return;

			Dragging = false;
			_dragOnPage = false;
			_pressAnchor = Marker.anchoredPosition;
			TryPagePoint(data, out _pressPoint);
		}

		/// <summary>A press that did not travel past the threshold is treated as a click.</summary>
		public void OnPointerUp(PointerEventData data)
		{
			if (Dragging)
				return;

			Place(data);
			Save();
		}

		public void OnDrag(PointerEventData data)
		{
			if (Marker == null || !TryPagePoint(data, out Vector2 point))
				return;

			Dragging = true;
			_dragOnPage = true;
			Marker.anchoredPosition = ClampToPage((RectTransform)transform, Marker.rect.size,
				_pressAnchor + (point - _pressPoint));
		}

		public void OnEndDrag(PointerEventData data)
		{
			if (!Dragging)
				return;

			// A release between controls is a mis-drop, not a move: keep the last good position. The
			// release point itself sits off the tilted page plane (the pointer lifts towards the
			// player), so judge the drop by the last point that actually projected onto the page.
			if (!_dragOnPage)
				Marker.anchoredPosition = _pressAnchor;

			Dragging = false;
			_dragOnPage = false;
			Save();
		}

		void Place(PointerEventData data)
		{
			if (Marker == null || !TryPagePoint(data, out Vector2 point))
				return;

			Marker.anchoredPosition = ClampToPage((RectTransform)transform, Marker.rect.size, point);
		}

		/// <summary>A pointer position in the page's anchoredPosition units, or false off the page.</summary>
		bool TryPagePoint(PointerEventData data, out Vector2 point)
		{
			point = default;
			var page = (RectTransform)transform;
			Canvas canvas = GetComponentInParent<Canvas>();
			Camera camera = data.pressEventCamera != null
				? data.pressEventCamera
				: data.enterEventCamera != null
					? data.enterEventCamera
					: canvas != null ? canvas.worldCamera : null;
			return RectTransformUtility.ScreenPointToLocalPointInRectangle(page, data.position, camera, out point);
		}

		/// <summary>
		///     Keeps a marker of <paramref name="markerSize"/> fully inside the page; <c>Max</c> guards a
		///     marker larger than the page, whose negative limit would otherwise flip the clamp.
		/// </summary>
		static Vector2 ClampToPage(RectTransform page, Vector2 markerSize, Vector2 anchor)
		{
			Vector2 limit = Vector2.Max(Vector2.zero, (page.rect.size - markerSize) * 0.5f);
			return new Vector2(Mathf.Clamp(anchor.x, -limit.x, limit.x), Mathf.Clamp(anchor.y, -limit.y, limit.y));
		}

		void Save()
		{
			if (Marker == null)
				return;
			PlayerPrefs.SetFloat("AstroDX.PauseX", Marker.anchoredPosition.x);
			PlayerPrefs.SetFloat("AstroDX.PauseY", Marker.anchoredPosition.y);
			PlayerPrefs.Save();
		}
	}
}
