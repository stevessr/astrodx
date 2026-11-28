using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Shared colors, fonts and layout metrics for worldspace UI.
	/// </summary>
	public static class UiTheme
	{
		public static readonly Color PanelBackground = new(0.06f, 0.07f, 0.10f, 0.88f);
		public static readonly Color PanelBorder     = new(0.35f, 0.55f, 0.95f, 0.55f);
		public static readonly Color ButtonNormal    = new(0.16f, 0.19f, 0.26f, 0.95f);
		public static readonly Color ButtonHighlight = new(0.30f, 0.45f, 0.85f, 1.00f);
		public static readonly Color ButtonPressed   = new(0.55f, 0.70f, 1.00f, 1.00f);
		public static readonly Color TextPrimary     = new(0.96f, 0.97f, 1.00f, 1.00f);
		public static readonly Color TextSecondary   = new(0.72f, 0.76f, 0.85f, 1.00f);
		public static readonly Color TextDisabled    = new(0.55f, 0.57f, 0.62f, 1.00f);
		public static readonly Color Accent          = new(0.45f, 0.75f, 1.00f, 1.00f);
		public static readonly Color Warning         = new(1.00f, 0.62f, 0.35f, 1.00f);

		/// <summary>Canvas design size in UI units; world size = design * <see cref="WorldScale"/>.</summary>
		public const float DesignWidth  = 1600f;
		public const float DesignHeight = 900f;
		public const float WorldScale   = 0.0009f; // ≈ 1.44m x 0.81m

		static Font _font;
		static readonly Font[] MenuFonts = new Font[2];
		static readonly string[] SimplifiedFontNames =
		{
			"Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans CN", "Microsoft YaHei", "PingFang SC", "sans-serif"
		};
		static readonly string[] JapaneseFontNames =
		{
			"Noto Sans CJK JP", "Noto Sans JP", "Source Han Sans JP", "Yu Gothic", "Hiragino Sans", "sans-serif"
		};

		/// <summary>Engine font used by the cabinet and the note field.</summary>
		public static Font Font
		{
			get
			{
				if (_font == null)
					_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
				return _font;
			}
		}

		/// <summary>Bundled regional menu fonts with OS font names configured as glyph fallbacks.</summary>
		public static Font GetFont(int language)
		{
			bool japanese = language == 2;
			int index = japanese ? 1 : 0;
			if (MenuFonts[index] == null)
			{
				string resource = japanese ? "AstroDXUiFonts/AstroDXUiJP" : "AstroDXUiFonts/AstroDXUiSC";
				MenuFonts[index] = Resources.Load<Font>(resource);
				if (MenuFonts[index] == null)
					MenuFonts[index] = UnityEngine.Font.CreateDynamicFontFromOSFont(japanese ? JapaneseFontNames : SimplifiedFontNames, 32);
				if (MenuFonts[index] == null)
					MenuFonts[index] = Font;
			}
			return MenuFonts[index];
		}
	}
}
