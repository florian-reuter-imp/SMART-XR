using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.Compliance.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel: dasselbe Ellipsoid in beiden Lesarten ansehen.
    ///
    /// WORUM ES GEHT
    /// -------------
    /// Folie 6 des Kapitels behauptet, dieselbe Physik sehe in den beiden
    /// Lesarten unterschiedlich dramatisch aus — ein Verhaeltnis von 100
    /// erscheint in der Energielesart als 10. Das glaubt man erst, wenn man
    /// es umschalten sieht. Genau das ist diese Handlung: Sie gilt als
    /// erledigt, sobald beide Lesarten einmal zu sehen waren.
    ///
    /// WARUM SIE IN EINER EIGENEN ASSEMBLY LIEGT
    /// -----------------------------------------
    /// Diese Datei ist das einzige Stueck des Moduls, das das
    /// Lehrinhaltssystem kennt. Sie liegt deshalb in
    /// <c>SmartXR.Compliance.Tcs</c>, und diese Assembly verschwindet, wenn
    /// das TCS-Paket nicht im Projekt ist — dieselbe Bauweise wie bei den
    /// realvirtual- und ROS-Bruecken.
    ///
    /// Dadurch gilt beides gleichzeitig: Wer nur das Ellipsoid will, nimmt
    /// das Modul ohne Kursinhalt und ohne TCS. Wer das Kapitel will, legt das
    /// Prefab in die Szene, und die Folie loest die Uebung aus.
    ///
    /// EINRICHTEN
    /// ----------
    /// Komponente neben die <see cref="ComplianceEllipsoidView"/> haengen.
    /// <see cref="SceneActionHandler.ActionName"/> steht auf
    /// <c>stiffness_comparison</c> — denselben Namen nennt das Kapitel.
    /// </summary>
    public class ComplianceComparisonAction : SceneActionHandler
    {
        [Tooltip("The view whose reading is switched. Empty: looked up "
                 + "on this GameObject.")]
        public ComplianceEllipsoidView View;

        [Tooltip("Reading the exercise starts with.")]
        public ComplianceEllipsoidShape.Reading StartsWith
            = ComplianceEllipsoidShape.Reading.Deflection;

        /// <summary>Was in dieser Uebung schon zu sehen war.</summary>
        private bool sahAuslenkung, sahEnergie;

        /// <summary>Lesart vor der Uebung, wird am Ende zurueckgesetzt.</summary>
        private ComplianceEllipsoidShape.Reading vorher;

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        protected override void Begin(string parametersJson)
        {
            if (View == null) View = GetComponent<ComplianceEllipsoidView>();
            if (View == null)
            {
                // Kein Absturz: Die Folie bleibt lesbar, nur die Uebung
                // entfaellt. Dass hier etwas fehlt, sagt das Protokoll.
                Debug.LogWarning($"[{nameof(ComplianceComparisonAction)}] No "
                                 + "ComplianceEllipsoidView found, the exercise is skipped.", this);
                return;
            }

            vorher = View.Reading;
            sahAuslenkung = sahEnergie = false;
            Zeigen(StartsWith);
        }

        /// <summary>
        /// Schaltet die Lesart um. Aus der Szene aufrufen — Knopf, Griff,
        /// Sprachbefehl, was auch immer dort bedient wird.
        /// </summary>
        public void Toggle()
        {
            if (View == null) return;
            Zeigen(View.Reading == ComplianceEllipsoidShape.Reading.Deflection
                       ? ComplianceEllipsoidShape.Reading.Energy
                       : ComplianceEllipsoidShape.Reading.Deflection);
        }

        private void Zeigen(ComplianceEllipsoidShape.Reading lesart)
        {
            View.Reading = lesart;
            if (lesart == ComplianceEllipsoidShape.Reading.Deflection) sahAuslenkung = true;
            else sahEnergie = true;

            Hint = sahAuslenkung && sahEnergie
                ? "Seen both readings. The directions stayed the same, "
                  + "only the shape changed."
                : "Now look at the other reading.";

            // Fertig, sobald beide einmal dran waren. Erst dann hat die
            // Behauptung der Folie eine Grundlage.
            if (sahAuslenkung && sahEnergie) Complete();
        }

        public override void End()
        {
            if (View != null) View.Reading = vorher;
            Hint = null;
        }
    }
}
