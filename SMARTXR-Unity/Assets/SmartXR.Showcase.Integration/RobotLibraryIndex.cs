using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Verzeichnis der lokalen Roboterbibliothek unter
    /// <c>Assets/Robots/Prefabs</c>: Name, Pfad, GUID und ob das Prefab
    /// Articulation Bodies mitbringt.
    ///
    /// WARUM ES DAS GIBT
    /// -----------------
    /// Befund: Der Stand "Robot library" hing beim ersten Wecken im Editor
    /// sekundenlang. Er suchte die Bibliothek erst dann, und zwar auf einen
    /// Schlag: 229 Prefabs laden, in jedem nach einem Articulation Body
    /// suchen. Das Laden war der teure Teil, nicht das Suchen.
    ///
    /// Jetzt wird die Liste beim Bearbeiten gebaut, nicht beim Spielen
    /// (<c>RobotLibraryIndexBaker</c> im Editorordner): auf Wunsch ueber das
    /// Menue, von selbst, wenn sich unter <c>Assets/Robots/Prefabs</c> etwas
    /// aendert, und vor dem Play-Modus, wenn sie veraltet ist. Im Spiel wird
    /// nur noch gelesen. Geladen wird ein Prefab erst, wenn es gebraucht
    /// wird, und im Hintergrund nach und nach mit festem Zeitbudget je Bild
    /// (<see cref="RobotLibraryPreloader"/>).
    ///
    /// WO DIE LISTE LIEGT, UND WARUM DORT
    /// ---------------------------------
    /// In <c>Library/SmartXR/RobotLibraryIndex.json</c>, also in Unitys
    /// eigenem Zwischenspeicher und nicht unter <c>Assets</c>. Die Liste
    /// nennt die Roboter des fremden Datensatzes, und der darf nicht
    /// mitgeliefert werden. <c>Library/</c> ist nicht in git, und
    /// <c>tools/release-baum.ps1</c> kopiert nur <c>Assets</c>,
    /// <c>Packages</c> und <c>ProjectSettings</c>. Dazu kommt: keine
    /// .meta-Datei, kein Import, und wer die Liste loescht, bekommt sie
    /// beim naechsten Play-Modus neu.
    ///
    /// Nur im Editor. Im Player gibt es <c>AssetDatabase</c> nicht, dort
    /// kommt die Bibliothek als Bundle (<see cref="ShowcaseRobots"/>).
    /// </summary>
    [Serializable]
    public sealed class RobotLibraryIndex
    {
        /// <summary>Der Ordner, den die Liste beschreibt.</summary>
        public const string Folder = "Assets/Robots/Prefabs";

        [Serializable]
        public sealed class Entry
        {
            public string Name;
            public string Path;
            public string Guid;
            public bool HasArticulation;
        }

        /// <summary>Kennung der GUID-Menge, aus der die Liste gebaut wurde. Aendert sie sich, ist die Liste alt.</summary>
        public string Fingerprint;

        /// <summary>Wann gebaut, als ISO-Zeit; nur zur Auskunft.</summary>
        public string Built;

        public List<Entry> Entries = new List<Entry>();

        /// <summary>Pfad der Datei, absolut. Unter Library, siehe oben.</summary>
        public static string FilePath
            => System.IO.Path.GetFullPath(System.IO.Path.Combine(
                Application.dataPath, "..", "Library", "SmartXR", "RobotLibraryIndex.json"));

        /// <summary>
        /// Kennung einer GUID-Menge: Anzahl und ein Hash ueber die sortierten
        /// GUIDs. Kostet ein <c>FindAssets</c>, aber kein Laden.
        /// </summary>
        public static string FingerprintOf(IEnumerable<string> guids)
        {
            var sortiert = new List<string>(guids);
            sortiert.Sort(StringComparer.Ordinal);
            unchecked
            {
                ulong h = 1469598103934665603UL;   // FNV-1a
                foreach (string g in sortiert)
                    foreach (char c in g)
                    {
                        h ^= c;
                        h *= 1099511628211UL;
                    }
                return $"{sortiert.Count}:{h:x16}";
            }
        }

        /// <summary>Liest die Liste, oder null, wenn es keine gibt oder sie nicht lesbar ist.</summary>
        public static RobotLibraryIndex Read()
        {
            try
            {
                string pfad = FilePath;
                if (!File.Exists(pfad)) return null;
                var index = JsonUtility.FromJson<RobotLibraryIndex>(File.ReadAllText(pfad));
                return index?.Entries != null ? index : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Showcase] Robot library index not readable: {e.Message}");
                return null;
            }
        }

        public void Write()
        {
            string pfad = FilePath;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(pfad));
            File.WriteAllText(pfad, JsonUtility.ToJson(this, true));
        }

        // --- Im Spiel ------------------------------------------------------------

        /// <summary>
        /// Ein Modell der Bibliothek, geladen erst bei Bedarf.
        ///
        /// Ein beigelegtes Modell (aus <see cref="ShowcaseRobots"/>) kommt
        /// mit fertigem Vorbild; eines aus dem Ordner bringt nur den Pfad mit
        /// und laedt beim ersten Zugriff.
        /// </summary>
        public sealed class Model
        {
            public readonly string Name;
            public readonly string AssetPath;
            private GameObject vorbild;
            private bool versucht;

            public Model(GameObject geladen)
            {
                Name = geladen.name;
                vorbild = geladen;
                versucht = true;
            }

            public Model(string name, string assetPath)
            {
                Name = name;
                AssetPath = assetPath;
            }

            public bool IsLoaded => versucht;

            /// <summary>Das Prefab, oder null, wenn es nicht (mehr) da ist oder keine Gelenke hat.</summary>
            public GameObject Template
            {
                get
                {
                    if (versucht) return vorbild;
                    versucht = true;
#if UNITY_EDITOR
                    GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPath);
                    // Die Liste kann alt sein: Was keine Gelenke (mehr) hat, faellt hier heraus.
                    if (go != null && go.GetComponentInChildren<ArticulationBody>() != null)
                        vorbild = go;
#endif
                    return vorbild;
                }
            }
        }

        private static Model[] modelle;

        /// <summary>
        /// Die Modelle aus dem Ordner, nach der Liste und ohne sie zu laden.
        /// Gibt es keine Liste (etwa im ersten Lauf eines Tests, der den
        /// Play-Modus ohne Editor betritt), wird sie aus <c>FindAssets</c>
        /// geschaetzt: alle Prefabs, und ob sie Gelenke haben, zeigt sich
        /// beim Laden. Im Player leer.
        /// </summary>
        public static Model[] FolderModels()
        {
            if (modelle != null) return modelle;
            var liste = new List<Model>();
#if UNITY_EDITOR
            RobotLibraryIndex index = Read();
            if (index != null)
            {
                foreach (Entry e in index.Entries)
                    if (e != null && e.HasArticulation && !string.IsNullOrEmpty(e.Path))
                        liste.Add(new Model(e.Name, e.Path));
            }
            else if (AssetDatabase.IsValidFolder(Folder))
            {
                Debug.Log("[Showcase] No robot library index yet; listing the folder "
                          + "without loading. SMART-XR > Robot library > Rebuild index builds it.");
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Folder }))
                {
                    string pfad = AssetDatabase.GUIDToAssetPath(guid);
                    liste.Add(new Model(System.IO.Path.GetFileNameWithoutExtension(pfad), pfad));
                }
            }
#endif
            modelle = liste.ToArray();
            return modelle;
        }

        /// <summary>Vergisst die Modelle; zu Beginn jeder Sitzung.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Zurueck() => modelle = null;
    }
}
