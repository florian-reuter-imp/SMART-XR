using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.ForwardKinematics
{
    /// <summary>
    /// Rechnet je Bild die Vorwaertstransformation aus und haelt bereit, was
    /// die Anzeigen dieses Moduls brauchen: die Gelenkwerte, die Rahmen
    /// T0_i und die Flanschpose.
    ///
    /// ARBEITSTEILUNG
    /// --------------
    /// Dieselbe wie bei <c>ComplianceField</c> und <c>JacobianField</c>:
    /// Die Rechnung steckt im Kinematikpaket, die Kette kommt von aussen
    /// ueber <see cref="IKinematicState"/>, und dieses Bauteil ist nur die
    /// Stelle, an der beides zusammenkommt. Woher die Kette stammt -- aus
    /// realvirtual-Antrieben, aus Articulation Bodies des URDF-Imports, aus
    /// Schiebereglern oder aus Messwerten -- ist ihm gleichgueltig.
    ///
    /// WARUM EINMAL JE BILD UND NICHT JE ANZEIGE
    /// ----------------------------------------
    /// Drei Anzeigen fragen dasselbe: die Achsanzeige die Gelenkwerte, die
    /// Rahmenanzeige die Rahmen, der Konventionsvergleich beides. Rechnete
    /// jede selbst, liefe die Vorwaertstransformation dreimal je Bild -- und
    /// bei einer Anzeige, die eine Zwischenstellung liest, koennten die drei
    /// verschiedene Stellungen zeigen.
    ///
    /// WAS HIER NICHT STEHT
    /// --------------------
    /// Die Rueckwaertstransformation. Dieses Modul zeigt, wie aus
    /// Achswinkeln eine Pose wird -- die Umkehrung ist das Thema des Moduls
    /// Konfigurationen.
    /// </summary>
    public class ForwardKinematicsField : MonoBehaviour
    {
        [Tooltip("Must implement SmartXR.Kinematics.IKinematicState, the same "
                 + "source as in the modules Compliance, Jacobian and Workspace.")]
        public MonoBehaviour Source;

        private IKinematicState _state;
        private Pose[] _frames = new Pose[0];
        private float[] _values = new float[0];

        /// <summary>Zahl der Gelenke, oder 0, solange nichts gelesen werden kann.</summary>
        public int Dof { get; private set; }

        /// <summary>
        /// Aktuelle Gelenkwerte in Kettenreihenfolge, Radiant bei
        /// Drehgelenken und Meter bei Schubgelenken.
        ///
        /// Das Feld wird wiederverwendet. Wer die Werte behalten will, muss
        /// sie kopieren -- im naechsten Bild stehen andere darin.
        /// </summary>
        public float[] JointValues => _values;

        /// <summary>
        /// Der Rahmen jedes Gelenks in der Welt, <b>nach</b> seiner
        /// Bewegung. Das sind die T0_i der Lehrbuecher, nur schon in
        /// Weltkoordinaten statt im Fussrahmen.
        ///
        /// Auch dieses Feld wird wiederverwendet.
        /// </summary>
        public Pose[] Frames => _frames;

        /// <summary>Pose des Werkzeugpunkts in der Welt.</summary>
        public Pose FlangePose { get; private set; }

        /// <summary>Lage des Kettenfusses in der Welt, also T0_0.</summary>
        public Pose BasePose { get; private set; }

        /// <summary>Wahr, wenn die letzte Rechnung gelungen ist.</summary>
        public bool IsReady { get; private set; }

        /// <summary>Was fehlt, oder null. Fuer eine Anzeige in der Szene.</summary>
        public string Problem { get; private set; }

        /// <summary>
        /// Liest die Quelle neu. Nach einem Roboterwechsel aufrufen, oder
        /// nachdem <see cref="Source"/> im Inspektor geaendert wurde.
        /// </summary>
        public void Rebind()
        {
            _state = Source as IKinematicState;

            if (Source == null)
                Problem = "No source assigned. Source needs an implementation "
                          + "of IKinematicState.";
            else if (_state == null)
                Problem = $"{Source.GetType().Name} does not implement IKinematicState.";
            else
                Problem = null;
        }

        private void OnEnable() => Rebind();

        private void Update() => Recompute();

        /// <summary>
        /// Rechnet neu. Oeffentlich, damit eine Pruefung oder eine
        /// Editor-Vorschau rechnen kann, ohne auf den naechsten Bildwechsel
        /// zu warten.
        /// </summary>
        public void Recompute()
        {
            IsReady = false;

            if (_state == null) Rebind();
            if (_state == null) return;

            if (!_state.IsReady)
            {
                Problem = "The chain is not readable yet.";
                return;
            }

            SerialChain chain = _state.Chain;
            float[] q = _state.JointValues;

            if (chain == null || chain.Dof == 0 || q == null || q.Length < chain.Dof)
            {
                Problem = chain == null || chain.Dof == 0
                    ? "The chain has no joints."
                    : $"The source delivers {q?.Length ?? 0} values for {chain.Dof} joints.";
                return;
            }

            Dof = chain.Dof;
            Problem = null;

            // Die Felder nur dann neu anlegen, wenn sich die Zahl der
            // Gelenke geaendert hat. Je Bild ein neues Feld waere Abfall,
            // den der Sammler jede Sekunde wieder einsammeln muss.
            if (_frames.Length != Dof) _frames = new Pose[Dof];
            if (_values.Length != Dof) _values = new float[Dof];

            System.Array.Copy(q, _values, Dof);

            BasePose = _state.Base;
            FlangePose = chain.Frames(_values, BasePose, _frames);
            IsReady = true;
        }

        /// <summary>
        /// Der Rahmen T0_i, wobei <c>i = 0</c> der Kettenfuss ist und
        /// <c>i = Dof</c> das letzte Gelenk.
        ///
        /// Diese Zaehlweise ist die der Lehrbuecher und <b>nicht</b> die des
        /// Feldes <see cref="Frames"/>: Dort steht Gelenk 1 an Platz 0. Die
        /// Verschiebung um eins ist die haeufigste Verwechslung bei
        /// Koordinatensystemen -- deshalb gibt es diese Methode, damit sie
        /// nur an einer Stelle gemacht wird.
        /// </summary>
        public Pose FrameAt(int i)
        {
            if (!IsReady) return Pose.identity;
            if (i <= 0) return BasePose;
            return i <= _frames.Length ? _frames[i - 1] : FlangePose;
        }

        /// <summary>
        /// Die Bewegungsachse von Gelenk <paramref name="index"/> in der
        /// Welt -- die Achse, um die es dreht oder laengs der es schiebt.
        /// Zaehlung ab 0 wie im Feld <see cref="Frames"/>.
        /// </summary>
        public Vector3 AxisInWorld(int index)
        {
            if (!IsReady || _state?.Chain == null) return Vector3.zero;
            if (index < 0 || index >= _frames.Length) return Vector3.zero;

            // Die Achse steht im eigenen Rahmen des Gelenks, und Frames
            // liefert diesen Rahmen nach der Bewegung. Eine Drehung um die
            // eigene Achse laesst sie unveraendert, also stimmt das auch
            // nach dem Drehen.
            return _frames[index].rotation * _state.Chain.Joints[index].Axis;
        }

        /// <summary>Ob Gelenk <paramref name="index"/> ein Drehgelenk ist.</summary>
        public bool IsRevolute(int index)
        {
            SerialChain chain = _state?.Chain;
            if (chain == null || index < 0 || index >= chain.Dof) return true;
            return chain.Joints[index].Kind == JointKind.Revolute;
        }

        /// <summary>
        /// Name von Gelenk <paramref name="index"/> aus der Kette, oder ein
        /// Ersatzname. Die Namen kommen aus dem Robotermodell und sind
        /// aussagekraeftiger als „Gelenk 3".
        /// </summary>
        public string JointName(int index)
        {
            SerialChain chain = _state?.Chain;
            if (chain == null || index < 0 || index >= chain.Dof)
                return "A" + (index + 1);

            string name = chain.Joints[index].Name;
            return string.IsNullOrEmpty(name) ? "A" + (index + 1) : name;
        }
    }
}
