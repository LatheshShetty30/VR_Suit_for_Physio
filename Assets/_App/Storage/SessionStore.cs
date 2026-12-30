using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PhysioVR.Contracts;

namespace PhysioVR.Storage
{
    /// <summary>Session folders: sessions/patientId/sessionId/ with session.json, motion.csv and events.csv.</summary>
    public sealed class SessionStore
    {
        const string IdFormat = "yyyyMMdd-HHmmss";
        const string LocalTime = "yyyy-MM-ddTHH:mm:ss.FFF"; // clinic wall-clock time, no time zone

        readonly string sessions;

        public SessionStore(string dataRoot) => sessions = Path.Combine(dataRoot, "sessions");

        public SessionWriter Begin(SessionRecord record)
        {
            if (record.StartedLocal == default) record.StartedLocal = DateTime.Now;
            string patientFolder = Path.Combine(sessions, Files.PatientId(record.PatientId));

            // Two sessions in one second: the later one takes the next free second, so the format stays the same.
            DateTime time = record.StartedLocal;
            string id;
            while (Directory.Exists(Path.Combine(patientFolder, id = time.ToString(IdFormat, CultureInfo.InvariantCulture))))
                time = time.AddSeconds(1);

            record.SessionId = id;
            Save(record);
            return new SessionWriter(FolderOf(record));
        }

        public void Save(SessionRecord record) =>
            Files.WriteAtomic(Path.Combine(FolderOf(record), "session.json"), Files.Utf8.GetBytes(Files.ToJson(record, LocalTime)));

        public string FolderOf(SessionRecord record) =>
            Path.Combine(sessions, Files.PatientId(record.PatientId), Files.SessionId(record.SessionId));

        public IReadOnlyList<SessionRecord> For(string patientId) => InOrder(Read(Files.PatientId(patientId)));

        public IReadOnlyList<SessionRecord> All()
        {
            if (!Directory.Exists(sessions)) return new List<SessionRecord>();
            return InOrder(Directory.GetDirectories(sessions).SelectMany(folder => Read(Path.GetFileName(folder))));
        }

        static List<SessionRecord> InOrder(IEnumerable<SessionRecord> records) =>
            records.OrderBy(r => r.StartedLocal).ThenBy(r => r.SessionId, StringComparer.Ordinal).ToList();

        IEnumerable<SessionRecord> Read(string patientId)
        {
            string folder = Path.Combine(sessions, patientId);
            if (!Directory.Exists(folder)) yield break;
            foreach (string session in Directory.GetDirectories(folder))
            {
                SessionRecord record = null;
                try
                {
                    record = Files.FromJson<SessionRecord>(File.ReadAllText(Path.Combine(session, "session.json")));
                    // A record filed under another patient or session is not trusted.
                    if (Files.PatientId(record.PatientId) != patientId || Files.SessionId(record.SessionId) != Path.GetFileName(session)) record = null;
                }
                catch (Exception)
                {
                    // One damaged file must not hide the patient's other sessions.
                    record = null;
                }
                if (record == null) continue;
                record.Parameters = record.Parameters ?? new Dictionary<string, double>();
                record.Calibration = record.Calibration ?? new Calibration();
                record.Metrics = record.Metrics ?? new List<Metric>();
                yield return record;
            }
        }
    }
}
