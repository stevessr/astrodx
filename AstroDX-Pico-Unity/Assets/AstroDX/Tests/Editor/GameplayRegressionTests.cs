using System;
using AstroDX.Runtime;
using NUnit.Framework;

namespace AstroDX.Tests
{
    public sealed class GameplayRegressionTests
    {
        [TestCase(0.000, JudgeGrade.CriticalPerfect, 101.0, 3)]
        [TestCase(0.025, JudgeGrade.Perfect, 100.75, 2)]
        [TestCase(0.040, JudgeGrade.Perfect, 100.5, 2)]
        [TestCase(0.075, JudgeGrade.Great, 80.4, 1)]
        [TestCase(0.125, JudgeGrade.Good, 50.3, 0)]
        [TestCase(0.200, JudgeGrade.Miss, 0.0, 0)]
        public void BreakGradeUsesWeightedAchievementAndDistinctPerfectBonuses(
            double offset, JudgeGrade grade, double achievement, int dx)
        {
            GameplayEngine engine = Engine(Tap(1.0, 0, NoteFlags.Break));
            engine.Tick(1.0 + offset, Press(0));
            Assert.That(engine.States[0].Grade, Is.EqualTo(grade));
            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(1));
            Assert.That(engine.Score.Achievement, Is.EqualTo(achievement).Within(0.000001));
            Assert.That(engine.Score.DxScore, Is.EqualTo(dx));
            Assert.That(engine.Score.MaxDxScore, Is.EqualTo(3));
        }

        [Test]
        public void SubtractiveType1EarnsBreakBonusOnlyAfterJudgement()
        {
            var engine = Engine(Tap(1, 0, NoteFlags.Break), Tap(2, 1));
            Assert.That(engine.Score.AchievementFrom100, Is.EqualTo(100));
            Assert.That(engine.Score.AchievementFrom101, Is.EqualTo(101));
            engine.Tick(1.025, Press(0));
            Assert.That(engine.Score.AchievementFrom100, Is.EqualTo(100.75).Within(1e-9));
            Assert.That(engine.Score.AchievementFrom101, Is.EqualTo(100.75).Within(1e-9));
        }

        [Test]
        public void ResultTableSeparatesBreaksFromTapAndOmitsPendingNotes()
        {
            var engine = Engine(Tap(1, 0), Tap(2, 1, NoteFlags.Break), Tap(3, 2));
            engine.Tick(1, Press(0));
            var partial = engine.BuildResultJudgementTable();
            Assert.That(partial[0], Is.EqualTo(1));
            Assert.That(partial[20], Is.Zero);
            engine.Tick(2.025, Press(1));
            engine.Tick(3.5, default);
            var complete = engine.BuildResultJudgementTable();
            Assert.That(complete[0], Is.EqualTo(1));
            Assert.That(complete[4], Is.EqualTo(1));
            Assert.That(complete[21], Is.EqualTo(1));
            Assert.That(partial[21], Is.Zero, "earlier snapshots must not mutate");
        }

