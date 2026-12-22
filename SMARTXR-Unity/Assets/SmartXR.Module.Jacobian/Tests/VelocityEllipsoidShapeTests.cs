using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Jacobian.Tests
{
    /// <summary>
    /// Nagelt die Festlegung des Geschwindigkeitsellipsoids fest — und ihr
    /// Verhaeltnis zum Nachgiebigkeitsellipsoid des anderen Moduls.
    ///
    /// Dieselbe Sorge wie dort: Ein vertauschtes Vorzeichen faellt im Bild
    /// nicht auf. Es sieht richtig aus, nur die Aussage ist verdreht.
    /// </summary>
    public class VelocityEllipsoidShapeTests
    {
        private static readonly double[] Hauptwerte = { 0.8, 0.4, 0.05 };  // m/rad, absteigend

        [Test]
        public void LangeAchseIstDieSchnelleRichtung()
        {
            float[] a = VelocityEllipsoidShape.SemiAxes(Hauptwerte);

            Assert.Greater(a[0], a[1], "Der groesste Singulaerwert muss die laengste Achse haben");
            Assert.Greater(a[1], a[2], "Der kleinste die kuerzeste");
        }

        [Test]
        public void HalbachseWaechstLinearMitGelenkgeschwindigkeitUndMassstab()
        {
            float einfach = VelocityEllipsoidShape.SemiAxis(0.5, jointRate: 1f, scale: 1f);
            float schnell = VelocityEllipsoidShape.SemiAxis(0.5, jointRate: 2f, scale: 1f);
            float gross = VelocityEllipsoidShape.SemiAxis(0.5, jointRate: 1f, scale: 2f);

            Assert.AreEqual(2f * einfach, schnell, 1e-9f);
            Assert.AreEqual(2f * einfach, gross, 1e-9f);
        }

        [Test]
        public void VerloreneRichtungFaelltNichtAufNullZusammen()
        {
            float a = VelocityEllipsoidShape.SemiAxis(0.0, floor: 1e-4f);
            Assert.AreEqual(1e-4f, a, 1e-9f,
                "Sonst wird aus dem Ellipsoid eine Scheibe und die Darstellung bricht");
        }

        [Test]
        public void FlachheitIstDieKonditionszahlDesVerschiebungsteils()
        {
            Assert.AreEqual(0.8 / 0.05, VelocityEllipsoidShape.Flatness(Hauptwerte), 1e-9);
            Assert.AreEqual(double.PositiveInfinity,
                            VelocityEllipsoidShape.Flatness(new[] { 1.0, 0.5, 0.0 }));
        }

        [Test]
        public void VolumenIstDasProduktDerHalbachsen()
        {
            double v = VelocityEllipsoidShape.Volume(Hauptwerte, jointRate: 1f, scale: 1f);
            // System.Math.PI, nicht Mathf.PI: Letzteres ist float, und der
            // Unterschied von knapp 2e-9 ist groesser als jede Toleranz, die
            // man hier sinnvoll ansetzt.
            double erwartet = 4.0 / 3.0 * System.Math.PI * 0.8 * 0.4 * 0.05;
            Assert.AreEqual(erwartet, v, 1e-12);
        }

        [Test]
        public void MitVertauschterReihenfolgeKipptDieAussage()
        {
            // Gegenprobe: Haette jemand die Kehrwerte eingesetzt — etwa weil er
            // "wie schwer faellt die Bewegung" statt "wie schnell geht sie"
            // gerechnet hat —, waere die lange Achse die langsame.
            double[] kehrwerte = { 1.0 / 0.8, 1.0 / 0.4, 1.0 / 0.05 };
            float[] falsch = VelocityEllipsoidShape.SemiAxes(kehrwerte);

            Assert.Less(falsch[0], falsch[2],
                "Mit Kehrwerten zeigt die lange Achse die langsame Richtung — "
                + "das ist die Verwechslung, um die es geht");
        }

        // -------------------------------------------------------------------
        // Das Verhaeltnis zum Nachgiebigkeitsellipsoid
        // -------------------------------------------------------------------

        /// <summary>
        /// Loest den scheinbaren Widerspruch auf.
        ///
        /// Im Steifigkeitsmodul ist die lange Achse die **weiche** Richtung,
        /// hier die **schnelle**. Das klingt gegenlaeufig, ist es aber nicht:
        /// Bei gleicher Steifigkeit k in allen Gelenken gilt exakt
        ///
        ///     C_v = J_v · diag(1/k) · J_vᵀ = (1/k) · J_v · J_vᵀ
        ///
        /// und damit fuer die Hauptwerte  c_i = σ_i² / k,  mit denselben
        /// Hauptrichtungen. Die weichste Richtung **ist** die schnellste.
        ///
        /// Physikalisch leuchtet das ein: Wo ein Gelenkwinkel viel
        /// Werkzeugweg macht, macht eine Kraft am Werkzeug auch viel
        /// Gelenkmoment — Hebel wirkt in beide Richtungen. Die beiden Bilder
        /// sagen nicht Gegenteiliges, sie messen dieselbe Hebelwirkung in
        /// verschiedenen Einheiten.
        ///
        /// Gegenlaeufig ist etwas anderes, naemlich Geschwindigkeit gegen
        /// **Kraft**: Wo der Roboter leicht schnell wird, kann er schlecht
        /// druecken. Das Kraftellipsoid ist das inverse des
        /// Geschwindigkeitsellipsoids — und genau dort wird es oft
        /// verwechselt.
        /// </summary>
        [Test]
        public void BeiGleicherGelenksteifigkeitIstDieWeichsteRichtungDieSchnellste()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f; p.a1 = 0.025f; p.b = 0f;
            p.c2 = 0.560f; p.a2 = -0.035f; p.c3 = 0.515f; p.c4 = 0.080f;
            SerialChain kette = OpwChain.Build(p);

            float[] q = { 0.3f, -0.7f, 0.4f, 0.2f, 0.6f, -0.3f };
            const float k = 1e6f;                       // Nm/rad, gleich in allen Gelenken
            var steifigkeiten = new float[6];
            for (int i = 0; i < 6; i++) steifigkeiten[i] = k;

            double[,] j = kette.Jacobian(q, Pose.identity);
            var geschwindigkeit = JacobianAnalysis.Compute(j);
            ComplianceResult nachgiebigkeit = CartesianCompliance.Compute(j, steifigkeiten);

            for (int i = 0; i < 3; i++)
            {
                double sigma = geschwindigkeit.TranslationalValues[i];
                double erwartet = sigma * sigma / k;
                Assert.AreEqual(erwartet, nachgiebigkeit.TranslationalValues[i],
                                1e-6 * erwartet,
                                $"Hauptwert {i}: c = sigma^2 / k muss genau gelten");

                // Und dieselbe Richtung, bis aufs Vorzeichen.
                float ausrichtung = Mathf.Abs(Vector3.Dot(
                    geschwindigkeit.TranslationalDirections[i].normalized,
                    nachgiebigkeit.TranslationalAxes[i].normalized));
                Assert.Greater(ausrichtung, 0.999f,
                    $"Hauptrichtung {i} muss in beiden Zerlegungen dieselbe sein");
            }

            // Also zeigen beide Ellipsoide in dieselbe Richtung lang.
            float[] schnell = VelocityEllipsoidShape.SemiAxes(
                geschwindigkeit.TranslationalValues);
            Assert.Greater(schnell[0], schnell[2]);
            Assert.Greater(nachgiebigkeit.TranslationalValues[0],
                           nachgiebigkeit.TranslationalValues[2]);
        }
    }
}
