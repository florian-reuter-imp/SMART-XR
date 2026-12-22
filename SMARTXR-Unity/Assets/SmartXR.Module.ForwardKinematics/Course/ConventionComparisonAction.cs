using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.ForwardKinematics.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel Konventionen: zwei Rechnungen, ein Flansch.
    ///
    /// WANN SIE ALS ERLEDIGT GILT
    /// --------------------------
    /// Wenn Kette und abgeleitetes Modell in <b>zwei deutlich
    /// verschiedenen</b> Stellungen uebereingestimmt haben.
    ///
    /// Die Abschlussbedingung ist hier der Lehrinhalt selbst, nicht eine
    /// Huerde davor. Bei einer einzigen Stellung koennte die
    /// Uebereinstimmung Zufall sein -- zwei falsche Beschreibungen koennen
    /// sich an einem Punkt treffen. Bei zwei weit auseinanderliegenden
    /// Stellungen nicht mehr.
    ///
    /// Genau so prueft das Projekt eine Ableitung auch: nicht an einer
    /// Stellung, sondern an vielen, und gemeldet wird der groesste
    /// Abstand. Die Uebung macht aus diesem Verfahren eine Handlung.
    ///
    /// WAS SIE AUSDRUECKLICH NICHT VERLANGT
    /// ------------------------------------
    /// Dass der Lernende die Stellung „richtig" trifft. Jede zweite
    /// Stellung taugt, solange sie sich von der ersten genug unterscheidet.
    /// Es gibt hier keine Loesung zu finden, nur eine Beobachtung zu machen.
    /// </summary>
    public class ConventionComparisonAction : SceneActionHandler
    {
        [Tooltip("The convention comparison. Empty: looked up on this GameObject.")]
        public ConventionView View;

        [Tooltip("The source of the joint values. Empty: looked up on this GameObject.")]
        public ForwardKinematicsField Field;

        [Tooltip("Up to this distance in millimetres the two computations "
                 + "count as agreeing.")]
        public float ToleranceMillimetres = 1f;

        [Tooltip("This far the two postures must differ, in degrees, "
                 + "summed over all joints.")]
        public float RequiredSpreadDegrees = 60f;

        private float[] _firstPose;
        private bool _sawFirst;

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        protected override void Begin(string parametersJson)
        {
            if (View == null) View = GetComponent<ConventionView>();
            if (Field == null) Field = GetComponent<ForwardKinematicsField>();

            _firstPose = null;
            _sawFirst = false;

            if (View == null || Field == null)
            {
                Hint = "ConventionView or ForwardKinematicsField is missing, the "
                       + "exercise is skipped.";
                Debug.LogWarning($"[{nameof(ConventionComparisonAction)}] {Hint}", this);
                return;
            }

            Hint = "Read the distance on the board.";
        }

        private void Update()
        {
            if (View == null || Field == null || IsComplete) return;
            if (!Field.IsReady) return;

            if (!View.HasModel)
            {
                // Kein geschlossenes Modell heisst: Es gibt nichts zu
                // vergleichen. Das ist kein Fehler des Lernenden, und die
                // Uebung soll ihn nicht in eine Sackgasse schicken.
                Hint = "There is no closed-form model for this robot, so there is "
                       + "no second computation to compare. "
                       + View.Verdict;
                return;
            }

            bool agrees = View.FlangeDistance * 1000f <= ToleranceMillimetres;
            if (!agrees)
            {
                Hint = $"The two computations lie {View.FlangeDistance * 1000f:F2} mm "
                       + "apart. That is the case where one of the two "
                       + "descriptions does not match the robot.";
                return;
            }

            if (!_sawFirst)
            {
                _firstPose = (float[])Field.JointValues.Clone();
                _sawFirst = true;
                Hint = "They agree. Now move several joints into a clearly "
                       + "different posture; with one posture it could be "
                       + "coincidence.";
                return;
            }

            float spread = Spread(_firstPose, Field.JointValues);
            if (spread < RequiredSpreadDegrees)
            {
                Hint = $"Still too close to the first posture ({spread:F0}° of "
                       + $"{RequiredSpreadDegrees:F0}°). Keep moving.";
                return;
            }

            Hint = $"Agreed twice, {spread:F0}° apart. So it is no "
                   + "coincidence: both descriptions compute the same arm, and "
                   + "they differ only by the fixed offsets at base "
                   + "and tool.";
            Complete();
        }

        /// <summary>
        /// Wie weit zwei Stellungen auseinanderliegen: die Summe der
        /// Gelenkunterschiede in Grad.
        ///
        /// Summe und nicht Maximum, damit auch viele kleine Aenderungen
        /// zaehlen -- wer sechs Gelenke um je 15 Grad bewegt, hat die
        /// Stellung deutlich geaendert, auch wenn kein einzelnes weit
        /// gefahren ist.
        /// </summary>
        private static float Spread(float[] a, float[] b)
        {
            if (a == null || b == null) return 0f;

            float sum = 0f;
            int n = Mathf.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
                sum += Mathf.Abs(b[i] - a[i]) * Mathf.Rad2Deg;

            return sum;
        }

        public override void End() => Hint = null;
    }
}
