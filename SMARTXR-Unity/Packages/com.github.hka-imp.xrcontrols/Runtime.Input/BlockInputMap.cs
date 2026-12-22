using SmartXR.Blocks;
using UnityEngine;

namespace SmartXR.Input
{
    /// <summary>
    /// Die Eingabekarte eines Bausteins: Wird der <see cref="FeatureBlock"/>
    /// aktiv, betritt er den Kontext (<see cref="InputContext.Enter"/>), wird
    /// er inaktiv, verlaesst er ihn. Der Stapel bleibt, wie er ist: zuletzt
    /// betreten gewinnt, beim Verlassen uebernimmt der vorige.
    ///
    /// Auf ein Objekt unter dem Baustein legen, ueblicherweise die Wurzel.
    /// </summary>
    [AddComponentMenu("SMART-XR/Blocks/Input map of a block")]
    public sealed class BlockInputMap : MonoBehaviour, IBlockContent
    {
        [Tooltip("Action map to enable while the block is active.")]
        public string Map = "";

        [Tooltip("Shown in the input overlay. Empty: the map name.")]
        public string Label = "";

        [Tooltip("Keep the map enabled next to others instead of on top of the stack.")]
        public bool Parallel;

        /// <summary>Ob die Karte gerade betreten ist.</summary>
        public bool Entered { get; private set; }

        public void OnBlockActivated(FeatureBlock block)
        {
            if (string.IsNullOrEmpty(Map)) return;
            if (Parallel) InputContext.EnterParallel(this, Map);
            else InputContext.Enter(this, Map, string.IsNullOrEmpty(Label) ? null : Label);
            Entered = true;
        }

        public void OnBlockDeactivated(FeatureBlock block) => Verlassen();

        public void OnResourceGranted(FeatureBlock block, ResourceKey key) { }

        public void OnResourceRevoked(FeatureBlock block, ResourceKey key) { }

        private void OnDestroy() => Verlassen();

        private void Verlassen()
        {
            if (!Entered) return;
            InputContext.Exit(this);
            Entered = false;
        }
    }
}
