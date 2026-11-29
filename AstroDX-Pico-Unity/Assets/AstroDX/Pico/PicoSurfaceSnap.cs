#if UNITY_ANDROID && !UNITY_EDITOR
#define ASTRODX_PICO_SENSE
#endif

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

#if ASTRODX_PICO_SENSE
using Unity.XR.PXR;
#endif

namespace AstroDX.Pico
{
	/// <summary>Which real surface the board is asked to sit against.</summary>
	public enum PicoSnapSurface
	{
		None = 0,
		Wall = 1,
		Floor = 2,
		Ceiling = 3,
	}

	/// <summary>
	///     Aligns the playfield with the real room using PICO's plane-aware scene data.
	///     <para>
	///     A snap samples the detected planes once and reports where the board should go for the
	///     surface the player faces: a wall puts the board flat against it a reach in front, a floor
	///     stands the board up on it, a ceiling hangs it overhead. Only Floor, Wall and Ceiling are
	///     eligible; desk, door and window are noise for a playfield and are ignored.
	///     </para>
	///     <para>
	///     The provider runs for one sample and stops again, so a session that never snaps never pays
	///     for scene meshing. The plane geometry is a plain struct, not the SDK's, so the placement
	///     maths compiles and is testable on every platform; only the query itself is device-gated.
		///     Every failure resolves to <see cref="PicoSnapSurface.None" />.
	///     </para>
	/// </summary>
	public static class PicoSurfaceSnap
	{
		/// <summary>Distance in front of the wall the board sits once stuck on it.</summary>
		public const float WallReachMetres = 0.62f;

		/// <summary>Height above a floor plane that the board is mounted at.</summary>
		public const float FloorMountHeightMetres = 1.05f;

		/// <summary>Distance below a ceiling plane that the board is mounted at.</summary>
		public const float CeilingDropMetres = 1.20f;

		/// <summary>Planes farther than this from the head are not worth considering.</summary>
		const float MaximumPlaneDistanceMetres = 12f;

		/// <summary>Minimum gaze alignment with a plane before it can win a snap.</summary>
		const float MinimumAlignment = 0.25f;

		/// <summary>One detected plane, orientation-only (no SDK types so this stays portable).</summary>
		public readonly struct Plane
		{
			public readonly PicoSnapSurface Surface;
			public readonly Vector3 Position;
			public readonly Quaternion Rotation;

			public Plane(PicoSnapSurface surface, Vector3 position, Quaternion rotation)
			{
				Surface = surface;
				Position = position;
				Rotation = rotation;
			}
		}

		/// <summary>Where the board should go, and how far the plane it chose was.</summary>
		public readonly struct Result
		{
			public readonly PicoSnapSurface Surface;
			public readonly Vector3 Position;
			public readonly Quaternion Rotation;
			public readonly float Distance;

			public Result(PicoSnapSurface surface, Vector3 position, Quaternion rotation, float distance)
			{
				Surface = surface;
				Position = position;
				Rotation = rotation;
				Distance = distance;
				}

			public bool Valid => Surface != PicoSnapSurface.None;
		}
		/// <summary>
		///     Chooses the eligible plane the player faces most squarely. A wall is scored by how
		///     close the gaze is to its normal; a floor or ceiling by how far the gaze leaves the
		///     horizon, so looking across a room prefers the far wall over the floor underfoot.
		/// </summary>
		public static Result Pick(Vector3 eye, Vector3 gaze, IReadOnlyList<Plane> planes)
		{
			Result best = default;
			if (planes == null || !Finite(eye) || !Finite(gaze) || gaze.sqrMagnitude < 1e-6f)
				return best;

			gaze = gaze.normalized;
			float bestScore = MinimumAlignment;

			for (int i = 0; i < planes.Count; i++)
			{
				Plane plane = planes[i];
				if (plane.Surface == PicoSnapSurface.None)
					continue;
				if (!Finite(plane.Position) || !Finite(plane.Rotation))
					continue;

				float distance = Vector3.Distance(eye, plane.Position);
				if (!(distance <= MaximumPlaneDistanceMetres))
					continue;

				// Face the normal back toward the player; scene planes may report either winding.
				Vector3 normal = plane.Rotation * Vector3.up;
				if (Vector3.Dot(normal, eye - plane.Position) < 0f)
					normal = -normal;

				float score = plane.Surface == PicoSnapSurface.Wall
					? Mathf.Abs(Vector3.Dot(gaze, normal))
					: 1f - Mathf.Abs(gaze.y);

				if (score <= bestScore)
					continue;

				bestScore = score;
				best = Place(plane.Surface, plane.Position, normal, gaze, distance);
			}

			return best;
		}

