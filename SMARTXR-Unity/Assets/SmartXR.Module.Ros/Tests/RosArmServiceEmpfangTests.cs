using System.Collections.Generic;
using NUnit.Framework;
using RosMessageTypes.Sensor;
using RosMessageTypes.Std;
using RosMessageTypes.Trajectory;
using SmartXR.Blocks;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;

namespace SmartXR.Ros.Tests
{
    /// <summary>
    /// Die Empfangsseite des Dienstes: ein Abonnement je Thema, verteilt an
    /// beliebig viele Zuhoerer, Abmelden eines Zuhoerers laesst die anderen dran.
    /// </summary>
    public class RosArmServiceEmpfangTests
    {
        private GameObject traeger;
        private FakeLink link;
        private RosArmService dienst;
        private float jetzt;

        [SetUp]
        public void Aufbauen()
        {
            ResourceArbiter.Reset();
            traeger = new GameObject("Dienst");
            link = new FakeLink();
            dienst = RosArmService.Create(traeger, link, "127.0.0.1:10000", "");
            jetzt = 10f;
            dienst.Clock = () => jetzt;
        }

        [TearDown]
        public void Abbauen()
        {
            Object.DestroyImmediate(traeger);
            ResourceArbiter.Reset();
        }

        private static JointStateMsg Gelenke(double q1)
            => new JointStateMsg { name = new[] { "1" }, position = new[] { q1 } };

        [Test]
        public void JeThemaGenauEinAbonnement()
        {
            Assert.AreEqual(1, link.SubscriptionCount("/joint_states"));
            Assert.AreEqual(1, link.SubscriptionCount("/smartxr/motion_done"));
            Assert.AreEqual(1, link.SubscriptionCount("/unity_planned_trajectory"));
            Assert.AreEqual(1, link.SubscriptionCount("/smartxr/bt_status"));
        }

        [Test]
        public void ZweiZuhoererBekommenDieselbeNachricht()
        {
            var a = new List<double>();
            var b = new List<double>();
            dienst.JointStateReceived += m => a.Add(m.position[0]);
            dienst.JointStateReceived += m => b.Add(m.position[0]);
            link.Deliver("/joint_states", Gelenke(0.5));
            CollectionAssert.AreEqual(new[] { 0.5 }, a);
            CollectionAssert.AreEqual(new[] { 0.5 }, b);
            Assert.AreEqual(10f, dienst.LastJointStateTime);
        }

        [Test]
        public void AbmeldenEinesZuhoerersLaesstDenAnderenDran()
        {
            var a = new List<double>();
            var b = new List<double>();
            System.Action<JointStateMsg> ha = m => a.Add(m.position[0]);
            dienst.JointStateReceived += ha;
            dienst.JointStateReceived += m => b.Add(m.position[0]);
            link.Deliver("/joint_states", Gelenke(1));
            dienst.JointStateReceived -= ha;
            link.Deliver("/joint_states", Gelenke(2));
            CollectionAssert.AreEqual(new[] { 1.0 }, a);
            CollectionAssert.AreEqual(new[] { 1.0, 2.0 }, b);
            Assert.AreEqual(1, link.SubscriptionCount("/joint_states"), "Nothing was unsubscribed from ROS.");
        }

        [Test]
        public void QuittungBahnUndStatusWerdenGemerkt()
        {
            link.Deliver("/smartxr/motion_done", new BoolMsg(true));
            link.Deliver("/unity_planned_trajectory", new JointTrajectoryMsg
            {
                points = new[] { new JointTrajectoryPointMsg() }
            });
            link.Deliver("/smartxr/bt_status", new StringMsg("{\"state\":\"idle\",\"tick\":3,\"nodes\":[]}"));
            Assert.AreEqual(1, dienst.MotionDoneCount);
            Assert.IsTrue(dienst.LastMotionDone);
            Assert.NotNull(dienst.LatestTrajectory);
            Assert.AreEqual("idle", dienst.LastBtState);
            dienst.ClearTrajectory();
            Assert.IsNull(dienst.LatestTrajectory);
        }

        [Test]
        public void NamensraumGiltFuerAlleThemen()
        {
            var l = new FakeLink();
            var go = new GameObject("Dienst b");
            try
            {
                RosArmService d = RosArmService.Create(go, l, "127.0.0.1:10000", "so101_b");
                Assert.AreEqual(1, l.SubscriptionCount("/so101_b/joint_states"));
                Assert.AreEqual(ResourceKey.RosArm("127.0.0.1:10000", "/so101_b"), d.Key);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ForFindetDenselbenDienstJeNamensraum()
        {
            var go = new GameObject("Verbindung");
            try
            {
                ROSConnection c = go.AddComponent<ROSConnection>();
                RosArmService a = RosArmService.For(c, "");
                RosArmService b = RosArmService.For(c, "");
                RosArmService n = RosArmService.For(c, "/b");
                Assert.AreSame(a, b);
                Assert.AreNotSame(a, n);
                Assert.AreSame(c, a.Connection);
                Assert.NotNull(c.GetTopic("/joint_states"));
                Assert.IsTrue(c.GetTopic("/joint_states").HasSubscriberCallback);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
