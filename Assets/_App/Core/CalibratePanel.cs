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
            if (Station.Neck.Active)
            {
                var capture = Station.Neck;
                bool small = Math.Min(Math.Min(capture.Left, capture.Right), Math.Min(capture.Up, capture.Down)) < 5;
                capture.Finish(Clinic.Calibration);
                Clinic.SaveCalibration();
                message.text = small
                    ? "Saved, but one direction is under 5 degrees. Targets will be limited to it: repeat the capture if that is wrong."
                    : "Neck range saved.";
            }
            else if (!Station.Session.TrackingOk) message.text = "The headset is not ready: is the patient wearing it?";
            else
            {
                Station.Neck.Start(Station.Frame.Head, Clinic.Patient.Id);
                message.text = "Turn left and right, then look up and down, only as far as is comfortable. Then press Finish.";
            }
            Ui.Caption(neck, Station.Neck.Active ? "Finish neck capture" : "Start neck capture");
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
            if (capture.Active)
                message.text = $"Capturing. Left {capture.Left:0}, right {capture.Right:0}, up {capture.Up:0}, down {capture.Down:0} degrees. Press Finish when done.";
        }
    }
}
