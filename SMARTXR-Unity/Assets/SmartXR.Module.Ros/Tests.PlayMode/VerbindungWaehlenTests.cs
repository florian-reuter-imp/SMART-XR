using System.Collections;
using NUnit.Framework;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Ros.Tests
{
    /// <summary>
    /// Zwei Verbindungen in der Szene, eine davon ausdruecklich an der
    /// Komponente: Die Komponente benutzt diese und nicht die erste.
    /// Ohne Container: keine Verbindung baut je eine Leitung auf.
    /// </summary>
    public class VerbindungWaehlenTests
    {
        private GameObject erste;
        private GameObject zweite;
        private GameObject nutzer;

        private static ROSConnection Verbindung(string name, int port)
        {
            var go = new GameObject(name);
            ROSConnection c = go.AddComponent<ROSConnection>();
            c.ConnectOnStart = false;
            c.listenForTFMessages = false;
            c.ShowHud = false;
            c.RosIPAddress = "127.0.0.1";
            c.RosPort = port;
            return c;
        }

        [TearDown]
        public void Aufraeumen()
        {
            if (nutzer != null) Object.Destroy(nutzer);
            if (erste != null) Object.Destroy(erste);
            if (zweite != null) Object.Destroy(zweite);
        }

        [UnityTest]
        public IEnumerator KomponenteBenutztDieZugewieseneVerbindung()
        {
            ROSConnection standard = Verbindung("Standard", 10000);
            ROSConnection eigene = Verbindung("Eigene", 10010);
            erste = standard.gameObject;
            zweite = eigene.gameObject;

            nutzer = new GameObject("Nutzer");
            var empfaenger = nutzer.AddComponent<UnityTrajectoryReceiver>();
            empfaenger.Connection = eigene;
            var sender = nutzer.AddComponent<UnityWaypointSender>();
            sender.Connection = eigene;
            sender.Namespace = "/so101_b";
            yield return null;
            yield return null;

            RosTopicState bahn = eigene.GetTopic("/unity_planned_trajectory");
            Assert.NotNull(bahn, "The receiver did not subscribe on its own connection.");
            Assert.IsTrue(bahn.HasSubscriberCallback);
            Assert.IsNull(standard.GetTopic("/unity_planned_trajectory"),
                          "The receiver subscribed on the default connection.");

            RosTopicState punkte = eigene.GetTopic("/so101_b/unity_waypoints");
            Assert.NotNull(punkte, "The sender did not register in its namespace.");
            Assert.IsTrue(punkte.IsPublisher);
            Assert.IsNull(eigene.GetTopic("/unity_waypoints"));
        }

        [UnityTest]
        public IEnumerator OhneZuweisungBleibtEsBeiDerStandardverbindung()
        {
            ROSConnection standard = Verbindung("Standard", 10000);
            erste = standard.gameObject;
            Assert.AreSame(standard, RosEndpoint.Resolve(null));

            nutzer = new GameObject("Nutzer");
            nutzer.AddComponent<UnityPlanningTrigger>();
            yield return null;
            yield return null;

            RosTopicState t = standard.GetTopic("/unity_start_planning");
            Assert.NotNull(t);
            Assert.IsTrue(t.IsPublisher);
        }
    }
}
