using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Nimmt sich und alles darunter von der Eingabesperre eines inaktiven
    /// Bausteins aus. Fuer den Knopf "Take over": Er ist genau fuer den Fall
    /// da, in dem der Baustein nicht darf.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Blocks/Input exempt")]
    public sealed class BlockInputExempt : MonoBehaviour
    {
    }
}
