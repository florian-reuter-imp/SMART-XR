using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Macht ein Objekt <b>aus der Szene</b> zum Inhalt eines Standes.
    ///
    /// WOZU, UND WARUM DAS EINE ABKEHR IST
    /// -----------------------------------
    /// Die zehn gerechneten Staende entstehen im Code, und der Grund dafuer
    /// steht in <see cref="FeatureShowcase"/>: Eine Szene, die Objekte ueber
    /// GUIDs an Skripte bindet, verliert diese Bindung, sobald ein Skript den
    /// Ordner wechselt. Genau das ist am 20.10. passiert.
    ///
    /// Fuer die Module gilt trotzdem das Gegenteil: Wer ein Modul
    /// mitnehmen will, soll es sich <b>herauskopieren</b>
    /// koennen. Eine Sicherheitszelle oder ein Ablaufeditor im Code erzeugt
    /// ist zum Abschauen nichts wert, und niemand kopiert sich eine
    /// Kugel-Stab-Kette heraus.
    ///
    /// Die Trennlinie ist deshalb:
    ///
    ///   <b>Gerechnetes</b> entsteht im Code. Es gibt dort nichts zu
    ///   kopieren ausser dem Code selbst.
    ///
    ///   <b>Aufgebautes</b> steht in der Szene. Es ist das, was jemand
    ///   mitnehmen will.
    ///
    /// WAS AUS DER SZENE KOMMT UND WAS NICHT
    /// -------------------------------------
    /// Nur der <b>Inhalt</b>. Tafel, Beschriftung, Bedienfeld und Platz auf
    /// dem Ring macht weiter die Schau, damit alle Staende gleich aussehen
    /// und gleich gross beschriftet sind. Wer den Inhalt herauskopiert,
    /// nimmt genau das mit, was er braucht, und nicht die Moebel.
    ///
    /// EIN UND AUS STATT AUFBAUEN UND ABREISSEN
    /// ----------------------------------------
    /// Ein Szenenstand wird nicht erzeugt und zerstoert, sondern
    /// ein- und ausgeschaltet: Er haengt unter der Buehne seines Standes, und
    /// die schaltet <see cref="ShowcaseStation.Sleep"/> ab. Beim Start ist
    /// er deshalb aus, auch seine Ausloesebereiche. Das ist Absicht: Sonst
    /// wirkt eine Sicherheitszone quer durch den ganzen Ring.
    /// </summary>
    [AddComponentMenu("SMART-XR/Showcase: content of a station")]
    public sealed class ShowcaseSceneContent : MonoBehaviour
    {
        [Tooltip("Header line of the board.")]
        public string Title = "Untitled";

        [Tooltip("The explanatory text on the board.")]
        [TextArea(3, 10)]
        public string Explanation = "";

        /// <summary>
        /// Reihenfolge auf dem Ring, kleiner zuerst.
        ///
        /// Ohne das haengt der Platz an der Reihenfolge, in der Unity die
        /// Objekte findet, und die ist nicht zugesichert. Dann steht ein
        /// Stand morgen woanders als heute, und das Bild aus der Brille passt
        /// zu keinem zweiten.
        /// </summary>
        [Tooltip("Order on the ring. A smaller number comes first.")]
        public int Order;

        /// <summary>Der Stand, sobald die Schau ihn angelegt hat.</summary>
        public ShowcaseStation Station { get; private set; }

        internal void AttachTo(FeatureShowcase schau)
        {
            if (Station != null) return;
            Station = schau.StationFromScene(this);
        }

        /// <summary>
        /// Verankert Articulation Bodies, falls welche dabei sind.
        ///
        /// Ein Szenenstand wird beim Anmelden unter die Buehne gehaengt, und
        /// damit verschiebt sich sein Transform. Eine Articulation-Hierarchie
        /// haelt ihre Lage aber im Physikmotor: Ohne Nachziehen rechnet der
        /// Solver mit der alten Lage weiter, und das Modell zerfaellt
        /// sichtbar. Dasselbe hat am 21.10. die Staende 10 und 11 zerlegt.
        /// </summary>
        internal void Anchor()
        {
            // Dieselbe Arbeit wie bei den Staenden aus dem Projekt, und
            // dieselbe Begruendung: siehe ShowcaseRobots.Verankern.
            if (GetComponentInChildren<ArticulationBody>(true) == null) return;
            ShowcaseRobots.Anchor(gameObject);
        }
    }
}
