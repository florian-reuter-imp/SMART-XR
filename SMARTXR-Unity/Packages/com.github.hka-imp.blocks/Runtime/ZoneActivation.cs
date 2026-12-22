using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Der Baustein will aktiv sein, solange der Betrachter
    /// (<see cref="BlockViewer"/>) in einer Zone steht. Die Zone ist ein
    /// Collider, ueblicherweise ein Trigger auf demselben Objekt.
    ///
    /// WARUM NACHGEMESSEN UND NICHT OnTriggerEnter
    /// -------------------------------------------
    /// Die Kamera eines XR-Rigs hat weder Collider noch Rigidbody, Trigger-
    /// Ereignisse kaemen also nie. Gemessen wird deshalb je Bild aus der Form
    /// des Colliders (Kasten und Kugel genau, alles andere ueber die
    /// Begrenzung). Das geht auch, wenn der Collider abgeschaltet ist, etwa
    /// von der Eingabesperre eines inaktiven Bausteins.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Blocks/Activation: zone")]
    public sealed class ZoneActivation : BlockActivation
    {
        [Tooltip("The zone. Empty: the collider on this object.")]
        public Collider Zone;

        [Tooltip("Ignore height: the viewer counts as inside when standing above or below the zone.")]
        public bool IgnoreHeight = true;

        private bool inside;

        public bool ViewerInside => inside;

        public override bool Wanted => enabled && inside;

        private void Awake()
        {
            if (Zone == null) Zone = GetComponent<Collider>();
        }

        private void Update() => Measure();

        /// <summary>Misst neu. Ruft das Update je Bild; Tests rufen es selbst.</summary>
        public void Measure()
        {
            Transform v = BlockViewer.Current;
            bool jetzt = v != null && Contains(v.position);
            if (jetzt == inside) return;
            inside = jetzt;
            RaiseChanged();
        }

        /// <summary>Ob ein Weltpunkt in der Zone liegt.</summary>
        public bool Contains(Vector3 world)
        {
            if (Zone == null) return false;
            Transform t = Zone.transform;
            switch (Zone)
            {
                case BoxCollider box:
                {
                    Vector3 p = t.InverseTransformPoint(world) - box.center;
                    Vector3 h = box.size * 0.5f;
                    return Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.z) <= h.z
                           && (IgnoreHeight || Mathf.Abs(p.y) <= h.y);
                }
                case SphereCollider kugel:
                {
                    Vector3 mitte = t.TransformPoint(kugel.center);
                    Vector3 s = t.lossyScale;
                    float r = kugel.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                    Vector3 d = world - mitte;
                    if (IgnoreHeight) d.y = 0f;
                    return d.sqrMagnitude <= r * r;
                }
                default:
                {
                    Bounds b = Zone.bounds;
                    if (IgnoreHeight) world.y = b.center.y;
                    return b.Contains(world);
                }
            }
        }
    }
}
