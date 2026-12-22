using SmartXR.Blocks;
using Unity.Robotics.ROSTCPConnector;

namespace SmartXR.Ros
{
    /// <summary>
    /// Die eine Stelle, an der eine ROS-Komponente ihre Verbindung und ihre
    /// Topics findet.
    ///
    /// WARUM NICHT MEHR GetOrCreateInstance
    /// ------------------------------------
    /// <c>ROSConnection.GetOrCreateInstance()</c> gibt immer die erste
    /// Verbindung der Szene zurueck. Wer zwei Container anbinden will (einen
    /// je Roboter, auf verschiedenen Ports), konnte keiner Komponente sagen,
    /// mit welchem sie spricht. Jetzt hat jede ein Feld <c>Connection</c>;
    /// leer bleibt alles wie vorher.
    ///
    /// Dazu ein Namensraum je Komponente: <c>Namespace = "/so101_b"</c> macht
    /// aus <c>/joint_states</c> <c>/so101_b/joint_states</c>. Leer: keiner,
    /// die Topics bleiben, wie sie im Feld stehen.
    /// </summary>
    public static class RosEndpoint
    {
        /// <summary>Die gegebene Verbindung, sonst die Standardverbindung der Szene.</summary>
        public static ROSConnection Resolve(ROSConnection explizit)
            => explizit != null ? explizit : ROSConnection.GetOrCreateInstance();

        /// <summary>
        /// Topic im Namensraum. <c>Topic("", "/x") == "/x"</c>,
        /// <c>Topic("/a", "/x") == "/a/x"</c>, <c>Topic("/a/", "x") == "/a/x"</c>.
        /// Ohne Namensraum bleibt das Topic unveraendert.
        /// </summary>
        public static string Topic(string ns, string topic)
        {
            topic = topic ?? "";
            string n = NormalizeNamespace(ns);
            if (n.Length == 0) return topic;
            return n + "/" + topic.TrimStart('/');
        }

        /// <summary>"" oder "/a/b": fuehrender, kein abschliessender Schraegstrich.</summary>
        public static string NormalizeNamespace(string ns)
        {
            string n = (ns ?? "").Trim().Trim('/');
            return n.Length == 0 ? "" : "/" + n;
        }

        /// <summary>Adresse der Verbindung, z. B. "127.0.0.1:10000". Leer ohne Verbindung.</summary>
        public static string Key(ROSConnection c)
            => c == null ? "" : c.RosIPAddress + ":" + c.RosPort;

        /// <summary>Der Arm hinter dieser Verbindung und diesem Namensraum, als Schluessel fuer den Vermittler.</summary>
        public static ResourceKey ArmKey(ROSConnection c, string ns)
            => ResourceKey.RosArm(Key(c), NormalizeNamespace(ns));
    }
}
