using System;
using UnityEngine;

namespace AstroDX.Runtime
{
    public enum NoteKind { Tap, Hold, Touch, TouchHold, Slide }
    public enum SensorGroup { Tap, A, B, C, D, E }
    public enum SlideShape
    {
        StraightLine, RingCw, RingCcw, Fold, CurveCw, CurveCcw,
        ZigZagS, ZigZagZ, EdgeFold, EdgeCurveCw, EdgeCurveCcw, Fan
    }

    [Flags]
    public enum NoteFlags
    {
        None = 0, Break = 1, Ex = 2, Each = 4, Mine = 8,
        Fireworks = 16, Star = 32, SpinningStar = 64,
        FadeIn = 128, SuddenIn = 256
    }

    public enum JudgeGrade { CriticalPerfect, Perfect, Great, Good, Miss }
    public enum NoteStatus { Pending, Active, Completed }
    public enum ClearStatus { Failed, Clear, FullCombo, FullComboPlus, AllPerfect, AllPerfectPlus }

    [Serializable]
    public struct BoardLocation
    {
        public SensorGroup Group;
        public int Index;

        public BoardLocation(SensorGroup group, int index)
        {
            Group = group;
            Index = index;
        }
    }

    public sealed class SlideSegmentDefinition
    {
        public SlideShape Shape;
        // Destinations only; the origin is the note or previous segment's endpoint.
        public BoardLocation[] Vertices = Array.Empty<BoardLocation>();
    }

    public struct SlideCheckpoint
    {
        public ulong Sensors;
        public bool RequireAll;
        public float Progress;
    }

    public sealed class CompiledSlidePath
    {
        public Vector2[][] Branches = Array.Empty<Vector2[]>();
        public SlideCheckpoint[] Checkpoints = Array.Empty<SlideCheckpoint>();
    }

    public sealed class NoteDefinition
    {
        public int Id;
        public NoteKind Kind;
        public BoardLocation Location;
        public NoteFlags Flags;
        public double Time;
        public double Duration;
        public double SlideDelay;
        public SlideSegmentDefinition[] Segments = Array.Empty<SlideSegmentDefinition>();
        // Baked once by GameplayEngine before presentation starts.
        public CompiledSlidePath Geometry;

        public double EndTime => Time + Duration + (Kind == NoteKind.Slide ? SlideDelay : 0.0);
    }

    public sealed class RhythmChart
    {
        public string Title = string.Empty;
        public string Difficulty = string.Empty;
        public string Level = string.Empty;
        public double FirstOffset;
        public double EndTime;
        public NoteDefinition[] Notes = Array.Empty<NoteDefinition>();
    }

    public sealed class NoteState
    {
        public NoteStatus Status;
        public JudgeGrade Grade;
        public double OffsetSeconds;
        public bool Engaged;
        public float Progress;
        public int CheckpointIndex;
        public ulong CheckpointSeenSensors;
    }

    public readonly struct Judgement
    {
        public readonly int NoteId;
        public readonly NoteKind Kind;
        public readonly NoteFlags Flags;
        public readonly JudgeGrade Grade;
        public readonly double OffsetSeconds;

        public Judgement(int noteId, NoteKind kind, NoteFlags flags, JudgeGrade grade, double offsetSeconds)
        {
            NoteId = noteId;
            Kind = kind;
            Flags = flags;
            Grade = grade;
            OffsetSeconds = offsetSeconds;
        }
    }

    public struct ScoreSnapshot
    {
        public int TotalNotes;
        public int JudgedNotes;
        public int CriticalPerfect;
        public int Perfect;
        public int Great;
        public int Good;
        public int Miss;
        public int Combo;
        public int MaxCombo;
        public int DxScore;
        public int MaxDxScore;
        public int FastCount;
        public int LateCount;
        public double Achievement;
        public ClearStatus ClearStatus;
    }

    public sealed class GameplayOptions
    {
        public double TimingOffsetSeconds;
        public double CriticalPerfectWindow = 1.0 / 60.0;
        public double PerfectWindow = 0.050;
        public double GreatWindow = 0.100;
        public double GoodWindow = 0.150;
        public double TouchWindowMultiplier = 1.5;
        public double SlideCriticalPerfectWindow = 0.050;
        public double SlidePerfectWindow = 0.100;
        public double SlideGreatWindow = 0.150;
        public double SlideGoodWindow = 0.250;
        public double HoldReleaseGrace = 0.080;
        public int SlideSkipTolerance = 1;

