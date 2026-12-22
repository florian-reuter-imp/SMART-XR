using System;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Wie streng ein Punkt als erreichbar gilt.
    ///
    /// Das ist keine Feinheit, sondern der Unterschied zwischen zwei
    /// Begriffen, die in der Literatur verschiedene Namen und verschieden
    /// grosse Mengen bezeichnen.
    /// </summary>
    public enum ReachabilityKind
    {
        /// <summary>
        /// Erreichbarer Arbeitsraum: Der Punkt zaehlt, wenn ihn das Werkzeug
        /// in <b>mindestens einer</b> der geprueften Ausrichtungen erreicht.
        /// Das ist die groessere Menge und das, was man meint, wenn man
        /// "Reichweite" sagt.
        /// </summary>
        Reachable,

        /// <summary>
        /// Geschickter Arbeitsraum: Der Punkt zaehlt nur, wenn ihn das
        /// Werkzeug in <b>allen</b> geprueften Ausrichtungen erreicht. Das
        /// ist die kleinere Menge und die, die zaehlt, wenn das Werkzeug am
        /// Ziel noch gedreht werden soll.
        ///
        /// Mit nur einer Ausrichtung in <see cref="EnvelopeSettings.Orientations"/>
        /// fallen beide Lesarten zusammen -- dann ist die Unterscheidung
        /// bedeutungslos, nicht erfuellt.
        /// </summary>
        Dexterous
    }

    /// <summary>Ein Richtungsstrahl und die Weite, bis zu der er traegt.</summary>
    public struct EnvelopeSample
    {
        /// <summary>Einheitsvektor vom Ursprung aus, im Fussgelenk-System.</summary>
        public Vector3 Direction;

        /// <summary>
        /// Abstand der aeusseren Grenze vom Ursprung, in Metern. Nur
        /// gueltig, wenn <see cref="Found"/> wahr ist.
        /// </summary>
        public float Radius;

        /// <summary>
        /// Falsch, wenn in dieser Richtung ueberhaupt nichts erreichbar war.
        /// Dann steht <see cref="Radius"/> auf 0 -- und ein Netz, das das
        /// nicht abfragt, bekommt eine Delle bis in den Ursprung.
        /// </summary>
        public bool Found;
    }

    /// <summary>Vorgaben fuer die Abtastung.</summary>
    public struct EnvelopeSettings
    {
        /// <summary>Spalten des Gitters: Schritte rund um die Hochachse.</summary>
        public int Meridians;

        /// <summary>Zeilen des Gitters: Schritte von Pol zu Pol.</summary>
        public int Parallels;

        /// <summary>Kleinster gepruefter Abstand in Metern.</summary>
        public float MinRadius;

        /// <summary>Groesster gepruefter Abstand in Metern.</summary>
        public float MaxRadius;

        /// <summary>
        /// Zahl der gleichmaessigen Schritte der Vorsuche. Sie bestimmt,
        /// wie fein eine Grenze noch gefunden wird: Liegt die ganze
        /// erreichbare Strecke zwischen zwei Schritten, wird sie uebersehen.
        /// </summary>
        public int CoarseSteps;

        /// <summary>
        /// Zahl der Halbierungen nach der Vorsuche. Jede halbiert den
        /// Restfehler; zehn Schritte bringen eine Stufenweite von 44 mm auf
        /// unter 0,05 mm.
        /// </summary>
        public int Refinements;

        /// <summary>
        /// Die gepruefte Werkzeugausrichtung oder mehrere. Leer oder null
        /// heisst: eine einzige, die Einheitsdrehung.
        /// </summary>
        public Quaternion[] Orientations;

        /// <summary>Welche der beiden Lesarten gilt.</summary>
        public ReachabilityKind Kind;

        /// <summary>
        /// Zusatzbedingung an die Achswinkel, etwa Achsgrenzen. Null heisst:
        /// keine. Eine Loesung zaehlt nur, wenn sie erreichbar ist
        /// <b>und</b> diese Bedingung erfuellt.
        ///
        /// WARUM NICHT IN DER KINEMATIK
        /// ----------------------------
        /// <see cref="IRobotKinematics"/> kennt die Bauart, nicht das
        /// Exemplar. Achsgrenzen stehen im Datenblatt des einzelnen Modells
        /// und gehoeren deshalb an den Aufrufer, nicht in die geschlossene
        /// Loesung.
        /// </summary>
        public Func<float[], bool> JointFilter;

        /// <summary>
        /// Die Masse der gebackenen Huellen aus dem Projekt: 48 Spalten,
        /// 24 Zeilen, 0,10 m bis 1,20 m, 25 Vorschritte, 10 Halbierungen.
        /// </summary>
        public static EnvelopeSettings Default => new EnvelopeSettings
        {
            Meridians = 48,
            Parallels = 24,
            MinRadius = 0.10f,
            MaxRadius = 1.20f,
            CoarseSteps = 25,
            Refinements = 10,
            Orientations = null,
            Kind = ReachabilityKind.Reachable,
            JointFilter = null
        };
    }

    /// <summary>
    /// Tastet ab, wie weit ein Roboter in jede Richtung reicht, und liefert
    /// pro Richtung eine Weite. Reine Rechnung: keine Szene, kein Netz, kein
    /// Editor -- das Netz baut daraus das Modul Arbeitsraum.
    ///
    /// DIE ANNAHME, DIE MAN KENNEN MUSS
    /// --------------------------------
    /// Eine Weite je Richtung beschreibt nur eine <b>sternfoermige</b> Menge:
    /// eine, bei der jeder Punkt vom Ursprung aus auf gerader Linie
    /// erreichbar ist, ohne die Menge zu verlassen. Diese Darstellung
    /// liefert die <b>aeussere</b> Grenze und behandelt alles darunter als
    /// voll. Fuer die Frage "reicht der Roboter dorthin?" ist das richtig.
    /// Fuer die Frage "ist dieser Punkt im Inneren erreichbar?" kann es zu
    /// optimistisch sein -- die beantwortet <see cref="IsReachable"/>
    /// direkt, ohne Huelle.
    ///
    /// WANN DIE ANNAHME TRAEGT UND WANN NICHT
    /// --------------------------------------
    /// Ueberraschend: Beim Sechsachser mit spaerischem Handgelenk und
    /// <b>ohne Achsgrenzen</b> traegt sie. Das ist in
    /// ReachabilityEnvelopeTests nachgerechnet -- unter der Huelle liegt
    /// dann kein unerreichbarer Punkt. Der Arm kann sich durchklappen, und
    /// weil <see cref="IRobotKinematics.SolveAll"/> alle acht
    /// Konfigurationen liefert, genuegt eine davon.
    ///
    /// Der <b>Innenhohlraum</b>, den jedes Datenblatt zeigt, entsteht also
    /// nicht aus der Armgeometrie, sondern aus den <b>Achsgrenzen</b>: Die
    /// Stellungen, die in die Mitte griffen, verlangen Winkel, die das
    /// Modell nicht fahren darf. Erst mit
    /// <see cref="EnvelopeSettings.JointFilter"/> erscheint er -- und dann
    /// ist die Sternform wirklich eine Einschraenkung. Auch das ist
    /// nachgerechnet.
    ///
    /// Das ist ein guter Grund, die Achsgrenzen anzugeben: Ohne sie ist die
    /// Huelle nicht nur zu gross, sie hat auch eine andere Form.
    ///
    /// WARUM VON AUSSEN NACH INNEN
    /// ---------------------------
    /// Gesucht ist die aeussere Grenze. Sucht man von innen nach aussen und
    /// haelt beim ersten unerreichbaren Schritt an, findet man den Rand des
    /// Innenhohlraums -- also das Loch statt der Huelle. Nahe der Hochachse
    /// ist das kein Randfall, sondern der Normalfall, und das Ergebnis ist
    /// eine Huelle, die zur Mitte hin einbricht.
    ///
    /// Deshalb laeuft die Vorsuche hier vom groessten Abstand nach innen und
    /// haelt beim <b>ersten erreichbaren</b> Schritt an. Erst dann wird
    /// zwischen diesem und dem naechsten Schritt nach aussen halbiert.
    /// </summary>
    public static class ReachabilityEnvelope
    {
        private static readonly Quaternion[] Identity = { Quaternion.identity };

        /// <summary>
        /// Die Richtungen des Gitters, zeilenweise: erst alle Spalten der
        /// ersten Zeile, dann der zweiten. Ein Netz darf sich auf diese
        /// Reihenfolge verlassen.
        ///
        /// Die Spalten laufen rundherum <b>ohne</b> doppelte Nahtspalte --
        /// die letzte Spalte schliesst an die erste an. Das spart Punkte und
        /// ist der Grund, warum ein Netz daraus seine Dreiecke umlaufend
        /// bilden muss.
        /// </summary>
        public static Vector3[] GridDirections(int meridians, int parallels)
        {
            if (meridians < 3) throw new ArgumentOutOfRangeException(nameof(meridians), "Mindestens drei Spalten.");
            if (parallels < 2) throw new ArgumentOutOfRangeException(nameof(parallels), "Mindestens zwei Zeilen.");

            var dirs = new Vector3[meridians * parallels];

            for (int row = 0; row < parallels; row++)
            {
                // Die Pole selbst werden nicht abgetastet: Dort fallen alle
                // Spalten zusammen, und die Huelle haette am Pol eine
                // Spitze aus vielen gleichen Punkten. Stattdessen liegen die
                // Randzeilen eine halbe Zeilenhoehe innerhalb.
                double phi = Math.PI * (row + 0.5) / parallels;
                double sinPhi = Math.Sin(phi);
                double cosPhi = Math.Cos(phi);

                for (int col = 0; col < meridians; col++)
                {
                    double theta = 2.0 * Math.PI * col / meridians;
                    dirs[row * meridians + col] = new Vector3(
                        (float)(sinPhi * Math.Cos(theta)),
                        (float)cosPhi,
                        (float)(sinPhi * Math.Sin(theta)));
                }
            }

            return dirs;
        }

        /// <summary>
        /// Ausrichtungen in einem Kegel um eine Zielrichtung: die Richtung
        /// selbst, dazu Ringe davon abweichender Richtungen, und um jede
        /// davon noch Drehungen um sie herum.
        ///
        /// WOFUER
        /// ------
        /// Mit <see cref="ReachabilityKind.Dexterous"/> ergibt das die
        /// Zwischenstufe zwischen den beiden Lesarten: nicht "irgendwie
        /// hinkommen" und nicht "beliebig drehen koennen", sondern "mit
        /// einer Werkzeugneigung bis <paramref name="halfAngleDeg"/>
        /// hinkommen". Das ist meist die Frage, die eine Anwendung
        /// tatsaechlich stellt.
        /// </summary>
        /// <param name="aim">Zielrichtung des Werkzeugs, muss nicht normiert sein.</param>
        /// <param name="halfAngleDeg">Halber Oeffnungswinkel in Grad.</param>
        /// <param name="layers">Ringe von der Mitte zum Rand, mindestens 1.</param>
        /// <param name="rimSteps">Richtungen je Ring, mindestens 1.</param>
        /// <param name="rollSteps">Drehungen um jede Richtung, mindestens 1.</param>
        public static Quaternion[] ConeOrientations(
            Vector3 aim, float halfAngleDeg, int layers, int rimSteps, int rollSteps)
        {
            if (layers < 1) throw new ArgumentOutOfRangeException(nameof(layers));
            if (rimSteps < 1) throw new ArgumentOutOfRangeException(nameof(rimSteps));
            if (rollSteps < 1) throw new ArgumentOutOfRangeException(nameof(rollSteps));

            if (aim.sqrMagnitude < 1e-12f) aim = Vector3.forward;
            aim = aim.normalized;

            // Die Mittelrichtung kommt einmal vor, nicht rimSteps-fach:
            // Am Kegelspitz fallen alle Randschritte zusammen.
            int perDirection = rollSteps;
            int directions = 1 + (layers - 1) * rimSteps;
            var result = new Quaternion[directions * perDirection];

            Vector3 side = Vector3.Cross(aim, Vector3.up);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(aim, Vector3.right);
            side = side.normalized;

            int write = 0;
            for (int layer = 0; layer < layers; layer++)
            {
                // layer 0 ist die Mitte und hat nur eine Richtung.
                float tilt = layers == 1 ? 0f : halfAngleDeg * layer / (layers - 1);
                int inThisLayer = layer == 0 ? 1 : rimSteps;

                for (int rim = 0; rim < inThisLayer; rim++)
                {
                    float around = 360f * rim / inThisLayer;
                    Vector3 tiltAxis = Quaternion.AngleAxis(around, aim) * side;
                    Vector3 dir = Quaternion.AngleAxis(tilt, tiltAxis) * aim;

                    // FromToRotation und nicht LookRotation: LookRotation
                    // braucht eine zweite, nicht parallele Achse und entartet
                    // zur Einheitsdrehung, sobald die Zielrichtung laengs der
                    // Hochachse zeigt -- also genau dann, wenn das Werkzeug
                    // gerade nach oben oder unten weist. Das ist bei einem
                    // Roboter kein Randfall, sondern der Normalfall.
                    Quaternion basis = Quaternion.FromToRotation(Vector3.forward, dir);

                    for (int roll = 0; roll < rollSteps; roll++)
                    {
                        float rollDeg = 360f * roll / rollSteps;
                        result[write++] = Quaternion.AngleAxis(rollDeg, dir) * basis;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Prueft einen einzelnen Punkt -- ohne Huelle, ohne Annahme ueber
        /// die Form. Das ist die ehrliche Antwort auf "kommt der Roboter
        /// dorthin?", auch im Inneren.
        /// </summary>
        /// <param name="kinematics">Die Bauart.</param>
        /// <param name="point">Punkt im Fussgelenk-System, in Metern.</param>
        /// <param name="settings">
        /// Nur <see cref="EnvelopeSettings.Orientations"/>,
        /// <see cref="EnvelopeSettings.Kind"/> und
        /// <see cref="EnvelopeSettings.JointFilter"/> werden gelesen.
        /// </param>
        public static bool IsReachable(
            IRobotKinematics kinematics, Vector3 point, EnvelopeSettings settings)
        {
            if (kinematics == null) throw new ArgumentNullException(nameof(kinematics));

            Quaternion[] orientations =
                settings.Orientations != null && settings.Orientations.Length > 0
                    ? settings.Orientations
                    : Identity;

            var buffer = new IkSolution[Mathf.Max(1, kinematics.SolutionCount)];
            return IsReachable(kinematics, point, orientations, settings.Kind,
                               settings.JointFilter, buffer);
        }

        /// <summary>
        /// Tastet das ganze Gitter ab. Das ist der teure Aufruf: Er loest die
        /// Rueckwaertstransformation
        /// <c>Meridians * Parallels * (CoarseSteps + Refinements) * Orientations</c>
        /// mal. Mit den Vorgaben aus <see cref="EnvelopeSettings.Default"/>
        /// und einer Ausrichtung sind das rund 40 000 Aufrufe -- im Editor
        /// eine Sache von Sekunden, zur Laufzeit pro Bild undenkbar.
        /// Deshalb wird eine Huelle gebacken und nicht gerechnet.
        /// </summary>
        public static EnvelopeSample[] Sample(
            IRobotKinematics kinematics, EnvelopeSettings settings)
        {
            if (kinematics == null) throw new ArgumentNullException(nameof(kinematics));
            if (settings.CoarseSteps < 2)
                throw new ArgumentOutOfRangeException(nameof(settings),
                    "Mindestens zwei Vorschritte, sonst gibt es nichts zu halbieren.");
            if (settings.MaxRadius <= settings.MinRadius)
                throw new ArgumentOutOfRangeException(nameof(settings),
                    "MaxRadius must be above MinRadius.");

            Vector3[] dirs = GridDirections(settings.Meridians, settings.Parallels);
            Quaternion[] orientations =
                settings.Orientations != null && settings.Orientations.Length > 0
                    ? settings.Orientations
                    : Identity;

            // Ein Puffer fuer alle Richtungen: Die Rechnung laeuft in einem
            // Rutsch, und SolveAll fuellt ihn jedes Mal neu.
            var buffer = new IkSolution[Mathf.Max(1, kinematics.SolutionCount)];
            var samples = new EnvelopeSample[dirs.Length];

            for (int i = 0; i < dirs.Length; i++)
            {
                samples[i].Direction = dirs[i];
                samples[i].Found = OuterRadius(kinematics, dirs[i], settings, orientations,
                                               buffer, out float r);
                samples[i].Radius = r;
            }

            return samples;
        }

        /// <summary>
        /// Die aeussere Grenze in <b>einer</b> Richtung: die groesste Weite,
        /// in der der Punkt erreichbar ist. Dieselbe Suche, die
        /// <see cref="Sample"/> fuer jede Richtung des Gitters macht -- fuer
        /// Aufrufer, die die Richtungen selbst waehlen oder die Rechnung ueber
        /// mehrere Bilder verteilen.
        /// </summary>
        /// <returns>
        /// Die Weite in Metern, 0 wenn in dieser Richtung nichts erreichbar
        /// war, <see cref="EnvelopeSettings.MaxRadius"/> wenn schon der
        /// aeusserste Schritt erreichbar war.
        /// </returns>
        public static float OuterRadius(
            IRobotKinematics kinematics, Vector3 direction, EnvelopeSettings settings)
        {
            if (kinematics == null) throw new ArgumentNullException(nameof(kinematics));
            if (settings.CoarseSteps < 2)
                throw new ArgumentOutOfRangeException(nameof(settings),
                    "Mindestens zwei Vorschritte, sonst gibt es nichts zu halbieren.");
            if (settings.MaxRadius <= settings.MinRadius)
                throw new ArgumentOutOfRangeException(nameof(settings),
                    "MaxRadius must be above MinRadius.");

            var buffer = new IkSolution[Mathf.Max(1, kinematics.SolutionCount)];
            OuterRadius(kinematics, direction, settings, Orientierungen(settings), buffer,
                        out float r);
            return r;
        }

        /// <summary>
        /// Die Grenze eines Hohlraums in einer Richtung: Von
        /// <paramref name="center"/> aus, einem Punkt im Hohlraum, die
        /// kleinste Weite, in der der Punkt erreichbar ist.
        ///
        /// WARUM EIN EIGENER MITTELPUNKT
        /// -----------------------------
        /// Der Hohlraum eines Sechsachsers liegt nicht am Fuss, sondern um
        /// die Schulter: Dort kommt der Werkzeugpunkt nicht hin, weil
        /// Achse 3 den Unterarm nicht ganz auf den Oberarm klappen kann.
        /// Gemessen am KR 10 aus dem Modell (ohne Kollisionspruefung): Auf
        /// der Hochachse ist 0 bis 0,1 m erreichbar, 0,2 bis 0,5 m nicht,
        /// darueber wieder. Eine Suche vom Fuss aus haelt schon am ersten
        /// Schritt an und meldet kein Loch. Vom Mittelpunkt des Hohlraums aus
        /// ist er dagegen sternfoermig.
        ///
        /// WIE GESUCHT WIRD
        /// ----------------
        /// Ist <paramref name="center"/> selbst erreichbar, gibt es keinen
        /// Hohlraum: 0. Sonst <see cref="EnvelopeSettings.CoarseSteps"/>
        /// gleichmaessige Schritte bis <paramref name="maxRadius"/>, der erste
        /// erreichbare wird mit <see cref="EnvelopeSettings.Refinements"/>
        /// Halbierungen gegen den letzten unerreichbaren verfeinert. Wird bis
        /// maxRadius nichts erreichbar, ebenfalls 0.
        /// </summary>
        /// <returns>Die Weite in Metern ab <paramref name="center"/>, 0 fuer keinen Hohlraum.</returns>
        public static float InnerRadius(
            IRobotKinematics kinematics, Vector3 center, Vector3 direction, float maxRadius,
            EnvelopeSettings settings)
        {
            if (kinematics == null) throw new ArgumentNullException(nameof(kinematics));
            if (maxRadius <= 0f) return 0f;

            Quaternion[] orientations = Orientierungen(settings);
            var buffer = new IkSolution[Mathf.Max(1, kinematics.SolutionCount)];
            bool Erreichbar(float r) => IsReachable(kinematics, center + direction * r, orientations,
                                                    settings.Kind, settings.JointFilter, buffer);

            float letzterUnerreichbarer = 0f;
            if (Erreichbar(0f)) return 0f;

            int schritte = Mathf.Max(1, settings.CoarseSteps);
            float ersterErreichbarer = 0f;
            for (int i = 1; i <= schritte; i++)
            {
                float r = maxRadius * i / schritte;
                if (Erreichbar(r))
                {
                    ersterErreichbarer = r;
                    break;
                }
                letzterUnerreichbarer = r;
            }

            if (ersterErreichbarer <= 0f) return 0f;
            for (int k = 0; k < settings.Refinements; k++)
            {
                float mitte = 0.5f * (letzterUnerreichbarer + ersterErreichbarer);
                if (Erreichbar(mitte)) ersterErreichbarer = mitte;
                else letzterUnerreichbarer = mitte;
            }
            return ersterErreichbarer;
        }

        /// <summary>
        /// Die innere Grenze auf einem Strahl vom Ursprung, von aussen
        /// gesucht: ab der aeusseren Grenze <paramref name="outerRadius"/>
        /// nach innen, bis der Punkt nicht mehr erreichbar ist. Zwischen dem
        /// Ergebnis und der aeusseren Grenze ist der Strahl (bis auf Luecken
        /// unter der Schrittweite) erreichbar.
        ///
        /// WOFUER, NEBEN <see cref="InnerRadius"/>
        /// ---------------------------------------
        /// <see cref="InnerRadius"/> braucht einen Hohlraum mit einer Mitte,
        /// die selbst unerreichbar ist, und den findet
        /// <see cref="FindHollowOnLine"/> nur als Muster erreichbar,
        /// unerreichbar, erreichbar auf der Achse 1. Beim geschickten
        /// Arbeitsraum gibt es dieses Muster nicht: Nahe am Fuss ist nichts
        /// geschickt, die Suche findet keinen Hohlraum, und es gab gar keine
        /// innere Grenze. Von aussen nach innen gibt es sie immer, wo der
        /// Strahl ueberhaupt etwas trifft.
        ///
        /// WIE GESUCHT WIRD
        /// ----------------
        /// Wie <see cref="OuterRadius(IRobotKinematics, Vector3, EnvelopeSettings)"/>,
        /// nur in die andere Richtung: <see cref="EnvelopeSettings.CoarseSteps"/>
        /// gleichmaessige Schritte von <paramref name="outerRadius"/> bis
        /// <see cref="EnvelopeSettings.MinRadius"/>, der erste unerreichbare
        /// wird mit <see cref="EnvelopeSettings.Refinements"/> Halbierungen
        /// gegen den letzten erreichbaren verfeinert. Gemeldet wird der
        /// erreichbare Rand, wie aussen auch.
        /// </summary>
        /// <param name="direction">Richtung des Strahls, wird normiert.</param>
        /// <param name="outerRadius">Die aeussere Grenze auf diesem Strahl, etwa aus <see cref="Sample"/>.</param>
        /// <returns>
        /// Die Weite in Metern ab dem Ursprung; 0, wenn der Strahl bis
        /// MinRadius erreichbar bleibt (keine innere Grenze im abgetasteten
        /// Bereich) oder <paramref name="outerRadius"/> nichts traegt.
        /// </returns>
        public static float InnerRadiusFromOuter(
            IRobotKinematics kinematics, Vector3 direction, float outerRadius,
            EnvelopeSettings settings)
        {
            if (kinematics == null) throw new ArgumentNullException(nameof(kinematics));
            if (direction.sqrMagnitude < 1e-12f) return 0f;
            direction = direction.normalized;

            float innen = Mathf.Max(0f, settings.MinRadius);
            if (outerRadius <= innen) return 0f;

            Quaternion[] orientations = Orientierungen(settings);
            var buffer = new IkSolution[Mathf.Max(1, kinematics.SolutionCount)];
            bool Erreichbar(float r) => IsReachable(kinematics, direction * r, orientations,
                                                    settings.Kind, settings.JointFilter, buffer);

            // Die aeussere Grenze ist der erreichbare Rand; traegt sie nicht
            // (etwa weil sie aus anderen Einstellungen stammt), gibt es nichts.
            if (!Erreichbar(outerRadius)) return 0f;

            int schritte = Mathf.Max(2, settings.CoarseSteps);
            float schritt = (outerRadius - innen) / (schritte - 1);
            float erreichbar = outerRadius;
            float unerreichbar = -1f;
            for (int i = 1; i < schritte; i++)
            {
                float r = outerRadius - schritt * i;
                if (!Erreichbar(r))
                {
                    unerreichbar = r;
                    break;
                }
                erreichbar = r;
            }

            if (unerreichbar < 0f) return 0f;

            for (int k = 0; k < settings.Refinements; k++)
            {
                float mitte = 0.5f * (erreichbar + unerreichbar);
                if (Erreichbar(mitte)) erreichbar = mitte;
                else unerreichbar = mitte;
            }
            return erreichbar;
        }

        /// <summary>
        /// Wie <see cref="InnerRadiusFromOuter(IRobotKinematics, Vector3, float, EnvelopeSettings)"/>,
        /// sucht die aeussere Grenze aber selbst. Doppelt so teuer; wer sie
        /// schon kennt, nimmt die andere Fassung.
        /// </summary>
        public static float InnerRadiusFromOuter(
            IRobotKinematics kinematics, Vector3 direction, EnvelopeSettings settings)
        {
            if (direction.sqrMagnitude < 1e-12f) return 0f;
            direction = direction.normalized;
            float aussen = OuterRadius(kinematics, direction, settings);
            return aussen > 0f ? InnerRadiusFromOuter(kinematics, direction, aussen, settings) : 0f;
        }

        /// <summary>
        /// Sucht auf einer Geraden (etwa der Achse 1) das erste
        /// unerreichbare Stueck zwischen erreichbaren und gibt seine Mitte
        /// zurueck. Das ist ein guter <c>center</c> fuer
        /// <see cref="InnerRadius"/>.
        /// </summary>
        /// <param name="from">Anfang der Suche, etwa der Fuss.</param>
        /// <param name="direction">Richtung der Geraden, wird normiert.</param>
        /// <param name="length">Wie weit gesucht wird, in Metern.</param>
        /// <param name="step">Schrittweite in Metern.</param>
        /// <param name="center">Mitte des Stuecks.</param>
        /// <param name="halfLength">Halbe Laenge des Stuecks.</param>
        /// <returns>Falsch, wenn es auf der Geraden kein solches Stueck gibt.</returns>
        public static bool FindHollowOnLine(
            IRobotKinematics kinematics, Vector3 from, Vector3 direction, float length,
            float step, EnvelopeSettings settings, out Vector3 center, out float halfLength)
        {
            if (kinematics == null) throw new ArgumentNullException(nameof(kinematics));
            center = from;
            halfLength = 0f;
            if (step <= 0f || length <= 0f || direction.sqrMagnitude < 1e-12f) return false;
            direction = direction.normalized;

            Quaternion[] orientations = Orientierungen(settings);
            var buffer = new IkSolution[Mathf.Max(1, kinematics.SolutionCount)];

            bool warErreichbar = false;
            float anfang = -1f;
            int n = Mathf.CeilToInt(length / step);
            for (int i = 0; i <= n; i++)
            {
                float s = Mathf.Min(length, i * step);
                bool ok = IsReachable(kinematics, from + direction * s, orientations,
                                      settings.Kind, settings.JointFilter, buffer);
                if (ok)
                {
                    if (anfang >= 0f)
                    {
                        center = from + direction * (0.5f * (anfang + s));
                        halfLength = 0.5f * (s - anfang);
                        return true;
                    }
                    warErreichbar = true;
                }
                else if (warErreichbar && anfang < 0f)
                {
                    anfang = s;
                }
            }
            return false;
        }

        private static Quaternion[] Orientierungen(EnvelopeSettings settings)
            => settings.Orientations != null && settings.Orientations.Length > 0
                ? settings.Orientations
                : Identity;

        /// <summary>Der Kern beider Wege; wahr, wenn etwas gefunden wurde.</summary>
        private static bool OuterRadius(
            IRobotKinematics kinematics, Vector3 dir, EnvelopeSettings settings,
            Quaternion[] orientations, IkSolution[] buffer, out float radius)
        {
            radius = 0f;
            float span = settings.MaxRadius - settings.MinRadius;
            float step = span / (settings.CoarseSteps - 1);

            // Vorsuche von aussen nach innen. Siehe Klassenkommentar:
            // umgekehrt findet man den Innenhohlraum.
            int hit = -1;
            for (int s = settings.CoarseSteps - 1; s >= 0; s--)
            {
                float r = settings.MinRadius + step * s;
                if (IsReachable(kinematics, dir * r, orientations, settings.Kind,
                                settings.JointFilter, buffer))
                {
                    hit = s;
                    break;
                }
            }

            if (hit < 0) return false;

            // Der aeusserste Vorschritt war schon erreichbar: Die Grenze
            // liegt ausserhalb des abgetasteten Bereichs. MaxRadius
            // melden -- nicht raten -- und das ist der Hinweis, dass
            // MaxRadius zu klein gewaehlt war.
            if (hit == settings.CoarseSteps - 1)
            {
                radius = settings.MaxRadius;
                return true;
            }

            float inner = settings.MinRadius + step * hit;
            float outer = inner + step;
            for (int k = 0; k < settings.Refinements; k++)
            {
                float mid = 0.5f * (inner + outer);
                if (IsReachable(kinematics, dir * mid, orientations, settings.Kind,
                                settings.JointFilter, buffer))
                    inner = mid;
                else
                    outer = mid;
            }
            radius = inner;
            return true;
        }

        private static bool IsReachable(
            IRobotKinematics kinematics, Vector3 point, Quaternion[] orientations,
            ReachabilityKind kind, Func<float[], bool> filter, IkSolution[] buffer)
        {
            bool all = kind == ReachabilityKind.Dexterous;

            for (int o = 0; o < orientations.Length; o++)
            {
                bool ok = AnySolution(kinematics, new Pose(point, orientations[o]),
                                      filter, buffer);

                // Bei "geschickt" genuegt ein Fehlschlag zum Nein, bei
                // "erreichbar" genuegt ein Treffer zum Ja. Beides bricht
                // frueh ab -- bei vielen Ausrichtungen macht das den
                // Unterschied zwischen Sekunden und Minuten.
                if (all && !ok) return false;
                if (!all && ok) return true;
            }

            return all;
        }

        private static bool AnySolution(
            IRobotKinematics kinematics, Pose target,
            Func<float[], bool> filter, IkSolution[] buffer)
        {
            int count = kinematics.SolveAll(target, buffer);

            for (int s = 0; s < count && s < buffer.Length; s++)
            {
                if (!buffer[s].Reachable) continue;
                if (filter != null && !filter(buffer[s].Joints)) continue;
                return true;
            }

            return false;
        }
    }
}
