using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysioVR.Contracts
{
    public enum Side { Left, Right }

    /// <summary>A sound for the patient. A module asks for it; the core owns the tones and the volume.</summary>
    public enum Cue { Tick, Go, NewTarget, OnTarget, Success, Miss, Warning, Paused, Done }

    /// <summary>A number the therapist can edit. Every default is a placeholder: NEEDS CLINICIAN REVIEW.</summary>
    public sealed class ParameterSpec
    {
        public readonly string Key, Label, Unit;
        public readonly double Default, Min, Max;

        public ParameterSpec(string key, string label, string unit, double defaultValue, double min, double max)
        {
            Key = key;
            Label = label;
            Unit = unit;
            Default = defaultValue;
            Min = min;
            Max = max;
        }

        public double Clamp(double value) => double.IsNaN(value) ? Default : Math.Min(Max, Math.Max(Min, value));
    }

    /// <summary>One result of a session, as stored, exported and printed.</summary>
    [Serializable]
    public struct Metric
    {
        public string Key, Label, Unit;
        public double Value;

        public Metric(string key, string label, string unit, double value)
        {
            Key = key;
            Label = label;
            Unit = unit;
            Value = value;
        }
    }

    [Serializable]
    public struct HandInput
    {
        public bool Tracked;
        public Pose Pose;
        public float Trigger, Grip; // 0..1
    }

    /// <summary>Everything a module may read in one frame. Modules never read devices themselves.</summary>
    [Serializable]
    public struct FrameInput
    {
        public double Time;      // running seconds since Begin, pauses excluded
        public double DeltaTime; // seconds
        public Pose Head;
        public HandInput Left, Right;

        public HandInput Hand(Side side) => side == Side.Left ? Left : Right;
    }

    /// <summary>Per-patient measurements taken before a session. Zero means "not captured".</summary>
    [Serializable]
    public sealed class Calibration
    {
        public double EyeHeightM;           // seated, above the floor
        public double ArmLengthM;           // estimated shoulder to controller, arm straight
        public double ComfortReachHeightM;  // highest comfortable hand height above the floor
        public double ReachEyeHeightM;      // eye height in the sitting in which the reach height was taken
        public double ComfortYawLeftDeg, ComfortYawRightDeg;
        public double ComfortPitchUpDeg, ComfortPitchDownDeg;
    }

    public sealed class ModuleContext
    {
        public Pose Eyes; // world pose of the patient's eyes when the session starts
        public Calibration Calibration = new Calibration();
        public Side AffectedSide = Side.Left;
        public IReadOnlyDictionary<string, double> Parameters;
        public Action<string, double> LogEvent = (name, value) => { };
        public Action<Cue> Sound = cue => { };

        /// <summary>The therapist's value for a parameter, kept inside its limits.</summary>
        public double Value(ParameterSpec spec) =>
            Parameters != null && Parameters.TryGetValue(spec.Key, out double value) ? spec.Clamp(value) : spec.Default;
    }
}
