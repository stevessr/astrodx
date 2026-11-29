using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Physical grab hardware rendered onto the cabinet so moving and turning it has a visible
	///     affordance:
	///     <list type="bullet">
	///         <item>Five <b>move handles</b> — one rail on the front below the panel, one on each
	///         side (left, right, back) and one across the top. Grabbing any of them moves the
	///         cabinet with the hand (see <see cref="CabinetGrabController"/>).</item>
	///         <item>One <b>turn wheel</b> — an upright disc on the right side. Dragging it around
	///         the cabinet's vertical axis rotates the cabinet's yaw only, separately from moving.</item>
	///     </list>
	///     Everything is posed from the board transform every frame (like <see cref="CabinetVisual"/>)
	///     and hidden during song playback, so a grabbed handle can never interfere with gameplay.
	///     Grab volumes live here as board-local bounds; input and visuals always agree.
	/// </summary>
public sealed class CabinetHandleRig : IDisposable
{
		public readonly GameObject Root;

		readonly Mesh _railMesh;
		readonly Mesh _wheelMesh;
		readonly Material _material;

		public CabinetHandleRig(Transform parent, Material sharedMaterial)
		{
			Root = new GameObject("CabinetHandleRig");
			Root.transform.SetParent(parent, false);
			Root.SetActive(false);

			_railMesh = BuildRailMesh("AstroDX.CabinetHandle");
			_wheelMesh = BuildWheelMesh("AstroDX.CabinetTurnWheel");
			_material = sharedMaterial;

			for (int side = 0; side < HandleCount; side++)
				AddRail("Handle" + side, HandlePosition((HandleSide)side), HandleRotation((HandleSide)side));

			AddPart("TurnHandle", TurnWheelPosition, Quaternion.Euler(90f, 0f, 0f), TurnWheelScale, _wheelMesh);
		}

		public const int HandleCount = 5;

		public enum HandleSide { Front = 0, Left = 1, Right = 2, Back = 3, Top = 4 }

		/// <summary>Board-local centre of each move handle, in playfield-radius units (1 = tap ring).</summary>
		public static Vector3 HandlePosition(HandleSide side) => side switch
		{
			HandleSide.Front => new Vector3(0f, -1.02f, -0.18f),
			HandleSide.Left => new Vector3(-1.12f, 0.10f, -0.10f),
			HandleSide.Right => new Vector3(0.99f, 0.44f, -0.10f),
			HandleSide.Back => new Vector3(0f, 0.10f, 0.62f),
			HandleSide.Top => new Vector3(0f, 1.28f, 0.00f),
			_ => Vector3.zero
		};

		/// <summary>Board-local orientation: each rail runs along the edge it decorates.</summary>
		public static Quaternion HandleRotation(HandleSide side) => side switch
		{
			HandleSide.Left or HandleSide.Right => Quaternion.Euler(0f, 90f, 0f),
			HandleSide.Top => Quaternion.Euler(90f, 0f, 0f),
			_ => Quaternion.identity
		};

		/// <summary>Half extents shared by every rail's visual and grab volume.</summary>
		public static Vector3 HandleHalfExtents => new Vector3(0.50f, 0.045f, 0.10f);

		/// <summary>
			///     Board-local centre of the dedicated turn wheel (right side, chest height). It sits clear of
			///     the right rail's grab volume: gripping the wheel turns the cabinet and never drags it.
			/// </summary>
		public static Vector3 TurnWheelPosition => new Vector3(1.30f, 0.10f, -0.10f);

		/// <summary>Turn wheel dimensions: a thin upright disc.</summary>
		public static Vector3 TurnWheelScale => new Vector3(0.28f, 0.30f, 0.06f);

		/// <summary>Board-local volume around the wheel that accepts a grab (generous for comfort).</summary>
		public static Vector3 TurnVolumeHalfExtents => new Vector3(0.16f, 0.24f, 0.30f);

		/// <summary>True when a board-local point sits inside any move handle's grab volume.</summary>
		public static bool InAnyHandleVolume(Vector3 local)
		{
			Vector3 half = HandleHalfExtents;
			for (int i = 0; i < HandleCount; i++)
			{
				Vector3 centre = HandlePosition((HandleSide)i);
				Vector3 delta = local - centre;
				// Rotate the delta into the handle's own frame for the side and top rails.
				if (i == 1 || i == 2)
					delta = new Vector3(delta.z, delta.y, -delta.x);
				else if (i == 4)
					delta = new Vector3(delta.x, -delta.z, delta.y);

				if (Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.y) <= half.y && Mathf.Abs(delta.z) <= half.z)
					return true;
			}

