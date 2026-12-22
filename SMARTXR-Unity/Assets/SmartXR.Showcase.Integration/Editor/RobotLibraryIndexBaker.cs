using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SmartXR.Showcase.Integration.EditorTools
{
    /// <summary>
    /// Baut <see cref="RobotLibraryIndex"/>: die Liste der Roboter unter
    /// <c>Assets/Robots/Prefabs</c>, damit der Play-Modus sie nicht erst
    /// zusammensuchen muss.
    ///
    /// WANN
    /// ----
    /// 1. Auf Wunsch: SMART-XR &gt; Robot library &gt; Rebuild index.
    /// 2. Von selbst, wenn unter dem Ordner ein Prefab dazukommt, sich
    ///    aendert, verschwindet oder umzieht (<see cref="Beobachter"/>).
    ///    Gebaut wird dann im naechsten Editortakt, nicht im Import selbst.
    /// 3. Vor dem Play-Modus, wenn die Liste fehlt oder ihre GUID-Menge
    ///    nicht mehr zum Ordner passt. Das faengt ab, was ohne offenen
    ///    Editor geaendert wurde. Die Pruefung kostet ein FindAssets, kein
    ///    Laden.
    ///
    /// Das Bauen selbst laedt jedes Prefab einmal, um nach Articulation
    /// Bodies zu sehen. Das ist genau die Arbeit, die vorher im Play-Modus
    /// anfiel; jetzt faellt sie einmal je Aenderung an.
    /// </summary>
    [InitializeOnLoad]
    public static class RobotLibraryIndexBaker
    {
        private const string VeraltetSchluessel = "SmartXR.RobotLibraryIndex.Stale";

        static RobotLibraryIndexBaker()
        {
            EditorApplication.playModeStateChanged -= VorDemSpiel;
            EditorApplication.playModeStateChanged += VorDemSpiel;
        }

        [MenuItem("SMART-XR/Robot library/Rebuild index")]
        public static void RebuildFromMenu()
        {
            RobotLibraryIndex index = Rebuild(showProgress: true);
            int mit = index.Entries.FindAll(e => e.HasArticulation).Count;
            Debug.Log($"[Showcase] Robot library index: {index.Entries.Count} prefabs, "
                      + $"{mit} with joints. Written to {RobotLibraryIndex.FilePath}");
        }

        /// <summary>Die aktuellen GUIDs unter dem Ordner, ohne zu laden.</summary>
        private static string[] Guids()
            => AssetDatabase.IsValidFolder(RobotLibraryIndex.Folder)
                ? AssetDatabase.FindAssets("t:Prefab", new[] { RobotLibraryIndex.Folder })
                : new string[0];

        /// <summary>Fehlt die Liste, oder passt sie nicht mehr zum Ordner?</summary>
        public static bool IsStale()
        {
            if (SessionState.GetBool(VeraltetSchluessel, false)) return true;
            RobotLibraryIndex index = RobotLibraryIndex.Read();
            if (index == null) return true;
            return index.Fingerprint != RobotLibraryIndex.FingerprintOf(Guids());
        }

        /// <summary>Baut die Liste neu und schreibt sie.</summary>
        public static RobotLibraryIndex Rebuild(bool showProgress)
        {
            string[] guids = Guids();
            var index = new RobotLibraryIndex
            {
                Fingerprint = RobotLibraryIndex.FingerprintOf(guids),
                Built = DateTime.Now.ToString("s"),
            };

            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string pfad = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (showProgress && !Application.isBatchMode
                        && EditorUtility.DisplayCancelableProgressBar(
                            "Robot library index", pfad, i / (float)Mathf.Max(1, guids.Length)))
                    {
                        // Abgebrochen: Lieber keine Liste als eine halbe, die
                        // als aktuell gilt.
                        SessionState.SetBool(VeraltetSchluessel, true);
                        return index;
                    }

                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(pfad);
                    index.Entries.Add(new RobotLibraryIndex.Entry
                    {
                        Name = System.IO.Path.GetFileNameWithoutExtension(pfad),
                        Path = pfad,
                        Guid = guids[i],
                        HasArticulation = go != null
                                          && go.GetComponentInChildren<ArticulationBody>() != null,
                    });
                }
            }
            finally
            {
                if (showProgress && !Application.isBatchMode) EditorUtility.ClearProgressBar();
            }

            index.Entries.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            index.Write();
            SessionState.SetBool(VeraltetSchluessel, false);
            return index;
        }

        private static void VorDemSpiel(PlayModeStateChange zustand)
        {
            if (zustand != PlayModeStateChange.ExitingEditMode) return;
            if (!AssetDatabase.IsValidFolder(RobotLibraryIndex.Folder)) return;
            if (!IsStale()) return;

            var uhr = System.Diagnostics.Stopwatch.StartNew();
            RobotLibraryIndex index = Rebuild(showProgress: true);
            Debug.Log($"[Showcase] Robot library index was out of date and is rebuilt "
                      + $"before play: {index.Entries.Count} prefabs in {uhr.ElapsedMilliseconds} ms.");
        }

        private static bool geplant;

        /// <summary>Baut im naechsten Editortakt, wenn es dann noch noetig ist.</summary>
        private static void Planen()
        {
            SessionState.SetBool(VeraltetSchluessel, true);
            if (geplant) return;
            geplant = true;
            EditorApplication.delayCall += () =>
            {
                geplant = false;
                // Im Spiel nicht: Dann laeuft gerade die Bibliothek. Die
                // Pruefung vor dem naechsten Play-Modus holt es nach.
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (!SessionState.GetBool(VeraltetSchluessel, false)) return;
                Rebuild(showProgress: false);
            };
        }

        /// <summary>Merkt, wenn sich unter dem Ordner ein Prefab aendert.</summary>
        private sealed class Beobachter : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] importiert, string[] geloescht,
                                                       string[] verschoben, string[] verschobenVon)
            {
                if (Betrifft(importiert) || Betrifft(geloescht)
                    || Betrifft(verschoben) || Betrifft(verschobenVon))
                    Planen();
            }

            private static bool Betrifft(IEnumerable<string> pfade)
            {
                foreach (string p in pfade)
                    if (p.StartsWith(RobotLibraryIndex.Folder + "/", StringComparison.OrdinalIgnoreCase)
                        && p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                        return true;
                return false;
            }
        }
    }
}
