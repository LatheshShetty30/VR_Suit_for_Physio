using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Storage;
using UnityEngine;

public class StorageTests
{
    const string Passphrase = "correct horse";
    static readonly DateTime Born = new DateTime(1961, 7, 23);

    string root;
    CultureInfo culture;

    [SetUp]
    public void SetUp()
    {
        culture = Thread.CurrentThread.CurrentCulture;
        root = Path.Combine(Path.GetTempPath(), "PhysioVR-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
    }

    [TearDown]
    public void TearDown()
    {
        Thread.CurrentThread.CurrentCulture = culture;
        Directory.Delete(root, true);
    }

    string RegistryFile => Path.Combine(root, "identity", "patients.bin");

    static SessionRecord Session(string patientId, DateTime started, params Metric[] metrics) => new SessionRecord
    {
        PatientId = patientId,
        StartedLocal = started,
        ModuleId = "neck",
        ModuleVersion = "0.1",
        ModuleTitle = "Neck",
        AgeYears = 65,
        HeightCm = 170.5,
        WeightKg = 70,
        AffectedSide = "Left",
        ActiveSeconds = 61.5,
        StopReason = "Completed",
        PainBefore = 4,
        PainAfter = 3,
        Metrics = metrics.ToList()
    };

    static string[] Lines(string csv) => csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);

    // ---- Registry

    [Test]
    public void RegistryKeepsPatientsAndSaltAndPreviousFile()
    {
        Assert.IsFalse(PatientRegistry.Exists(root));
        var registry = PatientRegistry.Create(root, Passphrase);
        Assert.IsTrue(PatientRegistry.Exists(root));
        Assert.Throws<InvalidOperationException>(() => PatientRegistry.Create(root, Passphrase));

        // A local time zone on the date of birth must not matter.
        Patient added = registry.Add("  Zoe   Quill ", DateTime.SpecifyKind(Born.AddHours(23), DateTimeKind.Local), 170.5, 70.25, true, Side.Right);
        registry.Add("adam Quill", Born, 180, 80, false, Side.Left);
        byte[] before = File.ReadAllBytes(RegistryFile);
        added.WeightKg = 71;
        registry.Update(added);
        byte[] after = File.ReadAllBytes(RegistryFile);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(RegistryFile + ".bak"));
        CollectionAssert.AreNotEqual(before.Skip(25).Take(16).ToArray(), after.Skip(25).Take(16).ToArray(), "new IV for every save");
        Assert.IsFalse(File.Exists(RegistryFile + ".tmp"));

