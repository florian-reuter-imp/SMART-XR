using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Der Baustein will aktiv sein, solange der Betrachter
    /// (<see cref="BlockViewer"/>) nah genug ist. Gemessen in der Ebene, wie
    /// in der Schau: Wer sich bueckt oder streckt, bleibt dran.
    ///
    /// Mit <b>Hysterese</b>: an unter <see cref="WakeRadius"/>, aus erst ueber
    /// <see cref="SleepRadius"/>. Ohne sie flackert ein Baustein, vor dessen
    /// Grenze man steht, mit jeder Kopfbewegung an und aus.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Blocks/Activation: distance")]
    public sealed class DistanceActivation : BlockActivation
    {
        [Tooltip("Switches on when the viewer comes closer than this, in metres.")]
        [Min(0f)] public float WakeRadius = 2.5f;

        [Tooltip("Switches off when the viewer goes further than this. At least the wake radius.")]
        [Min(0f)] public float SleepRadius = 3.0f;

        [Tooltip("Where the distance is measured from. Empty: this object.")]
        public Transform Center;

        [Tooltip("Measure in the horizontal plane only.")]
        public bool IgnoreHeight = true;

        private bool near;

        public bool ViewerNear => near;

        public override bool Wanted => enabled && near;

        private void Update() => Measure();

        /// <summary>Misst neu. Ruft das Update je Bild; Tests rufen es selbst.</summary>
        public void Measure()
        {
            Transform v = BlockViewer.Current;
            bool jetzt = near;
            if (v == null) jetzt = false;
            else
            {
                Vector3 d = (Center != null ? Center : transform).position - v.position;
                if (IgnoreHeight) d.y = 0f;
                float a = d.magnitude;
                float aus = Mathf.Max(WakeRadius, SleepRadius);
                if (near) jetzt = a <= aus;
                else jetzt = a < WakeRadius;
            }
            if (jetzt == near) return;
            near = jetzt;
            RaiseChanged();
        }
    }
}
