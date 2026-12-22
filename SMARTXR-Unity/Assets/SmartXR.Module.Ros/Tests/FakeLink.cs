using System;
using System.Collections.Generic;
using Unity.Robotics.ROSTCPConnector.MessageGeneration;

namespace SmartXR.Ros.Tests
{
    /// <summary>
    /// Ersatz fuer die Verbindung: schreibt mit, was abonniert, angemeldet und
    /// gesendet wird, und stellt Nachrichten von Hand zu.
    /// </summary>
    public sealed class FakeLink : IRosLink
    {
        public readonly Dictionary<string, List<Action<Message>>> Subscriptions =
            new Dictionary<string, List<Action<Message>>>();
        public readonly HashSet<string> Publishers = new HashSet<string>();
        public readonly List<(string Topic, Message Message)> Sent = new List<(string, Message)>();

        public void Subscribe<T>(string topic, Action<T> callback) where T : Message
        {
            if (!Subscriptions.TryGetValue(topic, out List<Action<Message>> liste))
                Subscriptions[topic] = liste = new List<Action<Message>>();
            liste.Add(m => callback((T)m));
        }

        public void RegisterPublisher<T>(string topic) where T : Message => Publishers.Add(topic);

        public void Publish(string topic, Message message)
        {
            if (!Publishers.Contains(topic))
                throw new InvalidOperationException("No registered publisher on " + topic);
            Sent.Add((topic, message));
        }

        /// <summary>Stellt eine Nachricht zu, als kaeme sie aus ROS.</summary>
        public void Deliver(string topic, Message message)
        {
            if (!Subscriptions.TryGetValue(topic, out List<Action<Message>> liste)) return;
            foreach (Action<Message> a in liste.ToArray()) a(message);
        }

        public int SubscriptionCount(string topic)
            => Subscriptions.TryGetValue(topic, out List<Action<Message>> l) ? l.Count : 0;

        /// <summary>Die gesendeten Topics, mit dem Text bei String-Nachrichten ("topic=text").</summary>
        public List<string> SentLines()
        {
            var l = new List<string>();
            foreach ((string t, Message m) in Sent)
                l.Add(m is RosMessageTypes.Std.StringMsg s ? t + "=" + s.data
                      : m is RosMessageTypes.Std.BoolMsg b ? t + "=" + (b.data ? "true" : "false")
                      : t);
            return l;
        }
    }
}
