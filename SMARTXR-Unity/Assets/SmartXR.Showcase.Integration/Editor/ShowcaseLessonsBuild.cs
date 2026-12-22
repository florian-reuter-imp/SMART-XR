using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Nimmt die Kapitel der Lektionstafeln in jeden Spielerbuild mit.
    ///
    /// WARUM SO
    /// --------
    /// Die Tafeln lesen Kapitel aus den <c>tcs/</c>-Ordnern der Module und
    /// der Integration. Dort gehoeren sie hin: <c>modul.json</c> fuehrt sie,
    /// und ein Modul bleibt nur dicht, wenn seine Kapitel in ihm liegen. Im
    /// Spieler gibt es diese Ordner aber nicht.
    ///
    /// Drei Wege waren moeglich. Die Dateien nach <c>Resources</c> zu
    /// verschieben, haette jedes Modul umgebaut. Sie vor dem Build nach
    /// <c>Assets/StreamingAssets</c> zu kopieren und danach wieder zu
    /// loeschen, laesst nach einem abgebrochenen Build Kopien im Projekt
    /// liegen, die dann jemand bearbeitet. Dieser Weg legt sie unter
    /// <c>Library/</c> bereit und gibt den Ordner ueber
    /// <see cref="BuildPlayerContext.AddAdditionalPathToStreamingAssets"/>
    /// an Unity. Im Projekt entsteht nichts, und die Quelle bleibt die eine
    /// Datei im Modul.
    ///
    /// Mit kommen die Kapitel aus <see cref="ShowcaseLessons.ChapterFiles"/>
    /// und jede Sprachfassung daneben (<c>name.de.json</c> und weitere).
    /// Fehlt ein Kapitel, bricht der Build ab: Eine Tafel mit "Chapter not
    /// available" faellt erst in der Brille auf.
    /// </summary>
    public sealed class ShowcaseLessonsBuild : BuildPlayerProcessor
    {
        /// <summary>Bereitstellung unter Library, bei jedem Build neu.</summary>
        private static string Bereitstellung =>
            Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library", ShowcaseLessons.StreamingFolder);

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            string ziel = Bereitstellung;
            if (Directory.Exists(ziel)) Directory.Delete(ziel, true);
            Directory.CreateDirectory(ziel);

            var fehlend = new List<string>();
            int dateien = 0;
            foreach (string datei in AlleKapitel())
            {
                string quelle = Path.Combine(Application.dataPath, datei);
                if (!File.Exists(quelle))
                {
                    fehlend.Add(datei);
                    continue;
                }

                // Die Grundform und ihre Sprachfassungen: name.json, name.de.json, ...
                string ordner = Path.GetDirectoryName(quelle);
                string name = Path.GetFileNameWithoutExtension(quelle);
                string relativ = Path.GetDirectoryName(datei);
                foreach (string f in Directory.GetFiles(ordner, name + ".*json"))
                {
                    string rest = Path.GetFileName(f);
                    if (rest != name + ".json" && !IstFassung(rest, name)) continue;

                    string nach = Path.Combine(ziel, relativ, rest);
                    Directory.CreateDirectory(Path.GetDirectoryName(nach));
                    File.Copy(f, nach, true);
                    dateien++;
                }
            }

            if (fehlend.Count > 0)
                throw new BuildFailedException(
                    "[Showcase] Lesson chapters missing: " + string.Join(", ", fehlend));

            context.AddAdditionalPathToStreamingAssets(ziel, ShowcaseLessons.StreamingFolder);
            Debug.Log($"[Showcase] {dateien} lesson file(s) go into StreamingAssets/"
                      + ShowcaseLessons.StreamingFolder);
        }

        /// <summary>
        /// Die Kapitel der Schau und dazu jedes Kapitel, das ein Prefab im
        /// Feld nennt (<c>LessonBoard.ChapterFile</c>, <c>FeatureBlock.Chapter</c>),
        /// relativ zu Assets. Ein Feld, das auf keine Datei zeigt, wird
        /// gemeldet und nicht mitgenommen.
        /// </summary>
        internal static IEnumerable<string> AlleKapitel()
        {
            var alle = new HashSet<string>(ShowcaseLessons.ChapterFiles);
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                string pfad = AssetDatabase.GUIDToAssetPath(guid);
                bool eigenes = pfad.StartsWith("Assets/")
                               || (pfad.StartsWith("Packages/com.github.hka-imp.") && pfad.Contains("/Prefabs/"));
                if (!eigenes) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(pfad);
                if (go == null) continue;
                var felder = new List<string>();
                foreach (var t in go.GetComponentsInChildren<SmartXR.Showcase.Tcs.LessonBoard>(true)) felder.Add(t.ChapterFile);
                foreach (var b in go.GetComponentsInChildren<SmartXR.Blocks.FeatureBlock>(true)) felder.Add(b.Chapter);
                foreach (string f in felder)
                {
                    if (string.IsNullOrEmpty(f) || !f.EndsWith(".json")) continue;
                    string rein = f.Replace('\\', '/');
                    if (File.Exists(Path.Combine(Application.dataPath, rein))) alle.Add(rein);
                    else Debug.LogWarning($"[Showcase] {pfad} names a chapter that is not in Assets: {f}");
                }
            }
            return alle;
        }

        /// <summary><c>name.xx.json</c> mit einem Sprachkuerzel ohne weitere Punkte.</summary>
        private static bool IstFassung(string datei, string name)
        {
            if (!datei.StartsWith(name + ".") || !datei.EndsWith(".json")) return false;
            string kuerzel = datei.Substring(name.Length + 1, datei.Length - name.Length - 1 - ".json".Length);
            return kuerzel.Length > 0 && kuerzel.IndexOf('.') < 0;
        }
    }
}
