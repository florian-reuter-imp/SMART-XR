using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Zusage von <see cref="FiveAxisIk"/>: Position, Nicken und
    /// Rollen werden gehalten, aufgegeben wird nur die Gierung um die
    /// Senkrechte durch den Werkzeugpunkt.
    ///
    /// Das Ziel ist eine erreichbare Lage, deren Handgelenk gegenueber dem
    /// Startwert genickt und gerollt ist, und dazu eine Gierung um die
    /// Achse von Gelenk 1. Dann muss gelten: Punkt getroffen, und der Rest
    /// von erreicht nach gewuenscht ist eine Drehung um genau diese Achse.
    /// </summary>
    public class FiveAxisIkTests
    {
        /// <summary>Der SO-101 aus so101_unity.urdf, Gelenke 1 bis 5.</summary>
        private static SerialChain So101()
        {
            ChainJoint J(string name, Vector3 xyz, Vector3 rpy, float lower, float upper)
                => new ChainJoint
                {
                    Name = name, Kind = JointKind.Revolute,
                    OriginPosition = xyz, OriginRotation = Rpy(rpy),
                    Axis = new Vector3(0f, 0f, 1f), Lower = lower, Upper = upper
                };

            return new SerialChain
            {
                Joints = new[]
                {
                    J("1", new Vector3(0.0207909f, -0.0230745f, 0.0948817f),
                        new Vector3(-3.14159f, 0f, 1.5708f), -1.91986f, 1.91986f),
                    J("2", new Vector3(-0.0303992f, -0.0182778f, -0.0542f),
                        new Vector3(-1.5708f, -1.5708f, 0f), -1.74533f, 1.74533f),
                    J("3", new Vector3(-0.11257f, -0.028f, 0f),
                        new Vector3(0f, 0f, 1.5708f), -1.74533f, 1.5708f),
                    J("4", new Vector3(-0.1349f, 0.0052f, 0f),
                        new Vector3(0f, 0f, -1.5708f), -1.65806f, 1.65806f),
                    J("5", new Vector3(0f, -0.0611f, 0.0181f),
                        new Vector3(1.5708f, 0f, 3.14159f), -2.79253f, 2.79253f),
                },
                // Auf der Rollachse, ein Stueck in den Greifer hinein.
                TcpPosition = new Vector3(0f, 0f, -0.08f)
            };
        }

        /// <summary>Ein Arm mit seitlichem Versatz, wie in FiveAxisProjectionTests.</summary>
        private static SerialChain VersetzterArm()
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
                    J("1", Vector3.zero,                        Vector3.forward),
                    J("2", new Vector3(0.04f, 0.03f, 0.10f),    Vector3.up),
                    J("3", new Vector3(0.18f, 0f, 0f),          Vector3.up),
                    J("4", new Vector3(0.16f, 0f, 0f),          Vector3.up),
                    J("5", new Vector3(0.04f, 0f, 0f),          Vector3.right),
                },
                TcpPosition = new Vector3(0.08f, 0f, 0f)
            };
        }

        /// <summary>URDF-rpy: erst um x, dann um y, dann um z (feste Achsen).</summary>
        private static Quaternion Rpy(Vector3 rpy)
            => Quaternion.AngleAxis(rpy.z * Mathf.Rad2Deg, new Vector3(0f, 0f, 1f))
               * Quaternion.AngleAxis(rpy.y * Mathf.Rad2Deg, new Vector3(0f, 1f, 0f))
               * Quaternion.AngleAxis(rpy.x * Mathf.Rad2Deg, new Vector3(1f, 0f, 0f));

        [Test]
        public void So101KeepsPositionPitchRollAndGivesUpOnlyYaw()
            => Pruefen(So101(), Pose.identity, 11);

        [Test]
        public void OffsetArmKeepsPositionPitchRollAndGivesUpOnlyYaw()
            => Pruefen(VersetzterArm(),
                       new Pose(new Vector3(0.3f, -0.1f, 0.2f), Quaternion.Euler(0f, 25f, 0f)),
                       17);

        private static void Pruefen(SerialChain chain, Pose basis, int saat)
        {
            Assert.IsTrue(FiveAxisProjection.TryAnalyze(chain, basis, out FiveAxisStructure s,
                                                        out string problem),
                          "Bauform nicht erkannt: " + problem);
            Vector3 up = s.Up.normalized;

            var ik = new FiveAxisIk();
            var rng = new System.Random(saat);
            int geprueft = 0, mitGierung = 0;

            for (int probe = 0; probe < 12; probe++)
            {
                // Startwert innerhalb von 60 % des Gelenkbereichs.
                var start = new float[5];
                for (int i = 0; i < 5; i++)
                {
                    ChainJoint j = chain.Joints[i];
                    float mitte = 0.5f * (j.Lower + j.Upper), halb = 0.5f * (j.Upper - j.Lower);
                    start[i] = mitte + (float)(rng.NextDouble() * 2 - 1) * 0.6f * halb;
                }

                // Ziel: dieselbe Stellung mit genicktem und gerolltem
                // Handgelenk, dazu eine Gierung um die Senkrechte durch den
                // Werkzeugpunkt.
                var zielGelenke = (float[])start.Clone();
                zielGelenke[3] = chain.Joints[3].Clamp(start[3] + Zufall(rng, 0.25f));
                zielGelenke[4] = chain.Joints[4].Clamp(start[4] + Zufall(rng, 0.5f));
                Pose erreichbar = chain.Forward(zielGelenke, basis);

                float gier = Zufall(rng, 70f);
                var gewuenscht = new Pose(erreichbar.position,
                                          Quaternion.AngleAxis(gier, up) * erreichbar.rotation);

                FiveAxisIkResult r = ik.Solve(chain, s, basis, gewuenscht, start);
                string wo = $"Probe {probe}, Gierung {gier:F1}°";

                Assert.Less(r.PositionError, 0.001f,
                            $"{wo}: Punkt verfehlt um {r.PositionError * 1000f:F2} mm");
                Assert.Less(r.PitchRollErrorDegrees, 1f,
                            $"{wo}: Nicken/Rollen weichen um {r.PitchRollErrorDegrees:F2}° ab");

                // Die ganze Restdrehung, unabhaengig vom Loeser nachgerechnet.
                Vector3 rest = NumericIkSolver.RotationVector(
                    gewuenscht.rotation * Quaternion.Inverse(r.Reached.rotation));
                float winkel = rest.magnitude * Mathf.Rad2Deg;
                if (winkel > 5f)
                {
                    float abweichung = Mathf.Acos(Mathf.Clamp01(
                        Mathf.Abs(Vector3.Dot(rest.normalized, up)))) * Mathf.Rad2Deg;
                    Assert.Less(abweichung, 2f,
                                $"{wo}: Restdrehung {winkel:F1}° um eine Achse "
                                + $"{abweichung:F2}° neben der Senkrechten");
                    Assert.AreEqual(abweichung, r.ErrorAxisDeviationDegrees, 0.1f,
                                    $"{wo}: gemeldete Achsabweichung stimmt nicht");
                    mitGierung++;
                }
                geprueft++;
            }

            Assert.AreEqual(12, geprueft);
            Assert.Greater(mitGierung, 6, "zu wenige Proben mit deutlicher Gierung");
        }

        private static float Zufall(System.Random rng, float betrag)
            => (float)(rng.NextDouble() * 2 - 1) * betrag;
    }
}
