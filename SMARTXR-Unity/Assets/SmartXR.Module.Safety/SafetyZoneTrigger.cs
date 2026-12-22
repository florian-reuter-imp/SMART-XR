using UnityEngine;

namespace SmartXR.Safety
{
    /// <summary>Wie streng eine Zone ist.</summary>
    public enum SafetyZoneKind
    {
        /// <summary>Der Roboter wird langsamer.</summary>
        Slow,

        /// <summary>Der Roboter haelt an.</summary>
        Stop
    }

    /// <summary>
    /// Ein Bereich, der den Roboter bremst oder anhaelt, solange jemand
    /// darin steht.
    ///
    /// Braucht einen Collider mit <c>isTrigger</c>. Mehrere Bereiche duerfen
    /// sich ueberlappen -- der Regler zaehlt Ein- und Austritte, also gilt
    /// die strengste aktive Zone.
    ///
    /// WARUM EIN FILTER AUF ETIKETTEN UND NICHT AUF SCHICHTEN
    /// -----------------------------------------------------
    /// Schichten sind projektweit und knapp (32 Stueck); ein Modul, das eine
    /// davon beansprucht, kollidiert im fremden Projekt mit einer, die schon
    /// belegt ist. Ein Etikett kostet nichts und laesst sich im Inspektor
    /// lesen.
    ///
    /// Leer bedeutet: alles loest aus. Das ist die richtige Vorgabe fuer eine
    /// Lehrszene, in der jemand mit dem Controller hineingreift -- und in der
    /// nichts Schlimmes passiert, wenn ein Werkzeug die Zone auslöst.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [AddComponentMenu("SMART-XR/Sicherheitszone")]
    public class SafetyZoneTrigger : MonoBehaviour
    {
        [Tooltip("Slow or stop.")]
        public SafetyZoneKind Kind = SafetyZoneKind.Slow;

        [Tooltip("The controller. Empty: looked up on the parents.")]
        public SafetyZoneController Controller;

        [Tooltip("Only colliders with this tag trigger. Empty: all.")]
        public string TriggeringTag = "";

        /// <summary>Wie viele Koerper gerade in dieser Zone sind.</summary>
        public int Occupants { get; private set; }

        private void Awake()
        {
            if (Controller == null) Controller = GetComponentInParent<SafetyZoneController>();

            var collider = GetComponent<Collider>();
            if (collider != null && !collider.isTrigger)
            {
                // Ohne isTrigger kommt kein OnTriggerEnter, und die Zone tut
                // stillschweigend nichts. Lieber umstellen und sagen, dass
                // umgestellt wurde.
                collider.isTrigger = true;
                Debug.LogWarning(
                    $"[{nameof(SafetyZoneTrigger)}] The collider on {name} was not a "
                    + "trigger. Changed; otherwise the zone would never have fired.", this);
            }
        }

        private void OnDisable()
        {
            // Eine abgeschaltete Zone darf den Roboter nicht gebremst
            // zuruecklassen. Sonst bleibt er langsam, und niemand findet
            // heraus, warum.
            while (Occupants > 0) Leave();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!Matches(other)) return;
            Occupants++;
            Controller?.OnZoneEnter(Kind);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!Matches(other)) return;
            Leave();
        }

        private void Leave()
        {
            if (Occupants == 0) return;
            Occupants--;
            Controller?.OnZoneExit(Kind);
        }

        private bool Matches(Collider other)
        {
            if (other == null) return false;
            if (string.IsNullOrEmpty(TriggeringTag)) return true;

            // CompareTag wirft, wenn das Etikett nicht angelegt ist. In einem
            // fremden Projekt ist genau das der Normalfall, und eine Ausnahme
            // in OnTriggerEnter stoppt die Physik, nicht nur dieses Bauteil.
            try
            {
                return other.CompareTag(TriggeringTag);
            }
            catch (UnityException)
            {
                Debug.LogWarning(
                    $"[{nameof(SafetyZoneTrigger)}] The tag \"{TriggeringTag}\" "
                    + "does not exist in this project. The zone fires on everything.",
                    this);
                TriggeringTag = "";
                return true;
            }
        }
    }
}
