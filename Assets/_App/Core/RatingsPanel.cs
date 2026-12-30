using System;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    sealed class RatingsPanel : Panel
    {
        public override string Title => "Ratings";

        InputField beforePain, beforeDizzy, nowPain, nowDizzy, afterPain, afterDizzy, notes;
        Button record, save;
        Text message, results;
        string shownSession, warnedNotes;

        public override void Build()
        {
            Ui.Label(Root, 0, 0, 740, 26, "Ask the patient: 0 = none, 10 = worst imaginable.", 17);
            (beforePain, beforeDizzy) = Pair(34, "Before the session");
            beforePain.onValueChanged.AddListener(text => Clinic.PainBefore = Rating(text));
            beforeDizzy.onValueChanged.AddListener(text => Clinic.DizzinessBefore = Rating(text));

            (nowPain, nowDizzy) = Pair(84, "During the session");
            record = Ui.Button(Root, 520, 84, 200, 36, "Record now", Ui.Amber, () =>
            {
                int? pain = Rating(nowPain.text), dizzy = Rating(nowDizzy.text);
                if (pain == null || dizzy == null) message.text = "Enter both ratings, 0 to 10.";
                else
                {
                    Station.Runner.RecordSymptom(pain.Value, dizzy.Value);
                    message.text = $"Recorded pain {pain}, dizziness {dizzy}.";
                    nowPain.text = nowDizzy.text = "";
                }
            });

            (afterPain, afterDizzy) = Pair(134, "After the session");
            Ui.Label(Root, 0, 190, 90, 28, "Notes", 17);
            notes = Ui.Field(Root, 100, 184, 410, 34, InputField.ContentType.Standard, 500);
            save = Ui.Button(Root, 520, 184, 200, 34, "Save to the session", Ui.Blue, () =>
            {
                int? pain = Rating(afterPain.text), dizzy = Rating(afterDizzy.text);
                if (pain == null || dizzy == null) message.text = "Enter both ratings, 0 to 10.";
                else if (NamesThePatient(notes.text) && warnedNotes != notes.text)
                {
                    warnedNotes = notes.text;
                    message.text = "The notes seem to contain the patient's name, and notes are not encrypted. Press Save again to keep them.";
                }
                else message.text = Station.Runner.SetAfter(pain, dizzy, notes.text) ? "Saved." : "Not saved.";
            });
            message = Ui.Label(Root, 0, 230, 740, 28, "", 17);
            results = Ui.Label(Root, 0, 268, 740, 340, "", 17);
        }

        (InputField, InputField) Pair(float y, string title)
        {
            Ui.Label(Root, 0, y + 8, 190, 28, title, 17);
            Ui.Label(Root, 190, y + 8, 60, 28, "Pain", 17);
            var pain = Ui.Field(Root, 250, y, 70, 36, InputField.ContentType.IntegerNumber, 2);
            Ui.Label(Root, 335, y + 8, 90, 28, "Dizziness", 17);
            var dizzy = Ui.Field(Root, 430, y, 70, 36, InputField.ContentType.IntegerNumber, 2);
            return (pain, dizzy);
        }

        bool NamesThePatient(string text) =>
            Clinic.Patient != null && Clinic.Patient.Name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(part => part.Length >= 3 && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0);

        static int? Rating(string text) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value >= 0 && value <= 10
                ? value : (int?)null;

        static string Text(int? rating) => rating?.ToString(CultureInfo.InvariantCulture) ?? "";

        public override void Redraw()
        {
            var session = Station.Session;
            if (beforePain.text != Text(Clinic.PainBefore) && Rating(beforePain.text) != Clinic.PainBefore) beforePain.text = Text(Clinic.PainBefore);
            if (beforeDizzy.text != Text(Clinic.DizzinessBefore) && Rating(beforeDizzy.text) != Clinic.DizzinessBefore) beforeDizzy.text = Text(Clinic.DizzinessBefore);
            beforePain.interactable = beforeDizzy.interactable = session.State == SessionState.Waiting;

            nowPain.interactable = nowDizzy.interactable = record.interactable = session.InSession;

            // After-session ratings stay open until the next start, but only for the same patient.
            var last = Station.Runner.Record;
            bool finished = !session.InSession && last != null && last.PatientId == Clinic.Patient?.Id;
            afterPain.interactable = afterDizzy.interactable = notes.interactable = save.interactable = finished;
            var showing = finished || session.InSession ? last?.SessionId : null;
            if (showing != shownSession)
            {
                shownSession = showing;
                // What is already saved is shown, so saving again cannot blank it.
                afterPain.text = finished ? Text(last.PainAfter) : "";
                afterDizzy.text = finished ? Text(last.DizzinessAfter) : "";
                notes.text = finished ? last.Notes ?? "" : "";
                nowPain.text = nowDizzy.text = "";
                message.text = "";
            }
            if (finished && !Station.Runner.Saved) message.text = "THE SESSION IS NOT SAVED. " + Station.Runner.Error;
            else if (finished && last.PainAfter == null) message.text = "Session saved. Now enter the after-session ratings. No names in notes.";
            Tick();
        }

        public override void Tick()
        {
            var session = Station.Session;
            var module = session.InSession ? Station.Runner.Module : null;
            var metrics = module?.Metrics() ?? (session.State == SessionState.Stopped ? Station.Runner.Record?.Metrics : null);
            if (metrics == null)
            {
                results.text = "";
                return;
            }
            var text = new StringBuilder(session.InSession ? "Live results\n" : "Results\n");
            int shown = 0;
            foreach (var metric in metrics)
            {
                if (++shown > 15) break;
                text.Append(metric.Label).Append(": ").Append(Number(Math.Round(metric.Value, 2))).Append(' ').Append(metric.Unit).Append('\n');
            }
            results.text = text.ToString();
        }
    }
}
