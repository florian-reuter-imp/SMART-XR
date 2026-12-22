using System;
using Unity.Robotics.ROSTCPConnector;
using Unity.Robotics.ROSTCPConnector.MessageGeneration;

namespace SmartXR.Ros
{
    /// <summary>
    /// Was <see cref="RosArmService"/> von einer Verbindung braucht: abonnieren,
    /// Publisher anmelden, senden. Eine Schnittstelle statt
    /// <see cref="ROSConnection"/>, damit Tests einen Ersatz einsetzen koennen,
    /// der mitschreibt, statt ins Netz zu senden.
    /// </summary>
    public interface IRosLink
    {
        void Subscribe<T>(string topic, Action<T> callback) where T : Message;
        void RegisterPublisher<T>(string topic) where T : Message;
        void Publish(string topic, Message message);
    }

    /// <summary>Die echte Verbindung hinter <see cref="IRosLink"/>.</summary>
    public sealed class ConnectionLink : IRosLink
    {
        public ROSConnection Connection { get; }

        public ConnectionLink(ROSConnection connection) => Connection = connection;

        public void Subscribe<T>(string topic, Action<T> callback) where T : Message
            => Connection.Subscribe(topic, callback);

        public void RegisterPublisher<T>(string topic) where T : Message
            => Connection.RegisterPublisher<T>(topic);

        public void Publish(string topic, Message message) => Connection.Publish(topic, message);
    }
}
