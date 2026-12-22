using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using SmartXR.Blocks;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Jeder Stand der Schau ist ein Baustein (<see cref="FeatureBlock"/>)
    /// mit der Naehe als Aktivierung (<see cref="ShowcaseActivation"/>).
    ///
    /// Befund aus dem Konzept (G8): Ein schlafender Stand war nur
    /// unsichtbar, seine Collider, Trigger und Griffe blieben greifbar. Jetzt
    /// sperrt der Baustein die Buehne, solange er nicht aktiv ist. Und die
    /// Aktivierung laesst sich entfernen, ohne den Stand anzufassen: Er ist
    /// dann immer an.
    /// </summary>
    public class StandAlsBausteinTests
    {
        private GameObject schau;
        private GameObject betrachter;

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
            ShowcaseChain.ResetFrames();
        }

        /// <summary>Collider, die der Baustein sperren muss und die trotzdem an sind.</summary>
        private static List<Collider> OffeneGriffe(Transform buehne)
        {
            var liste = new List<Collider>();
            foreach (Collider c in buehne.GetComponentsInChildren<Collider>(true))
            {
                if (!c.enabled || !c.gameObject.activeInHierarchy) continue;
                if (c.attachedArticulationBody != null) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
                if (c.GetComponentInParent<BlockInputExempt>(true) != null) continue;
                liste.Add(c);
            }
            return liste;
        }

        [UnityTest]
        public IEnumerator SchlafendeBuehneIstGesperrtAktivierungEntfernbar()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return ShowcaseRobots.Load();

            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            betrachter.transform.position = Vector3.zero;

            schau = new GameObject("SMART-XR Schau");
            var fs = schau.AddComponent<FeatureShowcase>();
            for (int f = 0; f < 20; f++) yield return null;

            IReadOnlyList<ShowcaseStation> staende = fs.Stations;
            Assert.GreaterOrEqual(staende.Count, 10);

            // Aus der Mitte schlaeft jeder Stand, und keiner hat offene Griffe.
            var befund = new StringBuilder();
            foreach (ShowcaseStation s in staende)
            {
                FeatureBlock b = s.Root.GetComponent<FeatureBlock>();
                Assert.IsNotNull(b, s.Title + ": kein Baustein.");
                Assert.IsNotNull(s.Root.GetComponent<ShowcaseActivation>(), s.Title + ": keine Aktivierung.");
                Assert.IsFalse(s.IsAwake, s.Title + " ist wach, obwohl man in der Mitte steht.");
                Assert.AreEqual(BlockState.Inactive, b.State, s.Title);
                foreach (Collider c in OffeneGriffe(s.Stage))
                    befund.AppendLine($"{s.Root.name}: {c.name} ({c.GetType().Name})");
            }
            Assert.IsEmpty(befund.ToString(), "Greifbares an schlafenden Staenden:\n" + befund);

            // Zum IK-Stand: Er wacht auf, seine Buehne ist frei.
            ShowcaseStation ik = staende[1];
            betrachter.transform.position = ik.Root.position;
            for (int f = 0; f < 5; f++) yield return null;
            Assert.IsTrue(ik.IsAwake);
            FeatureBlock ikBlock = ik.Root.GetComponent<FeatureBlock>();
            Assert.AreEqual(BlockState.Active, ikBlock.State);
            Assert.IsFalse(ikBlock.InputLocked);
            Assert.AreSame(ik, ikBlock.Owner, "Ansprueche laufen im Namen des Standes (Schau-Politik).");

            // Die Aktivierung von Stand 2 entfernen: Er ist dann immer an,
            // neben dem gewaehlten.
            ShowcaseStation zwei = staende[2];
            Object.Destroy(zwei.Root.GetComponent<ShowcaseActivation>());
            for (int f = 0; f < 5; f++) yield return null;
            Assert.IsTrue(zwei.IsAwake, "Ohne Aktivierung ist der Stand immer an.");
            Assert.IsTrue(ik.IsAwake, "Der gewaehlte bleibt wach.");

            // Woanders hin: Stand 1 schlaeft, Stand 2 bleibt.
            betrachter.transform.position = staende[5].Root.position;
            for (int f = 0; f < 5; f++) yield return null;
            Assert.IsFalse(ik.IsAwake);
            Assert.IsTrue(zwei.IsAwake);
            Assert.IsTrue(staende[5].IsAwake);
            Assert.IsEmpty(OffeneGriffe(ik.Stage), "Eingeschlafen: Griffe wieder gesperrt.");
        }
    }
}
