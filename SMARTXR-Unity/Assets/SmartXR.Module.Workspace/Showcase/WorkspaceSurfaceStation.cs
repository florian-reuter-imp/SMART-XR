using System;
using System.Collections.Generic;
using SmartXR.Kinematics;
using SmartXR.Showcase;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.Workspace.Showcase
{
    /// <summary>
    /// Baut die Arbeitsraumflaeche an den Stand "Workspace" der Schau an.
    ///
    /// WARUM EIN ANBAU UND KEIN EIGENER STAND
    /// --------------------------------------
    /// Der Stand gehoert der Schau: Er steht auf Platz 6, laeuft auch ohne
    /// dieses Modul und zeigt dann die Punkte. Die Flaeche gehoert diesem
    /// Modul, denn hier liegt die Huelle (<see cref="WorkspaceHullMesh"/>,
    /// <see cref="WorkspaceShells"/>, <see cref="WorkspaceShellView"/>).
    /// Die Schau gibt dafuer einen Haken heraus,
    /// <see cref="WorkspaceStationHook"/>, mit derselben Kinematik, denselben
    /// Einstellungen und derselben inneren Grenze wie ihre Punkte. So zeigen
    /// Punkte und Flaeche dieselben Grenzen.
    ///
    /// Die Abhaengigkeit laeuft nur vom Modul zur Schau. Diese Assembly
    /// verschwindet ohne das Paket ueber <c>defineConstraints</c>
    /// <c>SMARTXR_SHOWCASE</c>, wie bei ForwardKinematics und BehaviorTrees.
    ///
    /// WAS DER ANBAU TUT
    /// -----------------
    /// Zwei Knoepfe (Surface, Cut), eine Zeile Messwerte, ein Absatz Tafel.
    /// Gerechnet wird beim ersten Wecken, ueber Bilder verteilt, je Lesart
    /// einmal; danach wird nur umgeschaltet. Resample rechnet neu.
    /// </summary>
    public static class WorkspaceSurfaceStation
    {
        /// <summary>
        /// Spalten rund um die Hochachse im feinen Durchgang. Gerade, damit der
        /// Schnitt genau auf zwei Spalten liegt.
        ///
        /// ZWEI DURCHGAENGE
        /// ----------------
        /// Befund aus der Brille: Die Schalen waren "sehr eckig". 64 x 32
        /// statt 32 x 16 viertelt die Facetten. Gemessen am 17.11.
        /// (ArbeitsraumProbeTests, Editor): rund 1,1 ms je Strahl, aussen
        /// und Hohlraum zusammen, vier Ausrichtungen. 2048 Strahlen sind
        /// damit etwa 2,3 s Rechnung, bei 4 ms je Bild gut 500 Bilder.
        ///
        /// So lange soll niemand vor einem leeren Podest stehen. Deshalb
        /// erst grob (<see cref="GrobMeridians"/> x <see cref="GrobParallels"/>,
        /// rund 0,6 s), das steht nach etwa zwei Sekunden, dann fein im
        /// Hintergrund; die Messwerte zeigen den Fortschritt, und die feine
        /// Fassung ersetzt die grobe, sobald sie fertig ist.
        /// </summary>
        public const int Meridians = 64;

        /// <summary>Zeilen von Pol zu Pol im feinen Durchgang.</summary>
        public const int Parallels = 32;

        /// <summary>Spalten im groben Durchgang.</summary>
        public const int GrobMeridians = 32;

        /// <summary>Zeilen im groben Durchgang.</summary>
        public const int GrobParallels = 16;

        /// <summary>Rechenzeit je Bild. Klein, weil die Brille rund 11 ms je Bild hat.</summary>
        private const double BudgetMs = 4.0;

        /// <summary>Was die Tafel ueber die Flaeche sagt, angehaengt an den Text der Schau.</summary>
        private const string Zusatz =
            "\n\n<b>The surface.</b> From the foot, 64 x 32 rays go out in "
            + "all directions. On each ray the solver looks for the "
            + "farthest point the hand can reach: these points form the "
            + "<color=#9fe8b0>green shell</color>, the outer boundary. "
            + "From the middle of the hollow around the shoulder, the "
            + "same number of rays find its edge: the "
            + "<color=#ffb86b>orange shell</color>. The workspace is the "
            + "space outside the orange and inside the green shell. The "
            + "dots are a coarser sample of the same two boundaries.\n\n"
            + "<b>Cut: on</b> removes the half facing you. The bold edge "
            + "lies in the vertical plane through axis 1: that is the "
            + "side view of the workspace a data sheet prints. "
            + "<b>Surface</b> shows or hides the shells.\n\n"
            + "The shells are flat pieces between neighbouring rays, so "
            + "they are an approximation of the true boundary. One "
            + "distance per ray cannot show a further pocket; the volume "
            + "in the readout would count it as reachable. "
            + "<b>Resample</b> also recomputes the surface.";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Anmelden()
        {
            // Erst abmelden, dann anmelden: Beim zweiten Szenenstart im
            // Editor laeuft diese Methode erneut.
            WorkspaceStationHook.Created -= Anbauen;
            WorkspaceStationHook.Created += Anbauen;
        }

        private static void Anbauen(WorkspaceStationHook haken)
        {
            ShowcaseStation stand = haken.Station;

            // Vorgabe: an und aufgeschnitten, damit der Roboter frei steht.
            bool geweckt = false;
            bool flaecheAn = true;
            bool schnittAn = true;
            int lauf = 0;
            var ansichten = new Dictionary<ReachabilityKind, WorkspaceShellView>();
            var inArbeit = new HashSet<ReachabilityKind>();
            var fein = new HashSet<ReachabilityKind>();
            string zeile = "";
            Button flaecheKnopf = null;
            Button schnittKnopf = null;

            // Was vor der Schnittebene liegt, also auf der Seite des
            // Betrachters, geht auch bei den Punkten aus.
            Func<Vector3, bool> hinterDemSchnitt = lage => lage.z >= -0.001f;

            stand.Explain(haken.Explanation + Zusatz);

            flaecheKnopf = stand.AddButton("Surface: on", () =>
            {
                flaecheAn = !flaecheAn;
                Bauen();
                Anzeigen();
            });

            schnittKnopf = stand.AddButton("Cut: on", () =>
            {
                schnittAn = !schnittAn;
                Anzeigen();
            });

            haken.SettingsChanged += () =>
            {
                Bauen();
                Anzeigen();
            };

            haken.Resampled += () =>
            {
                foreach (WorkspaceShellView v in ansichten.Values) v.Dispose();
                ansichten.Clear();
                inArbeit.Clear();
                fein.Clear();
                lauf++;
                zeile = "";
                Bauen();
                Anzeigen();
            };

            // Gerechnet wird erst, wenn jemand davorsteht, wie die Punkte.
            // Jedes Wecken zeigt, was im Schlaf fertig wurde (siehe Anzeigen).
            stand.OnWake(() =>
            {
                if (!geweckt)
                {
                    geweckt = true;
                    Bauen();
                }
                Anzeigen();
            });

            Anzeigen();

            void Bauen()
            {
                if (!geweckt || !flaecheAn) return;

                EnvelopeSettings e = haken.Settings;
                ReachabilityKind art = e.Kind;
                if (fein.Contains(art) || inArbeit.Contains(art)) return;

                // Gibt es schon die grobe Fassung, kommt jetzt die feine.
                bool verfeinern = ansichten.ContainsKey(art);
                int m = verfeinern ? Meridians : GrobMeridians;
                int p = verfeinern ? Parallels : GrobParallels;

                inArbeit.Add(art);
                int meinLauf = lauf;

                // Die Mitte des Hohlraums einmal je Rechnung, nicht je Strahl.
                Vector3? mitte = haken.InnerCenter?.Invoke(e);
                // Geschickt (oder ohne Hohlraum auf der Achse 1): Innenschale
                // je Strahl von der aeusseren Grenze nach innen, wie die Punkte.
                bool vonAussen = haken.InnerFromOuter?.Invoke(e) ?? false;

                // Die Koroutine laeuft auf der Schau und nicht auf der
                // Buehne: Die Buehne eines schlafenden Standes ist aus, und
                // mit ihr stuende die Rechnung.
                haken.Showcase.StartCoroutine(WorkspaceShells.Compute(
                    haken.Kinematics, e, m, p, mitte, haken.InnerBoundary,
                    BudgetMs,
                    anteil =>
                    {
                        if (meinLauf != lauf || art != haken.Settings.Kind || !flaecheAn) return;
                        int prozent = Mathf.RoundToInt(anteil * 100f);
                        zeile = verfeinern && ansichten.TryGetValue(art, out WorkspaceShellView grob)
                            ? Zusammenfassung(grob.Shells) + $"; refining: {prozent} %"
                            : $"Building the surface ... {prozent} %";
                        haken.SetReadoutLine(zeile);
                    },
                    (schalen, fehler) =>
                    {
                        if (meinLauf != lauf) return;
                        inArbeit.Remove(art);
                        if (schalen == null)
                        {
                            zeile = $"<color=#ff8080>Surface failed: {fehler}</color>";
                            haken.SetReadoutLine(zeile);
                            return;
                        }

                        WorkspaceShellView neu;
                        try
                        {
                            neu = WorkspaceShellView.Create(schalen, stand.Stage);
                        }
                        catch (Exception ex)
                        {
                            zeile = $"<color=#ff8080>Surface failed: {ex.Message}</color>";
                            haken.SetReadoutLine(zeile);
                            return;
                        }

                        // Die feine ersetzt die grobe erst, wenn sie steht:
                        // So ist nie ein leeres Podest zu sehen.
                        if (ansichten.TryGetValue(art, out WorkspaceShellView alt)) alt.Dispose();
                        ansichten[art] = neu;
                        if (verfeinern) fein.Add(art);
                        Anzeigen();

                        // Gleich weiter zur feinen Fassung, solange diese
                        // Lesart gezeigt wird; sonst beim naechsten Umschalten.
                        if (!verfeinern) Bauen();
                    },
                    vonAussen));
            }

            void Anzeigen()
            {
                ReachabilityKind jetzt = haken.Settings.Kind;
                // Wird eine Schale fertig, waehrend der Stand schlaeft, bleibt
                // sie aus: Die Rechnung endet in einer Koroutine, also vor dem
                // LateUpdate des Vorhangs, und ein Bild lang stuende die neue
                // Schale sonst am schlafenden Stand.
                foreach (KeyValuePair<ReachabilityKind, WorkspaceShellView> kv in ansichten)
                    kv.Value.Show(stand.IsAwake && flaecheAn && kv.Key == jetzt, schnittAn);

                haken.SetPointFilter(schnittAn ? hinterDemSchnitt : null);

                if (!flaecheAn)
                    zeile = "";
                else if (ansichten.TryGetValue(jetzt, out WorkspaceShellView ansicht))
                    zeile = Zusammenfassung(ansicht.Shells);
                else if (inArbeit.Contains(jetzt))
                    zeile = "Building the surface ...";
                haken.SetReadoutLine(zeile);

                ShowcaseStyle.SetButtonLabel(flaecheKnopf, flaecheAn ? "Surface: on" : "Surface: off");
                ShowcaseStyle.SetButtonLit(flaecheKnopf, flaecheAn);
                ShowcaseStyle.SetButtonLabel(schnittKnopf, schnittAn ? "Cut: on" : "Cut: off");
                ShowcaseStyle.SetButtonLit(schnittKnopf, schnittAn);
            }
        }

        /// <summary>Eine Zeile fuer die Messwerte der Tafel.</summary>
        private static string Zusammenfassung(WorkspaceShells s)
            // Kurz, weil der Kasten fuer Messwerte nur drei Zeilen fasst.
            => $"Surface ({s.Meridians} x {s.Parallels}): about {s.Volume():0.00} m<sup>3</sup>, "
               + $"{s.ComputeMilliseconds / 1000.0:0.0} s in {s.Frames} frames";
    }
}
