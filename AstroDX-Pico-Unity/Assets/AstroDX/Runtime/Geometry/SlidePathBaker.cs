using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstroDX.Runtime.Geometry
{
	/// <summary>
	///     Bakes <see cref="NoteDefinition.Geometry"/> for slide notes from the shared
	///     <see cref="SlideSegmentDefinition"/> data, using the ported original generators.
	///
	///     Ported semantics from the public AstroDX core-dump (commit 4cfd3a3):
	///     - Segment origins chain: first segment starts at the note location; each following segment
	///       starts at the previous segment's last declared vertex (SlideBehaviour.GenerateHandlers).
	///     - Regular segments derive their ordered interaction sensors from arrows sampled along the
	///       path at <c>SlideManager.ArrowDistance</c> spacing, each mapped to its closest sensor and
	///       grouped by consecutive identical sensors (RegularSlideSegmentHandler.GenerateArrows).
	///       The spacing constant was private; <see cref="ArrowSpacing"/> is reconstructed and kept in
	///       sync with the presentation bake's value.
	///     - Fan segments produce three prongs toward <c>index + 3 / + 4 / + 5</c> and three ordered
	///       sensor groups: A(index), then B(index+2) + B(index+6), then A(index+5) + A(index+3) +
	///       A(index+4); each group requires ALL of its sensors (FanSlideSegmentHandler).
	///
	///     Deviations from the original (documented):
	///     - Every regular segment also samples its exact end, so even segments shorter than the arrow
	///       spacing contribute their terminal sensor instead of contributing nothing.
	///     - A segment carrying several destinations is expanded into consecutive sub-segments of the
	///       same shape (start-to-end chaining at a constant tracing speed), matching simai's chaining
	///       rule; <c>V</c> takes exactly two vertices and <c>w</c> exactly one.
	///     Invalid geometry (missing vertices, non-finite generator output) throws instead of falling
	///     back to a placeholder.
	/// </summary>
	public static class SlidePathBaker
	{
		/// <summary>Arrow spacing along the path in board units (reconstructed legacy value).</summary>
		public const float ArrowSpacing = 0.28f;

		/// <summary>Sampling resolution of the cached branch polylines (board units per sample).</summary>
		public const float PolylineSpacing = 0.02f;

		/// <summary>Fan prong checkpoint schedule within the fan segment (start, middle, end).</summary>
		private static readonly float[] FanProgress = { 0f, 0.5f, 1f };

		private const float Epsilon = 1e-5f;
		private const int MaxPolylinePoints = 512;

		/// <summary>
		///     Bakes <paramref name="note"/>'s compiled geometry in place. Throws
		///     <see cref="ArgumentException"/> for invalid slide definitions.
		/// </summary>
		public static void Bake(NoteDefinition note)
		{
			if (note == null)
				throw new ArgumentNullException(nameof(note));

			if (note.Kind != NoteKind.Slide)
				return;

			var segments = note.Segments;
			if (segments == null || segments.Length == 0)
				throw new ArgumentException($"Slide note {note.Id} has no segments; cannot bake geometry.");

			// Expand into one generator per sub-segment. A segment carrying several destinations
			// (SimaiSharp reads every adjacent location token into one vertex list) is chained as
			// consecutive sub-segments of the same shape, matching simai's chaining rule of joining
			// tracks start-to-end at a constant tracing speed.
			ExpandSegments(note, segments, out var subShapes, out var subDestinations);

			var generators  = new SlideGenerator[subShapes.Length];
			var lengths     = new float[subShapes.Length];
			var origin      = note.Location;
			var totalLength = 0f;

			for (var s = 0; s < subShapes.Length; s++)
			{
				var generator = CreateGenerator(note, s, subShapes[s], subDestinations[s], origin);
				generators[s] = generator;

				var length = generator.GetLength();
				if (float.IsNaN(length) || float.IsInfinity(length) || length < 0f)
					throw new ArgumentException(
						$"Slide note {note.Id} sub-segment {s} ({subShapes[s]}) produced an invalid length {length}.");

				ValidateFinite(note, s, generator, length);
				lengths[s] = length;
				totalLength += length;

				origin = subDestinations[s][subDestinations[s].Length - 1];
			}

			var hasFan      = HasFan(subShapes);
			var branchCount = hasFan ? 3 : 1;
			var branches    = new Vector2[branchCount][];

			for (var b = 0; b < branchCount; b++)
				branches[b] = BuildBranch(note, generators, lengths, b);

			var checkpoints = BuildCheckpoints(note, generators, lengths, totalLength);
			if (checkpoints.Count == 0)
				throw new ArgumentException($"Slide note {note.Id} produced no checkpoints; refusing a placeholder path.");

			note.Geometry = new CompiledSlidePath
			{
				Branches    = branches,
				Checkpoints = checkpoints.ToArray()
			};
		}

		private static void ExpandSegments(NoteDefinition note,
		                                   SlideSegmentDefinition[] segments,
		                                   out SlideShape[] subShapes,
		                                   out BoardLocation[][] subDestinations)
		{
			// Count the expanded sub-segments first.
			var count = 0;
			for (var s = 0; s < segments.Length; s++)
			{
				var segment = segments[s] ??
				              throw new ArgumentException($"Slide note {note.Id} segment {s} is null.");

				var available = segment.Vertices?.Length ?? 0;

				if (segment.Shape == SlideShape.Fan)
				{
					RequireVertexCount(note, s, segment.Shape, available, 1);
					count += 1;
					continue;
				}

				if (segment.Shape == SlideShape.EdgeFold)
				{
					RequireVertexCount(note, s, segment.Shape, available, 2);
					count += 1;
					continue;
				}

				RequireVertexCount(note, s, segment.Shape, available, 1);
				count += available;
			}

			subShapes       = new SlideShape[count];
			subDestinations = new BoardLocation[count][];
			var write = 0;

			for (var s = 0; s < segments.Length; s++)
			{
				var segment   = segments[s];
				var vertices  = segment.Vertices;

				if (segment.Shape == SlideShape.Fan || segment.Shape == SlideShape.EdgeFold)
				{
					var destinations = new BoardLocation[vertices.Length];
					for (var i = 0; i < vertices.Length; i++)
						destinations[i] = Validated(note, s, vertices[i], i);

					subShapes[write]       = segment.Shape;
					subDestinations[write] = destinations;
					write++;
					continue;
				}

				for (var i = 0; i < vertices.Length; i++)
				{
					subShapes[write]       = segment.Shape;
					subDestinations[write] = new[] { Validated(note, s, vertices[i], i) };
					write++;
				}
			}
		}

		private static BoardLocation Validated(NoteDefinition note, int segmentIndex, BoardLocation location, int vertexIndex)
		{
			if (!IsValid(location))
				throw new ArgumentException(
					$"Slide note {note.Id} segment {segmentIndex} vertex {vertexIndex} has an invalid board location.");

			return location;
		}

		private static void RequireVertexCount(NoteDefinition note,
		                                       int segmentIndex,
		                                       SlideShape shape,
		                                       int available,
		                                       int required)
		{
			if (available < required)
				throw new ArgumentException(
					$"Slide note {note.Id} segment {segmentIndex} ({shape}) requires at least {required} " +
					$"vertex/vertices, got {available}.");

			if (shape != SlideShape.Fan && shape != SlideShape.EdgeFold)
				return;

			if (available != required)
				throw new ArgumentException(
					$"Slide note {note.Id} segment {segmentIndex} ({shape}) takes exactly {required} " +
					$"vertex/vertices, got {available}.");
		}

		private static SlideGenerator CreateGenerator(NoteDefinition note,
		                                              int segmentIndex,
		                                              SlideShape shape,
		                                              BoardLocation[] destinations,
		                                              BoardLocation origin)
		{
			if (shape == SlideShape.Fan)
			{
				// The original fan handler never reads the declared vertex for geometry; arms are
				// derived from the segment start location.
				return new FanGenerator(new[] { origin });
			}

			var list = new BoardLocation[destinations.Length + 1];
			list[0] = origin;
			for (var i = 0; i < destinations.Length; i++)
				list[i + 1] = destinations[i];

			try
			{
				return shape switch
				{
					SlideShape.StraightLine => new StraightGenerator(list),
					SlideShape.RingCw       => new RingCwGenerator(list),
					SlideShape.RingCcw      => new RingCcwGenerator(list),
					SlideShape.Fold         => new FoldGenerator(list),
					SlideShape.CurveCw      => new CurveCwGenerator(list),
					SlideShape.CurveCcw     => new CurveCcwGenerator(list),
					SlideShape.ZigZagS      => new ZigZagSGenerator(list),
					SlideShape.ZigZagZ      => new ZigZagZGenerator(list),
					SlideShape.EdgeFold     => new EdgeFoldGenerator(list),
					SlideShape.EdgeCurveCw  => new EdgeCurveCwGenerator(list),
					SlideShape.EdgeCurveCcw => new EdgeCurveCcwGenerator(list),
					_ => throw new ArgumentException(
						$"Slide note {note.Id} segment {segmentIndex} has unknown shape {shape}.")
				};
			}
			catch (ArgumentOutOfRangeException exception)
			{
				throw new ArgumentException(
					$"Slide note {note.Id} segment {segmentIndex} ({shape}) has an out-of-range vertex.", exception);
			}
		}

		private static void ValidateFinite(NoteDefinition note,
		                                   int segmentIndex,
		                                   SlideGenerator generator,
		                                   float length)
		{
			const int probes = 8;
			for (var i = 0; i <= probes; i++)
			{
				generator.GetPoint(i / (float)probes, out var position, out _);
				if (!IsFinite(position))
					throw new ArgumentException(
						$"Slide note {note.Id} segment {segmentIndex} produced a non-finite point; " +
						"invalid geometry (e.g. unreachable curve construction).");
			}

			if (float.IsNaN(length) || float.IsInfinity(length))
				throw new ArgumentException($"Slide note {note.Id} segment {segmentIndex} has non-finite length.");
		}

		private static Vector2[] BuildBranch(NoteDefinition note,
		                                     SlideGenerator[] generators,
		                                     float[] lengths,
		                                     int branch)
		{
			var points = new List<Vector2>(64);

			for (var s = 0; s < generators.Length; s++)
			{
				var segmentT = generators[s];

				if (segmentT is FanGenerator fan)
				{
					AppendLine(points, fan.StartPosition, BranchEnd(fan, branch));
					continue;
				}

				var length = lengths[s];
				var count  = Mathf.Clamp(Mathf.CeilToInt(length / PolylineSpacing), 2, MaxPolylinePoints);

				for (var i = 0; i <= count; i++)
				{
					segmentT.GetPoint(i / (float)count, out var position, out _);
					AppendPoint(points, position);
				}
			}

			if (points.Count == 0)
				throw new ArgumentException($"Slide note {note.Id} produced an empty branch polyline.");

			return points.ToArray();
		}

		private static Vector2 BranchEnd(FanGenerator fan, int branch)
		{
			return branch switch
			{
				0 => fan.CcwEnd,
				2 => fan.CwEnd,
				_ => fan.CenterEnd
			};
		}

		private static void AppendLine(List<Vector2> points, Vector2 from, Vector2 to)
		{
			var length = Vector2.Distance(from, to);
			var count  = Mathf.Clamp(Mathf.CeilToInt(length / PolylineSpacing), 1, MaxPolylinePoints);

			for (var i = 0; i <= count; i++)
				AppendPoint(points, Vector2.Lerp(from, to, i / (float)count));
		}

		private static void AppendPoint(List<Vector2> points, Vector2 point)
		{
			if (points.Count > 0 && (points[points.Count - 1] - point).sqrMagnitude <= Epsilon * Epsilon)
				return;

			points.Add(point);
		}

		private static List<SlideCheckpoint> BuildCheckpoints(NoteDefinition note,
		                                                      SlideGenerator[] generators,
		                                                      float[] lengths,
		                                                      float totalLength)
		{
			var checkpoints = new List<SlideCheckpoint>(16);
			var total = Mathf.Max(totalLength, Epsilon);
			var cursor = 0f;
			var lastSensor = -1;

			for (var s = 0; s < generators.Length; s++)
			{
				var generator = generators[s];
				var length    = lengths[s];

				if (generator is FanGenerator)
				{
					// Original handler derives the fan sensor groups from the parent note's location
					// index (FanSlideSegmentHandler.GenerateSensors), while the arms derive from the
					// segment start location. Keep both bases distinct.
					AppendFanCheckpoints(checkpoints, note.Location.Index, cursor, length, total);
					lastSensor = -1;
					cursor += length;
					continue;
				}

				if (length <= Epsilon)
				{
					// Degenerate zero-length segment: keep its origin sensor as a single checkpoint.
					generator.GetPoint(0f, out var point, out _);
					var sensor = ClosestSensor(point);
					TryAppendCheckpoint(checkpoints, sensor, cursor / total, ref lastSensor);
					continue;
				}

				for (var distance = ArrowSpacing; distance <= length; distance += ArrowSpacing)
				{
					generator.GetPoint(distance / length, out var point, out _);
					var sensor = ClosestSensor(point);
					TryAppendCheckpoint(checkpoints, sensor, (cursor + distance) / total, ref lastSensor);
				}

				// Segment end sample (deviation from the original loop, see class remark).
				generator.GetPoint(1f, out var endPoint, out _);
				var endSensor = ClosestSensor(endPoint);
				TryAppendCheckpoint(checkpoints, endSensor, (cursor + length) / total, ref lastSensor);

				cursor += length;
			}

			return checkpoints;
		}

		private static void TryAppendCheckpoint(List<SlideCheckpoint> checkpoints,
		                                        int sensor,
		                                        float progress,
		                                        ref int lastSensor)
		{
			if (sensor < 0 || sensor == lastSensor)
				return;

			lastSensor = sensor;
			checkpoints.Add(new SlideCheckpoint
			{
				Sensors    = 1UL << sensor,
				RequireAll = false,
				Progress   = Mathf.Clamp01(progress)
			});
		}

		private static void AppendFanCheckpoints(List<SlideCheckpoint> checkpoints,
		                                         int noteIndex,
		                                         float cursor,
		                                         float length,
		                                         float total)
		{
			var index = noteIndex & 7;

			var first  = BoardLayout.GetSensorId(new BoardLocation(SensorGroup.A, (index + 0) & 7));
			var midA   = BoardLayout.GetSensorId(new BoardLocation(SensorGroup.B, (index + 2) & 7));
			var midB   = BoardLayout.GetSensorId(new BoardLocation(SensorGroup.B, (index + 6) & 7));
			var endA   = BoardLayout.GetSensorId(new BoardLocation(SensorGroup.A, (index + 5) & 7));
			var endB   = BoardLayout.GetSensorId(new BoardLocation(SensorGroup.A, (index + 3) & 7));
			var endC   = BoardLayout.GetSensorId(new BoardLocation(SensorGroup.A, (index + 4) & 7));

			for (var i = 0; i < FanProgress.Length; i++)
			{
				ulong mask = i switch
				{
					0 => 1UL << first,
					1 => (1UL << midA) | (1UL << midB),
					_ => (1UL << endA) | (1UL << endB) | (1UL << endC)
				};

				checkpoints.Add(new SlideCheckpoint
				{
					Sensors    = mask,
					RequireAll = true,
					Progress   = Mathf.Clamp01((cursor + FanProgress[i] * length) / total)
				});
			}
		}

		private static int ClosestSensor(Vector2 point)
		{
			var best     = -1;
			var bestDist = float.MaxValue;

			for (var sensor = 0; sensor < BoardLayout.SensorCount; sensor++)
			{
				var position = BoardLayout.GetPosition(BoardLayout.GetLocation(sensor));
				var distance = (position - point).sqrMagnitude;

				if (distance < bestDist)
				{
					bestDist = distance;
					best     = sensor;
				}
			}

			return best;
		}

		private static bool HasFan(SlideShape[] shapes)
		{
			for (var i = 0; i < shapes.Length; i++)
				if (shapes[i] == SlideShape.Fan)
					return true;

			return false;
		}

		private static bool IsValid(BoardLocation location)
		{
			switch (location.Group)
			{
				case SensorGroup.Tap:
				case SensorGroup.A:
				case SensorGroup.B:
				case SensorGroup.D:
				case SensorGroup.E:
					return location.Index >= 0 && location.Index < 8;
				case SensorGroup.C:
					return true;
				default:
					return false;
			}
		}

		private static bool IsFinite(Vector2 value)
		{
			return !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
			       !float.IsNaN(value.y) && !float.IsInfinity(value.y);
		}
	}
}
