using System.Text.RegularExpressions;
using NUnit.Framework;
using RosMessageTypes.Sensor;
using RosMessageTypes.Std;
using SmartXR.Blocks;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Ros.Tests
{
    /// <summary>
    /// Die Uebergabe des Arms: Release haelt Baum und Bahn an und wartet auf
    /// "idle", Acquire wartet auf frischen Status und frische Gelenkwerte,
    /// beides mit Zeitgrenze.
    /// </summary>
    public class RosArmServiceUebergabeTests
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

        private void Status(string zustand)
        {
            jetzt += 0.1f;
            link.Deliver("/smartxr/bt_status", new StringMsg("{\"state\":\"" + zustand + "\",\"tick\":0,\"nodes\":[]}"));
        }

        private void Gelenke()
        {
            jetzt += 0.1f;
            link.Deliver("/joint_states", new JointStateMsg { name = new[] { "1" }, position = new[] { 0.0 } });
        }

        [Test]
        public void WechselHaeltAnUndWartetAufFrischenZustand()
        {
            Status("running");                       // ein bt_server laeuft
            var a = new NamedOwner("Behavior trees");
            var b = new NamedOwner("ROS interface");

            Claim ca = ResourceArbiter.Request(a, dienst.Key);
            Assert.AreEqual(ClaimState.Pending, ca.State, "Ready only after fresh state.");
            Gelenke();
            Assert.AreEqual(ClaimState.Pending, ca.State, "Still waiting for a status after the handover.");
            Status("running");
            Assert.IsTrue(ca.IsGranted);
            Assert.IsEmpty(link.Sent, "Acquire sends nothing.");

            Claim cb = ResourceArbiter.Request(b, dienst.Key);
            Assert.AreEqual(ClaimState.Revoked, ca.State);
            CollectionAssert.AreEqual(new[] { "/smartxr/bt_command=stop", "/smartxr/cancel_motion=true" },
                                      link.SentLines(), "Release stops the tree and the motion.");
            Assert.IsFalse(dienst.MaySend(a));
            Assert.IsFalse(dienst.MaySend(b), "Not before the handover is done.");

            Status("running");
            Assert.AreEqual(ClaimState.Pending, cb.State, "A running tree is not stopped yet.");
            Status("idle");
            Assert.AreEqual(ClaimState.Pending, cb.State, "Idle ends Release; Acquire follows.");
            Gelenke();
            Status("idle");
            Assert.IsTrue(cb.IsGranted);
            Assert.IsTrue(dienst.MaySend(b));
            Assert.AreEqual(2, link.Sent.Count);
        }

        [Test]
        public void OhneQuittungZweimalSendenDannZeitgrenze()
        {
            Status("idle");
            var a = new NamedOwner("A");
            Claim ca = ResourceArbiter.Request(a, dienst.Key);
            Gelenke();
            Status("idle");
            Assert.IsTrue(ca.IsGranted);

            ca.Release();
            Assert.AreEqual(2, link.Sent.Count);
            Assert.IsTrue(ResourceArbiter.IsHandingOver(dienst.Key));

            jetzt += 1.2f;
            dienst.Poll();
            Assert.AreEqual(4, link.Sent.Count, "Stop and cancel are sent a second time.");

            LogAssert.Expect(LogType.Warning, new Regex("timed out"));
            jetzt += 1.5f;
            ResourceArbiter.Tick();
            Assert.IsFalse(ResourceArbiter.IsHandingOver(dienst.Key));
        }

        [Test]
        public void OhneBtServerNurAufGelenkeWarten()
        {
            var a = new NamedOwner("A");
            Claim ca = ResourceArbiter.Request(a, dienst.Key);
            Assert.AreEqual(ClaimState.Pending, ca.State);
            Gelenke();
            Assert.IsTrue(ca.IsGranted, "Without a bt_server the joint states are enough.");

            ca.Release();
            Assert.IsFalse(ResourceArbiter.IsHandingOver(dienst.Key), "Nothing to wait for without a bt_server.");
            Assert.AreEqual(2, link.Sent.Count, "Stop and cancel go out anyway.");
        }

        [Test]
        public void OhneContainerErteiltDieZeitgrenze()
        {
            var a = new NamedOwner("A");
            Claim ca = ResourceArbiter.Request(a, dienst.Key);
            LogAssert.Expect(LogType.Warning, new Regex("timed out"));
            jetzt += 3f;
            ResourceArbiter.Tick();
            Assert.IsTrue(ca.IsGranted);
        }
    }
}
