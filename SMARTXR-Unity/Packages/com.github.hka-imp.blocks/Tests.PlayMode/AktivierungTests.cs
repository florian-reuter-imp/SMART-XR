using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Blocks.Tests
{
    /// <summary>
    /// Aktivierungen im Play Mode: Abstand mit Hysterese, Zone, Entfernen zur
    /// Laufzeit, Selbstanlage des Vermittlers. Ohne Schau, ohne Rig, nur ein
    /// Betrachter.
    /// </summary>
    public class AktivierungTests
    {
        private GameObject betrachter;
        private GameObject baustein;

        [SetUp]
        public void Anlegen()
        {
            ResourceArbiter.Reset();
            betrachter = new GameObject("Betrachter");
            BlockViewer.Provider = () => betrachter != null ? betrachter.transform : null;
        }

        [TearDown]
        public void Aufraeumen()
        {
            if (baustein != null) Object.Destroy(baustein);
            if (betrachter != null) Object.Destroy(betrachter);
            BlockViewer.Provider = null;
            ResourceArbiter.Reset();
        }

        private static IEnumerator Bilder(int n = 2)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator AbstandMitHysterese()
        {
            betrachter.transform.position = new Vector3(10f, 1.7f, 0f);
            baustein = new GameObject("Baustein");
            DistanceActivation abstand = baustein.AddComponent<DistanceActivation>();
            abstand.WakeRadius = 2f;
            abstand.SleepRadius = 3f;
            var griff = new GameObject("Griff", typeof(SphereCollider));
            griff.transform.SetParent(baustein.transform);
            FeatureBlock b = baustein.AddComponent<FeatureBlock>();
            yield return Bilder();
            Assert.AreEqual(BlockState.Inactive, b.State, "Weit weg.");
            Assert.IsFalse(griff.GetComponent<Collider>().enabled, "Inaktiv: Griff gesperrt.");

            betrachter.transform.position = new Vector3(2.5f, 1.7f, 0f);
            yield return Bilder();
            Assert.AreEqual(BlockState.Inactive, b.State, "Zwischen den Radien, von aussen: bleibt aus.");

            betrachter.transform.position = new Vector3(1.5f, 0.2f, 0f);
            yield return Bilder();
            Assert.AreEqual(BlockState.Active, b.State, "Nah: an, auch gebueckt.");
            Assert.IsTrue(griff.GetComponent<Collider>().enabled);

            betrachter.transform.position = new Vector3(2.5f, 1.7f, 0f);
            yield return Bilder();
            Assert.AreEqual(BlockState.Active, b.State, "Zwischen den Radien, von innen: bleibt an.");

            betrachter.transform.position = new Vector3(3.5f, 1.7f, 0f);
            yield return Bilder();
            Assert.AreEqual(BlockState.Inactive, b.State, "Jenseits des Schlafradius: aus.");
        }

        [UnityTest]
        public IEnumerator ZoneMitTrigger()
        {
            betrachter.transform.position = new Vector3(5f, 1.7f, 0f);
            baustein = new GameObject("Baustein");
            var zone = baustein.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.size = new Vector3(2f, 2f, 2f);
            baustein.AddComponent<ZoneActivation>();
            var trigger = new GameObject("Ausloeser", typeof(BoxCollider));
            trigger.GetComponent<BoxCollider>().isTrigger = true;
            trigger.transform.SetParent(baustein.transform);
            FeatureBlock b = baustein.AddComponent<FeatureBlock>();
            yield return Bilder();
            Assert.AreEqual(BlockState.Inactive, b.State);
            Assert.IsTrue(zone.enabled, "Die Zone selbst wird nicht gesperrt.");
            Assert.IsFalse(trigger.GetComponent<Collider>().enabled, "Andere Trigger schon.");

            betrachter.transform.position = new Vector3(0.5f, 1.7f, -0.5f);
            yield return Bilder();
            Assert.AreEqual(BlockState.Active, b.State, "In der Zone.");
            Assert.IsTrue(trigger.GetComponent<Collider>().enabled);

            betrachter.transform.position = new Vector3(1.5f, 1.7f, 0f);
            yield return Bilder();
            Assert.AreEqual(BlockState.Inactive, b.State, "Draussen.");
        }

        [UnityTest]
        public IEnumerator AktivierungZurLaufzeitEntferntIstImmerAn()
        {
            baustein = new GameObject("Baustein");
            ButtonActivation knopf = baustein.AddComponent<ButtonActivation>();
            FeatureBlock b = baustein.AddComponent<FeatureBlock>();
            yield return Bilder();
            Assert.AreEqual(BlockState.Inactive, b.State);

            knopf.Toggle();
            Assert.AreEqual(BlockState.Active, b.State, "Der Knopf wirkt sofort, ohne Bild.");
            knopf.Toggle();
            Assert.AreEqual(BlockState.Inactive, b.State);

            Object.Destroy(knopf);
            yield return Bilder();
            Assert.AreEqual(BlockState.Active, b.State, "Ohne Aktivierung immer an.");

            // Eine spaeter angehaengte Aktivierung wird bemerkt.
            baustein.AddComponent<ButtonActivation>();
            yield return Bilder(35);
            Assert.AreEqual(BlockState.Inactive, b.State, "Neue Aktivierung (aus) gilt.");
        }

        [UnityTest]
        public IEnumerator VermittlerLegtSichSelbstAn()
        {
            Assert.IsFalse(ResourceArbiter.HasHost);
            baustein = new GameObject("Baustein");
            FeatureBlock b = baustein.AddComponent<FeatureBlock>();
            b.AddNeed(ResourceRequest.Required(ResourceKey.HandRight));
            yield return Bilder();
            Assert.IsTrue(ResourceArbiter.HasHost, "Der erste Anspruch legt den Host an.");
            Assert.AreEqual(BlockState.Active, b.State);
            Assert.AreSame(b, ResourceArbiter.OwnerOf(ResourceKey.HandRight));

            Object.Destroy(baustein);
            baustein = null;
            yield return Bilder();
            Assert.IsNull(ResourceArbiter.OwnerOf(ResourceKey.HandRight), "Zerstoert: freigegeben.");
        }
    }
}
