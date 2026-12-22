using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Ein- und Ausschalten per Knopf: <see cref="Toggle"/>, <see cref="Set"/>,
    /// <see cref="TurnOn"/> und <see cref="TurnOff"/> lassen sich im Inspektor
    /// an jedes UnityEvent haengen (uGUI-Knopf, XRI-Ereignis, Schalter).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Blocks/Activation: button")]
    public sealed class ButtonActivation : BlockActivation
    {
        [Tooltip("Whether the block starts switched on.")]
        [SerializeField] private bool on;

        public bool IsOn => on;

        public override bool Wanted => enabled && on;

        public void Set(bool value)
        {
            if (on == value) return;
            on = value;
            RaiseChanged();
        }

        public void Toggle() => Set(!on);
        public void TurnOn() => Set(true);
        public void TurnOff() => Set(false);
    }
}
