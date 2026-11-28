using UnityEngine;

namespace AstroDX.Runtime
{
	/// <summary>
	///     Single source of truth for the 41-sensor maimai board (8 tap buttons, A1-A8, B1-B8, C,
	///     D1-D8, E1-E8). One definition drives slide geometry (<see cref="Geometry.SlideGenerator"/>),
	///     sensor masks, renderer placement and input hit-testing so every subsystem agrees.
	///     Group semantics follow the simai notation reference: A sits adjacent to the buttons, B
	///     between A and the center, C is the center, D fills the gaps between A areas and E sits
	///     slightly inward from D next to B. The physical center holds two C areas (C1/C2) but the
	///     shared contract normalizes C to a single index, so this layout models one C zone.
	///
	///     Provenance: the angle basis is exact from the public AstroDX core-dump
	///     <c>Scripts/Contexts/Gameplay/SlideGenerators/SlideGenerator.cs</c> (commit 4cfd3a3):
	///     initial angle = Tau/4 - Tau/16, minus Tau/8 per index; D/E groups add Tau/16. The radius
	///     constants (<c>CenterRadius</c>, <c>AreaARadius</c>, <c>AreaBRadius</c>, <c>AreaDRadius</c>,
	///     <c>AreaERadius</c>) were private <c>RenderManager</c> fields absent from the public dump and
	///     are RECONSTRUCTED here as a coherent normalized layout (play-field radius = 1) using the
	///     integration contract's defaults (A~.82, B~.45, D~.96, E~.64, C zone ~.20); they are not
	///     binary-parity values.
	/// </summary>
	public static class BoardLayout
	{
		/// <summary>Sensor ids: Tap 0-7, A 8-15, B 16-23, C 24, D 25-32, E 33-40.</summary>
		public const int SensorCount = 41;

		public const int TapCount     = 8;
		public const int ASensorCount = 8;
		public const int BSensorCount = 8;
		public const int CSensorCount = 1;
		public const int DSensorCount = 8;
		public const int ESensorCount = 8;

		public const float PlayFieldRadius = 1f;

		/// <summary>Center circle radius used by curve folds and zig-zag inner points. Reconstructed.</summary>
		public const float CenterRadius = 0.335f;

		/// <summary>Outer screen touch ring (A) radius. Reconstructed.</summary>
		public const float AreaARadius = 0.82f;

		/// <summary>Inner screen touch ring (B) radius. Reconstructed.</summary>
		public const float AreaBRadius = 0.45f;

		/// <summary>Corner sensor ring (D) radius at half-lane angles. Reconstructed.</summary>
		public const float AreaDRadius = 0.96f;

		/// <summary>Mid sensor ring (E) radius at half-lane angles. Reconstructed.</summary>
		public const float AreaERadius = 0.64f;

		/// <summary>C zone (center touch circle) radius. Reconstructed.</summary>
		public const float CenterZoneRadius = 0.20f;

		/// <summary>
		///     Sensor ids: Tap0..7 -> 0..7, A -> 8..15, B -> 16..23, C -> 24, D -> 25..32, E -> 33..40.
		/// </summary>
		public static int GetSensorId(BoardLocation location)
		{
			switch (location.Group)
			{
				case SensorGroup.Tap:
					RequireIndex(location.Index, TapCount - 1);
					return location.Index;
				case SensorGroup.A:
					RequireIndex(location.Index, ASensorCount - 1);
					return TapCount + location.Index;
				case SensorGroup.B:
					RequireIndex(location.Index, BSensorCount - 1);
					return TapCount + ASensorCount + location.Index;
				case SensorGroup.C:
					return TapCount + ASensorCount + BSensorCount;
				case SensorGroup.D:
					RequireIndex(location.Index, DSensorCount - 1);
					return TapCount + ASensorCount + BSensorCount + CSensorCount + location.Index;
				case SensorGroup.E:
					RequireIndex(location.Index, ESensorCount - 1);
					return TapCount + ASensorCount + BSensorCount + CSensorCount + DSensorCount + location.Index;
				default:
					throw new System.ArgumentOutOfRangeException();
			}
		}

