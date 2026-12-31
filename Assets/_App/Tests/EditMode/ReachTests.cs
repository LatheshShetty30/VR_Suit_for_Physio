using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using PhysioVR.Modules.Reach;
using UnityEngine;

public class ReachTests
{
    // Left shoulder, from Body: (-0.18, -0.22, -0.08). Default target distance: 0.85 * 0.60 = 0.51 m.
    static readonly Vector3 Shoulder = new Vector3(-0.18f, -0.22f, -0.08f);
    static readonly Vector3 Rest = Shoulder + 0.6f * Vector3.down;
    static readonly Pose StraightAhead = new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);

    ReachModule module;
    Pose origin;
    double time;
    List<string> events;
    readonly List<Cue> cues = new List<Cue>();

    [SetUp]
    public void SetUp() => module = new GameObject("m").AddComponent<ReachModule>();

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(module.gameObject);

    void Begin(Pose eyes, Calibration calibration = null, Side side = Side.Left, params (string key, double value)[] values)
    {
        time = 0;
        events = new List<string>();
        cues.Clear();
        origin = new Pose(eyes.position, Quaternion.Euler(0, eyes.rotation.eulerAngles.y, 0));
        module.Begin(new ModuleContext
        {
            Eyes = eyes,
            Sound = cues.Add,
            Calibration = calibration ?? new Calibration(),
            AffectedSide = side,
            Parameters = values.ToDictionary(v => v.key, v => v.value),
            LogEvent = (name, value) => events.Add(name),
        });
    }

    void BeginShort(Pose eyes) => Begin(eyes, null, Side.Left, ("repsPerHeight", 1));

    // Positions are given in the module frame and sent in world space.
    void Tick(Vector3 hand, double dt = 0.1, bool tracked = true, Vector3 head = default, Side side = Side.Left)
    {
        time += dt;
        var input = new HandInput { Tracked = tracked, Pose = World(hand) };
        var frame = new FrameInput { Time = time, DeltaTime = dt, Head = World(head) };
        if (side == Side.Left) frame.Left = input;
        else frame.Right = input;
        module.Tick(frame);
    }

    Pose World(Vector3 local) => new Pose(origin.position + origin.rotation * local, origin.rotation);

    Transform Target => module.Content.Find("Target");
    static Vector3 Arm(float degrees, float length) =>
        Shoulder + length * new Vector3(0, -Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

    bool Has(string key) => module.Metrics().Any(m => m.Key == key);
    double Value(string key) => module.Metrics().Single(m => m.Key == key).Value;

    static void AreClose(Vector3 expected, Vector3 actual) =>
        Assert.Less(Vector3.Distance(expected, actual), 1e-3f, $"expected {expected:F4}, got {actual:F4}");

    /// <summary>Three targets, touched 0.5, 0.3 and 0.4 s after they appear, with a high reach and a lean.</summary>
    void RunShortSession()
    {
        Tick(Rest);
        foreach (int waiting in new[] { 4, 2, 3 })
        {
            for (int i = 0; i < waiting; i++) Tick(Rest);
            Tick(Target.localPosition);
            Tick(Arm(110, 0.6f), head: new Vector3(0.03f, 0, 0.04f));
            Tick(Rest);
        }
    }

    void CheckShortSession()
    {
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(3, Value("reps"));
        Assert.AreEqual(3, Value("targets_presented"));
        Assert.AreEqual(3, Value("targets_reached"));
        Assert.AreEqual(0.4, Value("mean_time_to_reach_s"), 1e-6);
        // 0.6 * -cos(110 deg) = 0.20521 above the shoulder, which is 1.2 - 0.22 = 0.98 above the floor.
        Assert.AreEqual(1.18521, Value("max_reach_height_m"), 1e-4);
        Assert.AreEqual(20.521, Value("max_reach_above_shoulder_cm"), 1e-2);
        Assert.AreEqual(110, Value("max_elevation_deg"), 0.05);
        Assert.AreEqual(5, Value("head_travel_cm"), 1e-2); // 3-4-5 triangle
    }

    [Test]
    public void MeasuresAShortSession()
    {
        BeginShort(StraightAhead);
        RunShortSession();
        CheckShortSession();
        module.Stop();
        CheckShortSession();
    }

    [Test]
    public void StartPoseDoesNotChangeResults()
    {
        BeginShort(new Pose(new Vector3(2, 1.2f, -1), Quaternion.Euler(25, 130, 0)));
        RunShortSession();
        CheckShortSession();
    }

    [Test]
    public void BeginAgainResets()
    {
        BeginShort(StraightAhead);
        RunShortSession();
        BeginShort(StraightAhead);
        Assert.IsFalse(module.IsComplete);
        Assert.AreEqual(3, module.Metrics().Count, "only the counts");
        Assert.IsTrue(module.Metrics().All(m => m.Value == 0));
        RunShortSession();
        CheckShortSession();
    }

    [Test]
    public void PauseAddsNothing()
    {
        BeginShort(StraightAhead);
        Tick(Rest);
        for (int i = 0; i < 4; i++) Tick(Rest);
        module.Pause();
        module.Resume();
        Tick(Target.localPosition);
        Assert.AreEqual(0.5, Value("mean_time_to_reach_s"), 1e-6);
        module.Pause();
        module.Resume();
        Tick(Rest);
        Assert.AreEqual(1, Value("reps"));
        Assert.AreEqual(0, Value("head_travel_cm"), 1e-3);
    }

    [Test]
    public void TargetsGoLowMiddleHighAndRepeat()
    {
        Begin(StraightAhead, null, Side.Left, ("repsPerHeight", 2), ("lowAngleDeg", 45));
        // 0.51 m from the shoulder at 45, 72.5 and 100 degrees.
        var expected = new[]
        {
            new Vector3(-0.18f, -0.5806f, 0.2806f),
            new Vector3(-0.18f, -0.3734f, 0.4064f),
            new Vector3(-0.18f, -0.1314f, 0.4223f),
        };
        Tick(Rest);
        for (int i = 0; i < 6; i++)
        {
            Assert.IsFalse(module.IsComplete);
            AreClose(expected[i % 3], Target.localPosition);
            Tick(Target.localPosition);
            Tick(Rest);
        }
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(6, Value("reps"));
    }

    [Test]
    public void FirstTargetWaitsForALoweredArm()
    {
        BeginShort(StraightAhead);
        Tick(Arm(60, 0.5f));
        Assert.AreEqual(0, Value("targets_presented"));
        Assert.IsFalse(Target.gameObject.activeSelf);
        Tick(Rest);
        Assert.AreEqual(1, Value("targets_presented"));
        Assert.IsTrue(Target.gameObject.activeSelf);
    }

    [Test]
    public void ARepNeedsTheArmLowered()
    {
        BeginShort(StraightAhead);
        Tick(Rest);
        var target = Target.localPosition;
        Tick(target + 0.065f * Vector3.up); // just outside the 6 cm radius
        Assert.AreEqual(0, Value("targets_reached"));
        Tick(target + 0.055f * Vector3.up);
        Assert.AreEqual(1, Value("targets_reached"));
        Tick(Arm(60, 0.5f));
        Tick(target);
        Tick(Arm(52, 0.6f)); // the rest angle is 50
        Assert.AreEqual(0, Value("reps"));
        Assert.AreEqual(1, Value("targets_reached"));
        Tick(Arm(25, 0.6f));
        Assert.AreEqual(1, Value("reps"));
        Assert.AreEqual(2, Value("targets_presented"));
    }

    [Test]
    public void MissedTargetsTimeOutAndTheSessionStillEnds()
    {
        Begin(StraightAhead, null, Side.Left, ("repsPerHeight", 1), ("targetTimeoutS", 5));
        for (int target = 1; target <= 3; target++)
        {
            Tick(Rest, 0.5);
            Assert.AreEqual(target, Value("targets_presented"));
            for (int i = 0; i < 9; i++) Tick(Rest, 0.5);
            Assert.IsTrue(Target.gameObject.activeSelf, "4.5 s");
            Tick(Rest, 0.5);
            Assert.IsFalse(Target.gameObject.activeSelf, "5 s");
        }
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(0, Value("reps"));
        Assert.AreEqual(0, Value("targets_reached"));
        Assert.IsFalse(Has("mean_time_to_reach_s"));
        Assert.AreEqual(3, events.Count(e => e == "target_timed_out_angle_deg"));
    }

    [Test]
    public void UntrackedFramesAreIgnored()
    {
        BeginShort(StraightAhead);
        Tick(Rest);
        Tick(Rest);
        for (int i = 0; i < 100; i++) Tick(Target.localPosition + Vector3.up, 1, tracked: false, head: Vector3.right);
        Tick(Target.localPosition, 1, tracked: false);
        Assert.IsFalse(module.Content.Find("Hand").gameObject.activeSelf);
        Assert.AreEqual(0, Value("targets_reached"));
        Assert.AreEqual(0.38, Value("max_reach_height_m"), 1e-4); // 1.2 - 0.22 - 0.6
        Assert.AreEqual(0, Value("head_travel_cm"), 1e-3);
        Tick(Target.localPosition, 0.2);
        Assert.AreEqual(0.3, Value("mean_time_to_reach_s"), 1e-6);
    }

    [Test]
    public void ABentArmGivesHeightButNoAngle()
    {
        BeginShort(StraightAhead);
        Tick(Rest);
        Tick(Shoulder + 0.1f * Vector3.up);
        Assert.AreEqual(10, Value("max_reach_above_shoulder_cm"), 1e-2);
        Assert.IsFalse(Has("max_elevation_deg"));
    }

    [Test]
    public void OnlyTheAffectedHandCounts()
    {
        Begin(StraightAhead, null, Side.Right, ("repsPerHeight", 1), ("lowAngleDeg", 45));
        Tick(Rest);
        Assert.AreEqual(0, Value("targets_presented"));
        var rest = new Vector3(0.18f, -0.82f, -0.08f);
        Tick(rest, side: Side.Right);
        Assert.AreEqual(1, Value("targets_presented"));
        AreClose(new Vector3(0.18f, -0.5806f, 0.2806f), Target.localPosition);
        Tick(Target.localPosition, side: Side.Left);
        Assert.AreEqual(0, Value("targets_reached"));
        Tick(Target.localPosition, side: Side.Right);
        Assert.AreEqual(1, Value("targets_reached"));
    }

    [Test]
    public void CalibrationSetsArmLengthAndCeiling()
    {
        // Distance 0.85 * 0.6 = 0.51 again, now from calibration. The ceiling is 0.8 - 1.2 = -0.4.
        Begin(StraightAhead, new Calibration { ArmLengthM = 0.6, ComfortReachHeightM = 0.8 }, Side.Left,
            ("repsPerHeight", 1), ("armLengthCm", 90), ("lowAngleDeg", 45));
        Assert.AreEqual(2, events.Count(e => e == "target_lowered_to_comfort_height_deg"));
        Tick(Rest);
        AreClose(new Vector3(-0.18f, -0.5806f, 0.2806f), Target.localPosition);
        for (int i = 0; i < 2; i++)
        {
            Tick(Target.localPosition);
            Tick(Rest);
            // cos = 0.18 / 0.51, so z = -0.08 + sqrt(0.51^2 - 0.18^2) = 0.3972
            AreClose(new Vector3(-0.18f, -0.4f, 0.3972f), Target.localPosition);
        }
    }

    [Test]
    public void NoTargetIsEverAboveTheCeiling()
    {
        for (double ceiling = -1; ceiling <= 0.3; ceiling += 0.05)
        for (double angle = 0; angle <= 130; angle += 10)
            Assert.LessOrEqual(ReachGeometry.Target(Shoulder, 0.51, angle, ceiling).y, ceiling + 1e-6);
        AreClose(new Vector3(-0.18f, 0.29f, -0.08f), ReachGeometry.Target(Shoulder, 0.51, 180, double.PositiveInfinity));
    }

    [Test]
    public void ParametersAreWithinTheirLimits()
    {
        Assert.LessOrEqual(module.Parameters.Count, 8);
        CollectionAssert.AllItemsAreUnique(module.Parameters.Select(p => p.Key));
        foreach (var p in module.Parameters) Assert.AreEqual(p.Default, p.Clamp(p.Default), p.Key);
    }

    [Test]
    public void AHandRestingWhereItStartedCountsAsLowered()
    {
        Begin(StraightAhead, null, Side.Left, ("repsPerHeight", 1), ("restAngleDeg", 30));
        var lap = Arm(45, 0.45f); // above the 30 degree rest angle
        Tick(lap);
        Assert.AreEqual(1, Value("targets_presented"));
        Tick(Target.localPosition);
        Tick(lap);
        Assert.AreEqual(1, Value("reps"));
    }

    [Test]
    public void TheComfortCeilingMovesWithTheSeatedEyeHeight()
    {
        // Captured with eyes at 1.3 m, so 0.9 m is 40 cm below them whatever today's chair is.
        Begin(StraightAhead, new Calibration { ArmLengthM = 0.6, ComfortReachHeightM = 0.9, EyeHeightM = 1.3 },
            Side.Left, ("repsPerHeight", 1));
        Tick(Rest);
        Assert.LessOrEqual(Target.localPosition.y, -0.3999f);
    }

    [Test]
    public void AHandInTheLapCountsEvenIfItStartedOnADesk()
    {
        BeginShort(StraightAhead);
        Tick(Arm(81, 0.45f)); // held forward at the start, as recorded on the headset
        Assert.AreEqual(0, Value("targets_presented"));
        Tick(Arm(48, 0.45f));
        Assert.AreEqual(1, Value("targets_presented"));
    }

    [Test]
    public void StretchingBeforeTheFirstTargetIsNotAReach()
    {
        BeginShort(StraightAhead);
        Tick(Arm(175, 0.6f));
        Assert.IsFalse(Has("max_elevation_deg"));
        Assert.IsFalse(Has("max_reach_height_m"));
    }

    [Test]
    public void SoundsSayWhenATargetAppearsAndWhenItIsTouched()
    {
        BeginShort(StraightAhead);
        Tick(Arm(120, 0.6f));
        CollectionAssert.IsEmpty(cues, "no target until the arm is lowered");
        Tick(Rest);
        Tick(Rest);
        CollectionAssert.AreEqual(new[] { Cue.NewTarget }, cues);
        Tick(Target.localPosition);
        CollectionAssert.AreEqual(new[] { Cue.NewTarget, Cue.Success }, cues);
    }

    // Both values as measured on the headset: a lap reads about 59 degrees because the elbow is bent.
    static readonly Vector3 Lap = new Vector3(-0.16f, -0.45f, 0.30f);

    [Test]
    public void TheTherapistCanSayTheHandIsInTheLap()
    {
        BeginShort(StraightAhead);
        Tick(Arm(90, 0.6f));
        for (int i = 0; i < 5; i++) Tick(Lap);
        Assert.AreEqual(0, Value("targets_presented"), "the lap alone does not count");
        StringAssert.Contains("Left hand is in the lap", module.ConfirmLabel);

        module.Confirm();
        Tick(Lap);
        Assert.AreEqual(1, Value("targets_presented"));
        Assert.IsNull(module.ConfirmLabel, "nothing to confirm while a target is waiting");
        CollectionAssert.Contains(events, "rest_confirmed_by_therapist_angle_deg");
        CollectionAssert.Contains(events, "low_target_raised_to_deg");
        Assert.Greater(Vector3.Distance(Lap, Target.localPosition), 0.09f, "not already at the target");
        for (int i = 0; i < 5; i++) Tick(Lap);
        Assert.AreEqual(0, Value("targets_reached"));

        Tick(Target.localPosition);
        Tick(Lap);
        Assert.AreEqual(1, Value("reps"), "the confirmed place now counts by itself");
        Assert.AreEqual(2, Value("targets_presented"));
    }

    [Test]
    public void NothingIsConfirmedWithoutASeenHandOrAcrossAPause()
    {
        BeginShort(StraightAhead);
        Tick(Lap, tracked: false);
        Assert.IsNull(module.ConfirmLabel);
        module.Confirm();
        Tick(Lap);
        Assert.AreEqual(0, Value("targets_presented"));
        module.Confirm();
        module.Pause();
        module.Resume();
        Tick(Lap);
        Assert.AreEqual(0, Value("targets_presented"));
    }
}
