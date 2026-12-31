using System;
using System.Collections.Generic;
using PhysioVR.Contracts;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    sealed class CalibratePanel : Panel
    {
        sealed class Row
        {
            public InputField Field;
            public Button Capture;
            public Func<Calibration, double> Get;
            public Action<Calibration, double> Set;
            public double Min, Max;
        }

        public override string Title => "Calibrate";

        readonly List<Row> rows = new List<Row>();
        Text message;
        bool capturing;
        Button neck;

        public override void Build()
        {
            Ui.Label(Root, 0, 0, 740, 52,
                "Seat the patient upright, looking ahead, wearing the headset. Values are kept per patient.\n" +
                "0 means not captured: no limit is applied from it.", 17);

            var eyes = Add(60, "Seated eye height (m)", 0.3, 2, c => c.EyeHeightM, (c, v) => c.EyeHeightM = v);
            var arm = Add(110, "Arm length (m): affected arm straight ahead", 0.3, 1, c => c.ArmLengthM, (c, v) => c.ArmLengthM = v);
            var reach = Add(160, "Comfortable reach height (m): affected hand up", 0.3, 2.5,
                c => c.ComfortReachHeightM, (c, v) =>
                {
                    c.ComfortReachHeightM = v;
                    c.ReachEyeHeightM = c.EyeHeightM; // a typed value goes with the eye height on file
                });
            AddCapture(eyes, 60, false, Calibrator.SeatedEyeHeight);
            AddCapture(arm, 110, true, f => Calibrator.ArmLength(f, Clinic.Patient.AffectedSide));
            AddCapture(reach, 160, true, f => Calibrator.HandHeight(f, Clinic.Patient.AffectedSide), true);

            Ui.Label(Root, 0, 222, 740, 26, "Comfortable neck range (degrees)", 18);
            Add(254, "Turn left", 1, 90, c => c.ComfortYawLeftDeg, (c, v) => c.ComfortYawLeftDeg = v);
            Add(296, "Turn right", 1, 90, c => c.ComfortYawRightDeg, (c, v) => c.ComfortYawRightDeg = v);
            Add(338, "Look up", 1, 90, c => c.ComfortPitchUpDeg, (c, v) => c.ComfortPitchUpDeg = v);
            Add(380, "Look down", 1, 90, c => c.ComfortPitchDownDeg, (c, v) => c.ComfortPitchDownDeg = v);
            neck = Ui.Button(Root, 410, 428, 260, 44, "Start neck capture", Ui.Blue, ToggleNeck);
            Ui.Button(Root, 0, 428, 260, 44, "Play test sound", Ui.Grey, () =>
            {
                Station.Sound(Cue.Success);
                message.text = "Test sound played. Ask the patient whether they heard it.";
            });
            message = Ui.Label(Root, 0, 488, 740, 100, "", 17);
        }

        Row Add(float y, string label, double min, double max, Func<Calibration, double> get, Action<Calibration, double> set)
        {
            var row = new Row { Get = get, Set = set, Min = min, Max = max };
            Ui.Label(Root, 0, y + 7, 400, 28, label, 17);
            row.Field = Ui.Field(Root, 410, y, 100, 34, InputField.ContentType.Standard, 8);
            row.Field.onEndEdit.AddListener(text =>
            {
                if (Usable && Clinic.TryNumber(text, out double value))
                {
                    if (value == 0 || InRange(row, value)) Store(row, value);
                    else message.text = $"Not saved. Enter 0 (not captured) or {Number(row.Min)} to {Number(row.Max)}.";
                }
                row.Field.text = Number(row.Get(Clinic.Calibration));
            });
            rows.Add(row);
            return row;
        }

        static bool InRange(Row row, double value) => value >= row.Min && value <= row.Max;

        void Store(Row row, double value)
        {
            row.Set(Clinic.Calibration, value);
            Clinic.SaveCalibration();
        }

        void AddCapture(Row row, float y, bool needsHand, Func<FrameInput, double> measure, bool pairsWithEyes = false)
        {
            row.Capture = Ui.Button(Root, 525, y, 145, 34, "Capture", Ui.Grey, () =>
            {
                if (!Usable) return;
                if (!Station.Session.TrackingOk) message.text = "The headset is not ready: is the patient wearing it?";
                else if (needsHand && !Station.Frame.Hand(Clinic.Patient.AffectedSide).Tracked)
                    message.text = $"The {Clinic.Patient.AffectedSide.ToString().ToLowerInvariant()} controller is not tracked.";
                else
                {
                    double value = Math.Round(measure(Station.Frame), 2);
                    if (!InRange(row, value)) message.text = $"Captured {Number(value)} m, which is not plausible. Check and try again.";
                    else
                    {
                        Store(row, value);
                        // The limit is a height below the eyes, so both must come from the same sitting.
                        if (pairsWithEyes)
                        {
                            Clinic.Calibration.ReachEyeHeightM = Math.Round(Station.Frame.Head.position.y, 2);
                            Clinic.SaveCalibration();
                        }
                        message.text = "Captured.";
                    }
                }
            }, 16);
        }

        bool Usable => Clinic.Patient != null && !Locked && !Clinic.TooYoung;

        void ToggleNeck()
        {
            if (!Usable) return;
            var capture = Station.Neck;
            if (capture.Active)
            {
                bool small = Math.Min(Math.Min(capture.Left, capture.Right), Math.Min(capture.Up, capture.Down)) < 5;
                capturing = false;
                if (!capture.Finish(Clinic.Calibration)) message.text = "Cancelled during the countdown. Nothing was changed.";
                else
                {
                    Clinic.SaveCalibration();
                    var c = Clinic.Calibration;
                    message.text = $"Saved: left {c.ComfortYawLeftDeg:0}, right {c.ComfortYawRightDeg:0}, up {c.ComfortPitchUpDeg:0}, " +
                                   $"down {c.ComfortPitchDownDeg:0} degrees. Targets will not go further than this." +
                                   (small ? "\nOne is under 5 degrees: repeat the capture if that is wrong." : "");
                }
            }
            else if (!Station.Session.TrackingOk) message.text = "The headset is not ready: is the patient wearing it?";
            else
            {
                capture.Start(Clinic.Limits.CountdownSeconds, Clinic.Patient.Id);
                capturing = true;
            }
            var saved = message.text;
            Redraw();
            message.text = capture.Active ? "Get ready: the patient sits tall and faces forward." : saved;
        }

        public override void Redraw()
        {
            bool usable = Usable;
            if (!usable) Station.Neck.Cancel();
            foreach (var row in rows)
            {
                row.Field.text = Number(row.Get(Clinic.Calibration));
                row.Field.interactable = usable;
                if (row.Capture != null) row.Capture.interactable = usable;
            }
            neck.interactable = usable;
            Ui.Caption(neck, Station.Neck.Active ? "Finish neck capture" : "Start neck capture");
            if (Clinic.Patient == null) message.text = "Choose a patient first.";
            else if (Clinic.TooYoung) message.text = $"Under {Clinic.MinimumAge}: the headset must not be used. Calibration is off.";
        }

        public override void Tick()
        {
            var capture = Station.Neck;
            if (!capture.Active)
            {
                if (!capturing) return;
                // Something else ended it: the view was recentred, or the patient or session changed.
                capturing = false;
                message.text = "Neck capture cancelled. Nothing was changed.";
                Ui.Caption(neck, "Start neck capture");
                return;
            }
            message.text = capture.CountingDown
                ? $"Get ready: the patient sits tall and faces forward. Starting in {Math.Ceiling(capture.CountdownLeft):0}"
                : $"Turn, then look up and down, only as far as is comfortable. Left {capture.Left:0}, right {capture.Right:0}, " +
                  $"up {capture.Up:0}, down {capture.Down:0} degrees. Press Finish when done.";
        }
    }
}
