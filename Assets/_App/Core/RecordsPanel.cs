using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PhysioVR.Storage;
using UnityEngine;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    sealed class RecordsPanel : Panel
    {
        public override string Title => "Records";

        Text history, message;
        Button report, namedReport, exportOne, exportAll, research, backup, folder;

        public override void Build()
        {
            history = Ui.Label(Root, 0, 0, 740, 300, "", 16);
            report = Ui.Button(Root, 0, 310, 360, 44, "Open report of last session", Ui.Blue, () => OpenReport(false));
            namedReport = Ui.Button(Root, 370, 310, 360, 44, "Open report with patient name", Ui.Grey, () => OpenReport(true));
            exportOne = Ui.Button(Root, 0, 364, 360, 44, "Export this patient (CSV)", Ui.Blue,
                () => Export("patient-" + Clinic.Patient.Id, Storage.Export.ClinicalCsv(Clinic.Store.For(Clinic.Patient.Id))));
            exportAll = Ui.Button(Root, 370, 364, 360, 44, "Export all sessions (CSV)", Ui.Grey,
                () => Export("clinical", Storage.Export.ClinicalCsv(Clinic.Store.All())));
            research = Ui.Button(Root, 0, 418, 360, 44, "Export research data (consented only)", Ui.Blue,
                () => Export("research", Storage.Export.ResearchCsv(Clinic.Registry.All, Clinic.Store.All(), Clinic.Registry.ResearchSalt)));
            backup = Ui.Button(Root, 370, 418, 360, 44, "Back up data", Ui.Grey, () =>
                Try(() => message.text = "Backup written:\n" + Backup.Zip(Clinic.DataRoot, Path.Combine(Clinic.DataRoot, "Backups"))));
            folder = Ui.Button(Root, 0, 472, 360, 44, "Open data folder", Ui.Grey, () => Open(Clinic.DataRoot));
            message = Ui.Label(Root, 0, 528, 740, 84, "", 16);
        }

        void OpenReport(bool named)
        {
            Try(() =>
            {
                var sessions = Clinic.Store.For(Clinic.Patient.Id);
                var last = sessions[sessions.Count - 1];
                var earlier = sessions.Take(sessions.Count - 1).ToList();
                var path = Path.Combine(Exports(), $"report-{last.PatientId}-{last.SessionId}{(named ? "-named" : "")}.html");
                File.WriteAllText(path, Report.Html(last, named ? Clinic.Patient.Name : null, earlier), new UTF8Encoding(true));
                message.text = (named ? "This file contains the patient's name. Delete it after printing.\n" : "") + path;
                Open(path);
            });
        }

        void Export(string name, string csv)
        {
            Try(() =>
            {
                var path = Path.Combine(Exports(), $"{name}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.csv");
                File.WriteAllText(path, csv, new UTF8Encoding(true)); // the byte-order mark helps spreadsheets
                message.text = "Exported:\n" + path;
            });
        }

        string Exports()
        {
            var path = Path.Combine(Clinic.DataRoot, "Exports");
            Directory.CreateDirectory(path);
            return path;
        }

        /// <summary>Shows a file or folder in whatever Windows uses for it. Tests replace it.</summary>
        internal static Action<string> Open = path => Application.OpenURL(new Uri(path).AbsoluteUri);

        void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                message.text = "Did not work: " + e.Message;
            }
        }

        public override void Redraw()
        {
            bool unlocked = Clinic.Registry != null;
            var patient = Clinic.Patient;
            IReadOnlyList<SessionRecord> sessions = new SessionRecord[0];
            if (unlocked && patient != null) Try(() => sessions = Clinic.Store.For(patient.Id));

            var text = new StringBuilder();
            if (!unlocked) text.Append("Unlock the patient records on the Patient tab.");
            else if (patient == null) text.Append("Choose a patient to see their sessions.");
            else
            {
                text.Append("Sessions of ").Append(patient.Name).Append(" (newest first)\n\n");
                foreach (var s in sessions.Reverse().Take(10))
                    text.Append($"{s.StartedLocal:yyyy-MM-dd HH:mm}  {s.ModuleTitle}, {s.ActiveSeconds / 60:0.0} min, " +
                                $"pain {Dash(s.PainBefore)} to {Dash(s.PainAfter)}, dizziness {Dash(s.DizzinessBefore)} to {Dash(s.DizzinessAfter)}\n");
                if (sessions.Count == 0) text.Append("None yet.");
            }
            history.text = text.ToString();

            report.interactable = namedReport.interactable = exportOne.interactable = sessions.Count > 0 && !Locked;
            exportAll.interactable = research.interactable = backup.interactable = folder.interactable = unlocked && !Locked;
        }

        static string Dash(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "-";
    }
}
