using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Where the in-play pause button sits inside the HUD canvas, in design units from its centre.
	///     The HUD, the layout editor's drag surface and that editor's preset cells, sliders, − / + nudges
	///     and reset button all read and write this one saved position, so every way of moving the button
	///     agrees.
	/// </summary>
	public static class PausePlacement
	{
		const string KeyX = "AstroDX.PauseX";
		const string KeyY = "AstroDX.PauseY";

		/// <summary>The pause button's footprint in the HUD canvas; the layout editor's marker matches it.</summary>
		public static readonly Vector2 ButtonSize = new(240f, 72f);

		/// <summary>Shipped position: the bottom-right corner, just inside the panel edge.</summary>
		public static readonly Vector2 Default = new(640f, -413f);

		/// <summary>Travel of one − / + press in the layout editor, in design units (≈ 9 mm on the panel).</summary>
		public const float NudgeStep = 10f;

		/// <summary>Largest horizontal offset from the centre that keeps the whole button inside the HUD.</summary>
		public static float HorizontalLimit => Mathf.Max(0f, (UiTheme.DesignWidth - ButtonSize.x) * 0.5f);

		/// <summary>Largest vertical offset from the centre that keeps the whole button inside the HUD.</summary>
		public static float VerticalLimit => Mathf.Max(0f, (UiTheme.DesignHeight - ButtonSize.y) * 0.5f);

		/// <summary>
		///     One-tap positions in the order of the layout editor's 3 x 2 preset grid: the top row first, left
		///     to right, then the bottom row. The last entry is the shipped <see cref="Default" />.
		/// </summary>
		public static readonly Vector2[] Presets =
		{
			new(-640f, 390f), new(0f, 390f), new(640f, 390f),
			new(-640f, -413f), new(0f, -413f), new(640f, -413f)
		};

		/// <summary>Saved position, clamped so a stale or hand-edited value cannot leave the HUD.</summary>
		public static Vector2 Current => Clamp(new Vector2(
			PlayerPrefs.GetFloat(KeyX, Default.x), PlayerPrefs.GetFloat(KeyY, Default.y)));

		/// <summary>Keeps a button of <see cref="ButtonSize" /> fully inside the HUD canvas.</summary>
		public static Vector2 Clamp(Vector2 position) => new(
			Mathf.Clamp(position.x, -HorizontalLimit, HorizontalLimit),
			Mathf.Clamp(position.y, -VerticalLimit, VerticalLimit));

		/// <summary>Writes the position without touching the disk; pair with <see cref="Commit" />.</summary>
		public static void Store(Vector2 position)
		{
			Vector2 clamped = Clamp(position);
			PlayerPrefs.SetFloat(KeyX, clamped.x);
			PlayerPrefs.SetFloat(KeyY, clamped.y);
		}

		/// <summary>Flushes stored values once an interaction ends (a drag or a slider release).</summary>
		public static void Commit() => PlayerPrefs.Save();
	}
}
