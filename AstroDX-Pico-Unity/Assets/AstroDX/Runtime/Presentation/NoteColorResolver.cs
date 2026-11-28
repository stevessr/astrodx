using System;
using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Per-note deterministic color resolution for the procedural renderer. Combines family palette,
	///     flags (break/each/mine), and lane parity. One allocation-free call per view spawn.
	/// </summary>
	public static class NoteColorResolver
	{
		public static Color Resolve(NoteDefinition note, int laneIndex)
		{
			if ((note.Flags & NoteFlags.Break) != 0)
				return NotePalette.BreakTint;
			if ((note.Flags & NoteFlags.Mine) != 0)
				return NotePalette.MineTint;
			if ((note.Flags & NoteFlags.Each) != 0)
				return NotePalette.EachTint;

			return ResolveFamily(note);
		}

		static Color ResolveFamily(NoteDefinition note)
		{
			switch (note.Kind)
			{
				case NoteKind.Tap:
					if ((note.Flags & (NoteFlags.Star | NoteFlags.SpinningStar)) != 0)
						return NotePalette.Star;
					return (note.Location.Index & 1) == 0 ? NotePalette.TapBase : NotePalette.TapAlt;
				case NoteKind.Hold:
					return NotePalette.HoldEdge;
				case NoteKind.Touch:
					return NotePalette.Touch;
				case NoteKind.TouchHold:
					return NotePalette.TouchHold;
				case NoteKind.Slide:
					return NotePalette.Slide;
				default:
					return Color.white;
			}
		}
	}
}
