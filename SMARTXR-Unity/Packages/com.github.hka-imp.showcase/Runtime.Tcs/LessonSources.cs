using System.Collections;
using System.Collections.Generic;
using TeachingContentSystem.Runtime.Core;
using UnityEngine;

namespace SmartXR.Showcase.Tcs
{
    /// <summary>
    /// Woher Lektionstafeln (<see cref="LessonBoard"/>) ihre Kapitel lesen.
    ///
    /// Im Editor direkt aus Assets: Wer eine Datei aendert, sieht es beim
    /// naechsten Start oder Sprachwechsel. Im Spieler aus einem Vorrat, der
    /// beim Start aus <c>StreamingAssets/</c><see cref="StreamingFolder"/>
    /// gelesen wird (<see cref="Preload"/>, ueber UnityWebRequest, weil
    /// StreamingAssets auf Android in der APK stecken), davor ein Ordner auf
    /// dem Geraet (<c>persistentDataPath/</c><see cref="StreamingFolder"/>),
    /// der einzelne Kapitel ersetzen darf. Pfade sind immer relativ zu
    /// Assets, mit Schraegstrichen.
    ///
    /// Bis zum 02.12. Teil von <c>ShowcaseLessons</c> (Assembly-CSharp).
    /// </summary>
    public static class LessonSources
    {
        /// <summary>Ordner unter StreamingAssets, in dem die Kapitel im Spieler liegen.</summary>
        public const string StreamingFolder = "SmartXR.Lessons";

        /// <summary>Im Spieler: Pfad relativ zu Assets zu Inhalt, beim Start gefuellt.</summary>
        public static readonly MemorySource Store = new MemorySource("StreamingAssets/" + StreamingFolder);

        /// <summary>Nur fuer Tests: ersetzt alle Quellen. null: die gewoehnlichen.</summary>
        public static ContentResolver Override { get; set; }

        /// <summary>
        /// Die ausgelieferten Kapitel: im Editor frisch aus Assets, im
        /// Spieler der beim Start gelesene Vorrat.
        /// </summary>
        public static ICourseSource Delivered =>
#if UNITY_EDITOR
            new FolderSource(Application.dataPath, "Assets");
#else
            Store;
#endif

        /// <summary>Wo die Tafeln suchen, in dieser Reihenfolge.</summary>
        public static ContentResolver Resolver
        {
            get
            {
                if (Override != null) return Override;
#if UNITY_EDITOR
                return new ContentResolver(Delivered);
#else
                return new ContentResolver(FolderSource.PersistentData(StreamingFolder), Delivered);
#endif
            }
        }

        /// <summary>Die Fassung einer Kapiteldatei in einer Sprache.</summary>
        public static string Variant(string file, string language) => ContentResolver.Variant(file, language);

        /// <summary>Der ausgelieferte Inhalt genau dieser Datei, oder null (ohne Ueberschreibungen).</summary>
        public static string ReadDelivered(string file)
            => Delivered.TryReadText(file, out string inhalt) ? inhalt : null;

        /// <summary>
        /// Liest Kapitel in allen Sprachen aus StreamingAssets in den
        /// Vorrat. Eine fehlende Sprachfassung ist kein Fehler; ein
        /// fehlendes Grundkapitel wird gemeldet.
        /// </summary>
        public static IEnumerator Preload(IEnumerable<string> files)
        {
            Store.Clear();
            foreach (string datei in files)
            {
                yield return Holen(datei, true);
                foreach (string sprache in TcsLanguage.Available)
                    if (sprache != TcsLanguage.Fallback)
                        yield return Holen(Variant(datei, sprache), false);
            }
        }

        private static IEnumerator Holen(string datei, bool pflicht)
        {
            string url = Application.streamingAssetsPath + "/" + StreamingFolder + "/" + datei;
            if (!url.Contains("://")) url = "file:///" + url;

            using (var anfrage = UnityEngine.Networking.UnityWebRequest.Get(url))
            {
                yield return anfrage.SendWebRequest();
                if (anfrage.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                    Store.Set(datei, anfrage.downloadHandler.text);
                else if (pflicht)
                    Debug.LogWarning($"[Showcase] Lesson chapter missing from the build: {url} ({anfrage.error})");
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Zuruecksetzen() => Override = null;
    }
}
