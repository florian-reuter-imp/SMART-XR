using SmartXR.Interaction;
using UnityEngine;

namespace SmartXR.Safety.Controls
{
    /// <summary>
    /// Haengt die Zonenanzeige an die Feature-Registry: Die Zonen erscheinen
    /// in der Liste an der linken Hand und lassen sich ein- und ausblenden.
    ///
    /// <b>Das Ausblenden schaltet die Zonen nicht ab.</b> Sie wirken weiter,
    /// man sieht sie nur nicht -- und genau das ist der Lehrinhalt: In der
    /// Wirklichkeit sieht man eine Lichtschranke auch nicht. Wer hier die
    /// Sichtbarkeit mit der Wirksamkeit verwechselt, hat die Zone nicht
    /// verstanden.
    ///
    /// Die Hauptaktion setzt die Zaehler zurueck. Das ist in einer Lehrszene
    /// noetiger, als es klingt: Wer mit dem Controller durch eine Zone
    /// greift und das Objekt dabei zerstoert oder deaktiviert, hinterlaesst
    /// einen Eintritt ohne Austritt -- und der Roboter bleibt gebremst.
    /// </summary>
    [RequireComponent(typeof(SafetyZoneView))]
    public class SafetyZoneFeature : ControllableFeature
    {
        private SafetyZoneView _view;
        private SafetyZoneController _controller;

        public override string DisplayName => "Sicherheitszonen";

        protected override void OnEnable()
        {
            _view = GetComponent<SafetyZoneView>();
            _controller = GetComponent<SafetyZoneController>()
                          ?? GetComponentInParent<SafetyZoneController>();
            base.OnEnable();
        }

        protected override void OnSwitched(bool isOn) => _view?.SetVisible(isOn);

        public override void OnPrimary() => _controller?.Reset();
    }
}
