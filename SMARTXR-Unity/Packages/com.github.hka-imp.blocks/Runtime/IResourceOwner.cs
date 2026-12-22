using System;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Wer eine Ressource beanspruchen kann: ein Baustein, ein Stand der
    /// Schau, ein Test.
    /// </summary>
    public interface IResourceOwner
    {
        /// <summary>Eindeutig in der Szene. Nur fuer Protokoll und Anzeige.</summary>
        string OwnerId { get; }

        /// <summary>Fuer "in use by X".</summary>
        string DisplayName { get; }
    }

    /// <summary>
    /// Ein Besitzer, der nur aus einem Namen besteht. Fuer Code, der keine
    /// eigene Komponente als Besitzer hat, und fuer Tests.
    /// </summary>
    public sealed class NamedOwner : IResourceOwner
    {
        public NamedOwner(string displayName, string ownerId = null)
        {
            DisplayName = string.IsNullOrEmpty(displayName) ? "unnamed" : displayName;
            OwnerId = string.IsNullOrEmpty(ownerId) ? DisplayName + "#" + Guid.NewGuid().ToString("N").Substring(0, 8) : ownerId;
        }

        public string OwnerId { get; }
        public string DisplayName { get; }

        public override string ToString() => DisplayName;
    }

    /// <summary>
    /// Ein Dienst, der eine geteilte Ressource im Auftrag eines anderen
    /// benutzt. Beispiel: die ROS-Bruecke eines Verhaltensbaums faehrt den Arm
    /// fuer den Stand, der ihn beansprucht hat.
    ///
    /// Der Auftraggeber stellt den Anspruch selbst
    /// (<see cref="ResourceArbiter.Request"/> mit <see cref="Resource"/>)
    /// und traegt sich in <see cref="ActingFor"/> ein; der Dienst sendet nur,
    /// solange dieser die Ressource haelt.
    /// </summary>
    public interface IResourceUser
    {
        /// <summary>Die Ressource, die der Dienst benutzt.</summary>
        ResourceKey Resource { get; }

        /// <summary>Fuer wen der Dienst gerade arbeitet. null: fuer sich selbst.</summary>
        IResourceOwner ActingFor { get; set; }

        /// <summary>Der Auftraggeber haelt die Ressource, und die Uebergabe ist abgeschlossen.</summary>
        bool Ready { get; }
    }
}
