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
    /// Die Bahn am echten KR 10: Faehrt Punkt-zu-Punkt mit gefuehrter
    /// Geschwindigkeit, und startet sie auch, wenn der Controller vorher im
    /// Werkzeugpunkt-Modus stand?
    ///
    /// Zwei Befunde aus dem Windows-Player am 23.11.:
    ///
    /// 1. *"PTP ist viel zu schnell, LIN hat eine geregelte
    ///    Geschwindigkeit."* Punkt-zu-Punkt gab das Endziel auf einmal an
    ///    die Antriebe, und die steifen Articulation Bodies waren nach ein
    ///    paar Bildern dort.
    /// 2. *"Nach dem Ziehen am Rahmen startet die Bahn nicht."* Der Griff
    ///    hatte den Controller in den Werkzeugpunkt-Modus geschaltet, und
    ///    der holte den Arm in jedem LateUpdate zurueck auf sein Ziel.
    /// </summary>
    public class BahnFuehrtPtpTests
    {
        private const string Sechsachser = "kr10r1100sixx";
        private readonly List<GameObject> muell = new List<GameObject>();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject go in muell)
                if (go != null) Object.Destroy(go);
            muell.Clear();
        }

        [UnityTest]
        public IEnumerator PtpFaehrtGefuehrtUndUebernimmtDenArmVomController()
        {
            GameObject vorbild = ShowcaseRobots.Template(Sechsachser);
            if (vorbild == null)
            {
                Assert.Ignore("KR 10 not included, nothing to measure.");
                yield break;
            }

            // Weit ab von allem, was andere Tests stehen lassen koennten: Ein
            // Stoss gegen fremde Koerper haelt den Arm sonst vor dem Ziel auf.
            GameObject modell = Object.Instantiate(vorbild, new Vector3(-60f, 0f, 60f), Quaternion.identity);
            muell.Add(modell);
            ShowcaseRobots.RemoveForeignControllers(modell);
            ShowcaseRobots.Anchor(modell);
            yield return null;

            var rc = modell.GetComponent<RobotController>();
            if (rc == null) rc = modell.AddComponent<RobotController>();
            if (!rc.IsReady) rc.Rebuild();
            Assert.IsTrue(rc.HasChain, rc.Problem);
            if (rc.TcpTarget != null) muell.Add(rc.TcpTarget.gameObject);

            var loeser = modell.AddComponent<IkSolver>();
            var achsen = new Component[rc.Joints.Count];
            for (int i = 0; i < achsen.Length; i++) achsen[i] = rc.Joints[i].Source;
            loeser.Axis = achsen;
            loeser.TCP = rc.Tcp;
            loeser.UseChainSolver = true;
            Assert.IsTrue(loeser.HasClosedForm, "KR 10 is OPW.");

            // Ein Ziel aus einer Gelenkstellung, also sicher erreichbar: Achse
            // 1 um 60 Grad weiter, die anderen um ein wenig.
            float[] jetzt = loeser.CurrentJoints();
            var qZiel = (float[])jetzt.Clone();
            qZiel[0] += 60f * Mathf.Deg2Rad;
            qZiel[1] += 0.15f;
            qZiel[2] -= 0.15f;
            Pose basis = rc.BasePose;
            Pose zielPose = rc.Chain.Forward(qZiel, basis);

            var zielGo = new GameObject("PTP-Ziel");
            muell.Add(zielGo);
            zielGo.transform.SetPositionAndRotation(zielPose.position, zielPose.rotation);
            var ziel = zielGo.AddComponent<IkTarget>();
            ziel.RobotIK = loeser;
            ziel.InterpolationToTarget = IkTarget.InterpolationMode.PointToPoint;

            var zweige = new float[OpwBranches.Count][];
            Assert.Greater(loeser.SolveBranches(zielPose, zweige, qZiel), 0);
            ziel.Branch = OpwBranches.Nearest(zweige, qZiel);

            var bahn = modell.AddComponent<IkPath>();
            bahn.RobotIK = loeser;
            bahn.Path.Add(ziel);
            bahn.PtpJointSpeed = 45f;

            // So stand es nach dem Ziehen am Griff.
            rc.SetMode(RobotController.Mode.Tcp);
            yield return null;

            bahn.startPath();
            Assert.AreEqual(RobotController.Mode.Joints, rc.ControlMode, "The path takes over the arm.");
            Assert.IsTrue(bahn.PtpActive, "Point-to-point runs guided on a chain.");
            float geplant = bahn.PtpPlannedDuration;
            Assert.GreaterOrEqual(geplant, 1.2f, "60 degrees at 45 degrees per second take over a second.");

            float start = Time.time;
            while (!bahn.PathIsFinished && Time.time - start < geplant + 8f)
                yield return null;
            float gebraucht = Time.time - start;

            float[] ende = loeser.CurrentJoints();
            var gelenke = new System.Text.StringBuilder();
            for (int i = 0; i < ende.Length; i++)
                gelenke.Append($" A{i + 1} {ende[i] * Mathf.Rad2Deg:F1}/{zweige[ziel.Branch][i] * Mathf.Rad2Deg:F1}");
            Assert.IsTrue(bahn.PathIsFinished && !bahn.PathIsActive,
                          "The path reaches its target. Off by "
                          + $"{Vector3.Distance(loeser.GetTCPPosGlobal(), zielPose.position) * 1000f:F1} mm, "
                          + $"{Quaternion.Angle(loeser.GetTCPRotGlobal(), zielPose.rotation):F1} deg; joints now/goal:"
                          + gelenke);
            Assert.GreaterOrEqual(gebraucht, geplant * 0.9f,
                                  $"PTP must not be faster than planned ({gebraucht:F2} s of {geplant:F2} s).");
            Assert.Less(Vector3.Distance(loeser.GetTCPPosGlobal(), zielPose.position), bahn.PositionTolerance * 2f,
                        "The tool point is at the target.");
        }
    }
}
