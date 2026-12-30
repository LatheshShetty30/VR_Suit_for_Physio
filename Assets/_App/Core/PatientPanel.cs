using System;
using System.Collections.Generic;
using System.Globalization;
using PhysioVR.Contracts;
using PhysioVR.Storage;
using UnityEngine;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    sealed class PatientPanel : Panel
    {
        const int Rows = 5;

        public override string Title => "Patient";

        RectTransform locked, open;
        InputField passphrase, repeat, search, name, born, height, weight;
        Text lockedMessage, repeatLabel, selected, message;
        Button unlock, side, consent, save, clear;
        readonly Button[] results = new Button[Rows];
        readonly Patient[] shown = new Patient[Rows];
        readonly PatientForm form = new PatientForm();
        Patient editing;
        string warnedFor; // name and date of birth that a warning was shown for

        public override void Build()
        {
            locked = Ui.Area("Locked", Root, 0, 0, 740, 612);
            Ui.Label(locked, 0, 10, 740, 30, "Patient records are encrypted on this computer.", 22);
            Ui.Label(locked, 0, 62, 200, 30, "Passphrase");
            passphrase = Ui.Field(locked, 210, 56, 360, 36, InputField.ContentType.Password);
            repeatLabel = Ui.Label(locked, 0, 110, 200, 30, "Repeat passphrase");
            repeat = Ui.Field(locked, 210, 104, 360, 36, InputField.ContentType.Password);
            unlock = Ui.Button(locked, 210, 156, 220, 44, "Unlock", Ui.Blue, Unlock);
            lockedMessage = Ui.Label(locked, 0, 214, 740, 60, "");
            Ui.Label(locked, 0, 290, 740, 120,
                "Keep the passphrase somewhere safe. If it is lost, patient names and dates of birth cannot be recovered.\n\n" +
                "Data folder:\n" + Clinic.DataRoot, 17);

            open = Ui.Area("Open", Root, 0, 0, 740, 612);
            selected = Ui.Label(open, 0, 0, 740, 44, "", 18);
            Ui.Label(open, 0, 54, 140, 30, "Find by name");
            search = Ui.Field(open, 150, 48, 420, 34);
            search.onValueChanged.AddListener(_ => ListPatients());
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                results[i] = Ui.Button(open, 0, 90 + i * 38, 570, 34, "Result" + i, Ui.Grey, () => Choose(shown[row]), 17);
            }

            Ui.Label(open, 0, 296, 140, 30, "Name");
            name = Ui.Field(open, 150, 290, 420, 34, InputField.ContentType.Standard, 80);
            Ui.Label(open, 0, 336, 140, 30, "Date of birth");
            born = Ui.Field(open, 150, 330, 180, 34, InputField.ContentType.Standard, 10);
            Ui.Label(open, 340, 336, 140, 30, "YYYY-MM-DD", 15);
            Ui.Label(open, 0, 376, 140, 30, "Height (cm)");
            height = Ui.Field(open, 150, 370, 120, 34, InputField.ContentType.Standard, 6);
            Ui.Label(open, 290, 376, 120, 30, "Weight (kg)");
            weight = Ui.Field(open, 410, 370, 120, 34, InputField.ContentType.Standard, 6);
            Ui.Label(open, 0, 418, 140, 30, "Affected side");
            side = Ui.Button(open, 150, 410, 120, 34, "Side", Ui.Grey, () =>
            {
                form.AffectedSide = form.AffectedSide == Side.Left ? Side.Right : Side.Left;
                Choices();
            });
            Ui.Label(open, 290, 418, 120, 30, "Research use");
            consent = Ui.Button(open, 410, 410, 320, 34, "Consent", Ui.Grey, () =>
            {
                form.Consent = !form.Consent;
                Choices();
            }, 16);
            save = Ui.Button(open, 150, 460, 200, 44, "Save", Ui.Blue, Save);
            clear = Ui.Button(open, 360, 460, 210, 44, "New patient (clear)", Ui.Grey, () => Choose(null));
            message = Ui.Label(open, 0, 516, 740, 90, "", 17);
        }

        void Unlock()
        {
            var error = Clinic.Unlock(passphrase.text, repeat.text);
            lockedMessage.text = error ?? "";
            if (error != null) return;
            passphrase.text = repeat.text = "";
            Redraw();
        }

        void Choose(Patient patient)
        {
            if (Locked) return;
            Clinic.Select(patient);
            message.text = "";
            Fill(patient);
            Redraw();
        }

        void Fill(Patient patient)
        {
            editing = patient;
            warnedFor = null;
            name.text = patient?.Name ?? "";
            born.text = patient?.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
            height.text = patient == null ? "" : Number(patient.HeightCm);
            weight.text = patient == null ? "" : Number(patient.WeightKg);
            form.Consent = patient != null && patient.ResearchConsent;
            form.AffectedSide = patient?.AffectedSide;
            Toggles();
        }

        // For a listed patient these two are saved at once: an unsaved side must never be on screen.
        void Choices()
        {
            if (editing != null && !Locked)
            {
                message.text = Clinic.SaveChoices(form.AffectedSide ?? editing.AffectedSide, form.Consent);
                editing = Clinic.Patient; // keeps the other boxes as typed
                form.AffectedSide = editing.AffectedSide;
                form.Consent = editing.ResearchConsent;
            }
            Toggles();
        }

        void Toggles()
        {
            Ui.Caption(side, form.AffectedSide?.ToString() ?? "Choose side");
            Ui.Caption(consent, form.Consent ? "Written consent given: YES" : "Written consent given: NO");
        }

        void Save()
        {
            if (Locked) return;
            form.Name = name.text;
            form.DateOfBirth = born.text;
            form.Height = height.text;
            form.Weight = weight.text;
            bool adding = editing == null;
            var identity = name.text.Trim() + "|" + born.text.Trim();
            var error = Clinic.SavePatient(form, editing, warnedFor == identity);
            // Only a question that was actually asked counts as warned; another error must not skip it.
            if (Clinic.NeedsConfirmation) warnedFor = identity;
            else if (error == null) warnedFor = null;
            message.text = error ?? (adding ? "Patient added." : "Saved.");
            if (error != null)
            {
                if (adding && error.StartsWith("Someone", StringComparison.Ordinal)) search.text = name.text.Trim();
                return;
            }
            Fill(Clinic.Patient);
            Redraw();
        }

        public override void Redraw()
        {
            bool unlocked = Clinic.Registry != null;
            locked.gameObject.SetActive(!unlocked);
            open.gameObject.SetActive(unlocked);
            if (!unlocked)
            {
                bool first = !Clinic.HasRegistry;
                repeat.gameObject.SetActive(first);
                repeatLabel.gameObject.SetActive(first);
                Ui.Caption(unlock, first ? "Create records" : "Unlock");
                passphrase.ActivateInputField();
                return;
            }

            var patient = Clinic.Patient;
            if (patient != editing) Fill(patient);
            if (patient == null) selected.text = "No patient selected. Choose one below or add a new one.";
            else
            {
                var sessions = Clinic.Store.For(patient.Id);
                selected.text = $"Selected: {patient.Name}, age {patient.AgeAt(DateTime.Today)}, {patient.Id}\n" +
                                (sessions.Count == 0 ? "No earlier sessions."
                                    : $"{sessions.Count} earlier session(s), last on {sessions[sessions.Count - 1].StartedLocal:yyyy-MM-dd}.");
            }
            Ui.Caption(save, patient == null ? "Add patient" : "Save changes");
            save.interactable = clear.interactable = side.interactable = consent.interactable = !Locked;
            Toggles();
            ListPatients();
        }

        void ListPatients()
        {
            if (Clinic.Registry == null) return;
            IReadOnlyList<Patient> found = Clinic.Registry.Search(search.text);
            for (int i = 0; i < Rows; i++)
            {
                shown[i] = i < found.Count ? found[i] : null;
                results[i].gameObject.SetActive(shown[i] != null);
                if (shown[i] == null) continue;
                Ui.Caption(results[i], $"{shown[i].Name}   born {shown[i].DateOfBirth:yyyy-MM-dd}   {shown[i].Id}" +
                                       (i == Rows - 1 && found.Count > Rows ? $"   (+{found.Count - Rows} more)" : ""));
                results[i].image.color = shown[i].Id == Clinic.Patient?.Id ? Ui.Blue : Ui.Grey;
                results[i].interactable = !Locked;
            }
        }
    }
}
