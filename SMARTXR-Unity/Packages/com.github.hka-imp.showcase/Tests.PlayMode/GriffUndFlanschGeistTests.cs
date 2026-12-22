using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using SmartXR.Kinematics.Visuals;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Griff und Flansch-Geist am echten KR 10: Liegen sie deckungsgleich,
    /// wenn der Roboter das Ziel erreicht?
    ///
    /// Befund aus der Brille vom 24.11.: Der Flansch soll dasselbe Bild
    /// tragen wie der Griff, *"damit man sieht, dass dieser auch die rotation
    /// matcht"*. Das gilt nur, wenn beide Bilder wirklich gleich gebaut sind
    /// und der Geist in jedem Bild am Flansch sitzt. Geprueft wird am
    /// gebauten Koerper (Balken, Finger), nicht an der Formel: Man sieht die
    /// Balken, nicht die Formel.
    ///
    /// Zwei Lagen: gleich nach ResetTargetToTcp, und nachdem der Arm im
    /// Werkzeugpunkt-Modus ein erreichbares, gedrehtes Ziel angefahren hat.
    /// </summary>
    public class GriffUndFlanschGeistTests
    {
        private const string Sechsachser = "kr10r1100sixx";

        /// <summary>Lageabweichung, ab der es zwei Bilder sind: 1 mm.</summary>
        private const float Abstand = 0.001f;

        /// <summary>Winkel je Achse, ab dem es zwei Bilder sind: 0,1 Grad.</summary>
        private const float Winkel = 0.1f;

        private readonly List<GameObject> muell = new List<GameObject>();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject go in muell)
                if (go != null) Object.Destroy(go);
            muell.Clear();
        }

        [UnityTest]
        public IEnumerator GriffUndGeistDeckenSichAmTcpUndNachErreichbarerIk()
        {
            GameObject vorbild = ShowcaseRobots.Template(Sechsachser);
            if (vorbild == null)
            {
                Assert.Ignore("KR 10 not included, nothing to measure.");
                yield break;
            }

            GameObject modell = Object.Instantiate(vorbild, new Vector3(60f, 0f, -60f), Quaternion.identity);
            muell.Add(modell);
            ShowcaseRobots.RemoveForeignControllers(modell);
            ShowcaseRobots.Anchor(modell);
            yield return null;

            var rc = modell.GetComponent<RobotController>();
            if (rc == null) rc = modell.AddComponent<RobotController>();
            if (!rc.IsReady) rc.Rebuild();
            Assert.IsTrue(rc.HasChain, rc.Problem);

            rc.ResetTargetToTcp();
            muell.Add(rc.TcpTarget.gameObject);
            PoseGlyph griff = rc.TargetGlyph;
            Assert.IsNotNull(griff, "ResetTargetToTcp builds the handle.");
            Assert.AreEqual(PoseGlyph.GlyphStyle.Solid, griff.Style);

            PoseGlyph geist = PoseGlyph.Create(null, PoseGlyph.GlyphStyle.Ghost,
                                               rc.TargetMarkerSize, rc.ApproachReal, name: "Testgeist");
            muell.Add(geist.gameObject);
            geist.Follow = rc.Tcp;
            Assert.IsTrue(PoseGlyph.IsFollowed(rc.Tcp), "The ghost registers as following the flange.");
            Assert.AreEqual(0, geist.GetComponentsInChildren<Collider>(true).Length, "A ghost has no collider.");

            yield return null;
            Vergleichen(griff, geist, rc, "after ResetTargetToTcp");

            // Ein erreichbares Ziel aus einer Gelenkstellung: alle Achsen ein
            // Stueck weiter, die Handachsen kraeftig, damit die Drehung zaehlt.
            float[] q = rc.GetChainJoints();
            float[] dq = { 0.4f, 0.15f, -0.2f, 0.6f, -0.5f, 0.8f };
            for (int i = 0; i < q.Length && i < dq.Length; i++) q[i] += dq[i];
            Pose ziel = rc.Chain.Forward(q, rc.BasePose);
            rc.TcpTarget.SetPositionAndRotation(ziel.position, ziel.rotation);
            rc.ControlMode = RobotController.Mode.Tcp;

            float ende = Time.time + 5f;
            while (Time.time < ende)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
                if (rc.LastIk.Converged
                    && Vector3.Distance(griff.transform.position, geist.transform.position) < Abstand * 0.5f
                    && Quaternion.Angle(griff.transform.rotation, geist.transform.rotation) < Winkel * 0.5f)
                    break;
            }
            Assert.IsTrue(rc.LastIk.Converged, "The pose comes from joint values, so it is reachable.");
            Vergleichen(griff, geist, rc, "after reachable IK");

            rc.ControlMode = RobotController.Mode.Joints;
        }

        private static void Vergleichen(PoseGlyph griff, PoseGlyph geist, RobotController rc, string wann)
        {
            var bericht = new StringBuilder();
            float d = Vector3.Distance(griff.transform.position, geist.transform.position);
            bericht.AppendLine($"{wann}: distance {d * 1000f:F3} mm");

            Matrix4x4 dreibein = RealFrame.TriadInUnity(new Pose(griff.transform.position, griff.transform.rotation));
            float schlimmster = 0f;
            for (int i = 0; i < 3; i++)
            {
                float zwischen = Vector3.Angle(griff.AxisInWorld(i), geist.AxisInWorld(i));
                float gegenFormel = Vector3.Angle(griff.AxisInWorld(i), ((Vector3)dreibein.GetColumn(i)).normalized);
                schlimmster = Mathf.Max(schlimmster, zwischen);
                bericht.AppendLine($"  axis {i}: handle/ghost {zwischen:F4} deg, handle/TriadInUnity {gegenFormel:F4} deg");
                Assert.Less(gegenFormel, Winkel, $"Handle axis {i} is the real axis of TriadInUnity.\n{bericht}");
            }
            float finger = Vector3.Angle(griff.FingerDirectionInWorld, geist.FingerDirectionInWorld);
            bericht.AppendLine($"  fingers handle/ghost {finger:F4} deg");

            Debug.Log("[GriffUndFlanschGeist] " + bericht);
            Assert.Less(d, Abstand, $"Handle and flange ghost coincide in position.\n{bericht}");
            Assert.Less(schlimmster, Winkel, $"Handle and flange ghost coincide on every axis.\n{bericht}");
            Assert.Less(finger, Winkel, $"Both grippers point the same way.\n{bericht}");

            // Die Finger zeigen in Anfahrrichtung, gelesen aus der Kette.
            Vector3 anfahrtWelt = griff.transform.rotation * RealFrame.DirectionToUnity(rc.ApproachReal);
            Assert.Less(Vector3.Angle(griff.FingerDirectionInWorld, anfahrtWelt), Winkel,
                        $"The fingers point along the approach axis {rc.ApproachReal}.\n{bericht}");
        }
    }
}
