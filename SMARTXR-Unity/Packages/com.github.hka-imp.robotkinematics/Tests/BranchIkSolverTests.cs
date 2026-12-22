using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Zweigsuche auf der allgemeinen Kette.
    ///
    /// Der Pruefgedanke ist derselbe wie bei den uebrigen Kinematiktests: Ein
    /// OPW-Roboter laesst sich auch als allgemeine Kette beschreiben. Fuer
    /// ihn sind die acht Zweige geschlossen bekannt (<see cref="OpwRobot"/>),
    /// und die numerische Suche darf nichts finden, was dort nicht steht.
    /// Damit wird die Suche gegen einen unabhaengigen Rechenweg geprueft und
    /// nicht gegen sich selbst.
    /// </summary>
    public class BranchIkSolverTests
    {
        private static OpwParameters Kr10()
        {
            // Groessenordnung eines KR10 R900.
            var p = OpwParameters.Default;
            p.a1 = 0.025f; p.a2 = -0.035f; p.b = 0f;
            p.c1 = 0.4f; p.c2 = 0.56f; p.c3 = 0.515f; p.c4 = 0.08f;
            return p;
        }

        private static ChainJoint J(string name, Vector3 origin, Vector3 axis)
            => new ChainJoint
            {
                Name = name, Kind = JointKind.Revolute,
                OriginPosition = origin, OriginRotation = Quaternion.identity,
                Axis = axis, Lower = -Mathf.PI, Upper = Mathf.PI
            };

        private static SerialChain AsChain(OpwParameters p) => new SerialChain
        {
            Joints = new[]
            {
                J("A1", Vector3.zero,                 Vector3.forward),
                J("A2", new Vector3(p.a1, p.b, p.c1), Vector3.up),
                J("A3", new Vector3(0, 0, p.c2),      Vector3.up),
                J("A4", new Vector3(p.a2, 0, p.c3),   Vector3.forward),
                J("A5", Vector3.zero,                 Vector3.up),
                J("A6", Vector3.zero,                 Vector3.forward),
            },
            TcpPosition = new Vector3(0, 0, p.c4)
        };

        private static readonly float[] Reference = { 0.3f, -0.5f, 0.8f, 0.4f, 0.6f, -0.2f };

        private static BranchIkSolver Solver() => new BranchIkSolver
        {
            Solver = new NumericIkSolver { MaxIterations = 300, LocalRestarts = 6 }
        };

        // ------------------------------------------------------------

        [Test]
        public void FullFramesAgreeWithForward()
        {
            var chain = AsChain(Kr10());
            var basis = new Pose(new Vector3(1f, 0.5f, -2f), Quaternion.Euler(0f, 35f, 0f));
            var frames = new Pose[chain.Dof];

            Pose tcp = chain.Frames(Reference, basis, frames);
            Pose direct = chain.Forward(Reference, basis);

            Assert.Less(Vector3.Distance(tcp.position, direct.position), 1e-5f, "Werkzeugpose");

            // Der letzte Gelenkrahmen plus Werkzeugversatz muss die Werkzeugpose ergeben.
            Pose fromLast = SerialChain.Compose(frames[chain.Dof - 1], chain.TcpPosition, chain.TcpRotation);
            Assert.Less(Vector3.Distance(fromLast.position, tcp.position), 1e-5f, "letzter Rahmen");

            // Und der erste Rahmen darf die Basis nur um das erste Gelenk drehen.
            Assert.Less(Vector3.Distance(frames[0].position, basis.position), 1e-5f, "erster Rahmen");
        }

        [Test]
        public void FindsSeveralBranchesThatAllReachTheTarget()
        {
            var chain = AsChain(Kr10());
            Pose target = chain.Forward(Reference, Pose.identity);

            var branches = new List<float[]>();
            Solver().Solve(chain, Pose.identity, target, new float[6], branches);

            Assert.GreaterOrEqual(branches.Count, 3,
                "Ein Gelenkarm hat mehrere Stellungen zur selben Pose");

            foreach (var q in branches)
            {
                Pose reached = chain.Forward(q, Pose.identity);
                Assert.Less(Vector3.Distance(reached.position, target.position), 2e-3f,
                    "Zweig erreicht die Zielpose nicht");
                Assert.Less(Quaternion.Angle(reached.rotation, target.rotation), 1.5f,
                    "Zweig trifft die Ausrichtung nicht");
            }
        }

        [Test]
        public void BranchesAreDistinct()
        {
            var chain = AsChain(Kr10());
            Pose target = chain.Forward(Reference, Pose.identity);

            var branches = new List<float[]>();
            Solver().Solve(chain, Pose.identity, target, new float[6], branches);

            for (int a = 0; a < branches.Count; a++)
            for (int b = a + 1; b < branches.Count; b++)
            {
                float biggest = 0f;
                for (int i = 0; i < 6; i++)
                    biggest = Mathf.Max(biggest,
                        Mathf.Abs(Mathf.DeltaAngle(branches[a][i] * Mathf.Rad2Deg,
                                                   branches[b][i] * Mathf.Rad2Deg)));
                Assert.Greater(biggest, 2f, $"Zweige {a} und {b} sind dieselbe Stellung");
            }
        }

        [Test]
        public void FirstBranchStaysNearestToTheCurrentPose()
        {
            var chain = AsChain(Kr10());
            Pose target = chain.Forward(Reference, Pose.identity);

            var branches = new List<float[]>();
            Solver().Solve(chain, Pose.identity, target, Reference, branches);

            Assert.GreaterOrEqual(branches.Count, 1);
            for (int i = 0; i < 6; i++)
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(branches[0][i] * Mathf.Rad2Deg,
                                                       Reference[i] * Mathf.Rad2Deg)), 2f,
                    "Der erste Zweig soll der naheliegende sein, damit der Roboter nicht umschlaegt");
        }

        /// <summary>
        /// Die Gegenprobe: Jeder numerisch gefundene Zweig muss einer der acht
        /// geschlossen berechneten Loesungen entsprechen.
        /// </summary>
        [Test]
        public void EveryBranchMatchesAClosedFormSolution()
        {
            var p = Kr10();
            var chain = AsChain(p);
            var closed = new OpwRobot(p);

            Pose target = chain.Forward(Reference, Pose.identity);

            var branches = new List<float[]>();
            Solver().Solve(chain, Pose.identity, target, new float[6], branches);

            var solutions = new IkSolution[closed.SolutionCount];
            int valid = closed.SolveAll(target, solutions);
            Assert.Greater(valid, 0, "Die geschlossene Loesung findet nichts — Pose unerreichbar?");

            foreach (var q in branches)
            {
                bool matched = false;
                for (int s = 0; s < solutions.Length && !matched; s++)
                {
                    if (!solutions[s].Reachable) continue;

                    matched = true;
                    for (int i = 0; i < 6 && matched; i++)
                        matched = Mathf.Abs(Mathf.DeltaAngle(q[i] * Mathf.Rad2Deg,
                                                             solutions[s].Joints[i] * Mathf.Rad2Deg)) < 3f;
                }

                Assert.IsTrue(matched, "Numerischer Zweig steht in keiner geschlossenen Loesung: " +
                                       string.Join(", ", System.Array.ConvertAll(q,
                                           x => (x * Mathf.Rad2Deg).ToString("F1"))));
            }
        }
    }
}
