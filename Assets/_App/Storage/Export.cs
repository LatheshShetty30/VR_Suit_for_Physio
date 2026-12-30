using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PhysioVR.Contracts;

namespace PhysioVR.Storage
{
    /// <summary>CSV text with one row per value. Columns are described in docs/data.md.</summary>
    public static class Export
    {
        const string ClinicalColumns =
            "patient_id,session_id,started,module_id,module_version,age_years,height_cm,weight_kg,affected_side," +
            "active_seconds,stop_reason,pain_before,pain_after,dizziness_before,dizziness_after," +
            "metric_key,metric_label,value,unit,notes";

        const string ResearchColumns =
            "research_id,age_years,height_cm,weight_kg,affected_side,session_number,days_since_first_session," +
            "module_id,module_version,active_seconds,pain_before,pain_after,dizziness_before,dizziness_after,interrupted," +
            "metric_key,value,unit";

        public static string ClinicalCsv(IEnumerable<SessionRecord> sessions)
        {
            var csv = new StringBuilder();
            Row(csv, ClinicalColumns);
            foreach (SessionRecord s in sessions)
            {
                foreach (Metric? metric in MetricsOrOneBlank(s))
                {
                    Row(csv,
                        Csv.Text(s.PatientId), Csv.Text(s.SessionId),
                        s.StartedLocal.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                        Csv.Text(s.ModuleId), Csv.Text(s.ModuleVersion),
                        Csv.Number(s.AgeYears), Csv.Number(s.HeightCm), Csv.Number(s.WeightKg), Csv.Text(s.AffectedSide),
                        Csv.Number(s.ActiveSeconds), Csv.Text(s.StopReason),
                        Csv.Number(s.PainBefore), Csv.Number(s.PainAfter),
                        Csv.Number(s.DizzinessBefore), Csv.Number(s.DizzinessAfter),
                        Csv.Text(metric?.Key), Csv.Text(metric?.Label), Value(metric), Csv.Text(metric?.Unit),
                        Csv.Text(s.Notes));
                }
            }
            return csv.ToString();
        }

        /// <summary>
        /// Only patients who consent now. No name, date of birth, calendar date, patient ID, stop reason or notes.
        /// Session numbers and days count from the first session passed in, so pass all of them. The age is the
        /// one at that first session, because a change between rows would narrow down the birthday. Times are
        /// whole seconds and results two decimals, so rows cannot be matched on long fractions.
        /// </summary>
        public static string ResearchCsv(IEnumerable<Patient> patients, IEnumerable<SessionRecord> sessions, string researchSalt)
        {
            if (string.IsNullOrEmpty(researchSalt)) throw new ArgumentException("The research salt is missing.");
            var consenting = new HashSet<string>(patients.Where(p => p.ResearchConsent).Select(p => p.Id));

            // Ordered by research ID: the order of the registry would reveal the alphabetical order of the names.
            var byPatient = sessions.Where(s => s.PatientId != null && consenting.Contains(s.PatientId))
                .GroupBy(s => ResearchId(researchSalt, s.PatientId))
                .OrderBy(g => g.Key, StringComparer.Ordinal);

            var csv = new StringBuilder();
            Row(csv, ResearchColumns);
            foreach (var patient in byPatient)
            {
                int number = 0, age = 0;
                DateTime first = default;
                foreach (SessionRecord s in patient.OrderBy(s => s.StartedLocal).ThenBy(s => s.SessionId, StringComparer.Ordinal))
                {
                    if (++number == 1)
                    {
                        first = s.StartedLocal.Date;
                        age = s.AgeYears;
                    }
                    bool interrupted = s.StopReason != null && s.StopReason.StartsWith("Interrupted", StringComparison.Ordinal);
                    string session = string.Join(",",
                        patient.Key, age >= 90 ? "90+" : Csv.Number(age),
                        Csv.Number(s.HeightCm), Csv.Number(s.WeightKg), Csv.Text(s.AffectedSide),
                        Csv.Number(number), Csv.Number((s.StartedLocal.Date - first).Days),
                        Csv.Text(s.ModuleId), Csv.Text(s.ModuleVersion), Csv.Number(Rounded(s.ActiveSeconds, 0)),
                        Csv.Number(s.PainBefore), Csv.Number(s.PainAfter),
                        Csv.Number(s.DizzinessBefore), Csv.Number(s.DizzinessAfter), interrupted ? "1" : "0");

                    foreach (Metric? metric in MetricsOrOneBlank(s))
                        Row(csv, session, Csv.Text(metric?.Key), Csv.Number(Rounded(metric?.Value, 2)), Csv.Text(metric?.Unit));
                    foreach (var parameter in s.Parameters.OrderBy(p => p.Key, StringComparer.Ordinal))
                        Row(csv, session, Csv.Text("param:" + parameter.Key), Csv.Number(parameter.Value), "");
                }
            }
            return csv.ToString();
        }

        static string ResearchId(string salt, string patientId)
        {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(salt)))
                // The prefix stops a spreadsheet from reading an ID as a number.
                return "R-" + BitConverter.ToString(hmac.ComputeHash(Encoding.UTF8.GetBytes(patientId)), 0, 5).Replace("-", "").ToLowerInvariant();
        }

        static double? Rounded(double? value, int decimals) =>
            value.HasValue ? Math.Round(value.Value, decimals, MidpointRounding.AwayFromZero) : value;

        static IEnumerable<Metric?> MetricsOrOneBlank(SessionRecord s) =>
            s.Metrics.Select(m => (Metric?)m).DefaultIfEmpty(null);

        static string Value(Metric? metric) => Csv.Number(metric?.Value);

        static void Row(StringBuilder csv, params string[] cells) => csv.Append(string.Join(",", cells)).Append("\r\n");
    }
}
