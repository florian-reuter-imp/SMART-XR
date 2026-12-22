using System.Collections.Generic;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Compliance
{
    /// <summary>
    /// Rechnet in jedem Bild die kartesische Nachgiebigkeit am Werkzeugpunkt
    /// aus und haelt das Ergebnis bereit.
    ///
    /// EINRICHTEN
    /// ----------
    /// Baustein neben eine Quelle setzen, die <see cref="IKinematicState"/>
    /// umsetzt — im SMART-XR-Projekt macht das <c>ComplianceDemo</c> mit den
    /// realvirtual-Antrieben, in einem fremden Projekt irgendetwas anderes.
    /// Wird keine angegeben, sucht der Baustein eine am eigenen GameObject.
    ///
    /// GELENKSTEIFIGKEITEN
    /// -------------------
    /// Die Rechnung ist nur so gut wie diese Zahlen. Sie stehen in keinem
    /// Datenblatt und muessen gemessen werden; die Vorgabe ist deshalb
    /// bewusst gleichmaessig und als „geschaetzt" gekennzeichnet. Fuer den
    /// KR10 liegen gemessene Werte aus einer eigenen Untersuchung vor
    /// (Birk, Kipfmueller, Kotschenreuther, Actuators 2025).
    /// </summary>
    public class ComplianceField : MonoBehaviour
    {
        [Tooltip("Source of the chain. Empty: looked up on this GameObject.")]
        public MonoBehaviour Source;

        [Tooltip("Stiffness per joint in Nm/rad. Empty or too short: filled "
                 + "up with the default value.")]
        public float[] JointStiffness = new float[0];

        [Tooltip("Default for unmeasured joints, in Nm/rad.")]
        public float DefaultStiffness = 1e6f;

        [Tooltip("Probe force at the tool point, in newtons. Shows a single "
                 + "deflection in addition to the ellipsoid.")]
        public Vector3 ProbeForce = new Vector3(0f, -100f, 0f);

        /// <summary>Letztes Ergebnis, oder null solange nichts gerechnet werden konnte.</summary>
        public ComplianceResult Latest { get; private set; }

        /// <summary>Pose des Werkzeugpunkts in der Welt.</summary>
        public Pose TcpPose { get; private set; }

        /// <summary>Auslenkung unter <see cref="ProbeForce"/>, in Metern.</summary>
        public Vector3 ProbeDeflection { get; private set; }

        /// <summary>Was gerade im Weg ist, oder null.</summary>
        public string Problem { get; private set; }

        private IKinematicState _state;

        private void OnEnable() => Rebind();

        /// <summary>Quelle neu suchen. Nach einem Roboterwechsel aufrufen.</summary>
        public void Rebind()
        {
            _state = Source as IKinematicState;
            if (_state == null)
            {
                foreach (var m in GetComponents<MonoBehaviour>())
                    if (m is IKinematicState s) { _state = s; break; }
            }
            Problem = _state == null
                ? "No source: this component needs an implementation of IKinematicState."
                : null;
        }

        private void Update()
        {
            if (_state == null) { Rebind(); if (_state == null) return; }
            if (!_state.IsReady) { Problem = "The chain has not been read yet."; return; }

            SerialChain chain = _state.Chain;
            float[] q = _state.JointValues;
            if (chain == null || q == null || q.Length != chain.Dof)
            {
                Problem = $"Chain and joint values do not match "
                          + $"({chain?.Dof ?? 0} versus {q?.Length ?? 0}).";
                return;
            }

            Fit(chain.Dof);
            Pose basis = _state.Base;
            TcpPose = chain.Forward(q, basis);
            Latest = CartesianCompliance.Compute(chain.Jacobian(q, basis), JointStiffness);
            ProbeDeflection = Latest.Deflection(ProbeForce);
            Problem = null;
        }

        /// <summary>Laenge der Steifigkeitsliste an die Kette anpassen.</summary>
        private void Fit(int dof)
        {
            if (JointStiffness != null && JointStiffness.Length == dof) return;
            var neu = new float[dof];
            for (int i = 0; i < dof; i++)
                neu[i] = JointStiffness != null && i < JointStiffness.Length && JointStiffness[i] > 0f
                    ? JointStiffness[i] : DefaultStiffness;
            JointStiffness = neu;
        }

        /// <summary>
        /// Hauptnachgiebigkeiten der Verschiebung, weichste zuerst. Leer,
        /// solange nichts gerechnet wurde.
        /// </summary>
        public IReadOnlyList<double> PrincipalCompliances
            => Latest != null ? Latest.TranslationalValues : System.Array.Empty<double>();
    }
}
