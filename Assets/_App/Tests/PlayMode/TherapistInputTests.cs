using System.Collections;
using NUnit.Framework;
using PhysioVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;

public class TherapistInputTests : InputTestFixture
{
    [UnityTest]
    public IEnumerator ControllerTriggerCannotPressStartButMouseCan()
    {
        InputSystem.RegisterLayout(@"{ ""name"": ""FakeController"", ""extend"": ""XRController"",
            ""controls"": [ { ""name"": ""trigger"", ""layout"": ""Button"" },
                              { ""name"": ""devicePosition"", ""layout"": ""Vector3"" },
                              { ""name"": ""deviceRotation"", ""layout"": ""Quaternion"" } ] }");
        var controller = InputSystem.AddDevice("FakeController");
        var trigger = (ButtonControl)controller["trigger"];
        var mouse = InputSystem.AddDevice<Mouse>();

        var session = new SessionControl();
        session.SetTracking(true);
        session.SetPatientStop(true);
        session.SetModuleReady(true);
        var camera = new GameObject("Head").AddComponent<Camera>();
        var screen = TherapistScreen.Create(session, camera);
        yield return null;
        yield return null;

        // The controller is used first, as when a patient is already holding it.
        Set((Vector3Control)controller["devicePosition"], new Vector3(0.2f, 1f, 0.3f));
        Press(trigger);
        yield return null;
        Release(trigger);
        yield return null;

        var start = (RectTransform)GameObject.Find("Start therapy").transform;
        Set(mouse.position, (Vector2)start.TransformPoint(start.rect.center));
        yield return null;

        Press(trigger);
        yield return null;
        Release(trigger);
        yield return null;
        Assert.AreEqual(SessionState.Waiting, session.State, "a patient trigger started the session");

        Press(mouse.leftButton);
        yield return null;
        Release(mouse.leftButton);
        yield return null;
        Assert.AreEqual(SessionState.Running, session.State, "the therapist's mouse did not start it");

        Object.Destroy(screen.gameObject);
        Object.Destroy(camera.gameObject);
    }
}
