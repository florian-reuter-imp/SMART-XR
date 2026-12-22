using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using SmartXR.Blocks.Xri;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace SmartXR.Blocks.Tests
{
    /// <summary>
    /// Jedes Baustein-Prefab laeuft allein: in einer leeren Szene, mit einem
    /// kleinsten Rig (Kamera als Betrachter, Interaction Manager, eine rechte
    /// Hand), ohne Schau. Geprueft je Prefab: Es wird aktiv, der Vermittler
    /// entsteht erst dabei, keine Schau ist im Spiel, keine Fehler im
    /// Protokoll, und seine Interactables sind fuer die Hand bedienbar.
    /// </summary>
    public class PrefabAlleinTests
    {
        private sealed class Hand : XRBaseInteractor
        {
            public override bool isSelectActive => false;
        }

        private readonly List<GameObject> weg = new List<GameObject>();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject g in weg) if (g != null) Object.Destroy(g);
            weg.Clear();
            ResourceArbiter.Reset();
        }

        private static IEnumerable<string> Pfade()
        {
#if UNITY_EDITOR
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab"))
            {
                string p = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (!p.StartsWith("Packages/com.github.hka-imp.") || !p.Contains("/Prefabs/")) continue;
                var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go != null && go.GetComponent<FeatureBlock>() != null) yield return p;
            }
#else
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator JedesPrefabLaeuftOhneSchau()
        {
            var pfade = new List<string>(Pfade());
            if (pfade.Count == 0) Assert.Ignore("No block prefabs in this project.");

            var befund = new StringBuilder();
            foreach (string p in pfade)
            {
                ResourceArbiter.Reset();
                Assert.IsFalse(ResourceArbiter.HasHost, "Vorher kein Vermittler.");

                // Das kleinste Rig: Kamera, Manager, rechte Hand.
                var kamera = new GameObject("Kamera", typeof(Camera)) { tag = "MainCamera" };
                kamera.transform.position = new Vector3(0f, 1.6f, -1.2f);
                var manager = new GameObject("Manager").AddComponent<XRInteractionManager>();
                var handGo = new GameObject("Rechte Hand");
                Hand hand = handGo.AddComponent<Hand>();
                hand.handedness = InteractorHandedness.Right;
                hand.interactionManager = manager;
                weg.Add(kamera);
                weg.Add(manager.gameObject);
                weg.Add(handGo);
                BlockInteractionFilter.Install();

                GameObject vorbild = null;
#if UNITY_EDITOR
                vorbild = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(p);
#endif
                GameObject inst = Object.Instantiate(vorbild);
                weg.Add(inst);
                for (int f = 0; f < 10; f++) yield return null;

                FeatureBlock b = inst.GetComponent<FeatureBlock>();
                if (!b.IsActive) befund.AppendLine($"{p}: not active ({b.State}, {b.BusyText})");
                if (b.Needs.Count > 0 && !ResourceArbiter.HasHost)
                    befund.AppendLine($"{p}: has needs, but no arbiter host was created");

                foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (mb != null && mb.GetType().Name == "FeatureShowcase")
                        befund.AppendLine($"{p}: a showcase is present ({mb.name})");

                foreach (XRBaseInteractable i in inst.GetComponentsInChildren<XRBaseInteractable>(true))
                    if (!BlockInteractionFilter.Allowed(hand, i))
                        befund.AppendLine($"{p}: right hand may not use {i.name}");

                foreach (GameObject g in weg) if (g != null) Object.Destroy(g);
                weg.Clear();
                yield return null;
                TestContext.WriteLine(p + ": " + b.State);
            }
            Assert.IsEmpty(befund.ToString(), befund.ToString());
        }
    }
}
