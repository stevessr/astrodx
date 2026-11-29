using System;
using System.IO;
using AstroDX.Runtime.Content;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Optional 360° backdrop drawn behind the cabinet when the player does not want passthrough.
	///     One inverted sphere with an unlit material; the image is decoded once per selection and
	///     destroyed with the dome. Nothing is created per frame.
	/// </summary>
	public sealed class BackgroundDome : IDisposable
	{
		const float Radius = 9f;
		const int Segments = 48;
		const int Rings = 24;

		readonly GameObject _root;
		readonly Mesh _mesh;
		readonly Material _material;
		Texture2D _texture;

		public BackgroundDome(Transform parent, Shader shader)
		{
			_root = new GameObject("AstroDXBackgroundDome");
			_root.transform.SetParent(parent, false);

			_mesh = BuildSphere("AstroDX.BackdropSphere", Radius, Segments, Rings);
			_mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (Radius * 2f));

			var filter = _root.AddComponent<MeshFilter>();
			filter.sharedMesh = _mesh;
			var renderer = _root.AddComponent<MeshRenderer>();
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
			renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

			_material = new Material(shader) { name = "AstroDX.BackdropMaterial" };
			// The shader's Transparent queue would sort this dome against the cabinet by
			// bounds-centre distance, and because the dome follows the head its centre sits
			// at the camera - closer than the machine - so the dome blended straight over
			// the body and the cabinet vanished whenever a background theme was on. A
			// backdrop is a skybox: draw it first and let everything cover it.
			_material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Background;
			renderer.sharedMaterial = _material;
			_root.SetActive(false);
		}

		public bool Visible => _root.activeSelf;

		/// <summary>Shows the image path, or hides the dome when the path is empty or unreadable.</summary>
		public bool Show(string imagePath)
		{
			if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
			{
				Hide();
				return false;
			}

			Texture2D texture = Decode(imagePath);
			if (texture == null)
			{
				Hide();
				return false;
			}

			ReleaseTexture();
			_texture = texture;
			_material.SetTexture(ShaderProperty.MainTex, texture);
			_material.SetColor(ShaderProperty.Color, Color.white);
			_root.SetActive(true);
			return true;
		}

		/// <summary>Renders a panorama from raw PNG/JPG bytes (e.g. extracted from a scene package).</summary>
		public bool ShowPanorama(byte[] imageBytes)
		{
			if (imageBytes == null || imageBytes.Length == 0)
			{
				Hide();
				return false;
			}

			Texture2D texture = DecodeBytes(imageBytes);
			if (texture == null)
			{
				Hide();
				return false;
			}

			ReleaseTexture();
			_texture = texture;
			_material.SetTexture(ShaderProperty.MainTex, texture);
			_material.SetColor(ShaderProperty.Color, Color.white);
			_root.SetActive(true);
			return true;
		}

		/// <summary>
		///     Renders a built-in theme: an equirectangular gradient panorama (sky → horizon → ground)
		///     with optional stars, painted once into a modest texture. No files, no permissions.
		/// </summary>
		public bool ShowBuiltIn(BuiltInTheme theme)
		{
			if (theme == null)
			{
				Hide();
				return false;
			}

			ReleaseTexture();
			_texture = Render(theme);
			if (_texture == null)
			{
				Hide();
				return false;
			}

			_material.SetTexture(ShaderProperty.MainTex, _texture);
			_material.SetColor(ShaderProperty.Color, Color.white);
			_root.SetActive(true);
			return true;
		}

		/// <summary>Paints the panorama for a built-in theme; deterministic, no per-frame cost.</summary>
		static Texture2D Render(BuiltInTheme theme)
		{
			const int width = 1024;
			const int height = 512;

			try
			{
				var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
				{
					name = "AstroDX.BuiltIn." + theme.Id,
					wrapMode = TextureWrapMode.Clamp,
					filterMode = FilterMode.Bilinear
				};

				var sky = theme.Sky.ToColor();
				var horizon = theme.Horizon.ToColor();
				var ground = theme.Ground.ToColor();
				var pixels = new Color32[width * height];
				int horizonY = (int)(height * 0.52f);
				int groundY = (int)(height * 0.62f);

				for (int y = 0; y < height; y++)
				{
					Color32 row;
					if (y < horizonY)
					{
						float t = Mathf.SmoothStep(0f, 1f, y / (float)horizonY);
						row = Color32.Lerp(sky, horizon, t);
					}
					else if (y < groundY)
					{
						float t = Mathf.SmoothStep(0f, 1f, (y - horizonY) / (float)(groundY - horizonY));
						row = Color32.Lerp(horizon, ground, t);
					}
					else
					{
						float t = Mathf.Clamp01((y - groundY) / (float)(height - groundY));
						row = Color32.Lerp(ground, new Color32(0, 0, 0, 255), t * 0.6f);
					}

					int rowStart = y * width;
					for (int x = 0; x < width; x++)
						pixels[rowStart + x] = row;
				}

				// Stars only in the sky band, hashed per cell so the pattern is stable per theme.
				if (theme.Stars > 0)
				{
					var rng = new System.Random(HashSeed(theme.Id));
					for (int i = 0; i < theme.Stars; i++)
					{
						int x = rng.Next(width);
						int y = rng.Next(Mathf.Max(1, horizonY));
						byte brightness = (byte)Mathf.Clamp(160f + 95f * theme.StarBrightness, 0f, 255f);
						pixels[y * width + x] = new Color32(brightness, brightness, brightness, 255);
					}
				}

				texture.SetPixels32(pixels);
				texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
				return texture;
			}
			catch (Exception)
			{
				return null;
			}
		}

		static int HashSeed(string id)
		{
			unchecked
			{
				int hash = 17;
				foreach (char c in id)
					hash = hash * 31 + c;
				return hash;
			}
		}

		public void Hide()
		{
			_root.SetActive(false);
			ReleaseTexture();
		}

		/// <summary>Keeps the dome centred on the player so the backdrop never shows an edge.</summary>
		public void Follow(Transform head)
		{
			if (!_root.activeSelf || head == null)
				return;
			_root.transform.position = new Vector3(head.position.x, _root.transform.position.y, head.position.z);
		}

		static Texture2D Decode(string path)
		{
			try
			{
				return DecodeBytes(File.ReadAllBytes(path));
			}
			catch (Exception)
			{
				return null;
			}
		}

		static Texture2D DecodeBytes(byte[] bytes)
		{
			try
			{
				var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
				if (!ImageConversion.LoadImage(texture, bytes, markNonReadable: true))
				{
					UnityEngine.Object.Destroy(texture);
					return null;
				}

				texture.name = "AstroDX.Panorama";
				texture.wrapMode = TextureWrapMode.Repeat;
				texture.filterMode = FilterMode.Bilinear;
				return texture;
			}
			catch (Exception)
			{
				return null;
			}
		}

		void ReleaseTexture()
		{
			if (_texture == null)
				return;
			DestroyObject(_texture);
			_texture = null;
		}

		static void DestroyObject(Object target)
		{
			if (target == null)
				return;
			if (Application.isPlaying)
				UnityEngine.Object.Destroy(target);
			else
				UnityEngine.Object.DestroyImmediate(target);
		}

		static Mesh BuildSphere(string name, float radius, int segments, int rings)
		{
			var vertices = new Vector3[(segments + 1) * (rings + 1)];
			var uvs = new Vector2[vertices.Length];
			var triangles = new int[segments * rings * 6];

			for (int ring = 0; ring <= rings; ring++)
			{
				float v = ring / (float)rings;
				float phi = Mathf.PI * v;
				for (int segment = 0; segment <= segments; segment++)
				{
					float u = segment / (float)segments;
					float theta = Mathf.PI * 2f * u;
					int index = ring * (segments + 1) + segment;
					vertices[index] = new Vector3(
						Mathf.Sin(phi) * Mathf.Cos(theta),
						Mathf.Cos(phi),
						Mathf.Sin(phi) * Mathf.Sin(theta)) * radius;
					uvs[index] = new Vector2(u, 1f - v);
				}
			}

			int t = 0;
			for (int ring = 0; ring < rings; ring++)
			{
				for (int segment = 0; segment < segments; segment++)
				{
					int current = ring * (segments + 1) + segment;
					int next = current + segments + 1;

					// Inward-facing winding: the camera sits inside the sphere.
					triangles[t++] = current;
					triangles[t++] = current + 1;
					triangles[t++] = next;
					triangles[t++] = current + 1;
					triangles[t++] = next + 1;
					triangles[t++] = next;
				}
			}

			var mesh = new Mesh { name = name, vertices = vertices, uv = uvs, triangles = triangles };
			mesh.RecalculateBounds();
			return mesh;
		}

		public void Dispose()
		{
			ReleaseTexture();
			DestroyObject(_root);
			DestroyObject(_mesh);
			DestroyObject(_material);
		}
	}
}
