using System;
using AstroDX.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace AstroDX.Tests
{
    public sealed class InputHubRegressionTests
    {
        private GameObject root;
        private Transform board;
        private InputHub hub;
        private InputFixtureSource source;
        private const ulong TapOne = 1UL;

        [SetUp]
        public void SetUp()
        {
            // AddComponent requires an active scene; EditMode tests get an empty one.
            if (!UnityEngine.SceneManagement.SceneManager.GetActiveScene().isLoaded)
                UnityEngine.SceneManagement.SceneManager.CreateScene("AstroDXInputTests" + Guid.NewGuid().ToString("N"));
            root = new GameObject("AstroDX contact regression");
            board = new GameObject("Scaled rotated board").transform;
            board.SetParent(root.transform, false);
            board.position = new Vector3(2f, 1f, -3f);
            board.rotation = Quaternion.Euler(10f, 45f, 5f);
            board.localScale = Vector3.one * 0.45f;
            source = root.AddComponent<InputFixtureSource>();
            hub = root.AddComponent<InputHub>();
            hub.Configure(new InputContext
            {
                Board = board, TrackingRoot = root.transform,
                PressDepth = 0.020f, ReleaseDepth = 0.050f, ContactRadius = 0.010f
            });
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

        [Test]
        public void AllNativeJointsUseDistinctIdsAndOppositeHandContactsKeepTheirOwnState()
        {
            var ids = new System.Collections.Generic.HashSet<int>();
            for (int j = 0; j < InputHub.HandJointContacts; j++)
            {
                Assert.That(ids.Add(InputHub.HandContactId(false, j)), Is.True);
                Assert.That(ids.Add(InputHub.HandContactId(true, j)), Is.True);
            }
            for (int id = 10; id <= 30; id++)
                Assert.That(ids.Contains(id), Is.False);
            for (int id = InputHub.LeftPhysicalContact; id <= InputHub.RightRayContact; id++)
                Assert.That(ids.Contains(id), Is.False);

            SetDepth(-0.08f);
            source.Samples[0].Id = InputHub.HandContactId(true, 0);
            hub.Poll(1.00);
            SetDepth(-0.015f);
            source.Samples[0].Id = InputHub.HandContactId(true, 0);
            source.Count = 2;
            source.Samples[1] = LaneSurface(InputHub.HandContactId(false, 5), 1);
            source.Samples[1].UsesDepth = true;
            source.Samples[1].WorldPosition -= board.forward * 0.08f;
            hub.Poll(1.01);
            hub.Poll(1.02);
            Assert.That(hub.RightHeldSensors & TapOne, Is.EqualTo(TapOne));
            source.Samples[1].WorldPosition += board.forward * 0.065f;
            hub.Poll(1.03);
            Assert.That(hub.RightHeldSensors & TapOne, Is.EqualTo(TapOne));
            Assert.That(hub.LeftHeldSensors & 2UL, Is.EqualTo(2UL));
        }

        [Test]
        public void GameplayPreferenceFiltersEachDeviceWithoutChangingAutoMode()
        {
            source.Count = 2;
            source.Samples[0] = LaneSurface(InputHub.HandContactId(false, 0), 0);
            source.Samples[1] = LaneSurface(InputHub.RightRayContact, 1);
            hub.GameplayDevice = 1;
            hub.Poll(1.00);
            Assert.That(hub.Frame.Held & 3UL, Is.EqualTo(1UL));
            hub.GameplayDevice = 2;
            hub.Poll(1.01);
            Assert.That(hub.Frame.Held & 3UL, Is.EqualTo(2UL));
            hub.GameplayDevice = 0;
            hub.Poll(1.02);
            Assert.That(hub.Frame.Held & 3UL, Is.EqualTo(3UL));
        }

        [Test]
        public void WorldMetreDepthThresholdsDoNotScaleWithBoardRadius()
        {
            SetDepth(-0.080f);
            hub.Poll();
            SetDepth(-0.030f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
            SetDepth(-0.015f);
            hub.Poll();
            Assert.That(hub.Frame.Pressed & TapOne, Is.EqualTo(TapOne));
        }

        [Test]
        public void HysteresisKeepsContactUntilTheFingerPassesTheReleasePlane()
        {
            SetDepth(-0.080f);
            hub.Poll();
            SetDepth(-0.015f);
            hub.Poll();
            SetDepth(-0.030f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.EqualTo(TapOne));
            Assert.That(hub.Frame.Pressed & TapOne, Is.Zero);
            Assert.That(hub.Frame.Released & TapOne, Is.Zero);
            SetDepth(-0.060f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
            Assert.That(hub.Frame.Released & TapOne, Is.EqualTo(TapOne));
        }

        [Test]
        public void LostTrackingReleasesAndReappearanceInsideTheBoardCannotCreateAPress()
        {
            SetDepth(-0.080f);
            hub.Poll();
            SetDepth(-0.015f);
            hub.Poll();
            source.Count = 0;
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
            Assert.That(hub.Frame.Released & TapOne, Is.EqualTo(TapOne));
            SetDepth(-0.010f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
            SetDepth(-0.080f);
            hub.Poll();
            SetDepth(-0.015f);
            hub.Poll();
            Assert.That(hub.Frame.Pressed & TapOne, Is.EqualTo(TapOne));
        }

        [Test]
        public void ChordCanFinishAnExistingHoldAfterOneFingerBrieflyDisappears()
        {
            var engine = new GameplayEngine(new RhythmChart
            {
                Notes = new[]
                {
                    new NoteDefinition { Id = 0, Kind = NoteKind.Hold, Time = 1.0, Duration = 0.5,
                        Location = new BoardLocation(SensorGroup.Tap, 0) },
                    new NoteDefinition { Id = 1, Kind = NoteKind.Tap, Time = 1.03,
                        Location = new BoardLocation(SensorGroup.Tap, 1) },
                    new NoteDefinition { Id = 2, Kind = NoteKind.Tap, Time = 1.03,
                        Location = new BoardLocation(SensorGroup.Tap, 2) },
                    new NoteDefinition { Id = 3, Kind = NoteKind.Tap, Time = 1.25,
                        Location = new BoardLocation(SensorGroup.Tap, 0) }
                }
            }, new GameplayOptions());

            SetDepth(-0.08f);
            hub.Poll(0.97);
            SetDepth(-0.015f);
            hub.Poll(1.00);
            engine.Tick(1.00, hub.Frame);

            source.Count = 2;
            source.Samples[0] = LaneSurface(5, 1);
            source.Samples[1] = LaneSurface(6, 2);
            hub.Poll(1.03);
            Assert.That(hub.Frame.HoldContinuity, Is.Zero, "an absent finger never feeds gameplay");
            Assert.That(hub.Frame.Pressed & 0xFFUL, Is.EqualTo(6UL));
            engine.Tick(1.03, hub.Frame);

            SetDepth(-0.015f);
            hub.Poll(1.05);
            Assert.That(hub.Frame.HoldContinuity & 0xFFUL, Is.EqualTo(TapOne));
            Assert.That(hub.Frame.Held | hub.Frame.Pressed, Is.Zero);
            engine.Tick(1.05, hub.Frame);
            hub.Poll(1.25);
            engine.Tick(1.25, hub.Frame);
            hub.Poll(1.50);
            engine.Tick(1.50, hub.Frame);

            Assert.That(engine.States[0].Grade, Is.EqualTo(JudgeGrade.CriticalPerfect));
            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(3));
            Assert.That(engine.States[3].Grade, Is.EqualTo(JudgeGrade.Miss), "recovery must not hit a new tap");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RecoveryRejectsALateReturnOrOneOnADifferentLane(bool wrongLane)
        {
            SetDepth(-0.08f);
            hub.Poll(1.00);
            SetDepth(-0.015f);
            hub.Poll(1.01);
            source.Count = 0;
            hub.Poll(1.03);

            SetDepth(-0.015f);
            if (wrongLane)
            {
                source.Samples[0].WorldPosition = LaneSurface(0, 1).WorldPosition - board.forward * 0.015f;
            }
            hub.Poll(wrongLane ? 1.04 : 1.10);
            Assert.That(hub.Frame.HoldContinuity | hub.Frame.Pressed | hub.Frame.Held, Is.Zero);
        }

        private ContactSample LaneSurface(int id, int lane)
        {
            float angle = (67.5f - 45f * lane) * Mathf.Deg2Rad;
            var point = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.98f;
            return new ContactSample { Id = id, IsDown = true, WorldPosition = board.TransformPoint(point) };
        }

        [Test]
        public void PassingFarBehindTheBoardRequiresAFrontSideRearm()
        {
            SetDepth(-0.080f);
            hub.Poll();
            SetDepth(-0.015f);
            hub.Poll();
            SetDepth(0.300f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
            SetDepth(-0.015f);
            hub.Poll();
            Assert.That(hub.Frame.Pressed & TapOne, Is.Zero);
            SetDepth(-0.080f);
            hub.Poll();
            SetDepth(-0.015f);
            hub.Poll();
            Assert.That(hub.Frame.Pressed & TapOne, Is.EqualTo(TapOne));
        }

        [Test]
        public void OverlappingContactsReleaseOnlyAfterTheLastFingerLeaves()
        {
            source.Count = 2;
            source.Samples[0] = Surface(0);
            source.Samples[1] = Surface(1);
            hub.Poll();
            Assert.That(hub.Frame.Pressed & TapOne, Is.EqualTo(TapOne));
            source.Samples[0].IsDown = false;
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.EqualTo(TapOne));
            Assert.That(hub.Frame.Released & TapOne, Is.Zero);
            source.Samples[0] = source.Samples[1];
            source.Count = 1;
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.EqualTo(TapOne));
            Assert.That(hub.Frame.Pressed & TapOne, Is.Zero);
            source.Count = 0;
            hub.Poll();
            Assert.That(hub.Frame.Released & TapOne, Is.EqualTo(TapOne));
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
        }

        [Test]
        public void FastInPlaneSweepTriggersIntermediateSensorsBetweenFrames()
        {
            Vector3 start = board.TransformPoint(new Vector3(
                BoardLayout.GetPosition(new BoardLocation(SensorGroup.A, 0)).x,
                BoardLayout.GetPosition(new BoardLocation(SensorGroup.A, 0)).y,
                0f));
            Vector3 end = board.TransformPoint(new Vector3(
                BoardLayout.GetPosition(new BoardLocation(SensorGroup.A, 4)).x,
                BoardLayout.GetPosition(new BoardLocation(SensorGroup.A, 4)).y,
                0f));

            source.Count = 1;
            source.Samples[0] = new ContactSample { Id = 10, IsDown = true, UsesDepth = false, WorldPosition = start };
            hub.Poll();

            // Straight fast swipe across the board from A0 to A4 in a single frame passes through center C.
            source.Samples[0] = new ContactSample { Id = 10, IsDown = true, UsesDepth = false, WorldPosition = end };
            hub.Poll();

            ulong cBit = 1UL << BoardLayout.GetSensorId(new BoardLocation(SensorGroup.C, 0));
            ulong a4Bit = 1UL << BoardLayout.GetSensorId(new BoardLocation(SensorGroup.A, 4));
            Assert.That(hub.Frame.Held & a4Bit, Is.EqualTo(a4Bit));
            Assert.That(hub.Frame.Held & cBit, Is.EqualTo(cBit));
        }

        [Test]
        public void ModerateBackOvershootKeepsHoldPressedWhileDeepPushDisarms()
        {
            SetDepth(-0.080f);
            hub.Poll();
            SetDepth(-0.015f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.EqualTo(TapOne));

            // 6cm punch-through behind virtual panel stays pressed.
            SetDepth(0.060f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.EqualTo(TapOne));

            // 20cm deep overshoot disarms and drops Held.
            SetDepth(0.200f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
        }

        [Test]
        public void ArmedContactJumpingPastBackDisarmDepthDisarmsWithoutPressing()
        {
            SetDepth(-0.080f);
            hub.Poll();

            SetDepth(0.200f);
            hub.Poll();
            Assert.That(hub.Frame.Held & TapOne, Is.Zero);
            Assert.That(hub.Frame.Pressed & TapOne, Is.Zero);
        }

        private void SetDepth(float depth)
        {
            source.Count = 1;
            source.Samples[0] = new ContactSample
            {
                Id = 0, IsDown = true, UsesDepth = true,
                WorldPosition = ContactPoint() + board.forward * depth
            };
        }

        private ContactSample Surface(int id)
        {
            return new ContactSample { Id = id, IsDown = true, UsesDepth = false, WorldPosition = ContactPoint() };
        }

        private Vector3 ContactPoint()
        {
            // Public tap-one bearing is 67.5 degrees; this is inside its outer-ring sector.
            return board.TransformPoint(new Vector3(0.37503f, 0.905402f, 0f));
        }
    }
}
