using System.Collections;
using UnityEngine;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Laedt die Roboterbibliothek im Hintergrund, sobald die Szene da ist,
    /// mit festem Zeitbudget je Bild.
    ///
    /// Vorher geschah alles auf einen Schlag beim ersten Wecken des Standes
    /// "Robot library", und der Editor stand dabei sekundenlang. Jetzt kennt
    /// der Stand die Namen aus <see cref="RobotLibraryIndex"/>, ohne etwas zu
    /// laden; ein Modell, das er braucht, bevor es hier an der Reihe war,
    /// laedt er selbst.
    ///
    /// Nur wenn die Szene eine Schau enthaelt: Andere Szenen brauchen die
    /// Bibliothek nicht, und 229 Modelle im Speicher sind kein Geschenk.
    ///
    /// Die Suche nach den <b>beigelegten</b> Modellen
    /// (<see cref="ShowcaseRobots.Load"/>) startet weiter in
    /// <c>FeatureShowcase.Start</c>. Sie hier zu starten haette zwei Suchen
    /// nebeneinander laufen lassen, und zweimal dasselbe Bundle zu laden
    /// ist im Player ein Fehler. Sie ist ohnehin kurz: zwei Modelle.
    /// </summary>
    public sealed class RobotLibraryPreloader : MonoBehaviour
    {
        /// <summary>Zeit je Bild fuer das Laden, in Sekunden.</summary>
        public static float BudgetPerFrame = 0.004f;

        /// <summary>Abschalten, etwa fuer Messungen ohne Hintergrundlast.</summary>
        public static bool Enabled = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Starten()
        {
            if (!Enabled) return;
            if (Object.FindAnyObjectByType<FeatureShowcase>() == null) return;

            var go = new GameObject("Robot library preloader");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<RobotLibraryPreloader>();
        }

        private IEnumerator Start()
        {
            RobotLibraryIndex.Model[] alle = RobotLibraryIndex.FolderModels();
            if (alle.Length == 0)
            {
                Destroy(gameObject);
                yield break;
            }

            // Ein Bild warten: Zuerst baut die Schau ihre Staende.
            yield return null;

            var uhr = System.Diagnostics.Stopwatch.StartNew();
            float beginn = Time.realtimeSinceStartup;
            int geladen = 0;

            foreach (RobotLibraryIndex.Model m in alle)
            {
                if (m.IsLoaded) continue;
                _ = m.Template;
                geladen++;
                if (uhr.Elapsed.TotalSeconds >= BudgetPerFrame)
                {
                    yield return null;
                    uhr.Restart();
                }
            }

            if (geladen > 0)
                Debug.Log($"[Showcase] Robot library: {geladen} models loaded in the background "
                          + $"over {Time.realtimeSinceStartup - beginn:F1} s.");
            Destroy(gameObject);
        }
    }
}