        [Test]
        public void OneRisingEdgeCannotConsumeTwoOverlappingSameLaneTaps()
        {
            GameplayEngine engine = Engine(Tap(1.0, 0), Tap(1.05, 0));
            engine.Tick(1.0, Press(0));
            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(1));
            engine.Tick(1.05, Held(0));
            engine.Tick(1.4, default);
            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(1));
            Assert.That(engine.Score.Miss, Is.EqualTo(1));
        }

        [Test]
        public void IndependentChordContactsCanBeJudgedInTheSameFrame()
        {
            GameplayEngine engine = Engine(Tap(1.0, 0, NoteFlags.Each), Tap(1.0, 4, NoteFlags.Each));
            ulong sensors = Bit(0) | Bit(4);
            engine.Tick(1.0, new SensorFrame(sensors, sensors, 0));
            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(2));
            Assert.That(engine.Score.Combo, Is.EqualTo(2));
            Assert.That(engine.Score.Achievement, Is.EqualTo(100.0).Within(0.000001));
            Assert.That(engine.Score.DxScore, Is.EqualTo(6));
        }

        [Test]
        public void AnEarlyHeldTapDoesNotTurnIntoAnAutomaticOnTimeHit()
        {
            GameplayEngine engine = Engine(Tap(1.0, 0));
            engine.Tick(0.6, Press(0));
            engine.Tick(1.0, Held(0));
            engine.Tick(1.3, default);
            Assert.That(engine.Score.Miss, Is.EqualTo(1));
            Assert.That(engine.Score.DxScore, Is.Zero);
        }

        [Test]
        public void AContinuouslyHeldHoldKeepsFullCredit()
        {
            GameplayEngine engine = Engine(Hold(1.0, 1.0, 0));
            for (int frame = 0; frame <= 120; frame++)
                engine.Tick(1.0 + frame / 120.0, frame == 0 ? Press(0) : Held(0));
            engine.Tick(2.2, default);
            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(1));
            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(1));
            Assert.That(engine.Score.Achievement, Is.EqualTo(100.0).Within(0.000001));
        }

        [Test]
        public void StartAndEndTapsCannotSubstituteForHoldingTheMiddle()
        {
            GameplayEngine engine = Engine(Hold(1.0, 1.0, 0));
            for (int frame = 0; frame <= 120; frame++)
            {
                SensorFrame sensors = frame == 0 || frame == 120 ? Press(0) : default;
                engine.Tick(1.0 + frame / 120.0, sensors);
            }
            engine.Tick(2.3, default);
            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(1));
            Assert.That(engine.Score.Miss, Is.EqualTo(1));
        }

        [Test]
        public void MissingAnEntireSongFinalizesUnengagedHoldAndTouchHoldNotes()
        {
            NoteDefinition touchHold = Hold(3.0, 1.0, 0);
            touchHold.Kind = NoteKind.TouchHold;
            touchHold.Location = new BoardLocation(SensorGroup.C, 0);
            GameplayEngine engine = Engine(Tap(1.0, 0), Hold(2.0, 1.0, 1), touchHold);
            engine.Tick(100.0, default);
            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(3));
            Assert.That(engine.Score.Miss, Is.EqualTo(3));
            Assert.That(engine.IsComplete, Is.True);
        }

        [Test]
        public void AComboBreakResetsTheCurrentComboAndEachNoteEmitsOnlyOnce()
        {
            GameplayEngine engine = Engine(Tap(1.0, 0), Tap(2.0, 1), Tap(3.0, 2));
            var judgedIds = new int[3];
            int count = 0;
            engine.Judged += judgement =>
            {
                if (count < judgedIds.Length) judgedIds[count] = judgement.NoteId;
                count++;
            };
            engine.Tick(1.0, Press(0));
            engine.Tick(2.3, default);
            Assert.That(engine.Score.Combo, Is.Zero);
            engine.Tick(3.0, Press(2));
            engine.Tick(4.0, default);
            engine.Tick(5.0, default);
            Assert.That(count, Is.EqualTo(3));
            Assert.That(judgedIds, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(engine.Score.Combo, Is.EqualTo(1));
            Assert.That(engine.Score.MaxCombo, Is.EqualTo(1));
            Assert.That(engine.Score.Miss, Is.EqualTo(1));
        }

        [Test]
        public void HoldNoteSurvivesPreHitTicksAndEmitsNoteEngagedOnHeadPress()
        {
            GameplayEngine engine = Engine(Hold(1.0, 0.8, 0));
            int engagedCount = 0;
            JudgeGrade engagedGrade = JudgeGrade.Miss;
            engine.NoteEngaged += j => { engagedCount++; engagedGrade = j.Grade; };

            // Pre-hit 90Hz ticks while approaching the Good window (status transitions Pending -> Active).
            for (double t = 0.75; t < 0.99; t += 1.0 / 90.0)
                engine.Tick(t, default);

            Assert.That(engagedCount, Is.Zero);
            Assert.That(engine.States[0].Status, Is.EqualTo(NoteStatus.Active));

            // Pressing at head time engages the hold and emits NoteEngaged immediately.
            engine.Tick(1.0, Press(0));
            Assert.That(engagedCount, Is.EqualTo(1));
            Assert.That(engagedGrade, Is.EqualTo(JudgeGrade.CriticalPerfect));
            Assert.That(engine.States[0].Engaged, Is.True);

            for (double t = 1.02; t <= 1.82; t += 1.0 / 90.0)
                engine.Tick(t, Held(0));

            Assert.That(engine.Score.JudgedNotes, Is.EqualTo(1));
            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(1));
            Assert.That(engine.Score.Achievement, Is.EqualTo(100.0).Within(0.000001));
        }

        [Test]
        public void SimultaneousMultiLaneSharedHeadsConsumeIndependentEdges()
        {
            GameplayEngine engine = Engine(
                Tap(1.0, 0), Hold(1.0, 0.5, 0),
                Tap(1.0, 4), Hold(1.0, 0.5, 4));
            ulong both = Bit(0) | Bit(4);
            engine.Tick(1.0, new SensorFrame(both, both, 0));
            Assert.That(engine.States[0].Status, Is.EqualTo(NoteStatus.Completed));
            Assert.That(engine.States[1].Engaged, Is.True);
            Assert.That(engine.States[2].Status, Is.EqualTo(NoteStatus.Completed));
            Assert.That(engine.States[3].Engaged, Is.True);

            for (double t = 1.05; t <= 1.55; t += 0.05)
                engine.Tick(t, new SensorFrame(both, 0, 0));

            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(4));
            Assert.That(engine.Score.Achievement, Is.EqualTo(100.0).Within(0.000001));
        }

        [Test]
        public void FastAndLateCountsTrackNonCriticalOffsets()
        {
            GameplayEngine engine = Engine(Tap(1.0, 0), Tap(2.0, 1), Tap(3.0, 2));
            engine.Tick(0.96, Press(0)); // -40ms -> Perfect FAST
            engine.Tick(2.04, Press(1)); // +40ms -> Perfect LATE
            engine.Tick(3.00, Press(2)); // 0ms   -> CriticalPerfect
            Assert.That(engine.Score.FastCount, Is.EqualTo(1));
            Assert.That(engine.Score.LateCount, Is.EqualTo(1));
            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(1));
            Assert.That(engine.Score.Perfect, Is.EqualTo(2));
        }


        [Test]
        public void WideWindowStretchesTheTapLadderAndLeavesTheStandardLadderAlone()
        {
            // 0.180 s is outside the shipped 0.150 s Good window, so it misses without the aid.
            GameplayEngine standard = Engine(Tap(1.0, 0));
            standard.Tick(1.18, Press(0));
            Assert.That(standard.States[0].Grade, Is.EqualTo(JudgeGrade.Miss));

            // The same hit with the wide-window multiplier lands inside the stretched window.
            GameplayEngine wide = Engine(new GameplayOptions { WideWindowScale = 1.30 }, Tap(1.0, 0));
            wide.Tick(1.18, Press(0));
            Assert.That(wide.States[0].Grade, Is.EqualTo(JudgeGrade.Good));
            Assert.That(wide.Score.JudgedNotes, Is.EqualTo(1));
        }

        [Test]
        public void WideWindowKeepsTheGradeOrderInsideTheStretchedWindow()
        {
            GameplayEngine wide = Engine(new GameplayOptions { WideWindowScale = 1.45 }, Tap(1.0, 0));
            wide.Tick(1.0 + 0.04, Press(0));
            // 0.04 s is Perfect at the shipped width; only the outer edge moves, so it stays Perfect.
            Assert.That(wide.States[0].Grade, Is.EqualTo(JudgeGrade.Perfect));

            GameplayEngine far = Engine(new GameplayOptions { WideWindowScale = 1.45 }, Tap(1.0, 0));
            far.Tick(1.0 + 0.20, Press(0));
            Assert.That(far.States[0].Grade, Is.EqualTo(JudgeGrade.Good),
                "0.20 s is inside 0.150 s x 1.45 but outside every tighter band");

            GameplayEngine tight = Engine(new GameplayOptions { WideWindowScale = 1.45 }, Tap(1.0, 0));
            tight.Tick(1.0 + 0.08, Press(0));
            Assert.That(tight.States[0].Grade, Is.EqualTo(JudgeGrade.Great),
                "0.08 s keeps the shipped Great band even with the wide outer edge");
        }

        [Test]
        public void WideWindowDoesNotLetAnOlderTapStealAnOnTimeHit()
        {
            var engine = Engine(new GameplayOptions { WideWindowScale = 1.45 },
                Tap(1, 0), Tap(1.18, 0), Tap(1.18, 1));
            engine.Tick(1.18, new SensorFrame(Bit(0) | Bit(1), Bit(0) | Bit(1), 0));
            Assert.That(engine.States[0].Status, Is.Not.EqualTo(NoteStatus.Completed));
            Assert.That(engine.Score.CriticalPerfect, Is.EqualTo(2));
            engine.Tick(1.30, default);
            Assert.That(engine.Score.Miss, Is.EqualTo(1));
        }

        [Test]
        public void WideWindowCapsLegacyScalesAndDoesNotGiveLateExCriticalPerfect()
        {
            var late = Engine(new GameplayOptions { WideWindowScale = 8 }, Tap(1, 0, NoteFlags.Ex));
            late.Tick(1.20, Press(0));
            Assert.That(late.States[0].Grade, Is.EqualTo(JudgeGrade.Good));
            var beyond = Engine(new GameplayOptions { WideWindowScale = 8 }, Tap(1, 0));
            beyond.Tick(1.30, Press(0));
            Assert.That(beyond.States[0].Grade, Is.EqualTo(JudgeGrade.Miss));
        }

        [Test]
        public void SubtractiveAchievementOnlyDropsForLostBaseOrBonus()
        {
            var engine = Engine(Tap(1, 0), Tap(2, 1, NoteFlags.Break));
            Assert.That(engine.Score.AchievementFrom101, Is.EqualTo(101.0));
            engine.Tick(1, Press(0));
            Assert.That(engine.Score.AchievementFrom101, Is.EqualTo(101.0));
            Assert.That(engine.Score.Achievement, Is.LessThan(101.0));
            engine.Tick(2.025, Press(1));
            Assert.That(engine.Score.AchievementFrom101, Is.EqualTo(100.75).Within(1e-9));
            Assert.That(engine.Score.Achievement, Is.EqualTo(100.75).Within(1e-9));
        }

        [Test]
        public void WideWindowOffReproducesTheShippedJudgement()
        {
            foreach (double offset in new[] { 0.0, 0.025, 0.075, 0.125, 0.200 })
            {
                GameplayEngine plain = Engine(Tap(1.0, 0));
                GameplayEngine off  = Engine(new GameplayOptions { WideWindowScale = 1.0 }, Tap(1.0, 0));
                plain.Tick(1.0 + offset, Press(0));
                off.Tick(1.0 + offset, Press(0));
                Assert.That(off.States[0].Grade, Is.EqualTo(plain.States[0].Grade),
                    "scale 1 must be byte-for-byte the shipped ladder at offset " + offset);
            }
        }

        private static GameplayEngine Engine(GameplayOptions options, params NoteDefinition[] notes)
        {
            double end = 0.0;
            for (int i = 0; i < notes.Length; i++)
            {
                notes[i].Id = i;
                end = Math.Max(end, notes[i].EndTime);
            }

            var chart = new RhythmChart { Notes = notes, EndTime = end };
            return new GameplayEngine(chart, options);
        }
        private static GameplayEngine Engine(params NoteDefinition[] notes)
        {
            double end = 0.0;
            for (int i = 0; i < notes.Length; i++)
            {
                notes[i].Id = i;
                end = Math.Max(end, notes[i].EndTime);
            }
            var chart = new RhythmChart { Notes = notes, EndTime = end };
            return new GameplayEngine(chart, new GameplayOptions
            {
                CriticalPerfectWindow = 1.0 / 60.0,
                PerfectWindow = 0.050,
                GreatWindow = 0.100,
                GoodWindow = 0.150,
                HoldReleaseGrace = 0.080
            });
        }

        private static NoteDefinition Tap(double time, int lane, NoteFlags flags = NoteFlags.None)
        {
            return new NoteDefinition
            {
                Kind = NoteKind.Tap, Time = time,
                Location = new BoardLocation(SensorGroup.Tap, lane), Flags = flags
            };
        }

        private static NoteDefinition Hold(double time, double duration, int lane)
        {
            NoteDefinition note = Tap(time, lane);
            note.Kind = NoteKind.Hold;
            note.Duration = duration;
            return note;
        }

        private static ulong Bit(int lane) => 1UL << lane;
        private static SensorFrame Press(int lane) => new SensorFrame(Bit(lane), Bit(lane), 0);
        private static SensorFrame Held(int lane) => new SensorFrame(Bit(lane), 0, 0);
    }
}
