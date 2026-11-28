using System.Collections.Generic;
using UnityEngine;

namespace AstroDX.Runtime.Geometry
{
	/// <summary>
	///     Reconstructed from AstroDX public core-dump <c>FanSlideSegmentHandler.cs</c> (commit 4cfd3a3).
	///     The original fan handler renders a three-pronged fan from the note position toward the
	///     ring locations <c>index + 3</c>, <c>index + 4</c>, <c>index + 5</c> (mod 8), with the center
	///     prong used for arrow layout (<c>GenerateArrows</c> lerps along <c>_endPositions[1]</c>) and
	///     judgement (<c>GetJudgementVector</c> returns <c>_endPositions[1]</c>). Sensor groups come from
	///     <c>GenerateSensors</c>: the A sensor under the note, the two B sensors at
	///     <c>index + 2</c>/<c>index + 6</c>, and the three A sensors at <c>index + 5</c>, <c>+3</c>, <c>+4</c>.
	///     This bake exposes that as three independent branch polylines plus three RequireAll checkpoint
	///     groups; the straight-line approximation is never used for fan geometry.
	/// </summary>
	public sealed class FanGenerator : SlideGenerator
	{
		private readonly Vector2 _startPosition;
		private readonly Vector2 _ccwEnd;
		private readonly Vector2 _centerEnd;
		private readonly Vector2 _cwEnd;

		public FanGenerator(IReadOnlyList<BoardLocation> vertices)
		{
			_startPosition = GetPosition(vertices[0]);

			var start = vertices[0];

			var ccwEndLocation = start;
			ccwEndLocation.Index += 3;

			var centerEndLocation = start;
			centerEndLocation.Index += 4;

			var cwEndLocation = start;
			cwEndLocation.Index += 5;

			_ccwEnd    = GetPosition(ccwEndLocation);
			_centerEnd = GetPosition(centerEndLocation);
			_cwEnd     = GetPosition(cwEndLocation);
		}

		public Vector2 StartPosition => _startPosition;
		public Vector2 CcwEnd => _ccwEnd;
		public Vector2 CenterEnd => _centerEnd;
		public Vector2 CwEnd => _cwEnd;

		/// <summary>
		///     Original handler reported <c>RenderManager.PlayFieldRadius * 2</c> (diameter) as the fan
		///     length; kept for parity.
		/// </summary>
		public override float GetLength()
		{
			return BoardLayout.PlayFieldRadius * 2;
		}

		/// <summary>
		///     Progresses along the center prong (matching the original star/arrow movement basis).
		///     Use <see cref="GetBranchPoint"/> for per-prong positions.
		/// </summary>
		public override void GetPoint(float t, out Vector2 position, out float rotation)
		{
			GetBranchPoint(1, t, out position, out rotation);
		}

		/// <summary>
		///     Branch 0 = CCW prong, 1 = center prong, 2 = CW prong.
		/// </summary>
		public void GetBranchPoint(int branch, float t, out Vector2 position, out float rotation)
		{
			var end = branch switch
			{
				0 => _ccwEnd,
				2 => _cwEnd,
				_ => _centerEnd
			};

			var segment = end - _startPosition;
			position = Vector2.Lerp(_startPosition, end, t);

			rotation = Mathf.Atan2(segment.y, segment.x);
		}
	}
}
