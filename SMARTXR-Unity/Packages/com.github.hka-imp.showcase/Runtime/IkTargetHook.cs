using System;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Was der Stand Rueckwaertstransformation nach aussen gibt, damit eine
    /// Schicht mit XR-Bezug sein Ziel greifbar machen kann, ohne dass die
    /// Schau XRI kennt.
    ///
    /// WOZU
    /// ----
    /// Vorgabe: Die gelbe Zielkugel soll sich in VR greifen lassen. Solange
    /// sie gehalten wird, steht die Bahn, und das Ziel folgt der Hand, Lage
    /// und Drehung; losgelassen bleibt es stehen, bis "Play" die Bahn
    /// weiterspielt. Die Schau darf XRI nicht kennen, also laeuft es wie bei
    /// <see cref="WorkspaceStationHook"/>: Wer greifen kann, meldet sich bei
    /// <see cref="Created"/> an, haengt den Griff an <see cref="Target"/> und
    /// meldet <see cref="Grab"/> und <see cref="Release"/>.
    ///
    /// Fehlt so eine Schicht, meldet sich niemand an, und der Stand zeigt
    /// nur die Bahn.
    /// </summary>
    public sealed class IkTargetHook
    {
        /// <summary>
        /// Wird gerufen, sobald der Stand steht, noch in Start der Schau.
        /// Anmelden vor dem Szenenstart, etwa mit RuntimeInitializeOnLoadMethod.
        /// </summary>
        public static event Action<IkTargetHook> Created;

        /// <summary>Der Stand selbst: Buehne, Tafel, Knoepfe.</summary>
        public ShowcaseStation Station { get; }

        /// <summary>
        /// Das Ziel: ein leerer Rahmen mit dem Posenbild (PoseGlyph) als
        /// Kind, dessen gelbe Kugel einen Collider traegt. Koerper und Griff
        /// haengt der an, der sich anmeldet; XRI sammelt den Collider des
        /// Kindes von selbst ein. Die Lage relativ zur Buehne ist die
        /// Zielpose, die der Stand loest. Der Stand liest sie aus der
        /// Weltlage: XRI haengt das Gegriffene beim Greifen aus der Buehne
        /// aus, die lokale Lage ist dann die Weltlage.
        /// </summary>
        public Transform Target { get; }

        /// <summary>Ob das Ziel gerade gehalten wird.</summary>
        public bool Held { get; private set; }

        internal IkTargetHook(ShowcaseStation station, Transform target)
        {
            Station = station;
            Target = target;
        }

        internal static void Melden(IkTargetHook haken) => Created?.Invoke(haken);

        /// <summary>Das Ziel wurde gegriffen: Die Bahn haelt an.</summary>
        public void Grab()
        {
            Held = true;
            Station.SetPaused(true);
        }

        /// <summary>
        /// Das Ziel wurde losgelassen. Es bleibt, wo es ist, bis "Play" die
        /// Bahn weiterspielt.
        /// </summary>
        public void Release() => Held = false;
    }
}
