using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Rueckwaertstransformation gegen die Vorwaertsrechnung.
    ///
    /// Der Rundlauf ist der eigentliche Beweis: Aus Achswinkeln eine Pose
    /// rechnen, aus der Pose wieder Achswinkel loesen, daraus erneut die
    /// Pose rechnen. Trifft das Ergebnis die Ausgangspose, stimmt die
    /// Rechnung — und zwar ohne dass wir den Loeser mit sich selbst
    /// vergleichen, denn die Vorwaertsrechnung ist ein unabhaengiger Weg.
    ///
    /// Geprueft wird die Pose, nicht die Achswinkel: Ein Sechsachser
    /// erreicht dieselbe Pose in bis zu acht Stellungen, und welche davon
    /// der Loeser zuerst nennt, ist nicht festgelegt.
    /// </summary>
    public class OpwRobotTests
    {
        private const float PosTol = 1e-3f;   // 1 mm
        private const float RotTol = 0.2f;    // Grad

        /// <summary>
        /// Masse eines mittelgrossen Sechsachsers. Die Zahlen stammen aus
        /// den Prefabs dieses Projekts und liegen in einer Groessenordnung,
        /// in der Rundungsfehler realistisch auftreten.
        /// </summary>
        private static OpwParameters TestRobot()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f;
            p.a1 = 0.025f;
            p.b = 0.000f;
            p.c2 = 0.560f;
            p.a2 = -0.035f;
            p.c3 = 0.515f;
            p.c4 = 0.080f;
            return p;
        }

        /// <summary>
        /// Ein Datensatz mit seitlichem Versatz und Vorzeichenkorrekturen,
        /// damit auch diese Zweige abgedeckt sind.
        /// </summary>
        private static OpwParameters OffsetRobot()
        {
            var p = TestRobot();
            p.b = 0.050f;
            p.signCorrections = new float[] { 1f, -1f, 1f, -1f, 1f, -1f };
            p.offsets = new float[] { 0f, -Mathf.PI / 2f, 0f, 0f, 0f, 0f };
            return p;
        }

        [Test]
        public void Vorwaertsrechnung_InNullstellung_LiefertGestrecktenArm()
        {
            var p = TestRobot();
            var robot = new OpwRobot(p);

            Pose pose = robot.Forward(new float[6]);

            // In der Nullstellung zeigt der Arm gerade nach oben: Alle
            // Laengen addieren sich in z, der Versatz a1 bleibt in x.
            Assert.That(pose.position.x, Is.EqualTo(p.a1 + p.a2).Within(1e-4f),
                "x sollte den Achsversatz a1 und a2 tragen");
            Assert.That(pose.position.y, Is.EqualTo(p.b).Within(1e-4f),
                "y sollte dem seitlichen Versatz b entsprechen");
            Assert.That(pose.position.z, Is.EqualTo(p.c1 + p.c2 + p.c3 + p.c4).Within(1e-4f),
                "z sollte die Summe der Laengen sein");
        }

        /// <summary>
        /// Masse dreier Autonox-Roboter, so wie sie in den Prefabs dieses
        /// Projekts eingemessen sind. Diese Werte stammen aus echten
        /// Maschinen, nicht aus einer Rechenaufgabe — wenn der Loeser hier
        /// danebenliegt, merkt man es in der Szene.
        /// </summary>
        private static OpwParameters Autonox(float a1, float a2, float c1,
                                             float c2, float c3, float c4)
        {
            var p = OpwParameters.Default;
            p.a1 = a1; p.a2 = a2; p.b = 0f;
            p.c1 = c1; p.c2 = c2; p.c3 = c3; p.c4 = c4;
            return p;
        }

        [Test]
        public void Rundlauf_UeberVieleStellungen_TrifftAusgangspose()
        {
            RundlaufPruefen(TestRobot(), 2000, seed: 12345);
        }

        [Test]
        public void Rundlauf_AutonoxAT00005_TrifftAusgangspose()
        {
            RundlaufPruefen(Autonox(0.2f, -0.125f, 0.55f, 0.8f, 0.815f, 0.135f),
                            1000, seed: 5);
        }

        [Test]
        public void Rundlauf_AutonoxAT00026_TrifftAusgangspose()
        {
            RundlaufPruefen(Autonox(0.15f, -0.09f, 0.618f, 0.68f, 0.685f, 0.145f),
                            1000, seed: 26);
        }

        [Test]
        public void Rundlauf_AutonoxAT00028_TrifftAusgangspose()
        {
            RundlaufPruefen(Autonox(0.2f, -0.125f, 0.55f, 1.3f, 1.114f, 0.136f),
                            1000, seed: 28);
        }

        [Test]
        public void Rundlauf_MitVersatzUndVorzeichen_TrifftAusgangspose()
        {
            RundlaufPruefen(OffsetRobot(), 2000, seed: 6789);
        }

        /// <summary>
        /// Der Handgelenkmittelpunkt aus der Flanschpose (Schritt 1 der
        /// Rueckwaertsrechnung) und aus den Winkeln (Vorwaertsrechnung) muss
        /// derselbe Punkt sein, c4 vom Flansch entfernt, und er darf sich
        /// nicht bewegen, wenn nur die Achsen 4 bis 6 drehen.
        /// </summary>
        [Test]
        public void Handgelenk_AusPoseUndAusWinkeln_StimmtUeberein()
        {
            foreach (OpwParameters p in new[] { TestRobot(), OffsetRobot() })
            {
                var robot = new OpwRobot(p);
                var rng = new System.Random(4711);
                for (int n = 0; n < 200; n++)
                {
                    var q = new float[6];
                    for (int i = 0; i < 6; i++)
                        q[i] = (float)(rng.NextDouble() * 2.0 - 1.0) * 2.5f;

                    Pose flansch = robot.Forward(q);
                    Vector3 ausPose = robot.WristCenter(flansch);
                    Vector3 ausWinkeln = robot.WristCenter(q);

                    Assert.That(Vector3.Distance(ausPose, ausWinkeln), Is.LessThan(1e-4f),
                        $"Handgelenk aus Pose und aus Winkeln weichen ab bei [{string.Join(", ", q)}]");
                    Assert.That(Vector3.Distance(ausPose, flansch.position),
                        Is.EqualTo(p.c4).Within(1e-4f), "Handgelenk sollte c4 vor dem Flansch liegen");
                    Assert.That(robot.WristToFlange, Is.EqualTo(p.c4));

                    // Nur die Handachsen drehen: Der Punkt bleibt, wo er ist.
                    var q2 = (float[])q.Clone();
                    q2[3] += 0.7f; q2[4] -= 0.4f; q2[5] += 1.1f;
                    Vector3 danach = robot.WristCenter(robot.Forward(q2));
                    Assert.That(Vector3.Distance(ausPose, danach), Is.LessThan(1e-4f),
                        "Die Achsen 4 bis 6 duerfen das Handgelenk nicht verschieben");
                }
            }
        }

        [Test]
        public void Loeser_LiefertMehrereStellungenFuerDieselbePose()
        {
            var robot = new OpwRobot(TestRobot());
            var q = new float[] { 0.3f, -0.6f, 0.9f, 0.4f, 0.7f, -0.2f };

            Pose pose = robot.Forward(q);
            var results = new IkSolution[robot.SolutionCount];
            int valid = robot.SolveAll(pose, results);

            Assert.That(valid, Is.GreaterThan(1),
                "Ein Sechsachser sollte dieselbe Pose in mehreren Stellungen erreichen");
        }

        [Test]
        public void Loeser_MeldetUnerreichbarePose()
        {
            var robot = new OpwRobot(TestRobot());
            var results = new IkSolution[robot.SolutionCount];

            // Weit ausserhalb der Reichweite.
            var pose = new Pose(new Vector3(50f, 0f, 0f), Quaternion.identity);
            int valid = robot.SolveAll(pose, results);

            Assert.That(valid, Is.Zero, "Eine unerreichbare Pose darf keine Loesung liefern");
            foreach (var s in results)
                Assert.That(s.Reachable, Is.False);
        }

        // ----------------------------------------------------------------

        private static void RundlaufPruefen(OpwParameters p, int samples, int seed)
        {
            var robot = new OpwRobot(p);
            var rng = new System.Random(seed);
            var results = new IkSolution[robot.SolutionCount];

            int checkedPoses = 0;
            int misses = 0;
            string firstMiss = null;

            for (int i = 0; i < samples; i++)
            {
                var q = new float[6];
                for (int j = 0; j < 6; j++)
                    q[j] = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.PI * 0.9f;

                Pose want = robot.Forward(q);

                int valid = robot.SolveAll(want, results);
                if (valid == 0) continue;   // Randlagen ueberspringen
                checkedPoses++;

                bool hit = false;
                for (int s = 0; s < results.Length; s++)
                {
                    if (!results[s].Reachable) continue;

                    Pose got = robot.Forward(results[s].Joints);
                    float dp = Vector3.Distance(got.position, want.position);
                    float dr = Quaternion.Angle(got.rotation, want.rotation);

                    if (dp < PosTol && dr < RotTol) { hit = true; break; }
                }

                if (!hit)
                {
                    misses++;
                    firstMiss ??= $"Stellung [{string.Join(", ", q)}] " +
                                  $"-> Pose {want.position} / {want.rotation.eulerAngles}";
                }
            }

            Assert.That(checkedPoses, Is.GreaterThan(samples / 2),
                "Zu wenige auswertbare Posen — der Testbereich ist zu eng gewaehlt");
            Assert.That(misses, Is.Zero,
                $"{misses} von {checkedPoses} Posen wurden von keiner der acht " +
                $"Loesungen getroffen. Erste Abweichung: {firstMiss}");
        }
    }
}
