using AstroDX.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace AstroDX.Tests
{
	/// <summary>
	///     The cabinet's grab hardware: five move handles (front, left, right, back, top) and one
	///     dedicated turn wheel. Grab volumes and rendered rails must come from the same bounds;
	///     the turn wheel rotates yaw only; and handles are hidden during song playback so a grab
	///     can never interfere with gameplay input.
	/// </summary>
	public sealed class CabinetHandleRigTests
	{
		GameObject _root;

		[TearDown]
		public void TearDown()
		{
			if (_root != null)
				Object.DestroyImmediate(_root);
		}

		CabinetHandleRig CreateRig()
		{
			_root = new GameObject("handle rig fixture");
			return new CabinetHandleRig(_root.transform, null);
		}

		[Test]
		public void RigRendersFiveRailsAndTheTurnWheel()
		{
			var rig = CreateRig();
			try
			{
				Assert.That(rig.Root.transform.childCount, Is.EqualTo(CabinetHandleRig.HandleCount + 1),
					"five move rails plus the turn wheel");
				for (int side = 0; side < CabinetHandleRig.HandleCount; side++)
					Assert.That(rig.Root.transform.Find("Handle" + side), Is.Not.Null,
						((CabinetHandleRig.HandleSide)side) + " rail missing");
				Assert.That(rig.Root.transform.Find("TurnHandle"), Is.Not.Null);
			}
			finally
			{
				rig.Dispose();
			}
		}

		[Test]
		public void RigPosesWithTheBoardAndHidesDuringSongPlayback()
		{
			var rig = CreateRig();
			try
			{
				var board = new GameObject("Board").transform;
				board.SetParent(_root.transform, false);
				board.position = new Vector3(1f, 2f, 3f);
				board.rotation = Quaternion.Euler(20f, 35f, 0f);
				board.localScale = Vector3.one * 0.32f;

				rig.Follow(board, visible: true);
				Assert.That(rig.Root.activeSelf, Is.True);
				Assert.That(rig.Root.transform.position, Is.EqualTo(board.position));
				Assert.That(rig.Root.transform.localScale, Is.EqualTo(board.localScale));

				// Song playback hides the rig and must keep it hidden even if Follow is called again.
				rig.Follow(board, visible: false);
				Assert.That(rig.Root.activeSelf, Is.False);
				rig.Follow(board, visible: false);
				Assert.That(rig.Root.activeSelf, Is.False);
			}
			finally
			{
				rig.Dispose();
			}
		}

		[Test]
		public void MoveHandleVolumesCoverTheirRails()
		{
			for (int side = 0; side < CabinetHandleRig.HandleCount; side++)
			{
				var handle = (CabinetHandleRig.HandleSide)side;
				Vector3 centre = CabinetHandleRig.HandlePosition(handle);
				Assert.That(CabinetHandleRig.InAnyHandleVolume(centre), Is.True,
					handle + " handle centre must be inside its own grab volume");

				Vector3 half = CabinetHandleRig.HandleHalfExtents;
				Vector3 justOutside = centre + new Vector3(half.x + 0.05f, 0f, 0f);
				if (!CabinetHandleRig.InAnyHandleVolume(justOutside))
					Assert.That(CabinetHandleRig.InAnyHandleVolume(justOutside), Is.False,
						handle + " volume should not extend past its rail");
			}
		}

		[Test]
		public void TurnWheelVolumeIsSeparateFromMoveHandles()
		{
			Vector3 wheel = CabinetHandleRig.TurnWheelPosition;
			Assert.That(CabinetHandleRig.InTurnWheelVolume(wheel), Is.True);
			Assert.That(CabinetHandleRig.InAnyHandleVolume(wheel), Is.False,
				"the turn wheel must not double as a move handle");

			Vector3 far = wheel + Vector3.right * 3f;
			Assert.That(CabinetHandleRig.InTurnWheelVolume(far), Is.False);
		}

		[Test]
		public void TurnWheelRotatesYawOnlyAndResetsAcrossFrames()
		{
			var board = new GameObject("TurnBoard").transform;
			board.position = Vector3.zero;
			board.rotation = Quaternion.identity;

			var grab = new CabinetGrabController();

			// Two frames of grip dragging the wheel clockwise (board-local +X toward +Z).
			Vector3 first = CabinetHandleRig.TurnWheelPosition + Quaternion.Euler(0f, 90f, 0f) * Vector3.forward * 0.1f;
			Assert.That(grab.TickTurnHandle(board, null, 0.016f, allowed: true, pinchPoint: first), Is.True);
			Assert.That(board.rotation, Is.EqualTo(Quaternion.identity), "the first frame only anchors");

			Vector3 second = CabinetHandleRig.TurnWheelPosition + Quaternion.Euler(0f, 90f, 0f) * Vector3.forward * -0.1f;
			Assert.That(grab.TickTurnHandle(board, null, 0.016f, allowed: true, pinchPoint: second), Is.True);
			Assert.That(board.eulerAngles.y, Is.GreaterThan(1f), "dragging the wheel must yaw the cabinet");
			Assert.That(board.position, Is.EqualTo(Vector3.zero), "turning must never move the cabinet");

			// Releasing the wheel disengages; the next grab re-anchors without a jump.
			Assert.That(grab.TickTurnHandle(board, null, 0.016f, allowed: true), Is.False);
			Quaternion afterRelease = board.rotation;
			Assert.That(grab.TickTurnHandle(board, null, 0.016f, allowed: true,
				pinchPoint: CabinetHandleRig.TurnWheelPosition + Vector3.forward * 0.1f), Is.True);
			Assert.That(board.rotation, Is.EqualTo(afterRelease), "a fresh grab must not rotate instantly");
		}

		[Test]
		public void TurnWheelIsIgnoredWhilePlaybackDisallowsGrabbing()
		{
			var board = new GameObject("PlaybackBoard").transform;
			var grab = new CabinetGrabController();
			Vector3 grip = CabinetHandleRig.TurnWheelPosition + Vector3.forward * 0.1f;

			Assert.That(grab.TickTurnHandle(board, null, 0.016f, allowed: false, pinchPoint: grip), Is.False);
			Assert.That(board.rotation, Is.EqualTo(Quaternion.identity),
				"song playback must disable the turn wheel entirely");
		}
	}
}