			return false;
		}

		/// <summary>True when a board-local point sits inside the turn wheel's grab volume.</summary>
		public static bool InTurnWheelVolume(Vector3 local)
		{
			Vector3 half = TurnVolumeHalfExtents;
			Vector3 delta = local - TurnWheelPosition;
			return Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.y) <= half.y && Mathf.Abs(delta.z) <= half.z;
		}

		/// <summary>Poses the rig under <paramref name="board"/> and shows it when not playing.</summary>
		public void Follow(Transform board, bool visible)
		{
			if (Root == null)
				return;

			bool changed = Root.activeSelf != visible;
			if (changed)
				Root.SetActive(visible);
			if (!visible)
				return;

			Root.transform.SetPositionAndRotation(board.position, board.rotation);
			Root.transform.localScale = board.localScale;
		}

		void AddRail(string name, Vector3 localPosition, Quaternion localRotation) =>
			AddPart(name, localPosition, localRotation, Vector3.one, _railMesh);

		void AddPart(string name, Vector3 localPosition, Quaternion localRotation, Vector3 scale, Mesh mesh)
		{
			var go = new GameObject(name);
			go.transform.SetParent(Root.transform, false);
			go.transform.localPosition = localPosition;
			go.transform.localRotation = localRotation;
			go.transform.localScale = scale;

			var filter = go.AddComponent<MeshFilter>();
			filter.sharedMesh = mesh;
			var renderer = go.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = _material;
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			renderer.lightProbeUsage = LightProbeUsage.Off;
			renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
		}

		/// <summary>Rounded grab rail: a capsule-like bar along local +X, one unit long.</summary>
		static Mesh BuildRailMesh(string name)
		{
			const int Segments = 20;
			const float Radius = 0.5f;

			var vertices = new Vector3[(Segments + 1) * 2];
			var normals = new Vector3[vertices.Length];
			var uvs = new Vector2[vertices.Length];
			var triangles = new int[Segments * 6];

			for (int i = 0; i <= Segments; i++)
			{
				float angle = Mathf.PI * 2f * i / Segments;
				float sin = Mathf.Sin(angle);
				float cos = Mathf.Cos(angle);
				int index = i * 2;

				vertices[index] = new Vector3(-0.5f, sin * Radius, cos * Radius);
				normals[index] = new Vector3(0f, sin, cos);
				vertices[index + 1] = new Vector3(0.5f, sin * Radius, cos * Radius);
				normals[index + 1] = new Vector3(0f, sin, cos);
				uvs[index] = new Vector2((float)i / Segments, 0f);
				uvs[index + 1] = new Vector2((float)i / Segments, 1f);
			}

			int t = 0;
			for (int i = 0; i < Segments; i++)
			{
				int current = i * 2;
				int next = (i + 1) * 2;
				triangles[t++] = current;
				triangles[t++] = next;
				triangles[t++] = current + 1;
				triangles[t++] = current + 1;
				triangles[t++] = next;
				triangles[t++] = next + 1;
			}

			var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
			mesh.RecalculateBounds();
			return mesh;
		}

		/// <summary>Thin disc standing in the local XZ plane, turned around local Y after the 90° tilt.</summary>
		static Mesh BuildWheelMesh(string name)
		{
			const int Segments = 32;
			const float Radius = 0.5f;
			const float Thickness = 0.10f;

			var vertices = new Vector3[(Segments + 1) * 2 + 2];
			var normals = new Vector3[vertices.Length];
			var triangles = new int[Segments * 12];

			for (int i = 0; i <= Segments; i++)
			{
				float angle = Mathf.PI * 2f * i / Segments;
				float sin = Mathf.Sin(angle);
				float cos = Mathf.Cos(angle);
				int index = i * 2;

				vertices[index] = new Vector3(sin * Radius, cos * Radius, Thickness);
				normals[index] = new Vector3(0f, 0f, 1f);
				vertices[index + 1] = new Vector3(sin * Radius, cos * Radius, -Thickness);
				normals[index + 1] = new Vector3(0f, 0f, -1f);
			}

			int frontCentre = (Segments + 1) * 2;
			vertices[frontCentre] = new Vector3(0f, 0f, Thickness);
			normals[frontCentre] = Vector3.forward;
			int backCentre = frontCentre + 1;
			vertices[backCentre] = new Vector3(0f, 0f, -Thickness);
			normals[backCentre] = Vector3.back;

			int t = 0;
			for (int i = 0; i < Segments; i++)
			{
				int a = i * 2;
				int b = (i + 1) * 2;
				// Front cap
				triangles[t++] = frontCentre;
				triangles[t++] = a;
				triangles[t++] = b;
				// Back cap
				triangles[t++] = backCentre;
				triangles[t++] = b + 1;
				triangles[t++] = a + 1;
				// Rim
				triangles[t++] = a;
				triangles[t++] = b;
				triangles[t++] = b + 1;
				triangles[t++] = a;
				triangles[t++] = b + 1;
				triangles[t++] = a + 1;
			}

			var mesh = new Mesh { name = name, vertices = vertices, normals = normals, triangles = triangles };
			mesh.RecalculateBounds();
			return mesh;
		}

		public void Dispose()
		{
			DestroyObject(Root);
			DestroyObject(_railMesh);
			DestroyObject(_wheelMesh);
		}

		static void DestroyObject(Object target)
		{
			if (target == null)
				return;
			if (Application.isPlaying)
				Object.Destroy(target);
			else
				Object.DestroyImmediate(target);
		}
}
}
