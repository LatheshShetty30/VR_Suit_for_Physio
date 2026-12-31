using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Core;
using PhysioVR.Storage;
using UnityEngine;

public class SessionRunnerTests
{
    sealed class FakeModule : IModule
    {
        public int Begins, Ticks, Pauses, Resumes, Stops;
        public bool Done;
        public ModuleContext Context;
        public IReadOnlyList<ParameterSpec> Parameters => new ParameterSpec[0];
        public bool IsComplete => Done;
        public string PatientPrompt => "";
        public void Begin(ModuleContext context) { Begins++; Context = context; }
        public void Tick(in FrameInput world) => Ticks++;
        public void Pause() => Pauses++;
        public void Resume() => Resumes++;
        public void Stop() => Stops++;
        public IReadOnlyList<Metric> Metrics() => new[] { new Metric("ticks", "Ticks", "", Ticks) };
    }

    string root;
    SessionControl control;
    SessionStore store;
    SessionRunner runner;
    FakeModule module;
    SessionLimits limits;

    [SetUp]
    public void SetUp()
    {
        root = Path.Combine(Path.GetTempPath(), "PhysioVR-test-" + Guid.NewGuid().ToString("N"));
        control = new SessionControl();
        store = new SessionStore(root);
        runner = new SessionRunner(control, store);
        module = new FakeModule();
        limits = new SessionLimits { MaxSeconds = 10, BoundaryRadiusM = 0.3, StopRating = 7 };
        control.SetTracking(true);
        control.SetPatientStop(true);
        control.SetSetupComplete(true);
    }

