using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Core;
using PhysioVR.Storage;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class ModuleTests
{
    [UnityTest]
    public IEnumerator EveryModuleRunsASessionThatIsSaved()
    {
        var root = Path.Combine(Path.GetTempPath(), "PhysioVR-test-" + Guid.NewGuid().ToString("N"));
        var host = new GameObject("Host").AddComponent<ModuleHost>();
        var clinic = new Clinic(root);
        Assert.IsNull(clinic.Unlock("test-passphrase", "test-passphrase"));
        var form = new PatientForm
        {
            Name = "Test Person", DateOfBirth = "1980-01-01", Height = "170", Weight = "70", AffectedSide = Side.Left,
        };
        Assert.IsNull(clinic.SavePatient(form, null, false));
        Assert.GreaterOrEqual(host.Modules.Count, 5);
        CollectionAssert.AllItemsAreUnique(host.Modules.Select(m => m.id));
        var eyes = new Pose(new Vector3(0, 1.2f, 0), Quaternion.Euler(30, 90, 0));
        int sessions = 0;

        foreach (var definition in host.Modules)
        {
            host.Select(definition);
            for (int i = 0; i < 600 && !host.Ready; i++) yield return null;
            Assert.IsTrue(host.Ready, definition.id);
            var module = (ModuleBehaviour)host.Module;
            Assert.IsNull(module.Content, definition.id + ": nothing is shown before the therapist starts");
            Assert.LessOrEqual(module.Parameters.Count, 9, definition.id); // what fits on the Exercise tab
            CollectionAssert.AllItemsAreUnique(module.Parameters.Select(p => p.Key));
            foreach (var spec in module.Parameters)
                Assert.That(spec.Default, Is.InRange(spec.Min, spec.Max), definition.id + " " + spec.Key);

            clinic.UseModule(definition.id, module.Parameters);
            var control = new SessionControl();
            var runner = new SessionRunner(control, clinic.Store);
            SessionPlan Plan() => new SessionPlan
            {
                Patient = clinic.Patient,
                Module = module,
                ModuleId = definition.id,
                ModuleVersion = definition.version,
                ModuleTitle = definition.title,
                AppVersion = "test",
                Context = new ModuleContext { Parameters = clinic.AllParameters() },
                Limits = Limits(),
            };
            SessionLimits Limits()
            {
                var limits = clinic.Limits;
                limits.CountdownSeconds = 0.5;
                return limits;
            }
            control.SetTracking(true);
            control.SetPatientStop(true);
            control.SetSetupComplete(true);
            Assert.IsTrue(control.Start(Actor.Therapist));
            runner.Frame(Frame(eyes, 0), Plan);
            Assert.IsNull(module.Content, definition.id + ": nothing is shown during the countdown");
            for (int i = 1; i <= 40; i++)
            {
                control.Tick(1.0 / 72);
                runner.Frame(Frame(eyes, 0), Plan);
            }

            Assert.IsNull(runner.Error, definition.id);
            Assert.IsFalse(runner.CountingDown);
            Assert.AreEqual(Frame(eyes, 0).Head.position.y, module.transform.position.y, 0.001f);
            Assert.AreEqual(90f, module.transform.eulerAngles.y, 0.1f, "turned to face the patient");
            Assert.AreEqual(0f, module.transform.eulerAngles.x, 0.01f, "stays level");

            for (int i = 1; i <= 150; i++)
            {
                control.Tick(1.0 / 72);
                runner.Frame(Frame(eyes, i), Plan);
                if (i % 50 == 0) yield return null;
            }
            Assert.IsNull(runner.Error, definition.id);
            var renderers = module.GetComponentsInChildren<Renderer>(true);
            Assert.IsNotEmpty(renderers, definition.id);
            foreach (var renderer in renderers)
                Assert.IsNotNull(renderer.sharedMaterial, definition.id + " " + renderer.name);

            int drawn = module.GetComponentsInChildren<Renderer>().Length;
            control.Pause(Actor.Therapist);
            runner.Frame(Frame(eyes, 151), Plan);
            // The pause message is straight ahead: anything of the exercise still drawn could hide it.
            Assert.IsEmpty(module.GetComponentsInChildren<Renderer>(), definition.id + ": hidden while paused");
            control.Resume(Actor.Therapist);
            runner.Frame(Frame(eyes, 152), Plan);
            Assert.AreEqual(drawn, module.GetComponentsInChildren<Renderer>().Length, definition.id + ": back after resume");
            control.Stop(Actor.Patient);
            runner.Frame(Frame(eyes, 153), Plan);
            yield return null;

            Assert.IsNull(runner.Error, definition.id);
            Assert.IsNull(module.Content, definition.id + ": content is removed after the session");
            var saved = clinic.Store.For(clinic.Patient.Id);
            Assert.AreEqual(++sessions, saved.Count, definition.id);
            var record = saved.Single(s => s.ModuleId == definition.id);
            Assert.AreEqual("Stopped by patient", record.StopReason);
            Assert.Greater(record.ActiveSeconds, 1.5);
            Assert.IsNotEmpty(record.Metrics, definition.id);
            CollectionAssert.AllItemsAreUnique(record.Metrics.Select(m => m.Key));
            var motion = Path.Combine(clinic.Store.FolderOf(record), "motion.csv");
            Assert.Greater(File.ReadAllLines(motion).Length, 10, definition.id);
            runner.Close();
        }

        Object.Destroy(host.gameObject);
        Directory.Delete(root, true);
    }

    // A head that sways and turns a little, with both hands tracked in front of the chest.
    static FrameInput Frame(Pose eyes, int i)
    {
        float wave = Mathf.Sin(i / 72f * Mathf.PI);
        var facing = ModuleBehaviour.LevelYaw(eyes.rotation);
        HandInput Hand(float x) => new HandInput
        {
            Tracked = true,
            Pose = new Pose(eyes.position + facing * new Vector3(x, -0.4f + 0.05f * wave, 0.35f), facing),
        };
        return new FrameInput
        {
            Time = i / 72.0,
            DeltaTime = 1.0 / 72,
            Head = new Pose(eyes.position + facing * new Vector3(0.02f * wave, 0, 0), eyes.rotation * Quaternion.Euler(0, 8 * wave, 0)),
            Left = Hand(-0.2f),
            Right = Hand(0.2f),
        };
    }
}
