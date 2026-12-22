using System.Collections;
using System.Text;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Baut die Schau einmal ganz auf und schreibt auf, was dabei herauskommt.
    ///
    /// WOFUER DAS GUT IST
    /// ------------------
    /// Es ersetzt das Nachsehen in der Brille fuer alles, was sich in Zahlen
    /// fassen laesst. Drei Befunde aus der Brille -- SO-101 fehlt,
    /// Bibliothek leer, Zweigstand steht still -- liessen sich am Quelltext
    /// allein nicht entscheiden, weil der Editor offen war.
    /// Lesen reichte nicht.
    ///
    /// Dieser Test laesst die Schau laufen und prueft die drei Dinge, die
    /// nachher in der Brille sichtbar werden: Gibt es die beigelegten
    /// Modelle, bringen sie Netze mit, und findet der Zweigstand eine Bahn,
    /// auf der ueberhaupt etwas fahrbar ist.
    /// </summary>
    public class SchauBautAufTests
    {
        private GameObject schau;

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            FeatureShowcase.BranchSearch = false;
            ShowcaseChain.ResetFrames();
        }

        /// <summary>
        /// Liegt zu jedem beigelegten Modell auch etwas Sichtbares bei?
        ///
        /// Gemeldet wurde zweimal dasselbe: Der SO-101 ist nicht da, und in
        /// der Bibliothek laedt nur der KR 10. Beides laeuft auf dieselbe
        /// Frage hinaus, und sie ist in einem Test zu beantworten.
        /// </summary>
        [UnityTest]
        public IEnumerator JedesBeigelegteModellHatNetze()
        {
            yield return ShowcaseRobots.Load();

            var bericht = new StringBuilder();
            bericht.AppendLine($"Herkunft: {ShowcaseRobots.Origin}");

            int ohneNetze = 0;
            foreach (string name in ShowcaseRobots.Names)
            {
                GameObject vorbild = ShowcaseRobots.Template(name);
                if (vorbild == null)
                {
                    bericht.AppendLine($"  {name}: KEIN VORBILD");
                    ohneNetze++;
                    continue;
                }

                // Ueber den Weg der Schau und nicht ueber ein nacktes
                // Instantiate: Erst Verankern und ein paar Physikschritte
                // stellen die Glieder dorthin, wo sie stehen. Ein frisch
                // kopiertes Prefab liegt noch in seiner Ruhelage, und die
                // sieht bei einem URDF-Import flach aus.
                var buehne = new GameObject("Messbuehne");
                ShowcaseModel gestellt = ShowcaseModel.Place(buehne.transform, name);
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();

                GameObject probe = buehne;

                // Nur was wirklich gezeichnet wird. Ein URDF-Import haengt
                // neben jedes Sichtnetz ein Kollisionsnetz und schaltet es
                // ab, und die Huelle eines abgeschalteten Renderers ist
                // veraltet: Sie liegt im Ursprung und zieht die Gesamthuelle
                // dorthin. Genau daran ist der SO-101 zunaechst fuer flach
                // gehalten worden.
                var netze = probe.GetComponentsInChildren<Renderer>(false);
                var koerper = probe.GetComponentsInChildren<ArticulationBody>(true);

                Bounds b = default;
                bool erst = true;
                foreach (Renderer r in netze)
                {
                    if (!r.enabled) continue;
                    if (erst) { b = r.bounds; erst = false; }
                    else b.Encapsulate(r.bounds);

                    Vector3 s = r.bounds.size;
                    if (s.x < 1e-4f && s.y < 1e-4f && s.z < 1e-4f)
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        Mesh netz = mf != null ? mf.sharedMesh : null;
                        bericht.AppendLine(
                            $"      leere Huelle: {r.name}  "
                            + $"MeshFilter {(mf != null ? "da" : "FEHLT")}  "
                            + $"Netz {(netz != null ? netz.name : "null")}  "
                            + $"Ecken {(netz != null ? netz.vertexCount : 0)}  "
                            + $"Netzhuelle {(netz != null ? netz.bounds.size.ToString() : "-")}  "
                            + $"Material {(r.sharedMaterial != null ? r.sharedMaterial.name : "null")}  "
                            + $"Skala {r.transform.lossyScale.ToString()}");
                    }
                }

                SerialChain kette = ShowcaseRobots.DeriveChain(name, out Pose _);

                bericht.AppendLine(
                    $"  {name}: {koerper.Length} Koerper, "
                    + $"{(kette != null ? kette.Dof.ToString() : "?")} Kettengelenke, "
                    + $"{netze.Length} Renderer, "
                    + (erst ? "KEINE AUSDEHNUNG"
                            : $"Ausdehnung {b.size.x:F3} x {b.size.y:F3} x {b.size.z:F3} m, "
                              + $"Mitte {b.center}, Werkzeugpunkt "
                              + $"{(gestellt != null ? gestellt.ToolPoint.ToString() : "?")}"));

                if (netze.Length == 0 || erst) ohneNetze++;
                Object.Destroy(probe);
            }

            Debug.Log("[Modelle] " + bericht);

            Assert.Greater(ShowcaseRobots.Names.Count, 0,
                           "Es liegt kein einziges Modell bei.\n" + bericht);
            Assert.Zero(ohneNetze,
                        $"{ohneNetze} beigelegte Modelle bringen nichts Sichtbares "
                        + "mit.\n" + bericht);
        }

        /// <summary>
        /// Baut die Schau auf und sieht nach, dass alle Staende stehen.
        ///
        /// Der eigentliche Gewinn steht im Protokoll: Die Schau meldet dort
        /// die abgeleiteten Kennwerte, die gefundene Zweigbahn mit ihren drei
        /// Zahlen und zu jedem Modell, ob es gefunden wurde.
        /// </summary>
        [UnityTest]
        public IEnumerator AlleStaendeStehen()
        {
            // Die Zweigbahn beim Aufbauen neu suchen: Der Test ist der
            // Ort, an dem die festgeschriebene Bahn nachgerechnet wird.
            FeatureShowcase.BranchSearch = true;

            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();

            // Ein paar Bilder, damit Start, das Laden der Modelle und der
            // erste Takt durch sind.
            for (int i = 0; i < 30; i++) yield return null;

            int staende = 0;
            foreach (Transform t in schau.transform)
                if (t.name.Length > 2 && char.IsDigit(t.name[0])) staende++;

            Debug.Log($"[Schau] {staende} Staende gebaut.");

            Assert.GreaterOrEqual(staende, 10,
                $"Nur {staende} Staende gebaut, erwartet mindestens zehn.");
        }
    }
}
