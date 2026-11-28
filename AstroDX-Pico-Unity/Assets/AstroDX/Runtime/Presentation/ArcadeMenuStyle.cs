using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	internal static class ArcadeMenuStyle
	{
		public static readonly Color Ink = new Color32(26, 38, 85, 255);
		public static readonly Color Muted = new Color32(70, 87, 128, 255);
		public static readonly Color Blue = new Color32(36, 79, 187, 255);
		public static readonly Color Cyan = new Color32(126, 234, 248, 255);
		public static readonly Color Paper = new Color32(255, 254, 250, 255);
		public static readonly Color Tint = new Color32(236, 246, 255, 255);
		public static readonly Color Lilac = new Color32(224, 219, 255, 255);
		public static readonly Color Pink = new Color32(251, 192, 228, 255);
		public static readonly Color Yellow = new Color32(255, 220, 85, 255);
		public static readonly Color White = Color.white;

		static Sprite _rounded;
		static Texture2D _background;

		public static Image Panel(Transform parent, string name, Color color, Vector2 size, Vector2 position)
		{
			var image = UiBuilder.CreatePanel(parent, name, color, size, position);
			image.sprite = RoundedSprite();
			image.type = Image.Type.Sliced;
			image.raycastTarget = false;
			return image;
		}

		public static void Frame(RectTransform panel)
		{
			var background = UiBuilder.CreateRect(panel, "ArcadeBackdrop");
			background.sizeDelta = new Vector2(1568f, 868f);
			var graphic = background.gameObject.AddComponent<RawImage>();
			graphic.texture = BackgroundTexture();
			graphic.raycastTarget = false;
			Panel(panel, "HeaderStripe", Cyan, new Vector2(1510f, 102f), new Vector2(0f, 367f));
			Panel(panel, "HeaderRule", Blue, new Vector2(1510f, 7f), new Vector2(0f, 308f));
		}

		public static Image Circle(Transform parent, string name, Color color, float diameter, Vector2 position)
		{
			var image = UiBuilder.CreatePanel(parent, name, color, new Vector2(diameter, diameter), position);
			image.sprite = ProceduralArt.Get(ProceduralArt.Shape.Circle);
			image.type = Image.Type.Simple;
			image.raycastTarget = false;
			return image;
		}

		public static Text Display(Transform parent, string name, string value, int fontSize, TextAnchor anchor,
			Vector2 size, Vector2 position, Color color, int minSize = 0)
		{
			var text = UiBuilder.CreateLabel(parent, name, value, fontSize, anchor, size, position, color);
			text.supportRichText = false;
			text.fontStyle = FontStyle.Bold;
			if (minSize > 0)
			{
				text.resizeTextForBestFit = true;
				text.resizeTextMinSize = minSize;
				text.resizeTextMaxSize = fontSize;
			}
			return text;
		}

		public static Button Button(Transform parent, string name, string caption, Vector2 size, Vector2 position,
			Action action, int fontSize = 38)
		{
			var button = UiBuilder.CreateButton(parent, name, caption, size, position, action, fontSize);
			var image = (Image)button.targetGraphic;
			image.sprite = RoundedSprite();
			image.type = Image.Type.Sliced;
			var shadow = image.gameObject.AddComponent<Shadow>();
			shadow.effectColor = new Color(0.09f, 0.13f, 0.34f, 0.35f);
			shadow.effectDistance = new Vector2(0f, -4f);
			var colors = button.colors;
			colors.highlightedColor = new Color(0.91f, 0.96f, 1f);
			colors.pressedColor = new Color(0.74f, 0.84f, 0.98f);
			colors.disabledColor = new Color(0.63f, 0.70f, 0.8f, 0.56f);
			button.colors = colors;
			var label = button.transform.Find("Label").GetComponent<Text>();
			label.fontStyle = FontStyle.Bold;
			label.supportRichText = false;
			label.rectTransform.sizeDelta = new Vector2(size.x - 16f, size.y - 4f);
			label.resizeTextForBestFit = true;
			label.resizeTextMinSize = Math.Max(18, fontSize - 10);
			label.resizeTextMaxSize = fontSize;
			Paint(button, Paper, Ink);
			return button;
		}

		public static void Paint(Button button, Color background, Color text)
		{
			button.targetGraphic.color = background;
			button.transform.Find("Label").GetComponent<Text>().color = text;
		}

		public static void SetSelected(Button button, bool selected)
		{
			Paint(button, selected ? Blue : Paper, selected ? White : Ink);
		}

		static Sprite RoundedSprite()
		{
			if (_rounded != null)
				return _rounded;

			const int size = 64;
			const int radius = 24;
			var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
			{
				name = "AstroDX Arcade Rounded Frame",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			var pixels = new Color32[size * size];
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius));
					float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius));
					byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy)));
					pixels[y * size + x] = new Color32(255, 255, 255, alpha);
				}
			}
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			_rounded = Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f,
				100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
			return _rounded;
		}

		static Texture2D BackgroundTexture()
		{
			if (_background != null)
				return _background;

			const int width = 800;
			const int height = 450;
			var fill = new Color32(222, 249, 250, 255);
			var purple = new Color32(230, 223, 255, 255);
			var peach = new Color32(255, 223, 240, 255);
			var accent = new Color32(255, 240, 168, 255);
			var dots = new Color32(177, 222, 243, 255);
			var pixels = new Color32[width * height];
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int diagonal = x + y * 2;
					Color32 color = diagonal < 280 ? purple : diagonal > 1360 ? peach : fill;
					if (diagonal is >= 279 and < 301 || diagonal is >= 1336 and < 1361)
						color = accent;
					int dx = x % 22 - 11;
					int dy = y % 22 - 11;
					if (dx * dx + dy * dy < 6 && (x < 134 || x > 676))
						color = dots;
					pixels[y * width + x] = color;
				}
			}

			_background = new Texture2D(width, height, TextureFormat.RGBA32, false)
			{
				name = "AstroDX Arcade Backdrop",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			_background.SetPixels32(pixels);
			_background.Apply(false, true);
			return _background;
		}
	}
}
