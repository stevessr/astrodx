using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Material cache: materials are created once from the owned AstroDX unlit transparent shader and
	///     reused by every board/feedback mesh; nothing is created per frame or per note.
	///     The shader lives in this assembly's Resources folder so Unity always includes it in the player
	///     build (Resources assets are never stripped), avoiding the "Shader.Find on an unreferenced
	///     shader" failure mode. If it cannot be loaded, the built-in sprite shader is used as a fallback.
	/// </summary>
	public sealed class VisualMaterialCache
	{
		public const string ShaderResourceName = "AstroDXVisualShader";

		public readonly Shader   Shader;
		public readonly Material Solid;

		public VisualMaterialCache()
		{
			Shader = Resources.Load<Shader>(ShaderResourceName);
			if (Shader == null)
				Shader = UnityEngine.Shader.Find("AstroDX/UnlitTransparent");
			if (Shader == null)
				Shader = UnityEngine.Shader.Find("Sprites/Default");

			Solid = new Material(Shader) { name = "AstroDX.Solid" };
			Solid.SetTexture(ShaderProperty.MainTex, TextureCache.White);
		}
	}

	/// <summary>Shader property ids cached once.</summary>
	public static class ShaderProperty
	{
		public static readonly int MainTex = UnityEngine.Shader.PropertyToID("_MainTex");
		public static readonly int Color   = UnityEngine.Shader.PropertyToID("_Color");
	}

	/// <summary>1x1 white texture used for solid materials; created once.</summary>
	public static class TextureCache
	{
		static Texture2D _white;

		public static Texture2D White
		{
			get
			{
				if (_white == null)
				{
					_white      = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
					_white.name = "AstroDX.White";
					_white.SetPixel(0, 0, Color.white);
					_white.Apply(updateMipmaps: false, makeNoLongerReadable: true);
				}
				return _white;
			}
		}
	}
}
