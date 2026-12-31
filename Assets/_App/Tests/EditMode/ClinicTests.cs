using UnityEngine;
using System;
using System.IO;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Core;

public class ClinicTests
{
    static readonly ParameterSpec Reps = new ParameterSpec("reps", "Repetitions", "", 5, 1, 20);

    string root;
    Clinic clinic;

    [SetUp]
    public void SetUp()
    {
        root = Path.Combine(Path.GetTempPath(), "PhysioVR-test-" + Guid.NewGuid().ToString("N"));
        clinic = new Clinic(root);
        Assert.IsNull(clinic.Unlock("test-passphrase", "test-passphrase"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    static PatientForm Form(string name = "Test Person", string born = "1980-01-01") => new PatientForm
    {
        Name = name, DateOfBirth = born, Height = "170", Weight = "70", AffectedSide = Side.Left,
    };

    [Test]
    public void LimitsStayWithThePatientWhenTheExerciseChanges()
    {
        Assert.IsNull(clinic.SavePatient(Form(), null, false));
        clinic.SetParameter(Clinic.StopRating, 4); // before any exercise is chosen
        clinic.UseModule("neck", new[] { Reps });
        clinic.SetParameter(Reps, 8);
        clinic.UseModule("reach", new[] { Reps });
        Assert.AreEqual(4, clinic.Limits.StopRating);
        Assert.AreEqual(5, clinic.Value(Reps), "module values belong to one exercise");

        var patient = clinic.Patient;
        clinic.Select(null);
        Assert.AreEqual(7, clinic.Limits.StopRating);
        clinic.Select(patient);
        Assert.AreEqual(4, clinic.Limits.StopRating);
    }

    [Test]
    public void ChangingTheAffectedSideDropsTheOtherArmsMeasurements()
    {
        Assert.IsNull(clinic.SavePatient(Form(), null, false));
        clinic.Calibration.ArmLengthM = 0.6;
        clinic.Calibration.ComfortReachHeightM = 1.1;
        clinic.Calibration.EyeHeightM = 1.2;
        clinic.SaveCalibration();
        clinic.SaveChoices(Side.Right, false);
        Assert.AreEqual(0, clinic.Calibration.ArmLengthM);
        Assert.AreEqual(0, clinic.Calibration.ComfortReachHeightM);
        Assert.AreEqual(1.2, clinic.Calibration.EyeHeightM);
        Assert.AreEqual(Side.Right, clinic.Patient.AffectedSide);
    }

    [Test]
    public void ConsentIsSavedAtOnce()
    {
        Assert.IsNull(clinic.SavePatient(Form(), null, false));
        clinic.SaveChoices(Side.Left, true);
        Assert.IsTrue(clinic.Registry.All[0].ResearchConsent);
        clinic.SaveChoices(Side.Left, false);
        Assert.IsFalse(clinic.Registry.All[0].ResearchConsent);
    }

    [Test]
    public void RenamingAPatientNeedsASecondPress()
    {
        Assert.IsNull(clinic.SavePatient(Form(), null, false));
        var other = Form("Other Person", "1990-02-02");
        Assert.IsNotNull(clinic.SavePatient(other, clinic.Patient, false));
        Assert.AreEqual("Test Person", clinic.Registry.All[0].Name);
        Assert.IsNull(clinic.SavePatient(other, clinic.Patient, true));
        Assert.AreEqual("Other Person", clinic.Registry.All[0].Name);
    }

    [Test]
    public void AnotherErrorDoesNotCountAsHavingConfirmedARename()
    {
        Assert.IsNull(clinic.SavePatient(Form(), null, false));
        var other = Form("Other Person");
        other.Height = "";
        Assert.IsNotNull(clinic.SavePatient(other, clinic.Patient, false));
        Assert.IsFalse(clinic.NeedsConfirmation);
        other.Height = "170";
        Assert.IsNotNull(clinic.SavePatient(other, clinic.Patient, false));
        Assert.IsTrue(clinic.NeedsConfirmation);
    }

    [Test]
    public void TheAffectedSideHasNoDefault()
    {
        var form = Form();
        form.AffectedSide = null;
        Assert.IsNotNull(clinic.SavePatient(form, null, false));
    }

    [Test]
    public void AChildUnderTenCannotStart()
    {
        var born = DateTime.Today.AddYears(-8).ToString("yyyy-MM-dd");
        Assert.IsNull(clinic.SavePatient(Form(born: born), null, false));
        Assert.IsTrue(clinic.TooYoung);
        StringAssert.Contains("under 10", clinic.Missing(true));
    }

    [Test]
    public void NeckCaptureTakesStraightAheadFromTheCountdownNotFromTheClick()
    {
        var capture = new NeckRangeCapture();
        var lookingAtTheScreen = new Pose(Vector3.zero, Quaternion.Euler(20, -15, 0));
        var level = new Pose(Vector3.zero, Quaternion.identity);
        capture.Start(3);
        for (int i = 0; i < 15; i++) capture.Add(lookingAtTheScreen, 0.125);
        for (int i = 0; i < 9; i++) capture.Add(level, 0.125);
        Assert.IsFalse(capture.CountingDown);
        capture.Add(new Pose(Vector3.zero, Quaternion.Euler(-10, 0, 0)), 0.125);
        capture.Add(new Pose(Vector3.zero, Quaternion.Euler(0, 30, 0)), 0.125);
        Assert.AreEqual(10, capture.Up, 0.5);
        Assert.AreEqual(0, capture.Down, 0.5);
        Assert.AreEqual(30, capture.Right, 0.5);
        Assert.AreEqual(0, capture.Left, 0.5);
    }

    [Test]
    public void FinishingANeckCaptureDuringItsCountdownKeepsTheOldLimits()
    {
        var capture = new NeckRangeCapture();
        var calibration = new Calibration { ComfortYawLeftDeg = 30 };
        capture.Start(3);
        capture.Add(new Pose(Vector3.zero, Quaternion.identity), 0.5);
        Assert.IsFalse(capture.Finish(calibration));
        Assert.AreEqual(30, calibration.ComfortYawLeftDeg);
        Assert.IsFalse(capture.Active);
    }
}

