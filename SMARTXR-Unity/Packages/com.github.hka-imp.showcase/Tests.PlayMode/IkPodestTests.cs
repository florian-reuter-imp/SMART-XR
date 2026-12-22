using System.Collections;
using NUnit.Framework;
using SmartXR.Blocks;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Das IK-Podest als Baustein, ohne Schau: Es baut sich selbst, der Arm
    /// folgt dem Ziel live (exakt, wo es geht, sonst so nah wie moeglich),
    /// und als inaktiver Baustein steht er still. Dazu: Das Prefab liegt im
    /// Paket und traegt FeatureBlock, Aktivierung und Podest.
    /// </summary>
    public class IkPodestTests
    {
        private GameObject podestGo;
        private GameObject betrachter;

        [TearDown]
        public void Aufraeumen()
        {
            if (podestGo != null) Object.Destroy(podestGo);
            if (betrachter != null) Object.Destroy(betrachter);
            ResourceArbiter.Reset();
            ShowcaseChain.ResetFrames();
        }

        [UnityTest]
        public IEnumerator ArmFolgtDemZielOhneSchau()
        {
            podestGo = new GameObject("Podest");
            IkPedestal podest = podestGo.AddComponent<IkPedestal>();
            podest.Grabbable = false;
            yield return null;
            Assert.IsTrue(podest.Built, "Baut sich in Start.");
            Assert.IsNull(Object.FindAnyObjectByType<FeatureShowcase>(), "Ohne Schau.");

            // Ausgangslage: bequem erreichbar, exakt.
            podest.Follow();
            Assert.IsTrue(podest.LastExact, "Startziel exakt erreichbar.");
            Assert.Less(podest.LastError, 0.002f);

            // Kleine Schritte: in jedem Bild am Ziel (live folgen).
            float groesste = 0f;
            for (int i = 0; i < 10; i++)
            {
                podest.Target.position += new Vector3(-0.01f, 0.005f, 0.01f);
                yield return null;
                if (podest.LastExact) groesste = Mathf.Max(groesste, podest.LastError);
            }
            Assert.Less(groesste, 0.002f, "Folgt Bild fuer Bild.");

            // Weit ausserhalb: kein exakter Treffer, aber der Arm streckt sich
            // hin und bleibt in endlicher Naehe.
            podest.Target.position = podest.Stage.TransformPoint(new Vector3(3f, 0.5f, 0f));
            yield return null;
            Assert.IsFalse(podest.LastExact);
            Assert.IsTrue(float.IsFinite(podest.LastError));
            Vector3 tcp = podest.Arm.Tcp.position;
            Assert.Less(Vector3.Distance(tcp, podest.Target.position), 3f, "Naeher als der Fuss.");
        }

        [UnityTest]
        public IEnumerator InaktivStehtDerArmStill()
        {
            podestGo = new GameObject("Podest");
            ButtonActivation knopf = podestGo.AddComponent<ButtonActivation>();
            podestGo.AddComponent<FeatureBlock>();
            IkPedestal podest = podestGo.AddComponent<IkPedestal>();
            podest.Grabbable = false;
            yield return null;
            yield return null;

            int vorher = podest.FollowCount;
            yield return null;
            yield return null;
            Assert.AreEqual(vorher, podest.FollowCount, "Inaktiv: kein Folgen.");

            knopf.TurnOn();
            yield return null;
            yield return null;
            Assert.Greater(podest.FollowCount, vorher, "Aktiv: folgt.");
        }

#if UNITY_EDITOR
        [Test]
        public void PrefabLiegtImPaket()
        {
            var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Packages/com.github.hka-imp.showcase/Prefabs/IkPedestal.prefab");
            Assert.IsNotNull(go, "IkPedestal.prefab fehlt; BlockPrefabs.BuildAll laufen lassen.");
            Assert.IsNotNull(go.GetComponent<FeatureBlock>());
            Assert.IsNotNull(go.GetComponent<IkPedestal>());
            Assert.IsNotNull(go.GetComponent<BlockActivation>());
            Assert.AreEqual(0, go.transform.childCount, "Duenn: keine Kinder im Prefab.");
        }
#endif
    }
}
