using System;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Procedural mesh geometry generators used by the board rig. Writers fill caller-supplied buffers —
	///     no allocations. Units are normalized board coordinates (radius 1 = tap ring); the board
	///     transform scales them to metres.
	/// </summary>
	public static class MeshShapes
	{
		/// <summary>Filled circle: `segments` verts, `segments - 2` triangles (fan).</summary>
		public static void Circle(Vector2[] verts, int[] tris, in Vector2 center, float radius, int segments)
		{
			segments = Mathf.Max(8, segments);
			for (var i = 0; i < segments; i++)
			{
				var a = (float)(Math.PI * 2.0 * i / segments);
				verts[i] = new Vector2(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius);
			}

			for (var i = 0; i < segments - 2; i++)
			{
				tris[i * 3]     = 0;
				tris[i * 3 + 1] = i + 1;
				tris[i * 3 + 2] = i + 2;
			}
		}

		/// <summary>Annulus: `segments * 2` verts, `segments * 6` triangle indices.</summary>
		public static void Ring(Vector2[] verts, int[] tris, in Vector2 center, float innerR, float outerR, int segments)
		{
			segments = Mathf.Max(8, segments);
			for (var i = 0; i < segments; i++)
			{
				var a    = (float)(Math.PI * 2.0 * i / segments);
				var cosA = Mathf.Cos(a);
				var sinA = Mathf.Sin(a);
				verts[i * 2]     = new Vector2(center.x + cosA * innerR, center.y + sinA * innerR);
				verts[i * 2 + 1] = new Vector2(center.x + cosA * outerR, center.y + sinA * outerR);
			}

			for (var i = 0; i < segments; i++)
			{
				var cur = i * 2;
				var nxt = ((i + 1) % segments) * 2;
				var t   = i * 6;
				tris[t]     = cur;
				tris[t + 1] = cur + 1;
				tris[t + 2] = nxt;
				tris[t + 3] = cur + 1;
				tris[t + 4] = nxt + 1;
				tris[t + 5] = nxt;
			}
		}
	}
}
