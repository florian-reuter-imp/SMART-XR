using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Das Posenbild zeigt, was die Rahmen an Stand 13 zeigen: dieselben
    /// realen Achsen wie <see cref="RealFrame.TriadInUnity"/>, und einen
    /// Greifer, dessen Finger in Anfahrrichtung zeigen und dessen markierter
    /// Finger auf realem +y sitzt.
    ///
    /// Gemessen am gebauten Koerper, nicht an der Formel: Ein Balken, der
    /// falsch liegt, faellt nur so auf.
    /// </summary>
    public class PoseGlyphTests
    {
        private const float Winkel = 0.1f;
        private readonly List<GameObject> muell = new List<GameObject>();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject go in muell)
                if (go != null) Object.DestroyImmediate(go);
            muell.Clear();
        }

        private PoseGlyph Bauen(PoseGlyph.GlyphStyle stil, Pose pose, Vector3? anfahrt = null,
                                bool collider = false)
        {
            PoseGlyph g = PoseGlyph.Create(null, stil, 0.1f, anfahrt, collider);
            muell.Add(g.gameObject);
            g.transform.SetPositionAndRotation(pose.position, pose.rotation);
            return g;
        }

        private static readonly Pose[] Posen =
        {
            new Pose(Vector3.zero, Quaternion.identity),
            new Pose(new Vector3(1f, 2f, 3f), Quaternion.Euler(30f, 70f, -20f)),
            new Pose(new Vector3(-0.4f, 1.1f, 0.2f), Quaternion.Euler(-120f, 15f, 160f)),
        };

        [Test]
        public void GriffHatDieRealenAchsenVonTriadInUnity()
        {
            foreach (PoseGlyph.GlyphStyle stil in new[] { PoseGlyph.GlyphStyle.Solid, PoseGlyph.GlyphStyle.Ghost })
            foreach (Pose p in Posen)
            {
                PoseGlyph g = Bauen(stil, p);
                Matrix4x4 m = RealFrame.TriadInUnity(p);
                for (int i = 0; i < 3; i++)
                {
                    float w = Vector3.Angle(g.AxisInWorld(i), ((Vector3)m.GetColumn(i)).normalized);
                    Assert.Less(w, Winkel, $"{stil}, pose {p.rotation.eulerAngles}: axis {i} off by {w:F3} deg");
                }
            }
        }

        [Test]
        public void FingerZeigenEntlangRealemZUndMarkeAufPlusY()
        {
            foreach (Pose p in Posen)
            {
                PoseGlyph g = Bauen(PoseGlyph.GlyphStyle.Solid, p);
                Matrix4x4 m = RealFrame.TriadInUnity(p);
                Vector3 z = ((Vector3)m.GetColumn(2)).normalized;
                Vector3 y = ((Vector3)m.GetColumn(1)).normalized;
                Assert.Less(Vector3.Angle(g.FingerDirectionInWorld, z), Winkel, "Fingers along real +z.");
                Assert.Less(Vector3.Angle(g.MarkedSideInWorld, y), Winkel, "Marked finger on real +y.");
            }
        }

        [Test]
        public void AndereAnfahrtDrehtNurDenGreifer()
        {
            // Wie am Flansch des KR 10: Anfahrt reales +x.
            Pose p = Posen[1];
            PoseGlyph g = Bauen(PoseGlyph.GlyphStyle.Solid, p, new Vector3(1f, 0f, 0f));
            Matrix4x4 m = RealFrame.TriadInUnity(p);
            Assert.Less(Vector3.Angle(g.FingerDirectionInWorld, ((Vector3)m.GetColumn(0)).normalized), Winkel);
            Assert.Less(Vector3.Angle(g.MarkedSideInWorld, ((Vector3)m.GetColumn(1)).normalized), Winkel);
            for (int i = 0; i < 3; i++)
                Assert.Less(Vector3.Angle(g.AxisInWorld(i), ((Vector3)m.GetColumn(i)).normalized), Winkel);

            // Nachtraeglich umgestellt wie nach dem Erkennen der Kette.
            g.SetApproach(new Vector3(0f, 0f, 1f));
            Assert.Less(Vector3.Angle(g.FingerDirectionInWorld, ((Vector3)m.GetColumn(2)).normalized), Winkel);
        }

        [Test]
        public void ColliderNurAnDerKugelDesGreifbarenGriffs()
        {
            Pose p = Posen[0];
            Assert.AreEqual(0, Bauen(PoseGlyph.GlyphStyle.Ghost, p).GetComponentsInChildren<Collider>(true).Length);
            Assert.AreEqual(0, Bauen(PoseGlyph.GlyphStyle.Solid, p).GetComponentsInChildren<Collider>(true).Length);

            PoseGlyph griff = Bauen(PoseGlyph.GlyphStyle.Solid, p, collider: true);
            Collider[] c = griff.GetComponentsInChildren<Collider>(true);
            Assert.AreEqual(1, c.Length);
            Assert.AreEqual(PoseGlyph.BallName, c[0].gameObject.name);
            Assert.IsNotNull(griff.Ball);

            Assert.IsNull(Bauen(PoseGlyph.GlyphStyle.Ghost, p).Ball, "A ghost has no ball.");
        }

        [Test]
        public void AnfahrtVomHandgelenkZumWerkzeug()
        {
            // Werkzeug mit Unity-Drehung r, Handgelenk 8 cm hinter ihm entlang realem z.
            Quaternion r = Quaternion.Euler(10f, 50f, 30f);
            var werkzeug = new Pose(new Vector3(0.5f, 1f, 0.2f), r);
            Vector3 hinten = r * RealFrame.ZInUnity * -0.08f;
            Assert.AreEqual(new Vector3(0f, 0f, 1f), PoseGlyph.ApproachFrom(werkzeug, werkzeug.position + hinten));

            // Entlang realem x, wie beim Flansch des KR 10.
            hinten = r * RealFrame.XInUnity * -0.08f;
            Assert.AreEqual(new Vector3(1f, 0f, 0f), PoseGlyph.ApproachFrom(werkzeug, werkzeug.position + hinten));

            // Zu nah: die Vorgabe.
            Assert.AreEqual(PoseGlyph.DefaultApproach, PoseGlyph.ApproachFrom(werkzeug, werkzeug.position));
        }
    }
}
