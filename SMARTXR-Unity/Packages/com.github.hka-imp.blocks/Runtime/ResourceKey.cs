using System;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Name einer geteilten Ressource: eine Art und ein Qualifizierer.
    ///
    /// Zwei Schluessel sind gleich, wenn Art und Qualifizierer gleich sind,
    /// ordinal verglichen. Der Qualifizierer trennt Ressourcen derselben Art,
    /// etwa zwei ROS-Arme in zwei Containern oder die linke und die rechte
    /// Hand.
    /// </summary>
    public readonly struct ResourceKey : IEquatable<ResourceKey>
    {
        /// <summary>Art der Ressource, z. B. "ros.arm", "input.hand", "render.layers", "setting".</summary>
        public readonly string Kind;

        /// <summary>Welche Ressource dieser Art, z. B. "127.0.0.1:10000|/so101" oder "left". Leer erlaubt.</summary>
        public readonly string Qualifier;

        public ResourceKey(string kind, string qualifier = "")
        {
            Kind = kind ?? "";
            Qualifier = qualifier ?? "";
        }

        /// <summary>
        /// Der Arm hinter einer ROS-Verbindung. Schluessel ist die Adresse
        /// der Verbindung plus der Namensraum: Zwei Arme in zwei Containern
        /// oder zwei Namensraeumen sind zwei Ressourcen.
        /// </summary>
        public static ResourceKey RosArm(string endpoint, string ns)
            => new ResourceKey("ros.arm", (endpoint ?? "") + "|" + (ns ?? ""));

        public static readonly ResourceKey HandLeft = new ResourceKey("input.hand", "left");
        public static readonly ResourceKey HandRight = new ResourceKey("input.hand", "right");
        public static readonly ResourceKey Layers = new ResourceKey("render.layers", "");

        /// <summary>Wer den Schalter einer globalen Einstellung zeigt.</summary>
        public static ResourceKey Setting(string name) => new ResourceKey("setting", name);

        // default(ResourceKey) hat null-Felder; die zaehlen wie leer.
        private string K => Kind ?? "";
        private string Q => Qualifier ?? "";

        public bool Equals(ResourceKey other)
            => string.Equals(K, other.K, StringComparison.Ordinal)
               && string.Equals(Q, other.Q, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is ResourceKey k && Equals(k);

        public override int GetHashCode()
        {
            unchecked
            {
                return (StringComparer.Ordinal.GetHashCode(K) * 397)
                       ^ StringComparer.Ordinal.GetHashCode(Q);
            }
        }

        public static bool operator ==(ResourceKey a, ResourceKey b) => a.Equals(b);
        public static bool operator !=(ResourceKey a, ResourceKey b) => !a.Equals(b);

        public override string ToString() => Q.Length == 0 ? K : K + ":" + Q;
    }
}
