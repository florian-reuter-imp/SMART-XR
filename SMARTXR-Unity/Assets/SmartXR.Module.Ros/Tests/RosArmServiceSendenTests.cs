using NUnit.Framework;
using RosMessageTypes.Sensor;
using SmartXR.Blocks;
using UnityEngine;

namespace SmartXR.Ros.Tests
{
    /// <summary>
    /// Senden nur mit Besitz: Nicht-Besitzer senden nichts und bekommen einen
    /// Grund, der Besitzer sendet, ohne Besitzer nur auf einem freien Arm.
    /// </summary>
    public class RosArmServiceSendenTests
    {
        private GameObject traeger;
        private FakeLink link;
        private RosArmService dienst;
        private float jetzt;

        [SetUp]
        public void Aufbauen()
        {
            ResourceArbiter.Reset();
            jetzt = 10f;
            ResourceArbiter.Clock = () => jetzt;
            traeger = new GameObject("Dienst");
            link = new FakeLink();
            dienst = RosArmService.Create(traeger, link, "127.0.0.1:10000", "");
            dienst.Clock = () => jetzt;
        }

        [TearDown]
        public void Abbauen()
        {
            Object.DestroyImmediate(traeger);
            ResourceArbiter.Reset();
        }

        /// <summary>Anspruch stellen und die Uebergabe mit frischen Gelenkwerten abschliessen.</summary>
        private Claim Gib(IResourceOwner o, RosArmService d = null, FakeLink l = null)
        {
            d = d ?? dienst;
            l = l ?? link;
            Claim c = ResourceArbiter.Request(o, d.Key);
            jetzt += 0.1f;
            l.Deliver(d.T("/joint_states"), new JointStateMsg { name = new string[0], position = new double[0] });
            return c;
        }

        [Test]
        public void BesitzerSendet()
        {
            var a = new NamedOwner("Path planning");
            Assert.IsTrue(Gib(a).IsGranted);
            Assert.IsTrue(dienst.SendStartPlanning(a));
            Assert.IsTrue(dienst.SendBtCommand(a, "start"));
            CollectionAssert.AreEqual(new[] { "/unity_start_planning=true", "/smartxr/bt_command=start" },
                                      link.SentLines());
        }

        [Test]
        public void NichtBesitzerSendetNichtsUndErfaehrtWarum()
        {
            var a = new NamedOwner("Behavior trees");
            var b = new NamedOwner("ROS interface");
            Gib(a);
            string gemeldet = null;
            dienst.Rejected += g => gemeldet = g;

            Assert.IsFalse(dienst.SendExecute(b));
            Assert.IsEmpty(link.Sent);
            StringAssert.Contains("in use by Behavior trees", dienst.LastRejection);
            Assert.AreEqual(dienst.LastRejection, gemeldet);
            Assert.AreEqual("ROS arm in use by Behavior trees.", dienst.BusyText(b));
            Assert.AreEqual("", dienst.BusyText(a));
        }

        [Test]
        public void OhneAnspruchSendetAuchDerBesitzerNicht()
        {
            var a = new NamedOwner("A");
            Assert.IsFalse(dienst.SendJointGoal(a, new JointStateMsg()));
            Assert.IsEmpty(link.Sent);
        }

        [Test]
        public void WaehrendDerUebergabeSendetNiemand()
        {
            var a = new NamedOwner("A");
            Claim c = ResourceArbiter.Request(a, dienst.Key);
            Assert.AreEqual(ClaimState.Pending, c.State);
            Assert.IsFalse(dienst.SendStartPlanning(a));
            Assert.IsFalse(dienst.SendStartPlanning(null));
            StringAssert.Contains("Taking over", dienst.BusyText(a));
        }

        [Test]
        public void OhneBesitzerNurAufFreiemArm()
        {
            Assert.IsTrue(dienst.SendStartPlanning(null), "Free arm: the plain components keep working.");
            var a = new NamedOwner("A");
            Claim c = Gib(a);
            Assert.IsFalse(dienst.SendStartPlanning(null));
            c.Release();
            Assert.IsTrue(dienst.SendStartPlanning(null));
        }

        [Test]
        public void EntzogenerBesitzerSendetSofortNichtMehr()
        {
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");
            Gib(a);
            Gib(b);
            Assert.IsFalse(dienst.SendBtTree(a, "<root/>"));
            Assert.IsTrue(dienst.SendBtTree(b, "<root/>"));
        }

        [Test]
        public void SignaleBrauchenKeinenBesitz()
        {
            Gib(new NamedOwner("A"));
            dienst.SendSignal("part_at_pick", true);
            CollectionAssert.AreEqual(new[] { "/smartxr/signal/part_at_pick=true" }, link.SentLines());
        }

        [Test]
        public void NamensraumGiltAuchBeimSenden()
        {
            var l = new FakeLink();
            var go = new GameObject("b");
            try
            {
                RosArmService d = RosArmService.Create(go, l, "127.0.0.1:10000", "/so101_b");
                d.Clock = () => jetzt;
                var a = new NamedOwner("A");
                Assert.IsTrue(Gib(a, d, l).IsGranted);
                d.SendWaypoints(a, new RosMessageTypes.Geometry.PoseArrayMsg());
                CollectionAssert.AreEqual(new[] { "/so101_b/unity_waypoints" }, l.SentLines());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
