using System.Collections;
using System.Collections.Generic;
using SmartXR.Blocks;
using SmartXR.Showcase;
using SmartXR.Showcase.Tcs;
using TeachingContentSystem.Runtime.Core;
using UnityEngine;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Haengt an jeden Stand der Schau eine Lektionstafel
    /// (<see cref="LessonBoard"/>, Assembly <c>SmartXR.Showcase.Tcs</c>), die
    /// das TCS-Kapitel zum Thema des Standes zeigt: Folie fuer Folie, in
    /// Englisch oder Deutsch.
    ///
    /// WARUM EINE EIGENE TAFEL UND NICHT DAS TCS-PREFAB
    /// ------------------------------------------------
    /// Befund aus der Brille: *"erklaerende TCS fehlen immer noch"*, und zur
    /// Frage, was gemeint ist: *"es geht mir um das, was ich in die pedestals
    /// geklebt habe"*. In Szene 1 klebte am Podest das TCS.prefab mit
    /// ContentManager, Navigationszustand, Logos und Fortschritt. Das ist
    /// ein Kurs; ein Stand braucht ein Kapitel. Die Tafel liest das Kapitel
    /// als Datei und blaettert durch seine Folien, ohne Kursfortschritt.
    ///
    /// Die Sprache ist global (<c>TcsLanguage</c>), die Tafel folgt ihr.
    ///
    /// WELCHES KAPITEL
    /// ---------------
    /// Seit dem 02.12. zuerst das Feld <see cref="FeatureBlock.Chapter"/> des
    /// Standes (Befund G11: die Zuordnung hing allein am Namen der
    /// Stand-Wurzel). Ist es leer, gilt die Tabelle unten nach dem Titel des
    /// Standes; die Schau setzt das Feld nicht selbst, also bleibt fuer die
    /// eigenen Staende alles wie vorher.
    ///
    /// WO DIE KAPITEL LIEGEN UND WIE SIE IN DEN BUILD KOMMEN
    /// -----------------------------------------------------
    /// Sechs Staende zeigen das Kapitel ihres Moduls aus dessen
    /// <c>tcs/</c>-Ordner, die uebrigen ihre Kapitel unter
    /// <c>SmartXR.Showcase.Integration/tcs/</c>. Fuer den Build legt
    /// <c>ShowcaseLessonsBuild</c> (Editor) die Dateien von
    /// <see cref="ChapterFiles"/> samt Sprachfassungen unter
    /// <c>StreamingAssets/</c><see cref="StreamingFolder"/>; gelesen wird
    /// ueber <see cref="LessonSources"/>.
    /// </summary>
    public static class ShowcaseLessons
    {
        private const string Eigene = "SmartXR.Showcase.Integration/tcs/";

        /// <summary>Ordner unter StreamingAssets, in dem die Kapitel im Spieler liegen.</summary>
        public const string StreamingFolder = LessonSources.StreamingFolder;

        /// <summary>
        /// Schalter fuer die Kommandozeile des Spielers: Meldet, wie viele
        /// Kapitel geladen wurden, und beendet ihn.
        /// </summary>
        public const string CheckSwitch = "-smartxr-lessons-check";

        /// <summary>
        /// Alle Kapiteldateien, die die Tafeln der Schau zeigen, relativ zu
        /// Assets und mit Schraegstrichen. Fuer den Build, der sie mitnimmt.
        /// </summary>
        public static IEnumerable<string> ChapterFiles => new HashSet<string>(Kapitel.Values);

        /// <summary>Titel des Standes zu Kapiteldatei, relativ zu Assets.</summary>
        private static readonly Dictionary<string, string> Kapitel = new Dictionary<string, string>
        {
            { "Forward kinematics", "SmartXR.Module.ForwardKinematics/tcs/forward_kinematics.json" },
            { "Inverse kinematics", Eigene + "inverse_kinematics.json" },
            { "Eight configurations", Eigene + "configurations.json" },
            { "Jacobian and manipulability", "SmartXR.Module.Jacobian/tcs/jacobian.json" },
            { "Cartesian compliance", "SmartXR.Module.Compliance/tcs/stiffness.json" },
            { "Singularities", "SmartXR.Module.Jacobian/tcs/singularities.json" },
            { "Workspace", "SmartXR.Module.Workspace/tcs/workspace.json" },
            { "Five-axis arm", Eigene + "five_axis.json" },
            { "Matrix board", Eigene + "pose_matrix.json" },
            { "Velocity vector", Eigene + "tool_velocity.json" },
            { "Path planning", Eigene + "path_planning.json" },
            { "ROS interface", Eigene + "ros_interface.json" },
            { "Robot library", Eigene + "robot_library.json" },
            { "URDF versus DH", "SmartXR.Module.ForwardKinematics/tcs/conventions.json" },
            { "Behavior trees", "SmartXR.Module.BehaviorTrees/tcs/behavior_trees.json" },
        };

        /// <summary>Links aussen, jenseits des Bedienfelds, wie vorher.</summary>
        private const float Seite = -(ShowcaseStation.BoardSide + 0.95f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Anmelden()
        {
            FeatureShowcase.Extend -= Anbauen;
            FeatureShowcase.Extend += Anbauen;
        }

        /// <summary>
        /// Ein Bild spaeter als alle anderen: Die Staende der Module melden
        /// sich ebenfalls ueber Extend an, und in welcher Reihenfolge, ist
        /// nicht zugesichert. Nach einem Bild stehen alle.
        /// </summary>
        private static void Anbauen(FeatureShowcase schau)
        {
            schau.StartCoroutine(NachEinemBild(schau));
        }

        /// <summary>Das Kapitel eines Standes: Feld am Baustein, sonst die Tabelle nach Titel.</summary>
        private static string KapitelVon(ShowcaseStation stand)
        {
            FeatureBlock block = stand.Root != null ? stand.Root.GetComponent<FeatureBlock>() : null;
            if (block != null && !string.IsNullOrEmpty(block.Chapter)) return block.Chapter;
            return Kapitel.TryGetValue(stand.Title, out string datei) ? datei : null;
        }

        private static IEnumerator NachEinemBild(FeatureShowcase schau)
        {
            yield return null;
            if (schau == null) yield break;

#if !UNITY_EDITOR
            yield return LessonSources.Preload(ChapterFiles);
            if (schau == null) yield break;
#endif
            int tafeln = 0;
            foreach (ShowcaseStation stand in schau.Stations)
            {
                string datei = KapitelVon(stand);
                if (datei == null) continue;

                var ort = new GameObject("Lektionstafel");
                ort.transform.SetParent(stand.Root, false);
                ort.transform.localPosition = new Vector3(
                    Seite, ShowcaseStation.BoardHeight, ShowcaseStation.BoardDistance);
                ort.transform.localRotation = ShowcaseStation.SurfaceRotation(-1f);
                LessonBoard tafel = ort.AddComponent<LessonBoard>();
                tafel.BuildOnStart = false;
                tafel.ChapterFile = datei;
                tafel.Build();
                tafeln++;

                // Die Lektion flimmert wie die Tafel daneben und wird wie sie
                // eine Compositor-Ebene, solange ihr Stand wach ist.
                BoardLayerHook.Offer(stand, tafel.Board);
            }
            Debug.Log($"[Showcase] {tafeln} lesson boards attached.");

            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), CheckSwitch) >= 0)
                Pruefen(tafeln);
        }

        /// <summary>
        /// Nur mit <see cref="CheckSwitch"/>: meldet, was geladen ist, und
        /// beendet den Spieler; Rueckgabewert 0, wenn jedes Kapitel da ist.
        /// </summary>
        private static void Pruefen(int tafeln)
        {
            int grund = 0, fassungen = 0, gesamt = 0;
            foreach (string datei in ChapterFiles)
            {
                gesamt++;
                if (LessonSources.ReadDelivered(datei) != null) grund++;
                foreach (string sprache in TcsLanguage.Available)
                    if (sprache != TcsLanguage.Fallback
                        && LessonSources.ReadDelivered(LessonSources.Variant(datei, sprache)) != null)
                        fassungen++;
            }
            Debug.Log($"[Showcase] Lesson check: {grund} of {gesamt} chapters loaded, "
                      + $"{fassungen} translations, {tafeln} boards, from "
                      + $"{Application.streamingAssetsPath}/{StreamingFolder}");
            Application.Quit(grund == gesamt && gesamt > 0 ? 0 : 1);
        }
    }
}
