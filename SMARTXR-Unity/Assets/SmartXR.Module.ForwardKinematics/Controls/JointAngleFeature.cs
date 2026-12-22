using SmartXR.Interaction;
using UnityEngine;

namespace SmartXR.ForwardKinematics.Controls
{
    /// <summary>
    /// Haengt die Achsanzeige an die Feature-Registry.
    ///
    /// Sie hat nur einen Zustand -- sichtbar oder nicht --, also genuegt
    /// das Ein- und Ausschalten des Features selbst. Es gibt nichts
    /// durchzuschalten.
    ///
    /// Warum sie trotzdem ein Feature ist und nicht einfach ein Haken im
    /// Inspektor: damit sie in der Brille erreichbar ist. Dort gibt es keine
    /// F-Tasten, und die Liste an der linken Hand ist der einzige Weg,
    /// etwas ein- und auszuschalten.
    /// </summary>
    [RequireComponent(typeof(JointAngleView))]
    public class JointAngleFeature : ControllableFeature
    {
        private JointAngleView _view;

        public override string DisplayName => "Achswinkel";

        protected override void OnEnable()
        {
            _view = GetComponent<JointAngleView>();
            base.OnEnable();
        }

        protected override void OnSwitched(bool isOn) => _view?.SetVisible(isOn);
    }
}