        var opened = PatientRegistry.Open(root, Passphrase);
        Assert.AreEqual(registry.ResearchSalt, opened.ResearchSalt);
        Assert.AreEqual(32, Convert.FromBase64String(opened.ResearchSalt).Length);
        CollectionAssert.AreEqual(new[] { "adam Quill", "Zoe Quill" }, opened.All.Select(p => p.Name).ToArray());
        Patient zoe = opened.All[1];
        Assert.AreEqual(added.Id, zoe.Id);
        StringAssert.IsMatch("^P-[2-9A-HJ-NP-Z]{8}$", zoe.Id);
        Assert.AreEqual(Born, zoe.DateOfBirth);
        Assert.AreEqual(DateTimeKind.Unspecified, zoe.DateOfBirth.Kind);
        Assert.AreEqual(71, zoe.WeightKg);
        Assert.AreEqual(170.5, zoe.HeightCm);
        Assert.IsTrue(zoe.ResearchConsent);
        Assert.AreEqual(Side.Right, zoe.AffectedSide);
    }

    [Test]
    public void WrongPassphraseIsRefused()
    {
        PatientRegistry.Create(root, Passphrase);
        Assert.Throws<WrongPassphraseException>(() => PatientRegistry.Open(root, "Correct horse"));
        Assert.Throws<WrongPassphraseException>(() => PatientRegistry.Open(root, ""));
        Assert.Throws<WrongPassphraseException>(() => PatientRegistry.Open(root, null));
        Assert.DoesNotThrow(() => PatientRegistry.Open(root, Passphrase));
    }

    [Test]
    public void ShortPassphraseIsRefused()
    {
        Assert.Throws<ArgumentException>(() => PatientRegistry.Create(root, "1234567"));
        Assert.Throws<ArgumentException>(() => PatientRegistry.Create(root, null));
        Assert.IsFalse(PatientRegistry.Exists(root));
    }

    [Test]
    public void ChangedFileIsRefused()
    {
        PatientRegistry.Create(root, Passphrase);
        byte[] good = File.ReadAllBytes(RegistryFile);

        // salt, IV, first and last ciphertext byte, MAC
        foreach (int at in new[] { 9, 25, 41, good.Length - 33, good.Length - 1 })
        {
            var bad = (byte[])good.Clone();
            bad[at] ^= 1;
            File.WriteAllBytes(RegistryFile, bad);
            Assert.Throws<WrongPassphraseException>(() => PatientRegistry.Open(root, Passphrase), "byte " + at);
        }

        // magic, version, iteration count far too high and too low: refused before the slow derivation
        foreach (int at in new[] { 0, 4, 8, 7 })
        {
            var bad = (byte[])good.Clone();
            bad[at] = (byte)(at == 7 ? 0 : 0x7f);
            File.WriteAllBytes(RegistryFile, bad);
            Assert.Throws<InvalidDataException>(() => PatientRegistry.Open(root, Passphrase), "byte " + at);
        }

        foreach (int length in new[] { 0, 10, 73, good.Length - 1, good.Length - 16 })
        {
            File.WriteAllBytes(RegistryFile, good.Take(length).ToArray());
            // A whole block less still has a valid shape, so only the MAC notices.
            if (length == good.Length - 16) Assert.Throws<WrongPassphraseException>(() => PatientRegistry.Open(root, Passphrase));
            else Assert.Throws<InvalidDataException>(() => PatientRegistry.Open(root, Passphrase), "length " + length);
        }
    }

    [Test]
    public void LostMainFileFallsBackToThePreviousOne()
    {
        var registry = PatientRegistry.Create(root, Passphrase);
        registry.Add("Zoe Quill", Born, 170, 70, false, Side.Left);
        registry.Add("Adam Quill", Born, 170, 70, false, Side.Left);
        File.Delete(RegistryFile);
        Assert.IsTrue(PatientRegistry.Exists(root));
        Assert.Throws<InvalidOperationException>(() => PatientRegistry.Create(root, Passphrase));
        var opened = PatientRegistry.Open(root, Passphrase);
        Assert.AreEqual("Zoe Quill", opened.All.Single().Name);
        opened.Add("Bea Quill", Born, 170, 70, false, Side.Left);
        Assert.AreEqual(2, opened.All.Count);
    }

    [Test]
    public void TwoOpenCopiesCannotOverwriteEachOther()
    {
        var first = PatientRegistry.Create(root, Passphrase);
        var second = PatientRegistry.Open(root, Passphrase);
        first.Add("Zoe Quill", Born, 170, 70, false, Side.Left);
        Assert.Throws<IOException>(() => second.Add("Adam Quill", Born, 170, 70, false, Side.Left));
        Assert.AreEqual(0, second.All.Count, "a failed save must not stay in memory");
    }

    [Test]
    public void SearchMatchAndUpdate()
    {
        var registry = PatientRegistry.Create(root, Passphrase);
        Patient zoe = registry.Add("Zoe Ann Quill", Born, 170, 70, false, Side.Left);
        registry.Add("Zoe Ann Quill", Born.AddDays(1), 160, 60, false, Side.Left);
        registry.Add("Adam Stone", Born, 180, 80, false, Side.Left);

        Assert.AreEqual(2, registry.Search("ann  QUI").Count);
        Assert.AreEqual(3, registry.Search("").Count);
        Assert.AreEqual(3, registry.Search(null).Count);
        Assert.AreEqual(0, registry.Search("nobody").Count);
        Assert.AreEqual(zoe.Id, registry.Match("  zoe  ann QUILL ", Born.AddHours(5)).Single().Id);
        Assert.AreEqual(0, registry.Match("Zoe Quill", Born).Count);

        Patient edited = registry.Match("Zoe Ann Quill", Born).Single();
        edited.Name = "Zoe Stone";
        Assert.AreEqual(1, registry.Search("stone").Count, "nothing changes before Update");
        registry.Update(edited);
        Assert.AreEqual(2, registry.Search("stone").Count);

        Assert.Throws<ArgumentException>(() => registry.Update(new Patient { Id = "P-22222222", Name = "X", DateOfBirth = Born }));
        Assert.Throws<ArgumentException>(() => registry.Add(" ", Born, 170, 70, false, Side.Left));
        Assert.Throws<ArgumentException>(() => registry.Add("X", DateTime.Today.AddDays(1), 170, 70, false, Side.Left));
        Assert.Throws<ArgumentException>(() => registry.Add("X", Born, double.NaN, 70, false, Side.Left));
        Assert.AreEqual(3, registry.All.Count);
    }

    [Test]
    public void NameAndDateOfBirthAreNowhereOnDisk()
    {
        var registry = PatientRegistry.Create(root, Passphrase);
        Patient patient = registry.Add("Zoe Quillfeather", Born, 170, 70, true, Side.Left);
        registry.Update(patient); // so that a .bak with the patient exists
        var store = new SessionStore(root);
        SessionRecord record = Session(patient.Id, new DateTime(2026, 1, 2, 3, 4, 5), new Metric("a", "A", "deg", 1));
        using (SessionWriter writer = store.Begin(record))
        {
            writer.Sample(new FrameInput { Time = 1 });
            writer.Event(1, "target", 2);
        }
        store.Save(record);
        Settings.Save(root, "neck", new Dictionary<string, double> { ["angle"] = 1 });
        string zip = Backup.Zip(root, Path.Combine(root, "backups"));
        ZipFile.ExtractToDirectory(zip, Path.Combine(root, "unzipped"));

        string[] files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
        Assert.AreEqual(2 * 6 + 1, files.Length); // 2 registry, 3 session and 1 settings file, twice, and the zip
        string[] secrets = { "Zoe", "Quillfeather", "1961-07-23", "19610723", "23/07/1961", "07/23/1961", "23.07.1961", registry.ResearchSalt, Passphrase };
        foreach (string file in files)
        {
            byte[] bytes = File.ReadAllBytes(file);
            // One character per byte; UTF-16 text becomes readable once the zero bytes are gone.
            string text = file + new string(bytes.Select(b => (char)b).ToArray());
            string all = text + text.Replace("\0", "");
            foreach (string secret in secrets)
                Assert.Less(all.IndexOf(secret, StringComparison.OrdinalIgnoreCase), 0, secret + " in " + file);
        }
    }

    [TestCase("2000-07-23", "2026-07-22", 25)]
    [TestCase("2000-07-23", "2026-07-23", 26)]
    [TestCase("2000-07-23", "2026-12-30", 26)]
    [TestCase("2000-07-23", "2026-01-01", 25)]
    [TestCase("2004-02-29", "2026-02-28", 21)]
    [TestCase("2004-02-29", "2026-03-01", 22)]
    [TestCase("2004-02-29", "2028-02-29", 24)]
    public void AgeChangesOnTheBirthday(string born, string on, int expected)
    {
        var patient = new Patient { DateOfBirth = DateTime.Parse(born, CultureInfo.InvariantCulture) };
        Assert.AreEqual(expected, patient.AgeAt(DateTime.Parse(on, CultureInfo.InvariantCulture)));
    }

    // ---- Sessions

    [Test]
    public void SessionsRoundTripInOrderAndDamagedOnesAreSkipped()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("th-TH"); // Buddhist calendar: must not reach IDs or files
        var store = new SessionStore(root);
        Assert.AreEqual(0, store.All().Count);
        Assert.AreEqual(0, store.For("P-22222222").Count);

        var time = new DateTime(2026, 3, 4, 15, 6, 7, DateTimeKind.Local);
        SessionRecord late = Session("P-22222222", time);
        SessionRecord sameSecond = Session("P-22222222", time);
        SessionRecord early = Session("P-22222222", time.AddDays(-1), new Metric("yaw", "Yaw", "deg", -12.5));
        SessionRecord other = Session("P-33333333", time.AddDays(-2));
        foreach (SessionRecord r in new[] { late, sameSecond, early, other }) store.Begin(r).Dispose();
        Assert.AreEqual("20260304-150607", late.SessionId);
        Assert.AreEqual("20260304-150608", sameSecond.SessionId);
        Assert.AreEqual(Path.Combine(root, "sessions", "P-22222222", "20260304-150607"), store.FolderOf(late));

        early.PainAfter = null;
        early.Notes = "2026-03-04T00:00:00Z, \"quoted\"\nsecond line";
        early.Parameters["speed"] = 0.1;
        early.Calibration.ArmLengthM = 0.61;
        store.Save(early);

        CollectionAssert.AreEqual(new[] { early.SessionId, late.SessionId, sameSecond.SessionId }, store.For("P-22222222").Select(r => r.SessionId).ToArray());
        Assert.AreEqual(4, store.All().Count);
        SessionRecord read = store.For("P-22222222")[0];
        Assert.AreEqual(time.AddDays(-1), read.StartedLocal);
        Assert.AreEqual(4, read.PainBefore);
        Assert.IsNull(read.PainAfter);
        Assert.AreEqual(early.Notes, read.Notes);
        Assert.AreEqual(0.1, read.Parameters["speed"]);
        Assert.AreEqual(0.61, read.Calibration.ArmLengthM);
        Assert.AreEqual(-12.5, read.Metrics.Single().Value);
        Assert.AreEqual("deg", read.Metrics.Single().Unit);

        // damaged, empty, missing, and filed under another patient
        string lateFile = Path.Combine(store.FolderOf(late), "session.json");
        string good = File.ReadAllText(lateFile);
        foreach (string bad in new[] { "{ \"PatientId\": ", "", "null", "[]", good.Replace("P-22222222", "P-33333333") })
        {
            File.WriteAllText(lateFile, bad);
            Assert.AreEqual(2, store.For("P-22222222").Count, bad);
        }
        File.Delete(lateFile);
        Assert.AreEqual(3, store.All().Count);
    }

    [TestCase("..")]
    [TestCase("P-2222222")]
    [TestCase("P-22222222\n")]
    [TestCase("P-2222/222")]
    [TestCase("P-22222220")]
    [TestCase("p-abcdefgh")]
    [TestCase("")]
    [TestCase(null)]
    public void InvalidIdsNeverBecomePaths(string id)
    {
        var store = new SessionStore(root);
        Assert.Throws<ArgumentException>(() => store.For(id));
        Assert.Throws<ArgumentException>(() => store.Begin(Session(id, DateTime.Now)));
        SessionRecord record = Session("P-22222222", DateTime.Now);
        record.SessionId = id;
        Assert.Throws<ArgumentException>(() => store.FolderOf(record));
        Assert.Throws<ArgumentException>(() => store.Save(record));
        Assert.AreEqual(0, Directory.GetFileSystemEntries(root).Length);
    }

    static string ReadShared(string path)
    {
        using (var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
            return reader.ReadToEnd();
    }

    [Test]
    public void WriterSavesWhileRunningAndIgnoresCallsAfterDispose()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE"); // decimal comma
        var store = new SessionStore(root);
        SessionRecord record = Session("P-22222222", DateTime.Now);
        SessionWriter writer = store.Begin(record);
        string motion = Path.Combine(store.FolderOf(record), "motion.csv"), events = Path.Combine(store.FolderOf(record), "events.csv");

        var input = new FrameInput
        {
            Time = 1.5,
            DeltaTime = 0.0125,
            Head = new Pose(new Vector3(-0.25f, 1.2f, float.NaN), new Quaternion(0, 0, 0, 1)),
            Right = new HandInput { Tracked = true, Pose = new Pose(new Vector3(0.5f, 1, 0), new Quaternion(0, 0, 0, 1)), Trigger = 0.5f }
        };
        writer.Sample(input);
        writer.Event(1.25, "=target,hit", -2.5);
        Thread.Sleep(1100);
        writer.Sample(input);

        // Still open, as after a crash of the app.
        string[] rows = Lines(ReadShared(motion));
        Assert.AreEqual(3, rows.Length);
        Assert.AreEqual(29, rows[0].Split(',').Length);
        Assert.AreEqual("1.5000,0.01250,-0.25000,1.20000,,0.000000,0.000000,0.000000,1.000000," +
                        "0,,,,,,,,0.000,0.000," +
                        "1,0.50000,1.00000,0.00000,0.000000,0.000000,0.000000,1.000000,0.500,0.000", rows[1]);
        CollectionAssert.AreEqual(new[] { "time_s,event,value", "1.25,\"'=target,hit\",-2.5" }, Lines(ReadShared(events)));

        writer.Sample(input);
        writer.Dispose();
        writer.Dispose();
        writer.Sample(input);
        writer.Event(2, "late", 1);
        Assert.AreEqual(4, Lines(File.ReadAllText(motion)).Length);
        Assert.AreEqual(2, Lines(File.ReadAllText(events)).Length);
    }

    // ---- Exports

    [Test]
    public void ClinicalCsvHasOneRowPerMetricInAnyCulture()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
        SessionRecord full = Session("P-22222222", new DateTime(2026, 3, 4, 15, 6, 7),
            new Metric("yaw", "Yaw, left", "deg", -12.5), new Metric("gap", "Gap", "", double.NaN));
        full.SessionId = "20260304-150607";
        full.Notes = "=HYPERLINK(\"x\")\r\nline 2";
        SessionRecord empty = Session("P-33333333", new DateTime(2026, 3, 5));
        empty.SessionId = "20260305-000000";
        string csv = Export.ClinicalCsv(new[] { full, empty });

        const string start = "P-22222222,20260304-150607,2026-03-04T15:06:07,neck,0.1,65,170.5,70,Left,61.5,Completed,4,3,,,";
        const string notes = ",\"'=HYPERLINK(\"\"x\"\")\r\nline 2\"\r\n";
        Assert.AreEqual(
            "patient_id,session_id,started,module_id,module_version,age_years,height_cm,weight_kg,affected_side,active_seconds," +
            "stop_reason,pain_before,pain_after,dizziness_before,dizziness_after,metric_key,metric_label,value,unit,notes\r\n" +
            start + "yaw,\"Yaw, left\",-12.5,deg" + notes +
            start + "gap,Gap,," + notes +
            "P-33333333,20260305-000000,2026-03-05T00:00:00,neck,0.1,65,170.5,70,Left,61.5,Completed,4,3,,,,,,,\r\n", csv);
    }

    [TestCase("=1+1", "'=1+1")]
    [TestCase("+1", "'+1")]
    [TestCase("-1", "'-1")]
    [TestCase("@SUM(A1)", "'@SUM(A1)")]
    [TestCase("  =1+1", "'  =1+1")]
    [TestCase("\t=1", "'\t=1")]
    [TestCase("pain - better", "pain - better")]
    [TestCase("ok;=1+1", "\"ok,=1+1\"")]
    [TestCase("a \"b\"", "\"a \"\"b\"\"\"")]
    public void TextCannotBecomeAFormula(string typed, string cell)
    {
        SessionRecord record = Session("P-22222222", new DateTime(2026, 3, 4));
        record.Notes = typed;
        StringAssert.EndsWith("," + cell + "\r\n", Export.ClinicalCsv(new[] { record }));
    }

    [Test]
    public void ResearchCsvHasConsentingPatientsOnlyAndNoIdentifiers()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
        var yes = new Patient { Id = "P-22222222", Name = "Zoe Quill", DateOfBirth = Born, ResearchConsent = true };
        var no = new Patient { Id = "P-33333333", Name = "Adam Stone", DateOfBirth = Born, ResearchConsent = false };
        SessionRecord second = Session(yes.Id, new DateTime(2026, 3, 11, 0, 30, 0), new Metric("yaw", "Label Zoe", "deg", -12.5));
        SessionRecord first = Session(yes.Id, new DateTime(2026, 3, 4, 23, 30, 0));
        first.AgeYears = 90;
        second.AgeYears = 91; // the age at the first session is used on every row
        second.Parameters["speed"] = 0.5;
        second.Notes = "Zoe said hello";
        second.StopReason = "Stopped by Zoe";
        SessionRecord unknown = Session("P-44444444", new DateTime(2026, 3, 4));
        SessionRecord refused = Session(no.Id, new DateTime(2026, 3, 4));
        refused.HeightCm = 199;
        string csv = Export.ResearchCsv(new[] { yes, no }, new[] { second, refused, unknown, first }, "salt");

        string id;
        using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("salt")))
            id = "R-" + string.Concat(hmac.ComputeHash(Encoding.UTF8.GetBytes(yes.Id)).Take(5).Select(b => b.ToString("x2")));
        CollectionAssert.AreEqual(new[]
        {
            "research_id,age_years,height_cm,weight_kg,affected_side,session_number,days_since_first_session,module_id,module_version," +
            "active_seconds,pain_before,pain_after,dizziness_before,dizziness_after,interrupted,metric_key,value,unit",
            id + ",90+,170.5,70,Left,1,0,neck,0.1,62,4,3,,,0,,,",
            id + ",90+,170.5,70,Left,2,7,neck,0.1,62,4,3,,,0,yaw,-12.5,deg",
            id + ",90+,170.5,70,Left,2,7,neck,0.1,62,4,3,,,0,param:speed,0.5,"
        }, Lines(csv));
        foreach (string secret in new[] { "Zoe", "Quill", "Adam", "Stone", "1961", "2026", "P-", "199" })
            StringAssert.DoesNotContain(secret, csv);

        yes.ResearchConsent = false; // withdrawn: the earlier sessions leave the export as well
        Assert.AreEqual(1, Lines(Export.ResearchCsv(new[] { yes, no }, new[] { first, second }, "salt")).Length);
        Assert.Throws<ArgumentException>(() => Export.ResearchCsv(new[] { yes }, new[] { first }, ""));
    }

    [Test]
    public void ReportIsEscapedSelfContainedAndLimitsHistory()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
        var now = new DateTime(2026, 3, 20, 10, 0, 0);
        SessionRecord session = Session("P-22222222", now, new Metric("yaw", "<b>Yaw</b>", "deg", -12.5));
        session.SessionId = "20260320-100000";
        session.Notes = "<script>alert('x')</script> & more";
        session.StopReason = "\"><img src=x>";
        session.Parameters["speed"] = 0.5;
        var history = new List<SessionRecord> { session };
        for (int day = 1; day <= 8; day++)
        {
            SessionRecord old = Session("P-22222222", now.AddDays(-day), new Metric("yaw", "Yaw", "deg", day));
            old.SessionId = old.StartedLocal.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            history.Add(old);
        }
        SessionRecord otherModule = Session("P-22222222", new DateTime(2026, 2, 1));
        otherModule.ModuleId = "reach";
        history.Add(otherModule);
        history.Add(Session("P-33333333", new DateTime(2026, 2, 2)));
        history.Add(Session("P-22222222", new DateTime(2026, 4, 1)));

        string html = Report.Html(session, "Zoe <Quill>", history);
        StringAssert.Contains("(prototype, not a medical device)</title>", html);
        StringAssert.Contains("Zoe &lt;Quill&gt;", html);
        StringAssert.Contains("&lt;script&gt;", html);
        StringAssert.Contains("NEEDS CLINICIAN REVIEW", html);
        StringAssert.Contains("-12.5 deg", html);
        StringAssert.Contains("1 min 2 s", html);
        foreach (string bad in new[] { "<script", "<img", "<b>Yaw", "http://", "https://", "url(", "@import" })
            StringAssert.DoesNotContain(bad, html);
        StringAssert.Contains("2026-03-14 10:00", html); // sixth
        foreach (string absent in new[] { "2026-03-13", "2026-02-01", "2026-02-02", "2026-04-01" })
            StringAssert.DoesNotContain(absent, html);

        Assert.AreEqual(Report.Html(session, null, null), Report.Html(session, " ", history.Take(1).ToList()));
        StringAssert.DoesNotContain("<th>Patient</th>", Report.Html(session, null, null));
    }

    // ---- Settings, backup, data folder

    [Test]
    public void SettingsSurviveMissingAndDamagedFiles()
    {
        Assert.AreEqual(0, Settings.Load(root, "neck").Count);
        Settings.Save(root, "neck", new Dictionary<string, double> { ["Angle"] = -1.5 });
        Settings.Save(root, "neck", new Dictionary<string, double> { ["Angle"] = -2.5, ["speed"] = 0.1 });
        CollectionAssert.AreEquivalent(new Dictionary<string, double> { ["Angle"] = -2.5, ["speed"] = 0.1 }, Settings.Load(root, "neck"));
        foreach (string bad in new[] { "{ \"Angle\": ", "", "null", "[1]", "{ \"Angle\": \"x\" }" })
        {
            File.WriteAllText(Path.Combine(root, "settings", "neck.json"), bad);
            Assert.AreEqual(0, Settings.Load(root, "neck").Count, bad);
        }
        foreach (string name in new[] { "../neck", "a/b", "a\\b", "C:x", "", null, ".." })
        {
            Assert.Throws<ArgumentException>(() => Settings.Load(root, name));
            Assert.Throws<ArgumentException>(() => Settings.Save(root, name, new Dictionary<string, double>()));
        }
    }

    [Test]
    public void BackupHoldsDataButNoBackupsOrExports()
    {
        Settings.Save(root, "neck", new Dictionary<string, double> { ["angle"] = 1 });
        Directory.CreateDirectory(Path.Combine(root, "identity"));
        File.WriteAllBytes(RegistryFile, new byte[] { 1, 2, 3 });
        File.WriteAllText(RegistryFile + ".tmp", "unfinished");
        Directory.CreateDirectory(Path.Combine(root, "exports"));
        File.WriteAllText(Path.Combine(root, "exports", "clinical.csv"), "x");
        string backups = Path.Combine(root, "backups");
        var store = new SessionStore(root);
        SessionRecord record = Session("P-22222222", new DateTime(2026, 3, 4));
        string second;
        using (store.Begin(record)) // files of a running session are open
        {
            Assert.AreNotEqual(Backup.Zip(root, backups), second = Backup.Zip(root, backups));
        }

        using (ZipArchive zip = ZipFile.OpenRead(second))
        {
            const string session = "sessions/P-22222222/20260304-000000/";
            CollectionAssert.AreEquivalent(new[]
            {
                "identity/patients.bin", "settings/neck.json", session + "session.json", session + "motion.csv", session + "events.csv"
            }, zip.Entries.Select(e => e.FullName).ToArray());
            Assert.AreEqual(3, zip.GetEntry("identity/patients.bin").Length);
        }
        Assert.AreEqual(2, Directory.GetFiles(backups).Length, "no unfinished files");
        Assert.Throws<ArgumentException>(() => Backup.Zip(root, Path.Combine(root, "sessions", "backups")));
    }

    [Test]
    public void DataFolderComesFromDatapathOnlyIfAbsolute()
    {
        string standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PhysioVR", "Data");
        Assert.AreEqual(standard, DataRoot.Resolve(root));
        string file = Path.Combine(root, "datapath.txt");
        File.WriteAllText(file, "\r\n   \r\n  D:\\Clinic data \r\nE:\\ignored\r\n");
        Assert.AreEqual("D:\\Clinic data", DataRoot.Resolve(root));
        foreach (string bad in new[] { "", "data", "..\\data", "\\data", "D:data", "D:\\a|b\r\nD:\\second" })
        {
            File.WriteAllText(file, bad);
            Assert.AreEqual(standard, DataRoot.Resolve(root), bad);
        }
    }
}
