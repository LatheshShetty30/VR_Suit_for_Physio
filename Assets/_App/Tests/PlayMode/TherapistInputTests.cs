using System.Collections;
using NUnit.Framework;
using PhysioVR.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using UnityEngine.UI;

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
        session.SetSetupComplete(true);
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

    // UGUI's InputField reaches for the old input class, which this project has switched off.
    // Unity fails the test if focusing or drawing the box logs an exception.
    [UnityTest]
    public IEnumerator ATextBoxCanBeFocusedAndEditedWithoutErrors()
    {
        var mouse = InputSystem.AddDevice<Mouse>();
        var camera = new GameObject("Head").AddComponent<Camera>();
        var screen = TherapistScreen.Create(new SessionControl(), camera);

        var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(screen.GetComponentInChildren<Canvas>().transform, false);
        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
        text.transform.SetParent(box.transform, false);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var field = box.AddComponent<InputField>();
        field.textComponent = text;
        var rect = (RectTransform)box.transform;
        rect.sizeDelta = new Vector2(400, 60);
        yield return null;
        yield return null;

        Set(mouse.position, (Vector2)rect.TransformPoint(rect.rect.center));
        yield return null;
        Press(mouse.leftButton);
        yield return null;
        Release(mouse.leftButton);
        for (int i = 0; i < 5; i++) yield return null;
        Assert.IsTrue(field.isFocused);

        field.ProcessEvent(new Event { type = EventType.KeyDown, character = 'a' });
        field.ForceLabelUpdate();
        yield return null;
        Assert.AreEqual("a", field.text);

        Object.Destroy(screen.gameObject);
        Object.Destroy(camera.gameObject);
    }
}
