using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Workspace.Tests
{
    /// <summary>
    /// Prueft die Schalen: gleiche aeussere Grenze wie
    /// ReachabilityEnvelope.Sample, Volumen gegen die Kugel, Schnitt und
    /// Schnittkante.
    /// </summary>
    public class WorkspaceShellsTests
    {
        private static readonly OpwParameters Masse = new OpwParameters
        {
            a1 = 0.025f, a2 = -0.035f, b = 0f,
            c1 = 0.4f, c2 = 0.56f, c3 = 0.515f, c4 = 0.08f
        };

        private static EnvelopeSettings Einstellungen(int m, int p)
        {
            EnvelopeSettings e = EnvelopeSettings.Default;
            e.Meridians = m;
            e.Parallels = p;
            e.CoarseSteps = 10;
            e.Refinements = 5;
            e.MaxRadius = 1.7f;
            return e;
        }

        /// <summary>Laesst die Koroutine ohne Bilder bis zum Ende laufen.</summary>
        private static WorkspaceShells Rechnen(IRobotKinematics k, EnvelopeSettings e, int m, int p,
                                               System.Func<Vector3, Vector3, EnvelopeSettings, float> innen,
                                               double budgetMs = 1e9, Vector3? mitte = null)
        {
            WorkspaceShells ergebnis = null;
            string fehler = null;
            IEnumerator lauf = WorkspaceShells.Compute(k, e, m, p, mitte, innen, budgetMs, null,
                (s, f) => { ergebnis = s; fehler = f; });
            int schritte = 0;
            while (lauf.MoveNext()) Assert.Less(++schritte, 100000);
            Assert.IsNull(fehler, fehler);
            return ergebnis;
        }

        [Test]
        public void DieAeussereGrenzeIstDieVonSample()
        {
            // Die Schalen suchen je Richtung einzeln, Sample in einem Rutsch.
            // Beides muss dieselben Weiten liefern, sonst gaebe es zwei Huellen.
            const int m = 8, p = 4;
            var k = new OpwRobot(Masse);
            EnvelopeSettings e = Einstellungen(m, p);

            EnvelopeSample[] proben = ReachabilityEnvelope.Sample(k, e);
            WorkspaceShells s = Rechnen(k, e, m, p, null);

            for (int i = 0; i < proben.Length; i++)
            {
                float erwartet = proben[i].Found ? proben[i].Radius : 0f;
                Assert.AreEqual(erwartet, s.Outer[i], 1e-6f, $"Richtung {i}");
            }
        }

        [Test]
        public void EinKleinesBudgetVerteiltDieRechnungUndAendertNichts()
        {
            const int m = 8, p = 4;
            var k = new OpwRobot(Masse);
            EnvelopeSettings e = Einstellungen(m, p);

            WorkspaceShells amStueck = Rechnen(k, e, m, p, null);
            WorkspaceShells verteilt = Rechnen(k, e, m, p, null, budgetMs: 0.0);

            Assert.Greater(verteilt.Frames, 1);
            CollectionAssert.AreEqual(amStueck.Outer, verteilt.Outer);
        }

        [Test]
        public void DieInnereGrenzeKommtVomAufruferUndGehtVonDerMitteAus()
        {
            const int m = 8, p = 4;
            var k = new OpwRobot(Masse);
            var mitte = new Vector3(0f, 0f, 0.4f);
            Vector3 gesehen = Vector3.one * 99f;
            WorkspaceShells s = Rechnen(k, Einstellungen(m, p), m, p,
                (c, d, e) => { gesehen = c; return 0.2f; }, mitte: mitte);

            Assert.AreEqual(mitte, gesehen, "Die Mitte muss beim Aufrufer ankommen.");
            Assert.AreEqual(mitte, s.InnerCenter);
            Assert.AreEqual(m * p, s.InnerCount);

            // Ohne Mitte keine Innenschale, auch wenn eine Funktion da ist.
            WorkspaceShells ohne = Rechnen(k, Einstellungen(m, p), m, p, (c, d, e) => 0.2f);
            Assert.AreEqual(0, ohne.InnerCount);
        }

        /// <summary>Erreichbar genau zwischen zwei Kugeln um den Ursprung.</summary>
        private sealed class Schale : IRobotKinematics
        {
            public float Innen = 0.3f, Aussen = 0.8f;
            public string TypeName => "Kugelschale (Pruefmodell)";
            public int JointCount => 6;
            public int SolutionCount => 1;
            public Pose Forward(float[] joints) => Pose.identity;

            public int SolveAll(Pose target, IkSolution[] results)
            {
                float r = target.position.magnitude;
                results[0] = r >= Innen && r <= Aussen
                    ? new IkSolution { Reachable = true, Joints = new float[JointCount] }
                    : IkSolution.Unreachable(JointCount, "ausserhalb");
                return 1;
            }
        }

        [Test]
        public void DieInnenschaleVonAussenSitztAufDenStrahlenDesUrsprungs()
        {
            // Der geschickte Arbeitsraum: kein Hohlraum mit Mitte, also sucht
            // die Innenschale je Strahl von der aeusseren Grenze nach innen.
            // Mitte und Funktion des Aufrufers werden dabei nicht gelesen.
            const int m = 8, p = 4;
            var k = new Schale();
            EnvelopeSettings e = Einstellungen(m, p);
            e.CoarseSteps = 20;
            e.Refinements = 12;
            e.Kind = ReachabilityKind.Dexterous;

            WorkspaceShells s = null;
            bool gerufen = false;
            IEnumerator lauf = WorkspaceShells.Compute(k, e, m, p, new Vector3(0f, 9f, 0f),
                (c, d, x) => { gerufen = true; return 0.5f; }, 1e9, null,
                (ergebnis, fehler) => { s = ergebnis; Assert.IsNull(fehler, fehler); },
                innerFromOuter: true);
            while (lauf.MoveNext()) { }

            Assert.IsNotNull(s);
            Assert.IsFalse(gerufen, "Von aussen braucht keine Funktion des Aufrufers.");
            Assert.IsTrue(s.InnerFromOuter);
            Assert.AreEqual(Vector3.zero, s.InnerCenter);
            Assert.AreEqual(m * p, s.InnerCount);
            for (int i = 0; i < s.Inner.Length; i++)
            {
                Assert.AreEqual(0.8f, s.Outer[i], 2e-3f, $"aussen, Richtung {i}");
                Assert.AreEqual(0.3f, s.Inner[i], 2e-3f, $"innen, Richtung {i}");
            }

            // Das Volumen zaehlt nur noch die Schale, nicht den Kern.
            float exakt = 4f / 3f * Mathf.PI * (0.8f * 0.8f * 0.8f - 0.3f * 0.3f * 0.3f);
            Assert.AreEqual(exakt, s.Volume(), exakt * 0.02f);
        }

        [Test]
        public void DasVolumenEinerKugelschaleStimmt()
        {
            const int m = 32, p = 16;
            var aussen = new float[m * p];
            var innen = new float[m * p];
            for (int i = 0; i < aussen.Length; i++) { aussen[i] = 1f; innen[i] = 0.5f; }

            // Der Hohlraum darf woanders sitzen: Das Volumen ist Aussen minus
            // Hohlraum, beide um ihren eigenen Mittelpunkt.
            WorkspaceShells s = WorkspaceShells.FromRadii(m, p, aussen, innen,
                ReachabilityKind.Reachable, new Vector3(0f, 0.3f, 0f));
            float exakt = 4f / 3f * Mathf.PI * (1f - 0.125f);

            // Die Zellen teilen die Kugel genau auf: bei gleicher Weite exakt.
            Assert.AreEqual(exakt, s.Volume(), 1e-4f);
        }

        [Test]
        public void DieInnenschaleSitztUmIhreMitte()
        {
            const int m = 8, p = 4;
            var r = new float[m * p];
            for (int i = 0; i < r.Length; i++) r[i] = 0.2f;
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(m, p);
            var mitte = new Vector3(0f, 0.4f, 0f);

            Mesh netz = WorkspaceHullMesh.BuildShell(dirs, r, m, p, true, true, false, null, mitte);
            foreach (Vector3 v in netz.vertices)
                Assert.AreEqual(0.2f, (v - mitte).magnitude, 1e-4f);
        }

        [Test]
        public void DerSchnittBehaeltDieHaelfteHinterDerEbene()
        {
            const int m = 16, p = 6;
            var r = new float[m * p];
            for (int i = 0; i < r.Length; i++) r[i] = 1f;
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(m, p);

            Mesh ganz = WorkspaceHullMesh.BuildShell(dirs, r, m, p, true, false, false);
            Mesh halb = WorkspaceHullMesh.BuildShell(dirs, r, m, p, true, false, true);

            Assert.AreEqual(ganz.triangles.Length / 2, halb.triangles.Length);

            Vector3[] v = halb.vertices;
            foreach (int index in halb.triangles)
                Assert.GreaterOrEqual(v[index].z, -1e-5f, "Kein Punkt vor der Schnittebene.");
        }

        [Test]
        public void DieSchnittkanteLiegtInDerEbeneUndIstGeschlossen()
        {
            const int m = 16, p = 6;
            var r = new float[m * p];
            for (int i = 0; i < r.Length; i++) r[i] = 1f;
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(m, p);

            List<Vector3[]> zuege = WorkspaceHullMesh.SectionPolylines(dirs, r, m, p, true, false);

            Assert.AreEqual(1, zuege.Count, "Ohne Luecke ein einziger Zug.");
            Vector3[] zug = zuege[0];
            Assert.AreEqual(2 * p + 3, zug.Length);
            Assert.AreEqual(zug[0], zug[zug.Length - 1], "Geschlossen ueber den oberen Pol.");
            foreach (Vector3 q in zug) Assert.AreEqual(0f, q.z, 1e-5f);
        }

        [Test]
        public void EineInnenschaleBekommtDeckelNurBeiVollerRandzeile()
        {
            const int m = 8, p = 4;
            var r = new float[m * p];
            for (int i = 0; i < r.Length; i++) r[i] = 0.3f;
            r[0] = 0f; // eine Luecke in der oberen Randzeile
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(m, p);

            Mesh innen = WorkspaceHullMesh.BuildShell(dirs, r, m, p, true, true, false);

            // Nur der untere Pol kommt hinzu.
            Assert.AreEqual(m * p + 1, innen.vertexCount);
        }
    }
}