    [TearDown]
    public void TearDown()
    {
        runner.Close();
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    SessionPlan Plan() => new SessionPlan
    {
        Patient = new Patient { Id = "P-TESTTEST", Name = "Test Person", DateOfBirth = new DateTime(1980, 1, 1), HeightCm = 170, WeightKg = 70 },
        Module = module,
        ModuleId = "fake",
        ModuleVersion = "1",
        ModuleTitle = "Fake",
        AppVersion = "test",
        Context = new ModuleContext(),
        Limits = limits,
        PainBefore = 2,
        DizzinessBefore = 1,
    };

    void Step(double seconds = 0.1, float x = 0)
    {
        control.Tick(seconds);
        runner.Frame(new FrameInput { DeltaTime = seconds, Head = new Pose(new Vector3(x, 1.2f, 0), Quaternion.identity) }, Plan);
    }

    SessionRecord Saved() => store.For("P-TESTTEST").Single();

    [Test]
    public void RunsOnlyBetweenStartAndStop()
    {
        Step();
        Assert.AreEqual(0, module.Begins);
        control.Start(Actor.Therapist);
        Step();
        control.Pause(Actor.Therapist);
        Step();
        int ticksWhenPaused = module.Ticks;
        Step();
        Assert.AreEqual(ticksWhenPaused, module.Ticks, "no ticks while paused");
        control.Resume(Actor.Therapist);
        Step();
        control.Stop(Actor.Patient);
        Step();

        Assert.AreEqual((1, 1, 1, 1), (module.Begins, module.Pauses, module.Resumes, module.Stops));
        var record = Saved();
        Assert.AreEqual("Stopped by patient", record.StopReason);
        Assert.AreEqual(2, record.PainBefore);
        Assert.AreEqual("ticks", record.Metrics.Single().Key);
    }

    [Test]
    public void TheTimeLimitEndsTheSession()
    {
        limits.MaxSeconds = 0.25;
        control.Start(Actor.Therapist);
        for (int i = 0; i < 6 && control.State == SessionState.Running; i++) Step();
        Assert.AreEqual(SessionState.Stopped, control.State);
        Assert.IsTrue(runner.Saved, "written in the frame in which it ended");
        Assert.AreEqual("Time limit reached", Saved().StopReason);
    }

    [Test]
    public void AFinishedExerciseEndsTheSession()
    {
        control.Start(Actor.Therapist);
        Step();
        module.Done = true;
        Step();
        Step();
        Assert.AreEqual("Exercise complete", Saved().StopReason);
    }

    [Test]
    public void ARatingAtTheLimitStopsTheSession()
    {
        control.Start(Actor.Therapist);
        Step();
        runner.RecordSymptom(3, 6);
        Assert.AreEqual(SessionState.Running, control.State);
        runner.RecordSymptom(7, 0);
        Assert.AreEqual(SessionState.Stopped, control.State);
        Step();
        Assert.IsTrue(runner.SetAfter(4, 2, "rested"));
        Assert.AreEqual(4, Saved().PainAfter);
        Assert.AreEqual("rested", Saved().Notes);
    }

    [Test]
    public void LeavingTheSeatedBoundaryWarnsWithoutStopping()
    {
        control.Start(Actor.Therapist);
        Step(x: 0);
        Step(x: 0.5f);
        Assert.IsTrue(runner.OutOfBounds);
        Assert.AreEqual(SessionState.Running, control.State);
        Step(x: 0.1f);
        Assert.IsFalse(runner.OutOfBounds);
    }

    [Test]
    public void ClosingTheAppSavesTheSession()
    {
        control.Start(Actor.Therapist);
        Step();
        runner.Close();
        Assert.AreEqual("App closed", Saved().StopReason);
        Assert.AreEqual(1, module.Stops);
    }

    [Test]
    public void TheExerciseStartsAfterTheCountdownFromTheAveragePose()
    {
        limits.CountdownSeconds = 2;
        control.Start(Actor.Therapist);
        Step(0.5, x: 0.4f); // still turning round: before the averaging window
        Step(0.5, x: 0.2f);
        Assert.IsTrue(runner.CountingDown);
        Assert.AreEqual(0, module.Begins);
        control.Pause(Actor.Therapist);
        Step();
        control.Resume(Actor.Therapist);
        Step(0.1);
        Assert.AreEqual(2, runner.CountdownLeft, 0.2, "a pause restarts the countdown");
        for (int i = 0; i < 25; i++) Step(0.1, x: 0.1f);
        Assert.AreEqual(1, module.Begins);
        Assert.AreEqual(0.1f, module.Context.Eyes.position.x, 0.001f);
        Assert.Less(runner.ExerciseSeconds, 1, "the countdown is not exercise time");
        Assert.AreEqual(0, module.Pauses);
        control.Stop(Actor.Therapist);
        Step();
        var events = File.ReadAllLines(Path.Combine(store.FolderOf(runner.Record), "events.csv"));
        var started = events.Single(line => line.Contains("exercise_started"));
        Assert.AreEqual(0, double.Parse(started.Split(',')[0], System.Globalization.CultureInfo.InvariantCulture), 0.001,
            "events use the exercise clock, as motion does");
    }

    [Test]
    public void StoppingDuringTheCountdownSavesASessionWithoutResults()
    {
        limits.CountdownSeconds = 3;
        control.Start(Actor.Therapist);
        Step();
        control.Stop(Actor.Patient);
        Step();
        Assert.AreEqual(0, module.Stops);
        Assert.AreEqual(0, Saved().ActiveSeconds);
        Assert.IsEmpty(Saved().Metrics);
        Assert.IsTrue(runner.Saved);
    }

    [Test]
    public void StandingUpLeavesTheBoundaryAlsoWhenPaused()
    {
        control.Start(Actor.Therapist);
        Step();
        control.Pause(Actor.Therapist);
        control.Tick(0.1);
        runner.Frame(new FrameInput { Head = new Pose(new Vector3(0, 1.65f, 0), Quaternion.identity) }, Plan);
        Assert.IsTrue(runner.OutOfBounds);
    }

    [Test]
    public void ResultsSoFarAreOnDiskBeforeTheSessionEnds()
    {
        limits.MaxSeconds = 600;
        control.Start(Actor.Therapist);
        Step();
        Step(11);
        SessionRecord record = null;
        for (int i = 0; i < 200 && (record == null || record.Metrics.Count == 0); i++)
        {
            System.Threading.Thread.Sleep(10);
            record = store.For("P-TESTTEST").SingleOrDefault();
        }
        Assert.IsNotEmpty(record.Metrics);
        Assert.Greater(record.ActiveSeconds, 10);
        StringAssert.StartsWith("Interrupted", record.StopReason);
    }

    [Test]
    public void ARecentredViewPausesTheSession()
    {
        control.Start(Actor.Therapist);
        Step();
        runner.Recentred();
        Assert.AreEqual(SessionState.Paused, control.State);
        Assert.IsNotNull(runner.Error);
    }

    [Test]
    public void RecentringDuringTheCountdownRestartsIt()
    {
        limits.CountdownSeconds = 2;
        control.Start(Actor.Therapist);
        Step(1.5);
        runner.Recentred();
        Assert.AreEqual(SessionState.Running, control.State);
        Assert.AreEqual(2, runner.CountdownLeft, 0.001);
    }

    [Test]
    public void ThePatientHearsTheCountdownPausesAndTheEnd()
    {
        var cues = new List<Cue>();
        runner.Sound = cues.Add;
        limits.CountdownSeconds = 2;
        control.Start(Actor.Therapist);
        for (int i = 0; i < 5; i++) Step(0.5);
        CollectionAssert.AreEqual(new[] { Cue.Tick, Cue.Tick, Cue.Go }, cues);

        cues.Clear();
        control.Pause(Actor.Therapist);
        Step();
        control.Resume(Actor.Therapist);
        Step();
        Step(x: 0.5f);
        Step(x: 0.5f);
        module.Context.Sound(Cue.Success); // what a module asks for is passed on
        module.Done = true;
        Step(x: 0.5f);
        CollectionAssert.AreEqual(new[] { Cue.Paused, Cue.Go, Cue.Warning, Cue.Success, Cue.Done }, cues);
    }

    [Test]
    public void EverySoundIsAShortToneThatDoesNotClick()
    {
        foreach (Cue cue in Enum.GetValues(typeof(Cue)))
        {
            var samples = Sounds.Samples(cue);
            Assert.That(samples.Length, Is.InRange(2000, 48000), cue.ToString());
            Assert.That(samples.Max(s => Math.Abs(s)), Is.InRange(0.2f, 1f), cue.ToString());
            Assert.AreEqual(0, samples[0], 1e-6, cue.ToString());
            Assert.AreEqual(0, samples[samples.Length - 1], 1e-6, cue.ToString());
        }
    }
}
