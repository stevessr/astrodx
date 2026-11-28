using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimaiSharp.Structures;

namespace AstroDX.Runtime
{
    /// <summary>
    ///     Expands a parsed simai chart (<see cref="MaiChart" /> from the vendored official SimaiSharp
    ///     deserializer) into this runtime's flat, time ordered note model.
    ///     <para>Mapping rules, all derived from the SimaiSharp model plus the simai notation spec:</para>
    ///     <list type="bullet">
    ///         <item>
    ///             A note head becomes one <see cref="NoteDefinition" /> whose kind carries the visual shape
    ///             (tap / hold / touch / touch-hold) and whose <see cref="NoteFlags" /> carry the scoring and
    ///             appearance class (break / ex / mine / fireworks / star).
    ///         </item>
    ///         <item>
    ///             Every <c>SlidePath</c> becomes its own <see cref="NoteKind.Slide" /> note. Note/report scoring
    ///             in the original code counts one slide recording per path (or a break recording when the path
    ///             type is break), so heads and paths stay independently gradeable.
    ///         </item>
    ///         <item>
    ///             <c>ForceInvalidate</c> heads (<c>1?-4</c> / <c>1!-4</c>) never produce a head note: the star tap
    ///             does not exist, only the trace is judgeable. This matches the original statistics code, which
    ///             counts nothing for that note type.
    ///         </item>
    ///         <item>
    ///             "BREAK" distinguishes the star head (<c>1b-4[8:3]</c> sets the note type) from the slide body
    ///             (<c>1-4[8:3]b</c> sets the path type); the two are independent, exactly as the deserializer
    ///             and the official notation page describe.
    ///         </item>
    ///         <item>
    ///             Slide heads keep their own kind, so <c>Ch[4:3]</c> stays a touch-hold (the original scores it
    ///             through the hold recording) and <c>A1-4[4:1]</c> keeps a touch head with a slide trace.
    ///         </item>
    ///         <item>
    ///             Each-ness: notes that land on the same timing are each (<c>NoteFlags.Each</c>). A pseudo-each
    ///             group (<c>1`2</c> — <c>EachStyle.ForceBroken</c>) is not each; per the notation spec those notes
    ///             are spread 1 ms apart instead of being simultaneous. <c>EachStyle.ForceEach</c> (the <c>0</c>
    ///             marker) forces the flag on a group that would not qualify structurally. Mines never join an
    ///             each group because they are not notes to hit.
    ///         </item>
    ///         <item>
    ///             Slide each-ness follows the original slide handler rule (two or more slide paths sharing the
    ///             timing turn all of their traces each), not the plain note count.
    ///         </item>
    ///     </list>
    /// </summary>
    internal static class SimaiChartMapper
    {
        /// <summary>
        ///     Pseudo-each (<c>`</c>) spacing documented by the notation spec: the first note of the group is
        ///     untouched and every following note is processed 1 ms later than the previous one.
        /// </summary>
        private const double PseudoEachGapSeconds = 0.001;

        /// <summary>
        ///     Converts a parsed chart into the runtime note array. The returned notes are ordered by
        ///     <see cref="NoteDefinition.Time" /> (stable: parse order wins inside one timing) and their
        ///     <see cref="NoteDefinition.Id" /> equals their index.
        /// </summary>
        public static NoteDefinition[] Expand(MaiChart chart)
        {
            if (chart == null)
                throw new ArgumentNullException(nameof(chart));

            NoteCollection[] collections = chart.NoteCollections ?? Array.Empty<NoteCollection>();
            var definitions = new List<NoteDefinition>(collections.Length * 2 + 8);

            for (int i = 0; i < collections.Length; i++)
            {
                NoteCollection collection = collections[i];
                if (collection == null || collection.Count == 0)
                    continue;

                ExpandCollection(collection, definitions);
            }

            // Parse order is already time ordered; OrderBy is a documented stable sort, so sorting by time only
            // keeps the parse order inside a timing (head first, then its slide paths) and gives the engine a
            // deterministic cursor order. Chart loading may allocate, so this is cheap enough at load time.
            NoteDefinition[] notes = definitions.OrderBy(note => note.Time).ToArray();
            for (int i = 0; i < notes.Length; i++)
                notes[i].Id = i;

            return notes;
        }

