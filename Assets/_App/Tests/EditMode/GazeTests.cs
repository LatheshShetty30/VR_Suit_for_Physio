using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Modules.Gaze;
using UnityEngine;

public class GazeTests
{
    const int Rate = 72;
    static readonly Pose Straight = new Pose(new Vector3(0, 1.2f, 0), Quaternion.identity);
    static readonly Pose Turned = new Pose(new Vector3(0.7f, 1.05f, -0.4f), Quaternion.Euler(20, 130, 0));

    GazeModule module;
    readonly List<Cue> cues = new List<Cue>();
    Pose eyes;
    List<KeyValuePair<string, double>> events;

    [SetUp]
    public void SetUp()
    {
        module = new GameObject("m").AddComponent<GazeModule>();
        events = new List<KeyValuePair<string, double>>();
    }

    [TearDown]
    public void TearDown() => UnityEngine.Object.DestroyImmediate(module.gameObject);

    void Begin(Pose start, params (string key, double value)[] parameters)
    {
        eyes = start;
        cues.Clear();
        module.Begin(new ModuleContext
        {
            Eyes = start,
            Sound = cues.Add,
            Parameters = parameters.ToDictionary(p => p.key, p => p.value),
            LogEvent = (name, value) => events.Add(new KeyValuePair<string, double>(name, value))
        });
    }

    // Turns or nods the head to angle(t), t starting at 0. Up and right are positive.
    void Feed(Func<double, double> angle, double seconds, bool nod = false)
    {
        int count = (int)Math.Round(seconds * Rate);
        for (int i = 0; i < count; i++)
        {
            float a = (float)angle(i / (double)Rate);
            var local = nod ? Quaternion.Euler(-a, 0, 0) : Quaternion.Euler(0, a, 0);
            var world = ModuleBehaviour.LevelYaw(eyes.rotation) * local;
            module.Tick(new FrameInput
            {
                Time = i / (double)Rate,
                DeltaTime = 1.0 / Rate,
                Head = new Pose(eyes.position + world * new Vector3(0, 0, 0.1f), world)
            });
        }
    }

    // 20 degrees end to end at 0.5 Hz, starting in the middle: turning points at 0.5, 1.5, 2.5 ... seconds.
    // The highest speed is 10 * 2 pi * 0.5 = 31.4 degrees per second.
    static double Swing(double t) => 10 * Math.Sin(Math.PI * t);

    bool Has(string key) => module.Metrics().Any(m => m.Key == key);
    double Value(string key) => module.Metrics().Single(m => m.Key == key).Value;
    int Count(string name) => events.Count(e => e.Key == name);

    // Three cycles are the six half-cycles between the turning points at 0.5 and 6.5 s. The last turning
    // point is certain once the head is 3 degrees back: 10 (1 - cos(pi x)) = 3 gives x = 0.253 s, so the
    // set lasts 6.75 s plus up to two frames. The head has then travelled 10 + 6 * 20 + 3 = 133 degrees.
    void AssertThreeCycles()
    {
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(3, Value("cycles_completed"), 1e-9);
        Assert.AreEqual(0.5, Value("achieved_frequency_hz"), 0.005);
        Assert.AreEqual(20, Value("mean_amplitude_deg"), 0.05);
        Assert.AreEqual(31.4, Value("head_speed_peak_deg_s"), 0.3);
        Assert.AreEqual(31.4, Value("head_speed_max_deg_s"), 0.2);
        Assert.AreEqual(133 / 6.76, Value("head_speed_mean_deg_s"), 0.4);
        Assert.AreEqual(6.77, Value("active_time_s"), 0.03);
    }

    [Test]
    public void SideToSideMatchesHandComputedValues()
    {
        Begin(Straight, ("cyclesPerSet", 3), ("sets", 1));
        Feed(Swing, 6.7);
        Assert.IsFalse(module.IsComplete);
        Begin(Straight, ("cyclesPerSet", 3), ("sets", 1));
        Feed(Swing, 8);
        AssertThreeCycles();
    }

    [Test]
    public void TurnedAndShiftedStartGivesTheSameResults()
    {
        Begin(Turned, ("cyclesPerSet", 3), ("sets", 1));
        Feed(Swing, 8);
        AssertThreeCycles();
    }

