using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PhysioVR.Contracts;
using PhysioVR.Storage;
using UnityEngine;

namespace PhysioVR.Core
{
    /// <summary>Limits the therapist sets for every module.</summary>
    public struct SessionLimits
    {
        public double MaxSeconds;
        public double BoundaryRadiusM;
        public int StopRating;
        public double CountdownSeconds; // before the exercise, so the patient can face forward
        public double SoundPercent;     // volume of the patient's sounds, 0 = off
    }

    /// <summary>Everything needed to start one session.</summary>
    public sealed class SessionPlan
    {
        public Patient Patient;
        public IModule Module;
        public string ModuleId, ModuleVersion, ModuleTitle, AppVersion;
        public ModuleContext Context; // Eyes is filled in when the countdown ends
        public SessionLimits Limits;
        public int? PainBefore, DizzinessBefore;
    }

    /// <summary>
    /// Follows <see cref="SessionControl"/>: counts down, runs the module while a session is running
    /// and makes sure what happened is written to disk, however the session ends.
    /// </summary>
    public sealed class SessionRunner
    {
        const double AutosaveSeconds = 10;
        const double PoseWindowSeconds = 1; // head poses averaged for the starting pose

        readonly SessionControl control;
        readonly SessionStore store;
        SessionState last = SessionState.Waiting;
        SessionLimits limits;
        SessionWriter writer;
        IModule module;
        ModuleContext context;
        Vector3 seat, positionSum, forwardSum, upSum;
        int poses;
        bool begun;
        int countShown;
        double countdownStart, exerciseStart = double.NaN, nextSave; // NaN until the exercise begins
        Task saving;

        public SessionRunner(SessionControl control, SessionStore store)
        {
            this.control = control;
            this.store = store;
        }

        /// <summary>Plays a sound to the patient: the countdown, pauses, warnings, the end, and whatever a module asks for.</summary>
        public Action<Cue> Sound = cue => { };

        /// <summary>The current or most recent session.</summary>
        public SessionRecord Record { get; private set; }
        /// <summary>The finished session is on disk.</summary>
        public bool Saved { get; private set; }
        public bool OutOfBounds { get; private set; }
        /// <summary>The last thing that went wrong, for the therapist.</summary>
        public string Error { get; private set; }
        public IModule Module => module;
        /// <summary>The session has started but the exercise is still counting down.</summary>
        public bool CountingDown => module != null && !begun;
        public double CountdownLeft => CountingDown ? Math.Max(0, limits.CountdownSeconds - (control.ActiveSeconds - countdownStart)) : 0;
        /// <summary>Running time of the current or last exercise, without the countdown and pauses.</summary>
        public double ExerciseSeconds => Record?.ActiveSeconds ?? 0;

        public void Frame(FrameInput input, Func<SessionPlan> plan)
        {
            var state = control.State;
            if (state != last)
            {
                bool wasActive = last == SessionState.Running || last == SessionState.Paused;
                last = state;
                if (control.InSession && !wasActive)
                {
                    // Start and a tracking loss can both happen between two frames.
                    Begin(plan());
                    if (state == SessionState.Paused) Pause();
                }
                else if (state == SessionState.Running) Resume();
                else if (state == SessionState.Paused) Pause();
                else if (wasActive) End();
            }
            if (control.State == SessionState.Running && module != null) Run(input);
            // A session that ended itself just now is written now, not a frame later.
            if (control.State == SessionState.Stopped && (last == SessionState.Running || last == SessionState.Paused))
            {
                last = control.State;
                End();
            }
            CheckBoundary(input);
        }

