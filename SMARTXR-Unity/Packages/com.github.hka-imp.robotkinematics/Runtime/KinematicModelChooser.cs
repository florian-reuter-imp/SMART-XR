using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>Was <see cref="KinematicModelChooser"/> entschieden hat.</summary>
    public sealed class KinematicModelChoice
    {
        /// <summary>Das Modell, mit dem gerechnet werden soll.</summary>
        public IRobotKinematics Kinematics;

        /// <summary>
        /// Lage des Modellfusses im Rahmen des Kettenfusses. Bei der
        /// geschlossenen Loesung steht hier die abgeleitete Basis, beim
        /// numerischen Weg die Einheitslage.
        /// </summary>
        public Pose Base = Pose.identity;

        /// <summary>
        /// Lage des Werkzeugpunkts im Flanschrahmen des Modells. Zusammen
        /// mit <see cref="Base"/> gilt:
        ///     Pose in der Kette = Base * Modell(q) * Tool
        /// Beim numerischen Weg ist beides die Einheitslage, weil die Kette
        /// den Werkzeugpunkt schon selbst enthaelt.
        /// </summary>
        public Pose Tool = Pose.identity;

        /// <summary>Geschlossene Loesung (alle Stellungen) oder numerisch (eine)?</summary>
        public bool Closed;

        public ChainAnalysis Analysis;

        /// <summary>Nur gesetzt, wenn die Bauart ueberhaupt zu OPW passt.</summary>
        public OpwDerivation Derivation;

        public string Verdict;

        public override string ToString() => Verdict;
    }

    /// <summary>
    /// Entscheidet, mit welchem Verfahren ein Roboter gerechnet wird.
    ///
    /// Dieselbe Frage stellt sich an vielen Stellen — beim Import eines
    /// Modells, beim Aufbau einer Szene, beim Prueflauf ueber die
    /// Bibliothek. Sie hier einmal zu beantworten verhindert, dass drei
    /// Stellen zu drei verschiedenen Ergebnissen kommen.
    ///
    /// Die Reihenfolge ist absichtlich streng:
    ///   1. Passt die Bauart zu OPW? (<see cref="ChainAnalysis"/>)
    ///   2. Lassen sich daraus Kennwerte ableiten, die die Kette
    ///      nachrechnen? (<see cref="OpwFromChain"/>)
    ///   3. Erst wenn beides zutrifft, wird geschlossen gerechnet.
    ///
    /// Sonst bleibt es beim numerischen Loeser. Der ist langsamer und
    /// liefert nur die naechstgelegene Stellung, funktioniert aber immer.
    /// Lieber eine Stellung, die stimmt, als acht, die falsch sind.
    /// </summary>
    public static class KinematicModelChooser
    {
        public static KinematicModelChoice Choose(SerialChain chain)
        {
            var choice = new KinematicModelChoice();
            if (chain == null || chain.Dof == 0)
            {
                choice.Verdict = "Keine Kette — kein Modell.";
                return choice;
            }

            choice.Analysis = ChainAnalysis.Analyze(chain);

            if (choice.Analysis.IsOpwConformant)
            {
                choice.Derivation = OpwFromChain.Derive(chain);
                if (choice.Derivation.Usable)
                {
                    choice.Kinematics = new OpwRobot(choice.Derivation.Parameters);
                    choice.Base = choice.Derivation.Base;
                    choice.Tool = choice.Derivation.Tool;
                    choice.Closed = true;
                    choice.Verdict = "Closed-form (OPW): eight postures, "
                                     + $"cross-check {choice.Derivation.MaxPositionError * 1000f:F2} mm.";
                    return choice;
                }
            }

            choice.Kinematics = new SerialChainKinematics(chain);
            choice.Closed = false;
            choice.Verdict = choice.Analysis.IsOpwConformant
                ? "Numeric: structure matches OPW, but the parameters do not reproduce "
                  + "the chain."
                : $"Numeric: {choice.Analysis.Dof} joints, not an OPW structure.";
            return choice;
        }
    }
}