    [Test]
    public void UpAndDownMeasuresNoddingOnly()
    {
        Begin(Turned, ("axis", 2), ("cyclesPerSet", 3), ("sets", 1));
        Feed(Swing, 8, nod: true);
        AssertThreeCycles();

        Begin(Turned, ("axis", 2), ("cyclesPerSet", 3), ("sets", 1));
        Feed(Swing, 8);
        Assert.AreEqual(0, Value("cycles_completed"));
        Assert.AreEqual(0, Value("head_speed_max_deg_s"), 0.1);
    }

    [Test]
    public void SteadyTurnHasSpeedButNoCycles()
    {
        Begin(Straight);
        Feed(t => -36 + 36 * t, 2);
        Assert.AreEqual(36, Value("head_speed_mean_deg_s"), 0.05);
        Assert.AreEqual(36, Value("head_speed_max_deg_s"), 0.05);
        Assert.AreEqual(2, Value("active_time_s"), 1e-6);
        Assert.AreEqual(0, Value("cycles_completed"));
        Assert.IsFalse(Has("head_speed_peak_deg_s"));
        Assert.IsFalse(Has("achieved_frequency_hz"));
        Assert.IsFalse(Has("mean_amplitude_deg"));
    }

    [Test]
    public void MovementsInsideTheHysteresisAreNotCycles()
    {
        Begin(Straight);
        Feed(t => 1.2 * Math.Sin(2 * Math.PI * t), 10); // 2.4 degrees end to end
        Assert.AreEqual(0, Value("cycles_completed"));
    }

    [Test]
    public void PauseAddsNoMovementOrTime()
    {
        Begin(Straight);
        Feed(Swing, 3); // half-cycles 0.5 to 1.5 and 1.5 to 2.5 s
        Assert.AreEqual(1, Value("cycles_completed"), 1e-9);

        module.Pause();
        module.Resume();
        Assert.AreEqual(3, Value("active_time_s"), 1e-6);
        Feed(t => 40 + Swing(t), 3); // the head was turned by 40 degrees meanwhile
        Assert.AreEqual(2, Value("cycles_completed"), 1e-9);
        Assert.AreEqual(6, Value("active_time_s"), 1e-6);
        Assert.AreEqual(31.4, Value("head_speed_max_deg_s"), 0.2);
        Assert.AreEqual(20, Value("mean_amplitude_deg"), 0.05);
        Assert.AreEqual(0.5, Value("achieved_frequency_hz"), 0.005);
        Assert.AreEqual(0, Count("head_too_fast"));
    }

    [Test]
    public void RestCountsDownAndIsNotMeasured()
    {
        Begin(Straight, ("cyclesPerSet", 1), ("sets", 2), ("restSeconds", 5));
        Feed(Swing, 200.0 / Rate); // the turning point at 2.5 s is certain at 2.753 s: sample 200
        StringAssert.Contains("Next set in 5 s", module.PatientPrompt);
        double active = Value("active_time_s");
        AssertBall(0, 0, 1.5f); // it waits in the middle

        Feed(Swing, 4.5);
        StringAssert.Contains("Next set in 1 s", module.PatientPrompt);
        Assert.AreEqual(active, Value("active_time_s"));
        Assert.AreEqual(1, Value("cycles_completed"), 1e-9);
        Assert.IsFalse(module.IsComplete);

        Feed(t => 0, 1);
        StringAssert.Contains("Follow the ball", module.PatientPrompt);
        Feed(Swing, 3);
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(2, Value("cycles_completed"), 1e-9);
        CollectionAssert.AreEqual(new[] { 1.0, 2.0 }, events.Where(e => e.Key == "set_completed").Select(e => e.Value));
    }

    [Test]
    public void TooFastPromptsAndLogsOncePerBurst()
    {
        Begin(Straight, ("tooFastSpeed", 60));
        string normal = module.PatientPrompt;
        Feed(t => -20 + 90 * t, 0.5); // ends at 23.75
        StringAssert.Contains("Slow", module.PatientPrompt);
        Assert.AreEqual(1, Count("head_too_fast"));
        Assert.AreEqual(90, events[0].Value, 0.5);

        Feed(t => 23.75, 3);
        Assert.AreEqual(normal, module.PatientPrompt);
        Feed(t => 23.75 - 90 * t, 0.5);
        Assert.AreEqual(2, Count("head_too_fast"));
    }

