using System;
using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die 4x4-Hilfen und die Winkelrechnung. Beides kam aus
    /// <c>KR10Kinematics</c> und hatte dort keinen einzigen Test -- obwohl
    /// elf Dateien davon abhingen.
    /// </summary>
    public class Rigid4Tests
    {
        private const double Tol = 1e-12;

        /// <summary>Eine starre Transformation mit Drehung und Verschiebung.</summary>
        private static double[,] Beispiel()
        {
            var pose = new Pose(new Vector3(0.3f, -0.7f, 1.1f),
                                Quaternion.Euler(23f, -47f, 61f));
            return Rigid4.FromPose(pose);
        }

        private static void AssertGleich(double[,] a, double[,] b, double tol, string was)
        {
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    Assert.AreEqual(a[r, c], b[r, c], tol, $"{was}: Eintrag [{r},{c}]");
        }

        // ── Einheit und Produkt ─────────────────────────────────────────────

        [Test]
        public void DieEinheitsmatrixIstDieEinheitsmatrix()
        {
            double[,] i = Rigid4.Identity();

            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    Assert.AreEqual(r == c ? 1.0 : 0.0, i[r, c], Tol);
        }

        [Test]
        public void DieEinheitsmatrixAendertNichts()
        {
            double[,] t = Beispiel();

            AssertGleich(t, Rigid4.Mul(t, Rigid4.Identity()), Tol, "von rechts");
            AssertGleich(t, Rigid4.Mul(Rigid4.Identity(), t), Tol, "von links");
        }

        [Test]
        public void DasProduktIstAssoziativ()
        {
            double[,] a = Rigid4.FromPose(new Pose(Vector3.right * 0.2f, Quaternion.Euler(0f, 30f, 0f)));
            double[,] b = Rigid4.FromPose(new Pose(Vector3.up * 0.4f, Quaternion.Euler(45f, 0f, 0f)));
            double[,] c = Rigid4.FromPose(new Pose(Vector3.forward * 0.1f, Quaternion.Euler(0f, 0f, 15f)));

            AssertGleich(Rigid4.Mul(Rigid4.Mul(a, b), c),
                         Rigid4.Mul(a, Rigid4.Mul(b, c)), 1e-6, "Assoziativitaet");
        }

        [Test]
        public void ZweiVerschiebungenAddierenSich()
        {
            double[,] a = Rigid4.FromPose(new Pose(new Vector3(1f, 2f, 3f), Quaternion.identity));
            double[,] b = Rigid4.FromPose(new Pose(new Vector3(0.5f, -1f, 2f), Quaternion.identity));

            Vector3 p = Rigid4.Position(Rigid4.Mul(a, b));

            Assert.AreEqual(1.5f, p.x, 1e-5f);
            Assert.AreEqual(1.0f, p.y, 1e-5f);
            Assert.AreEqual(5.0f, p.z, 1e-5f);
        }

        // ── Die Kehrmatrix ──────────────────────────────────────────────────

        [Test]
        public void TMalKehrmatrixErgibtDieEinheit()
        {
            double[,] t = Beispiel();

            AssertGleich(Rigid4.Identity(), Rigid4.Mul(t, Rigid4.InverseRigid(t)), 1e-6, "T * T^-1");
            AssertGleich(Rigid4.Identity(), Rigid4.Mul(Rigid4.InverseRigid(t), t), 1e-6, "T^-1 * T");
        }

        [Test]
        public void DieStarreKehrmatrixStimmtMitDerAllgemeinenUeberein()
        {
            // Die starre Formel kommt ohne Division aus. Dass sie dasselbe
            // liefert wie die allgemeine Inversion, ist der Nachweis, dass
            // sie nicht nur schneller, sondern richtig ist.
            double[,] t = Beispiel();

            Assert.IsTrue(SmallMatrix.TryInvert(t, out double[,] allgemein));
            AssertGleich(allgemein, Rigid4.InverseRigid(t), 1e-6, "starr gegen allgemein");
        }

        [Test]
        public void DieStarreKehrmatrixIstBeiSkalierungFalschUndZwarStill()
        {
            // Die dokumentierte Grenze, als Test festgehalten: Auf einer
            // Matrix mit Skalierung liefert die Formel Unsinn, ohne sich zu
            // beschweren. Wer das nicht weiss, sucht den Fehler woanders.
            double[,] skaliert = Rigid4.ToDouble(
                Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(2f, 2f, 2f)));

            double[,] falsch = Rigid4.Mul(skaliert, Rigid4.InverseRigid(skaliert));

            Assert.AreEqual(4.0, falsch[0, 0], 1e-6,
                "Bei Skalierung 2 kommt 4 heraus statt 1 -- genau deshalb steht "
                + "die Voraussetzung im Kommentar.");
        }

        // ── Umrechnung nach Unity ───────────────────────────────────────────

        [Test]
        public void HinUndZurueckNachUnityAendertNichts()
        {
            double[,] t = Beispiel();

            // Ueber float, also nur float-Genauigkeit zurueck.
            AssertGleich(t, Rigid4.ToDouble(Rigid4.ToMatrix4x4(t)), 1e-6, "Rundlauf");
        }

        [Test]
        public void DieSpaltenWerdenRichtigGelesen()
        {
            // Der Fehler, den dieser Test faengt, ist der haeufigste bei
            // Matrizen: Zeile und Spalte verwechselt. Das Ergebnis sieht
            // plausibel aus und ist die transponierte Drehung.
            var pose = new Pose(new Vector3(7f, 8f, 9f), Quaternion.Euler(0f, 90f, 0f));
            double[,] t = Rigid4.FromPose(pose);

            Assert.AreEqual(new Vector3(7f, 8f, 9f), Rigid4.Position(t));

            // Drehung um 90 Grad um die Hochachse: X zeigt nach -Z, Z nach +X.
            Assert.Less(Vector3.Distance(Rigid4.AxisX(t), new Vector3(0f, 0f, -1f)), 1e-5f);
            Assert.Less(Vector3.Distance(Rigid4.AxisY(t), Vector3.up), 1e-5f);
            Assert.Less(Vector3.Distance(Rigid4.AxisZ(t), Vector3.right), 1e-5f);
        }

        [Test]
        public void PoseHinUndZurueck()
        {
            var pose = new Pose(new Vector3(-0.4f, 1.3f, 0.2f), Quaternion.Euler(11f, 202f, -33f));

            Pose zurueck = Rigid4.ToPose(Rigid4.FromPose(pose));

            Assert.Less(Vector3.Distance(pose.position, zurueck.position), 1e-5f);
            Assert.Less(Quaternion.Angle(pose.rotation, zurueck.rotation), 0.01f);
        }

        // ── Winkel ──────────────────────────────────────────────────────────

        [Test]
        public void GradUndRadiantHinUndZurueck()
        {
            foreach (double grad in new[] { 0.0, 1.0, 90.0, -270.0, 359.9 })
                Assert.AreEqual(grad, Angles.Rad2Deg(Angles.Deg2Rad(grad)), 1e-10);
        }

        [Test]
        public void WrapToPiLaesstKleineWinkelInRuhe()
        {
            foreach (double a in new[] { 0.0, 0.5, -0.5, 3.0, -3.0 })
                Assert.AreEqual(a, Angles.WrapToPi(a), Tol);
        }

        [Test]
        public void WrapToPiNimmtVielfacheVonZweiPiHeraus()
        {
            const double k = 2.0 * Math.PI;

            Assert.AreEqual(0.0, Angles.WrapToPi(k), 1e-12);
            Assert.AreEqual(0.0, Angles.WrapToPi(-k), 1e-12);
            Assert.AreEqual(0.3, Angles.WrapToPi(0.3 + 5.0 * k), 1e-12);
            Assert.AreEqual(-0.3, Angles.WrapToPi(-0.3 - 7.0 * k), 1e-12);
        }

        [Test]
        public void DasIntervallIstHalboffenAlsoPiUndNichtMinusPi()
        {
            // Sonst kommen beide Grenzen vor, und derselbe Winkel hat zwei
            // Darstellungen -- womit jeder Vergleich auf Gleichheit
            // gelegentlich scheitert.
            Assert.AreEqual(Math.PI, Angles.WrapToPi(Math.PI), 1e-12);
            Assert.AreEqual(Math.PI, Angles.WrapToPi(-Math.PI), 1e-12);
            Assert.AreEqual(Math.PI, Angles.WrapToPi(3.0 * Math.PI), 1e-12);
        }

        [Test]
        public void JedesErgebnisLiegtImIntervall()
        {
            var zufall = new System.Random(20102026);

            for (int i = 0; i < 2000; i++)
            {
                double a = (zufall.NextDouble() - 0.5) * 2000.0;
                double w = Angles.WrapToPi(a);

                Assert.Greater(w, -Math.PI - 1e-12);
                Assert.LessOrEqual(w, Math.PI + 1e-12);

                // Und es ist derselbe Winkel: Die Differenz ist ein
                // Vielfaches von 2π.
                double vielfache = (a - w) / (2.0 * Math.PI);
                Assert.AreEqual(Math.Round(vielfache), vielfache, 1e-9,
                    "Die Normierung darf den Winkel nur um Vielfache von 2π aendern.");
            }
        }

        [Test]
        public void WrapToPiHaengtBeiRiesigenWinkelnNicht()
        {
            // Die Vorgaengerfassung zog 2π in einer Schleife ab. Bei 10^9
            // waren das Milliarden Durchlaeufe -- der Editor stand, und
            // niemand haette vermutet, dass eine Winkelnormierung die
            // Ursache ist.
            Assert.DoesNotThrow(() => Angles.WrapToPi(1e9));
            Assert.LessOrEqual(Math.Abs(Angles.WrapToPi(1e9)), Math.PI + 1e-9);
        }

        [Test]
        public void WrapToPiHaengtBeiNaNNicht()
        {
            // Der schlimmere Fall derselben Schleife: Jeder Vergleich mit
            // NaN ist falsch, also lief sie endlos. Jetzt kommt NaN heraus
            // -- was falsch ist, aber sichtbar falsch.
            Assert.IsNaN(Angles.WrapToPi(double.NaN));
            Assert.IsTrue(double.IsInfinity(Angles.WrapToPi(double.PositiveInfinity)));
        }

        [Test]
        public void DeltaNimmtDenKuerzerenWeg()
        {
            Assert.AreEqual(0.2, Angles.Delta(1.0, 1.2), 1e-12);
            Assert.AreEqual(-0.2, Angles.Delta(1.2, 1.0), 1e-12);

            // Ueber die Naht: von 3,0 nach -3,0 sind es 0,28 vorwaerts,
            // nicht 6,0 rueckwaerts.
            Assert.AreEqual(2.0 * Math.PI - 6.0, Angles.Delta(3.0, -3.0), 1e-12);
        }

        [Test]
        public void ClampBegrenztBeidseitig()
        {
            Assert.AreEqual(-1.0, Angles.Clamp(-5.0, -1.0, 2.0), Tol);
            Assert.AreEqual(2.0, Angles.Clamp(7.0, -1.0, 2.0), Tol);
            Assert.AreEqual(0.5, Angles.Clamp(0.5, -1.0, 2.0), Tol);
        }
    }
}
