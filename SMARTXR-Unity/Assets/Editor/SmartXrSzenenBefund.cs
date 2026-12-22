using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SmartXR.EditorTools
{
    /// <summary>
    /// Fragt Unity selbst, was in einer Szene fehlt, statt es aus der
    /// YAML-Datei zu erraten.
    ///
    /// WARUM NICHT AUF DER DATEI MESSEN
    /// --------------------------------
    /// Ein GUID-Abgleich auf der Textdatei findet haengende Verweise, aber er
    /// verwechselt zweierlei: Unitys eingebaute Ressourcen tragen GUIDs der
    /// Form 0000...e000..., die in keiner .meta-Datei stehen und trotzdem
    /// vollkommen in Ordnung sind. Und ein Prefab-Variant hat kein eigenes
    /// Wurzelobjekt in der Datei, was von aussen wie ein Schaden aussieht und
    /// keiner ist.
    ///
    /// Dieses Werkzeug laedt die Szene und schaut nach, was der Editor
    /// tatsaechlich nicht aufloesen kann. Das ist die Wahrheit, an der sich
    /// jede Dateimessung messen muss.
    /// </summary>
    public static class SmartXrSzenenBefund
    {
        private static readonly string[] Szenen =
        {
           "Packages/com.github.hka-imp.showcase/Scenes/FeatureShowcase.unity",
        };

        [MenuItem("SMART-XR/Szenen pruefen")]
        public static void Pruefen()
        {
            var bericht = new StringBuilder();
            foreach (string pfad in Szenen)
            {
                bericht.AppendLine();
                bericht.AppendLine($"=== {pfad}");
                if (System.IO.File.Exists(pfad) == false)
                {
                    bericht.AppendLine("   DATEI FEHLT");
                    continue;
                }
                Scene szene = EditorSceneManager.OpenScene(pfad, OpenSceneMode.Single);
                EineSzene(szene, bericht);
            }
            Debug.Log(bericht.ToString());
            System.IO.File.WriteAllText(
                System.Environment.GetEnvironmentVariable("SMARTXR_BEFUND")
                    ?? "szenenbefund.txt", bericht.ToString());
        }

        private static void EineSzene(Scene szene, StringBuilder b)
        {
            var alle = new List<GameObject>();
            foreach (GameObject wurzel in szene.GetRootGameObjects())
                Sammeln(wurzel, alle);

            int fehlendeSkripte = 0, fehlendeMaterialien = 0, fehlendeNetze = 0;
            var kaputtePrefabs = new List<string>();
            var ohneSkript = new List<string>();
            var ohneMaterial = new List<string>();

            foreach (GameObject go in alle)
            {
                foreach (Component c in go.GetComponents<Component>())
                {
                    if (c != null) continue;
                    fehlendeSkripte++;
                    // Woher das Objekt stammt, ist die eigentliche Auskunft:
                    // Ein fehlendes Skript auf einer Prefab-Instanz muss im
                    // Prefab behoben werden, nicht in der Szene.
                    string quelle = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
                    ohneSkript.Add(string.IsNullOrEmpty(quelle)
                        ? Pfad(go) + "   (direkt in der Szene)"
                        : Pfad(go) + "   (aus " + quelle + ")");
                }

                var r = go.GetComponent<Renderer>();
                if (r != null)
                {
                    Material[] ms = r.sharedMaterials;
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (ms[i] != null) continue;
                        fehlendeMaterialien++;
                        string q = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
                        ohneMaterial.Add($"{Pfad(go)} [Slot {i}]"
                            + (string.IsNullOrEmpty(q) ? "   (direkt in der Szene)"
                                                       : "   (aus " + q + ")"));
                    }
                }

                var mf = go.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh == null) fehlendeNetze++;

                if (PrefabUtility.IsPrefabAssetMissing(go))
                    kaputtePrefabs.Add(Pfad(go));
            }

            b.AppendLine($"   Objekte: {alle.Count}");
            b.AppendLine($"   fehlende Skripte:     {fehlendeSkripte}");
            b.AppendLine($"   fehlende Materialien: {fehlendeMaterialien}");
            b.AppendLine($"   fehlende Netze:       {fehlendeNetze}");
            b.AppendLine($"   verlorene Prefabs:    {kaputtePrefabs.Count}");

            Liste(b, "Objekte mit fehlendem Skript", ohneSkript);
            Liste(b, "Objekte mit fehlendem Material", ohneMaterial);
            Liste(b, "Objekte mit verlorenem Prefab", kaputtePrefabs);
        }

        private static void Liste(StringBuilder b, string titel, List<string> werte)
        {
            if (werte.Count == 0) return;
            b.AppendLine($"   -- {titel}:");
            foreach (string w in werte) b.AppendLine($"      {w}");
        }

        private static void Sammeln(GameObject go, List<GameObject> hinein)
        {
            hinein.Add(go);
            foreach (Transform kind in go.transform)
                Sammeln(kind.gameObject, hinein);
        }

        private static string Pfad(GameObject go)
        {
            string p = go.name;
            Transform t = go.transform.parent;
            while (t != null) { p = t.name + "/" + p; t = t.parent; }
            return p;
        }
    }
}
