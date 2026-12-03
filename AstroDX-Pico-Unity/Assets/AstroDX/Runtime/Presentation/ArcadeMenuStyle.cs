using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	internal static class ArcadeMenuStyle
	{
		// ---- Menu palette ---------------------------------------------------------------
		// The colors are mutable so ApplyPalette can retheme the arcade menu before it is
		// built: kind 0 keeps the original deep-blue look, kind 1 uses the official DX
		// scheme (paper-white background, maimai pink #FF5F9E primary, teal #2AB7CA
		// accent, dark navy ink). Changing the setting in-game takes effect on the next
		// launch, because the menu builds its panels once at startup.
		public const int PaletteStandard = 0;
		public const int PaletteOfficialDx = 1;

		/// <summary>Menu palette currently applied (see <see cref="ApplyPalette"/>).</summary>
		public static int PaletteKind { get; private set; } = PaletteStandard;

		static readonly Color StandardInk = new Color32(26, 38, 85, 255);
		static readonly Color StandardMuted = new Color32(70, 87, 128, 255);
		static readonly Color StandardBlue = new Color32(36, 79, 187, 255);
		static readonly Color StandardCyan = new Color32(126, 234, 248, 255);
		static readonly Color StandardPaper = new Color32(255, 254, 250, 255);
		static readonly Color StandardTint = new Color32(236, 246, 255, 255);
		static readonly Color StandardLilac = new Color32(224, 219, 255, 255);
		static readonly Color StandardPink = new Color32(251, 192, 228, 255);
		static readonly Color StandardYellow = new Color32(255, 220, 85, 255);

		public static Color Ink = StandardInk;
		public static Color Muted = StandardMuted;
		public static Color Blue = StandardBlue;
		public static Color Cyan = StandardCyan;
		public static Color Paper = StandardPaper;
		public static Color Tint = StandardTint;
		public static Color Lilac = StandardLilac;
		public static Color Pink = StandardPink;
		public static Color Yellow = StandardYellow;
		public static Color White = Color.white;

		/// <summary>
		///     Recolors every static style color for the menu palette: 0 restores the
		///     standard deep-blue values, 1 applies the official DX pink/white/cyan set,
		///     any other value falls back to standard. Call before the menu is built
		///     (AstroDXApp does this right after loading settings); panels built earlier
		///     keep the palette they were painted with.
		/// </summary>
		public static void ApplyPalette(int kind)
		{
			PaletteKind = kind == PaletteOfficialDx ? PaletteOfficialDx : PaletteStandard;
			bool official = PaletteKind == PaletteOfficialDx;
			Ink    = official ? new Color32(31, 42, 91, 255) : StandardInk;
			Muted  = official ? new Color32(92, 106, 138, 255) : StandardMuted;
			Blue   = official ? new Color32(255, 95, 158, 255) : StandardBlue;   // maimai pink #FF5F9E
			Cyan   = official ? new Color32(42, 183, 202, 255) : StandardCyan;   // official teal #2AB7CA
			Paper  = official ? new Color32(255, 255, 255, 255) : StandardPaper; // paper white
			Tint   = official ? new Color32(255, 240, 246, 255) : StandardTint;  // soft pink wash
			Lilac  = official ? new Color32(224, 247, 250, 255) : StandardLilac; // soft cyan wash
			Pink   = official ? new Color32(255, 209, 229, 255) : StandardPink;
			Yellow = official ? new Color32(255, 214, 92, 255) : StandardYellow;
			White  = Color.white;
		}

		static Sprite _rounded;
		static Texture2D _cabinetSongSky;

		public static Texture2D CabinetSongSky()
		{
			if (_cabinetSongSky != null) return _cabinetSongSky;
			const int width = 432, height = 170;
			var pixels = new Color32[width * height];
			var horizon = new Color(1f, 0.92f, 0.75f);
			var blush = new Color(1f, 0.79f, 0.87f);
			var high = new Color(0.43f, 0.90f, 0.94f);
			var cloud = new Color(1f, 0.99f, 0.95f);
			var cloudEdge = new Color(0.98f, 0.75f, 0.83f);
			Vector4[] banks =
			{
				new(-365, 139, 118, 57), new(-309, 150, 72, 61), new(-251, 128, 92, 55),
				new(211, 124, 90, 56), new(258, 148, 74, 63), new(311, 154, 121, 66),
				new(-302, 240, 73, 24), new(-248, 253, 61, 25), new(-200, 237, 84, 29)
			};
			for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++)
			{
				float px = (x + 0.5f - width * 0.5f) * 2f;
				float py = 100f + (y + 0.5f) * 2f;
				float altitude = (py - 100f) / 330f;
				var tint = Color.Lerp(horizon, blush, Mathf.SmoothStep(0f, 1f, altitude * 2.5f));
				tint = Color.Lerp(tint, high, Mathf.SmoothStep(0f, 1f, (altitude - 0.35f) * 1.9f));
				float cloudDistance = float.PositiveInfinity;
				foreach (var bank in banks)
				{
					float dx = (px - bank.x) / bank.z;
					float dy = (py - bank.y) / bank.w;
					cloudDistance = Mathf.Min(cloudDistance, dx * dx + dy * dy);
				}
				tint = Color.Lerp(tint, cloudEdge, Mathf.Clamp01((1.025f - cloudDistance) * 24f));
				tint = Color.Lerp(tint, cloud, Mathf.Clamp01((0.98f - cloudDistance) * 28f));
				tint.a = Mathf.Clamp01((430f - Mathf.Sqrt(px * px + py * py)) * 0.5f);
				pixels[y * width + x] = tint;
			}
			_cabinetSongSky = new Texture2D(width, height, TextureFormat.RGBA32, false)
			{
				name = "CN2026 song carousel pastel sky",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			_cabinetSongSky.SetPixels32(pixels);
			_cabinetSongSky.Apply(false, true);
			return _cabinetSongSky;
		}

		static Texture2D _cabinetSongHorizon;

		public static Texture2D CabinetSongHorizon()
		{
			if (_cabinetSongHorizon != null) return _cabinetSongHorizon;
			const int width = 432, height = 270;
			var pixels = new Color32[width * height];
			var floor = new Color(1f, 0.97f, 0.88f);
			var cloud = new Color(1f, 0.995f, 0.95f);
			var outline = new Color(0.99f, 0.79f, 0.81f);
			Color[] rainbow = {
				new(0.55f, 0.78f, 0.96f), new(0.66f, 0.88f, 0.66f), new(1f, 0.92f, 0.54f),
				new(1f, 0.84f, 0.56f), new(0.99f, 0.71f, 0.72f)
			};
			Vector4[] banks = {
				new(-335, -304, 75, 48), new(-280, -330, 83, 62), new(-228, -351, 82, 56),
				new(-135, -408, 110, 66), new(2, -438, 110, 74), new(122, -408, 105, 69),
				new(227, -356, 85, 54), new(276, -324, 88, 57), new(335, -311, 78, 63)
			};
			for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++)
			{
				float px = (x + 0.5f - width * 0.5f) * 2f;
				float py = -430f + (y + 0.5f) * 2f;
				float radial = Mathf.Sqrt(px * px + (py + 429f) * (py + 429f));
				int band = Mathf.FloorToInt((radial - 277f) / 13f);
				var tint = py > -429f && (uint)band < (uint)rainbow.Length ? rainbow[band] : floor;
				float distance = float.PositiveInfinity;
				foreach (var bank in banks)
				{
					float dx = (px - bank.x) / bank.z;
					float dy = (py - bank.y) / bank.w;
					distance = Mathf.Min(distance, dx * dx + dy * dy);
				}
				tint = Color.Lerp(tint, outline, Mathf.Clamp01((1.03f - distance) * 24f));
				tint = Color.Lerp(tint, cloud, Mathf.Clamp01((0.96f - distance) * 24f));
				tint.a = Mathf.Clamp01((430f - Mathf.Sqrt(px * px + py * py)) * 0.5f);
				pixels[y * width + x] = tint;
			}
			_cabinetSongHorizon = new Texture2D(width, height, TextureFormat.RGBA32, false)
			{
				name = "CN2026 song carousel rainbow horizon",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			_cabinetSongHorizon.SetPixels32(pixels);
			_cabinetSongHorizon.Apply(false, true);
			return _cabinetSongHorizon;
		}

		static Texture2D _cabinetResultRainbow;

		public static Texture2D CabinetResultRainbow()
		{
			if (_cabinetResultRainbow != null) return _cabinetResultRainbow;
			const int size = 460;
			var pixels = new Color32[size * size];
			Color[] palette = { new(0.47f, 0.87f, 0.99f), new(0.80f, 0.65f, 1f),
				new(1f, 0.68f, 0.83f), new(1f, 0.86f, 0.47f), new(1f, 0.98f, 0.72f) };
			for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
			{
				float px = x + 0.5f - size * 0.5f, py = y + 0.5f - size * 0.5f;
				float distance = Mathf.Abs(px - py) / size;
				float band = Mathf.Clamp((1f - distance * 1.65f) * 4f, 0f, 3.999f);
				int index = (int)band;
				var tint = Color.Lerp(palette[index], palette[index + 1], band - index);
				int tileX = x / 22, tileY = y / 22;
				int hash = (tileX * 73 ^ tileY * 193) & 31;
				if (hash < 9 && Mathf.Abs(x % 22 - 11) + Mathf.Abs(y % 22 - 11) < 2 + hash % 3)
					tint = Color.Lerp(tint, Color.white, 0.48f);
				tint.a = Mathf.Clamp01(221f - Mathf.Sqrt(px * px + py * py));
				pixels[y * size + x] = tint;
			}
			_cabinetResultRainbow = new Texture2D(size, size, TextureFormat.RGBA32, false)
			{
				name = "CN2026 result disc rainbow",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			_cabinetResultRainbow.SetPixels32(pixels);
			_cabinetResultRainbow.Apply(false, true);
			return _cabinetResultRainbow;
		}

		static Texture2D _backgroundStandard;
		static Texture2D _backgroundOfficial;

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

		public static void ShapeNavigationButton(Button button, bool circular)
		{
			var image = (Image)button.targetGraphic;
			var sprite = circular ? ProceduralArt.Get(ProceduralArt.Shape.Circle) : RoundedSprite();
			if (image.sprite == sprite) return;
			image.sprite = sprite;
			image.type = circular ? Image.Type.Simple : Image.Type.Sliced;
			image.rectTransform.sizeDelta = circular ? new Vector2(67f, 67f) : new Vector2(75f, 62f);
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

		/// <summary>
		///     Procedural backdrop for the active palette. Each palette caches its own
		///     texture: the official DX one is brighter — a paper-white field with light
		///     pink and cyan washes instead of the deep-blue lavender/peach washes.
		/// </summary>
		static Texture2D BackgroundTexture()
		{
			if (PaletteKind == PaletteOfficialDx)
			{
				if (_backgroundOfficial == null)
					_backgroundOfficial = BuildBackgroundTexture(true);
				return _backgroundOfficial;
			}

			if (_backgroundStandard == null)
				_backgroundStandard = BuildBackgroundTexture(false);
			return _backgroundStandard;
		}

		static Texture2D BuildBackgroundTexture(bool official)
		{
			const int width = 800;
			const int height = 450;
			// Band layout is shared; only the colors differ per palette. The official set
			// keeps the same diagonal washes but lifts everything toward paper white with
			// pink/cyan accents so the frame matches the lighter official DX cards.
			var fill = official ? new Color32(255, 252, 254, 255) : new Color32(222, 249, 250, 255);
			var bandTop = official ? new Color32(219, 245, 248, 255) : new Color32(230, 223, 255, 255);
			var bandBottom = official ? new Color32(255, 231, 241, 255) : new Color32(255, 223, 240, 255);
			var accent = official ? new Color32(255, 173, 207, 255) : new Color32(255, 240, 168, 255);
			var dots = official ? new Color32(174, 226, 234, 255) : new Color32(177, 222, 243, 255);
			var pixels = new Color32[width * height];
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int diagonal = x + y * 2;
					Color32 color = diagonal < 280 ? bandTop : diagonal > 1360 ? bandBottom : fill;
					if (diagonal is >= 279 and < 301 || diagonal is >= 1336 and < 1361)
						color = accent;
					int dx = x % 22 - 11;
					int dy = y % 22 - 11;
					if (dx * dx + dy * dy < 6 && (x < 134 || x > 676))
						color = dots;
					pixels[y * width + x] = color;
				}
			}

			var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
			{
				name = official ? "AstroDX Arcade Backdrop Official" : "AstroDX Arcade Backdrop",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			return texture;
		}
	}
}