        private static void ExpandCollection(NoteCollection collection, List<NoteDefinition> output)
        {
            bool forcedEach = collection.eachStyle == EachStyle.ForceEach;
            bool forcedDiscrete = collection.eachStyle == EachStyle.ForceBroken;

            // Each membership: judgeable notes only. Mines are not notes to hit, hidden heads do not exist at
            // all, and a slide path is judgeable no matter which head style introduced it.
            int noteCount = 0;
            int slidePathCount = 0;
            for (int i = 0; i < collection.Count; i++)
            {
                Note candidate = collection[i];
                if (candidate == null || IsMine(candidate))
                    continue;

                if (candidate.type != NoteType.ForceInvalidate)
                    noteCount++;

                slidePathCount += PathCount(candidate);
            }

            bool notesAreEach = forcedEach || (!forcedDiscrete && noteCount > 1);

            // The slide handlers of the original game mark slides as each when two or more traces share the
            // timing, so the head of a same-start slide group (1-4[4:3]*-6[8:5]) is not itself each.
            bool slidesAreEach = forcedEach || (!forcedDiscrete && slidePathCount > 1);

            for (int index = 0; index < collection.Count; index++)
            {
                Note note = collection[index];
                if (note == null)
                    continue;

                double time = collection.time + (forcedDiscrete ? index * PseudoEachGapSeconds : 0.0);
                if (!IsFinite(time))
                    throw new MaidataException("The chart reaches a non-finite time; check its BPM and subdivision values.");

                BoardLocation location = MapLocation(note.location);
                bool mine = IsMine(note);
                bool hiddenHead = note.type == NoteType.ForceInvalidate;

                // Flags that describe the note as a whole travel to the head and to every trace it owns.
                NoteFlags shared = NoteFlags.None;
                if ((note.styles & NoteStyles.Ex) != 0)
                    shared |= NoteFlags.Ex;
                if ((note.styles & NoteStyles.Fireworks) != 0)
                    shared |= NoteFlags.Fireworks;
                if (mine)
                    shared |= NoteFlags.Mine;

                if (!hiddenHead)
                {
                    NoteFlags headFlags = shared | AppearanceFlags(note);
                    if (note.type == NoteType.Break)
                        headFlags |= NoteFlags.Break;
                    if (!mine && notesAreEach)
                        headFlags |= NoteFlags.Each;

                    double duration = ResolveHeadDuration(note);
                    if (double.IsNaN(duration) || double.IsInfinity(duration) || duration < 0.0)
                        throw new MaidataException("A note on " + Format(location) + " has an invalid hold length.");

                    output.Add(new NoteDefinition
                    {
                        Kind = ResolveKind(note),
                        Location = location,
                        Time = time,
                        Duration = duration,
                        Flags = headFlags
                    });
                }

                int paths = PathCount(note);
                for (int pathIndex = 0; pathIndex < paths; pathIndex++)
                {
                    SlidePath path = note.slidePaths[pathIndex];
                    if (path == null || path.segments == null || path.segments.Count == 0)
                        throw new MaidataException("A slide on " + Format(location) + " has no path segments.");

                    if (double.IsNaN(path.delay) || double.IsInfinity(path.delay) || path.delay < 0.0)
                        throw new MaidataException("A slide on " + Format(location) + " has an invalid intro delay.");
                    if (double.IsNaN(path.duration) || double.IsInfinity(path.duration) || path.duration < 0.0)
                        throw new MaidataException("A slide on " + Format(location) + " has an invalid duration.");

                    NoteFlags slideFlags = shared;
                    if (path.type == NoteType.Break)
                        slideFlags |= NoteFlags.Break;
                    if (!mine && slidesAreEach)
                        slideFlags |= NoteFlags.Each;

                    // Slide morph: the tracing star either fades in during the intro delay (default, also the
                    // '?' form) or pops in the moment tracing starts (the '!' form).
                    slideFlags |= note.slideMorph == SlideMorph.SuddenIn ? NoteFlags.SuddenIn : NoteFlags.FadeIn;

                    output.Add(new NoteDefinition
                    {
                        Kind = NoteKind.Slide,
                        Location = location,
                        Time = time,
                        SlideDelay = path.delay,
                        Duration = path.duration,
                        Segments = MapSegments(path),
                        Flags = slideFlags
                    });
                }
            }
        }

        private static bool IsMine(in Note note)
        {
            return (note.styles & NoteStyles.Mine) != 0;
        }

        private static int PathCount(in Note note)
        {
            return note.slidePaths != null ? note.slidePaths.Count : 0;
        }

        /// <summary>
        ///     Maps the simai note type onto the visual kind. The group decides whether the note sits on a
        ///     button (tap / hold) or on a touch sensor (touch / touch-hold); break and hidden heads keep their
        ///     shape here and are carried by <see cref="NoteFlags.Break" /> instead.
        /// </summary>
        private static NoteKind ResolveKind(in Note note)
        {
            bool onButton = note.location.group == NoteGroup.Tap;
            bool hasLength = note.length.HasValue && note.length.Value > 0f;

            switch (note.type)
            {
                case NoteType.Hold:
                    // 'h' on a sensor location is the simai touch-hold; it is scored through the hold recording.
                    return onButton ? NoteKind.Hold : NoteKind.TouchHold;
                case NoteType.Break:
                    if (onButton)
                        return hasLength ? NoteKind.Hold : NoteKind.Tap;
                    return hasLength ? NoteKind.TouchHold : NoteKind.Touch;
                case NoteType.Touch:
                    return NoteKind.Touch;
                default:
                    // NoteType.Tap (and the defensive NoteType.Slide case: the reader only types slide paths
                    // as Slide, but a head must keep a hittable shape if that ever changes). ForceInvalidate
                    // heads are filtered out before this point.
                    return onButton ? NoteKind.Tap : NoteKind.Touch;
            }
        }

