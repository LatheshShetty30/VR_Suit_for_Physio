namespace PhysioVR.Core
{
    public enum SessionState { Waiting, Running, Paused, Stopped }

    public enum Actor { Therapist, Patient }

    /// <summary>
    /// Who may change the session state. Only the therapist starts, resumes or resets.
    /// Anyone may stop. Losing tracking or the patient stop button pauses, and only the therapist can resume.
    /// </summary>
    public sealed class SessionControl
    {
        public SessionState State { get; private set; } = SessionState.Waiting;
        public double ActiveSeconds { get; private set; }
        public string LastEvent { get; private set; } = "Waiting for therapist";
        public bool TrackingOk { get; private set; }

        public bool PatientStopOk { get; private set; }

        /// <summary>Patient, module and ratings are in place.</summary>
        public bool SetupComplete { get; private set; }

        public bool CanStart => State == SessionState.Waiting && TrackingOk && PatientStopOk && SetupComplete;
        public bool CanChooseModule => State == SessionState.Waiting;
        public bool InSession => State == SessionState.Running || State == SessionState.Paused;
        public bool CanResume => State == SessionState.Paused && TrackingOk && PatientStopOk;
        public bool CanPause => State == SessionState.Running;
        public bool CanStop => State == SessionState.Running || State == SessionState.Paused;
        public bool CanReset => State == SessionState.Stopped;

        public bool Start(Actor actor)
        {
            if (actor != Actor.Therapist || !CanStart) return false;
            ActiveSeconds = 0;
            return Move(SessionState.Running, "Started by therapist");
        }

        public bool Pause(Actor actor)
        {
            if (actor != Actor.Therapist || !CanPause) return false;
            return Move(SessionState.Paused, "Paused by therapist");
        }

        public bool Resume(Actor actor)
        {
            if (actor != Actor.Therapist || !CanResume) return false;
            return Move(SessionState.Running, "Resumed by therapist");
        }

        public bool Stop(Actor actor)
        {
            if (!CanStop) return false;
            return Move(SessionState.Stopped, actor == Actor.Patient ? "Stopped by patient" : "Stopped by therapist");
        }

        public bool Reset(Actor actor)
        {
            if (actor != Actor.Therapist || !CanReset) return false;
            ActiveSeconds = 0;
            return Move(SessionState.Waiting, "Waiting for therapist");
        }

        public void SetTracking(bool ok)
        {
            TrackingOk = ok;
            if (!ok && State == SessionState.Running) Move(SessionState.Paused, "Paused: headset tracking lost");
        }

        public void SetPatientStop(bool available)
        {
            PatientStopOk = available;
            if (!available && State == SessionState.Running) Move(SessionState.Paused, "Paused: no controller for the patient to stop with");
        }

        public void SetSetupComplete(bool complete) => SetupComplete = complete;

        /// <summary>The app pauses a session because continuing would give wrong results.</summary>
        public bool Interrupt(string reason) => CanPause && Move(SessionState.Paused, reason);

        /// <summary>The app ends a session itself: time limit, exercise done, rating limit.</summary>
        public bool Finish(string reason) => CanStop && Move(SessionState.Stopped, reason);

        public void Tick(double seconds)
        {
            if (State == SessionState.Running && seconds > 0) ActiveSeconds += seconds;
        }

        bool Move(SessionState next, string reason)
        {
            State = next;
            LastEvent = reason;
            return true;
        }
    }
}
