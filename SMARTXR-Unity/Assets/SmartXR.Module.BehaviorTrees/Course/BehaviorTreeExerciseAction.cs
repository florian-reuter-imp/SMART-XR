using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.BehaviorTrees.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel: einen Ablauf bauen und ihn laufen sehen.
    ///
    /// WANN SIE ALS ERLEDIGT GILT
    /// --------------------------
    /// Wenn ein Baum einmal gelaufen **und** zu Ende gekommen ist, also von
    /// <see cref="BtRunState.Running"/> nach Success oder Failure gewechselt
    /// hat. Ein Misserfolg zaehlt ausdruecklich mit: Die Folie bittet darum,
    /// das Signal mitten in der Bewegung wegzunehmen und zuzusehen, wie der
    /// Zweig abbricht. Wer das tut, hat die Tick-Regel gesehen -- und das ist
    /// der Lehrinhalt, nicht ein gelungener Durchlauf.
    ///
    /// WARUM IN EINER EIGENEN ASSEMBLY
    /// -------------------------------
    /// Diese Datei ist das einzige Stueck des Moduls, das das
    /// Lehrinhaltssystem kennt. Sie liegt deshalb in
    /// <c>SmartXR.BehaviorTrees.Tcs</c> hinter
    /// <c>defineConstraints: ["SMARTXR_TCS"]</c> und verschwindet ohne das
    /// Paket -- dieselbe Bauweise wie bei den Modulen Steifigkeit und Jacobi.
    ///
    /// EINRICHTEN
    /// ----------
    /// Komponente neben das <see cref="BtEditorPanel"/> haengen.
    /// <see cref="SceneActionHandler.ActionName"/> steht auf
    /// <c>behavior_tree_exercise</c>.
    /// </summary>
    public class BehaviorTreeExerciseAction : SceneActionHandler
    {
        [Tooltip("The panel whose flow is watched. Empty: looked up on this "
                 + "GameObject.")]
        public BtEditorPanel Panel;

        private bool sahLauf;

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        protected override void Begin(string parametersJson)
        {
            if (Panel == null) Panel = GetComponent<BtEditorPanel>();
            sahLauf = false;
            Hint = Panel == null
                ? "No BtEditorPanel found, the exercise is skipped."
                : "Build a flow and start it.";
            if (Panel == null)
                Debug.LogWarning($"[{nameof(BehaviorTreeExerciseAction)}] No "
                                 + "BtEditorPanel found.", this);
        }

        private void Update()
        {
            if (Panel == null || IsComplete) return;

            BtStatus status = Panel.CurrentStatus;
            if (status == null) return;

            switch (status.State)
            {
                case BtRunState.Running:
                    sahLauf = true;
                    Hint = "The tree is running. Which node currently reports 'running'? "
                           + "Remove the signal while the motion is under way.";
                    break;

                case BtRunState.Success:
                    if (!sahLauf) break;
                    Hint = "Ran through. Now try the abort: remove the signal "
                           + "while something below is still under way.";
                    Complete();
                    break;

                case BtRunState.Failure:
                    if (!sahLauf) break;
                    Hint = "Aborted, and that is exactly the point: the condition higher "
                           + "up was checked again on the next tick, although something "
                           + "below was still running.";
                    Complete();
                    break;

                case BtRunState.Error:
                    Hint = "Error: " + status.Message;
                    break;
            }
        }

        public override void End() => Hint = null;
    }
}
