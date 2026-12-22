using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft <see cref="OpwChain"/>: Die aus den Kennwerten gebaute
    /// allgemeine Kette muss sich genauso verhalten wie die geschlossene
    /// Rechnung in <see cref="OpwRobot"/>.
    ///
    /// Das ist mehr als ein Formtest. Beide Wege sind unabhaengig
    /// hergeleitet — der eine aus der geschlossenen Loesung des Papiers,
    /// der andere als Kette aus Ursprung und Achse je Gelenk. Stimmen sie
    /// ueber viele Stellungen ueberein, stimmt die Geometrie in beiden.
    /// </summary>
    public class OpwChainTests
    {
        private const float PosTol = 1e-4f;   // 0,1 mm
        private const float RotTol = 0.02f;   // Grad

        private static OpwParameters Mittelgross()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f; p.a1 = 0.025f; p.b = 0f;
            p.c2 = 0.560f; p.a2 = -0.035f; p.c3 = 0.515f; p.c4 = 0.080f;
            return p;
        }

        private static OpwParameters MitVersatz()
        {
            var p = Mittelgross();
            p.b = 0.040f;
            return p;
        }

        private static OpwParameters MitVorzeichenUndNullpunkt()
        {
            var p = Mittelgross();
            p.signCorrections = new[] { 1f, 1f, -1f, 1f, -1f, 1f };
            p.offsets = new[] { 0f, -Mathf.PI / 2f, Mathf.PI / 2f, 0f, 0f, 0f };
            return p;
        }

        private static float[][] Stellungen()
        {
            // Feste Stellungen statt Zufall: Ein Fehler soll immer am
            // gleichen Fall auffallen, nicht mal so und mal so.
            return new[]
            {
                new[] { 0f, 0f, 0f, 0f, 0f, 0f },
                new[] { 0.3f, -0.4f, 0.7f, 0.2f, -0.6f, 1.1f },
                new[] { -1.2f, 0.5f, -0.9f, 2.0f, 0.8f, -1.5f },
                new[] { 2.5f, -1.1f, 1.4f, -0.7f, 1.2f, 0.4f },
                new[] { Mathf.PI, 0.1f, -0.1f, Mathf.PI / 2f, -Mathf.PI / 3f, 0.9f },
            };
        }

        private static void VergleicheUeberAlleStellungen(OpwParameters p, string fall)
        {
            var robot = new OpwRobot(p);
            var chain = OpwChain.Build(p);

            foreach (float[] q in Stellungen())
            {
                Pose ausModell = robot.Forward(q);
                Pose ausKette = chain.Forward(q, Pose.identity);

                float dPos = Vector3.Distance(ausModell.position, ausKette.position);
                float dRot = Quaternion.Angle(ausModell.rotation, ausKette.rotation);

                Assert.Less(dPos, PosTol,
                    $"{fall}: Position weicht ab bei q = [{string.Join(", ", q)}] " +
                    $"— Modell {ausModell.position}, Kette {ausKette.position}");
                Assert.Less(dRot, RotTol,
                    $"{fall}: Drehung weicht um {dRot:F3}° ab bei q = [{string.Join(", ", q)}]");
            }
        }

        [Test]
        public void KetteUndGeschlosseneRechnungStimmenUeberein()
            => VergleicheUeberAlleStellungen(Mittelgross(), "Mittelgrosser Sechsachser");

        [Test]
        public void SeitlicherVersatzWirdMitgefuehrt()
            => VergleicheUeberAlleStellungen(MitVersatz(), "Mit seitlichem Versatz b");

        [Test]
        public void VorzeichenUndNullpunktversatzWirkenGleich()
            => VergleicheUeberAlleStellungen(MitVorzeichenUndNullpunkt(),
                                             "Mit Vorzeichen und Nullpunktversatz");

        /// <summary>
        /// Die gebaute Kette muss von der Bauartpruefung als OPW erkannt
        /// werden. Taete sie das nicht, waere entweder die Kette falsch
        /// aufgebaut oder die Pruefung zu streng — beides wollen wir wissen.
        /// </summary>
        [Test]
        public void GebauteKetteGiltAlsOpwBauart()
        {
            var analyse = ChainAnalysis.Analyze(OpwChain.Build(Mittelgross()));

            Assert.IsTrue(analyse.SixRevolute, "Sechs Drehgelenke erwartet");
            Assert.IsTrue(analyse.AxisOnePerpendicularTwo, "Achse 1 muss senkrecht auf Achse 2 stehen");
            Assert.IsTrue(analyse.AxesTwoThreeParallel, "Achsen 2 und 3 muessen parallel sein");
            Assert.IsTrue(analyse.SphericalWrist, "Handgelenk muss spaerisch sein: " + analyse);
            Assert.IsTrue(analyse.IsOpwConformant, analyse.ToString());
        }

        /// <summary>
        /// Der Handgelenkmittelpunkt, den die Bauartpruefung findet, muss
        /// dort liegen, wo ihn die Kennwerte hinsetzen: a1 zur Seite, c1
        /// plus c2 plus c3 nach oben, a2 als Versatz des Unterarms.
        /// </summary>
        [Test]
        public void HandgelenkmittelpunktLiegtWoDieKennwerteEsSagen()
        {
            OpwParameters p = Mittelgross();
            var analyse = ChainAnalysis.Analyze(OpwChain.Build(p));

            var erwartet = new Vector3(p.a1 + p.a2, p.b, p.c1 + p.c2 + p.c3);
            Assert.Less(Vector3.Distance(analyse.WristCenter, erwartet), PosTol,
                $"Handgelenk bei {analyse.WristCenter}, erwartet {erwartet}");
        }

        /// <summary>
        /// Die Jacobi-Matrix der Kette gegen den Differenzenquotienten der
        /// geschlossenen Vorwaertsrechnung. Damit haengt die ganze
        /// Steifigkeits- und Manipulierbarkeitsrechnung an einem Pruefstein.
        /// </summary>
        [Test]
        public void JacobiMatrixStimmtMitDemDifferenzenquotienten()
        {
            OpwParameters p = Mittelgross();
            var robot = new OpwRobot(p);
            var chain = OpwChain.Build(p);

            float[] q = { 0.3f, -0.4f, 0.7f, 0.2f, -0.6f, 1.1f };
            double[,] jac = chain.Jacobian(q, Pose.identity);

            const float h = 1e-4f;
            for (int i = 0; i < 6; i++)
            {
                var qp = (float[])q.Clone(); qp[i] += h;
                var qm = (float[])q.Clone(); qm[i] -= h;
                Vector3 numerisch = (robot.Forward(qp).position - robot.Forward(qm).position) / (2f * h);

                var analytisch = new Vector3((float)jac[0, i], (float)jac[1, i], (float)jac[2, i]);
                Assert.Less(Vector3.Distance(numerisch, analytisch), 1e-2f,
                    $"Spalte {i}: analytisch {analytisch}, numerisch {numerisch}");
            }
        }
    }
}
