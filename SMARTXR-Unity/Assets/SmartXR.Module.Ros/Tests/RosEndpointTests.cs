using NUnit.Framework;
using SmartXR.Blocks;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;

namespace SmartXR.Ros.Tests
{
    /// <summary>Topics im Namensraum und der Schluessel des Arms.</summary>
    public class RosEndpointTests
    {
        [Test]
        public void TopicOhneNamensraumBleibtWieEsIst()
        {
            Assert.AreEqual("/x", RosEndpoint.Topic("", "/x"));
            Assert.AreEqual("/x", RosEndpoint.Topic(null, "/x"));
            Assert.AreEqual("x", RosEndpoint.Topic("", "x"));
        }

        [Test]
        public void TopicImNamensraum()
        {
            Assert.AreEqual("/a/x", RosEndpoint.Topic("/a", "/x"));
            Assert.AreEqual("/a/x", RosEndpoint.Topic("/a/", "x"));
            Assert.AreEqual("/a/x", RosEndpoint.Topic("a", "/x"));
            Assert.AreEqual("/a/b/smartxr/signal/part", RosEndpoint.Topic("/a/b", "/smartxr/signal/part"));
        }

        [Test]
        public void SchluesselNachAdresseUndNamensraum()
        {
            var go = new GameObject("Verbindung");
            try
            {
                ROSConnection c = go.AddComponent<ROSConnection>();
                c.RosIPAddress = "127.0.0.1";
                c.RosPort = 10010;
                Assert.AreEqual("127.0.0.1:10010", RosEndpoint.Key(c));
                Assert.AreEqual(ResourceKey.RosArm("127.0.0.1:10010", "/b"), RosEndpoint.ArmKey(c, "b/"));
                Assert.AreEqual(ResourceKey.RosArm("127.0.0.1:10010", ""), RosEndpoint.ArmKey(c, ""));
                Assert.AreSame(c, RosEndpoint.Resolve(c));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
