using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Am Stand "Inverse kinematics" folgt der Arm dem gehaltenen Ziel live,
    /// Bild fuer Bild, und bleibt auch ohne exakte Loesung so nah dran, wie
    /// die Gelenkgrenzen es erlauben.
    ///
    /// Befund aus der Brille: *"bei der ik gerne auch live folgen so wie der
    /// so101"*. Gegriffen wird hier ueber <see cref="IkTargetHook"/>, wie es
    /// die XRI-Schicht tut; bewegt wird das Ziel von Hand.
    /// </summary>
    public class IkStandFolgtLiveTests
    {
        private GameObject schau;
        private GameObject betrachter;
        private IkTargetHook haken;

        private void Fangen(IkTargetHook h)
        {
            if (h.Station.Title == "Inverse kinematics") haken = h;
        }

        [TearDown]
        public void Aufraeumen()
        {
            IkTargetHook.Created -= Fangen;
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
            ShowcaseChain.ResetFrames();
        }

        [UnityTest]
        public IEnumerator ArmFolgtDemGehaltenenZielLive()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return ShowcaseRobots.Load();

            IkTargetHook.Created += Fangen;
            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            yield return null;
            Assert.IsNotNull(haken, "Der IK-Stand meldet sein Ziel nicht.");

            ShowcaseStation stand = haken.Station;
            betrachter.transform.position = stand.Root.position;
            for (int f = 0; f < 20; f++) yield return null;
            Assert.IsTrue(stand.IsAwake);

            Transform ziel = haken.Target;
            Transform geist = null;
            foreach (Transform t in stand.Stage.GetComponentsInChildren<Transform>(true))
                if (t.name == "Flansch-Geist") geist = t;
            Assert.IsNotNull(geist, "Kein Flansch-Geist am IK-Stand.");

            haken.Grab();
            // Wie XRGrabInteractable.Grab: das Gegriffene aus der Buehne aushaengen.
            ziel.SetParent(null, true);
            yield return null;
            Assert.IsTrue(stand.Paused, "Greifen haelt die Bahn an.");

            // Kleine Schritte von einer erreichbaren Lage aus: Der Geist muss in
            // jedem Bild beim Ziel sein, nicht erst nach dem Loslassen.
            float groesste = 0f;
            Vector3 richtung = (stand.Root.position - ziel.position);
            richtung.y = 0f;
            richtung = richtung.normalized;
            for (int i = 0; i < 10; i++)
            {
                ziel.position += richtung * 0.01f + Vector3.up * 0.005f;
                yield return null;
                groesste = Mathf.Max(groesste, Vector3.Distance(ziel.position, geist.position));
            }
            Debug.Log($"[IK live] groesster Abstand Ziel-Flansch beim Ziehen: {groesste * 1000f:F1} mm");
            Assert.Less(groesste, 0.005f, "Der Arm folgt dem gehaltenen Ziel nicht Bild fuer Bild.");

            // Weit hinaus: keine exakte Loesung. Der Arm streckt sich hin.
            Vector3 vorher = geist.position;
            ziel.position += richtung * -2.5f;
            for (int f = 0; f < 3; f++) yield return null;
            string tafel = stand.ReadoutText;
            Debug.Log($"[IK live] ausser Reichweite: {tafel}");
            StringAssert.Contains("closest posture", tafel);
            Assert.Greater(Vector3.Distance(vorher, geist.position), 0.05f,
                           "Ausser Reichweite blieb der Arm stehen, statt sich zum Ziel zu strecken.");
            Assert.Less(Vector3.Distance(geist.position, ziel.position),
                        Vector3.Distance(vorher, ziel.position),
                        "Der Arm muss naeher am Ziel stehen als vorher.");

            ziel.SetParent(stand.Stage, true);
            haken.Release();
        }

        /// <summary>
        /// Befund aus dem Windows-Player: Beim Ziehen stand der Arm fast
        /// gestreckt und bewegte sich kaum, beim Loslassen sprang er in die
        /// richtige Haltung. XRGrabInteractable haengt das Ziel beim Greifen
        /// aus der Buehne aus; der Stand las die lokale Lage und loeste damit
        /// fuer die Weltlage. Hier wird das Aushaengen nachgestellt und das
        /// Ziel ueber eine Folge erreichbarer Posen gezogen: In jedem Bild
        /// muss der TCP binnen 1 mm am Ziel sein, und das Loslassen darf
        /// nichts mehr bewegen.
        /// </summary>
        [UnityTest]
        public IEnumerator ArmFolgtAusgehaengtemZielInJedemBild()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return ShowcaseRobots.Load();

            IkTargetHook.Created += Fangen;
            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            yield return null;
            Assert.IsNotNull(haken, "Der IK-Stand meldet sein Ziel nicht.");

            ShowcaseStation stand = haken.Station;
            betrachter.transform.position = stand.Root.position;
            for (int f = 0; f < 20; f++) yield return null;
            Assert.IsTrue(stand.IsAwake);
            Assert.Greater(stand.Stage.position.magnitude, 0.5f,
                           "Der Stand muss abseits des Ursprungs stehen, sonst faellt Welt gegen lokal nicht auf.");

            Transform ziel = haken.Target;
            Transform geist = null;
            foreach (Transform t in stand.Stage.GetComponentsInChildren<Transform>(true))
                if (t.name == "Flansch-Geist") geist = t;
            Assert.IsNotNull(geist, "Kein Flansch-Geist am IK-Stand.");

            // Erreichbare Posen: die, die der Arm auf seiner Bahn wirklich
            // einnimmt (Flansch-Geist), einige Sekunden lang aufgezeichnet.
            var bahn = new List<Pose>();
            float bis = Time.time + 3f;
            while (Time.time < bis)
            {
                yield return null;
                var p = new Pose(geist.position, geist.rotation);
                if (bahn.Count == 0 || Vector3.Distance(bahn[bahn.Count - 1].position, p.position) > 0.01f)
                    bahn.Add(p);
            }
            Assert.Greater(bahn.Count, 10, "Die Bahn hat sich kaum bewegt.");

            // Greifen wie XRI: aushaengen, dann ziehen.
            ziel.SetPositionAndRotation(bahn[0].position, bahn[0].rotation);
            haken.Grab();
            ziel.SetParent(null, true);
            for (int f = 0; f < 3; f++) yield return null;

            float groesste = 0f;
            int bilder = 0;
            for (int k = 1; k < bahn.Count; k++)
            {
                for (int s = 1; s <= 3; s++)
                {
                    float a = s / 3f;
                    ziel.SetPositionAndRotation(
                        Vector3.Lerp(bahn[k - 1].position, bahn[k].position, a),
                        Quaternion.Slerp(bahn[k - 1].rotation, bahn[k].rotation, a));
                    yield return null;
                    bilder++;
                    groesste = Mathf.Max(groesste, Vector3.Distance(ziel.position, geist.position));
                }
            }
            Debug.Log($"[IK live] ausgehaengt, {bilder} Bilder, groesster Abstand Ziel-TCP: {groesste * 1000f:F2} mm");
            Assert.Less(groesste, 0.001f,
                        "Beim Ziehen muss der TCP in jedem Bild am Ziel sein, nicht erst nach dem Loslassen.");

            // Ausser Reichweite: die naechste Haltung, kein Stehenbleiben.
            Vector3 vorher = geist.position;
            Vector3 hinaus = ziel.position - stand.Stage.position;
            hinaus.y = 0f;
            ziel.position += hinaus.normalized * 2.5f;
            for (int f = 0; f < 3; f++) yield return null;
            StringAssert.Contains("closest posture", stand.ReadoutText);
            Assert.Less(Vector3.Distance(geist.position, ziel.position),
                        Vector3.Distance(vorher, ziel.position),
                        "Ausser Reichweite muss der Arm naeher am Ziel stehen als vorher.");

            // Zurueck auf eine erreichbare Pose, dann loslassen wie XRI
            // (wieder unter die Buehne): Es darf nichts mehr springen.
            Pose letzte = bahn[bahn.Count - 1];
            ziel.SetPositionAndRotation(letzte.position, letzte.rotation);
            for (int f = 0; f < 3; f++) yield return null;
            Assert.Less(Vector3.Distance(ziel.position, geist.position), 0.001f);
            Vector3 vorLoslassen = geist.position;
            ziel.SetParent(stand.Stage, true);
            haken.Release();
            for (int f = 0; f < 3; f++) yield return null;
            Assert.Less(Vector3.Distance(vorLoslassen, geist.position), 0.001f,
                        "Beim Loslassen sprang der Arm.");
        }
    }
}
