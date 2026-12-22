using System;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>Art einer Singularitaet bei einem Sechsachser mit spaerischem Handgelenk.</summary>
    public enum SingularityKind
    {
        /// <summary>Keine in Reichweite der Toleranz.</summary>
        None,

        /// <summary>
        /// Handgelenk: Achse 4 und Achse 6 stehen in einer Linie, also q5 ≈ 0.
        /// Die haeufigste im Betrieb, weil sie mitten im Arbeitsraum liegt.
        ///
        /// Verloren geht eine Drehung **bei festgehaltener Position**. Der
        /// Zusatz ist wichtig: Der Drehteil der Jacobi-Matrix behaelt seinen
        /// vollen Rang, weil die Achsen 1 bis 3 weiter jede Drehung erzeugen
        /// koennen — nur nicht, ohne den Werkzeugpunkt mitzubewegen.
        /// Singulaer ist die volle 6xn-Matrix, und die verlorene Richtung im
        /// Zielraum ist eine Mischung aus Drehung und Verschiebung.
        /// </summary>
        Wrist,

        /// <summary>
        /// Ellbogen: Arm ganz gestreckt oder ganz eingeklappt. Der
        /// Handgelenkmittelpunkt liegt auf der Verbindungslinie der Achsen 2
        /// und 3. Verloren geht die Bewegung laengs des Arms — am Rand des
        /// Arbeitsraums.
        /// </summary>
        Elbow,

        /// <summary>
        /// Schulter: Der Handgelenkmittelpunkt liegt auf Achse 1. Achse 1
        /// dreht den Punkt dann nicht mehr weg, die Bewegung quer dazu ist
        /// verloren.
        /// </summary>
        Shoulder,

        /// <summary>
        /// Rechnerisch singulaer, aber keiner der drei Faelle — oder die
        /// Bauart passt nicht zur Einteilung. Siehe
        /// <see cref="SingularityDiagnosis.Reason"/>.
        /// </summary>
        Unknown
    }

    /// <summary>Ergebnis der Einteilung samt Begruendung.</summary>
    public sealed class SingularityDiagnosis
    {
        public SingularityKind Kind;

        /// <summary>Wie nah dran, 0 = genau drin. Einheit je Art verschieden.</summary>
        public double Closeness;

        /// <summary>In Worten, auch wenn <see cref="Kind"/> None ist.</summary>
        public string Reason = "";

        public override string ToString() => $"{Kind}: {Reason}";
    }

    /// <summary>
    /// Was die Jacobi-Matrix in einer Stellung ueber den Roboter sagt:
    /// Singulaerwerte, Manipulierbarkeit, Naehe zur Singularitaet.
    ///
    /// DIE EINHEITENFALLE — BITTE VORHER LESEN
    /// ---------------------------------------
    /// Die 6xn-Jacobi-Matrix mischt zwei Arten von Zeilen. Die oberen drei
    /// rechnen Gelenkwinkel in **Metern** um, die unteren drei in
    /// **Radiant**, also dimensionslos. Daraus folgt etwas, das viele
    /// Darstellungen verschweigen:
    ///
    ///   **Die Konditionszahl der gemischten Matrix haengt von der
    ///   Laengeneinheit ab.** Rechnet man in Millimetern statt in Metern,
    ///   werden die oberen drei Zeilen tausendmal groesser, und es kommt
    ///   eine andere Zahl heraus. Sie ist damit keine Eigenschaft des
    ///   Roboters, sondern eine Eigenschaft der gewaehlten Einheit.
    ///
    /// Dasselbe gilt fuer die Manipulierbarkeit nach Yoshikawa,
    /// sqrt(det(J·Jᵀ)): Sie hat die Einheit m³ und ist deshalb zwischen
    /// Robotern verschiedener Groesse nicht vergleichbar.
    ///
    /// Drei Auswege, und dieser Typ bietet alle drei an:
    ///
    ///   1. **Getrennt ansehen.** <see cref="TranslationalValues"/> und
    ///      <see cref="RotationalValues"/> betrachten nur die oberen bzw.
    ///      unteren drei Zeilen. Innerhalb eines Blocks sind die Einheiten
    ///      gleich, also sind Verhaeltnisse sinnvoll. Das ist der ehrlichste
    ///      Weg und der, den wir in der Lehre zeigen.
    ///   2. **Mit einer Bezugslaenge entdimensionieren.** Teilt man die
    ///      oberen drei Zeilen durch eine charakteristische Laenge L — etwa
    ///      die Armlaenge —, wird die Matrix dimensionslos und die
    ///      Konditionszahl vergleichbar. Dafuer ist der Parameter
    ///      <c>characteristicLength</c> da. Die Wahl von L bleibt eine
    ///      Festlegung, und sie gehoert zur Zahl dazu.
    ///   3. **Nur den kleinsten Singulaerwert ansehen.**
    ///      <see cref="SmallestSingularValue"/> beantwortet die Frage „wie
    ///      nah an der Singularitaet" ohne Verhaeltnisbildung. Fuer eine
    ///      Warnlampe genuegt das.
    ///
    /// Die gemischte Konditionszahl gibt es trotzdem — als
    /// <see cref="MixedConditionNumber"/>, mit dem Namen als Warnung.
    /// </summary>
    public sealed class JacobianAnalysis
    {
        /// <summary>Singulaerwerte der vollen Matrix, absteigend. Gemischte Einheiten.</summary>
        public readonly double[] MixedValues;

        /// <summary>Singulaerwerte des Verschiebungsteils, absteigend, in m/rad.</summary>
        public readonly double[] TranslationalValues;

        /// <summary>Hauptrichtungen des Verschiebungsteils, zu <see cref="TranslationalValues"/>.</summary>
        public readonly Vector3[] TranslationalDirections;

        /// <summary>Singulaerwerte des Drehteils, absteigend, dimensionslos.</summary>
        public readonly double[] RotationalValues;

        /// <summary>Hauptrichtungen des Drehteils.</summary>
        public readonly Vector3[] RotationalDirections;

        /// <summary>Bezugslaenge, mit der entdimensioniert wurde; 0 heisst: nicht.</summary>
        public readonly float CharacteristicLength;

        /// <summary>Freiheitsgrade der Kette, also Spalten der Matrix.</summary>
        public readonly int Dof;

        private JacobianAnalysis(double[,] jacobian, float characteristicLength)
        {
            Dof = jacobian.GetLength(1);
            CharacteristicLength = characteristicLength;

            double[,] gemischt = jacobian;
            if (characteristicLength > 0f)
            {
                // Obere drei Zeilen durch L teilen: danach ist alles
                // dimensionslos und die Konditionszahl vergleichbar.
                gemischt = new double[6, Dof];
                for (int r = 0; r < 6; r++)
                    for (int c = 0; c < Dof; c++)
                        gemischt[r, c] = r < 3 ? jacobian[r, c] / characteristicLength
                                               : jacobian[r, c];
            }

            MixedValues = SymmetricEigen.SingularValues(gemischt);

            double[,] oben = SmallMatrix.Block(jacobian, 0, 0, 3, Dof);
            double[,] unten = SmallMatrix.Block(jacobian, 3, 0, 3, Dof);
            SymmetricEigen.SingularValues(oben, out TranslationalValues, out var vo);
            SymmetricEigen.SingularValues(unten, out RotationalValues, out var vu);
            TranslationalDirections = Spalten(vo);
            RotationalDirections = Spalten(vu);
        }

        /// <summary>
        /// Rechnet die Analyse. Ohne Bezugslaenge bleibt die gemischte
        /// Matrix in ihren Einheiten — siehe die Einheitenfalle oben.
        /// </summary>
        /// <param name="jacobian">6xn, wie von <see cref="SerialChain.Jacobian"/>.</param>
        /// <param name="characteristicLength">Laenge in Metern, mit der der
        /// Verschiebungsteil entdimensioniert wird. 0: nicht
        /// entdimensionieren.</param>
        public static JacobianAnalysis Compute(double[,] jacobian,
                                               float characteristicLength = 0f)
        {
            if (jacobian == null) throw new ArgumentNullException(nameof(jacobian));
            if (jacobian.GetLength(0) != 6)
                throw new ArgumentException("Erwartet werden sechs Zeilen.", nameof(jacobian));
            return new JacobianAnalysis(jacobian, characteristicLength);
        }

        /// <summary>
        /// Kleinster Singulaerwert der gemischten Matrix. Das Mass fuer „wie
        /// nah an der Singularitaet", und das einzige, das ohne
        /// Verhaeltnisbildung auskommt.
        /// </summary>
        public double SmallestSingularValue
            => MixedValues.Length > 0 ? MixedValues[MixedValues.Length - 1] : 0.0;

        /// <summary>
        /// Konditionszahl der gemischten Matrix. **Einheitenabhaengig**,
        /// solange <see cref="CharacteristicLength"/> 0 ist — der Name sagt
        /// es absichtlich mit.
        /// </summary>
        public double MixedConditionNumber => Verhaeltnis(MixedValues);

        /// <summary>
        /// Konditionszahl des Verschiebungsteils. Einheitenrein, weil alle
        /// drei Zeilen in m/rad rechnen. Das ist die Zahl, die man zeigen
        /// sollte, wenn es um Positioniergenauigkeit geht.
        /// </summary>
        public double TranslationalConditionNumber => Verhaeltnis(TranslationalValues);

        /// <summary>Konditionszahl des Drehteils, dimensionslos und damit unbedenklich.</summary>
        public double RotationalConditionNumber => Verhaeltnis(RotationalValues);

        /// <summary>
        /// Manipulierbarkeit nach Yoshikawa: Produkt aller Singulaerwerte,
        /// gleich sqrt(det(J·Jᵀ)). Gross heisst beweglich in alle
        /// Richtungen, null heisst singulaer.
        ///
        /// Einheit m³, solange nicht entdimensioniert wurde — also **nicht**
        /// zwischen Robotern verschiedener Groesse vergleichbar. Innerhalb
        /// eines Roboters ueber den Arbeitsraum hinweg ist sie dagegen genau
        /// das richtige Mass.
        /// </summary>
        public double Manipulability
        {
            get
            {
                double p = 1.0;
                foreach (double s in MixedValues) p *= s;
                return p;
            }
        }

        /// <summary>
        /// Manipulierbarkeit nur der Verschiebung, in m³. Das ist ein
        /// echtes Volumen: das der Geschwindigkeitsellipsoide am
        /// Werkzeugpunkt bei Einheitsgelenkgeschwindigkeit, bis auf den
        /// Faktor 4π/3.
        /// </summary>
        public double TranslationalManipulability
        {
            get
            {
                double p = 1.0;
                foreach (double s in TranslationalValues) p *= s;
                return p;
            }
        }

        /// <summary>
        /// Richtungen im Raum, in die der Roboter gerade **nicht** kann —
        /// die Hauptrichtungen des Verschiebungsteils mit einem
        /// Singulaerwert unter der Schranke.
        ///
        /// Vorsicht bei der Auslegung: Der *Wert* ist dort gut bestimmt, die
        /// *Richtung* nicht. Liegen zwei Singulaerwerte beide nahe null, ist
        /// jede Richtung in ihrer Ebene gleich gut, und die Zerlegung
        /// liefert eine beliebige davon. Zum Anzeigen taugt sie, zum
        /// Weiterrechnen nur mit Bedacht.
        /// </summary>
        public Vector3[] LostTranslation(double threshold = 1e-3)
        {
            int n = 0;
            foreach (double s in TranslationalValues) if (s < threshold) n++;

            var raus = new Vector3[n];
            int k = 0;
            for (int i = 0; i < TranslationalValues.Length && k < n; i++)
                if (TranslationalValues[i] < threshold)
                    raus[k++] = TranslationalDirections[i];
            return raus;
        }

        /// <summary>Singulaer, wenn der kleinste Singulaerwert unter der Schranke liegt.</summary>
        public bool IsSingular(double threshold = 1e-3)
            => SmallestSingularValue < threshold;

        public override string ToString()
            => $"sigma_min {SmallestSingularValue:0.####}, "
             + $"manipulability {Manipulability:0.####e+00}, "
             + $"translational condition {TranslationalConditionNumber:0.##}";

        // -------------------------------------------------------------------

        /// <summary>
        /// Teilt eine Singularitaet in Schulter, Ellbogen oder Handgelenk
        /// ein — geometrisch, nicht aus den Zahlen.
        ///
        /// WARUM GEOMETRISCH
        /// -----------------
        /// Aus einem kleinen Singulaerwert allein folgt nicht, *welche*
        /// Singularitaet vorliegt, und genau das ist die Frage, die in der
        /// Lehre zaehlt: Beim Handgelenk hilft Umkonfigurieren, beim
        /// Ellbogen muss man vom Rand des Arbeitsraums weg. Die drei Faelle
        /// haben jeweils eine klare geometrische Bedingung, und die laesst
        /// sich direkt pruefen.
        ///
        /// GELTUNGSBEREICH
        /// ---------------
        /// Nur fuer Sechsachser mit spaerischem Handgelenk. Bei jeder
        /// anderen Bauart kommt <see cref="SingularityKind.Unknown"/> mit
        /// einer Begruendung — eine falsche Einteilung waere schlimmer als
        /// keine.
        /// </summary>
        /// <param name="angleTolerance">Toleranz fuer „in einer Linie", als
        /// Betrag des Skalarprodukts der Einheitsachsen. 0,02 ≈ 1,1°.</param>
        /// <param name="distanceTolerance">Toleranz fuer Abstaende in Metern.</param>
        public static SingularityDiagnosis Classify(
            SerialChain chain, float[] q, Pose basis,
            float angleTolerance = 0.02f, float distanceTolerance = 0.01f)
        {
            if (chain == null) throw new ArgumentNullException(nameof(chain));
            var d = new SingularityDiagnosis { Kind = SingularityKind.Unknown };

            var bau = ChainAnalysis.Analyze(chain);
            if (!bau.SixRevolute || !bau.SphericalWrist)
            {
                d.Reason = "Classifying into shoulder, elbow and wrist only applies "
                           + "to six-axis arms with a spherical wrist. This chain is "
                           + bau.Verdict;
                return d;
            }

            var origins = new Vector3[chain.Dof];
            var axes = new Vector3[chain.Dof];
            chain.Frames(q, basis, origins, axes);

            // Der Handgelenkmittelpunkt ist der Schnittpunkt der Achsen 4
            // bis 6; bei einem spaerischen Handgelenk liegt der Ursprung von
            // Gelenk 5 darin.
            Vector3 handgelenk = origins[4];

            // --- Handgelenk: Achse 4 und Achse 6 in einer Linie ---
            float parallel = Mathf.Abs(Vector3.Dot(axes[3].normalized, axes[5].normalized));
            if (parallel > 1f - angleTolerance)
            {
                d.Kind = SingularityKind.Wrist;
                d.Closeness = 1f - parallel;
                d.Reason = "Axis 4 and axis 6 are aligned (q5 near 0). A rotation "
                           + "at fixed position is lost; the position itself stays "
                           + "controllable. Remedy: reconfigure, i.e. approach the "
                           + "path with a different q4/q6.";
                return d;
            }

            // --- Schulter: Handgelenkmittelpunkt auf Achse 1 ---
            float abstandAchse1 = Vector3.Cross(handgelenk - origins[0],
                                                axes[0].normalized).magnitude;
            if (abstandAchse1 < distanceTolerance)
            {
                d.Kind = SingularityKind.Shoulder;
                d.Closeness = abstandAchse1;
                d.Reason = $"The wrist centre lies on axis 1 ({abstandAchse1 * 1000f:0.#} mm "
                           + "away). Axis 1 no longer moves it there; the motion across "
                           + "it is lost. Remedy: do not drive through the centre.";
                return d;
            }

            // --- Ellbogen: Arm gestreckt oder eingeklappt ---
            // Dann liegt der Handgelenkmittelpunkt auf der Linie durch die
            // Ursprunge von Achse 2 und Achse 3.
            Vector3 zuDrei = origins[2] - origins[1];
            Vector3 zumHandgelenk = handgelenk - origins[1];
            float laenge = zuDrei.magnitude;
            float ausserhalb = laenge > 1e-6f
                ? Vector3.Cross(zumHandgelenk, zuDrei / laenge).magnitude
                : float.PositiveInfinity;
            if (ausserhalb < distanceTolerance)
            {
                d.Kind = SingularityKind.Elbow;
                d.Closeness = ausserhalb;
                d.Reason = $"Upper arm and forearm are aligned ({ausserhalb * 1000f:0.#} mm "
                           + "deviation); the arm is stretched or folded. The motion "
                           + "along the arm is lost. Remedy: move away from the workspace edge.";
                return d;
            }

            d.Kind = SingularityKind.None;
            d.Reason = "None of the three conditions is met. That does not mean the "
                       + "posture is well conditioned; the smallest singular value "
                       + "says more about that.";
            return d;
        }

        // -------------------------------------------------------------------

        private static double Verhaeltnis(double[] werte)
        {
            if (werte == null || werte.Length == 0) return double.PositiveInfinity;
            double gross = werte[0];
            double klein = werte[werte.Length - 1];
            if (klein <= 1e-300) return double.PositiveInfinity;
            return gross / klein;
        }

        private static Vector3[] Spalten(double[,] m)
        {
            int n = m.GetLength(1);
            var raus = new Vector3[n];
            for (int c = 0; c < n; c++)
                raus[c] = new Vector3((float)m[0, c], (float)m[1, c], (float)m[2, c]);
            return raus;
        }
    }
}