        private static double ResolveHeadDuration(in Note note)
        {
            // '1h' without a duration is the pseudo-TAP hold: a hold-shaped note with no length. The notation
            // spec tracks it internally as [1280:1] and the vendored reader stores 0.
            return note.length.HasValue && note.length.Value > 0f ? note.length.Value : 0.0;
        }

        /// <summary>
        ///     Star / spin appearance. A note with slide paths is a star tap unless it was forced back to a
        ///     round tap with <c>@</c>; bare taps become stars only with <c>$</c> / <c>$$</c>.
        /// </summary>
        private static NoteFlags AppearanceFlags(in Note note)
        {
            switch (note.appearance)
            {
                case NoteAppearance.ForceStar:
                    return NoteFlags.Star;
                case NoteAppearance.ForceStarSpinning:
                    return NoteFlags.Star | NoteFlags.SpinningStar;
                case NoteAppearance.ForceNormal:
                    return NoteFlags.None;
                default:
                    return PathCount(note) > 0 ? NoteFlags.Star : NoteFlags.None;
            }
        }

        private static BoardLocation MapLocation(in Location location)
        {
            switch (location.group)
            {
                case NoteGroup.Tap:
                    return Sensor(SensorGroup.Tap, location.index, in location);
                case NoteGroup.ASensor:
                    return Sensor(SensorGroup.A, location.index, in location);
                case NoteGroup.BSensor:
                    return Sensor(SensorGroup.B, location.index, in location);
                case NoteGroup.CSensor:
                    // C1 / C2 are both the single centre sensor.
                    return new BoardLocation(SensorGroup.C, 0);
                case NoteGroup.DSensor:
                    return Sensor(SensorGroup.D, location.index, in location);
                case NoteGroup.ESensor:
                    return Sensor(SensorGroup.E, location.index, in location);
                default:
                    throw new MaidataException("The chart uses an unknown simai note group: " + location.group + ".");
            }
        }

        private static BoardLocation Sensor(SensorGroup group, int index, in Location location)
        {
            if (index < 0 || index > 7)
                throw new MaidataException("The chart uses an out-of-range simai button: " + location + ".");

            return new BoardLocation(group, index);
        }

        private static SlideSegmentDefinition[] MapSegments(SlidePath path)
        {
            List<SlideSegment> segments = path.segments;
            var mapped = new SlideSegmentDefinition[segments.Count];

            for (int i = 0; i < segments.Count; i++)
            {
                SlideSegment segment = segments[i];
                if (segment == null || segment.vertices == null || segment.vertices.Count == 0)
                    throw new MaidataException("A slide has a segment without a destination button.");

                var vertices = new BoardLocation[segment.vertices.Count];
                for (int v = 0; v < vertices.Length; v++)
                    vertices[v] = MapLocation(segment.vertices[v]);

                mapped[i] = new SlideSegmentDefinition
                {
                    // Destinations only; the origin is the head or the previous segment's end point.
                    Shape = MapShape(segment.slideType),
                    Vertices = vertices
                };
            }

            return mapped;
        }

        private static SlideShape MapShape(SlideType slideType)
        {
            switch (slideType)
            {
                case SlideType.StraightLine: return SlideShape.StraightLine;
                case SlideType.RingCw: return SlideShape.RingCw;
                case SlideType.RingCcw: return SlideShape.RingCcw;
                case SlideType.Fold: return SlideShape.Fold;
                case SlideType.CurveCw: return SlideShape.CurveCw;
                case SlideType.CurveCcw: return SlideShape.CurveCcw;
                case SlideType.ZigZagS: return SlideShape.ZigZagS;
                case SlideType.ZigZagZ: return SlideShape.ZigZagZ;
                case SlideType.EdgeFold: return SlideShape.EdgeFold;
                case SlideType.EdgeCurveCw: return SlideShape.EdgeCurveCw;
                case SlideType.EdgeCurveCcw: return SlideShape.EdgeCurveCcw;
                case SlideType.Fan: return SlideShape.Fan;
                default:
                    throw new MaidataException("The chart uses an unknown simai slide shape: " + slideType + ".");
            }
        }

        private static string Format(in BoardLocation location)
        {
            return location.Group + location.Index.ToString(CultureInfo.InvariantCulture);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
