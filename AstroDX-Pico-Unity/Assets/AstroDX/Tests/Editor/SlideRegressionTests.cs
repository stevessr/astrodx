using AstroDX.Runtime;
using AstroDX.Runtime.Presentation;
using NUnit.Framework;

namespace AstroDX.Tests
{
    public sealed class SlideRegressionTests
    {
        [Test]
        public void CabinetChevronDensityDoesNotChangeJudgementGeometry()
        {
            var geometry = Engine(SlideShape.StraightLine).Chart.Notes[0].Geometry;
            var checkpoints = geometry.Checkpoints;
            var standard = SlidePathBake.Build(geometry);
            var cabinet = SlidePathBake.Build(geometry, denseArrows: true);
            Assert.That(cabinet.ArrowPoints.Length, Is.GreaterThan(standard.ArrowPoints.Length));
            Assert.That(cabinet.EndPoint, Is.EqualTo(standard.EndPoint));
            Assert.That(geometry.Checkpoints, Is.SameAs(checkpoints));
        }

        [Test]
        public void TraversingTheWholePathFarTooEarlyDoesNotAwardPerfectAtTheEnd()
        {
            GameplayEngine engine = Engine(SlideShape.StraightLine);
            SlideCheckpoint[] checkpoints = engine.Chart.Notes[0].Geometry.Checkpoints;
            Assert.That(checkpoints.Length, Is.GreaterThan(1));
            for (int i = 0; i < checkpoints.Length; i++)
                engine.Tick(1.0 + i * 0.001, new SensorFrame(checkpoints[i].Sensors, 0, 0));
            engine.Tick(4.0, default);
            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(1));
            Assert.That(engine.Score.CriticalPerfect + engine.Score.Perfect, Is.Zero);
        }

        [Test]
        public void FanGeometryHasThreeBranchesAndRequiresMultipleBranchSensors()
        {
            GameplayEngine engine = Engine(SlideShape.Fan);
            CompiledSlidePath path = engine.Chart.Notes[0].Geometry;
            Assert.That(path.Branches.Length, Is.EqualTo(3));
            bool hasRequiredBranches = false;
            for (int i = 0; i < path.Checkpoints.Length; i++)
            {
                ulong mask = path.Checkpoints[i].Sensors;
                hasRequiredBranches |= path.Checkpoints[i].RequireAll && (mask & (mask - 1)) != 0;
            }
            Assert.That(hasRequiredBranches, Is.True);
        }

        [Test]
        public void FollowingOnlyOneSensorPerFanGroupCannotClearTheFan()
        {
            GameplayEngine engine = Engine(SlideShape.Fan);
            SlideCheckpoint[] checkpoints = engine.Chart.Notes[0].Geometry.Checkpoints;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                ulong mask = checkpoints[i].Sensors;
                ulong onlyOneBranch = mask & (~mask + 1);
                engine.Tick(1.0 + checkpoints[i].Progress * 2.0,
                    new SensorFrame(onlyOneBranch, 0, 0));
            }
            engine.Tick(4.0, default);
            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(1));
            Assert.That(engine.Score.Miss, Is.EqualTo(1));
        }

        private static GameplayEngine Engine(SlideShape shape)
        {
            var note = new NoteDefinition
            {
                Id = 0, Kind = NoteKind.Slide,
                Location = new BoardLocation(SensorGroup.Tap, 0), Time = 1.0, Duration = 2.0,
                Segments = new[]
                {
                    new SlideSegmentDefinition
                    {
                        Shape = shape,
                        Vertices = new[] { new BoardLocation(SensorGroup.Tap, 4) }
                    }
                }
            };
            return new GameplayEngine(new RhythmChart { Notes = new[] { note }, EndTime = 3.0 },
                new GameplayOptions { SlideSkipTolerance = 0 });
        }
    }
}
