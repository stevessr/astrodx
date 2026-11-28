using System;
using System.Collections.Generic;
using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Skin sprite-key mapping for the official skin.json SpriteDefinition schema (wiki.astrodx.com
	///     /skin-creation/manifest). Presentation consumes <see cref="LoadedSkin.GetSprite"/> with these
	///     canonical keys; missing sprites fall back to procedural art intentionally.
	///     The "touch_star_hit" override maps the official sample's touch_hit_star.png naming difference.
	/// </summary>
	public static class SkinKeys
	{
		public const string Tap        = "tap";
		public const string TapEach    = "tap_each";
		public const string TapBreak   = "tap_break";
		public const string TapEx      = "tap_ex";
		public const string TapMine    = "tap_mine";
		public const string Star       = "star";
		public const string StarEach   = "star_each";
		public const string StarBreak  = "star_break";
		public const string StarEx     = "star_ex";
		public const string StarMine   = "star_mine";
		public const string StarAlt    = "star_alt";
		public const string Hold       = "hold";
		public const string HoldActive = "hold_active";
		public const string HoldEach       = "hold_each";
		public const string HoldEachActive = "hold_each_active";
		public const string HoldBreak      = "hold_break";
		public const string HoldBreakActive= "hold_break_active";
		public const string HoldEx         = "hold_ex";
		public const string HoldMine       = "hold_mine";
		public const string HoldMineActive = "hold_mine_active";
		public const string HoldSlide      = "hold_slide";
		public const string HoldSlideActive= "hold_slide_active";
		public const string Touch          = "touch";
		public const string TouchBreak     = "touch_break";
		public const string TouchEach      = "touch_each";
		public const string TouchMine      = "touch_mine";
		public const string TouchHit       = "touch_hit";
		public const string TouchDot       = "touch_dot";
		public const string TouchDotBreak  = "touch_dot_break";
		public const string TouchDotEach   = "touch_dot_each";
		public const string TouchDotMine   = "touch_dot_mine";
		public const string TouchHoldBg        = "touch_hold_bg";
		public const string TouchHoldBgInactive= "touch_hold_bg_inactive";
		public const string TouchHoldTl        = "touch_hold_tl";
		public const string TouchHoldTr        = "touch_hold_tr";
		public const string TouchHoldBl        = "touch_hold_bl";
		public const string TouchHoldBr        = "touch_hold_br";
		public const string TouchHoldBreak     = "touch_hold_break";
		public const string TouchHoldBreakBg   = "touch_hold_break_bg";
		public const string TouchHoldMine      = "touch_hold_mine";
		public const string TouchHoldMineBg    = "touch_hold_mine_bg";
		public const string TouchStarHit   = "touch_star_hit";   // official sample names file touch_hit_star.png
		public const string Arrow          = "arrow";
		public const string ArrowEach      = "arrow_each";
		public const string ArrowBreak     = "arrow_break";
		public const string ArrowMine      = "arrow_mine";
		public const string Fan            = "fan";
		public const string FanEach        = "fan_each";
		public const string FanBreak       = "fan_break";
		public const string FanMine        = "fan_mine";
		public const string FanErosion     = "fan_erosion";
		public const string Ring           = "ring";

		/// <summary>Color keys honored by the schema (LoadedSkin.GetColor fallback when absent).</summary>
		public static readonly string[] ColorKeys =
		{
			"tap", "tap_each", "tap_break", "star", "hold", "touch", "slide", "arrow", "fan"
		};

		static string Variant(string baseKey, NoteFlags flags)
		{
			if ((flags & NoteFlags.Break) != 0)
				return baseKey + "_break";
			if ((flags & NoteFlags.Each) != 0)
				return baseKey + "_each";
			if ((flags & NoteFlags.Mine) != 0)
				return baseKey + "_mine";
			if ((flags & NoteFlags.Ex) != 0)
				return baseKey + "_ex";
			return baseKey;
		}

		public static string TapFor(NoteFlags flags)   => Variant(Tap, flags);
		public static string StarFor(NoteFlags flags)  => Variant(Star, flags);
		public static string HoldFor(NoteFlags flags)  => Variant(Hold, flags);
		public static string HoldActiveFor(NoteFlags flags) => Variant(Hold, flags) == Hold ? HoldActive : Variant(Hold, flags) + "_active";
		public static string TouchFor(NoteFlags flags) => Variant(Touch, flags);
		public static string TouchDotFor(NoteFlags flags) => Variant(TouchDot, flags);
		public static string TouchHoldFor(NoteFlags flags) => Variant(TouchHoldBg, flags);
		public static string ArrowFor(NoteFlags flags) => Variant(Arrow, flags);
		public static string FanFor(NoteFlags flags)   => Variant(Fan, flags);
	}
}
