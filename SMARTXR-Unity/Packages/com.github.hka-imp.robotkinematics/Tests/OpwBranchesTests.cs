using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Zweiglogik der Bahnplanung: Namen, Wahl des naechsten
    /// Zweigs, Einteilung einer Strecke in "LIN possible" und "PTP only",
    /// das Einpassen in die Gelenkgrenzen. Dazu, dass die Namen zu dem
    /// passen, was <see cref="OpwRobot.SolveAll"/> an die Plaetze schreibt.
    /// </summary>
    public class OpwBranchesTests
    {
        private static OpwParameters TestRobot()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f; p.a1 = 0.025f; p.b = 0f;
            p.c2 = 0.560f; p.a2 = -0.035f; p.c3 = 0.515f; p.c4 = 0.080f;
            return p;
        }

        private static float[][] Branches(params int[] reachable)
        {
            var b = new float[OpwBranches.Count][];
            foreach (int i in reachable) b[i] = new float[] { i * 0.1f, 0f, 0f, 0f, 0f, 0f };
            return b;
        }

        // --- Namen ---------------------------------------------------------

        [Test]
        public void Names_FollowSolverOrder()
        {
            Assert.AreEqual("shoulder front / elbow up / wrist not flipped", OpwBranches.Name(0));
            Assert.AreEqual("shoulder front / elbow up / wrist flipped", OpwBranches.Name(1));
            Assert.AreEqual("shoulder back / elbow up / wrist not flipped", OpwBranches.Name(2));
            Assert.AreEqual("shoulder front / elbow down / wrist not flipped", OpwBranches.Name(4));
            Assert.AreEqual("shoulder back / elbow down / wrist flipped", OpwBranches.Name(7));
            Assert.AreEqual("no branch", OpwBranches.Name(-1));
            Assert.AreEqual("no branch", OpwBranches.Name(8));
        }

        [Test]
        public void Names_AreDistinct()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < OpwBranches.Count; i++)
                Assert.IsTrue(seen.Add(OpwBranches.Name(i)), $"Name of branch {i} repeats");
        }

        [Test]
        public void Label_NamesBranchAndCount()
        {
            string label = OpwBranches.Label(2, 5);
            StringAssert.Contains("branch 3", label);
            StringAssert.Contains("shoulder back / elbow up / wrist not flipped", label);
            StringAssert.Contains("5 of 8 branches", label);
            StringAssert.Contains("not reachable", OpwBranches.Label(-1, 0));
        }

        /// <summary>
        /// Die Namen sind nur dann richtig, wenn der Loeser die Zweige
        /// wirklich so ablegt: Schulter hinten heisst A1 um 180 Grad
        /// gedreht, durchgeschlagen heisst A5 mit anderem Vorzeichen, und
        /// Ellbogen oben heisst, der Ellbogen liegt ueber der Geraden von
        /// der Schulter zum Handgelenk.
        /// </summary>
        [Test]
        public void Names_MatchSolverGeometry()
        {
            var robot = new OpwRobot(TestRobot());
            var pose = robot.Forward(new[] { 0.2f, 0.3f, 0.6f, 0.4f, -0.7f, 0.5f });
            var s = new IkSolution[8];
            Assert.AreEqual(8, robot.SolveAll(pose, s), "this pose is reached in all eight branches");

            for (int i = 0; i < 8; i++)
            {
                float[] q = s[i].Joints;
                float q1Front = s[0].Joints[0];
                float d1 = Mathf.Abs(Mathf.DeltaAngle(q[0] * Mathf.Rad2Deg, q1Front * Mathf.Rad2Deg));
                if (OpwBranches.ShoulderBack(i)) Assert.AreEqual(180f, d1, 0.5f, $"branch {i}: A1");
                else Assert.AreEqual(0f, d1, 0.5f, $"branch {i}: A1");

                // Partner im selben Arm, anderes Handgelenk.
                float[] partner = s[i ^ 1].Joints;
                Assert.AreEqual(-partner[4], q[4], 1e-3f, $"branch {i}: A5 against its partner");
                if (!OpwBranches.WristFlipped(i))
                    Assert.Greater(q[4], 0f, $"branch {i}: A5 positive when not flipped");
            }

            // Ellbogen: nur fuer die vorderen Zweige, dort zeigt die Armebene nach vorne.
            Assert.IsTrue(ElbowAboveLine(s[0].Joints), "branch 1 is elbow up");
            Assert.IsFalse(ElbowAboveLine(s[4].Joints), "branch 5 is elbow down");
        }

        /// <summary>Liegt der Ellbogen in der Armebene ueber der Geraden Schulter-Handgelenk?</summary>
        private static bool ElbowAboveLine(float[] q)
        {
            OpwParameters p = TestRobot();
            float k = Mathf.Sqrt(p.a2 * p.a2 + p.c3 * p.c3);
            float psi3 = Mathf.Atan2(p.a2, p.c3);
            var ellbogen = new Vector2(p.c2 * Mathf.Sin(q[1]), p.c2 * Mathf.Cos(q[1]));
            var hand = ellbogen + new Vector2(k * Mathf.Sin(q[1] + q[2] + psi3),
                                              k * Mathf.Cos(q[1] + q[2] + psi3));
            return hand.x * ellbogen.y - hand.y * ellbogen.x > 0f;
        }

        // --- Wahl ----------------------------------------------------------

        [Test]
        public void Nearest_IgnoresUnreachableAndPicksClosest()
        {
            var b = Branches(1, 4, 6);
            Assert.AreEqual(4, OpwBranches.Nearest(b, new[] { 0.42f, 0f, 0f, 0f, 0f, 0f }));
            Assert.AreEqual(1, OpwBranches.Nearest(b, new[] { -1f, 0f, 0f, 0f, 0f, 0f }));
            Assert.AreEqual(1, OpwBranches.Nearest(b, null), "without reference the first reachable");
            Assert.AreEqual(-1, OpwBranches.Nearest(Branches(), new float[6]));
        }

        [Test]
        public void SelectDefault_KeepsPreviousBranchWhenItExists()
        {
            var b = Branches(1, 4, 6);
            // Die Stellung liegt naeher an 1, aber der Vorgaenger war in 6.
            Assert.AreEqual(6, OpwBranches.SelectDefault(b, 6, new[] { 0.1f, 0f, 0f, 0f, 0f, 0f }));
        }

        [Test]
        public void SelectDefault_FallsBackToShortestJointPath()
        {
            var b = Branches(1, 4, 6);
            Assert.AreEqual(4, OpwBranches.SelectDefault(b, 2, new[] { 0.38f, 0f, 0f, 0f, 0f, 0f }));
            Assert.AreEqual(6, OpwBranches.SelectDefault(b, -1, new[] { 0.7f, 0f, 0f, 0f, 0f, 0f }),
                            "first point: closest to the current posture");
            Assert.AreEqual(-1, OpwBranches.SelectDefault(Branches(), 0, new float[6]));
        }

        [Test]
        public void JointDistance_CountsTheSlowestAxis()
        {
            var a = new float[] { 0f, 0f, 0f };
            Assert.Less(OpwBranches.JointDistance(a, new[] { 0.3f, 0.3f, 0.3f }),
                        OpwBranches.JointDistance(a, new[] { 0.6f, 0f, 0f }),
                        "three axes by 0.3 finish before one axis by 0.6");
            Assert.Greater(OpwBranches.JointDistance(new[] { -Mathf.PI + 0.05f }, new[] { Mathf.PI - 0.05f }),
                           6f, "no wrapping: the axis really travels that far");
        }

        [Test]
        public void NextReachable_CyclesThroughReachableOnly()
        {
            var b = Branches(1, 4, 6);
            Assert.AreEqual(4, OpwBranches.NextReachable(b, 1));
            Assert.AreEqual(6, OpwBranches.NextReachable(b, 4));
            Assert.AreEqual(1, OpwBranches.NextReachable(b, 6), "wraps around");
            Assert.AreEqual(1, OpwBranches.NextReachable(b, -1));
            Assert.AreEqual(4, OpwBranches.NextReachable(Branches(4), 4), "only one: stays");
            Assert.AreEqual(-1, OpwBranches.NextReachable(Branches(), 0));
            Assert.AreEqual(3, OpwBranches.CountReachable(b));
        }

        // --- Strecken -------------------------------------------------------

        [Test]
        public void Classify_SameBranchIsLinOnlyIfSamplesStay()
        {
            Assert.AreEqual(OpwBranches.Segment.LinPossible, OpwBranches.Classify(3, 3, true));
            Assert.AreEqual(OpwBranches.Segment.PtpOnly, OpwBranches.Classify(3, 3, false));
        }

        [Test]
        public void Classify_BranchChangeIsPtpOnly()
        {
            Assert.AreEqual(OpwBranches.Segment.PtpOnly, OpwBranches.Classify(0, 1, true));
            Assert.AreEqual(OpwBranches.Segment.PtpOnly, OpwBranches.Classify(2, 6, true));
        }

        [Test]
        public void Classify_MissingBranchIsUnknown()
        {
            Assert.AreEqual(OpwBranches.Segment.Unknown, OpwBranches.Classify(-1, 0, true));
            Assert.AreEqual(OpwBranches.Segment.Unknown, OpwBranches.Classify(0, -1, true));
            Assert.AreEqual("LIN possible", OpwBranches.Describe(OpwBranches.Segment.LinPossible));
            Assert.AreEqual("PTP only", OpwBranches.Describe(OpwBranches.Segment.PtpOnly));
        }

        // --- Grenzen --------------------------------------------------------

        [Test]
        public void FitToLimits_PicksTurnClosestToReference()
        {
            float grenze = 350f * Mathf.Deg2Rad;
            var lower = new[] { -grenze };
            var upper = new[] { grenze };

            var q = new[] { 3.0f };
            Assert.IsTrue(OpwBranches.FitToLimits(q, lower, upper, null, new[] { -3.0f }));
            Assert.AreEqual(3.0f - 2f * Mathf.PI, q[0], 1e-4f, "the short way round");

            q = new[] { 3.0f };
            Assert.IsTrue(OpwBranches.FitToLimits(q, lower, upper, null, new[] { 2.5f }));
            Assert.AreEqual(3.0f, q[0], 1e-4f);

            q = new[] { 3.0f };
            Assert.IsTrue(OpwBranches.FitToLimits(q, lower, upper, null, null));
            Assert.AreEqual(3.0f, q[0], 1e-4f, "without reference the turn as given");
        }

        [Test]
        public void FitToLimits_RejectsWhatFitsNowhere()
        {
            var q = new[] { 2.5f };
            Assert.IsFalse(OpwBranches.FitToLimits(q, new[] { -1f }, new[] { 1f }, null, null));

            // Schubgelenk: kein Versatz um Umdrehungen.
            q = new[] { 0.5f };
            Assert.IsFalse(OpwBranches.FitToLimits(q, new[] { -0.2f }, new[] { 0.2f },
                                                   new[] { false }, null));
            q = new[] { 0.1f };
            Assert.IsTrue(OpwBranches.FitToLimits(q, new[] { -0.2f }, new[] { 0.2f },
                                                  new[] { false }, null));
        }

        [Test]
        public void FitToLimits_UnlimitedJointStaysAndFollowsReference()
        {
            var q = new[] { 3.0f };
            Assert.IsTrue(OpwBranches.FitToLimits(q, new[] { 0f }, new[] { 0f }, null, new[] { -3.0f }));
            Assert.AreEqual(3.0f - 2f * Mathf.PI, q[0], 1e-4f);
        }
    }
}
