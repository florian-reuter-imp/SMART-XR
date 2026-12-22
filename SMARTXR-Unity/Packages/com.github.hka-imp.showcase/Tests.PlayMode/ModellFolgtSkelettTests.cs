using System.Collections;
using System.Text;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Folgt das Modell dem, was die Kette rechnet?
    ///
    /// WARUM DIESER TEST IM PLAY-MODUS LAEUFT
    /// --------------------------------------
    /// Alles, was sich ohne Physik pruefen liess, war geprueft, und es
    /// stimmte scheinbar: 0,0 mm zwischen abgeleiteter Kette und Modellkette.
    /// In der Brille lagen Roboter und Striche trotzdem auseinander.
    ///
    /// Dieser Test hat gezeigt, dass die Rechenprobe die Spalten
    /// verwechselte, und <b>wo</b> es auseinanderlief: Achse 1 stand im
    /// Modell senkrecht und in der Kette waagerecht, also 90 Grad daneben.
    /// Deshalb bleibt er liegen.
    ///
    /// WAS HIER VERGLEICHBAR IST UND WAS NICHT
    /// ---------------------------------------
    /// <b>Nicht</b> die Gelenkpunkte. Die Kette legt den Rahmen von Achse 1
    /// in den Fuss, das URDF legt ihn 0,4 m hoeher auf dieselbe Achse. Das
    /// ist ein Unterschied in der Buchfuehrung und keiner in der Kinematik.
    ///
    /// Verglichen wird, was von der Lage der Rahmen unabhaengig ist: die
    /// <b>Richtung</b> jeder Achse in der Welt und der <b>Werkzeugpunkt</b>.
    /// </summary>
    public class ModellFolgtSkelettTests
    {
        private const string Sechsachser = "kr10r1100sixx";

        /// <summary>Soviel darf der Werkzeugpunkt auseinanderliegen.</summary>
        private const float Schranke = 0.001f;

        private GameObject buehne;

        [TearDown]
        public void Aufraeumen()
        {
            if (buehne != null) Object.Destroy(buehne);
            ShowcaseChain.ResetFrames();
        }

        [UnityTest]
        public IEnumerator ModellUndSkelettTreffenDenselbenWerkzeugpunkt()
        {
            OpwDerivation d = ShowcaseRobots.DeriveParameters(Sechsachser);
            if (d == null)
            {
                Assert.Ignore($"Kein Modell '{Sechsachser}' beigelegt. "
                              + "Ohne Geometrie gibt es nichts zu vergleichen.");
                yield break;
            }

            Assert.IsTrue(d.Usable, "Die Ableitung ist nicht brauchbar: " + d.Verdict);

            // Dieselbe Verteilung der Rahmen wie in FeatureShowcase.
            ShowcaseChain.RobotFrame = d.Base;
            ShowcaseChain.SolverBase = d.Base;
            ShowcaseChain.ToolFrame = d.Tool;

            // Bewusst verschoben und verdreht: Ein Fehler im Rahmen faellt
            // nur auf, wenn die Buehne nicht im Ursprung steht.
            buehne = new GameObject("Buehne");
            buehne.transform.position = new Vector3(3f, 0.55f, -2f);
            buehne.transform.rotation = Quaternion.Euler(0f, 37f, 0f);

            SerialChain kette = OpwChain.Build(d.Parameters);
            var skelett = new ShowcaseChain(buehne.transform, kette, Color.white);
            ShowcaseModel modell = ShowcaseModel.Place(buehne.transform, Sechsachser);

            Assert.IsNotNull(modell, "Modell liess sich nicht aufstellen.");
            Assert.AreEqual(kette.Dof, modell.JointCount,
                            "Kette und Modell haben verschieden viele Gelenke.");

            var q = new[] { 0.3f, -0.5f, 0.4f, 0.2f, -0.6f, 0.25f };

            skelett.SetRadians(q);
            modell.Set(q);

            // Der Physikmotor braucht Schritte, bevor ein Articulation Body
            // seine Stellung zeigt.
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();

            var achsen = new Vector3[kette.Dof];
            var punkte = new Vector3[kette.Dof];
            kette.Frames(q, skelett.Base, punkte, achsen);

            var bericht = new StringBuilder();
            bericht.AppendLine("Befehl gegen Istwert, und die Achsen in der Welt:");
            for (int i = 0; i < kette.Dof; i++)
            {
                var a = modell.Actuator(i);
                Vector3 imModell = a != null
                    ? (a.Transform.rotation * a.AxisInOwnFrame).normalized : Vector3.zero;
                float dot = Vector3.Dot(achsen[i].normalized, imModell);

                bericht.AppendLine(
                    $"  Achse {i + 1}: befohlen {q[i]:F4}, gelesen "
                    + $"{(a != null ? a.Position : float.NaN):F4} rad   "
                    + $"Kette {achsen[i]}  Modell {imModell}  dot {dot:+0.000;-0.000}");
            }

            Vector3 tcpSkelett = skelett.Tcp.position;
            Vector3 tcpModell = modell.ToolPoint;
            float tcpAbstand = Vector3.Distance(tcpSkelett, tcpModell);
            bericht.AppendLine($"  Werkzeug: Skelett {tcpSkelett}, Modell {tcpModell}, "
                               + $"Abstand {tcpAbstand * 1000f:F2} mm");

            Debug.Log(bericht.ToString());

            for (int i = 0; i < kette.Dof; i++)
            {
                var a = modell.Actuator(i);
                if (a == null) continue;
                Vector3 imModell = (a.Transform.rotation * a.AxisInOwnFrame).normalized;
                float dot = Vector3.Dot(achsen[i].normalized, imModell);
                Assert.GreaterOrEqual(Mathf.Abs(dot), 0.999f,
                    $"Achse {i + 1} zeigt in eine andere Richtung.\n" + bericht);
            }

            Assert.LessOrEqual(tcpAbstand, Schranke,
                "Der Werkzeugpunkt liegt zu weit auseinander.\n" + bericht);
        }

        /// <summary>
        /// Dasselbe fuer den Fuenfachser, und zwar ohne OPW.
        ///
        /// Fuer fuenf Achsen gibt es keine geschlossene Loesung, also auch
        /// keine Kennwerte, die man ableiten koennte. Die Kette kommt
        /// unmittelbar aus dem Modell, und genau die muss das Skelett
        /// zeichnen.
        ///
        /// Dieser Weg ist der kuerzere und zugleich der strengere: Zwischen
        /// Modell und Kette steht keine Umrechnung mehr, die etwas gerade
        /// biegen koennte.
        /// </summary>
        [UnityTest]
        public IEnumerator FuenfachserFolgtSeinerKette()
        {
            const string Fuenfachser = "SO101Articulation";

            SerialChain kette = ShowcaseRobots.DeriveChain(Fuenfachser,
                                                             out Pose rahmen);
            if (kette == null)
            {
                Assert.Ignore($"Kein Modell '{Fuenfachser}' beigelegt.");
                yield break;
            }

            buehne = new GameObject("Buehne");
            buehne.transform.position = new Vector3(-1.5f, 0.55f, 4f);
            buehne.transform.rotation = Quaternion.Euler(0f, -112f, 0f);

            var skelett = new ShowcaseChain(buehne.transform, kette, Color.white,
                                            rahmen: rahmen);
            ShowcaseModel modell = ShowcaseModel.Place(buehne.transform,
                                                              Fuenfachser);

            Assert.IsNotNull(modell, "Modell liess sich nicht aufstellen.");
            Assert.AreEqual(kette.Dof, modell.JointCount,
                            "Kette und Modell haben verschieden viele Gelenke.");

            var q = new float[kette.Dof];
            for (int i = 0; i < q.Length; i++) q[i] = 0.15f * (i + 1) * (i % 2 == 0 ? 1f : -1f);

            skelett.SetRadians(q);
            modell.Set(q);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();

            var achsen = new Vector3[kette.Dof];
            var punkte = new Vector3[kette.Dof];
            kette.Frames(q, skelett.Base, punkte, achsen);

            var bericht = new StringBuilder();
            bericht.AppendLine($"Fuenfachser '{Fuenfachser}', {kette.Dof} Gelenke:");
            for (int i = 0; i < kette.Dof; i++)
            {
                var a = modell.Actuator(i);
                Vector3 imModell = a != null
                    ? (a.Transform.rotation * a.AxisInOwnFrame).normalized : Vector3.zero;
                bericht.AppendLine(
                    $"  Achse {i + 1}: befohlen {q[i]:F4}, gelesen "
                    + $"{(a != null ? a.Position : float.NaN):F4} rad   "
                    + $"dot {Vector3.Dot(achsen[i].normalized, imModell):+0.000;-0.000}");
            }

            float tcpAbstand = Vector3.Distance(skelett.Tcp.position, modell.ToolPoint);
            bericht.AppendLine($"  Werkzeug: Abstand {tcpAbstand * 1000f:F2} mm");
            Debug.Log(bericht.ToString());

            for (int i = 0; i < kette.Dof; i++)
            {
                var a = modell.Actuator(i);
                if (a == null) continue;
                Vector3 imModell = (a.Transform.rotation * a.AxisInOwnFrame).normalized;
                Assert.GreaterOrEqual(Mathf.Abs(Vector3.Dot(achsen[i].normalized, imModell)),
                    0.999f, $"Achse {i + 1} zeigt anders.\n" + bericht);
            }

            Assert.LessOrEqual(tcpAbstand, Schranke,
                "Der Werkzeugpunkt liegt zu weit auseinander.\n" + bericht);
        }
    }
}
