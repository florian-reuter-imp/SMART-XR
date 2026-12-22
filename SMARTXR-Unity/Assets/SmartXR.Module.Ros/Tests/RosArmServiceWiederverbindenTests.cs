using NUnit.Framework;
using RosMessageTypes.Sensor;
using RosMessageTypes.Std;
using SmartXR.Blocks;
using UnityEngine;

namespace SmartXR.Ros.Tests
{
    /// <summary>
    /// Wiederverbinden aus dem Nachrichtenalter dieser Verbindung: Stille,
    /// dann wieder eine Nachricht, loest genau ein Reconnected aus, und
    /// bereit ist der Besitzer erst nach frischem Status und frischen
    /// Gelenkwerten.
    /// </summary>
    public class RosArmServiceWiederverbindenTests
    {
        private GameObject traeger;
        private FakeLink link;
        private RosArmService dienst;
        private float jetzt;
        private int wieder;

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
            wieder = 0;
            dienst.Reconnected += () => wieder++;
        }

        [TearDown]
        public void Abbauen()
        {
            Object.DestroyImmediate(traeger);
            ResourceArbiter.Reset();
        }

        private void Gelenke(float dt = 0.1f)
        {
            jetzt += dt;
            link.Deliver("/joint_states", new JointStateMsg { name = new string[0], position = new double[0] });
            dienst.Poll();
        }

        private void Status(string zustand, float dt = 0.1f)
        {
            jetzt += dt;
            link.Deliver("/smartxr/bt_status", new StringMsg("{\"state\":\"" + zustand + "\",\"tick\":0,\"nodes\":[]}"));
            dienst.Poll();
        }

        [Test]
        public void LaufendeNachrichtenSindKeinWiederverbinden()
        {
            for (int i = 0; i < 50; i++) Gelenke(0.1f);
            Assert.AreEqual(0, wieder);
            Assert.IsFalse(dienst.Silent);
        }

        [Test]
        public void PauseDannNachrichtGenauEinmal()
        {
            Gelenke();
            jetzt += 3f;
            dienst.Poll();
            Assert.IsTrue(dienst.Silent);
            Gelenke();
            Gelenke();
            Status("no_tree");
            Assert.AreEqual(1, wieder);
            Assert.AreEqual(1, dienst.ReconnectCount);
            Assert.IsFalse(dienst.Silent);
        }

        [Test]
        public void BereitErstNachFrischemZustand()
        {
            Status("idle");
            var a = new NamedOwner("Behavior trees");
            ResourceArbiter.Request(a, dienst.Key);
            Gelenke();
            Status("idle");
            Assert.IsTrue(dienst.IsReady(a));

            jetzt += 3f;
            dienst.Poll();
            Assert.IsFalse(dienst.IsReady(a), "Silent: not ready.");
            Assert.IsFalse(dienst.SendBtCommand(a, "start"));
            StringAssert.Contains("Connection to ROS lost", dienst.BusyText(a));

            Gelenke();                       // wieder da, aber noch kein Status
            Assert.AreEqual(1, wieder);
            Assert.IsTrue(dienst.Reacquiring);
            Assert.IsFalse(dienst.IsReady(a));
            StringAssert.Contains("waiting for fresh state", dienst.BusyText(a));

            Status("no_tree");
            Assert.IsFalse(dienst.IsReady(a), "Joint states from after the reconnect are still missing.");
            Gelenke();
            Assert.IsTrue(dienst.IsReady(a));
            Assert.IsTrue(dienst.SendBtCommand(a, "start"));
            Assert.IsTrue(ResourceArbiter.Holds(a, dienst.Key), "The claim survives the reconnect.");
        }

        [Test]
        public void OhneFrischenZustandNachZeitgrenzeBereit()
        {
            var a = new NamedOwner("A");
            ResourceArbiter.Request(a, dienst.Key);
            Gelenke();
            Assert.IsTrue(dienst.IsReady(a));
            jetzt += 3f;
            dienst.Poll();
            link.Deliver("/smartxr/motion_done", new BoolMsg(true));   // nur eine Quittung
            Assert.IsTrue(dienst.Reacquiring);
            jetzt += 3.5f;
            dienst.Poll();
            Assert.IsFalse(dienst.Reacquiring);
        }
    }
}
