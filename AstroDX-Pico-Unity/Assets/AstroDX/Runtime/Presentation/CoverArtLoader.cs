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
		const int CacheLimit = 32;
		readonly Dictionary<string, (Texture2D Texture, LinkedListNode<string> Age)> _cache = new(CacheLimit);
		readonly LinkedList<string> _age = new();

		public Texture2D Load(string coverPath)
		{
			if (string.IsNullOrEmpty(coverPath))
				return null;

			if (_cache.TryGetValue(coverPath, out var cached))
			{
				_age.Remove(cached.Age);
				_age.AddLast(cached.Age);
				return cached.Texture;
			}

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
				Destroy(tex);
				return null;
			}

			tex.name = Path.GetFileName(coverPath);
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Bilinear;
			_cache.Add(coverPath, (tex, _age.AddLast(coverPath)));
			if (_cache.Count > CacheLimit)
			{
				string oldest = _age.First.Value;
				Destroy(_cache[oldest].Texture);
				_cache.Remove(oldest);
				_age.RemoveFirst();
			}
			return tex;
		}

		static void Destroy(Texture2D texture)
		{
			if (Application.isPlaying) Object.Destroy(texture);
			else Object.DestroyImmediate(texture);
		}

		public void Dispose()
		{
			foreach (var entry in _cache.Values)
				Destroy(entry.Texture);
			_cache.Clear();
			_age.Clear();
		}
	}
}
