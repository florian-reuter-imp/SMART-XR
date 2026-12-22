using System.IO;
using UnityEditor;
using UnityEngine;

namespace SmartXR.Showcase.Editor
{
    /// <summary>
    /// Meldet ein XR-Rig aus dem Projekt an der Stelle an, an der die Schau
    /// es sucht.
    ///
    /// WARUM DAS EIN BEFEHL IST UND KEINE EINSTELLUNG
    /// ---------------------------------------------
    /// Weil die Verbindung in <b>eine</b> Richtung zeigen muss. Traegt die
    /// Szene des Pakets das Rig, verweist das Paket auf eine Projektdatei,
    /// und beim Empfaenger fehlt sie. Legt dagegen das Projekt eine Kopie
    /// unter <c>Resources/showcase/rig</c>, verweist das Projekt auf das
    /// Projekt, und das Paket laedt nur ueber einen verabredeten Namen.
    ///
    /// Das ist derselbe Weg, den <see cref="ShowcaseRobots"/> fuer die
    /// Modelle geht, und er hat denselben Vorteil: Wer ein anderes Rig will,
    /// legt sein eigenes dorthin und aendert keine Zeile Code.
    ///
    /// SEIT DEM 24.11. NUR NOCH DER NOTWEG
    /// ----------------------------------
    /// SMART-XR liefert <c>rig.prefab</c> jetzt mit, als Variante des Rigs
    /// aus der Hands Interaction Demo. Sobald die Beispiele importiert sind,
    /// passt es ohne diesen Befehl (gleiche GUIDs). Gebraucht wird er nur
    /// noch, wenn die Datei fehlt oder ein anderes Rig gewuenscht ist.
    ///
    /// WAS DER BEFEHL NICHT KANN
    /// -------------------------
    /// Er kann kein Rig erfinden. Liegt keines im Projekt, sagt er das und
    /// tut nichts. Die Schau laeuft dann mit einer Ersatzkamera weiter und
    /// nennt im Protokoll denselben Pfad.
    /// </summary>
    public static class ShowcaseRigRegister
    {
        private const string Ziel = "Assets/Resources/showcase/rig.prefab";

        /// <summary>
        /// Namen, unter denen in diesem Oekosystem ein Rig zu erwarten ist,
        /// in der Reihenfolge der Eignung: Haende vor Controllern, weil die
        /// Schau mit Zeigestrahlen bedient wird und die Haende beides
        /// koennen.
        /// </summary>
        private static readonly string[] Kandidaten =
        {
            "XR Origin Hands (XR Rig)",
            "XR Origin (XR Rig)",
            "XR Origin",
        };

        [MenuItem("SMART-XR/Showcase/Register rig")]
        public static void Anmelden()
        {
            GameObject vorbild = Auswahl() ?? Suchen();
            if (vorbild == null)
            {
                Debug.LogWarning(
                    "[Showcase] Kein XR-Rig im Projekt gefunden. Erwartet wird "
                    + "ein Prefab mit einem der Namen: "
                    + string.Join(", ", Kandidaten)
                    + ". Ein eigenes Rig laesst sich anmelden, indem man es "
                    + "im Projektfenster auswaehlt und diesen Befehl erneut "
                    + "aufruft.");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(
                Path.Combine(Directory.GetCurrentDirectory(), Ziel)));
            AssetDatabase.Refresh();

            var instanz = (GameObject)PrefabUtility.InstantiatePrefab(vorbild);
            if (instanz == null)
            {
                Debug.LogError($"[Showcase] '{vorbild.name}' liess sich nicht "
                               + "in die Szene legen, Anmeldung abgebrochen.");
                return;
            }

            try
            {
                instanz.transform.position = Vector3.zero;
                instanz.transform.rotation = Quaternion.identity;
                PrefabUtility.SaveAsPrefabAsset(instanz, Ziel, out bool ok);
                if (!ok)
                {
                    Debug.LogError($"[Showcase] '{Ziel}' liess sich nicht "
                                   + "schreiben.");
                    return;
                }
            }
            finally
            {
                Object.DestroyImmediate(instanz);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Showcase] Rig angemeldet: '{vorbild.name}' liegt jetzt "
                      + $"unter {Ziel}. Die Schau findet es ueber "
                      + $"Resources.Load(\"{ShowcaseRig.ResourcePath}\").");
        }

        /// <summary>Das im Projektfenster gewaehlte Prefab, falls es eines ist.</summary>
        private static GameObject Auswahl()
        {
            GameObject go = Selection.activeObject as GameObject;
            if (go == null) return null;
            string pfad = AssetDatabase.GetAssetPath(go);
            return string.IsNullOrEmpty(pfad) ? null : go;
        }

        /// <summary>
        /// Sucht die bekannten Rigs im Projekt. Beispielordner der Toolkit
        /// liegen unter <c>Assets/Samples</c>, eigene Rigs irgendwo sonst:
        /// Gesucht wird deshalb im ganzen Projekt und nach Namen.
        /// </summary>
        private static GameObject Suchen()
        {
            foreach (string name in Kandidaten)
            {
                foreach (string guid in AssetDatabase.FindAssets(
                             $"\"{name}\" t:Prefab"))
                {
                    string pfad = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileNameWithoutExtension(pfad) != name) continue;
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(pfad);
                    if (go != null) return go;
                }
            }
            return null;
        }
    }
}
