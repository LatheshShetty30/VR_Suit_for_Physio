using NUnit.Framework;
using PhysioVR.Core;
using UnityEngine.XR;

public class SessionControlTests
{
    static SessionControl Tracked()
    {
        var session = new SessionControl();
        session.SetTracking(true);
        session.SetPatientStop(true);
        session.SetSetupComplete(true);
        return session;
    }

    [Test]
    public void OnlyTherapistCanStart()
    {
        var session = Tracked();
        Assert.IsFalse(session.Start(Actor.Patient));
        Assert.AreEqual(SessionState.Waiting, session.State);
        Assert.IsTrue(session.Start(Actor.Therapist));
        Assert.AreEqual(SessionState.Running, session.State);
    }

    [Test]
    public void CannotStartWithoutTracking()
    {
        var session = new SessionControl();
        Assert.IsFalse(session.Start(Actor.Therapist));
    }

    [Test]
    public void PatientCanStopButNotRestart()
    {
        var session = Tracked();
        session.Start(Actor.Therapist);
        Assert.IsTrue(session.Stop(Actor.Patient));
        Assert.IsFalse(session.Start(Actor.Patient));
        Assert.IsFalse(session.Resume(Actor.Patient));
        Assert.IsFalse(session.Reset(Actor.Patient));
        Assert.AreEqual(SessionState.Stopped, session.State);
    }

    [Test]
    public void TrackingLossPausesUntilTherapistResumes()
    {
        var session = Tracked();
        session.Start(Actor.Therapist);
        session.SetTracking(false);
        Assert.AreEqual(SessionState.Paused, session.State);
        Assert.IsFalse(session.Resume(Actor.Therapist));
        session.SetTracking(true);
        Assert.AreEqual(SessionState.Paused, session.State, "must not resume by itself");
        Assert.IsTrue(session.Resume(Actor.Therapist));
    }

    [Test]
    public void PatientCannotResumeOrPauseAndCanStopWhilePaused()
    {
        var session = Tracked();
        session.Start(Actor.Therapist);
        Assert.IsFalse(session.Pause(Actor.Patient));
        session.Pause(Actor.Therapist);
        Assert.IsFalse(session.Resume(Actor.Patient));
        Assert.AreEqual(SessionState.Paused, session.State);
        session.SetTracking(false);
        Assert.IsTrue(session.Stop(Actor.Patient), "stop must not depend on tracking");
        Assert.IsTrue(session.Reset(Actor.Therapist));
        Assert.AreEqual(SessionState.Waiting, session.State);
    }

    [Test]
    public void NeedsAPatientStopToStartOrContinue()
    {
        var session = new SessionControl();
        session.SetTracking(true);
        Assert.IsFalse(session.Start(Actor.Therapist));
        session.SetPatientStop(true);
        session.SetSetupComplete(true);
        Assert.IsTrue(session.Start(Actor.Therapist));
        session.SetPatientStop(false);
        Assert.AreEqual(SessionState.Paused, session.State);
        Assert.IsFalse(session.Resume(Actor.Therapist));
    }

    [Test]
    public void HeadsetMustBeConnectedFocusedWornAndFullyTracked()
    {
        const InputTrackingState full = InputTrackingState.Position | InputTrackingState.Rotation;
        Assert.IsTrue(Readiness.HeadsetReady(true, true, true, full));
        Assert.IsTrue(Readiness.HeadsetReady(true, true, null, full));
        Assert.IsFalse(Readiness.HeadsetReady(false, true, true, full));
        Assert.IsFalse(Readiness.HeadsetReady(true, false, true, full));
        Assert.IsFalse(Readiness.HeadsetReady(true, true, false, full));
        Assert.IsFalse(Readiness.HeadsetReady(true, true, true, InputTrackingState.Rotation));
    }

    [Test]
    public void NeedsSetupToStartAndLocksTheChoiceWhileInSession()
    {
        var session = Tracked();
        session.SetSetupComplete(false);
        Assert.IsFalse(session.Start(Actor.Therapist));
        session.SetSetupComplete(true);
        Assert.IsTrue(session.CanChooseModule);
        session.Start(Actor.Therapist);
        Assert.IsFalse(session.CanChooseModule);
    }

    [Test]
    public void TimeCountsOnlyWhileRunning()
    {
        var session = Tracked();
        session.Tick(5);
        session.Start(Actor.Therapist);
        session.Tick(2);
        session.Pause(Actor.Therapist);
        session.Tick(10);
        session.Resume(Actor.Therapist);
        session.Tick(1);
        Assert.AreEqual(3, session.ActiveSeconds, 1e-9);
    }

    [Test]
    public void HoldFiresOnceAndRearmsOnRelease()
    {
        var hold = new HoldToConfirm(1);
        Assert.IsFalse(hold.Update(true, 0.6));
        Assert.IsTrue(hold.Update(true, 0.6));
        Assert.IsFalse(hold.Update(true, 5));
        hold.Update(false, 0.1);
        Assert.IsTrue(hold.Update(true, 1));
    }

    [Test]
    public void TheAppCanEndASessionButCannotStartOne()
    {
        var session = Tracked();
        Assert.IsFalse(session.Finish("Time limit reached"));
        Assert.AreEqual(SessionState.Waiting, session.State);
        session.Start(Actor.Therapist);
        Assert.IsTrue(session.Finish("Time limit reached"));
        Assert.AreEqual("Time limit reached", session.LastEvent);
    }
}
