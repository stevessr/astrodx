using UnityEngine;

namespace AstroDX.Runtime.Geometry
{
	/// <summary>
	///     Ported from AstroDX public core-dump <c>Scripts/Contexts/Gameplay/SlideGenerators/SlideGenerator.cs</c>
	///     (commit 4cfd3a3). The original referenced <c>RenderManager</c> constants
	///     (<c>PlayFieldRadius</c>, <c>AreaARadius</c>, <c>AreaBRadius</c>, <c>AreaDRadius</c>, <c>AreaERadius</c>)
	///     and SimaiSharp <c>NoteGroup</c>/<c>Location</c> through <c>AstroDX.Contexts.Gameplay.PlayerScope</c>.
	///     This port replaces those with <see cref="Contracts.BoardLayout"/> constants and the shared
	///     <see cref="Contracts.BoardLocation"/>/<see cref="Contracts.SensorGroup"/> contract types, keeping the
	///     angle basis exact: initial angle = Tau/4 - Tau/16, subtract Tau/8 per index; D/E groups add Tau/16.
	///     All radii normalized (play-field radius = 1).
	/// </summary>
	public abstract class SlideGenerator
	{
		public abstract float GetLength();

		public abstract void GetPoint(float t, out Vector2 position, out float rotation);

		protected static float GetRotation(in BoardLocation location)
		{
			const float initialAngle = Trigonometry.Tau / 4f - Trigonometry.Tau / 16f;

			var angle = initialAngle - Trigonometry.Tau / 8f * location.Index;

			if (location.Group is SensorGroup.D or SensorGroup.E) angle += Trigonometry.Tau / 16f;

			return angle;
		}

		public static Vector2 GetPosition(in BoardLocation location)
		{
			var radius = GetRadiusFromCenter(location);

			return GetPositionRadial(GetRotation(location), radius);
		}

		protected static Vector2 GetPositionRadial(in float rotationRadians,
		                                           in float radius = BoardLayout.PlayFieldRadius)
		{
			return new Vector2(Mathf.Cos(rotationRadians) * radius,
			                   Mathf.Sin(rotationRadians) * radius);
		}

		protected static float GetRadiusFromCenter(BoardLocation location)
		{
			return location.Group switch
			{
				SensorGroup.Tap => BoardLayout.PlayFieldRadius,
				SensorGroup.A   => BoardLayout.AreaARadius,
				SensorGroup.B   => BoardLayout.AreaBRadius,
				SensorGroup.C   => 0,
				SensorGroup.D   => BoardLayout.AreaDRadius,
				SensorGroup.E   => BoardLayout.AreaERadius,
				_               => throw new System.ArgumentOutOfRangeException()
			};
		}
	}
}