        void Begin(SessionPlan plan)
        {
            Error = null;
            OutOfBounds = false;
            Saved = false;
            Record = null;
            module = null;
            begun = false;
            exerciseStart = double.NaN;
            if (plan == null || plan.Patient == null || plan.Module == null)
            {
                Fail("Nothing to run", "patient or module missing");
                return;
            }
            limits = plan.Limits;
            context = plan.Context;

            var record = new SessionRecord
            {
                PatientId = plan.Patient.Id,
                StartedLocal = DateTime.Now,
                ModuleId = plan.ModuleId,
                ModuleVersion = plan.ModuleVersion,
                ModuleTitle = plan.ModuleTitle,
                AppVersion = plan.AppVersion,
                AgeYears = plan.Patient.AgeAt(DateTime.Today),
                HeightCm = plan.Patient.HeightCm,
                WeightKg = plan.Patient.WeightKg,
                AffectedSide = context.AffectedSide.ToString(),
                Parameters = Parameters(context),
                Calibration = context.Calibration,
                PainBefore = plan.PainBefore,
                DizzinessBefore = plan.DizzinessBefore,
                StopReason = "Interrupted: the app did not close normally", // replaced when the session ends
            };
            try
            {
                writer = store.Begin(record);
            }
            catch (Exception e)
            {
                Fail("Could not save the session", e.Message);
                return;
            }
            Record = record;
            context.LogEvent = Log;
            context.Sound = cue => Sound(cue);
            module = plan.Module;
            RestartCountdown();
        }

        static Dictionary<string, double> Parameters(ModuleContext context)
        {
            var copy = new Dictionary<string, double>();
            if (context.Parameters != null)
                foreach (var pair in context.Parameters) copy[pair.Key] = pair.Value;
            return copy;
        }

        void RestartCountdown()
        {
            countdownStart = control.ActiveSeconds;
            countShown = 0;
            positionSum = forwardSum = upSum = Vector3.zero;
            poses = 0;
        }

        void Run(FrameInput input)
        {
            if (!begun)
            {
                CountDown(input);
                return;
            }
            double seconds = control.ActiveSeconds - exerciseStart;
            input.Time = seconds;
            Record.ActiveSeconds = seconds;
            if (!Tick(input)) return;
            Write(() => writer.Sample(input));

            if (limits.MaxSeconds > 0 && seconds >= limits.MaxSeconds) control.Finish("Time limit reached");
            else if (module.IsComplete) control.Finish("Exercise complete");
            else if (seconds >= nextSave)
            {
                nextSave += AutosaveSeconds;
                SaveProgress();
            }
        }

        // The starting pose is the average over the end of the countdown, not one unannounced frame.
        void CountDown(FrameInput input)
        {
            double elapsed = control.ActiveSeconds - countdownStart;
            if (elapsed >= limits.CountdownSeconds - PoseWindowSeconds)
            {
                positionSum += input.Head.position;
                forwardSum += input.Head.rotation * Vector3.forward;
                upSum += input.Head.rotation * Vector3.up;
                poses++;
            }
            if (elapsed < limits.CountdownSeconds)
            {
                int left = (int)Math.Ceiling(limits.CountdownSeconds - elapsed);
                if (left != countShown) Sound(Cue.Tick);
                countShown = left;
                return;
            }

            var eyes = new Pose(positionSum / poses, Quaternion.LookRotation(forwardSum, upSum));
            seat = eyes.position;
            context.Eyes = eyes;
            exerciseStart = control.ActiveSeconds;
            Log("exercise_started", limits.CountdownSeconds);
            Sound(Cue.Go);
            try
            {
                module.Begin(context);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Fail("Module error", e.Message);
                return;
            }
            begun = true;
            nextSave = AutosaveSeconds;
            // The module's first look at the head is the averaged pose, which is its neutral.
            input.Head = eyes;
            input.Time = 0;
            input.DeltaTime = 0;
            Tick(input);
        }

        bool Tick(FrameInput input)
        {
            try
            {
                module.Tick(input);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Fail("Module error", e.Message);
                return false;
            }
        }

        // Sideways, forward or up: standing up must be noticed too, and while paused.
        void CheckBoundary(FrameInput input)
        {
            if (!begun || !control.InSession || !control.TrackingOk) return;
            double distance = Vector3.Distance(input.Head.position, seat);
            bool outside = limits.BoundaryRadiusM > 0 && distance > limits.BoundaryRadiusM;
            if (outside && !OutOfBounds)
            {
                Sound(Cue.Warning);
                Log("left_boundary", distance);
            }
            OutOfBounds = outside;
        }

        void Pause()
        {
            if (module == null) return;
            if (begun)
            {
                module.Pause();
                ShowExercise(false);
            }
            Sound(Cue.Paused);
            Log(control.LastEvent, 0);
        }

