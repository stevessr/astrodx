using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Loads user-provided audio via UnityWebRequestMultimedia with AudioType chosen by extension.
	///     Reports errors honestly (no silent fallback); never bundles or copies media into Assets.
	/// </summary>
	public static class AudioFileLoader
	{
		/// <summary>
		///     Coroutine: loads the audio at path into a clip, invoking onDone(clip) or onError(message).
		///     File paths must be absolute; runs on the main thread (UnityWebRequest requirement).
		/// </summary>
		public static IEnumerator Load(string path, Action<AudioClip> onDone, Action<string> onError)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				onError?.Invoke("audio file missing: " + (path ?? "<null>"));
				yield break;
			}

			var type = GetAudioType(Path.GetExtension(path));
			if (type == AudioType.UNKNOWN)
			{
				onError?.Invoke("unsupported audio extension: " + Path.GetExtension(path));
				yield break;
			}

			string url = new Uri(Path.GetFullPath(path)).AbsoluteUri;
			using var request = UnityWebRequestMultimedia.GetAudioClip(url, type);
			yield return request.SendWebRequest();

			if (request.result != UnityWebRequest.Result.Success)
			{
				onError?.Invoke("audio load failed: " + request.error);
				yield break;
			}

			var clip = DownloadHandlerAudioClip.GetContent(request);
			if (clip == null)
			{
				onError?.Invoke("audio decode returned null clip");
				yield break;
			}

			onDone?.Invoke(clip);
		}

		public static AudioType GetAudioType(string extension)
		{
			switch (extension?.ToLowerInvariant())
			{
				case ".ogg":  return AudioType.OGGVORBIS;
				case ".mp3":  return AudioType.MPEG;
				case ".wav":  return AudioType.WAV;
				default:      return AudioType.UNKNOWN;
			}
		}
	}
}
