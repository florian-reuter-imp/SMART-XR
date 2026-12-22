using System;
using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>Wo ein Baustein steht.</summary>
    public enum BlockState
    {
        /// <summary>Will nicht aktiv sein (Aktivierung aus) oder ist abgeschaltet. Haelt nichts.</summary>
        Inactive,
        /// <summary>Will aktiv sein, aber ein Pflichtanspruch ist nicht erteilt ("in use by X").</summary>
        Waiting,
        /// <summary>Aktiv, alle Ansprueche erteilt.</summary>
        Active,
        /// <summary>Aktiv, aber ein optionaler Anspruch fehlt.</summary>
        Degraded,
    }

    /// <summary>
    /// Was ein Baustein im aktiven Zustand braucht: ein Schluessel, Pflicht
    /// oder optional, Prioritaet und Menge. Im Inspektor als Art und
    /// Qualifizierer, weil <see cref="ResourceKey"/> nicht serialisiert wird.
    /// </summary>
    [Serializable]
    public struct ResourceRequest
    {
        [Tooltip("Kind of resource, e.g. input.hand, render.layers, setting, ros.arm.")]
        public string Kind;

        [Tooltip("Which one, e.g. left, right, framesInFront. May be empty.")]
        public string Qualifier;

        [Tooltip("Optional: without it the block runs degraded instead of waiting.")]
        public bool Optional;

        [Tooltip("Higher wins under a priority policy.")]
        public int Priority;

        [Tooltip("For countable resources (layers). 0 counts as 1.")]
        public int Amount;

        public ResourceKey Key => new ResourceKey(Kind, Qualifier);

        public static ResourceRequest Required(ResourceKey key, int priority = 0, int amount = 1)
            => new ResourceRequest { Kind = key.Kind, Qualifier = key.Qualifier, Priority = priority, Amount = amount };

        public static ResourceRequest OptionalOf(ResourceKey key, int priority = 0, int amount = 1)
            => new ResourceRequest { Kind = key.Kind, Qualifier = key.Qualifier, Optional = true, Priority = priority, Amount = amount };
    }

    /// <summary>
    /// Inhalt eines Bausteins. Jede Komponente unter einem
    /// <see cref="FeatureBlock"/>, die das umsetzt, erfaehrt, wann der
    /// Baustein aktiv wird und welche Ressourcen er bekommt oder verliert.
    /// Inhalt unter einem verschachtelten Baustein gehoert diesem.
    /// </summary>
    public interface IBlockContent
    {
        /// <summary>Der Baustein ist aktiv geworden (Active oder Degraded).</summary>
        void OnBlockActivated(FeatureBlock block);

        /// <summary>Der Baustein ist nicht mehr aktiv (Inactive oder Waiting).</summary>
        void OnBlockDeactivated(FeatureBlock block);

        /// <summary>Ein Anspruch des Bausteins wurde erteilt.</summary>
        void OnResourceGranted(FeatureBlock block, ResourceKey key);

        /// <summary>Ein Anspruch des Bausteins wurde entzogen.</summary>
        void OnResourceRevoked(FeatureBlock block, ResourceKey key);
    }
}
