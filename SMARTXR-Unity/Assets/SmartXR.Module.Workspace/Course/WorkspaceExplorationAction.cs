using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.Workspace.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel Arbeitsraum: die Huelle einmal einblenden und
    /// wieder ausblenden.
    ///
    /// WANN SIE ALS ERLEDIGT GILT
    /// --------------------------
    /// Wenn die Huelle einmal sichtbar <b>und</b> danach einmal unsichtbar
    /// war. Beides, und in dieser Reihenfolge -- denn nur wer sie wieder
    /// wegnimmt, hat den Roboter ohne sie gesehen und kann die beiden Bilder
    /// vergleichen. Das Vergleichen ist der Lehrinhalt, nicht das Einblenden.
    ///
    /// Die Startstellung zaehlt nicht mit: Steht die Huelle beim Beginn
    /// schon sichtbar, muss sie trotzdem erst weg und wieder her.
    ///
    /// WARUM IN EINER EIGENEN ASSEMBLY
    /// -------------------------------
    /// Diese Datei ist das einzige Stueck des Moduls, das das
    /// Lehrinhaltssystem kennt. Sie liegt deshalb in
    /// <c>SmartXR.Workspace.Tcs</c> hinter
    /// <c>defineConstraints: ["SMARTXR_TCS"]</c> und verschwindet ohne das
    /// Paket -- dieselbe Bauweise wie bei Steifigkeit, Jacobi und
    /// Verhaltensbaeumen.
    ///
    /// EINRICHTEN
    /// ----------
    /// Komponente neben die <see cref="WorkspaceHullView"/> haengen.
    /// <see cref="SceneActionHandler.ActionName"/> steht auf
    /// <c>workspace_exploration</c>.
    /// </summary>
    public class WorkspaceExplorationAction : SceneActionHandler
    {
        [Tooltip("The hull whose visibility is watched. Empty: looked up on "
                 + "this GameObject.")]
        public WorkspaceHullView View;

        private bool _sahSichtbar;
        private bool _sahUnsichtbar;

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        protected override void Begin(string parametersJson)
        {
            if (View == null) View = GetComponent<WorkspaceHullView>();

            _sahSichtbar = false;
            _sahUnsichtbar = false;

            if (View == null)
            {
                Hint = "No WorkspaceHullView found, the exercise is skipped.";
                Debug.LogWarning($"[{nameof(WorkspaceExplorationAction)}] No "
                                 + "WorkspaceHullView found.", this);
                return;
            }

            Hint = "Show the workspace hull.";
            View.VisibilityChanged += OnVisibilityChanged;
        }

        private void OnVisibilityChanged(bool visible)
        {
            if (IsComplete) return;

            if (visible)
            {
                _sahSichtbar = true;
                Hint = "Move to the edge. Look at the centre above the base: "
                       + "the hull is closed there, the robot cannot get there. "
                       + "Then hide it again.";
                return;
            }

            // Ausblenden zaehlt nur, wenn vorher eingeblendet wurde. Sonst
            // waere die Uebung mit einem Druck auf den Knopf erledigt, ohne
            // dass jemand die Huelle gesehen hat.
            if (!_sahSichtbar) return;

            _sahUnsichtbar = true;
            Hint = "And that is the comparison: the same robot, once with and "
                   + "once without its boundary.";
            Complete();
        }

        public override void End()
        {
            if (View != null) View.VisibilityChanged -= OnVisibilityChanged;
            Hint = null;
        }

        /// <summary>
        /// Wie weit die Uebung ist, fuer eine Anzeige in der Szene.
        /// </summary>
        public string Progress =>
            _sahUnsichtbar ? "done"
            : _sahSichtbar ? "shown, now hide it again"
            : "not shown yet";
    }
}
