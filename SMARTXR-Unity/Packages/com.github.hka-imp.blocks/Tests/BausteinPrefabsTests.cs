using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace SmartXR.Blocks.Tests
{
    /// <summary>
    /// Jedes Baustein-Prefab der SMART-XR-Pakete (Ordner <c>Prefabs</c>, Wurzel
    /// mit <see cref="FeatureBlock"/>) ist in sich heil: keine fehlenden
    /// Skripte, hoechstens eine Aktivierung an der Wurzel, keine weitere
    /// FeatureBlock-Wurzel darunter.
    /// </summary>
    public class BausteinPrefabsTests
    {
        /// <summary>Alle Baustein-Prefabs der Pakete com.github.hka-imp.*.</summary>
        public static List<string> Pfade()
        {
            var liste = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!p.StartsWith("Packages/com.github.hka-imp.") || !p.Contains("/Prefabs/")) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go != null && go.GetComponent<FeatureBlock>() != null) liste.Add(p);
            }
            liste.Sort(System.StringComparer.Ordinal);
            return liste;
        }

        [Test]
        public void JedesBausteinPrefabIstHeil()
        {
            List<string> pfade = Pfade();
            if (pfade.Count == 0) Assert.Ignore("No block prefabs in this project.");

            var befund = new StringBuilder();
            foreach (string p in pfade)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                {
                    foreach (Component c in t.GetComponents<Component>())
                        if (c == null) befund.AppendLine($"{p}: missing script on {t.name}");
                    if (t != go.transform && t.GetComponent<FeatureBlock>() != null)
                        befund.AppendLine($"{p}: nested FeatureBlock on {t.name}");
                }
                int aktivierungen = go.GetComponents<BlockActivation>().Length;
                if (aktivierungen > 1) befund.AppendLine($"{p}: {aktivierungen} activations on the root");
            }
            Assert.IsEmpty(befund.ToString(), befund.ToString());
            TestContext.WriteLine(string.Join("\n", pfade));
        }
    }
}
