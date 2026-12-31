using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Maths;
using PhysioVR.Modules.NeckMobility;
using UnityEngine;

public class NeckMobilityTests
{
    const double Dt = 1.0 / 72;
    static readonly Pose Straight = new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);

    // How the headset happens to sit on the head: the neutral the module has to subtract.
    const float NeutralPitch = -8, NeutralRoll = 3;

    // One round: right, left, up, down, tilt right, tilt left. All beyond the default targets.
    static readonly float[] Excursions = { 45, 42, 27, 33, 22, 24 };

    NeckMobilityModule module;
    readonly List<Cue> cues = new List<Cue>();
    Pose eyes;
    double time;
    float yaw, pitch, roll;
    Vector3 shift;
    List<KeyValuePair<string, double>> events;

    [SetUp]
    public void SetUp() => module = new GameObject("m").AddComponent<NeckMobilityModule>();

    [TearDown]
    public void TearDown() => UnityEngine.Object.DestroyImmediate(module.gameObject);

    void Begin(Pose start, Calibration calibration = null, params (string key, double value)[] parameters)
    {
        eyes = start;
        time = 0;
        yaw = pitch = roll = 0;
        shift = Vector3.zero;
        events = new List<KeyValuePair<string, double>>();
        var log = events;
        cues.Clear();
        module.Begin(new ModuleContext
        {
            Eyes = start,
            Sound = cues.Add,
            Calibration = calibration ?? new Calibration(),
            Parameters = parameters.ToDictionary(p => p.key, p => p.value),
            LogEvent = (name, value) => log.Add(new KeyValuePair<string, double>(name, value)),
        });
    }

    void Tick()
    {
        time += Dt;
        var level = ModuleBehaviour.LevelYaw(eyes.rotation);
        var head = Quaternion.Euler(-(NeutralPitch + pitch), yaw, -(NeutralRoll + roll));
        module.Tick(new FrameInput
        {
            Time = time,
            DeltaTime = Dt,
            Head = new Pose(eyes.position + level * shift, level * head),
        });
    }

    void Wait(double seconds)
    {
        for (int i = 0; i < (int)Math.Round(seconds / Dt); i++) Tick();
    }

    // movement: index in Excursions. The shape maps 0..1 of the time onto 0..1 of the way.
    void Set(int movement, double angle)
    {
        float value = (float)(movement % 2 == 0 ? angle : -angle); // right and up are positive
        if (movement < 2) yaw = value;
        else if (movement < 4) pitch = value;
        else roll = value;
    }

    void Move(int movement, double from, double to, double seconds, Func<double, double> shape)
    {
        int count = (int)Math.Round(seconds / Dt);
        for (int i = 1; i <= count; i++)
        {
            Set(movement, from + (to - from) * shape((double)i / count));
            Tick();
        }
    }

    static double Steady(double s) => s;
    static double MinimumJerk(double s) => s * s * s * (10 - 15 * s + 6 * s * s);

    void Round()
    {
        for (int i = 0; i < Excursions.Length; i++)
        {
            Move(i, 0, Excursions[i], 1, MinimumJerk);
            Wait(1);
            Move(i, Excursions[i], 0, 1, MinimumJerk);
            Wait(1);
        }
    }

    double? Find(string key)
    {
        foreach (var metric in module.Metrics())
            if (metric.Key == key) return metric.Value;
        return null;
    }

    double Value(string key)
    {
        var value = Find(key);
        Assert.IsTrue(value.HasValue, key + " is missing");
        return value.Value;
    }

    void AssertRound()
    {
        Assert.AreEqual(45, Value("rom_right_deg"), 0.05);
        Assert.AreEqual(42, Value("rom_left_deg"), 0.05);
        Assert.AreEqual(27, Value("rom_up_deg"), 0.05);
        Assert.AreEqual(33, Value("rom_down_deg"), 0.05);
        Assert.AreEqual(22, Value("rom_tilt_right_deg"), 0.05);
        Assert.AreEqual(24, Value("rom_tilt_left_deg"), 0.05);
    }

    static readonly Pose[] Starts =
    {
        Straight,
        new Pose(new Vector3(1.5f, 1.1f, -2), Quaternion.Euler(8, 130, -3)),
    };

    [TestCaseSource(nameof(Starts))]
    public void MeasuresTheRangeInEveryDirectionWhereverThePatientSits(Pose start)
    {
        Begin(start, null, ("rounds", 1));
        Wait(0.5);
        shift = new Vector3(0.03f, 0, 0.04f);
        Round();
        Assert.IsTrue(module.IsComplete);
        module.Stop();
        AssertRound();
        Assert.AreEqual(6, Value("targets_presented"));
        Assert.AreEqual(6, Value("targets_reached"));
        Assert.AreEqual(5, Value("head_travel_cm"), 0.01);
        // Fastest is 45 degrees in 1 s: a minimum-jerk movement peaks at 1.875 times its mean speed.
        Assert.AreEqual(1.875 * 45, Value("peak_speed_deg_s"), 1.5);
        Assert.That(Value("smoothness_sparc"), Is.InRange(-2.0, -1.2));
    }

    [Test]
    public void RunsTheDefaultThreeRoundsThenCompletes()
    {
        Begin(Straight);
        Wait(0.5);
        Round();
        Round();
        Assert.IsFalse(module.IsComplete);
        Assert.AreEqual(13, Value("targets_presented"));
        Round();
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(18, Value("targets_presented"));
        Assert.AreEqual(18, Value("targets_reached"));
    }

    [Test]
    public void SpeedOfASteadyTurn()
    {
        Begin(Straight);
        Wait(0.5);
        Move(0, 0, 45, 1.5, Steady); // 30 degrees per second
        Assert.IsNull(Find("mean_speed_deg_s"), "only finished movements count");
        Wait(1);
        Assert.AreEqual(30, Value("peak_speed_deg_s"), 0.1);
        // 45 degrees in 1.5 s, plus the filter's tail down to 5%. At 72 Hz each frame leaves 0.656 of the
        // speed (time constant 26.5 ms), so ln 0.05 / ln 0.656 = 7.1 frames = 0.1 s: 45 / 1.6.
        Assert.AreEqual(28.1, Value("mean_speed_deg_s"), 0.4);
    }

    double SmoothnessOfOneTurn(Func<double, double> shape)
    {
        Begin(Straight);
        Wait(0.5);
        Move(0, 0, 45, 1.5, shape);
        Wait(1);
        module.Stop();
        return Value("smoothness_sparc");
    }

    [Test]
    public void SmoothnessMatchesTheIdealProfileAndDropsForAJerkyTurn()
    {
        var ideal = new List<double>();
        for (int i = 0; i <= 90; i++)
        {
            double s = i / 90.0;
            ideal.Add(30 * s * s * (1 - s) * (1 - s));
        }
        double smooth = SmoothnessOfOneTurn(MinimumJerk);
        double jerky = SmoothnessOfOneTurn(s => MinimumJerk(s) + 0.02 * Math.Sin(2 * Math.PI * 6 * s));
        Assert.AreEqual(Smoothness.Sparc(ideal, 60), smooth, 0.05);
        Assert.Less(jerky, smooth - 0.2);
    }

    [Test]
    public void AStillHeadTimesOutWithoutInventingSpeed()
    {
        Begin(Straight, null, ("rounds", 1), ("timeoutSeconds", 3));
        Wait(6 * 3.6 + 0.5);
        Assert.IsTrue(module.IsComplete);
        module.Stop();
        Assert.AreEqual(6, Value("targets_presented"));
        Assert.AreEqual(0, Value("targets_reached"));
        Assert.AreEqual(0, Value("rom_right_deg"), 0.05);
        Assert.IsNull(Find("peak_speed_deg_s"));
        Assert.IsNull(Find("mean_speed_deg_s"));
        Assert.IsNull(Find("smoothness_sparc"));
        Assert.IsTrue(events.Any(e => e.Key == "turn_right_timeout"));
    }

    [Test]
    public void DirectionsNotYetAskedForAreLeftOut()
    {
        Begin(Straight);
        Assert.IsNull(Find("rom_right_deg"));
        Assert.IsNull(Find("head_travel_cm"));
        Wait(0.1);
        Assert.IsNotNull(Find("rom_right_deg"));
        Assert.IsNull(Find("rom_left_deg"));
    }

    [Test]
    public void TargetNeedsTheAngleAndTheHold()
    {
        Begin(Straight);
        Wait(0.2);
        Set(0, 34); // the default target is 40 with a tolerance of 5
        Wait(1);
        Assert.AreEqual(0, Value("targets_reached"));
        Set(0, 36);
        Wait(0.4);
        Assert.AreEqual(0, Value("targets_reached"), "held for 0.4 of 0.5 s");
        Wait(0.2);
        Assert.AreEqual(1, Value("targets_reached"));
    }

    [Test]
    public void ComfortableRangeCapsTheTargets()
    {
        Begin(Straight, new Calibration { ComfortYawRightDeg = 20, ComfortYawLeftDeg = 60 });
        Wait(0.2);
        Assert.AreEqual(20, events.Single(e => e.Key == "turn_right_shown").Value, 1e-9);
        Set(0, 16);
        Wait(0.7);
        Assert.AreEqual(1, Value("targets_reached"));
        Set(0, 0);
        Wait(0.7);
        Assert.AreEqual(40, events.Single(e => e.Key == "turn_left_shown").Value, 1e-9, "a larger range does not raise the target");
    }

    [Test]
    public void BeginAgainStartsFromZero()
    {
        Begin(Straight, null, ("rounds", 1));
        shift = new Vector3(0.2f, 0, 0);
        Wait(0.5);
        shift = Vector3.zero;
        Round();
        Assert.IsTrue(module.IsComplete);

        Begin(Straight, null, ("rounds", 1));
        Assert.IsFalse(module.IsComplete);
        Assert.AreEqual(0, Value("targets_presented"));
        Assert.AreEqual(0, Value("targets_reached"));
        Assert.AreEqual(2, module.Metrics().Count, "only the two counts");
        Wait(0.5);
        Assert.AreEqual(0, Value("rom_right_deg"), 0.05);
        Assert.AreEqual(0, Value("head_travel_cm"), 0.01);
        Round();
        AssertRound();
    }

    [Test]
    public void MovingDuringAPauseAddsNothing()
    {
        Begin(Straight, null, ("rounds", 1));
        Wait(0.5);
        shift = new Vector3(0.05f, 0, 0);
        Move(0, 0, 20, 1, MinimumJerk);
        module.Pause();
        Set(0, 80);
        shift = new Vector3(0.3f, 0, 0);
        module.Resume();
        Wait(1);
        Assert.AreEqual(20, Value("rom_right_deg"), 0.05);
        Assert.AreEqual(0, Value("targets_reached"));
        Assert.AreEqual(5, Value("head_travel_cm"), 0.01);

        // Back to the middle, then the interrupted target is shown again and not counted twice.
        Move(0, 80, 0, 1, MinimumJerk);
        Wait(1);
        Assert.AreEqual(1, Value("targets_presented"));
        Round();
        Assert.IsTrue(module.IsComplete);
        module.Stop();
        AssertRound();
        Assert.AreEqual(6, Value("targets_presented"));
        Assert.AreEqual(6, Value("targets_reached"));
        Assert.AreEqual(1.875 * 45, Value("peak_speed_deg_s"), 1.5);
    }

    [Test]
    public void SoundsSayWhatIsAskedWhenItIsThereAndHowItEnded()
    {
        Begin(Straight, null, ("rounds", 1), ("timeoutSeconds", 3));
        Wait(0.2);
        CollectionAssert.AreEqual(new[] { Cue.NewTarget }, cues);
        Set(0, 40);
        Wait(0.7);
        CollectionAssert.AreEqual(new[] { Cue.NewTarget, Cue.OnTarget, Cue.Success }, cues);
        Set(0, 0);
        Wait(0.7);
        Assert.AreEqual(Cue.NewTarget, cues.Last());
        cues.Clear();
        Wait(3.2); // the next one is never attempted
        CollectionAssert.AreEqual(new[] { Cue.Miss }, cues);
    }
}
