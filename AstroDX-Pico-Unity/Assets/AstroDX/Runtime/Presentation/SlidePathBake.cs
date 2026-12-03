using System;
using System.Collections.Generic;
using AstroDX.Runtime;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Baked slide path data: concatenated branch polylines with cumulative arc lengths (for star
	///     traversal) and precomputed arrow placements (positions + travel directions) spaced by the
	///     reconstructed legacy ArrowDistance. Produced once per chart (cached across retries);
	///     per-frame use is read-only and allocation-free.
	/// </summary>
	public sealed class SlidePathBake
	{
		/// <summary>Arrow spacing along the path, normalized board units (tighter official-style spacing).</summary>
		public const float ArrowSpacing = 0.21f;

		public const int MaxBranches = 8;

		public Vector2[] Points       = Array.Empty<Vector2>(); // branches concatenated
		public int[]     BranchStart  = Array.Empty<int>();
		public int[]     BranchCount  = Array.Empty<int>();
		public float[]   BranchLength = Array.Empty<float>();
		public float[]   Cumulative   = Array.Empty<float>(); // per point, cumulative arc length within its branch
		public Vector2[] ArrowPoints  = Array.Empty<Vector2>();
		public float[]   ArrowAngles  = Array.Empty<float>(); // radians, direction of travel at that arrow
		public float[]   ArrowProgress = Array.Empty<float>(); // normalized [0..1] along its branch
		public Vector2   EndPoint;
		public int       BranchTotal;

		/// <summary>Builds the bake from engine-baked slide geometry.</summary>
		public static SlidePathBake Build(CompiledSlidePath path, bool denseArrows = false)
		{
			var bake = new SlidePathBake();
			if (path?.Branches == null || path.Branches.Length == 0)
				return bake;

			var branchCount = Mathf.Min(path.Branches.Length, MaxBranches);

			var totalPoints = 0;
			for (var b = 0; b < branchCount; b++)
			{
				var pts = path.Branches[b];
				if (pts != null && pts.Length > 0)
					totalPoints += pts.Length;
			}

			if (totalPoints == 0)
				return bake;

			bake.Points       = new Vector2[totalPoints];
			bake.BranchStart  = new int[branchCount];
			bake.BranchCount  = new int[branchCount];
			bake.BranchLength = new float[branchCount];
			bake.Cumulative   = new float[totalPoints];
			bake.BranchTotal  = branchCount;

			var writeIdx = 0;
			var arrows   = new List<Vector2>(64);
			var angles   = new List<float>(64);
			var progresses = new List<float>(64);

			for (var b = 0; b < branchCount; b++)
			{
				var pts = path.Branches[b];
				if (pts == null || pts.Length == 0)
				{
					bake.BranchStart[b]  = writeIdx;
					bake.BranchCount[b]  = 0;
					bake.BranchLength[b] = 0f;
					continue;
				}

				bake.BranchStart[b] = writeIdx;
				bake.BranchCount[b] = pts.Length;

				var cumulative = 0f;
				for (var i = 0; i < pts.Length; i++)
				{
					bake.Points[writeIdx] = pts[i];
					if (i > 0)
						cumulative += Vector2.Distance(pts[i - 1], pts[i]);

					bake.Cumulative[writeIdx] = cumulative;
					writeIdx++;
				}

				bake.BranchLength[b] = cumulative;
				bake.EndPoint        = pts[^1];

				if (cumulative > 1e-4f)
				{
					float spacing = denseArrows ? 0.12f : ArrowSpacing;
					for (var d = spacing * 0.5f; d <= cumulative; d += spacing)
					{
						float norm = d / cumulative;
						SampleBranch(bake, b, norm, out var pos, out var angle);
						arrows.Add(pos);
						angles.Add(angle);
						progresses.Add(norm);
					}
				}
			}

			bake.ArrowPoints = arrows.ToArray();
			bake.ArrowAngles = angles.ToArray();
			bake.ArrowProgress = progresses.ToArray();
			return bake;
		}

		/// <summary>Samples a point (and travel direction) at normalized t of one branch.</summary>
		public static void SampleBranch(SlidePathBake bake, int branch, float t, out Vector2 position, out float angle)
		{
			var start = bake.BranchStart[branch];
			var count = bake.BranchCount[branch];
			if (count <= 0)
			{
				position = Vector2.zero;
				angle    = 0f;
				return;
			}

			if (count == 1)
			{
				position = bake.Points[start];
				angle    = 0f;
				return;
			}

			var branchLength = bake.BranchLength[branch];
			var target       = Mathf.Clamp01(t) * branchLength;

			// Cumulative lengths are monotonic within a branch; binary search the containing segment.
			var lo = start;
			var hi = start + count - 1;
			while (lo < hi)
			{
				var mid    = (lo + hi) >> 1;
				var midLen = bake.Cumulative[mid] - bake.Cumulative[start];
				if (midLen < target)
					lo = mid + 1;
				else
					hi = mid;
			}

			var idx     = Mathf.Max(start + 1, lo);
			var prevLen = bake.Cumulative[idx - 1] - bake.Cumulative[start];
			var curLen  = bake.Cumulative[idx] - bake.Cumulative[start];
			var segLen  = Mathf.Max(1e-6f, curLen - prevLen);
			var localT  = Mathf.Clamp01((target - prevLen) / segLen);

			var a = bake.Points[idx - 1];
			var b = bake.Points[idx];
			position = Vector2.Lerp(a, b, localT);
			var dir  = b - a;
			angle    = Mathf.Atan2(dir.y, dir.x);
		}
	}
}
