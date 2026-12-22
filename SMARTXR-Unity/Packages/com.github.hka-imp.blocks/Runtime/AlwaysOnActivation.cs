using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Der Baustein will immer aktiv sein, solange diese Komponente
    /// eingeschaltet ist. Dasselbe wie keine Aktivierung, nur ausdruecklich
    /// und abschaltbar.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Blocks/Activation: always on")]
    public sealed class AlwaysOnActivation : BlockActivation
    {
        public override bool Wanted => enabled;
    }
}
