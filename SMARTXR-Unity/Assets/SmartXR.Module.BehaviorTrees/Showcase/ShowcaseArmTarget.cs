using SmartXR.Kinematics.Drives;
using SmartXR.Showcase;
using UnityEngine;

namespace SmartXR.BehaviorTrees.Showcase
{
    /// <summary>
    /// Das Bewegungsziel des Standes: faehrt das Modell der Schau in
    /// Gelenkwinkeln von einer Haltung zur naechsten.
    ///
    /// Der Baum befiehlt nur ein Ziel und fragt danach, ob es erreicht ist.
    /// Gefahren wird hier, im Takt des Standes und nicht im Tick des Baums:
    /// Eine Aktion arbeitet auch zwischen zwei Ticks weiter.
    ///
    /// Ohne Modell laeuft die Zeit trotzdem, damit der Baum dieselben
    /// Zustaende durchlaeuft; die Tafel sagt dann, dass nichts zu sehen ist.
    /// </summary>
    public sealed class ShowcaseArmTarget : IBtMotionTarget
    {
        /// <summary>Geschwindigkeit der schnellsten Achse, Grad je Sekunde.</summary>
        public float DegreesPerSecond = 60f;

        private readonly ShowcaseModel _modell;
        private readonly float[] _q;
        private float[] _von;
        private float[] _nach;
        private float _dauer;
        private float _zeit;
        private bool _faehrt;
        private bool _fertig;

        public ShowcaseArmTarget(ShowcaseModel modell, int achsen)
        {
            _modell = modell;
            _q = new float[Mathf.Max(1, achsen)];
        }

        /// <summary>Die aktuellen Winkel in Bogenmass.</summary>
        public float[] Joints => _q;

        public bool IsMoving => _faehrt;

        public bool BeginJoints(float[] radians, out string problem)
        {
            problem = null;
            if (radians == null || radians.Length == 0)
            {
                problem = "no joint values";
                return false;
            }

            _von = (float[])_q.Clone();
            _nach = (float[])_q.Clone();
            float weitester = 0f;
            int n = Mathf.Min(radians.Length, _q.Length);
            for (int i = 0; i < n; i++)
            {
                float ziel = radians[i];

                // In den Grenzen, die das Modell selbst nennt.
                IJointActuator antrieb = _modell?.Actuator(i);
                if (antrieb != null && antrieb.HasLimits)
                    ziel = Mathf.Clamp(ziel, antrieb.Lower, antrieb.Upper);

                _nach[i] = ziel;
                weitester = Mathf.Max(weitester, Mathf.Abs(ziel - _von[i]));
            }

            _dauer = Mathf.Max(0.4f, weitester * Mathf.Rad2Deg / Mathf.Max(1f, DegreesPerSecond));
            _zeit = 0f;
            _faehrt = true;
            _fertig = false;
            return true;
        }

        public bool BeginPose(Vector3 position, Quaternion rotation, out string problem)
        {
            problem = "this stand moves in joint angles only";
            return false;
        }

        public BtNodeStatus Poll()
        {
            if (_faehrt) return BtNodeStatus.Running;
            return _fertig ? BtNodeStatus.Success : BtNodeStatus.Idle;
        }

        /// <summary>Haelt an, wo der Arm gerade steht.</summary>
        public void Halt()
        {
            _faehrt = false;
            _fertig = false;
        }

        /// <summary>Setzt den Arm ohne Fahrt auf eine Haltung.</summary>
        public void Jump(float[] radians)
        {
            Halt();
            if (radians == null) return;
            int n = Mathf.Min(radians.Length, _q.Length);
            for (int i = 0; i < n; i++) _q[i] = radians[i];
            _modell?.Set(_q);
        }

        /// <summary>Vom Takt des Standes gerufen; dt ist null, wenn er steht.</summary>
        public void Advance(float dt)
        {
            if (!_faehrt) return;

            _zeit += dt;
            float s = Mathf.Clamp01(_zeit / _dauer);
            // Weich an und weich aus.
            float w = s * s * (3f - 2f * s);
            for (int i = 0; i < _q.Length; i++)
                _q[i] = Mathf.Lerp(_von[i], _nach[i], w);
            _modell?.Set(_q);

            if (s >= 1f)
            {
                _faehrt = false;
                _fertig = true;
            }
        }
    }
}