		/// <summary>Board pose for one plane: a reach in front of it, mounted at the surface's height.</summary>
		static Result Place(PicoSnapSurface surface, Vector3 planePoint, Vector3 normal, Vector3 gaze, float distance)
		{
			Vector3 flat = Vector3.ProjectOnPlane(gaze, Vector3.up);
			flat = flat.sqrMagnitude < 1e-4f ? Vector3.forward : flat.normalized;

			Vector3 position;
			Quaternion rotation;
			switch (surface)
			{
				case PicoSnapSurface.Wall:
					// Flat against the wall, a reach in front of it; never below standing height.
					position = planePoint + normal * WallReachMetres;
					position.y = Mathf.Max(position.y, WallReachMetres);
					rotation = Quaternion.LookRotation(-flat, Vector3.up);
					break;

				case PicoSnapSurface.Floor:
					position = planePoint + flat * WallReachMetres + Vector3.up * FloorMountHeightMetres;
					rotation = Quaternion.LookRotation(flat, Vector3.up);
					break;

				default:
					position = planePoint + flat * WallReachMetres - Vector3.up * CeilingDropMetres;
					rotation = Quaternion.LookRotation(flat, Vector3.down);
					break;
			}

			return new Result(surface, position, rotation, distance);
		}

		// ---- main-thread bridge -------------------------------------------------------------------
		// The app assembly cannot reference this one, so it calls these two methods by reflection:
		// RequestSnap once on the frame the player commits, then TryTakeResult each frame until it
		// reports true. That keeps the async sample off the app's side of the assembly boundary and
		// means a device that never snaps never starts a task.

		static readonly object Gate = new object();
		static bool _running;
		static bool _ready;
		static Result _result;

		/// <summary>False while a previous request is still sampling; the caller should not queue another.</summary>
		public static bool RequestIdle
		{
			get
			{
				lock (Gate)
					return !_running;
			}
		}

		/// <summary>Starts one sample from the given head transform. Ignored while one is already running.</summary>
		public static void RequestSnap(Transform head)
		{
			if (head == null)
				return;

			lock (Gate)
			{
				if (_running)
					return;
				_running = true;
				_ready = false;
				_result = default;
			}

			RunAsync(head);
		}

		static async void RunAsync(Transform head)
		{
			Result result = default;
			try
			{
				result = await SampleAsync(head);
			}
			catch (Exception)
			{
				// SampleAsync swallows its own failures; this is belt and braces for a broken task.
			}

			lock (Gate)
			{
				_result = result;
				_ready = true;
				_running = false;
			}
		}

		/// <summary>
		///     Reports a finished sample once. <paramref name="surface" /> is the enum's numeric value
		///     so the caller needs no reference to this type; 0 means nothing usable was found.
		/// </summary>
		public static bool TryTakeResult(out int surface, out Vector3 position, out Quaternion rotation)
		{
			lock (Gate)
			{
				if (!_ready)
				{
					surface = 0;
					position = default;
					rotation = default;
					return false;
				}

				_ready = false;
				surface = (int)_result.Surface;
				position = _result.Position;
				rotation = _result.Rotation;
				_result = default;
				return true;
			}
		}

		static bool Finite(Vector3 value) =>
			float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

		static bool Finite(Quaternion value) =>
			float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z) && float.IsFinite(value.w);

#if ASTRODX_PICO_SENSE
		static readonly List<Plane> Sampled = new List<Plane>(16);

		/// <summary>
		///     Samples the room's detected planes once and picks the best snap. Device only: the
		///     provider is started for the duration of the sample and stopped again. Never throws;
		///     resolves to an invalid <see cref="Result" /> when nothing usable is detected.
		/// </summary>
		public static async Task<Result> SampleAsync(Transform head, CancellationToken token = default)
		{
			if (head == null)
				return default;

			Vector3 eye = head.position;
			Vector3 gaze = head.forward;
			Sampled.Clear();
			try
			{
				PxrResult started = await PXR_MixedReality.StartSenseDataProvider(
					PxrSenseDataProviderType.PlaneDetection, token);
				if (started != PxrResult.SUCCESS)
					return default;

				var query = await PXR_MixedReality.QueryPlaneAnchorAsync(token);
				if (query.result != PxrResult.SUCCESS || query.meshInfos == null)
					return default;

				for (int i = 0; i < query.meshInfos.Count; i++)
				{
					PxrPlaneData detected = query.meshInfos[i];
					Sampled.Add(new Plane(Classify(detected.orientationMode), detected.position, detected.rotation));
				}
			}
			catch (Exception)
			{
				return default;
			}
			finally
			{
				try
				{
					// StopSenseDataProvider is synchronous in this SDK (unlike Start), so it is
					// called for its side effect rather than awaited.
					PXR_MixedReality.StopSenseDataProvider(PxrSenseDataProviderType.PlaneDetection);
				}
				catch (Exception)
				{
					// Stopping a provider that never started says nothing useful to the player.
				}
			}

			return Pick(eye, gaze, Sampled);
		}

		static PicoSnapSurface Classify(PxrPlaneOrientation orientation) =>
			orientation switch
			{
				PxrPlaneOrientation.Vertical => PicoSnapSurface.Wall,
				PxrPlaneOrientation.HorizontalUpward => PicoSnapSurface.Floor,
				PxrPlaneOrientation.HorizontalDownward => PicoSnapSurface.Ceiling,
				_ => PicoSnapSurface.None,
			};
#else
		/// <summary>
		///     Plane sensing is a device feature. On every other platform this reports no candidate so
		///     the caller keeps the board where it was; <see cref="Pick" /> still compiles and is tested.
		/// </summary>
		public static Task<Result> SampleAsync(Transform head, CancellationToken token = default) =>
			Task.FromResult(default(Result));
#endif
	}
}
