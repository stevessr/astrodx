using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     A mesh rendered with the owned unlit transparent material. Each instance holds preallocated
	///     vertex/index buffers that are filled once (static geometry) or updated in-place (dynamic notes).
	///     Never creates new arrays after construction; all updates write into the same lists and call
	///     Upload once per visual change, not per frame.
	/// </summary>
	public sealed class ProceduralMesh
	{
		/// <summary>The mesh this instance draws (owned by this instance).</summary>
		public readonly Mesh Mesh;
		public readonly MeshFilter Filter;
		public readonly MeshRenderer Renderer;
		public readonly MaterialPropertyBlock Block;

		Color _color = Color.white;
		Texture _texture;
		bool _propertyDirty = true;
		bool _visible = true;

		public ProceduralMesh(Transform parent, Material material, string name)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);

			Mesh = new Mesh { name = name };
			Mesh.MarkDynamic();

			Filter   = go.AddComponent<MeshFilter>();
			Renderer = go.AddComponent<MeshRenderer>();

			Filter.sharedMesh = Mesh;
			Renderer.sharedMaterial = material;
			Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			Renderer.receiveShadows = false;
			Renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			Renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

			Block = new MaterialPropertyBlock();
		}

		public void SetColor(in Color color)
		{
			if (_color.Equals(color))
				return;
			_color = color;
			_propertyDirty = true;
			FlushProperties();
		}

		public void SetTexture(Texture texture)
		{
			var next = texture ? texture : TextureCache.White;
			if (ReferenceEquals(_texture, next))
				return;
			_texture = next;
			_propertyDirty = true;
			FlushProperties();
		}

		void FlushProperties()
		{
			if (!_propertyDirty)
				return;
			_propertyDirty = false;
			Block.SetColor(ShaderProperty.Color, _color);
			Block.SetTexture(ShaderProperty.MainTex, _texture ? _texture : TextureCache.White);
			Renderer.SetPropertyBlock(Block);
		}

		public bool Visible => _visible;

		public void SetVisible(bool visible)
		{
			if (_visible == visible)
				return;
			_visible         = visible;
			Renderer.enabled = visible;
		}

		/// <summary>Recomputes mesh bounds; call once after a geometry mutation (not per frame).</summary>
		public void Upload()
		{
			Mesh.RecalculateBounds();
		}
	}
}
