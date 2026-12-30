using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using PhysioVR.Contracts;

namespace PhysioVR.Storage
{
    /// <summary>A one-page session summary to print. One HTML file that loads nothing else.</summary>
    public static class Report
    {
        const int PreviousSessions = 6, PreviousMetrics = 4; // what fits on the page

        const string Head = @"<!DOCTYPE html>
<html lang=""en""><head><meta charset=""utf-8"">
<meta http-equiv=""Content-Security-Policy"" content=""default-src 'none'; style-src 'unsafe-inline'"">
<title>PhysioVR session report (prototype, not a medical device)</title>
<style>
@page { size: A4 portrait; margin: 12mm; }
body { font: 10pt/1.35 'Segoe UI', Arial, sans-serif; color: #111; background: #fff; max-width: 186mm; margin: 8mm auto; }
h1 { font-size: 15pt; margin: 0; }
h2 { font-size: 11pt; margin: 4mm 0 1mm; }
table { width: 100%; border-collapse: collapse; }
th, td { text-align: left; vertical-align: top; padding: 0.7mm 1.5mm; border-bottom: 1px solid #bbb; overflow-wrap: anywhere; }
td.n, th.n { text-align: right; }
tr { break-inside: avoid; }
.columns { display: flex; gap: 6mm; }
.columns > div { flex: 1; min-width: 0; }
.warning { border: 1px solid #111; padding: 1mm 2mm; margin: 2mm 0; }
.review { font-size: 8pt; font-weight: bold; }
.small { font-size: 8.5pt; }
.small th { overflow-wrap: break-word; }
.small td { white-space: nowrap; }
.notes { white-space: pre-wrap; overflow-wrap: anywhere; }
@media print { body { margin: 0; font-size: 9pt; } }
</style></head><body>
<h1>PhysioVR session report</h1>
<p class=""warning""><b>Prototype, not a medical device.</b> These are recorded measurements, not an assessment or a diagnosis.</p>
";

        public static string Html(SessionRecord session, string patientName, IReadOnlyList<SessionRecord> history)
        {
            var html = new StringBuilder(Head);

            html.Append("<table>");
            if (!string.IsNullOrWhiteSpace(patientName)) Line(html, "Patient", patientName);
            Line(html, "Patient ID", session.PatientId);
            Line(html, "Age", session.AgeYears.ToString(CultureInfo.InvariantCulture) + " years");
            Line(html, "Date", Date(session));
            Line(html, "Module", (string.IsNullOrEmpty(session.ModuleTitle) ? session.ModuleId : session.ModuleTitle) +
                                 " (version " + session.ModuleVersion + ")");
            Line(html, "Active time", Duration(session.ActiveSeconds));
            Line(html, "Ended by", session.StopReason);
            html.Append("</table>");

            html.Append("<div class=\"columns\"><div><h2>Results</h2><table>");
            if (session.Metrics.Count == 0) html.Append("<tr><td>None recorded</td></tr>");
            foreach (Metric m in session.Metrics) Line(html, m.Label, WithUnit(m), "n");
            html.Append("</table></div><div><h2>Patient's own ratings (0 to 10)</h2><table>")
                .Append("<tr><th></th><th class=\"n\">Before</th><th class=\"n\">After</th></tr>");
            Cells(html, "Pain", Rating(session.PainBefore), Rating(session.PainAfter));
            Cells(html, "Dizziness", Rating(session.DizzinessBefore), Rating(session.DizzinessAfter));
            html.Append("</table>");
            if (session.Parameters.Count > 0)
            {
                html.Append("<h2>Exercise settings <span class=\"review\">NEEDS CLINICIAN REVIEW</span></h2><table>");
                foreach (var p in session.Parameters.OrderBy(p => p.Key, StringComparer.Ordinal)) Line(html, p.Key, Number(p.Value), "n");
                html.Append("</table>");
            }
            html.Append("</div></div>");

            Previous(html, session, history ?? new SessionRecord[0]);

            if (!string.IsNullOrWhiteSpace(session.Notes))
                html.Append("<h2>Notes</h2><div class=\"notes\">").Append(Escape(session.Notes)).Append("</div>");
            return html.Append("\n</body></html>\n").ToString();
        }

        static void Previous(StringBuilder html, SessionRecord session, IReadOnlyList<SessionRecord> history)
        {
            var previous = history
                .Where(h => h.PatientId == session.PatientId && h.ModuleId == session.ModuleId &&
                            h.SessionId != session.SessionId && h.StartedLocal <= session.StartedLocal)
                .OrderByDescending(h => h.StartedLocal).Take(PreviousSessions).ToList();
            if (previous.Count == 0) return;

            List<Metric> shown = session.Metrics.Take(PreviousMetrics).ToList();
            html.Append("<h2>Previous sessions of this module</h2><table class=\"small\">");
            html.Append("<tr><th>Date</th><th class=\"n\">Active time</th><th class=\"n\">Pain</th><th class=\"n\">Dizziness</th>");
            foreach (Metric m in shown)
                html.Append("<th class=\"n\">").Append(Escape(string.IsNullOrEmpty(m.Unit) ? m.Label : m.Label + " (" + m.Unit + ")")).Append("</th>");
            html.Append("</tr>");
            foreach (SessionRecord h in previous)
            {
                var cells = new List<string>
                {
                    Duration(h.ActiveSeconds),
                    Rating(h.PainBefore) + " / " + Rating(h.PainAfter),
                    Rating(h.DizzinessBefore) + " / " + Rating(h.DizzinessAfter)
                };
                // Same key and unit only: another module version may measure something else.
                cells.AddRange(shown.Select(m => h.Metrics.Where(x => x.Key == m.Key && x.Unit == m.Unit)
                    .Select(x => Number(x.Value)).FirstOrDefault() ?? "-"));
                Cells(html, Date(h), cells.ToArray());
            }
            html.Append("</table><div class=\"small\">Ratings are before / after. Sessions may have used different settings.</div>");
        }

        static void Line(StringBuilder html, string label, string value, string style = "") =>
            html.Append("<tr><th>").Append(Escape(label)).Append("</th><td class=\"").Append(style).Append("\">")
                .Append(Escape(string.IsNullOrEmpty(value) ? "-" : value)).Append("</td></tr>");

        static void Cells(StringBuilder html, string first, params string[] numbers)
        {
            html.Append("<tr><td>").Append(Escape(first)).Append("</td>");
            foreach (string number in numbers) html.Append("<td class=\"n\">").Append(Escape(number)).Append("</td>");
            html.Append("</tr>");
        }

        static string Escape(string text) => WebUtility.HtmlEncode(text ?? "");

        static string Date(SessionRecord s) => s.StartedLocal.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        static string Duration(double seconds)
        {
            long whole = double.IsNaN(seconds) || seconds < 0 || seconds > 1e9 ? 0 : (long)Math.Round(seconds);
            return (whole / 60).ToString(CultureInfo.InvariantCulture) + " min " + (whole % 60).ToString(CultureInfo.InvariantCulture) + " s";
        }

        static string Rating(int? value) => value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "-";

        static string Number(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? "-" : value.ToString("0.###", CultureInfo.InvariantCulture);

        static string WithUnit(Metric m) => string.IsNullOrEmpty(m.Unit) ? Number(m.Value) : Number(m.Value) + " " + m.Unit;
    }
}
