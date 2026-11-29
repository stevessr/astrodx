using UnityEngine;
using UnityEngine.EventSystems;

namespace AstroDX.Runtime.Presentation
{
	// Direct-touch routing emits pointer clicks; desktop pointers also support dragging.
	public sealed class PausePlacementSurface : MonoBehaviour, IPointerClickHandler, IDragHandler, IEndDragHandler
	{
		public RectTransform Marker;
		public void OnPointerClick(PointerEventData data) { Place(data); Save(); }
		public void OnDrag(PointerEventData data) => Place(data);
		public void OnEndDrag(PointerEventData data) { Place(data); Save(); }

		void Place(PointerEventData data)
		{
			var surface = (RectTransform)transform;
			if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(surface, data.position,
				GetComponentInParent<Canvas>().worldCamera, out var point)) return;
			Vector2 limit = (surface.rect.size - Marker.rect.size) * 0.5f;
			Marker.anchoredPosition = new Vector2(Mathf.Clamp(point.x, -limit.x, limit.x),
				Mathf.Clamp(point.y, -limit.y, limit.y));
		}

		void Save()
		{
			PlayerPrefs.SetFloat("AstroDX.PauseX", Marker.anchoredPosition.x);
			PlayerPrefs.SetFloat("AstroDX.PauseY", Marker.anchoredPosition.y);
			PlayerPrefs.Save();
		}
	}
}