    [Test]
    public void BeginAgainResetsAndResultsSurviveStop()
    {
        Begin(Straight, ("cyclesPerSet", 1), ("sets", 1));
        Feed(Swing, 4);
        module.Stop();
        Assert.IsTrue(module.IsComplete);
        Assert.AreEqual(1, Value("cycles_completed"), 1e-9);

        Begin(Turned);
        Assert.IsFalse(module.IsComplete);
        Assert.AreEqual(0, Value("active_time_s"));
        CollectionAssert.AreEquivalent(new[] { "cycles_completed", "active_time_s" }, module.Metrics().Select(m => m.Key));
    }

    // Where the ball should be: degrees from the start direction, right and up positive.
    void AssertBall(double yaw, double pitch, float distance = 2)
    {
        var expected = eyes.position +
                       ModuleBehaviour.LevelYaw(eyes.rotation) * (ModuleKit.Direction(yaw, pitch) * distance);
        Assert.Less(Vector3.Distance(expected, module.Content.Find("Target").position), 2e-3f,
            $"ball at yaw {yaw}, pitch {pitch}");
    }

    [Test]
    public void TheBallStartsStraightAheadAndIsAtAnEndOnEachTick()
    {
        Begin(Turned, ("targetDistance", 2)); // 20 degrees at 0.5 Hz: a tick every second
        AssertBall(0, 0);
        Feed(t => 0, 1);
        AssertBall(10, 0);
        Feed(t => 0, 0.5);
        AssertBall(0, 0);
        Feed(t => 0, 0.5);
        AssertBall(-10, 0);
        Feed(t => 0, 1);
        AssertBall(10, 0);

        module.Pause();
        module.Resume();
        AssertBall(10, 0);
        Feed(t => 0, 1);
        AssertBall(-10, 0);
    }

    [Test]
    public void UpAndDownTheBallGoesUpFirstAndUsesTheSwingAsked()
    {
        Begin(Turned, ("targetDistance", 2), ("axis", 2), ("swingAmplitude", 40));
        Feed(t => 0, 1);
        AssertBall(0, 20);
        Feed(t => 0, 1);
        AssertBall(0, -20);
    }

    [Test]
    public void LabelsSpeakOfTheHeadOnly()
    {
        Begin(Straight);
        Feed(Swing, 3);
        Assert.AreEqual(7, module.Metrics().Count);
        foreach (var metric in module.Metrics())
        {
            StringAssert.Contains("head", metric.Label.ToLowerInvariant());
            StringAssert.DoesNotContain("eye", metric.Label.ToLowerInvariant());
            StringAssert.DoesNotContain("gaze", metric.Label.ToLowerInvariant());
        }
        Assert.LessOrEqual(module.Parameters.Count, 9);
    }

    [Test]
    public void PacerTicksTwicePerCycleAndKeepsTheRhythm()
    {
        var pacer = new Pacer();
        pacer.Reset(0.5); // a tick every second, the first after one second
        int ticks = 0;
        for (int i = 0; i < 10.5 * Rate; i++) if (pacer.Update(1.0 / Rate)) ticks++;
        Assert.AreEqual(10, ticks);

        pacer.Reset(0.5);
        Assert.IsTrue(pacer.Update(3.2), "one tick for a long frame");
        Assert.IsFalse(pacer.Update(0.7));
        Assert.IsTrue(pacer.Update(0.2));
    }

    [Test]
    public void GoodMovementsGetAnOccasionalPing()
    {
        Begin(Straight);
        Feed(Swing, 9); // eight half-cycles
        CollectionAssert.AreEqual(new[] { Cue.OnTarget, Cue.OnTarget }, cues);
        StringAssert.Contains("Follow the ball", module.PatientPrompt);
    }

    // Asked for: 20 degrees end to end, one movement a second.
    [TestCase(25, 1, "smaller")]
    [TestCase(3.5, 1, "further")]
    [TestCase(10, 2.5, "Keep up")]
    [TestCase(10, 0.35, "Wait for")]
    public void AMovementThatIsOffSaysHowToPutItRight(double halfSwing, double halfPeriod, string advice)
    {
        Begin(Straight, ("tooFastSpeed", 400));
        Feed(t => halfSwing * Math.Sin(Math.PI * t / halfPeriod), 4.2 * halfPeriod);
        StringAssert.Contains(advice, module.PatientPrompt);
        CollectionAssert.Contains(cues, Cue.Miss);
        CollectionAssert.DoesNotContain(cues, Cue.OnTarget);
    }
}
