using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Der Takt des Vermittlers: prueft je Bild die Zeitgrenzen laufender
    /// Uebergaben. Entsteht beim ersten Anspruch von selbst
    /// (<see cref="ResourceArbiter"/>), damit ein Baustein in einer leeren
    /// Szene ohne Vorbereitung funktioniert.
    ///
    /// Im Inspektor zeigt er, wer was haelt; das ist nur zum Hinsehen.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class ArbiterHost : MonoBehaviour
    {
        [TextArea(3, 20)]
        [SerializeField] private string holders = "";

        private void Update()
        {
            ResourceArbiter.Tick();
#if UNITY_EDITOR
            holders = ResourceArbiter.Describe();
#endif
        }
    }
}
