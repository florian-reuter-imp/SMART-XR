using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    public class SymmetricEigenTests
    {
        [Test]
        public void DiagonalmatrixGibtDieDiagonaleAbsteigend()
        {
            var a = new double[3, 3];
            a[0, 0] = 2.0; a[1, 1] = 7.0; a[2, 2] = 5.0;

            SymmetricEigen.Decompose(a, out double[] w, out _);

            Assert.AreEqual(7.0, w[0], 1e-12);
            Assert.AreEqual(5.0, w[1], 1e-12);
            Assert.AreEqual(2.0, w[2], 1e-12);
        }

        [Test]
        public void DieZerlegungBautDieMatrixWiederAuf()
        {
            // Symmetrisch, aber ohne Struktur, damit nichts zufaellig stimmt.
            var a = new double[4, 4]
            {
                { 4.0, 1.0, -2.0, 0.5 },
                { 1.0, 3.0, 0.0, -1.5 },
                { -2.0, 0.0, 6.0, 2.0 },
                { 0.5, -1.5, 2.0, 1.0 },
            };

            SymmetricEigen.Decompose(a, out double[] w, out double[,] v);

            // A = V diag(w) Vᵀ
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    double s = 0.0;
                    for (int k = 0; k < 4; k++) s += v[i, k] * w[k] * v[j, k];
                    Assert.AreEqual(a[i, j], s, 1e-9, $"Eintrag {i},{j}");
                }
            }
        }

        [Test]
        public void DieEigenvektorenSindOrthonormal()
        {
            var a = new double[3, 3] { { 2, -1, 0 }, { -1, 2, -1 }, { 0, -1, 2 } };
            SymmetricEigen.Decompose(a, out _, out double[,] v);

            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    double s = 0.0;
                    for (int k = 0; k < 3; k++) s += v[k, i] * v[k, j];
                    Assert.AreEqual(i == j ? 1.0 : 0.0, s, 1e-9);
                }
            }
        }

        [Test]
        public void SingulaerwerteEinerDiagonalmatrix()
        {
            var m = new double[3, 3];
            m[0, 0] = 3.0; m[1, 1] = 1.0; m[2, 2] = 2.0;

            double[] s = SymmetricEigen.SingularValues(m);

            Assert.AreEqual(3.0, s[0], 1e-9);
            Assert.AreEqual(2.0, s[1], 1e-9);
            Assert.AreEqual(1.0, s[2], 1e-9);
        }
    }

    public class JacobianAnalysisTests
    {
        /// <summary>Ein Sechsachser mit spaerischem Handgelenk, Masse eines KR10.</summary>
        private static SerialChain Kette()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f; p.a1 = 0.025f; p.b = 0f;
            p.c2 = 0.560f; p.a2 = -0.035f; p.c3 = 0.515f; p.c4 = 0.080f;
            return OpwChain.Build(p);
        }

        private static readonly float[] Gutmuetig = { 0.3f, -0.7f, 0.4f, 0.2f, 0.6f, -0.3f };

        // -------------------------------------------------------------------
        // Die Einheitenfalle. Der wichtigste Test hier.
        // -------------------------------------------------------------------

        /// <summary>
        /// Die Konditionszahl der gemischten Jacobi-Matrix ist **keine
        /// Eigenschaft des Roboters**: Rechnet man in Millimetern statt in
        /// Metern, kommt eine andere Zahl heraus. Dieser Test haelt das fest,
        /// damit niemand die Zahl fuer eine physikalische Groesse nimmt.
        /// </summary>
        [Test]
        public void DieGemischteKonditionszahlHaengtVonDerEinheitAb()
        {
            SerialChain kette = Kette();
            double[,] inMetern = kette.Jacobian(Gutmuetig, Pose.identity);
            double[,] inMillimetern = Skaliere(inMetern, 1000.0);

            double m = JacobianAnalysis.Compute(inMetern).MixedConditionNumber;
            double mm = JacobianAnalysis.Compute(inMillimetern).MixedConditionNumber;

            // Nicht nur "ungleich", sondern deutlich ungleich: Die Zahlen
            // sollen sich spuerbar unterscheiden, nicht erst in der letzten
            // Stelle. Sonst wuerde der Test auch bei blossem Rundungsrauschen
            // gruen, und dann beweist er nichts.
            double relativ = System.Math.Abs(m - mm) / System.Math.Max(m, mm);
            Assert.Greater(relativ, 0.01,
                $"Metern {m:0.##} gegen Millimetern {mm:0.##} \u2014 waere das gleich, "
                + "haetten wir die Falle nicht verstanden");
        }

        /// <summary>
        /// Die beiden getrennten Konditionszahlen sind dagegen einheitenrein:
        /// Innerhalb eines Blocks rechnen alle Zeilen in derselben Einheit,
        /// und ein gemeinsamer Faktor kuerzt sich im Verhaeltnis heraus.
        /// Das ist der Ausweg, den wir in der Lehre zeigen.
        /// </summary>
        [Test]
        public void DieGetrenntenKonditionszahlenSindEinheitenrein()
        {
            SerialChain kette = Kette();
            double[,] inMetern = kette.Jacobian(Gutmuetig, Pose.identity);
            double[,] inMillimetern = Skaliere(inMetern, 1000.0);

            var a = JacobianAnalysis.Compute(inMetern);
            var b = JacobianAnalysis.Compute(inMillimetern);

            Assert.AreEqual(a.TranslationalConditionNumber, b.TranslationalConditionNumber,
                            1e-6 * a.TranslationalConditionNumber,
                            "Der Verschiebungsteil skaliert geschlossen mit");
            Assert.AreEqual(a.RotationalConditionNumber, b.RotationalConditionNumber,
                            1e-9, "Der Drehteil wird ueberhaupt nicht beruehrt");
        }

        /// <summary>
        /// Und mit einer Bezugslaenge wird auch die gemischte Zahl
        /// vergleichbar: Skaliert man die Matrix auf Millimeter und die
        /// Bezugslaenge gleich mit, kommt dasselbe heraus.
        /// </summary>
        [Test]
        public void MitBezugslaengeWirdDieGemischteZahlEinheitenunabhaengig()
        {
            SerialChain kette = Kette();
            double[,] inMetern = kette.Jacobian(Gutmuetig, Pose.identity);
            double[,] inMillimetern = Skaliere(inMetern, 1000.0);

            double m = JacobianAnalysis.Compute(inMetern, characteristicLength: 1f)
                                       .MixedConditionNumber;
            double mm = JacobianAnalysis.Compute(inMillimetern, characteristicLength: 1000f)
                                        .MixedConditionNumber;

            Assert.AreEqual(m, mm, 1e-6 * m);
        }

        // -------------------------------------------------------------------
        // Masse
        // -------------------------------------------------------------------

        [Test]
        public void ManipulierbarkeitIstDasProduktDerSingulaerwerte()
        {
            // Kuenstliche Matrix, damit das Ergebnis von Hand nachrechenbar ist.
            var j = new double[6, 6];
            double[] diag = { 4, 3, 2, 1, 0.5, 0.25 };
            for (int i = 0; i < 6; i++) j[i, i] = diag[i];

            var a = JacobianAnalysis.Compute(j);

            double erwartet = 1.0;
            foreach (double d in diag) erwartet *= d;
            Assert.AreEqual(erwartet, a.Manipulability, 1e-9);
            Assert.AreEqual(4.0 / 0.25, a.MixedConditionNumber, 1e-9);
            Assert.AreEqual(0.25, a.SmallestSingularValue, 1e-9);
        }

        [Test]
        public void EineGutmuetigeStellungIstNichtSingulaer()
        {
            var a = JacobianAnalysis.Compute(Kette().Jacobian(Gutmuetig, Pose.identity));

            Assert.IsFalse(a.IsSingular(), a.ToString());
            Assert.Greater(a.SmallestSingularValue, 1e-3);
            Assert.Greater(a.Manipulability, 0.0);
            Assert.AreEqual(0, a.LostTranslation().Length);
        }

        [Test]
        public void ImHandgelenkFaelltDieManipulierbarkeitAufNull()
        {
            SerialChain kette = Kette();
            float[] singulaer = { 0.3f, -0.7f, 0.4f, 0.2f, 0f, -0.3f };   // q5 = 0

            var a = JacobianAnalysis.Compute(kette.Jacobian(singulaer, Pose.identity));

            Assert.IsTrue(a.IsSingular(), a.ToString());
            Assert.AreEqual(0.0, a.Manipulability, 1e-6,
                "Mit q5 = 0 verliert die Matrix ihren Rang");
        }

        /// <summary>
        /// Die Stelle, an der man sich leicht vertut:
        ///
        /// Bei q5 = 0 verliert die **volle** 6x6-Matrix ihren Rang, aber
        /// **keiner der beiden 3x6-Teilbloecke**. Beide enthalten alle sechs
        /// Gelenke, und die Achsen 1 bis 3 koennen weiter jede Drehung
        /// erzeugen — nur nicht, ohne den Werkzeugpunkt mitzubewegen.
        ///
        /// Die Lehrbuchaussage „im Handgelenk geht eine Drehung verloren"
        /// meint also: eine Drehung **bei festgehaltener Position**. Sie
        /// heisst nicht, dass der Drehteil der Jacobi-Matrix seinen Rang
        /// verliert, und wer das prueft, findet ihn bei vollem Rang.
        ///
        /// Dieser Test haelt beides fest, damit niemand aus der verkuerzten
        /// Aussage die falsche Pruefung ableitet.
        /// </summary>
        [Test]
        public void ImHandgelenkIstNurDieVolleMatrixSingulaerNichtDieBloecke()
        {
            SerialChain kette = Kette();
            float[] singulaer = { 0.3f, -0.7f, 0.4f, 0.2f, 0f, -0.3f };

            var a = JacobianAnalysis.Compute(kette.Jacobian(singulaer, Pose.identity));

            Assert.AreEqual(0.0, a.SmallestSingularValue, 1e-6,
                "Die volle Matrix verliert ihren Rang");

            Assert.Greater(a.RotationalValues[2], 1e-3,
                "Der Drehteil behaelt vollen Rang: Achsen 1 bis 3 erzeugen weiter "
                + "jede Drehung, nur nicht ohne den TCP zu bewegen");
            Assert.Greater(a.TranslationalValues[2], 1e-3,
                "Der Verschiebungsteil behaelt ebenfalls vollen Rang");
            Assert.AreEqual(0, a.LostTranslation().Length,
                "Also ist auch keine Verschiebungsrichtung verloren");
        }

        // -------------------------------------------------------------------
        // Einteilung
        // -------------------------------------------------------------------

        [Test]
        public void DasHandgelenkWirdErkannt()
        {
            SerialChain kette = Kette();
            float[] q = { 0.3f, -0.7f, 0.4f, 0.2f, 0f, -0.3f };

            var d = JacobianAnalysis.Classify(kette, q, Pose.identity);

            Assert.AreEqual(SingularityKind.Wrist, d.Kind, d.Reason);
            StringAssert.Contains("reconfigure", d.Reason.ToLowerInvariant());
        }

        [Test]
        public void DerEllbogenWirdErkannt()
        {
            SerialChain kette = Kette();

            // Gestreckt heisst: Ober- und Unterarm in einer Linie. Welches q3
            // das ist, haengt an der Nullstellung des Modells, deshalb gesucht
            // statt geraten.
            SingularityKind gefunden = SingularityKind.None;
            string grund = "nichts gefunden";
            for (float q3 = -3.1f; q3 <= 3.1f; q3 += 0.01f)
            {
                float[] q = { 0.2f, -0.5f, q3, 0.3f, 0.7f, -0.2f };
                var d = JacobianAnalysis.Classify(kette, q, Pose.identity);
                if (d.Kind == SingularityKind.Elbow)
                {
                    gefunden = d.Kind;
                    grund = d.Reason;
                    break;
                }
            }

            Assert.AreEqual(SingularityKind.Elbow, gefunden,
                "Beim Durchfahren von q3 muss der gestreckte Arm vorkommen");
            StringAssert.Contains("aligned", grund);
        }

        [Test]
        public void EineGutmuetigeStellungWirdNichtEingeteilt()
        {
            var d = JacobianAnalysis.Classify(Kette(), Gutmuetig, Pose.identity);
            Assert.AreEqual(SingularityKind.None, d.Kind, d.Reason);
        }

        /// <summary>
        /// Bei einer Bauart, fuer die die Einteilung nicht gilt, kommt
        /// <see cref="SingularityKind.Unknown"/> mit Begruendung — eine
        /// falsche Einteilung waere schlimmer als keine.
        /// </summary>
        [Test]
        public void BeiFremderBauartWirdNichtGeraten()
        {
            // Drei Drehgelenke, kein spaerisches Handgelenk.
            var kette = new SerialChain
            {
                Joints = new[]
                {
                    new ChainJoint { Name = "a", Kind = JointKind.Revolute,
                                     Axis = Vector3.up, OriginRotation = Quaternion.identity },
                    new ChainJoint { Name = "b", Kind = JointKind.Revolute,
                                     Axis = Vector3.right, OriginPosition = new Vector3(0, 0.3f, 0),
                                     OriginRotation = Quaternion.identity },
                    new ChainJoint { Name = "c", Kind = JointKind.Revolute,
                                     Axis = Vector3.right, OriginPosition = new Vector3(0, 0.3f, 0),
                                     OriginRotation = Quaternion.identity },
                },
                TcpPosition = new Vector3(0, 0.1f, 0),
            };

            var d = JacobianAnalysis.Classify(kette, new float[3], Pose.identity);

            Assert.AreEqual(SingularityKind.Unknown, d.Kind);
            StringAssert.Contains("six-axis", d.Reason);
        }

        // -------------------------------------------------------------------

        private static double[,] Skaliere(double[,] jacobian, double faktor)
        {
            int n = jacobian.GetLength(1);
            var raus = new double[6, n];
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < n; c++)
                    raus[r, c] = r < 3 ? jacobian[r, c] * faktor : jacobian[r, c];
            return raus;
        }
    }
}
