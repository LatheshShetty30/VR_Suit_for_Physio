using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Core;
using PhysioVR.Storage;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public class RecordsTests
{
    [UnityTest]
    public IEnumerator EveryButtonOnTheRecordsTabWritesItsFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "PhysioVR-test-" + Guid.NewGuid().ToString("N"));
        var clinic = new Clinic(root);
        Assert.IsNull(clinic.Unlock("test-passphrase", "test-passphrase"));
        var other = Add(clinic, "Refusing Person", "1975-03-09", consent: false);
        var chosen = Add(clinic, "Agreeing Person", "1981-11-23", consent: true); // stays selected
        Session(clinic, other, new DateTime(2026, 1, 5, 9, 0, 0));
        Session(clinic, chosen, new DateTime(2026, 1, 6, 10, 0, 0));
        Session(clinic, chosen, new DateTime(2026, 1, 8, 10, 0, 0));

        var host = new GameObject("Host").AddComponent<ModuleHost>();
        var control = new SessionControl();
        var camera = new GameObject("Head").AddComponent<Camera>();
        var screen = TherapistScreen.Create(control, camera);
        screen.Attach(new Station
        {
            Session = control, Clinic = clinic, Modules = host, Runner = new SessionRunner(control, clinic.Store),
        });
        screen.ShowTab("Records");
        yield return null;

        var opened = new List<string>();
        var open = RecordsPanel.Open;
        RecordsPanel.Open = opened.Add; // no browser windows during a test
        try
        {
            foreach (var label in new[]
                     {
                         "Open report of last session", "Open report with patient name", "Export this patient (CSV)",
                         "Export all sessions (CSV)", "Export research data (consented only)", "Back up data", "Open data folder",
                     })
            {
                var button = GameObject.Find(label).GetComponent<Button>();
                Assert.IsTrue(button.interactable, label);
                button.onClick.Invoke();
            }
        }
        finally
        {
            RecordsPanel.Open = open;
        }

        var exports = Path.Combine(root, "Exports");
        string Only(string pattern) => File.ReadAllText(Directory.GetFiles(exports, pattern).Single());

        var patientCsv = Only("patient-*.csv");
        StringAssert.Contains(chosen.Id, patientCsv);
        StringAssert.DoesNotContain(other.Id, patientCsv);

        var all = Only("clinical-*.csv");
        StringAssert.Contains(chosen.Id, all);
        StringAssert.Contains(other.Id, all);
        foreach (var personal in new[] { "Person", "1975", "1981" }) StringAssert.DoesNotContain(personal, all);

        var research = Only("research-*.csv");
        Assert.AreEqual(1 + 2 * 1, research.TrimEnd().Split('\n').Length, "header and one result per consented session");
        foreach (var personal in new[] { "Person", chosen.Id, other.Id, "1981", "2026", "a private note" })
            StringAssert.DoesNotContain(personal, research);

        var plain = File.ReadAllText(Directory.GetFiles(exports, "report-*.html").Single(f => !f.EndsWith("-named.html")));
        StringAssert.DoesNotContain("Agreeing Person", plain);
        StringAssert.Contains("Previous sessions of this module", plain);
        StringAssert.Contains("Agreeing Person", Only("report-*-named.html"));

        using (var zip = ZipFile.OpenRead(Directory.GetFiles(Path.Combine(root, "Backups"), "*.zip").Single()))
        {
            var names = zip.Entries.Select(e => e.FullName.Replace('\\', '/')).ToList();
            Assert.AreEqual(3, names.Count(n => n.EndsWith("motion.csv")), string.Join(", ", names));
            Assert.IsFalse(names.Any(n => n.Contains("Exports/")), "exports may hold a name and are not backed up");
        }

        CollectionAssert.Contains(opened, root);
        Assert.AreEqual(3, opened.Count, "two reports and the data folder");

        Object.Destroy(screen.gameObject);
        Object.Destroy(camera.gameObject);
        Object.Destroy(host.gameObject);
        Directory.Delete(root, true);
    }

    static Patient Add(Clinic clinic, string name, string born, bool consent)
    {
        var form = new PatientForm
        {
            Name = name, DateOfBirth = born, Height = "170", Weight = "70", Consent = consent, AffectedSide = Side.Left,
        };
        Assert.IsNull(clinic.SavePatient(form, null, false));
        return clinic.Patient;
    }

    static void Session(Clinic clinic, Patient patient, DateTime started)
    {
        var record = new SessionRecord
        {
            PatientId = patient.Id, StartedLocal = started, ModuleId = "reach", ModuleVersion = "1", ModuleTitle = "Reach",
            AgeYears = patient.AgeAt(started), HeightCm = 170, WeightKg = 70, AffectedSide = "Left", ActiveSeconds = 60,
            StopReason = "Exercise complete", Notes = "a private note",
            Metrics = new List<Metric> { new Metric("reps_completed", "Targets reached", "", 6) },
        };
        using (clinic.Store.Begin(record)) { }
        clinic.Store.Save(record);
    }
}
