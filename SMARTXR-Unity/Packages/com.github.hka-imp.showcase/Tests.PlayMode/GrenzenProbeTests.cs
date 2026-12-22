using System.Collections;
using System.Text;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// In welcher Zaehlweise stehen die Gelenkgrenzen, und in welcher die
    /// Loesungen des Loesers?
    ///
    /// WARUM DAS GEMESSEN WERDEN MUSS
    /// ------------------------------
    /// Die Suche nach einer Zweigbahn meldete am 11.11. "ueberall mindestens
    /// 0 von 8 fahrbar". Null, auf jeder von 528 geprueften Bahnen. Das ist
    /// kein Ergebnis ueber den Roboter, das ist ein Ergebnis ueber die
    /// Pruefung selbst: Ein KR 10 erreicht einen Punkt vor sich sehr wohl.
    ///
    /// Der Verdacht ist eine Zaehlweise. <c>IkSolution.Joints</c> steht in
    /// Herstellerzaehlung, also <c>(intern - Offset) / Vorzeichen</c>, und die
    /// eingetragene Tabelle stammt aus dem URDF, also aus der internen.
    /// Stimmen Vorzeichen oder Nullpunkte nicht ueberein, verletzt jede
    /// Loesung jede Grenze -- und zwar still.
    ///
    /// Dieser Test rechnet nichts fest, er schreibt auf. Danach ist
    /// entscheidbar, was zu aendern ist.
    /// </summary>
    public class GrenzenProbeTests
    {
        private const string Sechsachser = "kr10r1100sixx";

        private static readonly float[] EingetragenUnten =
        {
            -2.9670597f, -3.3161256f, -2.0943951f,
            -3.2288591f, -2.0943951f, -6.1086524f
        };

        private static readonly float[] EingetragenOben =
        {
            2.9670597f, 0.7853982f, 2.7227136f,
            3.2288591f, 2.0943951f, 6.1086524f
        };

        [UnityTest]
        public IEnumerator WelcheZaehlweiseHabenGrenzenUndLoesungen()
        {
            OpwDerivation d = ShowcaseRobots.DeriveParameters(Sechsachser);
            if (d == null || !d.Usable)
            {
                Assert.Ignore("Ohne brauchbare Ableitung nichts zu messen.");
                yield break;
            }

            SerialChain kette = OpwChain.Build(d.Parameters);
            SerialChain modellkette = ShowcaseRobots.DeriveChain(Sechsachser,
                                                                   out Pose _);

            var b = new StringBuilder();
            b.AppendLine("ABGELEITETE KENNWERTE");
            b.AppendLine($"  a1 {d.Parameters.a1:F4}  a2 {d.Parameters.a2:F4}  "
                         + $"b {d.Parameters.b:F4}");
            b.AppendLine($"  c1 {d.Parameters.c1:F4}  c2 {d.Parameters.c2:F4}  "
                         + $"c3 {d.Parameters.c3:F4}  c4 {d.Parameters.c4:F4}");

            b.AppendLine("  Offsets (Grad) und Vorzeichen:");
            for (int i = 0; i < 6; i++)
            {
                float off = d.Parameters.offsets != null && i < d.Parameters.offsets.Length
                    ? d.Parameters.offsets[i] : 0f;
                float sgn = d.Parameters.signCorrections != null
                            && i < d.Parameters.signCorrections.Length
                    ? d.Parameters.signCorrections[i] : 1f;
                b.AppendLine($"    A{i + 1}: Offset {off * Mathf.Rad2Deg,8:F2}   "
                             + $"Vorzeichen {sgn,4:F0}");
            }

            b.AppendLine("GRENZEN");
            b.AppendLine("  i | eingetragen (Grad) | aus dem Modell (Grad) | "
                         + "aus dem Modell in Herstellerzaehlung");
            for (int i = 0; i < 6; i++)
            {
                string ausModell = "-";
                string umgerechnet = "-";
                if (modellkette != null && i < modellkette.Dof)
                {
                    ChainJoint j = modellkette.Joints[i];
                    ausModell = $"{j.Lower * Mathf.Rad2Deg,8:F1} .. "
                                + $"{j.Upper * Mathf.Rad2Deg,7:F1}";

                    float off = d.Parameters.offsets != null && i < d.Parameters.offsets.Length
                        ? d.Parameters.offsets[i] : 0f;
                    float sgn = d.Parameters.signCorrections != null
                                && i < d.Parameters.signCorrections.Length
                        ? d.Parameters.signCorrections[i] : 1f;
                    if (Mathf.Abs(sgn) < 0.5f) sgn = 1f;

                    float u = (j.Lower - off) / sgn;
                    float o = (j.Upper - off) / sgn;
                    if (u > o) { float h = u; u = o; o = h; }
                    umgerechnet = $"{u * Mathf.Rad2Deg,8:F1} .. {o * Mathf.Rad2Deg,7:F1}";
                }

                b.AppendLine($"  A{i + 1} | "
                             + $"{EingetragenUnten[i] * Mathf.Rad2Deg,8:F1} .. "
                             + $"{EingetragenOben[i] * Mathf.Rad2Deg,7:F1} | "
                             + $"{ausModell} | {umgerechnet}");
            }

            // --- und nun Loesungen zu Lagen, die sicher erreichbar sind
            //
            // Gerechnet wird gleich im Roboterrahmen, also der Z-oben-Welt
            // von OpwRobot: Der Umweg ueber die Rahmen der Schau ist hier
            // nicht noetig und wuerde nur eine zweite Fehlerquelle sein.
            // Die Lagen kommen deshalb aus der Vorwaertsrechnung einer
            // Haltung, von der man weiss, dass sie fahrbar ist.
            var roboter = new OpwRobot(d.Parameters);
            var loesungen = new IkSolution[8];

            var haltungen = new[]
            {
                new[] { 0f, -1.57f, 1.57f, 0f, 0.5f, 0f },
                new[] { 0.3f, -1.2f, 0.8f, 0f, 0.7f, 0f },
                new[] { -0.4f, -2.0f, 1.9f, 0.2f, -0.6f, 0.3f },
            };

            foreach (float[] haltung in haltungen)
            {
                Pose pose = roboter.Forward(haltung);
                var ort = pose.position;
                b.AppendLine($"  Ausgangshaltung (Grad): "
                             + $"{haltung[0] * Mathf.Rad2Deg:F0}, "
                             + $"{haltung[1] * Mathf.Rad2Deg:F0}, "
                             + $"{haltung[2] * Mathf.Rad2Deg:F0}, "
                             + $"{haltung[3] * Mathf.Rad2Deg:F0}, "
                             + $"{haltung[4] * Mathf.Rad2Deg:F0}, "
                             + $"{haltung[5] * Mathf.Rad2Deg:F0}");
                int treffer = roboter.SolveAll(pose, loesungen);
                b.AppendLine($"ZIEL {ort}: {treffer} Loesungen");

                for (int i = 0; i < treffer; i++)
                {
                    if (!loesungen[i].Reachable) { b.AppendLine($"  {i}: nicht erreichbar"); continue; }

                    var zeile = new StringBuilder($"  {i}: ");
                    int verletzt = 0;
                    for (int k = 0; k < loesungen[i].Joints.Length; k++)
                    {
                        float grad = loesungen[i].Joints[k] * Mathf.Rad2Deg;
                        bool ok = loesungen[i].Joints[k] >= EingetragenUnten[k]
                                  && loesungen[i].Joints[k] <= EingetragenOben[k];
                        if (!ok) verletzt++;
                        zeile.Append($"{grad,8:F1}{(ok ? " " : "!")}");
                    }
                    zeile.Append(verletzt == 0 ? "   alle innerhalb"
                                               : $"   {verletzt} Verletzungen");
                    b.AppendLine(zeile.ToString());
                }
            }

            Debug.Log("[Grenzen] " + b);
            Assert.Pass("Messung geschrieben, siehe Protokoll.");
        }
    }
}
