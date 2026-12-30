using System.Collections;
using System.Linq;
using NUnit.Framework;
using PhysioVR.Contracts;
using PhysioVR.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class ModuleTests
{
    [UnityTest]
    public IEnumerator EveryModuleLoadsAndShowsOnlyDuringASession()
    {
        var host = new GameObject("Host").AddComponent<ModuleHost>();
        Assert.GreaterOrEqual(host.Modules.Count, 5);
        CollectionAssert.AllItemsAreUnique(host.Modules.Select(m => m.id));
        var eyes = new Pose(new Vector3(0, 1.2f, 0), Quaternion.Euler(30, 90, 0));

        foreach (var definition in host.Modules)
        {
            host.Select(definition);
            for (int i = 0; i < 600 && !host.Ready; i++) yield return null;
            Assert.IsTrue(host.Ready, definition.id);

            var module = SceneManager.GetSceneByName(definition.sceneName).GetRootGameObjects()
                .Select(root => root.GetComponent<StaticSceneModule>()).First(m => m != null);
            Assert.IsFalse(module.Visible, "hidden until the therapist starts");

            host.Follow(SessionState.Running, eyes);
            Assert.IsTrue(module.Visible);
            Assert.AreEqual(eyes.position, module.transform.position);
            Assert.AreEqual(90f, module.transform.eulerAngles.y, 0.01f, "turned to face the patient");
            Assert.AreEqual(0f, module.transform.eulerAngles.x, 0.01f, "stays level");

            host.Follow(SessionState.Paused, eyes);
            Assert.IsTrue(module.Visible);
            host.Follow(SessionState.Stopped, eyes);
            Assert.IsFalse(module.Visible);
            host.Follow(SessionState.Waiting, eyes);
        }
        Object.Destroy(host.gameObject);
    }
}
