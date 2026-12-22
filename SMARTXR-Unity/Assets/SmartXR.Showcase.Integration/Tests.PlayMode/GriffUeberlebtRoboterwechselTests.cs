using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Interaction;
using SmartXR.Kinematics.Drives;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace SmartXR.Showcase.Integration.Tests
{
    /// <summary>
    /// Befund aus dem Windows-Build vom 26.11.: "der wechsel von so101 zu
    /// kr10 hinterlaesst ein greifer gizmo/drag object, zumindest wenn man den
    /// so101 daran zuvor gedraggt hat". Am Stand "Robot library": Griff
    /// packen, ziehen, loslassen, Roboter wechseln. Danach darf an der Buehne
    /// kein Griff und kein Geist des alten Roboters stehen.
    ///
    /// Gepackt wird ueber die Ereignisse des Griffs (selectEntered/Exited),
    /// also genau das, was TcpTargetGrab beim Greifen tut; ein echter
    /// Interaktor ist dafuer nicht noetig.
    /// </summary>
    public class GriffUeberlebtRoboterwechselTests
    {
        private GameObject schau;
        private GameObject betrachter;

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
        }

        [UnityTest]
        public IEnumerator NachZiehenUndWechselBleibtNichtsZurueck()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return ShowcaseRobots.Load();
            betrachter = new GameObject("Betrachter", typeof(Camera)) { tag = "MainCamera" };
            schau = new GameObject("SMART-XR Schau");
            var fs = schau.AddComponent<FeatureShowcase>();
            for (int i = 0; i < 10; i++) yield return null;

            ShowcaseStation stand = null;
            foreach (ShowcaseStation s in fs.Stations)
                if (s.Title == "Robot library") stand = s;
            Assert.NotNull(stand, "Station 'Robot library' not found.");
            betrachter.transform.position = stand.Root.position;
            float bis = Time.realtimeSinceStartup + 5f;
            while (!stand.IsAwake && Time.realtimeSinceStartup < bis) yield return null;
            for (int i = 0; i < 10; i++) yield return null;

            RobotController alt = stand.Stage.GetComponentInChildren<RobotController>();
            if (alt == null) Assert.Ignore("No robot model in this project; nothing to grab.");
            TcpTargetGrab griff = alt.GetComponent<TcpTargetGrab>();
            Assert.NotNull(griff, "The robot got no grab handle.");
            Assert.NotNull(alt.TcpTarget, "No target to grab.");
            var interactable = alt.TcpTarget.GetComponent<XRGrabInteractable>();
            Assert.NotNull(interactable);
            Assert.IsFalse(interactable.throwOnDetach, "A kinematic handle must not be thrown.");
            string altName = alt.name;

            // Packen, ein Stueck ziehen (weiter als der Arm reicht, damit die
            // Vorschau ihren Geist zeigt), loslassen.
            interactable.selectEntered.Invoke(new SelectEnterEventArgs());
            Vector3 start = alt.TcpTarget.position;
            for (int i = 1; i <= 30; i++)
            {
                alt.TcpTarget.position = start + new Vector3(0f, 0.05f * i, 0.03f * i);
                yield return null;
            }
            interactable.selectExited.Invoke(new SelectExitEventArgs());
            yield return null;
            Assert.AreEqual(RobotController.Mode.Tcp, alt.ControlMode, "Grabbing did not switch to tool point mode.");
            List<Transform> vorher = Reste(altName);
            Assert.IsNotEmpty(vorher, "Neither handle nor ghost found before the switch; the test sees nothing.");

            Button weiter = null;
            foreach (Button b in stand.Root.GetComponentsInChildren<Button>(true))
                if (b.name == "Knopf Next robot") weiter = b;
            Assert.NotNull(weiter);
            weiter.onClick.Invoke();
            for (int i = 0; i < 10; i++) yield return null;

            var danach = new List<string>();
            foreach (Transform r in vorher)
                if (r != null) danach.Add(r.name + (r.gameObject.activeInHierarchy ? " (visible)" : ""));
            Assert.IsEmpty(danach, "Left over after the robot switch: " + string.Join(", ", danach));
        }

        // Griff und Geist eines Roboters heissen "<Roboter> – TCP-Ziel" und
        // "<Roboter> – Vorschau" (RobotController.EnsureTarget, TcpPreview).
        // Gemerkt werden die Objekte selbst: Nach dem Wechsel muss jedes davon
        // zerstoert sein, auch ausserhalb der Buehne (XRI haengt Gegriffenes aus).
        private static List<Transform> Reste(string roboter)
        {
            var liste = new List<Transform>();
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!t.name.StartsWith(roboter + " ")) continue;
                if (t.name.EndsWith("TCP-Ziel") || t.name.EndsWith("Vorschau")) liste.Add(t);
            }
            return liste;
        }
    }
}