		public static BoardLocation GetLocation(int sensorId)
		{
			if (sensorId < 0 || sensorId >= SensorCount)
				throw new System.ArgumentOutOfRangeException(nameof(sensorId));

			if (sensorId < TapCount)
				return new BoardLocation(SensorGroup.Tap, sensorId);

			if (sensorId < TapCount + ASensorCount)
				return new BoardLocation(SensorGroup.A, sensorId - TapCount);

			if (sensorId < TapCount + ASensorCount + BSensorCount)
				return new BoardLocation(SensorGroup.B, sensorId - TapCount - ASensorCount);

			if (sensorId == TapCount + ASensorCount + BSensorCount)
				return new BoardLocation(SensorGroup.C, 0);

			if (sensorId < TapCount + ASensorCount + BSensorCount + CSensorCount + DSensorCount)
				return new BoardLocation(SensorGroup.D, sensorId - TapCount - ASensorCount - BSensorCount - CSensorCount);

			return new BoardLocation(SensorGroup.E,
			                         sensorId - TapCount - ASensorCount - BSensorCount - CSensorCount - DSensorCount);
		}

		public static Vector2 GetPosition(BoardLocation location)
		{
			var angle  = GetAngle(location);
			var radius = GetRadius(location);

			return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
		}

		/// <summary>
		///     Angular placement in radians, identical to the ported slide-generator basis.
		/// </summary>
		public static float GetAngle(BoardLocation location)
		{
			const float initialAngle = Geometry.Trigonometry.Tau / 4f - Geometry.Trigonometry.Tau / 16f;

			var angle = initialAngle - Geometry.Trigonometry.Tau / 8f * location.Index;

			if (location.Group is SensorGroup.D or SensorGroup.E) angle += Geometry.Trigonometry.Tau / 16f;

			return angle;
		}

		public static float GetRadius(BoardLocation location)
		{
			return location.Group switch
			{
				SensorGroup.Tap => PlayFieldRadius,
				SensorGroup.A   => AreaARadius,
				SensorGroup.B   => AreaBRadius,
				SensorGroup.C   => 0f,
				SensorGroup.D   => AreaDRadius,
				SensorGroup.E   => AreaERadius,
				_               => throw new System.ArgumentOutOfRangeException()
			};
		}

		/// <summary>
		///     Radial band of a ring group. Boundaries are the midpoints between the radii of the
		///     radius-ordered sensor sequence C(0), B(.45), E(.64), A(.82), D(.96), Tap(1.0); the C/B
		///     boundary is the C zone radius. Reconstructed: bands tile the board so every point
		///     belongs to at most one ring per radius, with no inaccessible dead zones.
		/// </summary>
		private static void GetBand(SensorGroup group, out float inner, out float outer)
		{
			switch (group)
			{
				case SensorGroup.Tap:
					inner = 0.90f;
					outer = 1.18f;
					return;
				case SensorGroup.A:
					inner = 0.73f;
					outer = 0.89f;
					return;
				case SensorGroup.B:
					inner = CenterZoneRadius;
					outer = 0.545f;
					return;
				case SensorGroup.D:
					inner = 0.89f;
					outer = 0.98f;
					return;
				case SensorGroup.E:
					inner = 0.545f;
					outer = 0.73f;
					return;
				default:
					inner = 0f;
					outer = 0f;
					return;
			}
		}

