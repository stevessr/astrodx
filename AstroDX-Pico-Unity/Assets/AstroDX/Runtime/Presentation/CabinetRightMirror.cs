using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Replicates the P1 board's renderers at the P2 station. The live board remains the source of
	///     note, combo, judgement, and button visuals. Replicas share its meshes, sprites, and materials.
	/// </summary>
	internal sealed class CabinetRightMirror : MonoBehaviour
	{
		readonly List<Renderer> _sourceRenderers = new(128);
		readonly Dictionary<Renderer, Replica> _replicas = new(128);
		readonly List<Renderer> _removed = new();
		MaterialPropertyBlock _properties;

		Transform _board;
		Transform _cabinet;
		int _syncVersion;

		public Transform Board => _board;

		public static CabinetRightMirror Create(Transform board, Transform cabinet)
		{
			var root = new GameObject("CabinetRightPlayfield");
			root.transform.SetParent(board.parent, false);
			var mirror = root.AddComponent<CabinetRightMirror>();
			mirror._properties = new MaterialPropertyBlock();
			mirror._board = board;
			mirror._cabinet = cabinet;
			root.SetActive(cabinet == null || cabinet.gameObject.activeSelf);
			return mirror;
		}

		void LateUpdate()
		{
			if (_board == null)
			{
				gameObject.SetActive(false);
				return;
			}

			// Board and replica roots are siblings. A cabinet-local translation takes the P1 plane to
			// the P2 plane while preserving the orientation and scale of every playfield visual.
			float modelOffsetX = CabinetVisual.ModelRightPlayfieldCentreX - CabinetVisual.ModelPlayfieldCentreX;
			Vector3 boardScale = _board.lossyScale;
			Vector3 offset = _cabinet != null
				? _cabinet.TransformVector(new Vector3(modelOffsetX, 0f, 0f))
				: _board.right * (-modelOffsetX * boardScale.x / CabinetVisual.ModelButtonRingRadius);
			transform.SetPositionAndRotation(_board.position + offset, _board.rotation);
			transform.localScale = _board.localScale;

			// Notes, bursts, skin rings and cover art can add renderers after the mirror is enabled.
			// Reuse the discovery list and create only when a source first becomes visible.
			_syncVersion++;
			_board.GetComponentsInChildren(false, _sourceRenderers);
			foreach (Renderer source in _sourceRenderers)
			{
				if (!source.enabled || source.forceRenderingOff || !source.gameObject.activeInHierarchy)
					continue;

				if (!_replicas.TryGetValue(source, out Replica replica))
				{
					replica = Replica.Create(transform, source);
					if (replica == null)
						continue;
					_replicas.Add(source, replica);
				}

				replica.Sync(source, offset, boardScale, _properties, _syncVersion);
			}

			foreach (var pair in _replicas)
			{
				Replica replica = pair.Value;
				if (replica.SyncVersion == _syncVersion)
					continue;

				if (replica.Target.enabled)
					replica.Target.enabled = false;
				if (pair.Key == null)
				{
					if (Application.isPlaying)
						Destroy(replica.Target.gameObject);
					else
						DestroyImmediate(replica.Target.gameObject);
					_removed.Add(pair.Key);
				}
			}

			foreach (Renderer source in _removed)
				_replicas.Remove(source);
			_removed.Clear();
		}

		sealed class Replica
		{
			readonly Transform _sourceTransform;
			readonly Transform _targetTransform;
			readonly MeshFilter _sourceMesh;
			readonly MeshFilter _targetMesh;
			readonly TextMesh _sourceText;
			readonly TextMesh _targetText;
			Vector3[] _linePositions;
			string _lastText;

			public readonly Renderer Target;
			public int SyncVersion { get; private set; }

			Replica(Renderer source, Renderer target, MeshFilter sourceMesh = null, MeshFilter targetMesh = null,
				TextMesh sourceText = null, TextMesh targetText = null)
			{
				Target = target;
				_sourceTransform = source.transform;
				_targetTransform = target.transform;
				_sourceMesh = sourceMesh;
				_targetMesh = targetMesh;
				_sourceText = sourceText;
				_targetText = targetText;

				target.enabled = false;
				target.shadowCastingMode = ShadowCastingMode.Off;
				target.receiveShadows = false;
				target.lightProbeUsage = LightProbeUsage.Off;
				target.reflectionProbeUsage = ReflectionProbeUsage.Off;
			}

			public static Replica Create(Transform parent, Renderer source)
			{
				if (source is SpriteRenderer sprite)
				{
					var target = CreateObject(parent, source).AddComponent<SpriteRenderer>();
					target.drawMode = sprite.drawMode;
					target.spriteSortPoint = sprite.spriteSortPoint;
					return new Replica(source, target);
				}

				if (source is LineRenderer line && !line.useWorldSpace)
				{
					var target = CreateObject(parent, source).AddComponent<LineRenderer>();
					target.useWorldSpace = false;
					target.loop = line.loop;
					target.alignment = line.alignment;
					target.widthCurve = line.widthCurve;
					target.widthMultiplier = line.widthMultiplier;
					target.numCapVertices = line.numCapVertices;
					target.numCornerVertices = line.numCornerVertices;
					target.textureMode = line.textureMode;
					return new Replica(source, target);
				}

				if (source is MeshRenderer && source.TryGetComponent(out MeshFilter sourceMesh))
				{
					var obj = CreateObject(parent, source);
					var targetMesh = obj.AddComponent<MeshFilter>();
					return new Replica(source, obj.AddComponent<MeshRenderer>(), sourceMesh, targetMesh);
				}

				if (source is MeshRenderer && source.TryGetComponent(out TextMesh sourceText))
				{
					var obj = CreateObject(parent, source);
					var targetText = obj.AddComponent<TextMesh>();
					targetText.font = sourceText.font;
					targetText.fontSize = sourceText.fontSize;
					targetText.fontStyle = sourceText.fontStyle;
					targetText.characterSize = sourceText.characterSize;
					targetText.anchor = sourceText.anchor;
					targetText.alignment = sourceText.alignment;
					targetText.lineSpacing = sourceText.lineSpacing;
					targetText.richText = sourceText.richText;
					return new Replica(source, obj.GetComponent<MeshRenderer>(), sourceText: sourceText, targetText: targetText);
				}

				return null;
			}

			static GameObject CreateObject(Transform parent, Renderer source)
			{
				var copy = new GameObject(source.name) { layer = source.gameObject.layer };
				copy.transform.SetParent(parent, false);
				return copy;
			}

			public void Sync(Renderer source, Vector3 offset, Vector3 boardScale, MaterialPropertyBlock properties,
				int syncVersion)
			{
				SyncVersion = syncVersion;
				_targetTransform.SetPositionAndRotation(_sourceTransform.position + offset, _sourceTransform.rotation);
				Vector3 sourceScale = _sourceTransform.lossyScale;
				_targetTransform.localScale = new Vector3(sourceScale.x / boardScale.x, sourceScale.y / boardScale.y,
					sourceScale.z / boardScale.z);
				Target.sortingLayerID = source.sortingLayerID;
				Target.sortingOrder = source.sortingOrder;

				Material material = source.sharedMaterial;
				if (Target.sharedMaterial != material)
					Target.sharedMaterial = material;

				// Procedural meshes use per-renderer colors and textures for sensor and LED feedback.
				if (source.HasPropertyBlock())
				{
					source.GetPropertyBlock(properties);
					Target.SetPropertyBlock(properties);
				}
				else if (Target.HasPropertyBlock())
					Target.SetPropertyBlock(null);

				if (source is SpriteRenderer sprite && Target is SpriteRenderer targetSprite)
				{
					targetSprite.sprite = sprite.sprite;
					targetSprite.color = sprite.color;
					targetSprite.flipX = sprite.flipX;
					targetSprite.flipY = sprite.flipY;
				}
				else if (source is LineRenderer line && Target is LineRenderer targetLine)
				{
					int count = line.positionCount;
					if (_linePositions == null || _linePositions.Length != count)
					{
						_linePositions = new Vector3[count];
						targetLine.positionCount = count;
					}
					line.GetPositions(_linePositions);
					targetLine.SetPositions(_linePositions);
					targetLine.startColor = line.startColor;
					targetLine.endColor = line.endColor;
				}
				else if (_sourceMesh != null)
				{
					Mesh mesh = _sourceMesh.sharedMesh;
					if (_targetMesh.sharedMesh != mesh)
						_targetMesh.sharedMesh = mesh;
				}
				else if (_sourceText != null)
				{
					string text = _sourceText.text;
					if (_lastText != text)
					{
						_lastText = text;
						_targetText.text = text;
					}
					_targetText.color = _sourceText.color;
				}

				if (!Target.enabled)
					Target.enabled = true;
			}
		}
	}
}
