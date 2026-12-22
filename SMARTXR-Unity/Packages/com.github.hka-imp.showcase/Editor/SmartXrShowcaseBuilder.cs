using System.IO;
using SmartXR.Showcase;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SmartXR.Showcase.Editor
{
    /// <summary>
    /// Legt die Schauszene an: eine Szene, ein GameObject, ein Skript.
    ///
    /// WARUM SO WENIG IN DER SZENE STEHT
    /// ---------------------------------
    /// Die Szene enthaelt absichtlich fast nichts. Alles Sehenswerte baut
    /// <see cref="FeatureShowcase"/> beim Start im Code auf.
    ///
    /// Der Anlass dafuer liegt in diesem Projekt: Als drei Zeichenhilfen ins
    /// Kinematikpaket wanderten, aenderten sich ihre GUIDs, und Szene 3 verlor
    /// still fuenf Komponenten. Niemand merkte es, bis die Brille aufgesetzt war.
    /// Eine Szene, die ihre Inhalte im Code erzeugt, kann so nicht brechen: Ein
    /// Umbenennen faellt beim Uebersetzen auf.
    /// </summary>
    public static class SmartXrShowcaseBuilder
    {
        private const string Pfad =
            "Packages/com.github.hka-imp.showcase/Scenes/FeatureShowcase.unity";

        [MenuItem("SMART-XR/Schauszene anlegen")]
        public static void Create()
        {
            var szene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects,
                                                    NewSceneMode.Single);

            // Die Vorgabekamera dorthin stellen, wo ein Mensch stehen wuerde: in
            // die Mitte des Rings, auf Augenhoehe, mit Blick auf Stand 0. Der
            // liegt bei +z, deshalb genuegt die unveraenderte Drehung.
            Camera kamera = Camera.main;
            if (kamera != null)
            {
                kamera.transform.position = new Vector3(0f, 1.6f, 0f);
                kamera.transform.rotation = Quaternion.identity;
                kamera.clearFlags = CameraClearFlags.SolidColor;
                kamera.backgroundColor = new Color(0.05f, 0.06f, 0.08f, 1f);
                kamera.nearClipPlane = 0.05f;
            }

            var wurzel = new GameObject("SMART-XR Showcase");
            wurzel.AddComponent<FeatureShowcase>();

            XrRig();
            InBuildEinstellungen();

            Directory.CreateDirectory(Path.GetDirectoryName(Pfad));
            EditorSceneManager.SaveScene(szene, Pfad);

            Debug.Log($"[Showcase] Szene gespeichert: {Pfad}. "
                      + "Sie ist beim Oeffnen leer -- die Staende entstehen im Play-Modus.");
        }

        /// <summary>
        /// Haengt dasselbe XR-Rig hinein, das die drei Endszenen benutzen.
        ///
        /// Ohne das waere die Schau nur am Schreibtisch zu sehen, und genau der
        /// Unterschied zwischen Schreibtisch und Brille ist das, was hier
        /// geprueft werden soll: Groessen, Hoehen und Lesbarkeit entscheiden sich
        /// erst, wenn man daneben steht.
        /// </summary>
        private static void XrRig()
        {
            const string rigPfad =
                "Assets/Samples/XR Interaction Toolkit/3.5.1/Hands Interaction Demo/"
                + "Prefabs/XR Origin Hands (XR Rig).prefab";

            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(rigPfad);
            if (rig == null)
            {
                Debug.LogWarning("[Showcase] Kein XR-Rig gefunden, die Szene laeuft nur am "
                                 + "Schreibtisch. Erwartet wurde: " + rigPfad);
                return;
            }

            var instanz = (GameObject)PrefabUtility.InstantiatePrefab(rig);
            // In die Mitte des Rings stellen. Von dort sieht man alle Staende und
            // keiner laeuft, weil alle weiter weg sind als die Reichweite: Das
            // ist der Ueberblick, mit dem die Schau anfangen soll. Die Hoehe
            // kommt vom Rig selbst, deshalb hier y = 0.
            instanz.transform.position = Vector3.zero;

            // Die Vorgabekamera wuerde sonst mit der Kamera des Rigs streiten.
            Camera vorgabe = Camera.main;
            if (vorgabe != null && vorgabe.transform.root != instanz.transform)
                Object.DestroyImmediate(vorgabe.gameObject);
        }

        /// <summary>Traegt die Szene in die Build-Einstellungen ein, falls sie fehlt.</summary>
        private static void InBuildEinstellungen()
        {
            var liste = new System.Collections.Generic.List<EditorBuildSettingsScene>(
                EditorBuildSettings.scenes);

            if (liste.Exists(e => e.path == Pfad)) return;

            // Hinten anhaengen und nicht vorn: Welche Szene zuerst startet, ist
            // eine Entscheidung des Projekts und nicht die eines Werkzeugs.
            //
            // UEBER DIE GUID UND NICHT UEBER DEN PFAD
            // ---------------------------------------
            // Der Konstruktor mit dem Pfad traegt die GUID als Nullen ein, und
            // Unity fuellt sie nur nach, wenn es den Pfad aufloesen kann. Bei
            // einer Szene in einem Paket tat es das am 29.10. nicht: In
            // EditorBuildSettings.asset stand
            // `guid: 00000000000000000000000000000000`. Im Editor laeuft das
            // trotzdem, ein Build haette die Szene aber nicht gefunden.
            string kennung = AssetDatabase.AssetPathToGUID(Pfad);
            if (string.IsNullOrEmpty(kennung))
            {
                Debug.LogWarning("[Showcase] Keine GUID fuer " + Pfad
                                 + "; die Szene wird nur ueber ihren Pfad eingetragen.");
                liste.Add(new EditorBuildSettingsScene(Pfad, true));
            }
            else
            {
                liste.Add(new EditorBuildSettingsScene(new GUID(kennung), true));
            }
            EditorBuildSettings.scenes = liste.ToArray();
            Debug.Log("[Showcase] Szene in die Build-Einstellungen aufgenommen.");
        }

        /// <summary>Einstieg fuer den Stapelbetrieb: <c>-executeMethod</c>.</summary>
        public static void CreateAndQuit()
        {
            Create();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
    }
}
