using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Jacobian
{
    /// <summary>
    /// Rechnet in jedem Bild die Jacobi-Analyse am Werkzeugpunkt und haelt
    /// das Ergebnis bereit: Singulaerwerte, Manipulierbarkeit, Naehe zur
    /// Singularitaet und deren Art.
    ///
    /// EINRICHTEN
    /// ----------
    /// Baustein neben eine Quelle setzen, die
    /// <see cref="IKinematicState"/> umsetzt. Wird keine angegeben, sucht
    /// der Baustein eine am eigenen GameObject.
    ///
    /// ZUR BEZUGSLAENGE
    /// ----------------
    /// <see cref="CharacteristicLength"/> entdimensioniert den
    /// Verschiebungsteil der Matrix. Das ist noetig, wenn man die
    /// Konditionszahl der **gemischten** Matrix benutzen will — ohne sie
    /// haengt die Zahl von der Laengeneinheit ab und ist damit keine
    /// Eigenschaft des Roboters. Siehe <see cref="JacobianAnalysis"/>, dort
    /// steht die Falle ausfuehrlich.
    ///
    /// Vorgabe ist 0, also nicht entdimensionieren — dann sind die
    /// getrennten Zahlen die richtigen, und die sind ohnehin die
    /// ehrlicheren.
    /// </summary>
    public class JacobianField : MonoBehaviour
    {
        [Tooltip("Source of the chain. Empty: looked up on this GameObject.")]
        public MonoBehaviour Source;

        [Tooltip("Reference length in metres for making the translational "
                 + "part dimensionless. 0: do not.")]
        public float CharacteristicLength;

        [Tooltip("Below this smallest singular value the posture counts as singular.")]
        public double SingularThreshold = 1e-3;

        [Header("Classification")]
        [Tooltip("Tolerance for \"axes aligned\", as magnitude of the "
                 + "dot product. 0.02 corresponds to about 1.1 degrees.")]
        public float AngleTolerance = 0.02f;

        [Tooltip("Tolerance for distances in the classification, in metres.")]
        public float DistanceTolerance = 0.01f;

        /// <summary>Letzte Analyse, oder null solange nichts gerechnet werden konnte.</summary>
        public JacobianAnalysis Latest { get; private set; }

        /// <summary>Art der Singularitaet, oder null.</summary>
        public SingularityDiagnosis Diagnosis { get; private set; }

        /// <summary>Pose des Werkzeugpunkts in der Welt.</summary>
        public Pose TcpPose { get; private set; }

        /// <summary>Was gerade im Weg ist, oder null.</summary>
        public string Problem { get; private set; }

        /// <summary>
        /// Die letzte Jacobi-Matrix selbst, in Metern.
        ///
        /// Aufbewahrt, damit die Uebung zum Kapitel die Einheitenfalle
        /// vorrechnen kann: dieselbe Matrix einmal in Metern und einmal in
        /// Millimetern durch die Analyse schicken und die beiden
        /// Konditionszahlen nebeneinander zeigen.
        /// </summary>
        public double[,] LastJacobian { get; private set; }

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

            Pose basis = _state.Base;
            TcpPose = chain.Forward(q, basis);
            LastJacobian = chain.Jacobian(q, basis);
            Latest = JacobianAnalysis.Compute(LastJacobian, CharacteristicLength);
            Diagnosis = JacobianAnalysis.Classify(chain, q, basis,
                                                  AngleTolerance, DistanceTolerance);
            Problem = null;
        }

        /// <summary>Singulaer nach der eingestellten Schranke.</summary>
        public bool IsSingular => Latest != null && Latest.IsSingular(SingularThreshold);

        /// <summary>
        /// Eine Zeile zum Anzeigen. Absichtlich mit den **getrennten** Zahlen:
        /// Die gemischte Konditionszahl waere einheitenabhaengig und hat in
        /// einer Anzeige ohne Erklaerung nichts zu suchen.
        /// </summary>
        public string Summary()
        {
            if (Latest == null) return Problem ?? "nothing computed yet";
            return $"sigma_min {Latest.SmallestSingularValue:0.0000}   "
                 + $"manipulability {Latest.TranslationalManipulability:0.0000} m^3   "
                 + $"translational condition {Latest.TranslationalConditionNumber:0.0}"
                 + (Diagnosis != null && Diagnosis.Kind != SingularityKind.None
                        ? $"   [{Diagnosis.Kind}]" : "");
        }
    }
}
