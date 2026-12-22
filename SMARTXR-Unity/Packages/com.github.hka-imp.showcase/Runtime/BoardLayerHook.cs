using System;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Was ein Stand nach aussen gibt, damit eine Schicht seine Tafeln als
    /// Compositor-Ebenen zeigen kann, ohne dass die Schau Composition Layers
    /// oder OpenXR kennt.
    ///
    /// WOZU
    /// ----
    /// Befund aus der Brille: Die Tafeln flimmern staerker als der Rest der
    /// Szene. Eine Weltflaeche wird zweimal abgetastet, erst ins Augenbild
    /// und dann vom Compositor noch einmal verzerrt; feine Schrift leidet
    /// darunter am meisten. Eine Quad-Ebene gibt dem Compositor die Tafel
    /// als eigenes Bild, das er nur einmal abtastet.
    ///
    /// Der Prototyp lief an Stand 0. Befund danach: *"der layer modus ist
    /// deutlich besser, bitte fuer alle so machen"*. Seitdem bietet jeder
    /// Stand seine Tafel an, und weitere Tafeln (die Lektionen) kommen ueber
    /// <see cref="Offer"/> dazu.
    ///
    /// Es laeuft wie bei <see cref="WorkspaceStationHook"/>: Die Schicht
    /// <c>SmartXR.Showcase.Layers</c> meldet sich bei <see cref="Created"/>
    /// an und baut die Ebene an. Fehlt das Paket
    /// <c>com.unity.xr.compositionlayers</c>, wird die Schicht nicht
    /// uebersetzt, niemand meldet sich an, und die Tafeln bleiben, wie sie
    /// sind.
    /// </summary>
    public sealed class BoardLayerHook
    {
        /// <summary>
        /// Wird gerufen, sobald ein Stand eine Tafel anbietet: seine eigene
        /// noch in Start der Schau, weitere spaeter. Anmelden vor dem
        /// Szenenstart, etwa mit RuntimeInitializeOnLoadMethod.
        /// </summary>
        public static event Action<BoardLayerHook> Created;

        /// <summary>
        /// Wird gerufen, wenn ein Stand den einen, globalen Umschalter
        /// "Ebene oder Weltflaeche" tragen soll. Die Schau bittet darum
        /// genau einmal, an Stand 0.
        /// </summary>
        public static event Action<ShowcaseStation> SwitchRequested;

        /// <summary>Der Stand selbst: Tafel, Knoepfe, Wecken und Schlafen.</summary>
        public ShowcaseStation Station { get; }

        /// <summary>
        /// Die Schau, oder null, wenn die Tafel spaeter von aussen kam.
        /// </summary>
        public FeatureShowcase Showcase { get; }

        /// <summary>
        /// Die Tafel, die Ebene werden soll. Meist <see cref="ShowcaseStation.Board"/>,
        /// bei einer Lektion deren eigene Flaeche.
        /// </summary>
        public Canvas Board { get; }

        internal BoardLayerHook(ShowcaseStation station, FeatureShowcase schau, Canvas tafel)
        {
            Station = station;
            Showcase = schau;
            Board = tafel;
        }

        /// <summary>
        /// Bietet eine weitere Tafel eines Standes als Ebene an, etwa die
        /// Lektion neben dem Bedienfeld. Sie folgt derselben Einstellung wie
        /// die Tafel des Standes und ist nur an einem wachen Stand Ebene.
        /// </summary>
        public static void Offer(ShowcaseStation station, Canvas tafel)
        {
            if (station == null || tafel == null) return;
            Melden(new BoardLayerHook(station, null, tafel));
        }

        /// <summary>
        /// Ruft jeden Anbau einzeln: Ein Fehler in einer Schicht darf den
        /// Aufbau der Schau nicht abbrechen, die laeuft gerade in Start.
        /// </summary>
        internal static void Melden(BoardLayerHook haken)
        {
            Action<BoardLayerHook> alle = Created;
            if (alle == null) return;
            foreach (Delegate d in alle.GetInvocationList())
            {
                try { ((Action<BoardLayerHook>)d)(haken); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        /// <summary>Bittet die Schicht, den globalen Umschalter an diesen Stand zu haengen.</summary>
        internal static void MeldenSchalter(ShowcaseStation station)
        {
            Action<ShowcaseStation> alle = SwitchRequested;
            if (alle == null) return;
            foreach (Delegate d in alle.GetInvocationList())
            {
                try { ((Action<ShowcaseStation>)d)(station); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }
    }
}
