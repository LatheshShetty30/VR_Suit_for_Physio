using System;
using System.Collections.Generic;
using PhysioVR.Contracts;

namespace PhysioVR.Storage
{
    /// <summary>Identifying details. Stored only in the encrypted registry.</summary>
    [Serializable]
    public sealed class Patient
    {
        public string Id;            // random, contains nothing about the person
        public string Name;
        public DateTime DateOfBirth; // date only
        public double HeightCm, WeightKg;
        public bool ResearchConsent;
        public Side AffectedSide;
        public DateTime CreatedUtc;

        public int AgeAt(DateTime date)
        {
            int age = date.Year - DateOfBirth.Year;
            if (date.Month < DateOfBirth.Month || (date.Month == DateOfBirth.Month && date.Day < DateOfBirth.Day)) age--;
            return age;
        }
    }

    /// <summary>One session. Holds the patient ID, never the name or date of birth.</summary>
    [Serializable]
    public sealed class SessionRecord
    {
        public string PatientId;
        public string SessionId;       // set by SessionStore.Begin
        public DateTime StartedLocal;
        public string ModuleId, ModuleVersion, ModuleTitle, AppVersion;
        public int AgeYears;
        public double HeightCm, WeightKg;
        public string AffectedSide;
        public Dictionary<string, double> Parameters = new Dictionary<string, double>();
        public Calibration Calibration = new Calibration();
        public int? PainBefore, DizzinessBefore, PainAfter, DizzinessAfter; // 0..10
        public double ActiveSeconds;
        public string StopReason;
        public List<Metric> Metrics = new List<Metric>();
        public string Notes;

        /// <summary>A copy that can be changed and saved without touching this one's simple values.</summary>
        public SessionRecord Snapshot() => (SessionRecord)MemberwiseClone();
    }
}
