using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die allgemeine Kette, die numerische Loesung, die
    /// Bauartanalyse, die Eigenwertzerlegung und die Steifigkeitsrechnung.
    ///
    /// Der zentrale Kniff: Ein OPW-Roboter laesst sich auch als allgemeine
    /// Kette beschreiben. Beide Beschreibungen muessen dieselbe Pose
    /// liefern — und da sie voellig unabhaengig hergeleitet sind, bestaetigt
    /// die Uebereinstimmung beide zugleich.
    /// </summary>
    public class SerialChainTests
    {
        // Autonox AT_00005, so wie im Prefab eingemessen.
        private static OpwParameters Autonox()
        {
            var p = OpwParameters.Default;
            p.a1 = 0.2f; p.a2 = -0.125f; p.b = 0f;
            p.c1 = 0.55f; p.c2 = 0.8f; p.c3 = 0.815f; p.c4 = 0.135f;
            return p;
        }

        private static ChainJoint J(string name, Vector3 origin, Vector3 axis,
                                    float lo = -Mathf.PI, float hi = Mathf.PI)
            => new ChainJoint
            {
                Name = name, Kind = JointKind.Revolute,
                OriginPosition = origin, OriginRotation = Quaternion.identity,
                Axis = axis, Lower = lo, Upper = hi
            };

        /// <summary>
        /// Die OPW-Geometrie als allgemeine Kette:
        ///   R = Rz(q1) Ry(q2) Ry(q3) Rz(q4) Ry(q5) Rz(q6),
        /// Achse 2 bei (a1, b, c1), Achse 3 um c2 hoeher, Handgelenk um
        /// (a2, 0, c3) versetzt, Flansch c4 dahinter.
        /// </summary>
        private static SerialChain OpwAsChain(OpwParameters p)
        {
            return new SerialChain
            {
                Joints = new[]
                {
                    J("A1", Vector3.zero,                  Vector3.forward),
                    J("A2", new Vector3(p.a1, p.b, p.c1),  Vector3.up),
                    J("A3", new Vector3(0, 0, p.c2),       Vector3.up),
                    J("A4", new Vector3(p.a2, 0, p.c3),    Vector3.forward),
                    J("A5", Vector3.zero,                  Vector3.up),
                    J("A6", Vector3.zero,                  Vector3.forward),
                },
                TcpPosition = new Vector3(0, 0, p.c4)
            };
        }

        private static float[] RandomQ(System.Random rng, int n, float range = 0.9f)
        {
            var q = new float[n];
            for (int i = 0; i < n; i++) q[i] = (float)(rng.NextDouble() * 2 - 1) * Mathf.PI * range;
            return q;
        }

        // ------------------------------------------------------------
        // Kette gegen geschlossene Loesung

        [Test]
        public void Kette_UndOpwRobot_LiefernDieselbePose()
        {
            var p = Autonox();
            var chain = OpwAsChain(p);
            var opw = new OpwRobot(p);
            var rng = new System.Random(42);

            for (int i = 0; i < 500; i++)
            {
                var q = RandomQ(rng, 6);
                Pose a = chain.Forward(q, Pose.identity);
                Pose b = opw.Forward(q);
                Assert.That(Vector3.Distance(a.position, b.position), Is.LessThan(1e-4f),
                    $"Lage weicht ab bei [{string.Join(", ", q)}]");
                Assert.That(Quaternion.Angle(a.rotation, b.rotation), Is.LessThan(0.05f),
                    $"Ausrichtung weicht ab bei [{string.Join(", ", q)}]");
            }
        }

        // ------------------------------------------------------------
        // Numerische Loesung

        [Test]
        public void NumerischeIK_AusNaheLiegendemStart_TrifftPose()
        {
            var chain = OpwAsChain(Autonox());
            var solver = new NumericIkSolver();
            var rng = new System.Random(7);
            var result = new float[6];

            for (int i = 0; i < 300; i++)
            {
                var q = RandomQ(rng, 6, 0.8f);
                Pose want = chain.Forward(q, Pose.identity);

                // Start in der Naehe, wie beim Nachfuehren eines Ziels.
                var seed = new float[6];
                for (int j = 0; j < 6; j++) seed[j] = q[j] + (float)(rng.NextDouble() * 2 - 1) * 0.3f;

                IkResult r = solver.Solve(chain, Pose.identity, want, seed, result);
                Assert.That(r.Converged, Is.True, $"nicht konvergiert: {r}");

                Pose got = chain.Forward(result, Pose.identity);
                Assert.That(Vector3.Distance(got.position, want.position), Is.LessThan(2e-4f));
                Assert.That(Quaternion.Angle(got.rotation, want.rotation), Is.LessThan(0.2f));
            }
        }

        [Test]
        public void NumerischeIK_AusNullstellungMitNeustarts_TrifftFastAlles()
        {
            var chain = OpwAsChain(Autonox());
            var solver = new NumericIkSolver { Restarts = 10 };
            var rng = new System.Random(11);
            var result = new float[6];

            int total = 200, hits = 0;
            for (int i = 0; i < total; i++)
            {
                Pose want = chain.Forward(RandomQ(rng, 6, 0.8f), Pose.identity);
                if (solver.Solve(chain, Pose.identity, want, new float[6], result).Converged) hits++;
            }
            Assert.That(hits, Is.GreaterThanOrEqualTo((int)(total * 0.95f)),
                $"Nur {hits} von {total} Posen aus der Nullstellung gefunden");
        }

        [Test]
        public void NumerischeIK_NurLage_BeiDreiAchsen()
        {
            // Drei Drehachsen, wie ein vereinfachter Arm ohne Handgelenk.
            var chain = new SerialChain
            {
                Joints = new[]
                {
                    J("A1", Vector3.zero, Vector3.forward),
                    J("A2", new Vector3(0, 0, 0.4f), Vector3.up),
                    J("A3", new Vector3(0, 0, 0.5f), Vector3.up),
                },
                TcpPosition = new Vector3(0, 0, 0.4f)
            };
            var solver = new NumericIkSolver { PositionOnly = true, Restarts = 4 };
            var rng = new System.Random(3);
            var result = new float[3];

            for (int i = 0; i < 100; i++)
            {
                Pose want = chain.Forward(RandomQ(rng, 3, 0.8f), Pose.identity);
                IkResult r = solver.Solve(chain, Pose.identity, want, new float[3], result);
                Assert.That(r.Converged, Is.True, r.ToString());
            }
        }

        [Test]
        public void NumerischeIK_HaeltGelenkgrenzenEin()
        {
            var chain = OpwAsChain(Autonox());
            for (int i = 0; i < 6; i++)
            {
                chain.Joints[i].Lower = -1f;
                chain.Joints[i].Upper = 1f;
            }
            var solver = new NumericIkSolver();
            var result = new float[6];

            // Ein Ziel weit hinter dem Roboter: nur mit grossen Winkeln erreichbar.
            var target = new Pose(new Vector3(-1.2f, 0.2f, 0.8f), Quaternion.identity);
            solver.Solve(chain, Pose.identity, target, new float[6], result);

            foreach (var q in result)
                Assert.That(q, Is.InRange(-1f - 1e-5f, 1f + 1e-5f));
        }

        [Test]
        public void NumerischeIK_MeldetUnerreichbaresZiel()
        {
            var chain = OpwAsChain(Autonox());
            var r = new NumericIkSolver().Solve(chain, Pose.identity,
                new Pose(new Vector3(20f, 0, 0), Quaternion.identity), new float[6], new float[6]);
            Assert.That(r.Converged, Is.False);
        }

        // ------------------------------------------------------------
        // Bauartanalyse

        [Test]
        public void Analyse_ErkenntOpwBauart()
        {
            var a = ChainAnalysis.Analyze(OpwAsChain(Autonox()));
            Assert.That(a.IsOpwConformant, Is.True, a.ToString());
        }

        [Test]
        public void Analyse_ErkenntVersetztesHandgelenk()
        {
            var chain = OpwAsChain(Autonox());
            chain.Joints[4].OriginPosition = new Vector3(0.05f, 0, 0);   // Achse 5 aus dem Schnittpunkt ruecken
            var a = ChainAnalysis.Analyze(chain);
            Assert.That(a.SphericalWrist, Is.False, a.ToString());
            Assert.That(a.IsOpwConformant, Is.False);
        }

        [Test]
        public void Analyse_LehntFalscheAchszahlAb()
        {
            var chain = OpwAsChain(Autonox());
            chain.Joints = new[] { chain.Joints[0], chain.Joints[1], chain.Joints[2] };
            Assert.That(ChainAnalysis.Analyze(chain).IsOpwConformant, Is.False);
        }

        // ------------------------------------------------------------
        // Eigenwertzerlegung

        [Test]
        public void Eigenwerte_EinerDiagonalmatrix_SindSortiert()
        {
            var m = new double[3, 3] { { 3, 0, 0 }, { 0, 1, 0 }, { 0, 0, 2 } };
            SymmetricEigen3.Decompose(m, out var v, out var ax);

            Assert.That(v[0], Is.EqualTo(3).Within(1e-12));
            Assert.That(v[1], Is.EqualTo(2).Within(1e-12));
            Assert.That(v[2], Is.EqualTo(1).Within(1e-12));
            Assert.That(Mathf.Abs(Vector3.Dot(ax[0], Vector3.right)), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(Mathf.Abs(Vector3.Dot(ax[1], Vector3.forward)), Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Eigenwerte_EinerGedrehtenMatrix_WerdenWiedergefunden()
        {
            var rng = new System.Random(99);
            for (int t = 0; t < 50; t++)
            {
                Quaternion rot = Quaternion.Euler((float)rng.NextDouble() * 360f,
                                                  (float)rng.NextDouble() * 360f,
                                                  (float)rng.NextDouble() * 360f);
                Matrix4x4 r = Matrix4x4.Rotate(rot);
                double[] d = { 5.0, 2.0, 0.5 };

                // m = R · diag(d) · Rᵀ
                var m = new double[3, 3];
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j < 3; j++)
                        for (int k = 0; k < 3; k++)
                            m[i, j] += r[i, k] * d[k] * r[j, k];

                SymmetricEigen3.Decompose(m, out var v, out var ax);
                for (int k = 0; k < 3; k++)
                {
                    Assert.That(v[k], Is.EqualTo(d[k]).Within(1e-5));
                    Vector3 col = r.GetColumn(k);
                    Assert.That(Mathf.Abs(Vector3.Dot(ax[k], col)), Is.EqualTo(1f).Within(1e-4f));
                }

                // Rechtshaendig: (a0 × a1) · a2 = +1
                Assert.That(Vector3.Dot(Vector3.Cross(ax[0], ax[1]), ax[2]), Is.EqualTo(1f).Within(1e-4f));
            }
        }

        // ------------------------------------------------------------
        // Steifigkeit

        [Test]
        public void Nachgiebigkeit_EinGelenk_EntsprichtHebelgesetz()
        {
            // Ein Drehgelenk um z, Arm der Laenge L in x-Richtung.
            // Kraft F quer dazu erzeugt das Moment F·L, das Gelenk verdreht
            // sich um F·L/k, die Spitze wandert um L · F·L/k = F·L²/k.
            const float L = 0.8f, k = 20000f, F = 100f;
            var chain = new SerialChain
            {
                Joints = new[] { J("A1", Vector3.zero, Vector3.forward) },
                TcpPosition = new Vector3(L, 0, 0)
            };

            var res = CartesianCompliance.Compute(chain.Jacobian(new float[1], Pose.identity), new[] { k });
            Vector3 d = res.Deflection(new Vector3(0, F, 0));

            Assert.That(d.y, Is.EqualTo(F * L * L / k).Within(1e-7f));
            Assert.That(d.x, Is.EqualTo(0f).Within(1e-9f), "Kraft quer zum Arm verschiebt nicht in Armrichtung");
            Assert.That(res.StiffnessAlong(Vector3.up), Is.EqualTo(k / (L * L)).Within(1e-2));
        }

        [Test]
        public void Nachgiebigkeit_ZweigliedrigerArm_EntsprichtHandrechnung()
        {
            const float l1 = 0.5f, l2 = 0.4f, k1 = 30000f, k2 = 10000f;
            var chain = new SerialChain
            {
                Joints = new[]
                {
                    J("A1", Vector3.zero, Vector3.forward),
                    J("A2", new Vector3(l1, 0, 0), Vector3.forward),
                },
                TcpPosition = new Vector3(l2, 0, 0)
            };
            float q1 = 0.3f, q2 = 0.9f;
            var res = CartesianCompliance.Compute(chain.Jacobian(new[] { q1, q2 }, Pose.identity),
                                                  new[] { k1, k2 });

            // Jacobi-Matrix des ebenen Zweigelenkarms, von Hand:
            double s1 = Mathf.Sin(q1), c1 = Mathf.Cos(q1);
            double s12 = Mathf.Sin(q1 + q2), c12 = Mathf.Cos(q1 + q2);
            double[,] jv = { { -l1 * s1 - l2 * s12, -l2 * s12 }, { l1 * c1 + l2 * c12, l2 * c12 } };

            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                {
                    double expect = jv[i, 0] * jv[j, 0] / k1 + jv[i, 1] * jv[j, 1] / k2;
                    Assert.That(res.Translational[i, j], Is.EqualTo(expect).Within(1e-9),
                        $"Eintrag ({i},{j})");
                }
        }

        [Test]
        public void Nachgiebigkeit_FalscheAnzahlSteifigkeiten_WirdKlarGemeldet()
        {
            var chain = OpwAsChain(Autonox());
            var jac = chain.Jacobian(new float[6], Pose.identity);
            var ex = Assert.Throws<System.ArgumentException>(
                () => CartesianCompliance.Compute(jac, new float[0]));
            StringAssert.Contains("6 Gelenksteifigkeiten", ex.Message);
        }

        [Test]
        public void Nachgiebigkeit_HauptachsenSindRechtshaendig()
        {
            var chain = OpwAsChain(Autonox());
            var q = new[] { 0.2f, -0.4f, 0.7f, 0.3f, 0.9f, -0.5f };
            var res = CartesianCompliance.Compute(chain.Jacobian(q, Pose.identity),
                                                  new[] { 1e6f, 8e5f, 5e5f, 1e5f, 1e5f, 5e4f });
            var a = res.TranslationalAxes;
            Assert.That(Vector3.Dot(Vector3.Cross(a[0], a[1]), a[2]), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(res.TranslationalValues[0], Is.GreaterThanOrEqualTo(res.TranslationalValues[1]));
            Assert.That(res.TranslationalValues[1], Is.GreaterThanOrEqualTo(res.TranslationalValues[2]));
        }
    }
}