		/// <summary>
		///     Sensors covered by a contact disc centred at <paramref name="point"/> (board-normalized
		///     coordinates, radius 1 = tap ring) with <paramref name="contactRadius"/> in the same
		///     board units:
		///     the C zone circle, the zone band of each ring group (nearest sensor by angle, plus the
		///     neighbouring sensor when the disc reaches across a sector boundary), every sensor whose
		///     position lies inside the disc, and the same-sector A contact of any covered tap sector
		///     (reconstructed overlap so ring taps also satisfy matching A checkpoints).
		///     Returns 0 for non-finite input or points beyond the board.
		/// </summary>
		public static ulong GetSensorMask(Vector2 point, float contactRadius)
		{
			if (float.IsNaN(point.x) || float.IsNaN(point.y) ||
			    float.IsInfinity(point.x) || float.IsInfinity(point.y) ||
			    float.IsNaN(contactRadius) || contactRadius < 0f)
				return 0UL;

			var mask   = 0UL;
			var radius = point.magnitude;
			var angle  = Mathf.Atan2(point.y, point.x);

			if (radius <= CenterZoneRadius + contactRadius)
				mask |= 1UL << GetSensorId(new BoardLocation(SensorGroup.C, 0));

			AddZoneGroup(ref mask, radius, angle, contactRadius, SensorGroup.Tap);
			AddZoneGroup(ref mask, radius, angle, contactRadius, SensorGroup.A);
			AddZoneGroup(ref mask, radius, angle, contactRadius, SensorGroup.B);
			AddZoneGroup(ref mask, radius, angle, contactRadius, SensorGroup.D);
			AddZoneGroup(ref mask, radius, angle, contactRadius, SensorGroup.E);

			var reachSqr = contactRadius * contactRadius;
			for (var sensor = 0; sensor < SensorCount; sensor++)
			{
				var position = GetPosition(GetLocation(sensor));
				var dx       = position.x - point.x;
				var dy       = position.y - point.y;

				if (dx * dx + dy * dy <= reachSqr)
					mask |= 1UL << sensor;
			}

			// Tap -> A overlap: contacts in a tap sector near the ring also cover the same-sector A sensor.
			for (var i = 0; i < TapCount; i++)
			{
				if ((mask & (1UL << i)) == 0)
					continue;

				mask |= 1UL << GetSensorId(new BoardLocation(SensorGroup.A, i));
			}

			return mask;
		}

		private static void AddZoneGroup(ref ulong mask,
		                                 float radius,
		                                 float angle,
		                                 float contactRadius,
		                                 SensorGroup group)
		{
			GetBand(group, out var inner, out var outer);
			if (radius < inner || radius > outer)
				return;

			var count = group switch
			{
				SensorGroup.Tap => TapCount,
				SensorGroup.A   => ASensorCount,
				SensorGroup.B   => BSensorCount,
				SensorGroup.D   => DSensorCount,
				SensorGroup.E   => ESensorCount,
				_               => 0
			};

			if (count <= 1)
				return;

			var halfSpacing = Mathf.PI / count;

			var best     = 0;
			var bestGap  = float.MaxValue;
			var bestSign = 0f;

			for (var i = 0; i < count; i++)
			{
				var sensorAngle = GetAngle(new BoardLocation(group, i));
				var delta       = NormalizeAngle(angle - sensorAngle);
				var gap         = Mathf.Abs(delta);

				if (gap < bestGap)
				{
					bestGap  = gap;
					best     = i;
					bestSign = delta;
				}
			}

			mask |= 1UL << GetSensorId(new BoardLocation(group, best));

			// The disc reaches across the nearer sector boundary: include that neighbour. The angle
			// basis decreases with index, so a positive delta points at index-1.
			var arcToBoundary = (halfSpacing - bestGap) * radius;
			if (arcToBoundary > contactRadius)
				return;

			var neighbour = bestSign >= 0f ? (best + count - 1) % count : (best + 1) % count;
			mask |= 1UL << GetSensorId(new BoardLocation(group, neighbour));
		}

		private static float NormalizeAngle(float radians)
		{
			const float twoPi = Mathf.PI * 2f;

			radians %= twoPi;
			if (radians > Mathf.PI)
				radians -= twoPi;
			else if (radians < -Mathf.PI)
				radians += twoPi;

			return radians;
		}

		/// <summary>
		///     Nearest non-tap sensor (C, A, B, D, E) to a point by square distance; returns the sensor
		///     id, or -1 when the point lies beyond the board's outer extent.
		/// </summary>
		public static int GetClosestAreaSensor(Vector2 point)
		{
			var bestId  = -1;
			var bestSqr = float.MaxValue;

			for (var sensor = 0; sensor < SensorCount; sensor++)
			{
				var location = GetLocation(sensor);

				if (location.Group == SensorGroup.Tap)
					continue;

				var position = GetPosition(location);
				var sqr      = (position - point).sqrMagnitude;

				if (sqr < bestSqr)
				{
					bestSqr = sqr;
					bestId  = sensor;
				}
			}

			if (bestId < 0)
				return -1;

			// Plausibility guard: a point farther than the ring plus the center circle cannot be
			// touching any on-board area sensor.
			var outerLimit = PlayFieldRadius + CenterRadius;

			return point.magnitude <= outerLimit ? bestId : -1;
		}

		private static void RequireIndex(int index, int max)
		{
			if (index < 0 || index > max)
				throw new System.ArgumentOutOfRangeException(nameof(index));
		}
	}
}
