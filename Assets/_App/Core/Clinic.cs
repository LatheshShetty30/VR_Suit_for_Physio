using System;
using System.Collections.Generic;
using System.Globalization;
using PhysioVR.Contracts;
using PhysioVR.Storage;

namespace PhysioVR.Core
{
    public sealed class PatientForm
    {
        public string Name = "", DateOfBirth = "", Height = "", Weight = "";
        public bool Consent;
        public Side? AffectedSide; // no default: the therapist must choose
    }

    /// <summary>What the therapist has chosen for the next session, and the rules for starting it.</summary>
    public sealed class Clinic
    {
        public static readonly ParameterSpec SessionMinutes =
            new ParameterSpec("sessionMinutes", "Maximum session length", "min", 10, 1, 60);
        public static readonly ParameterSpec BoundaryCm =
            new ParameterSpec("boundaryRadiusCm", "Seated boundary radius", "cm", 35, 10, 100);
        public static readonly ParameterSpec StopRating =
            new ParameterSpec("stopRating", "Stop if pain or dizziness reaches", "0-10", 7, 1, 10);
        public static readonly ParameterSpec Countdown =
            new ParameterSpec("countdownSeconds", "Get-ready countdown", "s", 3, 2, 15);
        public static readonly ParameterSpec SoundVolume =
            new ParameterSpec("soundPercent", "Patient sound volume (0 = off)", "%", 70, 0, 100);
        public static readonly ParameterSpec[] CoreSpecs = { SessionMinutes, BoundaryCm, StopRating, Countdown, SoundVolume };

        /// <summary>Meta's minimum age for using the headset.</summary>
        public const int MinimumAge = 10;

        // Limits belong to the patient; the other values to the patient and one exercise.
        readonly Dictionary<string, double> limits = new Dictionary<string, double>();
        readonly Dictionary<string, double> values = new Dictionary<string, double>();
        string moduleId;

        public Clinic(string dataRoot)
        {
            DataRoot = dataRoot;
            Store = new SessionStore(dataRoot);
        }

        public string DataRoot { get; }
        public SessionStore Store { get; }
        public PatientRegistry Registry { get; private set; }
        public Patient Patient { get; private set; }
        public Calibration Calibration { get; private set; } = new Calibration();
        public IReadOnlyList<ParameterSpec> ModuleSpecs { get; private set; } = new ParameterSpec[0];
        public string ModuleId => moduleId;
        public int? PainBefore, DizzinessBefore;

        /// <summary>The last <see cref="SavePatient"/> asked whether it really should.</summary>
        public bool NeedsConfirmation { get; private set; }

        /// <summary>Counts up whenever the choices change, so the screen knows to redraw.</summary>
        public int Revision { get; private set; }

        public bool HasRegistry => PatientRegistry.Exists(DataRoot);
        /// <summary>Something about the records the therapist must check, or null.</summary>
        public string Warning => Registry != null && Registry.OpenedFromPreviousCopy
            ? "OLD PATIENT FILE OPENED: the last change is lost. Check the newest patient and research consent." : null;
        public bool TooYoung => Patient != null && Patient.AgeAt(DateTime.Today) < MinimumAge;

        /// <summary>Opens the records, or creates them on first use. Returns an error message or null.</summary>
        public string Unlock(string passphrase, string repeat)
        {
            try
            {
                if (HasRegistry) Registry = PatientRegistry.Open(DataRoot, passphrase);
                else
                {
                    if ((passphrase ?? "").Length < 8) return "Use at least 8 characters.";
                    if (passphrase != repeat) return "The two passphrases are different.";
                    Registry = PatientRegistry.Create(DataRoot, passphrase);
                }
            }
            catch (WrongPassphraseException)
            {
                return "Wrong passphrase, or the records file is damaged.";
            }
            catch (Exception e)
            {
                return "Could not open the records: " + e.Message;
            }
            Revision++;
            return null;
        }

        public void Select(Patient patient)
        {
            Patient = patient;
            PainBefore = DizzinessBefore = null;
            Calibration = patient == null ? new Calibration() : FromValues(Load("calibration-" + patient.Id));
            limits.Clear();
            if (patient != null)
                foreach (var pair in Load("limits-" + patient.Id)) limits[pair.Key] = pair.Value;
            LoadParameters();
            Revision++;
        }

