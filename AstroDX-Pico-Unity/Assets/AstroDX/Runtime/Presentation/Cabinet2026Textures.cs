using System;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	public enum CabinetTheme2026
	{
		Circle2026 = 0,
		Prism2026 = 1,
		Magical2026 = 2
	}

	public readonly struct CabinetThemeColors
	{
		public readonly Color Primary;
		public readonly Color Secondary;
		public readonly Color Accent;
		public readonly Color RingTrim;
		public readonly Color MarqueeBgDark;
		public readonly Color MarqueeBgLight;
		public readonly string DisplayName;

		public CabinetThemeColors(
			Color primary,
			Color secondary,
			Color accent,
			Color ringTrim,
			Color marqueeBgDark,
			Color marqueeBgLight,
			string displayName)
		{
			Primary = primary;
			Secondary = secondary;
			Accent = accent;
			RingTrim = ringTrim;
			MarqueeBgDark = marqueeBgDark;
			MarqueeBgLight = marqueeBgLight;
			DisplayName = displayName;
		}
	}

	/// <summary>
	///     Clean-room procedural 2026 maimai DX cabinet texture generator (Marquee header, anti-slip
	///     GroundPlate, P2 attract screen, and Aime/QR card reader pad). Zero external image files so
	///     player builds stay strictly compliant with UserContentBuildGuard.
	/// </summary>
	public static class Cabinet2026Textures
	{
		const int ThemeCount = 3;

		static readonly Texture2D[] _marquee = new Texture2D[ThemeCount];
		static readonly Texture2D[] _ground = new Texture2D[ThemeCount];
		static readonly Texture2D[] _p2Attract = new Texture2D[ThemeCount];
		static readonly Texture2D[] _cardReader = new Texture2D[ThemeCount];

		public static CabinetThemeColors GetColors(CabinetTheme2026 theme)
		{
			return theme switch
			{
				CabinetTheme2026.Prism2026 => new CabinetThemeColors(
					primary: new Color(0.16f, 0.85f, 1.00f, 1f),
					secondary: new Color(0.56f, 0.36f, 1.00f, 1f),
					accent: new Color(1.00f, 0.42f, 0.90f, 1f),
					ringTrim: new Color(0.84f, 0.94f, 1.00f, 1f),
					marqueeBgDark: new Color(0.06f, 0.14f, 0.32f, 1f),
					marqueeBgLight: new Color(0.14f, 0.48f, 0.84f, 1f),
					displayName: "PRiSM 26"),
				CabinetTheme2026.Magical2026 => new CabinetThemeColors(
					primary: new Color(0.52f, 0.32f, 1.00f, 1f),
					secondary: new Color(1.00f, 0.86f, 0.36f, 1f),
					accent: new Color(1.00f, 0.34f, 0.62f, 1f),
					ringTrim: new Color(0.94f, 0.90f, 1.00f, 1f),
					marqueeBgDark: new Color(0.11f, 0.06f, 0.24f, 1f),
					marqueeBgLight: new Color(0.32f, 0.18f, 0.64f, 1f),
					displayName: "MAGiCAL 26"),
				_ => new CabinetThemeColors(
					primary: new Color(1.00f, 0.26f, 0.58f, 1f),
					secondary: new Color(1.00f, 0.86f, 0.30f, 1f),
					accent: new Color(0.20f, 0.84f, 1.00f, 1f),
					ringTrim: new Color(0.96f, 0.92f, 0.96f, 1f),
					marqueeBgDark: new Color(0.16f, 0.06f, 0.18f, 1f),
					marqueeBgLight: new Color(0.68f, 0.16f, 0.44f, 1f),
					displayName: "CiRCLE 26"),
			};
		}

		public static Texture2D GetMarqueeTexture(CabinetTheme2026 theme)
		{
			int idx = ClampTheme(theme);
			if (_marquee[idx] == null)
				_marquee[idx] = BuildMarqueeTexture((CabinetTheme2026)idx);
			return _marquee[idx];
		}

		public static Texture2D GetGroundPlateTexture(CabinetTheme2026 theme)
		{
			int idx = ClampTheme(theme);
			if (_ground[idx] == null)
				_ground[idx] = BuildGroundPlateTexture((CabinetTheme2026)idx);
			return _ground[idx];
		}

		public static Texture2D GetP2AttractTexture(CabinetTheme2026 theme)
		{
			int idx = ClampTheme(theme);
			if (_p2Attract[idx] == null)
				_p2Attract[idx] = BuildP2AttractTexture((CabinetTheme2026)idx);
			return _p2Attract[idx];
		}

		public static Texture2D GetCardReaderTexture(CabinetTheme2026 theme)
		{
			int idx = ClampTheme(theme);
			if (_cardReader[idx] == null)
				_cardReader[idx] = BuildCardReaderTexture((CabinetTheme2026)idx);
			return _cardReader[idx];
		}

		public static void DisposeCache()
		{
			DisposeArray(_marquee);
			DisposeArray(_ground);
			DisposeArray(_p2Attract);
			DisposeArray(_cardReader);
		}

		static void DisposeArray(Texture2D[] arr)
		{
			for (int i = 0; i < arr.Length; i++)
			{
				if (arr[i] != null)
				{
					UnityEngine.Object.DestroyImmediate(arr[i]);
					arr[i] = null;
				}
			}
		}

		static int ClampTheme(CabinetTheme2026 theme)
		{
			int v = (int)theme;
			return v < 0 || v >= ThemeCount ? 0 : v;
		}

		static Texture2D BuildMarqueeTexture(CabinetTheme2026 theme)
		{
			const int w = 512;
			const int h = 128;
			CabinetThemeColors c = GetColors(theme);
			var pixels = new Color32[w * h];

			for (int py = 0; py < h; py++)
			{
				float v = (py + 0.5f) / h * 2f - 1f;
				for (int px = 0; px < w; px++)
				{
					float u = (px + 0.5f) / w * 2f - 1f;
					float radial = Mathf.Clamp01(1f - Mathf.Sqrt(u * u * 0.45f + v * v * 0.75f));
					Color col = Color.Lerp(c.MarqueeBgDark, c.MarqueeBgLight, radial * 0.85f);

					// Diagonal luminous speed ribbons.
					float diag1 = Mathf.Abs(u * 2.2f - v * 0.65f);
					float stripe1 = Mathf.Clamp01(1f - Mathf.Abs(diag1 - 0.88f) * 28f);
					float stripe2 = Mathf.Clamp01(1f - Mathf.Abs(diag1 - 1.12f) * 34f);
					col = Color.Lerp(col, c.Primary, stripe1 * 0.72f);
					col = Color.Lerp(col, c.Accent, stripe2 * 0.60f);

					// Side geometric motif (rings for CiRCLE, facets for PRiSM, stars for MAGiCAL).
					float leftDist = Mathf.Sqrt((u + 0.68f) * (u + 0.68f) * 16f + v * v);
					float rightDist = Mathf.Sqrt((u - 0.68f) * (u - 0.68f) * 16f + v * v);
					float motifDist = Mathf.Min(leftDist, rightDist);
					if (theme == CabinetTheme2026.Prism2026)
					{
						float facet = Mathf.Abs((u * 4f + v) % 0.6f - 0.3f);
						if (motifDist < 0.75f)
							col = Color.Lerp(col, c.Secondary, (0.75f - motifDist) * (0.4f + facet));
					}
					else if (theme == CabinetTheme2026.Magical2026)
					{
						float starRing = Mathf.Clamp01(1f - Mathf.Abs(motifDist - 0.52f) * 18f);
						col = Color.Lerp(col, c.Secondary, starRing * 0.85f);
					}
					else
					{
						float ring1 = Mathf.Clamp01(1f - Mathf.Abs(motifDist - 0.46f) * 22f);
						float ring2 = Mathf.Clamp01(1f - Mathf.Abs(motifDist - 0.64f) * 24f);
						col = Color.Lerp(col, c.Secondary, ring1 * 0.88f);
						col = Color.Lerp(col, Color.white, ring2 * 0.55f);
					}

					// Center emblem pill + DX ring icon.
					float pill = Mathf.Max(Mathf.Abs(u) * 2.4f - 0.72f, Mathf.Abs(v) - 0.56f);
					if (pill < 0f)
					{
						float innerPill = Mathf.Max(Mathf.Abs(u) * 2.4f - 0.66f, Mathf.Abs(v) - 0.46f);
						if (innerPill < 0f)
						{
							col = Color.Lerp(new Color(0.08f, 0.09f, 0.14f, 1f), c.Primary * 0.45f, 0.35f);
							// Stylized circular "DX 26" ring emblem inside center pill.
							float cx = u * 4f;
							float cy = v;
							float ringR = Mathf.Sqrt((cx + 0.65f) * (cx + 0.65f) + cy * cy);
							float dxRing = Mathf.Clamp01(1f - Mathf.Abs(ringR - 0.28f) * 18f);
							col = Color.Lerp(col, c.Accent, dxRing);
							float ringR2 = Mathf.Sqrt((cx - 0.65f) * (cx - 0.65f) + cy * cy);
							float dxRing2 = Mathf.Clamp01(1f - Mathf.Abs(ringR2 - 0.28f) * 18f);
							col = Color.Lerp(col, c.Primary, dxRing2);
							// Center "26" twin dots/bars motif.
							if (Mathf.Abs(cx) < 0.26f && Mathf.Abs(cy) < 0.22f)
							{
								float bar = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Abs(cy) - 0.12f) * 28f);
								col = Color.Lerp(col, Color.white, bar * 0.85f);
							}
						}
						else
						{
							col = Color.Lerp(c.Secondary, Color.white, 0.45f);
						}
					}

					// Outer luminous neon frame.
					float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
					if (edge > 0.90f)
						col = Color.Lerp(c.Primary, Color.white, 0.35f);

					col.a = 1f;
					pixels[py * w + px] = col;
				}
			}

			return FinalizeTexture("Cabinet2026_Marquee_" + theme, w, h, pixels);
		}

		static Texture2D BuildGroundPlateTexture(CabinetTheme2026 theme)
		{
			const int w = 512;
			const int h = 256;
			CabinetThemeColors c = GetColors(theme);
			var pixels = new Color32[w * h];

			for (int py = 0; py < h; py++)
			{
				float v = (py + 0.5f) / h * 2f - 1f;
				for (int px = 0; px < w; px++)
				{
					float u = (px + 0.5f) / w * 2f - 1f;

					// Dark carbon anti-slip mat base with subtle diamond tread.
					float tread = ((px / 8 + py / 8) & 1) == 0 ? 0.025f : 0.0f;
					Color col = new Color(0.07f + tread, 0.08f + tread, 0.11f + tread, 1f);

					// Twin player standing rings (P1 & P2).
					float dLeft = Mathf.Sqrt((u + 0.48f) * (u + 0.48f) * 4f + v * v * 1.15f);
					float dRight = Mathf.Sqrt((u - 0.48f) * (u - 0.48f) * 4f + v * v * 1.15f);
					float dRing = Mathf.Min(dLeft, dRight);

					float ringOuter = Mathf.Clamp01(1f - Mathf.Abs(dRing - 0.72f) * 22f);
					float ringInner = Mathf.Clamp01(1f - Mathf.Abs(dRing - 0.58f) * 28f);
					col = Color.Lerp(col, u < 0f ? c.Accent : c.Primary, ringOuter * 0.75f);
					col = Color.Lerp(col, c.Secondary, ringInner * 0.35f);

					// Center divider & outer bevel border.
					float centerLine = Mathf.Clamp01(1f - Mathf.Abs(u) * 80f);
					col = Color.Lerp(col, new Color(0.35f, 0.38f, 0.46f, 1f), centerLine * 0.55f);

					float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
					if (edge > 0.94f)
						col = Color.Lerp(col, c.Primary, 0.65f);

					col.a = 1f;
					pixels[py * w + px] = col;
				}
			}

			return FinalizeTexture("Cabinet2026_Ground_" + theme, w, h, pixels);
		}

		static Texture2D BuildP2AttractTexture(CabinetTheme2026 theme)
		{
			const int size = 256;
			CabinetThemeColors c = GetColors(theme);
			var pixels = new Color32[size * size];

			for (int py = 0; py < size; py++)
			{
				float y = (py + 0.5f) / size * 2f - 1f;
				for (int px = 0; px < size; px++)
				{
					float x = (px + 0.5f) / size * 2f - 1f;
					float r = Mathf.Sqrt(x * x + y * y);
					float a = Mathf.Atan2(y, x);

					Color col = Color.Lerp(new Color(0.05f, 0.06f, 0.12f, 1f), c.MarqueeBgLight * 0.55f, Mathf.Clamp01(1f - r * 0.9f));

					// 8-lane radial attract guides.
					float sector = Mathf.Abs(Mathf.Sin((a + Mathf.PI / 8f) * 4f));
					if (r > 0.22f && r < 0.92f && sector < 0.04f)
						col = Color.Lerp(col, c.Accent, 0.25f);

					// Outer judge ring + inner spawn ring + theme accent ring.
					float outerRing = Mathf.Clamp01(1f - Mathf.Abs(r - 0.88f) * 28f);
					float midRing = Mathf.Clamp01(1f - Mathf.Abs(r - 0.56f) * 26f);
					float spawnRing = Mathf.Clamp01(1f - Mathf.Abs(r - 0.21f) * 32f);

					col = Color.Lerp(col, Color.white, outerRing * 0.85f);
					col = Color.Lerp(col, c.Primary, midRing * 0.55f);
					col = Color.Lerp(col, c.Secondary, spawnRing * 0.80f);

					// Center glowing disc.
					if (r < 0.18f)
						col = Color.Lerp(col, c.Accent, (0.18f - r) * 2.2f);

					col.a = 1f;
					pixels[py * size + px] = col;
				}
			}

			return FinalizeTexture("Cabinet2026_P2Attract_" + theme, size, size, pixels);
		}

		static Texture2D BuildCardReaderTexture(CabinetTheme2026 theme)
		{
			const int size = 128;
			CabinetThemeColors c = GetColors(theme);
			var pixels = new Color32[size * size];

			for (int py = 0; py < size; py++)
			{
				float y = (py + 0.5f) / size * 2f - 1f;
				for (int px = 0; px < size; px++)
				{
					float x = (px + 0.5f) / size * 2f - 1f;
					Color col = new Color(0.06f, 0.08f, 0.12f, 1f);

					float r = Mathf.Sqrt(x * x + y * y);
					float wave1 = Mathf.Clamp01(1f - Mathf.Abs(r - 0.28f) * 18f);
					float wave2 = Mathf.Clamp01(1f - Mathf.Abs(r - 0.50f) * 18f);
					float wave3 = Mathf.Clamp01(1f - Mathf.Abs(r - 0.72f) * 18f);
					float arcMask = y > -0.15f ? 1f : 0.25f;

					col = Color.Lerp(col, c.Accent, (wave1 + wave2 * 0.8f + wave3 * 0.6f) * arcMask);

					float border = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
					if (border > 0.88f)
						col = Color.Lerp(col, c.Primary, 0.8f);

					col.a = 1f;
					pixels[py * size + px] = col;
				}
			}

			return FinalizeTexture("Cabinet2026_CardReader_" + theme, size, size, pixels);
		}

		static Texture2D FinalizeTexture(string name, int width, int height, Color32[] pixels)
		{
			var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false)
			{
				name = name,
				wrapMode = TextureWrapMode.Clamp,
				filterMode = FilterMode.Bilinear
			};
			tex.SetPixels32(pixels);
			tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
			return tex;
		}
	}
}
