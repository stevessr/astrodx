using UnityEngine;
using UnityEngine.UI;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>Color the rank glyphs before the Outline component adds its dark edge.</summary>
	public sealed class CabinetRankFoil : BaseMeshEffect
	{
		static readonly Color[] Stops = {
			new(0.50f, 0.91f, 1f), new(0.99f, 0.77f, 0.95f),
			new(1f, 0.95f, 0.56f), new(0.51f, 0.97f, 0.94f), new(0.85f, 0.72f, 1f)
		};

		public override void ModifyMesh(VertexHelper mesh)
		{
			if (!IsActive() || mesh.currentVertCount == 0) return;
			float left = float.PositiveInfinity, right = float.NegativeInfinity;
			float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
			var vertex = new UIVertex();
			for (int i = 0; i < mesh.currentVertCount; i++)
			{
				mesh.PopulateUIVertex(ref vertex, i);
				left = Mathf.Min(left, vertex.position.x);
				right = Mathf.Max(right, vertex.position.x);
				bottom = Mathf.Min(bottom, vertex.position.y);
				top = Mathf.Max(top, vertex.position.y);
			}
			for (int i = 0; i < mesh.currentVertCount; i++)
			{
				mesh.PopulateUIVertex(ref vertex, i);
				float x = Mathf.InverseLerp(left, right, vertex.position.x);
				float y = Mathf.InverseLerp(bottom, top, vertex.position.y);
				float band = Mathf.Clamp01(x * 0.71f + y * 0.29f) * (Stops.Length - 1);
				int index = Mathf.Min((int)band, Stops.Length - 2);
				Color32 color = Color.Lerp(Stops[index], Stops[index + 1], band - index);
				color.a = vertex.color.a;
				vertex.color = color;
				mesh.SetUIVertex(vertex, i);
			}
		}
	}
}