        public static string Validate(PatientForm form, DateTime today, out DateTime born, out double height, out double weight)
        {
            born = default;
            height = weight = 0;
            if (string.IsNullOrWhiteSpace(form.Name)) return "Enter a name.";
            if (!DateTime.TryParseExact(form.DateOfBirth.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out born)
                || born > today || born.Year < today.Year - 120) return "Date of birth must be YYYY-MM-DD.";
            if (!TryNumber(form.Height, out height) || height < 50 || height > 250) return "Height must be 50 to 250 cm.";
            if (!TryNumber(form.Weight, out weight) || weight < 10 || weight > 300) return "Weight must be 10 to 300 kg.";
            if (form.AffectedSide == null) return "Choose the affected side.";
            return null;
        }

        /// <summary>Accepts a decimal point or a decimal comma.</summary>
        public static bool TryNumber(string text, out double number) =>
            double.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            && !double.IsNaN(number) && !double.IsInfinity(number);

        /// <summary>
        /// Adds a new patient, or updates <paramref name="existing"/>. Returns an error or null. A possible
        /// duplicate or a rename is refused until it is asked again with <paramref name="confirmed"/>.
        /// </summary>
        public string SavePatient(PatientForm form, Patient existing, bool confirmed)
        {
            NeedsConfirmation = false;
            if (Registry == null) return "Unlock the records first.";
            var error = Validate(form, DateTime.Today, out var born, out double height, out double weight);
            if (error != null) return error;
            var name = form.Name.Trim();
            try
            {
                if (existing == null)
                {
                    if (!confirmed && Registry.Match(name, born).Count > 0)
                    {
                        NeedsConfirmation = true;
                        return ConfirmDuplicate;
                    }
                    Select(Registry.Add(name, born, height, weight, form.Consent, form.AffectedSide.Value));
                    return null;
                }
                if (!confirmed && (name != existing.Name || born != existing.DateOfBirth))
                {
                    NeedsConfirmation = true;
                    int sessions = Store.For(existing.Id).Count;
                    return $"This renames {existing.Name} ({sessions} earlier session(s)). Press Save again only to correct " +
                           "a mistake. For another person, press New patient (clear).";
                }
                Change(existing, changed =>
                {
                    changed.Name = name;
                    changed.DateOfBirth = born;
                    changed.HeightCm = height;
                    changed.WeightKg = weight;
                    changed.ResearchConsent = form.Consent;
                    changed.AffectedSide = form.AffectedSide.Value;
                });
            }
            catch (Exception e)
            {
                return "Could not save: " + e.Message;
            }
            return null;
        }

        const string ConfirmDuplicate =
            "Someone with this name and date of birth is already listed. Press Add again only if this is a different person.";

        /// <summary>Saves the side or consent of the selected patient at once, so the screen never differs from the record.</summary>
        public string SaveChoices(Side side, bool consent)
        {
            if (Patient == null) return "Choose a patient first.";
            bool sideChanged = side != Patient.AffectedSide;
            try
            {
                Change(Patient, changed =>
                {
                    changed.AffectedSide = side;
                    changed.ResearchConsent = consent;
                });
            }
            catch (Exception e)
            {
                return "Could not save: " + e.Message;
            }
            return sideChanged ? "Saved. Affected side changed: capture arm length and reach height again." : "Saved.";
        }

        // A new object, so that a failed save leaves the selected patient unchanged.
        void Change(Patient existing, Action<Patient> edit)
        {
            var changed = new Patient
            {
                Id = existing.Id,
                CreatedUtc = existing.CreatedUtc,
                Name = existing.Name,
                DateOfBirth = existing.DateOfBirth,
                HeightCm = existing.HeightCm,
                WeightKg = existing.WeightKg,
                ResearchConsent = existing.ResearchConsent,
                AffectedSide = existing.AffectedSide,
            };
            edit(changed);
            Registry.Update(changed);
            Patient = changed;
            // These two were measured with the other arm.
            if (changed.AffectedSide != existing.AffectedSide)
            {
                Calibration.ArmLengthM = 0;
                Calibration.ComfortReachHeightM = 0;
                Calibration.ReachEyeHeightM = 0;
                SaveCalibration();
            }
            Revision++;
        }

