using UnityEngine;

namespace SmartXR.BehaviorTrees
{
    /// <summary>
    /// Macht aus einem Auslosebereich ein Signal fuer den Ablauf.
    ///
    /// Das ist die Variante **ohne** jedes Zusatzpaket: ein Collider mit
    /// <c>Is Trigger</c>, ein Name, fertig. Liegt etwas darin, ist das
    /// Signal wahr, und ein <c>WaitForSignal</c> im Ablauf geht weiter.
    ///
    /// Damit laeuft ein Lehrablauf auch in einer Szene, in der weder
    /// realvirtual noch ROS vorhanden sind — gebraucht wird nur Unity.
    /// Wer realvirtual hat, nimmt zusaetzlich dessen Sensoren; die
    /// Signalnamen sind dieselben, der Ablauf merkt keinen Unterschied.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BtColliderSignal : MonoBehaviour
    {
        [Tooltip("Name des Signals, so wie er im Ablauf steht.")]
        public string SignalName = "teil_da";

        [Tooltip("Nur Objekte mit diesem Tag zaehlen. Leer = alle.")]
        public string RequiredTag = "";

        [Tooltip("Zustand zur Kontrolle, nur lesen.")]
        public bool Occupied;

        private int _drin;

        private void OnEnable() => Publish(false);

        private void OnDisable()
        {
            _drin = 0;
            Publish(false);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!Passt(other)) return;
            _drin++;
            Publish(true);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!Passt(other)) return;
            _drin = Mathf.Max(0, _drin - 1);
            Publish(_drin > 0);
        }

        private bool Passt(Collider other)
            => string.IsNullOrEmpty(RequiredTag) || other.CompareTag(RequiredTag);

        private void Publish(bool wert)
        {
            Occupied = wert;
            BtSignals.Set(SignalName, wert);
        }
    }
}
