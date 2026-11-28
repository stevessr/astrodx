using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>Moves the imported button caps along the panel normal using the held tap lanes.</summary>
	internal sealed class CabinetButtonAnimation : IDisposable
	{
		internal const float PressDepthModelMetres = 0.010f;
		const int CapCount = 2 * BoardLayout.TapCount;

		readonly MeshRenderer _original;
		readonly GameObject _animated;
		readonly Mesh _mesh;
		readonly Transform[] _capBones;
		readonly Vector3 _pressOffset;
		readonly ButtonTravel[] _travel = new ButtonTravel[CapCount];

		CabinetButtonAnimation(MeshRenderer original, GameObject animated, Mesh mesh,
		                       Transform[] capBones, Vector3 pressOffset)
		{
			_original = original;
			_animated = animated;
			_mesh = mesh;
			_capBones = capBones;
			_pressOffset = pressOffset;
		}

		internal static CabinetButtonAnimation Create(Transform cabinetRoot)
		{
			foreach (MeshFilter filter in cabinetRoot.GetComponentsInChildren<MeshFilter>(true))
			{
				if (filter.name == "Buttons" && filter.TryGetComponent(out MeshRenderer renderer))
					return AttachToCaps(cabinetRoot, filter, renderer);
			}
			return null;
		}

		static CabinetButtonAnimation AttachToCaps(Transform cabinetRoot, MeshFilter filter, MeshRenderer original)
		{
			Mesh source = filter.sharedMesh;
			// A cabinet imported without Read/Write keeps its original caps and the board's target feedback.
			if (source == null || !source.isReadable || !original.enabled)
				return null;

			Quaternion panelRotation = Quaternion.Euler(-CabinetVisual.ModelPanelTiltDegrees, 0f, 0f);
			Vector3 panelUp = panelRotation * Vector3.up;
			Vector3 panelOutward = panelRotation * Vector3.forward;
			Matrix4x4 meshToCabinet = cabinetRoot.worldToLocalMatrix * filter.transform.localToWorldMatrix;
			Vector3 pressOffset = meshToCabinet.inverse.MultiplyVector(-panelOutward * PressDepthModelMetres);

			var laneDirections = new Vector2[BoardLayout.TapCount];
			for (int lane = 0; lane < laneDirections.Length; lane++)
				laneDirections[lane] = BoardLayout.GetPosition(new BoardLocation(SensorGroup.Tap, lane));

			// Each cap is a separate group of vertices in the single imported Buttons mesh.
			// Bind each vertex rigidly to its cap so the mesh keeps its original surface and one renderer.
			Vector3[] vertices = source.vertices;
			var weights = new BoneWeight[vertices.Length];
			int capsFound = 0;
			for (int i = 0; i < vertices.Length; i++)
			{
				Vector3 point = meshToCabinet.MultiplyPoint3x4(vertices[i]);
				int cap = GetCapIndex(point, panelUp, laneDirections);
				weights[i] = new BoneWeight { boneIndex0 = cap, weight0 = 1f };
				capsFound |= 1 << cap;
			}

			if (capsFound != (1 << CapCount) - 1)
				return null;

			var animated = new GameObject("AnimatedButtons") { layer = original.gameObject.layer };
			animated.transform.SetParent(filter.transform, false);

			var bones = new Transform[CapCount];
			var bindposes = new Matrix4x4[CapCount];
			for (int cap = 0; cap < CapCount; cap++)
			{
				bones[cap] = new GameObject("ButtonCap" + (cap + 1)).transform;
				bones[cap].SetParent(animated.transform, false);
				bindposes[cap] = Matrix4x4.identity;
			}

			Mesh mesh = Object.Instantiate(source);
			mesh.name = "AstroDX.CabinetButtonCaps";
			mesh.bindposes = bindposes;
			mesh.boneWeights = weights;

			var renderer = animated.AddComponent<SkinnedMeshRenderer>();
			renderer.sharedMesh = mesh;
			renderer.rootBone = animated.transform;
			renderer.bones = bones;
			renderer.sharedMaterials = original.sharedMaterials;
			renderer.shadowCastingMode = original.shadowCastingMode;
			renderer.receiveShadows = original.receiveShadows;
			renderer.lightProbeUsage = original.lightProbeUsage;
			renderer.reflectionProbeUsage = original.reflectionProbeUsage;
			renderer.sortingLayerID = original.sortingLayerID;
			renderer.sortingOrder = original.sortingOrder;

			Bounds restBounds = source.bounds;
			var pressedBounds = new Bounds(restBounds.center + pressOffset, restBounds.size);
			restBounds.Encapsulate(pressedBounds);
			renderer.localBounds = restBounds;
			original.enabled = false;
			return new CabinetButtonAnimation(original, animated, mesh, bones, pressOffset);
		}

		static int GetCapIndex(Vector3 point, Vector3 panelUp, Vector2[] laneDirections)
		{
			bool rightStation = point.x < 0f;
			float centreX = rightStation ? CabinetVisual.ModelRightPlayfieldCentreX : CabinetVisual.ModelPlayfieldCentreX;
			var centre = new Vector3(centreX, CabinetVisual.ModelPlayfieldCentreY, CabinetVisual.ModelPlayfieldCentreZ);
			Vector3 offset = point - centre;
			// Cabinet +X is the player's left because Align faces the cabinet toward the board.
			var boardPoint = new Vector2(-offset.x, Vector3.Dot(offset, panelUp));
			int nearestLane = 0;
			float bestProjection = Vector2.Dot(boardPoint, laneDirections[0]);
			for (int lane = 1; lane < laneDirections.Length; lane++)
			{
				float projection = Vector2.Dot(boardPoint, laneDirections[lane]);
				if (projection > bestProjection)
				{
					nearestLane = lane;
					bestProjection = projection;
				}
			}

			return nearestLane + (rightStation ? BoardLayout.TapCount : 0);
		}

		internal void Tick(float deltaTime, ulong heldMask, bool mirrorRight)
		{
			if (deltaTime <= 0f)
				return;

			for (int cap = 0; cap < _capBones.Length; cap++)
			{
				int lane = cap % BoardLayout.TapCount;
				bool held = (cap < BoardLayout.TapCount || mirrorRight) && (heldMask & (1UL << lane)) != 0;
				if (_travel[cap].Advance(deltaTime, held))
					_capBones[cap].localPosition = _pressOffset * _travel[cap].Depth;
			}
		}

		public void Dispose()
		{
			if (_animated != null)
				_animated.SetActive(false);
			if (_original != null)
				_original.enabled = true;
			if (Application.isPlaying)
			{
				Object.Destroy(_animated);
				Object.Destroy(_mesh);
			}
			else
			{
				Object.DestroyImmediate(_animated);
				Object.DestroyImmediate(_mesh);
			}
		}
	}

	/// <summary>Critically damped travel for a cap that presses quickly and springs back more slowly.</summary>
	internal struct ButtonTravel
	{
		const float PressSmoothTime = 0.014f;
		const float ReleaseSmoothTime = 0.048f;

		float _velocity;

		internal float Depth { get; private set; }

		internal bool Advance(float deltaTime, bool held)
		{
			float target = held ? 1f : 0f;
			if (Depth == target)
				return false;

			float previousDepth = Depth;
			if (_velocity * (target - Depth) < 0f)
				_velocity = 0f;

			float smoothTime = held ? PressSmoothTime : ReleaseSmoothTime;
			Depth = Mathf.Clamp01(Mathf.SmoothDamp(Depth, target, ref _velocity, smoothTime, Mathf.Infinity, deltaTime));
			if (Mathf.Abs(Depth - target) < 0.001f)
			{
				Depth = target;
				_velocity = 0f;
			}
			return Depth != previousDepth;
		}
	}
}
