using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Bequeme Grundlage fuer Inhalt: alle Rueckrufe leer, nur ueberschreiben,
    /// was gebraucht wird.
    /// </summary>
    public abstract class BlockContent : MonoBehaviour, IBlockContent
    {
        /// <summary>Der Baustein, zu dem dieser Inhalt gehoert, oder null.</summary>
        public FeatureBlock Block => FeatureBlock.Of(transform);

        public virtual void OnBlockActivated(FeatureBlock block) { }
        public virtual void OnBlockDeactivated(FeatureBlock block) { }
        public virtual void OnResourceGranted(FeatureBlock block, ResourceKey key) { }
        public virtual void OnResourceRevoked(FeatureBlock block, ResourceKey key) { }
    }
}
