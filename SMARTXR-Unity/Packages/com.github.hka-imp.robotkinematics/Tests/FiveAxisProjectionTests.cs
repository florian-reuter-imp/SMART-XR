using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prüft die Projektion auf das, was ein Fünfachser wirklich kann.
    ///
    /// Der Prüfgedanke: Posen, die aus der Vorwärtsrechnung stammen, sind
    /// erreichbar — die Projektion darf sie nicht verändern. Posen mit einer
    /// zusätzlichen Gierung sind es nicht — die Projektion muss genau diesen
    /// Anteil wegnehmen und die Position behalten.
    /// </summary>
    public class FiveAxisProjectionTests
    {
        private const float LateralOffset = 0.03f;

        /// <summary>
        /// Ein Arm nach Art des SO-101: Drehung um die Hochachse, drei
        /// parallele Nickgelenke, Rollen um die Werkzeugachse. Der
        /// Werkzeugpunkt liegt auf der Rollachse.
        /// </summary>
        private static SerialChain Arm(float lateral = LateralOffset)
        {
            ChainJoint J(string name, Vector3 origin, Vector3 axis) => new ChainJoint
            {
                Name = name, Kind = JointKind.Revolute,
                OriginPosition = origin, OriginRotation = Quaternion.identity,
                Axis = axis, Lower = -2.6f, Upper = 2.6f
            };

            return new SerialChain
            {
                Joints = new[]
                {
                    J("1", Vector3.zero,                            Vector3.forward),
                    J("2", new Vector3(0.04f, lateral, 0.10f),      Vector3.up),
                    J("3", new Vector3(0.18f, 0f, 0f),              Vector3.up),
                    J("4", new Vector3(0.16f, 0f, 0f),              Vector3.up),
                    J("5", new Vector3(0.04f, 0f, 0f),              Vector3.right),
                },
                TcpPosition = new Vector3(0.08f, 0f, 0f)   // auf der Rollachse
            };
        }

        private static readonly Pose Base = new Pose(new Vector3(0.3f, -0.1f, 0.2f),
                                                      Quaternion.Euler(0f, 25f, 0f));

        private static FiveAxisStructure Structure(SerialChain chain)
        {
            Assert.IsTrue(FiveAxisProjection.TryAnalyze(chain, Base, out var s, out string problem),
                "Bauform nicht erkannt: " + problem);
            return s;
        }

        // ------------------------------------------------------------

        [Test]
        public void StructureIsRecognised()
        {
            var s = Structure(Arm());

            Assert.AreEqual(LateralOffset, s.LateralOffset, 1e-3f, "seitlicher Versatz");
            Assert.AreEqual(1f, Mathf.Abs(Vector3.Dot(s.Up, Base.rotation * Vector3.forward)), 1e-3f,
                "Hochachse");
            Assert.AreEqual(0f, Vector3.Dot(s.Up, s.PlaneNormalAtZero), 1e-3f,
                "Ebenennormale muss senkrecht zur Hochachse stehen");
        }

        [Test]
        public void ToolPointBesideTheRollAxisIsRejected()
        {
            var chain = Arm();
            chain.TcpPosition = new Vector3(0.08f, 0.03f, 0f);   // daneben

            Assert.IsFalse(FiveAxisProjection.TryAnalyze(chain, Base, out _, out string problem));
            StringAssert.Contains("roll axis", problem);
        }

        [Test]
        public void ReachablePosesPassThroughUnchanged()
        {
            var chain = Arm();
            var s = Structure(chain);
            var rng = new System.Random(7);

            for (int i = 0; i < 25; i++)
            {
                var q = new float[5];
                for (int j = 0; j < 5; j++) q[j] = (float)(rng.NextDouble() * 2.0 - 1.0) * 1.2f;

                Pose pose = chain.Forward(q, Base);
                var projected = FiveAxisProjection.Project(s, pose, Vector3.right);

                Assert.IsTrue(projected.PositionReachable, $"Probe {i}: Lage als unerreichbar gemeldet");
                Assert.Less(projected.DroppedYawDegrees, 0.5f,
                    $"Probe {i}: erreichbare Pose soll nichts verlieren");
                Assert.Less(Quaternion.Angle(projected.Achievable.rotation, pose.rotation), 0.5f,
                    $"Probe {i}: Ausrichtung wurde verändert");
                Assert.Less(Vector3.Distance(projected.Achievable.position, pose.position), 1e-4f,
                    $"Probe {i}: Position wurde verändert");
            }
        }

        [Test]
        public void AddedYawIsRemovedAndThePositionIsKept()
        {
            var chain = Arm();
            var s = Structure(chain);

            var q = new float[] { 0.3f, -0.4f, 0.7f, 0.2f, 0.5f };
            Pose reachable = chain.Forward(q, Base);

            // Das Werkzeug um die Hochachse verdrehen, den Punkt festhalten —
            // genau die Bewegung, die der Arm nicht kann.
            Quaternion twist = Quaternion.AngleAxis(25f, s.Up);
            var wanted = new Pose(reachable.position, twist * reachable.rotation);

            var projected = FiveAxisProjection.Project(s, wanted, Vector3.right);

            Assert.Greater(projected.DroppedYawDegrees, 5f, "die Verdrehung muss auffallen");
            Assert.Less(Vector3.Distance(projected.Achievable.position, wanted.position), 1e-4f,
                "die Position soll erhalten bleiben");

            // Die verbleibende Anfahrrichtung muss in der Arbeitsebene liegen.
            Vector3 normal = Quaternion.AngleAxis(projected.FirstJointAngle * Mathf.Rad2Deg, s.Up)
                             * s.PlaneNormalAtZero;
            Vector3 approach = projected.Achievable.rotation * Vector3.right;
            Assert.Less(Mathf.Abs(Vector3.Dot(approach.normalized, normal.normalized)), 1e-3f,
                "die Anfahrrichtung liegt nicht in der Arbeitsebene");
        }

        /// <summary>
        /// Ohne seitlichen Versatz fallen die beiden Arbeitsebenen zusammen.
        /// Zeigt das Werkzeug dann quer dazu, ist jede Richtung in der Ebene
        /// gleich weit entfernt — darauf muss die Projektion hinweisen,
        /// statt eine beliebige zu wählen. (Mit Versatz gibt es diesen Fall
        /// nicht, weil die zweite Ebene anders liegt und besser passt.)
        /// </summary>
        [Test]
        public void ApproachAlongThePlaneNormalIsReportedAsUndecidable()
        {
            var chain = Arm(lateral: 0f);
            var s = Structure(chain);

            var q = new float[] { 0.2f, -0.3f, 0.6f, 0.1f, 0f };
            Pose reachable = chain.Forward(q, Base);

            Vector3 normal = Quaternion.AngleAxis(
                FiveAxisProjection.Project(s, reachable, Vector3.right).FirstJointAngle * Mathf.Rad2Deg,
                s.Up) * s.PlaneNormalAtZero;

            // Werkzeug quer zur Ebene: jede Richtung in der Ebene wäre gleich weit weg.
            var wanted = new Pose(reachable.position,
                                  Quaternion.FromToRotation(Vector3.right, normal.normalized));

            var projected = FiveAxisProjection.Project(s, wanted, Vector3.right);
            Assert.IsTrue(projected.Degenerate, "der Sonderfall muss gemeldet werden");
        }

        /// <summary>
        /// Die Aussage, auf der die Vorschau beruht: Die verworfene Gierung
        /// ist kein Schönheitsfehler, sondern der Fehler, den <em>keine</em>
        /// Stellung vermeiden kann.
        ///
        /// Geprüft wird das, indem viele verschiedene Stellungen gesucht
        /// werden, die denselben Punkt erreichen. Jede von ihnen muss die
        /// Wunschausrichtung um mindestens die verworfene Gierung verfehlen.
        /// </summary>
        [Test]
        public void DroppedYawIsTheErrorNoConfigurationCanAvoid()
        {
            var chain = Arm();
            var s = Structure(chain);

            // Nur die Position zählt: So finden wir Stellungen, die den Punkt
            // treffen, ohne dass die Ausrichtung das Ergebnis verzerrt.
            var solver = new NumericIkSolver
            {
                MaxIterations = 300, LocalRestarts = 4, PositionOnly = true
            };

            var rng = new System.Random(23);
            int samples = 0;

            for (int i = 0; i < 8; i++)
            {
                var q = new float[5];
                for (int j = 0; j < 5; j++) q[j] = (float)(rng.NextDouble() * 2.0 - 1.0) * 1.1f;

                Pose reachable = chain.Forward(q, Base);
                var wanted = new Pose(reachable.position,
                                      Quaternion.AngleAxis(30f, s.Up) * reachable.rotation);

                var projected = FiveAxisProjection.Project(s, wanted, Vector3.right);
                if (!projected.PositionReachable || projected.Degenerate) continue;
                if (projected.DroppedYawDegrees < 2f) continue;

                Vector3 wantedApproach = (wanted.rotation * Vector3.right).normalized;

                // Mehrere Startwerte, damit wir nicht nur eine Stellung sehen.
                for (int seed = 0; seed < 6; seed++)
                {
                    var start = new float[5];
                    for (int j = 0; j < 5; j++)
                        start[j] = seed == 0 ? q[j] : (float)(rng.NextDouble() * 2.0 - 1.0) * 1.5f;

                    var result = new float[5];
                    var ik = solver.Solve(chain, Base, wanted, start, result);
                    if (ik.PositionError > 1e-3f) continue;

                    Vector3 reachedApproach = (chain.Forward(result, Base).rotation * Vector3.right).normalized;
                    float miss = Vector3.Angle(reachedApproach, wantedApproach);

                    Assert.GreaterOrEqual(miss, projected.DroppedYawDegrees - 1f,
                        $"Probe {i}: eine Stellung kommt der Wunschrichtung näher, als die " +
                        "Projektion für möglich hält — dann stimmt das Maß nicht");
                    samples++;
                }
            }

            Assert.Greater(samples, 10, $"zu wenige Stellungen geprüft ({samples})");
        }

        /// <summary>
        /// Die praktische Seite, mit dem Löser, den die Szene benutzt: Der
        /// Punkt wird erreicht, die Anfahrrichtung landet in der
        /// Arbeitsebene, und wenn die Ausrichtung dafür weichen musste, sagt
        /// das Ergebnis es.
        /// </summary>
        [Test]
        public void TheSolverReachesThePointAndReportsWhatItGaveUp()
        {
            var chain = Arm();
            var s = Structure(chain);
            var ik = new FiveAxisIk { ApproachAxis = Vector3.right };
            var rng = new System.Random(5);
            int checkedSamples = 0;

            for (int i = 0; i < 12; i++)
            {
                var q = new float[5];
                for (int j = 0; j < 5; j++) q[j] = (float)(rng.NextDouble() * 2.0 - 1.0) * 1.0f;

                Pose reachable = chain.Forward(q, Base);
                var wanted = new Pose(reachable.position,
                                      Quaternion.AngleAxis(25f, s.Up) * reachable.rotation);

                var result = ik.Solve(chain, s, Base, wanted, q);

                Assert.IsTrue(result.PositionReached,
                    $"Probe {i}: Punkt verfehlt um {result.PositionError * 1000f:F1} mm");

                // Die gemeldete Ausrichtungsabweichung darf nicht kleiner
                // sein als das, was die Bauart ohnehin ausschliesst.
                Assert.GreaterOrEqual(result.OrientationErrorDegrees + 1f, result.DroppedYawDegrees,
                    $"Probe {i}: gemeldete Abweichung kleiner als die bauartbedingte");

                // Gegen die Ebene der gefundenen Stellung pruefen, nicht
                // gegen die der Projektion: Hat der Loeser den anderen
                // Arm-Zweig genommen, ist das eine andere Ebene — und bei
                // seitlichem Versatz liegen die beiden nicht gleich.
                Vector3 normal = Quaternion.AngleAxis(result.Joints[0] * Mathf.Rad2Deg, s.Up)
                                 * s.PlaneNormalAtZero;
                Vector3 approach = (result.Reached.rotation * Vector3.right).normalized;
                Assert.Less(Mathf.Abs(Vector3.Dot(approach, normal.normalized)), 0.02f,
                    $"Probe {i}: die Anfahrrichtung liegt nicht in der Arbeitsebene");

                checkedSamples++;
            }

            Assert.Greater(checkedSamples, 8, "zu wenige Proben geprüft");
        }
    }
}
