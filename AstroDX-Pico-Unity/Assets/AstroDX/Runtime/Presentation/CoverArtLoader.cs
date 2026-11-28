using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Loads song cover textures (<c>bg.jpg</c> / <c>bg.png</c>) from disk with a small bounded
	///     cache so library browsing and gameplay bottom-cover display never re-decode the same file.
	/// </summary>
	public sealed class CoverArtLoader
	{
		readonly Dictionary<string, Texture2D> _cache = new(32);

		public Texture2D Load(string coverPath)
		{
			if (string.IsNullOrEmpty(coverPath))
				return null;

			if (_cache.TryGetValue(coverPath, out var cached))
				return cached;

			if (!File.Exists(coverPath))
				return null;

			byte[] bytes;
			try
			{
				bytes = File.ReadAllBytes(coverPath);
			}
			catch
			{
				return null;
			}

			if (bytes == null || bytes.Length == 0)
				return null;

			var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			if (!ImageConversion.LoadImage(tex, bytes, markNonReadable: true))
			{
				Object.DestroyImmediate(tex);
				return null;
			}

			tex.name = Path.GetFileName(coverPath);
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Bilinear;
			_cache[coverPath] = tex;
			return tex;
		}

		public void Dispose()
		{
			foreach (var kv in _cache)
			{
				if (kv.Value != null)
					Object.DestroyImmediate(kv.Value);
			}
			_cache.Clear();
		}
	}
}
