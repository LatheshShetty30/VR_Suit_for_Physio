using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Modules.Mirror;
using UnityEngine;

public class MirrorTests
{
    const double Frame = 1.0 / 72;

    static readonly Pose Plain = new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);
    // Turned right, shifted and looking down a little: the module must level this.
    static readonly Pose Turned = new Pose(new Vector3(1.5f, 1.1f, -0.7f), Quaternion.Euler(12, 70, 0));

    static readonly Vector3 RestPosition = new Vector3(0.2f, -0.45f, 0.3f);
    static readonly Quaternion RestRotation = Quaternion.Euler(10, -15, 20);

    MirrorModule module;
    Pose eyes;
    double time;
    Side healthy;
    List<string> events;
    readonly List<Cue> cues = new List<Cue>();

    [SetUp]
    public void SetUp() => module = new GameObject("m").AddComponent<MirrorModule>();

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(module.gameObject);

    void Begin(Pose start, Side affected = Side.Left, params (string key, double value)[] parameters)
    {
        eyes = start;
        time = 0;
        healthy = affected == Side.Left ? Side.Right : Side.Left;
        events = new List<string>();
        cues.Clear();
        module.Begin(new ModuleContext
        {
            Eyes = start,
            AffectedSide = affected,
            Sound = cues.Add,
            Parameters = parameters.ToDictionary(p => p.key, p => p.value),
            LogEvent = (name, value) => events.Add(name)
        });
    }

    Pose ToWorld(Vector3 position, Quaternion rotation)
    {
        var yaw = ModuleBehaviour.LevelYaw(eyes.rotation);
        return new Pose(eyes.position + yaw * position, yaw * rotation);
    }

    // From the hand's own rotation to that of the controller it holds.
    static readonly Quaternion HandToController = Quaternion.Euler(-MirrorMaths.HandleTiltDeg, 0, 0);

    /// <summary>One frame, with the rotation of the hand. The affected controller always moves wildly and must change nothing.</summary>
    void Tick(Vector3 position, Quaternion rotation, float trigger = 0, float grip = 0, bool tracked = true)
    {
        int n = (int)System.Math.Round(time / Frame);
        time += Frame;
        var hand = new HandInput { Tracked = tracked, Pose = ToWorld(position, rotation * HandToController), Trigger = trigger, Grip = grip };
        var other = new HandInput
        {
            Tracked = n % 3 != 0,
            Pose = ToWorld(new Vector3(-0.2f, 0, n % 2), Quaternion.Euler(0, 0, n % 2 * 90)),
            Trigger = n % 2, Grip = n % 2
        };
        module.Tick(new FrameInput
        {
            Time = time,
            DeltaTime = Frame,
            Head = eyes,
            Left = healthy == Side.Left ? hand : other,
            Right = healthy == Side.Right ? hand : other
        });
    }

    void Forward(float metres, bool tracked = true) => Tick(RestPosition + Vector3.forward * metres, RestRotation, tracked: tracked);
    void Squeeze(float trigger, float grip) => Tick(RestPosition, RestRotation, trigger, grip);
    void Turn(float degrees) => Tick(RestPosition, RestRotation * Quaternion.AngleAxis(degrees, Vector3.forward));

    bool Has(string key) => module.Metrics().Any(m => m.Key == key);
    double Value(string key) => module.Metrics().Single(m => m.Key == key).Value;

    void AssertReps(int reach, int grip, int wrist)
    {
        Assert.AreEqual(reach, Value("reps_reach"), "reach");
        Assert.AreEqual(grip, Value("reps_grip"), "grip");
        Assert.AreEqual(wrist, Value("reps_wrist"), "wrist");
        Assert.AreEqual(reach + grip + wrist, Value("reps_total"), "total");
    }

    static void AssertClose(Vector3 expected, Vector3 actual, string what) =>
        Assert.Less((expected - actual).magnitude, 1e-4f, $"{what}: expected {expected:F4}, was {actual:F4}");

    Transform Find(string path)
    {
        var found = module.Content.Find(path);
        Assert.IsNotNull(found, path);
        return found;
    }

    Vector3 LocalPosition(Transform t) => module.ToLocal(new Pose(t.position, t.rotation)).position;

    [Test]
    public void ReflectionMatchesReflectedVectors()
    {
        var pose = new Pose(new Vector3(0.3f, -0.4f, 0.5f), Quaternion.Euler(10, 20, 30));
        var mirrored = MirrorMaths.Reflect(pose);
        AssertClose(new Vector3(-0.3f, -0.4f, 0.5f), mirrored.position, "position");
        foreach (var v in new[] { Vector3.right, Vector3.up, Vector3.forward })
        {
            var expected = pose.rotation * v;
            expected.x = -expected.x;
            var reflected = new Vector3(-v.x, v.y, v.z);
            AssertClose(expected, mirrored.rotation * reflected, "axis " + v);
        }
    }

    [Test]
    public void AHandleLeaningBackFromForwardGivesALevelHand()
    {
        // Handle axis raised 60 degrees above straight ahead, thumb side up.
        float up = Mathf.Sin(60 * Mathf.Deg2Rad), ahead = Mathf.Cos(60 * Mathf.Deg2Rad);
        var controller = Quaternion.LookRotation(new Vector3(0, up, ahead), new Vector3(0, ahead, -up));
        var hand = MirrorMaths.Hand(new Pose(RestPosition, controller));
        AssertClose(RestPosition, hand.position, "position");
        AssertClose(Vector3.forward, hand.rotation * Vector3.forward, "fingers");
        AssertClose(Vector3.up, hand.rotation * Vector3.up, "thumb side");

        // Turning the forearm about straight ahead is read in full, although the handle axis is 60 degrees away.
        var turned = MirrorMaths.Hand(new Pose(RestPosition, Quaternion.AngleAxis(40, Vector3.forward) * controller));
        Assert.AreEqual(40, MirrorMaths.TurnDeg(hand.rotation, turned.rotation), 0.01);
    }

    [Test]
    public void TurnIgnoresWhereTheHandPoints()
    {
        foreach (float turn in new[] { -80f, -40f, 0f, 40f, 80f })
        {
            var twist = Quaternion.AngleAxis(turn, Vector3.forward);
            Assert.AreEqual(turn, MirrorMaths.TurnDeg(RestRotation, RestRotation * twist), 0.01);
            var swing = Quaternion.AngleAxis(60, new Vector3(0.6f, 0.8f, 0));
            Assert.AreEqual(turn, MirrorMaths.TurnDeg(RestRotation, RestRotation * swing * twist), 0.01);
        }
        Assert.IsNaN(MirrorMaths.TurnDeg(Quaternion.identity, Quaternion.AngleAxis(178, Vector3.up)));
    }

    [TestCase(Side.Left)]
    [TestCase(Side.Right)]
    public void EveryPartOfTheHandIsMirrored(Side affected)
    {
        foreach (var start in new[] { Plain, Turned })
        {
            Begin(start, affected);
            Tick(RestPosition, RestRotation, 0.3f, 0.6f);
            AssertClose(RestPosition, LocalPosition(Find("HealthyHand")), "healthy hand");
            AssertClose(new Vector3(-0.2f, -0.45f, 0.3f), LocalPosition(Find("MirroredHand")), "mirrored hand");

            var own = Find("HealthyHand").GetComponentsInChildren<Transform>();
            var other = Find("MirroredHand").GetComponentsInChildren<Transform>();
            Assert.AreEqual(own.Length, other.Length);
            Assert.Greater(own.Length, 10);
            for (int i = 0; i < own.Length; i++)
            {
                var expected = LocalPosition(own[i]);
                expected.x = -expected.x;
                AssertClose(expected, LocalPosition(other[i]), own[i].name);
            }
        }
    }

    [TestCase(Side.Left, -1)]
    [TestCase(Side.Right, 1)]
    public void ThumbIsOnTopAndFingersCurlTowardsTheMidline(Side affected, int curlDirection)
    {
        Begin(Plain, affected);
        // Upright controllers. The healthy palm faces the affected side.
        Tick(RestPosition, Quaternion.identity);
        var hand = Find("HealthyHand");
        var palm = hand.Find("Palm").position;
        Assert.Greater(hand.Find("Thumb/Segment").position.y, palm.y + 0.04f);
        var open = hand.Find("Finger1/Middle/Far").position;
        Tick(RestPosition, Quaternion.identity, 1);
        var closed = hand.Find("Finger1/Middle/Far").position;
        Assert.Greater((closed.x - open.x) * curlDirection, 0.02f);
        Assert.Less(closed.z, open.z - 0.03f);
    }

    [Test]
    public void CountsEachMovementTypeFromAnyStartPose()
    {
        foreach (var start in new[] { Plain, Turned })
        {
            Begin(start);
            Forward(0);
            for (int i = 0; i < 3; i++) { Forward(0.1f); Forward(0.21f); Forward(0.1f); Forward(0.07f); }
            Forward(-0.3f); // backwards is not a reach
            Forward(0);
            Squeeze(0.8f, 0); Squeeze(0, 0);
            Squeeze(0.1f, 0.9f); Squeeze(0.2f, 0.2f);
            Turn(45); Turn(10); // one way
            Turn(-45); Turn(0); // and the other
            Tick(RestPosition, RestRotation * Quaternion.AngleAxis(60, Vector3.up)); // pointing elsewhere is not a turn
            Turn(0);
            AssertReps(3, 2, 2);
            Assert.AreEqual(3, events.Count(e => e == "rep_reach"));
        }
    }

    [Test]
    public void JitterAroundOneThresholdIsOneRep()
    {
        Begin(Plain);
        // Counts at 20 cm, returned below 8 cm.
        foreach (float z in new[] { 0f, 0.19f, 0.21f, 0.19f, 0.21f, 0.09f, 0.21f, 0.09f }) Forward(z);
        AssertReps(0, 0, 0);
        foreach (float z in new[] { 0.07f, 0.09f, 0.07f }) Forward(z);
        AssertReps(1, 0, 0);
    }

    [Test]
    public void ThresholdsComeFromParameters()
    {
        Begin(Plain, Side.Left, ("reachDistanceCm", 30), ("gripClosePercent", 90), ("wristTurnDeg", 60), ("returnPercent", 10));
        Forward(0); Forward(0.25f); Forward(0);
        Squeeze(0.8f, 0); Squeeze(0, 0);
        Turn(50); Turn(0);
        AssertReps(0, 0, 0);
        Forward(0.31f); Forward(0.04f); // must be back within 3 cm
        AssertReps(0, 0, 0);
        Forward(0.02f);
        Squeeze(0.95f, 0); Squeeze(0, 0);
        Turn(65); Turn(0);
        AssertReps(1, 1, 1);
    }

    [Test]
    public void AHandThatStartsClosedMustOpenFirst()
    {
        Begin(Plain);
        Squeeze(1, 0); Squeeze(0, 0);
        AssertReps(0, 0, 0);
        Squeeze(1, 0); Squeeze(0, 0);
        AssertReps(0, 1, 0);
    }

    [Test]
    public void MeasuresSessionAndMovingTime()
    {
        foreach (var start in new[] { Plain, Turned })
        {
            Begin(start);
            // 0.36 m/s sideways for 72 steps, then still for 72 frames.
            for (int i = 0; i <= 72; i++) Tick(RestPosition + Vector3.right * (0.005f * i), RestRotation);
            Assert.AreEqual(1.0, Value("hand_moving_time_s"), 1e-6);
            for (int i = 0; i < 72; i++) Tick(RestPosition + Vector3.right * 0.36f, RestRotation);
            // The filter keeps 0.6563 of its value per frame: 0.36 falls below 0.05 m/s after 4 more frames.
            Assert.AreEqual(76.0 / 72, Value("hand_moving_time_s"), 1e-6);
            Assert.AreEqual(145.0 / 72, Value("session_time_s"), 1e-6);
            AssertReps(0, 0, 0);
        }
    }

    [Test]
    public void SlowDriftIsNotMovement()
    {
        Begin(Plain);
        for (int i = 0; i <= 72; i++) Tick(RestPosition + Vector3.right * (0.0005f * i), RestRotation); // 3.6 cm/s
        Assert.AreEqual(0, Value("hand_moving_time_s"));
    }

    [Test]
    public void TrackingLossFreezesTheHandsAndCountsNothing()
    {
        Begin(Turned);
        for (int i = 0; i < 10; i++) Forward(0);
        Forward(0.25f);
        double moving = Value("hand_moving_time_s");
        for (int i = 0; i < 20; i++) Tick(RestPosition + Vector3.right * i, Quaternion.identity, 1, 1, tracked: false);
        AssertClose(RestPosition + Vector3.forward * 0.25f, LocalPosition(Find("HealthyHand")), "frozen hand");

        // Back at rest, far from where it was lost: no repetition and no speed.
        for (int i = 0; i < 10; i++) Forward(0);
        AssertReps(0, 0, 0);
        Assert.AreEqual(moving, Value("hand_moving_time_s"), 1e-9);

        // Lost at rest and found stretched out: the way out was not seen.
        Forward(0, tracked: false);
        for (int i = 0; i < 10; i++) Forward(0.25f);
        Assert.AreEqual(moving, Value("hand_moving_time_s"), 1e-9);
        Forward(0);
        AssertReps(0, 0, 0);

        Forward(0.25f); Forward(0);
        AssertReps(1, 0, 0);
        Assert.AreEqual(2, events.Count(e => e == "hand_tracking_lost"));
        Assert.AreEqual(2, events.Count(e => e == "hand_tracking_regained"));
    }

    [Test]
    public void NothingIsShownOrTimedBeforeTheHandIsSeen()
    {
        Begin(Plain);
        for (int i = 0; i < 5; i++) Forward(0, tracked: false);
        Assert.IsFalse(Find("HealthyHand").gameObject.activeSelf);
        Assert.IsFalse(Find("MirroredHand").gameObject.activeSelf);
        Assert.IsFalse(Has("hand_moving_time_s"));
        AssertReps(0, 0, 0);
        Assert.IsEmpty(events);
        Forward(0);
        Assert.IsTrue(Find("HealthyHand").gameObject.activeSelf);
        Assert.IsTrue(Find("MirroredHand").gameObject.activeSelf);
        Assert.AreEqual(0, Value("hand_moving_time_s"));
    }

    [Test]
    public void PauseAddsNothing()
    {
        Begin(Plain);
        for (int i = 0; i < 10; i++) Forward(0);
        Forward(0.25f);
        double moving = Value("hand_moving_time_s"), session = Value("session_time_s");
        module.Pause();
        Assert.AreEqual(session, Value("session_time_s"));
        module.Resume();
        for (int i = 0; i < 10; i++) Forward(0);
        AssertReps(0, 0, 0);
        Assert.AreEqual(moving, Value("hand_moving_time_s"), 1e-9);
        Assert.AreEqual(session + 10 * Frame, Value("session_time_s"), 1e-9);
        Forward(0.25f); Forward(0);
        AssertReps(1, 0, 0);
    }

    [Test]
    public void TargetCompletesTheSession()
    {
        Begin(Plain, Side.Left, ("targetReps", 2));
        Forward(0); Forward(0.25f); Forward(0);
        Assert.IsFalse(module.IsComplete);
        Squeeze(1, 0); Squeeze(0, 0);
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(1, events.Count(e => e == "target_reached"));

        Begin(Plain, Side.Left, ("targetReps", 0));
        Assert.IsFalse(module.IsComplete);
        Forward(0);
        for (int i = 0; i < 50; i++) { Forward(0.25f); Forward(0); }
        Assert.IsFalse(module.IsComplete);
        AssertReps(50, 0, 0);
    }

    [Test]
    public void BeginAgainResetsEverythingAndResultsSurviveStop()
    {
        Begin(Plain, Side.Right);
        Forward(0); Forward(0.25f); Forward(0);
        module.Stop();
        Assert.IsNull(module.Content);
        AssertReps(1, 0, 0);
        Assert.AreEqual(3 * Frame, Value("session_time_s"), 1e-9);

        Begin(Turned);
        AssertReps(0, 0, 0);
        Assert.AreEqual(0, Value("session_time_s"));
        Assert.IsFalse(Has("hand_moving_time_s"));
        // A new rest position is taken: 30 cm further forward than the last one is not a reach.
        Forward(0.3f); Forward(0.3f); Forward(0);
        AssertReps(0, 0, 0);
        Forward(0.55f); Forward(0.3f);
        AssertReps(1, 0, 0);
    }

    [Test]
    public void TableHeightAndHandVisibilityFollowTheParameters()
    {
        Begin(Turned, Side.Left, ("tableBelowEyesCm", 60), ("showHealthyHand", 0));
        Forward(0);
        var table = Find("Table");
        Assert.AreEqual(-0.60f, table.localPosition.y + table.localScale.y / 2, 1e-5f);
        Assert.AreEqual(0, Find("Midline").localPosition.x);
        Assert.IsFalse(Find("HealthyHand").gameObject.activeSelf);
        Assert.IsTrue(Find("MirroredHand").gameObject.activeSelf);
    }

    [Test]
    public void ParametersAreWithinLimits()
    {
        Assert.LessOrEqual(module.Parameters.Count, 8);
        Assert.AreEqual(module.Parameters.Count, module.Parameters.Select(p => p.Key).Distinct().Count());
        foreach (var p in module.Parameters) Assert.AreEqual(p.Default, p.Clamp(p.Default), p.Key);
    }

    [Test]
    public void EveryCountedRepetitionSounds()
    {
        Begin(Plain);
        Forward(0); Forward(0.25f); Forward(0);
        Squeeze(1, 0); Squeeze(0, 0);
        CollectionAssert.AreEqual(new[] { Cue.Success, Cue.Success }, cues);
    }
}
