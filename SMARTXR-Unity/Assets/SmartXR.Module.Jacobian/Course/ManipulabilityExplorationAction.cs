using SmartXR.Kinematics;
using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.Jacobian.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel „Jacobi-Matrix und Analyse".
    ///
    /// WORUM ES GEHT
    /// -------------
    /// Zwei Dinge soll man am Ende gesehen haben:
    ///
    ///   1. Dass die Manipulierbarkeit von der Stellung abhaengt — gross mit
    ///      angewinkeltem Arm in der Mitte des Arbeitsraums, klein am Rand.
    ///      Erledigt ist die Uebung, wenn beides einmal vorkam.
    ///   2. Dass die **gemischte** Konditionszahl von der Laengeneinheit
    ///      abhaengt und die getrennte nicht. Dazu rechnet
    ///      <see cref="Hint"/> dieselbe Matrix in Metern und in Millimetern
    ///      durch und zeigt beide Zahlen nebeneinander.
    ///
    /// Punkt 2 wird nicht erzwungen — man kann niemandem anmerken, ob er eine
    /// Zahl gelesen hat. Erzwingen liesse sich nur ein Knopfdruck, und der
    /// beweist nichts.
    ///
    /// EINRICHTEN
    /// ----------
    /// Komponente neben das <see cref="JacobianField"/> haengen.
    /// <see cref="SceneActionHandler.ActionName"/> steht auf
    /// <c>manipulability_exploration</c>.
    /// </summary>
    public class ManipulabilityExplorationAction : SceneActionHandler
    {
        [Tooltip("Source of the computation. Empty: looked up on this GameObject.")]
        public JacobianField Field;

        [Tooltip("From this translational manipulability (m^3) on, the "
                 + "posture counts as good.")]
        public double GoodAbove = 0.02;

        [Tooltip("Below this manipulability the posture counts as bad.")]
        public double PoorBelow = 0.005;

        [Tooltip("How often the unit comparison is recomputed, in seconds. "
                 + "It costs two extra decompositions; per frame that would be "
                 + "wasted on the headset.")]
        public float ComparisonInterval = 0.25f;

        private bool sahGut, sahSchlecht;
        private string vergleich = "";
        private float naechsterVergleich;

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        protected override void Begin(string parametersJson)
        {
            if (Field == null) Field = GetComponent<JacobianField>();
            sahGut = sahSchlecht = false;
            vergleich = "";
            naechsterVergleich = 0f;
            Hint = Field == null
                ? "No JacobianField found, the exercise is skipped."
                : "Move the robot through different postures.";
            if (Field == null)
                Debug.LogWarning($"[{nameof(ManipulabilityExplorationAction)}] No "
                                 + "JacobianField found.", this);
        }

        private void Update()
        {
            if (Field?.Latest == null || IsComplete) return;

            double w = Field.Latest.TranslationalManipulability;
            if (w >= GoodAbove) sahGut = true;
            if (w <= PoorBelow) sahSchlecht = true;

            Hint = Zeile(w);
            if (sahGut && sahSchlecht) Complete();
        }

        private string Zeile(double w)
        {
            string stand = sahGut && sahSchlecht
                ? "Seen both."
                : sahGut ? "Now find a bad posture too: stretched far out."
                : sahSchlecht ? "Now a good one too: bend the arm, middle of the workspace."
                : "Nothing notable yet.";

            var a = Field.Latest;

            // Der Vergleich kostet zwei weitere Zerlegungen. Je Bild waere das
            // Verschwendung, und auf einer Brille zaehlt jedes Zehntel einer
            // Millisekunde.
            if (Time.unscaledTime >= naechsterVergleich)
            {
                vergleich = Einheitenvergleich();
                naechsterVergleich = Time.unscaledTime
                                    + Mathf.Max(ComparisonInterval, 0.05f);
            }
            return $"Manipulability {w:0.0000} m^3   "
                 + $"translational condition {a.TranslationalConditionNumber:0.0}"
                 + System.Environment.NewLine + vergleich
                 + System.Environment.NewLine + stand;
        }

        /// <summary>
        /// Rechnet dieselbe Matrix in Metern und in Millimetern durch.
        ///
        /// Die getrennte Konditionszahl kommt beide Male gleich heraus, die
        /// gemischte nicht — und genau das ist die Aussage der Folie. Hier
        /// steht es als Zahl da, nicht als Behauptung.
        /// </summary>
        public string Einheitenvergleich()
        {
            double[,] j = Field?.LastJacobian;
            if (j == null) return "";

            int n = j.GetLength(1);
            var inMillimetern = new double[6, n];
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < n; c++)
                    inMillimetern[r, c] = r < 3 ? j[r, c] * 1000.0 : j[r, c];

            var m = JacobianAnalysis.Compute(j);
            var mm = JacobianAnalysis.Compute(inMillimetern);

            return $"mixed in m: {m.MixedConditionNumber:0.0}   "
                 + $"in mm: {mm.MixedConditionNumber:0.0}   "
                 + $"(separated it stays {m.TranslationalConditionNumber:0.0})";
        }

        public override void End() => Hint = null;
    }
}