        public void UseModule(string id, IReadOnlyList<ParameterSpec> specs)
        {
            moduleId = id;
            ModuleSpecs = specs ?? new ParameterSpec[0];
            LoadParameters();
            Revision++;
        }

        public double Value(ParameterSpec spec) =>
            Holding(spec).TryGetValue(spec.Key, out double value) ? spec.Clamp(value) : spec.Default;

        public void SetParameter(ParameterSpec spec, double value)
        {
            var holding = Holding(spec);
            holding[spec.Key] = spec.Clamp(value);
            if (Patient == null) return;
            if (holding == limits) Save("limits-" + Patient.Id, limits);
            else if (moduleId != null) Save(moduleId + "-" + Patient.Id, values);
        }

        Dictionary<string, double> Holding(ParameterSpec spec) => Array.IndexOf(CoreSpecs, spec) >= 0 ? limits : values;

        public Dictionary<string, double> ModuleParameters()
        {
            var result = new Dictionary<string, double>();
            foreach (var spec in ModuleSpecs) result[spec.Key] = Value(spec);
            return result;
        }

        /// <summary>Module values plus the core limits, as stored with a session.</summary>
        public Dictionary<string, double> AllParameters()
        {
            var result = ModuleParameters();
            foreach (var spec in CoreSpecs) result[spec.Key] = Value(spec);
            return result;
        }

        public SessionLimits Limits => new SessionLimits
        {
            MaxSeconds = Value(SessionMinutes) * 60,
            BoundaryRadiusM = Value(BoundaryCm) / 100,
            StopRating = (int)Math.Round(Value(StopRating)),
            CountdownSeconds = Value(Countdown),
            SoundPercent = Value(SoundVolume),
        };

        public void SaveCalibration()
        {
            if (Patient != null) Save("calibration-" + Patient.Id, ToValues(Calibration));
            Revision++;
        }

        /// <summary>What still stops the therapist from starting, or null when ready.</summary>
        public string Missing(bool moduleReady)
        {
            if (Registry == null) return "Unlock the patient records";
            if (Patient == null) return "Choose a patient";
            if (TooYoung) return $"Patient is under {MinimumAge}: the headset must not be used";
            if (!moduleReady || moduleId == null) return "Choose an exercise";
            if (PainBefore == null || DizzinessBefore == null) return "Enter pain and dizziness before the session";
            return null;
        }

        void LoadParameters()
        {
            values.Clear();
            if (Patient == null || moduleId == null) return;
            foreach (var pair in Load(moduleId + "-" + Patient.Id)) values[pair.Key] = pair.Value;
        }

        Dictionary<string, double> Load(string name)
        {
            try { return Settings.Load(DataRoot, name); }
            catch (Exception) { return new Dictionary<string, double>(); }
        }

        void Save(string name, IDictionary<string, double> data)
        {
            try { Settings.Save(DataRoot, name, data); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }

        static Dictionary<string, double> ToValues(Calibration c) => new Dictionary<string, double>
        {
            { "eyeHeight", c.EyeHeightM }, { "armLength", c.ArmLengthM }, { "reachHeight", c.ComfortReachHeightM },
            { "reachEyeHeight", c.ReachEyeHeightM },
            { "yawLeft", c.ComfortYawLeftDeg }, { "yawRight", c.ComfortYawRightDeg },
            { "pitchUp", c.ComfortPitchUpDeg }, { "pitchDown", c.ComfortPitchDownDeg },
        };

        static Calibration FromValues(IDictionary<string, double> v)
        {
            double Get(string key) => v.TryGetValue(key, out double value) ? value : 0;
            return new Calibration
            {
                EyeHeightM = Get("eyeHeight"), ArmLengthM = Get("armLength"), ComfortReachHeightM = Get("reachHeight"),
                ReachEyeHeightM = Get("reachEyeHeight"),
                ComfortYawLeftDeg = Get("yawLeft"), ComfortYawRightDeg = Get("yawRight"),
                ComfortPitchUpDeg = Get("pitchUp"), ComfortPitchDownDeg = Get("pitchDown"),
            };
        }

        public Calibration CalibrationCopy() => FromValues(ToValues(Calibration));
    }
}
