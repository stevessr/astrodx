using System.Collections.Generic;
using UnityEngine;

namespace AstroDX.Runtime.Geometry
{
	/// <summary>
	///     Ported from AstroDX public core-dump <c>RingCwGenerator.cs</c> (commit 4cfd3a3). Algorithm unchanged.
	/// </summary>
	public sealed class RingCwGenerator : SlideGenerator
	{
		private readonly float _angleSpan;
		private readonly float _endRadius;
		private readonly float _length;

		private readonly float _startRadius;
		private readonly float _startRotation;

		public RingCwGenerator(IReadOnlyList<BoardLocation> vertices)
		{
			var inPosition = GetPosition(vertices[0]);
			var inRadians  = Trigonometry.ToPolarAngle(inPosition);

			var outPosition = GetPosition(vertices[1]);
			var outRadians  = Trigonometry.ToPolarAngle(outPosition);

			_startRotation = inRadians;

			_angleSpan   = Trigonometry.GetAngleSpan(_startRotation, outRadians, true);
			_startRadius = GetRadiusFromCenter(vertices[0]);
			_endRadius   = GetRadiusFromCenter(vertices[1]);

			_length = _angleSpan * (_startRadius + _endRadius) / 2;
		}

		public override float GetLength()
		{
			return _length;
		}

		public override void GetPoint(float       t,
		                              out Vector2 position,
		                              out float   rotation)
		{
			var radiusAtT   = Mathf.Lerp(_startRadius, _endRadius, t);
			var rotationAtT = _startRotation - _angleSpan * t;

			position = new Vector2(Mathf.Cos(rotationAtT) * radiusAtT,
			                       Mathf.Sin(rotationAtT) * radiusAtT);

			rotation = rotationAtT - Trigonometry.Tau / 4;
		}
	}
}
