using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Helpers for constructing the worldspace UGUI hierarchy programmatically: panels, labels,
	///     buttons with pooled row reuse. Construction happens once at startup (bounded allocation);
	///     interaction is handled by InputSystemUIInputModule (desktop mouse/touch) and MenuTouchRouter
	///     (fingertips and controller bodies touching the cabinet panel directly).
	/// </summary>
	public static class UiBuilder
	{
		public static RectTransform CreateRect(Transform parent, string name)
		{
			var go = new GameObject(name, typeof(RectTransform));
			var rt = (RectTransform)go.transform;
			rt.SetParent(parent, false);
			rt.anchorMin = new Vector2(0.5f, 0.5f);
			rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot     = new Vector2(0.5f, 0.5f);
			return rt;
		}

		public static Image CreatePanel(Transform parent, string name, in Color color, Vector2 size, Vector2 anchoredPos)
		{
			var rt = CreateRect(parent, name);
			rt.sizeDelta        = size;
			rt.anchoredPosition = anchoredPos;

			var image = rt.gameObject.AddComponent<Image>();
			image.sprite = ProceduralArt.Get(ProceduralArt.Shape.Square);
			image.type   = Image.Type.Sliced;
			image.color  = color;
			image.raycastTarget = true;
			return image;
		}

		public static Text CreateLabel(Transform parent, string name, string text, int fontSize, TextAnchor anchor,
		                               Vector2 size, Vector2 anchoredPos, in Color color)
		{
			var rt = CreateRect(parent, name);
			rt.sizeDelta        = size;
			rt.anchoredPosition = anchoredPos;

			var label = rt.gameObject.AddComponent<Text>();
			label.font      = UiTheme.Font;
			label.fontSize  = fontSize;
			label.alignment = anchor;
			label.color     = color;
			label.text      = text;
			label.horizontalOverflow = HorizontalWrapMode.Wrap;
			label.verticalOverflow   = VerticalWrapMode.Truncate;
			label.raycastTarget = false;
			return label;
		}

		public static Button CreateButton(Transform parent, string name, string label, Vector2 size, Vector2 anchoredPos,
		                                  Action onClick, int fontSize = 40)
		{
			var rt = CreateRect(parent, name);
			rt.sizeDelta        = size;
			rt.anchoredPosition = anchoredPos;

			var image = rt.gameObject.AddComponent<Image>();
			image.sprite = ProceduralArt.Get(ProceduralArt.Shape.Square);
			image.type   = Image.Type.Sliced;
			image.color  = UiTheme.ButtonNormal;

			var button = rt.gameObject.AddComponent<Button>();
			button.targetGraphic = image;

			var colors = button.colors;
			colors.normalColor      = Color.white;
			colors.highlightedColor = new Color(1.35f, 1.35f, 1.5f, 1f);
			colors.pressedColor     = new Color(1.6f, 1.7f, 2.0f, 1f);
			colors.selectedColor    = Color.white;
			colors.fadeDuration     = 0.05f;
			button.colors = colors;

			var text = CreateLabel(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, size, Vector2.zero, UiTheme.TextPrimary);
			text.raycastTarget = false;

			if (onClick != null)
				button.onClick.AddListener(() => onClick());

			return button;
		}

		/// <summary>Sets button label text (row reuse).</summary>
		public static void SetButtonLabel(Button button, string text)
		{
			var label = button.GetComponentInChildren<Text>();
			if (label != null && label.text != text)
				label.text = text;
		}

		/// <summary>Marks a button as the current selection (used for difficulty / skin rows).</summary>
		public static void SetButtonSelected(Button button, bool selected)
		{
			var image = button.targetGraphic as Image;
			if (image != null)
				image.color = selected ? UiTheme.ButtonHighlight : UiTheme.ButtonNormal;
		}

		public static void SetActive(GameObject go, bool active)
		{
			if (go.activeSelf != active)
				go.SetActive(active);
		}
	}
}
