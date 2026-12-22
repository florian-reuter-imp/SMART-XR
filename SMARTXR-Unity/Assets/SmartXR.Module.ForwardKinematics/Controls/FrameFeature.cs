using SmartXR.Interaction;
using UnityEngine;

namespace SmartXR.ForwardKinematics.Controls
{
    /// <summary>
    /// Haengt die Rahmenanzeige an die Feature-Registry: Sie erscheint in
    /// der Liste an der linken Hand, laesst sich ein- und ausschalten, und
    /// im Fokus schaltet „weiter" das hervorgehobene Koordinatensystem
    /// durch.
    ///
    /// WARUM ALS EIGENES BAUTEIL UND EIGENE ASSEMBLY
    /// ---------------------------------------------
    /// <see cref="FrameView"/> soll ohne Eingabeschicht laufen koennen --
    /// angesteuert von einem Knopf, vom Lehrinhaltssystem oder aus einem
    /// Skript. Deshalb hat sie nur schlichte Methoden
    /// (<see cref="FrameView.Next"/> und so weiter) und keine
    /// Tastenbindung.
    ///
    /// Dieser Adapter stellt die Verbindung her. Er liegt in einer eigenen
    /// Assembly, weil er <c>SmartXR.Interaction</c> braucht -- und das ist
    /// bislang Projektcode und kein Paket. Wer das Modul in ein fremdes
    /// Projekt kopiert, laesst diesen Ordner weg und bedient die Anzeige
    /// anders.
    ///
    /// <b>Das ist die unschoene Stelle am Modul</b>, und sie ist hier
    /// vermerkt, damit sie nicht in Vergessenheit geraet: Solange die
    /// Grundlage kein Paket ist, kann dieser Ordner nicht ueber
    /// <c>versionDefines</c> von selbst verschwinden wie die
    /// Kursanbindung. Er muss von Hand weg.
    ///
    /// BELEGUNG IM FOKUS
    /// -----------------
    /// „weiter" und „zurueck" schalten das hervorgehobene Kreuz durch,
    /// einschliesslich der Stellung „alle". Die Hauptaktion springt auf
    /// „alle" zurueck -- der schnelle Weg aus einer Hervorhebung heraus,
    /// ohne rundherum zu schalten.
    /// </summary>
    [RequireComponent(typeof(FrameView))]
    public class FrameFeature : ControllableFeature
    {
        private FrameView _view;

        public override string DisplayName => "Koordinatensysteme";

        protected override void OnEnable()
        {
            _view = GetComponent<FrameView>();

            // Erst die Ansicht holen, dann anmelden: Die Basisklasse fragt
            // beim Anmelden nach DisplayName, und ein Feature ohne Ansicht
            // soll gar nicht in der Liste erscheinen.
            base.OnEnable();
        }

        protected override void OnSwitched(bool isOn)
        {
            if (_view != null) _view.enabled = isOn;
        }

        public override void OnNext() => _view?.Next();
        public override void OnPrevious() => _view?.Previous();
        public override void OnPrimary() => _view?.ShowAll();
    }
}
