using System;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Was der Stand Arbeitsraum nach aussen gibt, damit ein Modul ihm etwas
    /// anbauen kann, ohne dass die Schau das Modul kennt.
    ///
    /// WOZU
    /// ----
    /// Der Stand gehoert der Schau und laeuft ohne jedes Modul: Punktwolke,
    /// Lesart, Neuabtastung. Die Arbeitsraumflaeche gehoert dem Modul
    /// Workspace. Dessen Schau-Schicht meldet sich bei <see cref="Created"/>
    /// an und bekommt hier alles, was sie fuer die Flaeche braucht: dieselbe
    /// Kinematik, dieselben Einstellungen, dieselbe innere Grenze wie die
    /// Punkte. Die Abhaengigkeit laeuft damit nur vom Modul zur Schau.
    ///
    /// Fehlt das Modul, meldet sich niemand an, und der Stand zeigt nur die
    /// Punkte.
    /// </summary>
    public sealed class WorkspaceStationHook
    {
        /// <summary>
        /// Wird gerufen, sobald der Stand Arbeitsraum steht, noch in Start der
        /// Schau. Wer sich anmelden will, tut das vor dem Szenenstart, etwa in
        /// einer Methode mit RuntimeInitializeOnLoadMethod.
        /// </summary>
        public static event Action<WorkspaceStationHook> Created;

        /// <summary>Der Stand selbst: Buehne, Tafel, Knoepfe.</summary>
        public ShowcaseStation Station { get; }

        /// <summary>
        /// Die Schau. Fuer Koroutinen: Sie ist immer aktiv, die Buehne eines
        /// schlafenden Standes nicht.
        /// </summary>
        public FeatureShowcase Showcase { get; }

        /// <summary>Die Kinematik des Standes, im Rahmen der Buehne.</summary>
        public IRobotKinematics Kinematics { get; }

        /// <summary>
        /// Die Einstellungen, mit denen die Punkte gerade gerechnet werden,
        /// als Kopie. Aendert sich mit dem Knopf fuer die Lesart.
        /// </summary>
        public EnvelopeSettings Settings => einstellungen();

        /// <summary>
        /// Mitte des Hohlraums um die Schulter zu diesen Einstellungen, oder
        /// null, wenn es keinen gibt. Von dort aus misst
        /// <see cref="InnerBoundary"/>. Wird die innere Grenze von aussen
        /// gesucht (<see cref="InnerFromOuter"/>), ist es der Ursprung.
        /// </summary>
        public Func<EnvelopeSettings, Vector3?> InnerCenter { get; }

        /// <summary>
        /// Grenze des Hohlraums: (Mitte, Richtung, Einstellungen) nach Weite
        /// ab der Mitte, 0 fuer keine. Dieselbe Funktion, die die orangen
        /// Punkte setzt.
        /// </summary>
        public Func<Vector3, Vector3, EnvelopeSettings, float> InnerBoundary { get; }

        /// <summary>
        /// Ob die innere Grenze zu diesen Einstellungen auf den Strahlen vom
        /// Ursprung von der aeusseren Grenze nach innen gesucht wird
        /// (<c>ReachabilityEnvelope.InnerRadiusFromOuter</c>) statt um eine
        /// Hohlraummitte. So beim geschickten Arbeitsraum und immer dann, wenn
        /// auf der Achse 1 kein Hohlraum zu finden ist. Wer die aeussere
        /// Grenze schon kennt, rechnet dann selbst und spart die zweite Suche;
        /// <see cref="InnerBoundary"/> liefert dasselbe, nur teurer.
        /// </summary>
        public Func<EnvelopeSettings, bool> InnerFromOuter { get; }

        /// <summary>
        /// Der Tafeltext ohne Anbau. Wer etwas ergaenzt, ruft
        /// <c>Station.Explain(Explanation + ...)</c>.
        /// </summary>
        public string Explanation { get; }

        /// <summary>Die Lesart (erreichbar/geschickt) wurde umgeschaltet.</summary>
        public event Action SettingsChanged;

        /// <summary>Resample wurde gedrueckt: alles neu rechnen.</summary>
        public event Action Resampled;

        private readonly Func<EnvelopeSettings> einstellungen;
        private readonly Action<string> zeileSetzen;
        private readonly Action<Func<Vector3, bool>> filterSetzen;

        internal WorkspaceStationHook(
            ShowcaseStation station, FeatureShowcase schau, IRobotKinematics kinematik,
            Func<EnvelopeSettings> einstellungen,
            Func<EnvelopeSettings, Vector3?> innenMitte,
            Func<Vector3, Vector3, EnvelopeSettings, float> innen,
            Func<EnvelopeSettings, bool> innenVonAussen, string erklaerung,
            Action<string> zeileSetzen, Action<Func<Vector3, bool>> filterSetzen)
        {
            Station = station;
            Showcase = schau;
            Kinematics = kinematik;
            this.einstellungen = einstellungen;
            InnerCenter = innenMitte;
            InnerBoundary = innen;
            InnerFromOuter = innenVonAussen;
            Explanation = erklaerung;
            this.zeileSetzen = zeileSetzen;
            this.filterSetzen = filterSetzen;
        }

        /// <summary>
        /// Eine eigene Zeile unter den Messwerten der Punkte. Leer oder null
        /// nimmt sie weg.
        /// </summary>
        public void SetReadoutLine(string text) => zeileSetzen?.Invoke(text ?? "");

        /// <summary>
        /// Welche Punkte zu sehen sind, nach ihrer Lage auf der Buehne. Null
        /// zeigt alle. Gilt auch fuer jede spaeter neu gerechnete Wolke.
        /// </summary>
        public void SetPointFilter(Func<Vector3, bool> sichtbar) => filterSetzen?.Invoke(sichtbar);

        internal void MeldeEinstellungen() => SettingsChanged?.Invoke();

        internal void MeldeNeuabtastung() => Resampled?.Invoke();

        /// <summary>
        /// Ruft jeden Anbau einzeln: Ein Fehler in einem Modul darf den
        /// Aufbau der Schau nicht abbrechen, die laeuft gerade in Start.
        /// </summary>
        internal static void Melden(WorkspaceStationHook hook)
        {
            Action<WorkspaceStationHook> alle = Created;
            if (alle == null) return;
            foreach (Delegate d in alle.GetInvocationList())
            {
                try { ((Action<WorkspaceStationHook>)d)(hook); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }
    }
}