        /// <summary>
        ///     Developer "wide window" multiplier (1 = the shipped judgement). It stretches every
        ///     timing window, hold grace and slide tolerance the engine compares against, so a
        ///     developer on a slow machine can still clear notes while debugging. It never changes the
        ///     charts themselves: turning it off restores the standard judgement exactly.
        /// </summary>
        public double WideWindowScale = 1.0;
    }

    public readonly struct SensorFrame
    {
        public readonly ulong Held;
        public readonly ulong Pressed;
        public readonly ulong Released;

        public SensorFrame(ulong held, ulong pressed, ulong released)
        {
            Held = held;
            Pressed = pressed;
            Released = released;
        }

        public bool IsHeld(int sensor) => (Held & (1UL << sensor)) != 0;
        public bool WasPressed(int sensor) => (Pressed & (1UL << sensor)) != 0;
    }

    public struct ContactSample
    {
        // Stable per-source IDs: hands 0..9; mouse 10; touchscreen 11..30.
        public int Id;
        public Vector3 WorldPosition;
        public bool IsDown;
        public bool UsesDepth;
    }

    /// <summary>
    ///     A tracked world-space touch point (a fingertip or a controller body) used for direct
    ///     screen touching on the cabinet panel. There is no trigger/pinch flag: contact itself is
    ///     resolved by <c>MenuTouchRouter</c> from the point's distance to the panel plane.
    /// </summary>
    public struct MenuTouchSample
    {
        // Hand joints: 0..11 left, 12..23 right. Controller bodies: 24 left, 25 right.
        public int Id;
        public Vector3 WorldPoint;
        public bool Tracked;
    }

    public interface IMenuTouchSource
    {
        int CollectMenuTouches(MenuTouchSample[] destination, int offset);
    }

    /// <summary>
    ///     A tracked controller aim ray used for pointer hover/focus and trigger clicking on worldspace
    ///     UGUI panels.
    /// </summary>
    public struct MenuRaySample
    {
        public int Id; // 0 = left controller, 1 = right controller.
        public Vector3 Origin;
        public Vector3 Direction;
        public bool TriggerDown;
        public bool Tracked;
    }

    public interface IMenuRaySource
    {
        int CollectMenuRays(MenuRaySample[] destination, int offset);
    }

    public sealed class InputContext
    {
        public Transform Board;
        public Transform TrackingRoot;
        public Camera Camera;
        public float PressDepth = 0.018f;
        public float ReleaseDepth = 0.045f;
        public float ContactRadius = 0.015f;

        /// <summary>
        ///     Developer "wide window" multiplier for the physical touch target (1 = shipped size).
        ///     A larger radius lets a fingertip land near a sensor and still register it.
        /// </summary>
        public float ContactRadiusScale = 1f;
    }

    public interface IContactSource
    {
        void Configure(InputContext context);
        int Collect(ContactSample[] destination, int offset);
        ulong DirectHeldSensors { get; }
        bool IsAvailable { get; }
        bool IsTracked { get; }
        string Status { get; }
    }

    public sealed class DifficultyRecord
    {
        public int Index;
        public string Name = string.Empty;
        public string Level = string.Empty;
        public string Designer = string.Empty;
        public string Simai = string.Empty;
        public double FirstOffset;
    }

    public sealed class SongRecord
    {
        public string Id = string.Empty;
        public string Directory = string.Empty;
        public string Title = string.Empty;
        public string Artist = string.Empty;
        public string AudioPath = string.Empty;
        public string CoverPath = string.Empty;
        public string SourceName = string.Empty;
        public DifficultyRecord[] Difficulties = Array.Empty<DifficultyRecord>();
    }

    public sealed class SkinRecord
    {
        internal string BuiltInId;
        public string Directory = string.Empty;
        public string Name = string.Empty;
        public string Designer = string.Empty;
    }

    public sealed class ContentIndex
    {
        public SongRecord[] Songs = Array.Empty<SongRecord>();
        public SkinRecord[] Skins = Array.Empty<SkinRecord>();
        public string[] Diagnostics = Array.Empty<string>();
    }

    public sealed class ImportReport
    {
        public string[] Installed = Array.Empty<string>();
        public string[] Diagnostics = Array.Empty<string>();
    }
}
