using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Shared UI theme: colors, font resolution (engine built-in font only — no bundled or paid
	///     fonts) and layout metrics for the worldspace menu canvas.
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

		/// <summary>Engine built-in font; falls back to an OS font if the builtin is unavailable.</summary>
		public static Font Font
		{
			get
			{
				if (_font != null)
					return _font;

				_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
				if (_font == null)
					_font = Resources.GetBuiltinResource<Font>("Arial.ttf");
				if (_font == null)
					_font = UnityEngine.Font.CreateDynamicFontFromOSFont("sans-serif", 32);

				return _font;
			}
		}
	}
}
