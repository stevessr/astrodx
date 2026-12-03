using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using XRUsage = UnityEngine.XR.CommonUsages;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>One reusable virtual coin; snapping is a preview, only a tracked release pays.</summary>
	internal sealed class CoinPickup
	{
		internal const float PickupDistance = 0.105f;
		internal const float SnapDistance = 0.10f;
		internal const float UnsnapDistance = 0.14f;

		internal struct Interaction
		{
			bool _held, _snapped, _wasClosed;
			public bool Held => _held;
			public bool Snapped => _snapped;

			public bool Step(bool tracked, bool closed, Vector3 point, Vector3 box, Vector3 inlet)
			{
				if (!tracked)
				{
					_held = _snapped = false;
					_wasClosed = true; // reacquire an open hand first
					return false;
				}
				bool pay = false;
				if (_held)
				{
					float limit = _snapped ? UnsnapDistance : SnapDistance;
					_snapped = (point - inlet).sqrMagnitude <= limit * limit;
					if (!closed)
					{
						pay = _snapped;
						_held = _snapped = false;
					}
				}
				else if (closed && !_wasClosed && (point - box).sqrMagnitude <= PickupDistance * PickupDistance)
					_held = true;
				_wasClosed = closed;
				return pay;
			}
		}

		readonly RectTransform _root;
		readonly RectTransform _tray;
		readonly RectTransform _coin;
		readonly RectTransform _target;
		readonly Text _hint;
		readonly Interaction[] _hands = new Interaction[2];
		readonly bool[] _closed = new bool[2];
		readonly bool[] _deviceHeld = new bool[2];
		public bool Holding => _owner >= 0;
		int _owner = -1;

		public CoinPickup(Transform parent, Camera camera)
		{
			_root = UiBuilder.CreateRect(parent, "CoinPickup");
			var canvas = _root.gameObject.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.WorldSpace;
			canvas.worldCamera = camera;
			canvas.sortingOrder = 103;
			_root.localScale = Vector3.one * 0.001f;
			var style = new Color(0.13f, 0.18f, 0.29f);
			_tray = ArcadeMenuStyle.Panel(_root, "CoinBox", style, new Vector2(185, 112), Vector2.zero).rectTransform;
			ArcadeMenuStyle.Panel(_tray, "TrayInset", new Color(0.26f, 0.34f, 0.46f),
				new Vector2(154, 76), new Vector2(0, 5));
			for (int i = -1; i <= 1; i++)
				ArcadeMenuStyle.Circle(_tray, "ReserveCoin" + i, new Color(0.92f, 0.66f, 0.17f),
					34f, new Vector2(i * 34f, -10f));
			_coin = ArcadeMenuStyle.Circle(_root, "Coin", new Color(1f, 0.79f, 0.21f), 42f, Vector2.zero).rectTransform;
			ArcadeMenuStyle.Circle(_coin, "Inset", new Color(0.77f, 0.46f, 0.1f), 28f, Vector2.zero);
			_target = ArcadeMenuStyle.Circle(_root, "SnapHalo", Color.cyan, 66f, Vector2.zero).rectTransform;
			_target.GetComponent<Image>().color = new Color(0.12f, 0.95f, 1f, 0.45f);
			_hint = ArcadeMenuStyle.Display(_root, "PickupHint", "", 30, TextAnchor.MiddleCenter,
				new Vector2(340, 50), Vector2.zero, Color.white, 22);
			_hint.font = UiTheme.GetFont(1);
			var outline = _hint.gameObject.AddComponent<Outline>();
			outline.effectColor = Color.black;
			outline.effectDistance = new Vector2(2, -2);
			_root.gameObject.SetActive(false);
		}

		public bool Tick(bool enabled, Transform board, Transform inlet, Transform tracking,
			MenuTouchSample[] touches, int count, int language, Action insert)
		{
			UiBuilder.SetActive(_root.gameObject, enabled);
			if (!enabled)
			{
				for (int i = 0; i < 2; i++) _hands[i].Step(false, false, default, default, default);
				_owner = -1;
				return false;
			}

			Vector3 box = board.TransformPoint(-1.08f, -0.88f, -0.24f);
			Vector3 slot = inlet != null ? inlet.position : board.TransformPoint(1.55f, -0.58f, -0.32f);
			var rotation = board.rotation;
			bool consumed = _owner >= 0, nearBox = false;
			for (int i = 0; i < 2; i++)
			{
				bool tracked = ReadHand(i, tracking, touches, count, out var point, out bool closed);
				nearBox |= tracked && (point - box).sqrMagnitude <= 0.25f * 0.25f;
				if (_owner >= 0 && _owner != i) { _hands[i].Step(false, false, default, box, slot); continue; }
				if (_hands[i].Step(tracked, closed, point, box, slot)) insert();
				if (_hands[i].Held)
				{
					_owner = i;
					consumed = true;
					_coin.SetPositionAndRotation(_hands[i].Snapped ? slot : point, rotation);
				}
				else if (_owner == i) _owner = -1;
			}
			_tray.SetPositionAndRotation(box, rotation);
			bool held = _owner >= 0;
			bool snapped = held && _hands[_owner].Snapped;
			if (!held) _coin.SetPositionAndRotation(box - board.forward * 0.004f + board.up * 0.014f, rotation);
			_target.SetPositionAndRotation(slot + board.forward * 0.003f, rotation);
			UiBuilder.SetActive(_target.gameObject, held);
			_target.localScale = Vector3.one * (snapped ? 1.18f : 1f);
			_hint.rectTransform.SetPositionAndRotation((held ? slot : box) + board.up * 0.074f - board.forward * 0.009f, rotation);
			UiBuilder.SetActive(_hint.gameObject, held || nearBox);
			string hint = language == 1
				? snapped ? "松手投币" : held ? "移到投币口" : "捏取 / 握持硬币"
				: language == 2
					? snapped ? "離して投入" : held ? "投入口へ移動" : "つまむ / 握る"
					: snapped ? "Release to insert" : held ? "Move to coin slot" : "Pinch / Grip to pick up";
			if (_hint.text != hint) _hint.text = hint;
			return consumed;
		}

		bool ReadHand(int side, Transform tracking, MenuTouchSample[] samples, int count, out Vector3 point, out bool closed)
		{
			const int FingersPerHand = 12;
			int thumbId = side * FingersPerHand;
			Vector3 thumb = default, index = default;
			int found = 0;
			for (int i = 0; samples != null && i < count; i++)
			{
				var sample = samples[i];
				if (!sample.Tracked) continue;
				if (sample.Id == thumbId) { thumb = sample.WorldPoint; found |= 1; }
				else if (sample.Id == thumbId + 1) { index = sample.WorldPoint; found |= 2; }
			}
			if (found == 3 && (!_hands[side].Held || !_deviceHeld[side]))
			{
				point = (thumb + index) * 0.5f;
				_deviceHeld[side] = false;
				float threshold = _closed[side] ? 0.042f : 0.025f;
				closed = _closed[side] = (thumb - index).sqrMagnitude < threshold * threshold;
				return true;
			}
			var device = InputDevices.GetDeviceAtXRNode(side == 0 ? XRNode.LeftHand : XRNode.RightHand);
			if ((!_hands[side].Held || _deviceHeld[side]) && device.isValid && device.TryGetFeatureValue(XRUsage.isTracked, out bool tracked) && tracked &&
			    device.TryGetFeatureValue(XRUsage.devicePosition, out var local))
			{
				point = tracking != null ? tracking.TransformPoint(local) : local;
				closed = device.TryGetFeatureValue(XRUsage.gripButton, out bool grip) && grip ||
					device.TryGetFeatureValue(XRUsage.grip, out float strength) && strength >= 0.55f;
				_closed[side] = closed;
				_deviceHeld[side] = true;
				return true;
			}
			point = default;
			closed = _closed[side] = false;
			return false;
		}

		public void Dispose() => UnityEngine.Object.Destroy(_root.gameObject);
	}
}