        // The pause message is straight ahead: exercise objects nearer than it would hide it.
        void ShowExercise(bool show)
        {
            var content = (module as ModuleBehaviour)?.Content;
            if (content != null) content.gameObject.SetActive(show);
        }

        void Resume()
        {
            if (module == null) return;
            if (begun)
            {
                ShowExercise(true);
                module.Resume();
                Sound(Cue.Go); // the patient may not see that the pause is over
            }
            else RestartCountdown();
            Log(control.LastEvent, 0);
        }

        void End()
        {
            OutOfBounds = false;
            var finished = module;
            bool ran = begun;
            module = null;
            begun = false;
            if (Record == null) return;

            if (finished != null && ran)
            {
                try
                {
                    finished.Stop();
                    Record.Metrics = new List<Metric>(finished.Metrics());
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    Error = "Results could not be read: " + e.Message;
                }
            }
            Record.StopReason = control.State == SessionState.Stopped ? control.LastEvent : "Stopped";
            bool completed = Record.StopReason == "Exercise complete" || Record.StopReason == "Time limit reached";
            Sound(completed ? Cue.Done : Cue.Paused);
            Log(Record.StopReason, 0);
            Write(() => writer.Dispose());
            writer = null;
            WaitForSaving();
            Saved = Save();
        }

        /// <summary>A rating given during the session. At the therapist's limit the session ends.</summary>
        public void RecordSymptom(int pain, int dizziness)
        {
            if (!control.InSession || Record == null) return;
            Log("pain", pain);
            Log("dizziness", dizziness);
            if (limits.StopRating > 0 && Math.Max(pain, dizziness) >= limits.StopRating)
                control.Finish("Stopped: symptom rating reached the limit");
        }

        /// <summary>The headset moved its idea of where the patient is, so positions no longer match.</summary>
        public void Recentred()
        {
            if (!control.InSession || module == null) return;
            if (!begun)
            {
                // Poses from before and after must not be averaged together.
                Log("view_recentred", 0);
                RestartCountdown();
                return;
            }
            Log("view_recentred", 0);
            Error = "The headset view was recentred. Positions are now shifted: stop and start a new session.";
            control.Interrupt("Paused: the headset view was recentred");
        }

        /// <summary>Ratings and notes after the session has ended.</summary>
        public bool SetAfter(int? pain, int? dizziness, string notes)
        {
            if (Record == null || control.InSession) return false;
            Record.PainAfter = pain;
            Record.DizzinessAfter = dizziness;
            Record.Notes = notes;
            return Saved = Save();
        }

        /// <summary>The app is closing.</summary>
        public void Close()
        {
            // The session may already be stopped with its results not yet written.
            if (last != SessionState.Running && last != SessionState.Paused) return;
            if (control.InSession) control.Finish("App closed");
            last = control.State;
            End();
        }

        // Results so far, written in the background so a crash loses little and no frame is delayed.
        void SaveProgress()
        {
            if (saving != null && !saving.IsCompleted) return;
            WaitForSaving();
            var copy = Record.Snapshot();
            try
            {
                copy.Metrics = new List<Metric>(module.Metrics());
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return;
            }
            saving = Task.Run(() => store.Save(copy));
        }

        void WaitForSaving()
        {
            try
            {
                saving?.Wait();
            }
            catch (AggregateException e)
            {
                Debug.LogException(e);
                Error = "Could not save the session: " + e.InnerException?.Message;
            }
            saving = null;
        }

        // The same clock as motion.csv: seconds of exercise. Anything during the countdown is at 0.
        void Log(string name, double value) =>
            Write(() => writer.Event(double.IsNaN(exerciseStart) ? 0 : control.ActiveSeconds - exerciseStart, name, value));

        void Write(Action action)
        {
            if (writer == null) return;
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Error = "Could not write session data: " + e.Message;
            }
        }

        bool Save()
        {
            try
            {
                store.Save(Record);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Error = "Could not save the session: " + e.Message;
                return false;
            }
        }

        void Fail(string reason, string detail)
        {
            Error = reason + ": " + detail;
            control.Finish(reason + ": session stopped");
        }
    }
}
