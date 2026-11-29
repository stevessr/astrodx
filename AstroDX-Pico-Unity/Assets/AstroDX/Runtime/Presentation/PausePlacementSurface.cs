using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Pause-button layout editor behind the settings page. Direct-touch routing presses and drags
	///     (see <see cref="MenuTouchRouter" />); a desktop mouse click and drag behaves the same.
	///     <para>
	///     A press on the board that does not travel is a tap: the preview jumps under the fingertip. A
	///     press on the preview that travels grabs it once and drags it by the grab offset, so a finger
	///     that lands anywhere on the 240 x 72 marker does not teleport it. The grabbed marker is lit for
	///     the whole drag. Releasing stores the position for <see cref="HudUi" />; a press on the page
	///     chrome outside the board is not a placement.
	///     </para>
	///     <para>
	///     The marker lives in <see cref="Content" />, the in-play HUD drawn at a smaller scale, so its
	///     anchoredPosition is exactly the HUD position the pause button uses. The preset cells, sliders
	///     and − / + nudges in the control panel drive that same marker through <see cref="SetPosition" />.
	///     </para>
	/// </summary>
	public sealed class PausePlacementSurface : MonoBehaviour,
		IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler
	{
		/// <summary>Extra travel (canvas pixels) before a press becomes a drag.</summary>
		public const float DragThresholdPixels = 10f;

		public RectTransform Marker;

		/// <summary>Rect whose local space the marker moves in; the page itself when unset.</summary>
		public RectTransform Content;

		/// <summary>Raised with the new position whenever the marker moves: drag, tap, preset, slider, reset.</summary>
		public Action<Vector2> PositionChanged;

		/// <summary>Lit while a finger or ray is dragging the preview.</summary>
		public bool Dragging { get; private set; }

		Vector2 _pressPoint;
		Vector2 _pressAnchor;
		bool _grabbed;
		Image _markerImage;
		Color _markerColor = Color.white;

		/// <summary>The marker's saved HUD position in design units from the canvas centre.</summary>
		public Vector2 Position => Marker != null ? Marker.anchoredPosition : PausePlacement.Default;

		RectTransform Space => Content != null ? Content : (RectTransform)transform;

		/// <summary>Shows the saved position on the board; called when the editor opens.</summary>
		public void Load()
		{
			if (Marker == null)
				return;

			Marker.anchoredPosition = PausePlacement.Current;
			PositionChanged?.Invoke(Marker.anchoredPosition);
		}

		/// <summary>Moves the preview and remembers it: presets, sliders, − / + nudges and reset.</summary>
		/// <param name="commit">False while a drag or slider is still streaming; the release flushes once.</param>
		public void SetPosition(Vector2 position, bool commit = true)
		{
			if (Marker == null)
				return;

			Vector2 placed = PausePlacement.Clamp(position);
			Marker.anchoredPosition = placed;
			PausePlacement.Store(placed);
			if (commit)
				PausePlacement.Commit();
			PositionChanged?.Invoke(placed);
		}

		/// <summary>Shifts the preview by one small step (the − / + buttons).</summary>
		public void Nudge(Vector2 delta) => SetPosition(Position + delta);

		/// <summary>Puts the preview back where the button ships.</summary>
		public void ResetPosition() => SetPosition(PausePlacement.Default);

		public void OnPointerDown(PointerEventData data)
		{
			if (Marker == null)
				return;

			// Only a press that lands on the marker may drag it; a press on the board is a tap that will
			// place the marker when it lifts.
			_grabbed = TrySpacePoint(data, out _pressPoint) &&
						Marker.rect.Contains(_pressPoint - Marker.anchoredPosition);
			if (!_grabbed)
				return;

			Dragging = false;
			_pressAnchor = Marker.anchoredPosition;
			SetLit(true);
		}

		/// <summary>A press that did not travel past the threshold is treated as a tap.</summary>
		public void OnPointerUp(PointerEventData data)
		{
			if (Dragging)
				return;

			SetLit(false);
			if (!TrySpacePoint(data, out Vector2 point) || !Space.rect.Contains(point))
				return;

			SetPosition(point);
		}

		public void OnDrag(PointerEventData data)
		{
			if (!_grabbed || !TrySpacePoint(data, out Vector2 point))
				return;

			Dragging = true;
			SetPosition(_pressAnchor + (point - _pressPoint), commit: false);
		}

		/// <summary>
		///     Ends the drag and flushes the saved position. A release that no longer projects onto the board
		///     is a mis-drop, not a move: the last good position stays.
		/// </summary>
		public void OnEndDrag(PointerEventData data)
		{
			if (!Dragging)
				return;

			Dragging = false;
			_grabbed = false;
			SetLit(false);
			PausePlacement.Commit();
		}

		/// <summary>Lights the grabbed marker so the finger that found it can see what it holds.</summary>
		void SetLit(bool lit)
		{
			if (Marker == null)
				return;

			if (_markerImage == null)
			{
				_markerImage = Marker.GetComponent<Image>();
				if (_markerImage == null)
					return;
				_markerColor = _markerImage.color;
			}

			_markerImage.color = lit
				? Color.Lerp(_markerColor, new Color(0.30f, 0.72f, 1f, 1f), 0.55f)
				: _markerColor;
		}

		/// <summary>A pointer position in the board's anchoredPosition units, or false off the board.</summary>
		bool TrySpacePoint(PointerEventData data, out Vector2 point)
		{
			point = default;
			Canvas canvas = GetComponentInParent<Canvas>();
			Camera camera = data.pressEventCamera != null
				? data.pressEventCamera
				: data.enterEventCamera != null
					? data.enterEventCamera
					: canvas != null ? canvas.worldCamera : null;

			return RectTransformUtility.ScreenPointToLocalPointInRectangle(Space, data.position, camera, out point);
		}
	}
}
