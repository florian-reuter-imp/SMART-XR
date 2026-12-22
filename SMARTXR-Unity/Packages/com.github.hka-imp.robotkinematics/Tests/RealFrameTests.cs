using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft <see cref="RealFrame"/>: bekannte Vektoren, Hin- und
    /// Rueckweg, Drehsinn um jede Achse, Gelenke, RPY, und zwei echte
    /// Modelle (KR 10, SO-101), deren Unity-Werte aus den ausgelieferten
    /// Prefabs stammen und deren Sollwerte aus den URDF-Dateien.
    /// </summary>
    public class RealFrameTests
    {
        private const float Tol = 1e-5f;
        private const float WinkelTol = 0.01f; // Grad

        private static void Gleich(Vector3 soll, Vector3 ist, float tol, string was)
        {
            Assert.That(Vector3.Distance(soll, ist), Is.LessThan(tol),
                        $"{was}: soll {soll:F5}, ist {ist:F5}");
        }

        private static void Gleich(Quaternion soll, Quaternion ist, string was)
        {
            Assert.That(Quaternion.Angle(soll, ist), Is.LessThan(WinkelTol),
                        $"{was}: Winkelabstand {Quaternion.Angle(soll, ist):F4} Grad");
        }

        private static readonly Vector3[] Vektoren =
        {
            new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 1f),
            new Vector3(0.3f, -1.2f, 2.5f), new Vector3(-0.7f, 0.25f, -0.04f),
        };

        private static readonly Quaternion[] Drehungen =
        {
            Quaternion.identity,
            Quaternion.AngleAxis(30f, Vector3.up),
            Quaternion.AngleAxis(-75f, new Vector3(1f, 2f, -0.5f).normalized),
            Quaternion.Euler(10f, 140f, -60f),
            Quaternion.AngleAxis(179f, new Vector3(-0.3f, 0.1f, 0.9f).normalized),
        };

        // --- bekannte Vektoren ---------------------------------------------

        [Test]
        public void UnityAchsenLandenAufREP103()
        {
            Gleich(new Vector3(1f, 0f, 0f), RealFrame.PointToReal(Vector3.forward), Tol, "vorn ist x");
            Gleich(new Vector3(0f, 1f, 0f), RealFrame.PointToReal(Vector3.left), Tol, "links ist y");
            Gleich(new Vector3(0f, 0f, 1f), RealFrame.PointToReal(Vector3.up), Tol, "oben ist z");

            Gleich(Vector3.forward, RealFrame.PointToUnity(new Vector3(1f, 0f, 0f)), Tol, "x ist vorn");
            Gleich(Vector3.left, RealFrame.PointToUnity(new Vector3(0f, 1f, 0f)), Tol, "y ist links");
            Gleich(Vector3.up, RealFrame.PointToUnity(new Vector3(0f, 0f, 1f)), Tol, "z ist oben");
        }

        [Test]
        public void MatrixUndFormelSindDieselbeAbbildung()
        {
            Assert.That(RealFrame.Mirror.determinant, Is.EqualTo(-1f).Within(Tol), "Spiegelung");
            foreach (Vector3 v in Vektoren)
                Gleich(RealFrame.PointToReal(v), RealFrame.Mirror.MultiplyPoint3x4(v), Tol, "P * v");
        }

        [Test]
        public void AxialvektorenWechselnDasVorzeichen()
        {
            foreach (Vector3 v in Vektoren)
                Gleich(-RealFrame.PointToReal(v), RealFrame.AxialToReal(v), Tol, "axial");
        }

        // --- Hin und zurueck -----------------------------------------------

        [Test]
        public void HinUndZurueck()
        {
            foreach (Vector3 v in Vektoren)
            {
                Gleich(v, RealFrame.PointToUnity(RealFrame.PointToReal(v)), Tol, "Punkt");
                Gleich(v, RealFrame.PointToReal(RealFrame.PointToUnity(v)), Tol, "Punkt rueck");
                Gleich(v, RealFrame.AxialToUnity(RealFrame.AxialToReal(v)), Tol, "axial");
                Gleich(v, RealFrame.JointAxisToUnity(
                    RealFrame.JointAxisToReal(v, JointKind.Revolute), JointKind.Revolute), Tol, "Drehachse");
                Gleich(v, RealFrame.JointAxisToUnity(
                    RealFrame.JointAxisToReal(v, JointKind.Prismatic), JointKind.Prismatic), Tol, "Schubachse");
            }

            foreach (Quaternion q in Drehungen)
            {
                Gleich(q, RealFrame.RotationToUnity(RealFrame.RotationToReal(q)), "Drehung");
                Gleich(q, RealFrame.RotationToReal(RealFrame.RotationToUnity(q)), "Drehung rueck");
                Gleich(q, RealFrame.FromRpy(RealFrame.ToRpy(q)), "RPY");
            }

            var pose = new Pose(new Vector3(0.1f, -0.2f, 0.3f), Drehungen[2]);
            Pose zurueck = RealFrame.PoseToUnity(RealFrame.PoseToReal(pose));
            Gleich(pose.position, zurueck.position, Tol, "Pose Lage");
            Gleich(pose.rotation, zurueck.rotation, "Pose Drehung");

            Matrix4x4 m = Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one);
            Matrix4x4 mz = RealFrame.MatrixToUnity(RealFrame.MatrixToReal(m));
            for (int i = 0; i < 16; i++)
                Assert.That(mz[i], Is.EqualTo(m[i]).Within(Tol), $"Matrix Element {i}");
        }

        [Test]
        public void MatrixUndPoseRechnenGleich()
        {
            foreach (Quaternion q in Drehungen)
            {
                var p = new Vector3(0.4f, 0.05f, -0.9f);
                Matrix4x4 ausMatrix = RealFrame.MatrixToReal(Matrix4x4.TRS(p, q, Vector3.one));
                Pose ausPose = RealFrame.PoseToReal(new Pose(p, q));
                Matrix4x4 soll = Matrix4x4.TRS(ausPose.position, ausPose.rotation, Vector3.one);
                for (int i = 0; i < 16; i++)
                    Assert.That(ausMatrix[i], Is.EqualTo(soll[i]).Within(Tol), $"Element {i}");
                Assert.That(ausMatrix.determinant, Is.EqualTo(1f).Within(1e-4f), "echte Drehung");
            }
        }

        // --- Drehsinn um jede Achse ------------------------------------------

        /// <summary>
        /// Real: +90 Grad um x bringt y nach z, um y bringt z nach x, um z
        /// bringt x nach y (Rechte-Hand-Regel). In Unity muss dieselbe
        /// Drehung die Bilder dieser Achsen genauso aufeinander abbilden.
        /// </summary>
        [TestCase(0, 1, 2)]
        [TestCase(1, 2, 0)]
        [TestCase(2, 0, 1)]
        public void PlusNeunzigGradFolgtDerRechtenHand(int achse, int von, int nach)
        {
            Vector3[] e = { new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 1f) };

            Quaternion real = Quaternion.AngleAxis(90f, e[achse]);
            Gleich(e[nach], real * e[von], Tol, "reale Rechnung");

            Quaternion inUnity = RealFrame.RotationToUnity(real);
            Gleich(RealFrame.PointToUnity(e[nach]), inUnity * RealFrame.PointToUnity(e[von]), Tol,
                   "dieselbe Drehung in Unity");

            // In Unity ist es eine Drehung um das Axialbild der Achse, mit
            // demselben Winkel, oder um das Punktbild mit -90 Grad.
            Gleich(Quaternion.AngleAxis(90f, RealFrame.AxialToUnity(e[achse])), inUnity, "axial, +90");
            Gleich(Quaternion.AngleAxis(-90f, RealFrame.PointToUnity(e[achse])), inUnity, "Punkt, -90");
        }

        [Test]
        public void RpyBekannteWerte()
        {
            // Nur Yaw: x dreht nach y.
            Quaternion yaw = RealFrame.FromRpy(new Vector3(0f, 0f, Mathf.PI / 2f));
            Gleich(new Vector3(0f, 1f, 0f), yaw * new Vector3(1f, 0f, 0f), Tol, "yaw 90");

            // Reihenfolge: erst roll um x, dann pitch um y, dann yaw um z (feste Achsen).
            var rpy = new Vector3(0.3f, -0.5f, 1.1f);
            Quaternion soll = Quaternion.AngleAxis(1.1f * Mathf.Rad2Deg, Vector3.forward)
                              * Quaternion.AngleAxis(-0.5f * Mathf.Rad2Deg, Vector3.up)
                              * Quaternion.AngleAxis(0.3f * Mathf.Rad2Deg, Vector3.right);
            Gleich(soll, RealFrame.FromRpy(rpy), "Rz Ry Rx");
            Gleich(rpy, RealFrame.ToRpy(soll), 1e-4f, "zurueck in RPY");

            // Kardansperre: yaw = 0, der Rest in roll.
            Vector3 gesperrt = RealFrame.ToRpy(RealFrame.FromRpy(new Vector3(-Mathf.PI / 2f, -Mathf.PI / 2f, 0f)));
            Gleich(new Vector3(-Mathf.PI / 2f, -Mathf.PI / 2f, 0f), gesperrt, 1e-3f, "Kardansperre");
        }

        // --- Gelenke ---------------------------------------------------------

        [Test]
        public void GelenkwertBleibtNurDieAchseWechselt()
        {
            foreach (Vector3 a in Vektoren)
            {
                Vector3 achse = a.normalized;
                foreach (float q in new[] { 0.4f, -1.3f, 2.9f })
                {
                    Quaternion unity = Quaternion.AngleAxis(q * Mathf.Rad2Deg, achse);
                    Quaternion real = Quaternion.AngleAxis(
                        q * Mathf.Rad2Deg, RealFrame.JointAxisToReal(achse, JointKind.Revolute));
                    Gleich(real, RealFrame.RotationToReal(unity), "Drehgelenk");

                    Gleich(RealFrame.JointAxisToReal(achse, JointKind.Prismatic) * q,
                           RealFrame.PointToReal(achse * q), Tol, "Schubgelenk");
                }
            }
        }

        [Test]
        public void DreibeinZeigtDieRealenAchsen()
        {
            var unity = new Pose(new Vector3(1f, 2f, 3f), Drehungen[3]);
            Matrix4x4 d = RealFrame.TriadInUnity(unity);
            Quaternion real = RealFrame.RotationToReal(unity.rotation);

            Vector3[] e = { new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 1f) };
            for (int i = 0; i < 3; i++)
                Gleich(RealFrame.PointToUnity(real * e[i]), d.GetColumn(i), Tol, $"Spalte {i}");
            Gleich(unity.position, d.GetColumn(3), Tol, "Lage");
        }

        /// <summary>
        /// Rechtshaendig im Raum heisst in Unitys Formel: (x kreuz y) * z = -1,
        /// denn Unity zeichnet in einer linkshaendigen Welt. Probe am
        /// Dreibein der Einheitslage: vorn, links, oben.
        /// </summary>
        private static float Haendigkeit(Matrix4x4 d)
            => Vector3.Dot(Vector3.Cross(d.GetColumn(0), d.GetColumn(1)), d.GetColumn(2));

        [Test]
        public void KoerperachsenSindDieDesDreibeins()
        {
            // Der greifbare Griff baut sein Kreuz aus diesen drei Richtungen
            // (Befund 24.11.: "drag tool ist noch linkshaendig"). Sie muessen
            // genau die Spalten von TriadInUnity sein.
            foreach (Quaternion r in Drehungen)
            {
                Matrix4x4 d = RealFrame.TriadInUnity(new Pose(Vector3.zero, r));
                Gleich(r * RealFrame.XInUnity, d.GetColumn(0), Tol, "x");
                Gleich(r * RealFrame.YInUnity, d.GetColumn(1), Tol, "y");
                Gleich(r * RealFrame.ZInUnity, d.GetColumn(2), Tol, "z");
                Assert.That(Haendigkeit(d), Is.EqualTo(-1f).Within(1e-4f), "rechtshaendig");
            }
        }

        [Test]
        public void GelenkdreibeinHatZAufDerRealenAchse()
        {
            Vector3[] achsen = { Vector3.forward, Vector3.right, new Vector3(0.2f, -0.9f, 0.4f) };
            foreach (Quaternion r in Drehungen)
            foreach (Vector3 a in achsen)
            {
                var pose = new Pose(new Vector3(0.5f, 1f, -2f), r);
                Matrix4x4 d = RealFrame.JointTriadInUnity(pose, a, JointKind.Revolute);

                // Die reale Achse (Axialvektor) zurueck in Unity gezeichnet.
                Vector3 realeAchse = RealFrame.PointToUnity(
                    RealFrame.AxialToReal(r * a.normalized));
                Gleich(realeAchse.normalized, d.GetColumn(2), 1e-4f, "z auf der Drehachse");

                Assert.That(Haendigkeit(d), Is.EqualTo(-1f).Within(1e-4f), "rechtshaendig");
                Assert.That(Vector3.Dot(d.GetColumn(0), d.GetColumn(2)), Is.EqualTo(0f).Within(1e-4f));
                Assert.That(((Vector3)d.GetColumn(0)).magnitude, Is.EqualTo(1f).Within(1e-4f));
                Gleich(pose.position, d.GetColumn(3), Tol, "Lage");

                // Schubgelenk: z laengs der Richtung, ohne Vorzeichenwechsel.
                Matrix4x4 s = RealFrame.JointTriadInUnity(pose, a, JointKind.Prismatic);
                Gleich((r * a).normalized, s.GetColumn(2), 1e-4f, "Schubachse");
            }
        }

        // --- echte Modelle ---------------------------------------------------

        /// <summary>
        /// Ein Gelenk, wie es im Prefab steht (Unity) und wie im URDF (real).
        /// Die Unity-Achse ist anchorRotation * (1, 0, 0), wie in
        /// ArticulationJointActuator.
        /// </summary>
        private struct Gelenk
        {
            public string Name;
            public Vector3 UnityLage;
            public Quaternion UnityDrehung;
            public Quaternion Anker;
            public Vector3 Xyz;
            public Vector3 Rpy;
            public Vector3 Achse;
        }

        private const float H = 0.7071068f;

        // Prefab: SMARTXR-Schau, com.github.hka-imp.robotmodels, Resources/roboter/kr10r1100sixx.prefab
        // URDF:   Assets/00-work-here/Florian/References/kr10r1100sixx.urdf
        private static readonly Gelenk[] Kr10 =
        {
            new Gelenk { Name = "joint_a1", UnityLage = new Vector3(0f, 0.4f, 0f), UnityDrehung = Quaternion.identity,
                Anker = new Quaternion(0f, 0f, H, H), Xyz = new Vector3(0f, 0f, 0.4f), Rpy = Vector3.zero, Achse = new Vector3(0f, 0f, -1f) },
            new Gelenk { Name = "joint_a2", UnityLage = new Vector3(0f, 0f, 0.025f), UnityDrehung = Quaternion.identity,
                Anker = Quaternion.identity, Xyz = new Vector3(0.025f, 0f, 0f), Rpy = Vector3.zero, Achse = new Vector3(0f, 1f, 0f) },
            new Gelenk { Name = "joint_a3", UnityLage = new Vector3(0f, 0f, 0.56f), UnityDrehung = Quaternion.identity,
                Anker = Quaternion.identity, Xyz = new Vector3(0.56f, 0f, 0f), Rpy = Vector3.zero, Achse = new Vector3(0f, 1f, 0f) },
            new Gelenk { Name = "joint_a4", UnityLage = new Vector3(0f, 0.035f, 0f), UnityDrehung = Quaternion.identity,
                Anker = new Quaternion(0f, -H, 0f, H), Xyz = new Vector3(0f, 0f, 0.035f), Rpy = Vector3.zero, Achse = new Vector3(-1f, 0f, 0f) },
            new Gelenk { Name = "joint_a5", UnityLage = new Vector3(0f, 0f, 0.515f), UnityDrehung = Quaternion.identity,
                Anker = Quaternion.identity, Xyz = new Vector3(0.515f, 0f, 0f), Rpy = Vector3.zero, Achse = new Vector3(0f, 1f, 0f) },
            new Gelenk { Name = "joint_a6", UnityLage = new Vector3(0f, 0f, 0.08f), UnityDrehung = Quaternion.identity,
                Anker = new Quaternion(0f, -H, 0f, H), Xyz = new Vector3(0.08f, 0f, 0f), Rpy = Vector3.zero, Achse = new Vector3(-1f, 0f, 0f) },
        };

        // Prefab: SMARTXR-Schau, com.github.hka-imp.robotmodels, Resources/roboter/SO101Articulation.prefab
        // URDF:   Assets/00-work-here/Florian/LeRobot/lerobot_description/so101_unity.urdf
        private static readonly Gelenk[] So101 =
        {
            new Gelenk { Name = "1", UnityLage = new Vector3(0.0230745f, 0.0948817f, 0.0207909f),
                UnityDrehung = new Quaternion(-0.7071081f, -0.00000089632374f, 0.7071055f, 0.0000008963205f),
                Anker = new Quaternion(0f, 0f, -H, H),
                Xyz = new Vector3(0.0207909f, -0.0230745f, 0.0948817f), Rpy = new Vector3(-3.14159f, 0f, 1.5708f), Achse = new Vector3(0f, 0f, 1f) },
            new Gelenk { Name = "2", UnityLage = new Vector3(0.018277794f, -0.054199994f, -0.030399196f),
                UnityDrehung = new Quaternion(-0.5f, 0.50000185f, 0.5f, 0.4999982f),
                Anker = new Quaternion(0f, 0f, -H, H),
                Xyz = new Vector3(-0.0303992f, -0.0182778f, -0.0542f), Rpy = new Vector3(-1.5708f, -1.5708f, 0f), Achse = new Vector3(0f, 0f, 1f) },
            new Gelenk { Name = "3", UnityLage = new Vector3(0.027999993f, 0.000000029802322f, -0.11256999f),
                UnityDrehung = new Quaternion(0.000000031610078f, -0.7071081f, -0.000000031610192f, 0.7071055f),
                Anker = new Quaternion(0f, 0f, -H, H),
                Xyz = new Vector3(-0.11257f, -0.028f, 0f), Rpy = new Vector3(0f, 0f, 1.5708f), Achse = new Vector3(0f, 0f, 1f) },
            new Gelenk { Name = "4", UnityLage = new Vector3(-0.005199969f, 0.000000051689202f, -0.13490002f),
                UnityDrehung = new Quaternion(0.00000002799456f, 0.70710814f, -0.000000042894815f, 0.70710546f),
                Anker = new Quaternion(0f, 0f, -H, H),
                Xyz = new Vector3(-0.1349f, 0.0052f, 0f), Rpy = new Vector3(0f, 0f, -1.5708f), Achse = new Vector3(0f, 0f, 1f) },
            new Gelenk { Name = "5", UnityLage = new Vector3(0.0611f, 0.018100087f, 0.000000055879347f),
                UnityDrehung = new Quaternion(0.7071081f, -0.7071055f, -0.0000009572655f, 0.0000008353786f),
                Anker = new Quaternion(0f, 0f, -H, H),
                Xyz = new Vector3(0f, -0.0611f, 0.0181f), Rpy = new Vector3(1.5708f, 0f, 3.14159f), Achse = new Vector3(0f, 0f, 1f) },
            new Gelenk { Name = "6", UnityLage = new Vector3(-0.018800186f, -0.02340003f, 0.02019999f),
                UnityDrehung = new Quaternion(9.1394553e-10f, -0.00000005037108f, -0.707108f, 0.7071056f),
                Anker = new Quaternion(0f, 0f, -H, H),
                Xyz = new Vector3(0.0202f, 0.0188f, -0.0234f), Rpy = new Vector3(1.5708f, 0f, 0f), Achse = new Vector3(0f, 0f, 1f) },
        };

        private static void PruefeGelenke(Gelenk[] gelenke, string modell)
        {
            foreach (Gelenk g in gelenke)
            {
                string was = $"{modell} {g.Name}";
                Gleich(g.Xyz, RealFrame.PointToReal(g.UnityLage), 1e-5f, was + " xyz");
                Gleich(RealFrame.FromRpy(g.Rpy), RealFrame.RotationToReal(g.UnityDrehung), was + " rpy");
                Vector3 unityAchse = (g.Anker * Vector3.right).normalized;
                Gleich(g.Achse, RealFrame.JointAxisToReal(unityAchse, JointKind.Revolute), 1e-5f, was + " axis");
            }
        }

        [Test]
        public void Kr10WieImUrdf() => PruefeGelenke(Kr10, "KR 10");

        [Test]
        public void So101WieImUrdf() => PruefeGelenke(So101, "SO-101");

        [Test]
        public void Kr10WerkzeugWieImUrdf()
        {
            // flange-tool0: rpy="0 1.5707963267948966 0"; im Prefab Rx(90) in Unity.
            Gleich(RealFrame.FromRpy(new Vector3(0f, Mathf.PI / 2f, 0f)),
                   RealFrame.RotationToReal(new Quaternion(H, 0f, 0f, H)), "tool0");
        }

        /// <summary>
        /// Die ganze Kette: aus den Prefab-Werten in Unity gebaut und
        /// umgerechnet, gegen die Kette direkt aus dem URDF, ueber mehrere
        /// Stellungen. Gleicher Gelenkwert, gleiche Pose.
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        public void GanzeKetteGleicherGelenkwertGleichePose(int welche)
        {
            Gelenk[] gelenke = welche == 0 ? Kr10 : So101;
            int n = gelenke.Length;
            var unity = new SerialChain { Joints = new ChainJoint[n] };
            var urdf = new SerialChain { Joints = new ChainJoint[n] };
            for (int i = 0; i < n; i++)
            {
                Gelenk g = gelenke[i];
                unity.Joints[i] = new ChainJoint
                {
                    Name = g.Name, Kind = JointKind.Revolute,
                    OriginPosition = g.UnityLage, OriginRotation = g.UnityDrehung,
                    Axis = (g.Anker * Vector3.right).normalized,
                };
                urdf.Joints[i] = new ChainJoint
                {
                    Name = g.Name, Kind = JointKind.Revolute,
                    OriginPosition = g.Xyz, OriginRotation = RealFrame.FromRpy(g.Rpy),
                    Axis = g.Achse,
                };
            }

            SerialChain umgerechnet = RealFrame.ChainToReal(unity);
            var real = new Pose[n];
            var soll = new Pose[n];
            float[][] stellungen =
            {
                new float[n],
                new[] { 0.3f, -0.4f, 0.7f, 0.2f, -0.6f, 1.1f },
                new[] { -1.2f, 0.5f, -0.9f, 2.0f, 0.8f, -1.5f },
            };
            foreach (float[] q in stellungen)
            {
                umgerechnet.Frames(q, Pose.identity, real);
                urdf.Frames(q, Pose.identity, soll);
                for (int i = 0; i < n; i++)
                {
                    Gleich(soll[i].position, real[i].position, 1e-4f, $"Rahmen {i + 1} Lage");
                    Gleich(soll[i].rotation, real[i].rotation, $"Rahmen {i + 1} Drehung");
                }

                // Und dasselbe ueber die Unity-Kette mit anschliessender Umrechnung.
                var inUnity = new Pose[n];
                unity.Frames(q, Pose.identity, inUnity);
                for (int i = 0; i < n; i++)
                {
                    Pose r = RealFrame.PoseToReal(inUnity[i]);
                    Gleich(soll[i].position, r.position, 1e-4f, $"Rahmen {i + 1} Lage ueber Unity");
                    Gleich(soll[i].rotation, r.rotation, $"Rahmen {i + 1} Drehung ueber Unity");
                }
            }
        }
    }
}
