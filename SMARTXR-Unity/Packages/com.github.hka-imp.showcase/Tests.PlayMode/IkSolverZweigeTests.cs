using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Die acht Zweige am echten KR 10 aus dem Modell, so wie die
    /// Bahnplanung sie benutzt: Treffen sie die Zielpose wirklich, und
    /// bleibt der Roboter beim Pruefen stehen?
    ///
    /// Der heikle Teil ist die Umrechnung der Weltpose in den Rahmen der
    /// geschlossenen Loesung (Fuss der Kette, dann Base und Tool aus der
    /// Ableitung). Deshalb wird jeder Zweig mit der <b>Kette</b> vorwaerts
    /// gerechnet und gegen das Ziel gehalten, nicht mit OpwRobot.
    /// </summary>
    public class IkSolverZweigeTests
    {
        private const string Sechsachser = "kr10r1100sixx";
        private GameObject modell;

        [TearDown]
        public void Aufraeumen()
        {
            if (modell != null) Object.Destroy(modell);
        }

        [UnityTest]
        public IEnumerator ZweigeTreffenDasZielUndPruefenBewegtNichts()
        {
            GameObject vorbild = ShowcaseRobots.Template(Sechsachser);
            if (vorbild == null)
            {
                Assert.Ignore("KR 10 not included, nothing to measure.");
                yield break;
            }

            modell = Object.Instantiate(vorbild, new Vector3(3f, 0f, 2f), Quaternion.Euler(0f, 30f, 0f));
            // Der URDF-Importer haengt einen Controller an, der die alte
            // Input-Klasse liest; die Schau nimmt ihn ebenso ab.
            ShowcaseRobots.RemoveForeignControllers(modell);
            yield return null;

            List<IJointActuator> antriebe = RobotChainBuilder.FindActuators(modell.transform, JointBackend.Auto);
            Transform tcp = RobotChainBuilder.FindTcp(modell.transform, antriebe);
            Assert.IsTrue(RobotChainBuilder.TryBuild(antriebe, tcp, out RobotChainBuilder.Result kette, out string problem),
                          problem);

            var loeser = modell.AddComponent<IkSolver>();
            var achsen = new Component[antriebe.Count];
            for (int i = 0; i < achsen.Length; i++) achsen[i] = antriebe[i].Source;
            loeser.Axis = achsen;
            loeser.TCP = tcp;
            loeser.UseChainSolver = true;

            Assert.IsTrue(loeser.HasClosedForm, "KR 10 is OPW, the closed form must be derived.");

            var fuss = new Pose(kette.Base.position, kette.Base.rotation);
            // Aus den Grenzen der Kette selbst, denn deren Zaehlweise ist die,
            // in der SolveBranches antwortet. Das Handgelenk bewusst nicht
            // gestreckt, sonst sind A4 und A6 nicht einzeln bestimmt.
            var ziele = new[]
            {
                InDenGrenzen(kette.Chain, 0.55f, 0.40f, 0.60f, 0.45f, 0.30f, 0.60f),
                InDenGrenzen(kette.Chain, 0.35f, 0.55f, 0.45f, 0.60f, 0.75f, 0.40f),
            };

            // Antriebssollwerte vorher: Pruefen darf keinen davon anfassen.
            var vorher = Sollwerte(achsen);

            foreach (float[] qZiel in ziele)
            {
                Pose ziel = kette.Chain.Forward(qZiel, fuss);
                var zweige = new float[OpwBranches.Count][];
                int n = loeser.SolveBranches(ziel, zweige, qZiel);
                Assert.Greater(n, 0, "A pose made from a joint set must be reachable.");

                float naechster = float.PositiveInfinity;
                for (int b = 0; b < zweige.Length; b++)
                {
                    if (zweige[b] == null) continue;
                    Pose p = kette.Chain.Forward(zweige[b], fuss);
                    Assert.Less(Vector3.Distance(p.position, ziel.position), 0.002f,
                                $"branch {b + 1} misses the position");
                    Assert.Less(Quaternion.Angle(p.rotation, ziel.rotation), 0.5f,
                                $"branch {b + 1} misses the orientation");
                    naechster = Mathf.Min(naechster, OpwBranches.JointDistance(zweige[b], qZiel));
                }
                Assert.Less(naechster, 0.01f, "one branch must be the joint set the pose came from");

                Assert.IsTrue(loeser.CheckReachable(ziel));
            }

            // Eine kurze Gerade in der Naehe einer gueltigen Stellung bleibt
            // in deren Zweig; die Bahnplanung zeigt sie als "LIN possible".
            {
                float[] qA = ziele[0];
                var qB = (float[])qA.Clone();
                qB[0] += 0.08f; qB[1] += 0.05f; qB[2] -= 0.05f;
                Pose a = kette.Chain.Forward(qA, fuss), b = kette.Chain.Forward(qB, fuss);
                var zweigeA = new float[OpwBranches.Count][];
                loeser.SolveBranches(a, zweigeA, qA);
                int zweig = OpwBranches.Nearest(zweigeA, qA);
                var zweigeB = new float[OpwBranches.Count][];
                loeser.SolveBranches(b, zweigeB, qA);
                Assert.AreEqual(zweig, OpwBranches.Nearest(zweigeB, qB), "a small step keeps the branch");
                Assert.IsTrue(loeser.LinearStaysInBranch(a, b, zweig, zweigeA[zweig]),
                              "a short straight line stays in its branch");
            }

            Assert.IsFalse(loeser.CheckReachable(new Pose(modell.transform.position + Vector3.up * 10f,
                                                          Quaternion.identity)),
                           "10 m above the base is out of reach.");

            var nachher = Sollwerte(achsen);
            for (int i = 0; i < vorher.Length; i++)
                Assert.AreEqual(vorher[i], nachher[i], 1e-6f, $"checking moved the drive of axis {i + 1}");
        }

        private static float[] InDenGrenzen(SerialChain kette, params float[] anteil)
        {
            var q = new float[kette.Dof];
            for (int i = 0; i < q.Length; i++)
            {
                ChainJoint j = kette.Joints[i];
                float f = i < anteil.Length ? anteil[i] : 0.5f;
                q[i] = j.HasLimits ? Mathf.Lerp(j.Lower, j.Upper, f) : (f - 0.5f) * 2f;
            }
            return q;
        }

        private static float[] Sollwerte(Component[] achsen)
        {
            var w = new float[achsen.Length];
            for (int i = 0; i < achsen.Length; i++)
                w[i] = achsen[i] is ArticulationBody ab ? ab.xDrive.target : 0f;
            return w;
        }
    }
}
