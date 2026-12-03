using System;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Original procedural art: runtime-generated 256x256 supersampled sprites for every note family
	///     and UI surface. Uses grayscale luminance shading on white-base textures so
	///     <see cref="SpriteRenderer.color"/> produces crisp outlines and glowing interiors.
	/// </summary>
	public static class ProceduralArt
	{
		public enum Shape
		{
			Circle,
			Ring,
			Star,
			StarSmall,
			Arrow,
			TriangleFan,
			Glow,
			Square,
			Bar,
			TouchPetal,
			RingThin,
			CabinetChevron,
			CabinetHoldCap,
			CabinetFirework
		}

		const int AtlasSize = 1024;
		const int GridColumns = 4;
		const int CellSize = 256;
		const int CellPad = 2;
		const int Resolution = CellSize - CellPad * 2;
		const int SuperSample = 3;

		public static Texture2D AtlasTexture { get; }

		static readonly Sprite[] _sprites;
		static readonly float[] _fill;

		public static float FillFactor(Shape shape) => _fill[(int)shape];

		public static Sprite Get(Shape shape) => _sprites[(int)shape];

		static ProceduralArt()
		{
			var count = Enum.GetValues(typeof(Shape)).Length;
			_sprites = new Sprite[count];
			_fill = new float[count];

			AtlasTexture = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false, false)
			{
				name = "AstroDX.ProceduralAtlas",
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};

			var pixels = new Color32[AtlasSize * AtlasSize];
			var clearWhite = new Color32(255, 255, 255, 0);
			for (var i = 0; i < pixels.Length; i++)
				pixels[i] = clearWhite;

			Pack(pixels, Shape.Circle, 0.98f, (x, y) => CircleTest(x, y) ? 1f : 0f);
			Pack(pixels, Shape.Ring, 0.98f, RingShade);
			Pack(pixels, Shape.Star, 0.98f, StarShade);
			Pack(pixels, Shape.StarSmall, 0.98f, (x, y) => StarShade(x * 1.25f, y * 1.25f));
			Pack(pixels, Shape.Arrow, 0.98f, (x, y) => ArrowTest(x, y) ? 1f : 0f);
			Pack(pixels, Shape.CabinetChevron, 0.98f, (x, y) =>
			{
				float across = Mathf.Abs(x);
				float point = 0.62f - across * 0.90f;
				return across <= 0.80f && y <= point && y >= point - 0.49f ? 1f : 0f;
			});
			Pack(pixels, Shape.CabinetHoldCap, 0.98f, (x, y) =>
			{
				// Pointed ends follow the radial direction; the two side edges stay flat.
				float across = Mathf.Abs(x);
				float along = Mathf.Abs(y);
				float edge = Mathf.Max(across / 0.86f, along + across * 0.58f);
				return edge > 1f ? 0f : edge >= 0.65f ? 1f : 0.20f;
			});
			Pack(pixels, Shape.CabinetFirework, 0.98f, (x, y) =>
			{
				float radius = Mathf.Sqrt(x * x + y * y);
				if (radius < 0.34f || radius > 0.99f) return 0f;
				float angle = Mathf.Atan2(y, x) / (Mathf.PI / 4f);
				float phase = Mathf.Abs(angle - Mathf.Round(angle));
				return radius > 0.80f ? (phase < 0.075f ? 0.85f : 0f)
					: radius < 0.69f && phase < 0.11f ? 1f : 0f;
			});
			Pack(pixels, Shape.TriangleFan, 1.00f, (x, y) => TriangleTest(x, y) ? 1f : 0f);
			Pack(pixels, Shape.Glow, 1.00f, GlowAlpha);
			Pack(pixels, Shape.Square, 1.00f, (x, y) => SquareTest(x, y) ? 1f : 0f);
			Pack(pixels, Shape.Bar, 1.00f, BarAlpha);
			Pack(pixels, Shape.TouchPetal, 0.98f, (x, y) => TouchPetalTest(x, y) ? 1f : 0f);
			Pack(pixels, Shape.RingThin, 0.98f, RingThinShade);

			AtlasTexture.SetPixels32(pixels);
			AtlasTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		}

		delegate float ShadeTest(float x, float y);

		static void Pack(Color32[] atlasPixels, Shape shape, float fill, ShadeTest test)
		{
			var idx = (int)shape;
			var col = idx % GridColumns;
			var row = idx / GridColumns;
			var originX = col * CellSize + CellPad;
			var originY = row * CellSize + CellPad;

			var inv = 1.0f / Resolution;
			var samp = 1.0f / (SuperSample + 1);
			const float sampleNorm = 1f / (SuperSample * SuperSample);

			for (var py = 0; py < Resolution; py++)
			{
				var rowOffset = (originY + py) * AtlasSize + originX;
				for (var px = 0; px < Resolution; px++)
				{
					var sum = 0f;
					for (var sy = 0; sy < SuperSample; sy++)
					{
						for (var sx = 0; sx < SuperSample; sx++)
						{
							var x = ((px + (sx + 1) * samp) * inv) * 2f - 1f;
							var y = ((py + (sy + 1) * samp) * inv) * 2f - 1f;
							sum += test(x, y);
						}
					}

					var a = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * sum * sampleNorm), 0, 255);
					atlasPixels[rowOffset + px] = new Color32(255, 255, 255, a);
				}
			}

			_sprites[idx] = Sprite.Create(
				AtlasTexture,
				new Rect(originX, originY, Resolution, Resolution),
				new Vector2(0.5f, 0.5f),
				Resolution,
				0,
				SpriteMeshType.FullRect, shape == Shape.CabinetHoldCap
					? new Vector4(0f, Resolution / 2f - 1f, 0f, Resolution / 2f - 1f) : Vector4.zero);
			_fill[idx] = fill;
		}

		static bool CircleTest(float x, float y) => x * x + y * y <= 1f;

		static float RingShade(float x, float y)
		{
			var r = Mathf.Sqrt(x * x + y * y);
			// Crisp center dot like official maimai DX tap notes.
			if (r <= 0.14f)
				return 0.95f;
			if (r > 1f || r < 0.56f)
				return 0f;
			// Crisp outer & inner bands with rich body for layered white-rimmed look.
			if (r >= 0.88f || r <= 0.63f)
				return 1f;
			return 0.92f;
		}

		static float RingThinShade(float x, float y)
		{
			var r = Mathf.Sqrt(x * x + y * y);
			if (r > 1f || r < 0.82f)
				return 0f;
			return 1f;
		}

		static float StarShade(float x, float y)
		{
			var r = Mathf.Sqrt(x * x + y * y);
			if (r > 1f)
				return 0f;

			var angle = Mathf.Atan2(y, x) + Mathf.PI * 0.5f;
			var step = Mathf.PI * 2f / 5f;
			var local = angle - Mathf.Floor(angle / step) * step;
			local = Mathf.Abs(local - step * 0.5f) / (step * 0.5f);

			const float outer = 1.0f;
			const float inner = 0.42f;
			var limit = Mathf.Lerp(inner, outer, local);
			if (r > limit)
				return 0f;

			// Hollow star interior like maimai DX star taps, keeping crisp thick band.
			if (r < limit * 0.46f)
				return 0.08f;
			return 1f;
		}

		static bool ArrowTest(float x, float y)
		{
			// Sleek maimai DX slide chevron pointing +Y with clean V-notch tail.
			var ax = Mathf.Abs(x);
			if (y > 0.95f || y < -0.95f || ax > 0.92f)
				return false;

			var outerWidth = Mathf.Lerp(0.0f, 0.92f, Mathf.InverseLerp(0.95f, -0.35f, y));
			if (y < -0.35f)
				outerWidth = 0.92f;

			var innerWidth = Mathf.Lerp(0.0f, 0.58f, Mathf.InverseLerp(0.32f, -0.95f, y));
			if (y > 0.32f)
				return ax <= outerWidth;

			return ax <= outerWidth && ax >= innerWidth;
		}

		static bool TouchPetalTest(float x, float y)
		{
			// Sharp maimai DX inward-pointing chevron petal (-Y toward touch center).
			var ax = Mathf.Abs(x);
			if (y < -0.95f || y > 0.90f || ax > 0.88f)
				return false;

			var outerWidth = Mathf.Lerp(0.0f, 0.88f, Mathf.InverseLerp(-0.95f, 0.35f, y));
			if (y > 0.35f)
				outerWidth = Mathf.Lerp(0.88f, 0.62f, Mathf.InverseLerp(0.35f, 0.90f, y));

			var innerCut = Mathf.Lerp(0.0f, 0.45f, Mathf.InverseLerp(0.15f, 0.90f, y));
			if (y > 0.15f && ax < innerCut)
				return false;

			return ax <= outerWidth;
		}

		static bool TriangleTest(float x, float y) => x >= 0f && y >= 0f && x + y <= 1f;

		static float GlowAlpha(float x, float y)
		{
			var r = Mathf.Sqrt(x * x + y * y);
			if (r >= 1f)
				return 0f;
			float falloff = 1f - r;
			return falloff * falloff;
		}

		static bool SquareTest(float x, float y)
		{
			const float r = 0.22f;
			var ax = Mathf.Abs(x);
			var ay = Mathf.Abs(y);
			if (ax > 1f || ay > 1f)
				return false;
			if (ax <= 1f - r || ay <= 1f - r)
				return true;
			var cx = ax - (1f - r);
			var cy = ay - (1f - r);
			return cx * cx + cy * cy <= r * r;
		}

		static float BarAlpha(float x, float y)
		{
			var ax = Mathf.Abs(x);
			var ay = Mathf.Abs(y);
			if (ax > 1f || ay > 1f)
				return 0f;
			// Bright crisp side borders with translucent glowing core for Hold notes.
			if (ax >= 0.78f)
				return 1f;
			return 0.55f;
		}
	}
}
