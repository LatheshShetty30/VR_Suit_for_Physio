using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Modules.Balance;
using UnityEngine;

public class BalanceTests
{
    const double Dt = 1.0 / 72;
    static readonly Pose Upright = new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);
    static readonly Pose TurnedAndShifted = new Pose(new Vector3(3, 1.1f, -2), Quaternion.Euler(30, 90, 0));

    BalanceModule module;
    readonly List<Cue> cues = new List<Cue>();
    readonly List<KeyValuePair<string, double>> events = new List<KeyValuePair<string, double>>();
    Pose eyes;
    double time;
    int shown, framesSinceShown; // the simulated patient: which target is visible, and for how long

    [SetUp]
    public void SetUp() => module = new GameObject("m").AddComponent<BalanceModule>();

    [TearDown]
    public void TearDown() => UnityEngine.Object.DestroyImmediate(module.gameObject);

    void Begin(Pose start, double still, double settle = 0, double timeout = 10)
    {
        eyes = start;
        time = 0;
        shown = -1;
        events.Clear();
        cues.Clear();
        module.Begin(new ModuleContext
        {
            Eyes = start,
            Parameters = new Dictionary<string, double>
            {
                ["settleSeconds"] = settle, ["stillSeconds"] = still, ["trialsPerDirection"] = 1, ["timeoutSeconds"] = timeout,
                ["excursionCm"] = 8, ["toleranceCm"] = 2, ["holdSeconds"] = 1, ["onsetCm"] = 1
            },
            LogEvent = OnEvent,
            Sound = cues.Add
        });
    }

    void OnEvent(string name, double value)
    {
        events.Add(new KeyValuePair<string, double>(name, value));
        if (name == "target_shown")
        {
            shown = (int)value;
            framesSinceShown = 0;
        }
        else if (name.StartsWith("target_")) shown = -1;
    }

    /// <summary>One frame with the head at this offset from the start, in centimetres.</summary>
    void Step(double rightCm, double forwardCm)
    {
        var local = new Vector3((float)rightCm, 0, (float)forwardCm) / 100;
        var head = new Pose(eyes.position + ModuleBehaviour.LevelYaw(eyes.rotation) * local, eyes.rotation);
        module.Tick(new FrameInput { Time = time, DeltaTime = Dt, Head = head });
        time += Dt;
    }

    /// <summary>One frame of a patient who moves towards the visible target; travel gives cm from frames since it appeared.</summary>
    void Steer(Func<int, double> travel, double neutralX = 0, double neutralZ = 0)
    {
        framesSinceShown++;
        double cm = shown < 0 ? 0 : travel(framesSinceShown);
        int x = shown == 0 ? 1 : shown == 1 ? -1 : 0, z = shown == 2 ? 1 : shown == 3 ? -1 : 0;
        Step(neutralX + x * cm, neutralZ + z * cm);
    }

    void SteerToTheEnd(Func<int, double> travel, double neutralX = 0, double neutralZ = 0)
    {
        for (int i = 0; i < 20000 && !module.IsComplete; i++) Steer(travel, neutralX, neutralZ);
        Assert.IsTrue(module.IsComplete);
    }

    static double JumpAfterAQuarterSecond(int frames) => frames >= 18 ? 8 : 0;

    bool Has(string key) => module.Metrics().Any(m => m.Key == key);
    double Value(string key) => module.Metrics().Single(m => m.Key == key).Value;

    static readonly string[] Shifts = { "max_shift_right_cm", "max_shift_left_cm", "max_shift_forward_cm", "max_shift_back_cm" };

    [Test]
    public void SwayStatsMatchHandComputedShapes()
    {
        var stats = new SwayStats();
        stats.Add(1, 1, Dt);
        stats.Add(1, -1, Dt);
        stats.Add(-1, -1, Dt);
        stats.Add(-1, 1, Dt);
        Assert.AreEqual(6, stats.PathCm, 1e-9);
        Assert.AreEqual(1, stats.RmsMlCm, 1e-9);
        Assert.AreEqual(1, stats.RmsApCm, 1e-9);
        Assert.AreEqual(Math.PI * 5.991, stats.AreaCm2, 1e-9);

        stats.Reset(); // a straight diagonal has no area
        for (int i = 0; i < 5; i++) stats.Add(i, i, Dt);
        Assert.AreEqual(Math.Sqrt(2), stats.RmsMlCm, 1e-9);
        Assert.AreEqual(4 * Math.Sqrt(2), stats.PathCm, 1e-9);
        Assert.AreEqual(0, stats.AreaCm2, 1e-4);

        stats.Reset(); // 3 s at 0 and 1 s at 4: mean 1, variance (3 * 1 + 1 * 9) / 4
        stats.Add(0, 0, 3);
        stats.Add(4, 0, 1);
        Assert.AreEqual(1, stats.MeanX, 1e-9);
        Assert.AreEqual(Math.Sqrt(3), stats.RmsMlCm, 1e-9);
    }

    [Test]
    public void SwayOfAnEllipseIsTheSameFromAnyStartPose([Values(false, true)] bool turned)
    {
        // 1 cm side to side and 0.5 cm front to back at 0.5 Hz, for 5 cycles. The 5 Hz filter at 72 frames
        // per second scales a 0.5 Hz movement by 0.9929. Perimeter of the 1 x 0.5 ellipse: 4.8442 cm.
        const double gain = 0.9929;
        Begin(turned ? TurnedAndShifted : Upright, still: 10, settle: 1);
        for (int i = 0; i < 1000 && !Has("sway_path_cm"); i++)
            Step(Math.Sin(Math.PI * time), 0.5 * Math.Cos(Math.PI * time));

        Assert.AreEqual(gain / Math.Sqrt(2), Value("sway_rms_ml_cm"), 0.005);
        Assert.AreEqual(gain / Math.Sqrt(8), Value("sway_rms_ap_cm"), 0.005);
        Assert.AreEqual(5 * 4.8442 * gain, Value("sway_path_cm"), 0.1);
        Assert.AreEqual(4.8442 * gain / 2, Value("sway_velocity_cm_s"), 0.01);
        Assert.AreEqual(Math.PI * 5.991 * gain * gain / 4, Value("sway_area_cm2"), 0.05);
        foreach (var metric in module.Metrics().Where(m => m.Key.StartsWith("sway_")))
            StringAssert.Contains("head-movement proxy, not centre of pressure", metric.Label);
    }

    [Test]
    public void ReactionTimeAndReachedTargetsAreTheSameFromAnyStartPose([Values(false, true)] bool turned)
    {
        Begin(turned ? TurnedAndShifted : Upright, still: 0);
        SteerToTheEnd(JumpAfterAQuarterSecond);
        Assert.AreEqual(4, Value("targets_presented"));
        Assert.AreEqual(4, Value("targets_reached"));
        Assert.AreEqual(0.25, Value("reaction_time_s"), 1e-6);
        foreach (var key in Shifts) Assert.AreEqual(8, Value(key), 0.01, key);
        CollectionAssert.AreEquivalent(new[] { 0.0, 1, 2, 3 }, events.Where(e => e.Key == "target_shown").Select(e => e.Value));
        Assert.IsFalse(Has("sway_path_cm"), "the sway recording was skipped");

        module.Stop();
        Assert.AreEqual(4, Value("targets_reached"), "results stay readable");
        Assert.IsTrue(module.IsComplete);
    }

    [Test]
    public void ReactionTimeIncludesTheTravelToTheThreshold()
    {
        // 10 cm/s from the moment the target appears: past 1 cm at 0.1 s = 7.2 frames, so seen on frame 8.
        Begin(Upright, still: 0);
        SteerToTheEnd(frames => Math.Min(8, 10 * frames * Dt));
        Assert.AreEqual(8 * Dt, Value("reaction_time_s"), 1e-6);
    }

    [Test]
    public void ShiftsAreMeasuredFromTheMeanSittingPosition()
    {
        Begin(Upright, still: 2);
        for (int i = 0; i < 1000 && !Has("sway_path_cm"); i++) Step(3, -2);
        Assert.AreEqual(0, Value("sway_path_cm"), 1e-6);
        SteerToTheEnd(JumpAfterAQuarterSecond, 3, -2);
        Assert.AreEqual(4, Value("targets_reached"));
        foreach (var key in Shifts) Assert.AreEqual(8, Value(key), 0.01, key);
    }

    [Test]
    public void TargetsTimeOutWithoutMovement()
    {
        Begin(Upright, still: 0, timeout: 5);
        SteerToTheEnd(frames => 0);
        Assert.AreEqual(4, Value("targets_presented"));
        Assert.AreEqual(0, Value("targets_reached"));
        Assert.IsFalse(Has("reaction_time_s"));
        Assert.AreEqual(4, events.Count(e => e.Key == "target_missed"));
        foreach (var key in Shifts) Assert.AreEqual(0, Value(key), 1e-6, key);
    }

    [Test]
    public void MovingDuringAPauseIsNotSway()
    {
        Begin(Upright, still: 10);
        for (int i = 0; i < 360; i++) Step(0, 0);
        module.Pause();
        module.Resume();
        for (int i = 0; i < 700; i++) Step(10, 5);
        Assert.IsFalse(Has("sway_path_cm"), "the recording starts again after a pause");
        for (int i = 0; i < 30; i++) Step(10, 5);
        Assert.AreEqual(0, Value("sway_path_cm"), 1e-6);
        Assert.AreEqual(0, Value("sway_rms_ml_cm"), 1e-3);
        Assert.AreEqual(0, Value("sway_area_cm2"), 1e-3);
        Assert.AreEqual(10, events.Single(e => e.Key == "sway_recorded_s").Value, 0.02);
    }

    [Test]
    public void APausedTargetIsDiscardedAndRepeated()
    {
        Begin(Upright, still: 0);
        for (int i = 0; i < 1000 && !Has("reaction_time_s"); i++) Steer(JumpAfterAQuarterSecond);
        Assert.AreEqual(1, Value("targets_presented"));
        module.Pause();
        module.Resume();
        Assert.AreEqual(0, Value("targets_presented"));
        Assert.IsFalse(Has("reaction_time_s"));
        Assert.IsFalse(Shifts.Any(Has));
        for (int i = 0; i < 20; i++) Step(20, 20);

        SteerToTheEnd(JumpAfterAQuarterSecond);
        Assert.AreEqual(4, Value("targets_presented"));
        Assert.AreEqual(4, Value("targets_reached"));
        Assert.AreEqual(0.25, Value("reaction_time_s"), 1e-6);
        foreach (var key in Shifts) Assert.AreEqual(8, Value(key), 0.01, key);
    }

    [Test]
    public void BeginAgainResetsEverything()
    {
        Begin(Upright, still: 1);
        for (int i = 0; i < 200 && !Has("sway_path_cm"); i++) Step(3, 0);
        SteerToTheEnd(JumpAfterAQuarterSecond, 3);

        Begin(TurnedAndShifted, still: 0);
        Assert.IsFalse(module.IsComplete);
        CollectionAssert.AreEquivalent(new[] { "targets_reached", "targets_presented" }, module.Metrics().Select(m => m.Key));
        Assert.IsTrue(module.Metrics().All(m => m.Value == 0));
        SteerToTheEnd(JumpAfterAQuarterSecond); // the neutral position is the start again, not 3 cm to the right
        Assert.AreEqual(4, Value("targets_reached"));
        foreach (var key in Shifts) Assert.AreEqual(8, Value(key), 0.01, key);
    }

    [Test]
    public void OnlyTheDotMovesWithTheHead()
    {
        Begin(Upright, still: 0);
        var board = module.Content.Find("Board");
        Step(0, 0);
        var before = board.position;
        Step(4, 2);
        Assert.AreEqual(before, board.position);
        Assert.AreEqual(0.12f, board.Find("Cursor").localPosition.x, 1e-4f); // 3 times the head shift
        Assert.AreEqual(0.06f, board.Find("Cursor").localPosition.y, 1e-4f);
        Step(100, 0);
        Assert.Less(board.Find("Cursor").localPosition.x, 0.4f, "stays on the board");
    }

    [Test]
    public void SoundsMarkEachTargetAndItsOutcomeAndSittingStillIsSilent()
    {
        Begin(Upright, still: 2);
        for (int i = 0; i < 72; i++) Step(0, 0);
        CollectionAssert.IsEmpty(cues, "nothing disturbs the sway recording");
        SteerToTheEnd(JumpAfterAQuarterSecond);
        Assert.AreEqual(Cue.Success, cues[0], "the still part is over");
        Assert.AreEqual(4, cues.Count(c => c == Cue.NewTarget));
        Assert.AreEqual(4, cues.Count(c => c == Cue.OnTarget));
        Assert.AreEqual(5, cues.Count(c => c == Cue.Success));
        Assert.AreEqual(0, cues.Count(c => c == Cue.Miss));
    }
}
