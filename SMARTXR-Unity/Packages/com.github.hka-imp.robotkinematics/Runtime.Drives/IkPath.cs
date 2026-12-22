using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Eine Folge von Zielen, die der Roboter nacheinander anfaehrt.
    /// Feldnamen bewusst wie zuvor (siehe <see cref="IkTarget"/>).
    ///
    /// WAS HIER AM 21.10. DAZUKAM
    /// --------------------------
    /// Die Bahnabarbeitung. <see cref="startPath"/> war bis dahin eine leere
    /// Huelle: Sie meldete sich einmal und setzte zwei Flaggen auf false.
    /// Damit lief der Waypoint-Ablauf in Szene 2 bis zum letzten Schritt
    /// durch -- Punkt setzen, bewegen, Interpolation waehlen, Menue
    /// ausblenden -- und tat dann nichts.
    ///
    /// Bei der Abloesung von realvirtual Professional blieben nur Name und
    /// Felder erhalten, damit bestehende Szenen ihre Werte behalten; einen
    /// Inhalt hatte die Methode bei uns nie. Die Luecke ist also nicht
    /// entstanden, sie wurde nur nie gefuellt.
    ///
    /// WIE ERKANNT WIRD, DASS EIN ZIEL ERREICHT IST
    /// --------------------------------------------
    /// Ueber den <b>Abstand am Werkzeugpunkt</b>, nicht ueber die Antriebe.
    /// Das ist Absicht: <see cref="IJointActuator"/> kennt bewusst kein
    /// „angekommen", weil ein Articulation Body und ein eigenstaendiger
    /// Antrieb das verschieden beantworten wuerden. Der Werkzeugpunkt ist
    /// das, worauf es ankommt, und er ist fuer beide Antriebsarten dasselbe.
    ///
    /// PUNKT-ZU-PUNKT UND LINEAR
    /// -------------------------
    /// Bei <see cref="IkTarget.InterpolationMode.PointToPoint"/> bekommt die
    /// Rueckwaertsrechnung das Ziel direkt: Jede Achse faehrt mit ihrer
    /// eigenen Geschwindigkeit, der Werkzeugpunkt beschreibt dabei einen
    /// Bogen.
    ///
    /// Bei <see cref="IkTarget.InterpolationMode.Linear"/> wandert stattdessen
    /// ein Hilfsziel auf gerader Linie vom vorigen zum naechsten Punkt, und
    /// die Rechnung folgt ihm. Nur so entsteht eine gerade Bahn im Raum --
    /// eine Rueckwaertsrechnung allein liefert sie nicht, weil sie nur den
    /// Endpunkt kennt.
    ///
    /// PUNKT-ZU-PUNKT MIT GEFUEHRTER GESCHWINDIGKEIT (23.11.)
    /// -----------------------------------------------------
    /// Befund aus dem Windows-Player: *"PTP ist viel zu schnell, LIN hat
    /// eine geregelte Geschwindigkeit"*. Punkt-zu-Punkt gab den Antrieben
    /// das Endziel auf einmal vor, und ein Articulation Body mit steifem
    /// Antrieb ist dann in wenigen Bildern dort. "Jede Achse mit ihrer
    /// eigenen Geschwindigkeit" hiess also: so schnell die Physik kann.
    ///
    /// Jetzt fuehrt die Bahn auch Punkt-zu-Punkt selbst, im Gelenkraum: Die
    /// Zielwinkel werden einmal gerechnet (<see cref="IkSolver.TrySolveJoints"/>),
    /// und die Sollwerte wandern synchron dorthin, alle Achsen beginnen und
    /// enden zusammen. Die Dauer bestimmt die Achse mit dem weitesten Weg
    /// bei <see cref="PtpJointSpeed"/>, und sie ist nie kuerzer als die
    /// gerade Strecke bei der linearen Geschwindigkeit des Ziels
    /// (<see cref="PtpDuration"/>). So sind PTP und LIN vergleichbar schnell.
    /// Ohne abgelesene Kette (nur die Masse a1..c4) bleibt es beim alten
    /// Weg ueber <see cref="IkSolver.SolveIK"/>.
    ///
    /// DIE BAHN UEBERNIMMT DEN ROBOTER
    /// -------------------------------
    /// Befund vom selben Tag: Nach dem Ziehen am Werkzeuggriff startete die
    /// Bahn nicht mehr. Der Griff hatte den <see cref="RobotController"/>
    /// in den Werkzeugpunkt-Modus geschaltet, und der stellt in jedem
    /// LateUpdate die Gelenke auf sein Ziel, also nach der Bahn und gegen
    /// sie. Die Bahn fuhr, der Controller holte den Arm im selben Bild
    /// zurueck. Deshalb schaltet die Bahn einen Controller am selben Roboter
    /// beim Start und waehrend der Fahrt in den Gelenkmodus.
    /// </summary>
    public class IkPath : MonoBehaviour
    {
        [Header("Bahn")]
        public IkSolver RobotIK;
        public List<IkTarget> Path = new List<IkTarget>();
        public IkTarget CurrentTarget;
        public IkTarget LastTarget;
        public int NumTarget;
        public bool LoopPath;

        [Header("Zustand")]
        public bool PathIsActive;
        public bool PathIsFinished;
        public bool LinearPathActive;
        public float LinearPathPos;
        public bool ForceStop;

        /// <summary>
        /// Gemeinsamer Geschwindigkeitsgriff fuer die ganze Bahn, 1 ist
        /// normal, 0 steht. Er wirkt, weil die Sollwerte je Bild neu
        /// vorgegeben werden: Langsamer vorgeben heisst langsamer fahren.
        ///
        /// Fuer eigenstaendige Antriebe, die von sich aus weiterfahren, gibt
        /// es stattdessen <see cref="ISpeedGovernor"/>.
        /// </summary>
        public float SpeedOverride = 1f;

        [Header("Arrival")]
        [Tooltip("Distance at the tool point below which a target counts as reached.")]
        public float PositionTolerance = 0.005f;

        [Tooltip("Angular deviation in degrees below which a target counts as reached.")]
        public float RotationTolerance = 2.0f;

        [Tooltip("Seconds after which an unreached target is given up. "
                 + "0 disables giving up; a path can then get stuck.")]
        public float TargetTimeout = 20f;

        [Header("Point to point")]
        [Tooltip("Joint speed for point-to-point moves, degrees per second. The axis with "
                 + "the longest way sets the duration, all axes start and stop together.")]
        public float PtpJointSpeed = 45f;

        [Tooltip("On: a point-to-point move takes at least as long as the straight line "
                 + "would at the linear speed of the target, so PTP and LIN are comparable.")]
        public bool PtpAtLeastLinearTime = true;

        /// <summary>Faehrt gerade eine gefuehrte Punkt-zu-Punkt-Bewegung.</summary>
        public bool PtpActive => _ptpAktiv;

        /// <summary>Geplante Dauer der laufenden Punkt-zu-Punkt-Bewegung in Sekunden.</summary>
        public float PtpPlannedDuration => _ptpAktiv ? _ptpDauer : 0f;

        [Header("Display")]
        public bool DrawPath = true;
        public bool DrawTargets = true;
        public bool DebugPath;

        [Header("Ergebnis")]
        public Vector3 LastPlannedPosition;
        public Quaternion LastPlannedRotation = Quaternion.identity;
        public Transform TCP;
        public bool SetNewTCP;

        // --- innerer Zustand -------------------------------------------------
        private float _restWartezeit;
        private bool _wartet;
        private float _zeitAmZiel;

        // Hilfsziel fuer die lineare Bewegung. Es wird erst angelegt, wenn
        // tatsaechlich ein Ziel linear angefahren wird: Wer nur Punkt-zu-Punkt
        // fahert, bekommt kein zusaetzliches Objekt in die Szene.
        private IkTarget _linearZiel;
        private Vector3 _linearVon;
        private Quaternion _linearVonRot;
        private float _linearStrecke;

        // Gefuehrte Punkt-zu-Punkt-Bewegung im Gelenkraum.
        private bool _ptpAktiv;
        private float[] _ptpVon, _ptpNach, _ptpSoll;
        private float _ptpDauer, _ptpZeit;
        private Vector3 _ptpZielOrt;
        private Quaternion _ptpZielDrehung;

        private RobotController _steuerung;
        private bool _steuerungGesucht;

        /// <summary>Startet das Abfahren der Bahn beim ersten Ziel.</summary>
        public void startPath()
        {
            if (RobotIK == null)
            {
                Debug.LogWarning($"[IkPath] {name}: kein RobotIK gesetzt, die Bahn kann "
                                 + "nicht abgefahren werden.", this);
                return;
            }

            if (Path == null || Path.Count == 0)
            {
                Debug.LogWarning($"[IkPath] {name}: the path is empty.", this);
                PathIsActive = false;
                PathIsFinished = true;
                return;
            }

            NumTarget = 0;
            LastTarget = null;
            CurrentTarget = NaechstesGueltiges(0);
            if (CurrentTarget == null)
            {
                Debug.LogWarning($"[IkPath] {name}: the path contains only empty "
                                 + "entries.", this);
                PathIsActive = false;
                PathIsFinished = true;
                return;
            }
            PathIsActive = true;
            PathIsFinished = false;
            ForceStop = false;
            _wartet = false;
            _restWartezeit = 0f;
            _zeitAmZiel = 0f;

            SteuerungFreigeben();
            BewegungVorbereiten();

            if (DebugPath)
                Debug.Log($"[IkPath] {name}: Bahn gestartet, {Path.Count} Ziele.", this);
        }

        /// <summary>Haelt die Bahn an, ohne sie zu beenden.</summary>
        public void stopPath()
        {
            PathIsActive = false;
            LinearPathActive = false;
            _ptpAktiv = false;
        }

        /// <summary>
        /// Schaltet einen <see cref="RobotController"/> am selben Roboter aus
        /// dem Werkzeugpunkt-Modus, damit er der Bahn nicht in jedem Bild die
        /// Gelenke zuruecksetzt. Siehe "Die Bahn uebernimmt den Roboter".
        /// </summary>
        private void SteuerungFreigeben()
        {
            if (!_steuerungGesucht || _steuerung == null)
            {
                _steuerungGesucht = true;
                _steuerung = RobotIK != null ? RobotIK.GetComponentInParent<RobotController>() : null;
                if (_steuerung == null) _steuerung = GetComponentInParent<RobotController>();
            }

            if (_steuerung != null && _steuerung.ControlMode == RobotController.Mode.Tcp)
                _steuerung.ControlMode = RobotController.Mode.Joints;
        }

        private void Update() => Schritt(Time.deltaTime);

        /// <summary>
        /// Ein Takt der Bahnabarbeitung. Oeffentlich und mit uebergebener
        /// Zeitspanne, damit Tests die Bahn schrittweise durchfahren koennen,
        /// ohne eine Szene im Play-Modus zu brauchen.
        ///
        /// Das ist kein Zugestaendnis an die Tests, sondern der ehrlichere
        /// Schnitt: Eine Zustandsmaschine, die ihre eigene Zeit aus
        /// <c>Time.deltaTime</c> zieht, laesst sich weder pruefen noch
        /// zeitgerafft abspielen.
        /// </summary>
        public void Schritt(float deltaZeit)
        {
            if (!PathIsActive || ForceStop) return;

            if (RobotIK == null || CurrentTarget == null)
            {
                PathIsActive = false;
                return;
            }

            float dt = deltaZeit * Mathf.Max(0f, SpeedOverride);

            // --- Warten am Ziel ---------------------------------------------
            if (_wartet)
            {
                _restWartezeit -= dt;
                if (_restWartezeit > 0f) return;
                _wartet = false;
                Weiterschalten();
                return;
            }

            // Hat jemand waehrend der Fahrt den Werkzeugpunkt-Modus
            // eingeschaltet (Griff, Joystick), holt die Bahn sich den Arm
            // zurueck. Zwei Herren an denselben Gelenken gehen nicht.
            SteuerungFreigeben();

            // --- Sollwert vorgeben ------------------------------------------
            // Je Bild neu, und genau daran haengt SpeedOverride.
            IkTarget sollwert = LinearPathActive ? LinearFortschreiben(dt) : CurrentTarget;
            if (!LinearPathActive && _ptpAktiv) PtpFortschreiben(dt);
            else RobotIK.SolveIK(sollwert);

            LastPlannedPosition = sollwert.transform.position;
            LastPlannedRotation = sollwert.transform.rotation;

            // --- Ankunft pruefen --------------------------------------------
            _zeitAmZiel += dt;

            if (!Angekommen(CurrentTarget))
            {
                if (TargetTimeout > 0f && _zeitAmZiel > TargetTimeout)
                {
                    Debug.LogWarning(
                        $"[IkPath] {name}: target '{CurrentTarget.name}' not reached "
                        + $"after {TargetTimeout:F0} s. "
                        + (CurrentTarget.Reachable
                            ? "It is reachable, the drive just does not get there."
                            : "The inverse kinematics finds no solution.")
                        + " The path is aborted.", this);
                    PathIsActive = false;
                    PathIsFinished = true;
                }
                return;
            }

            if (CurrentTarget.WaitForSeconds > 0f)
            {
                _wartet = true;
                _restWartezeit = CurrentTarget.WaitForSeconds;
                return;
            }

            Weiterschalten();
        }

        /// <summary>Geht zum naechsten Ziel oder beendet die Bahn.</summary>
        private void Weiterschalten()
        {
            LastTarget = CurrentTarget;
            NumTarget++;
            _zeitAmZiel = 0f;

            if (NumTarget >= Path.Count)
            {
                if (LoopPath)
                {
                    NumTarget = 0;
                }
                else
                {
                    PathIsActive = false;
                    PathIsFinished = true;
                    LinearPathActive = false;
                    if (DebugPath) Debug.Log($"[IkPath] {name}: Bahn beendet.", this);
                    return;
                }
            }

            CurrentTarget = NaechstesGueltiges(NumTarget);
            if (CurrentTarget == null)
            {
                // Nur noch Luecken uebrig. Das ist kein Fehler: Zielpunkte
                // lassen sich zur Laufzeit loeschen, und dann endet die Bahn
                // eben dort, statt stillschweigend haengenzubleiben.
                PathIsActive = false;
                PathIsFinished = true;
                LinearPathActive = false;
                return;
            }
            BewegungVorbereiten();
        }

        /// <summary>
        /// Bereitet die Fahrt zum aktuellen Ziel vor: linear, wenn das Ziel
        /// es verlangt und darf, sonst gefuehrt Punkt-zu-Punkt.
        /// </summary>
        private void BewegungVorbereiten()
        {
            LinearVorbereiten();
            if (LinearPathActive) _ptpAktiv = false;
            else PtpVorbereiten();
        }

        /// <summary>
        /// Sucht ab <paramref name="ab"/> den naechsten Eintrag, der noch
        /// existiert, und setzt <see cref="NumTarget"/> darauf.
        ///
        /// Noetig, weil ein Zielpunkt zur Laufzeit verschwinden kann -- etwa
        /// wenn der Nutzer ihn wegwirft. Eine Luecke in der Liste soll die
        /// Bahn nicht beenden, sondern uebersprungen werden.
        /// </summary>
        private IkTarget NaechstesGueltiges(int ab)
        {
            for (int i = ab; i < Path.Count; i++)
            {
                if (Path[i] == null) continue;
                NumTarget = i;
                return Path[i];
            }
            return null;
        }

        /// <summary>
        /// Ist der Werkzeugpunkt nah genug am Ziel? Die Drehung wird nur
        /// geprueft, wenn eine Toleranz dafuer gesetzt ist: Bei einem
        /// Fuenfachser ist nicht jede Ausrichtung erreichbar, und dann wuerde
        /// eine harte Winkelpruefung die Bahn ewig blockieren.
        /// </summary>
        private bool Angekommen(IkTarget ziel)
        {
            if (ziel == null) return true;

            Vector3 tcp = RobotIK.GetTCPPosGlobal();
            if (Vector3.Distance(tcp, ziel.transform.position) > PositionTolerance)
                return false;

            if (RotationTolerance <= 0f) return true;

            float winkel = Quaternion.Angle(RobotIK.GetTCPRotGlobal(), ziel.transform.rotation);
            return winkel <= RotationTolerance;
        }

        // --- Lineare Bewegung -------------------------------------------------

        /// <summary>
        /// Legt fest, ob das naechste Ziel linear angefahren wird, und merkt
        /// sich den Startpunkt dafuer.
        /// </summary>
        private void LinearVorbereiten()
        {
            LinearPathPos = 0f;
            LinearPathActive = CurrentTarget != null
                && CurrentTarget.InterpolationToTarget == IkTarget.InterpolationMode.Linear;

            // Der Bahnplaner hat festgestellt, dass die Gerade den Zweig
            // verlaesst: Dann geht sie nicht, und Punkt-zu-Punkt in den
            // gewaehlten Zweig ist die ehrliche Ersatzfahrt.
            if (LinearPathActive && !CurrentTarget.LinearAllowed)
            {
                LinearPathActive = false;
                if (DebugPath)
                    Debug.Log($"[IkPath] {name}: '{CurrentTarget.name}' changes branch, "
                              + "driving point-to-point instead of linear.", this);
            }

            if (!LinearPathActive) return;

            _linearVon = RobotIK.GetTCPPosGlobal();
            _linearVonRot = RobotIK.GetTCPRotGlobal();
            _linearStrecke = Vector3.Distance(_linearVon, CurrentTarget.transform.position);

            if (_linearStrecke < 1e-4f)
            {
                // Nichts zu fahren: Dann ist die gerade Linie keine Linie, und
                // Punkt-zu-Punkt tut dasselbe ohne Hilfsobjekt.
                LinearPathActive = false;
                return;
            }

            if (_linearZiel == null)
            {
                var go = new GameObject($"{name} LIN-Sollwert");
                go.transform.SetParent(transform, false);
                go.hideFlags = HideFlags.DontSave;
                _linearZiel = go.AddComponent<IkTarget>();
            }

            _linearZiel.RobotIK = RobotIK;
            _linearZiel.InterpolationToTarget = IkTarget.InterpolationMode.PointToPoint;
            _linearZiel.Solution = CurrentTarget.Solution;
            _linearZiel.Branch = CurrentTarget.Branch;
            _linearZiel.transform.SetPositionAndRotation(_linearVon, _linearVonRot);
        }

        /// <summary>
        /// Schiebt das Hilfsziel ein Stueck weiter auf der Geraden und liefert
        /// es als Sollwert zurueck.
        ///
        /// <c>LinearSpeedToTarget</c> steht in Millimetern je Sekunde -- so
        /// war es in den vorhandenen Szenen serialisiert, und der Vorgabewert
        /// 500 ergibt nur so einen sinnvollen Wert (0,5 m/s).
        /// </summary>
        private IkTarget LinearFortschreiben(float dt)
        {
            if (_linearZiel == null || _linearStrecke < 1e-4f) return CurrentTarget;

            float meterProSekunde = Mathf.Max(0.001f, CurrentTarget.LinearSpeedToTarget * 0.001f);
            LinearPathPos = Mathf.Clamp01(LinearPathPos + meterProSekunde * dt / _linearStrecke);

            _linearZiel.transform.SetPositionAndRotation(
                Vector3.Lerp(_linearVon, CurrentTarget.transform.position, LinearPathPos),
                Quaternion.Slerp(_linearVonRot, CurrentTarget.transform.rotation, LinearPathPos));

            return _linearZiel;
        }

        // --- Gefuehrte Punkt-zu-Punkt-Bewegung --------------------------------

        /// <summary>
        /// Dauer einer synchronen Punkt-zu-Punkt-Bewegung in Sekunden.
        ///
        /// Die Achse mit dem weitesten Weg bestimmt sie bei
        /// <paramref name="gelenkGradProSekunde"/>. Ist
        /// <paramref name="meterProSekunde"/> groesser null, dauert sie
        /// mindestens so lange wie die gerade <paramref name="strecke"/> bei
        /// dieser Geschwindigkeit; so ist PTP nie schneller als LIN zum selben
        /// Punkt. Schubgelenke zaehlen mit ihrem Weg in Metern wie Radiant;
        /// beim KR 10 und SO-101 gibt es keine. Mindestens 0,05 s, damit auch
        /// ein Nullweg nicht durch null teilt.
        /// </summary>
        public static float PtpDuration(float[] von, float[] nach, float gelenkGradProSekunde,
                                        float strecke, float meterProSekunde)
        {
            float weg = 0f;
            if (von != null && nach != null)
                for (int i = 0; i < von.Length && i < nach.Length; i++)
                    weg = Mathf.Max(weg, Mathf.Abs(nach[i] - von[i]));

            float radProSekunde = Mathf.Max(1e-3f, gelenkGradProSekunde * Mathf.Deg2Rad);
            float dauer = weg / radProSekunde;
            if (meterProSekunde > 0f) dauer = Mathf.Max(dauer, strecke / meterProSekunde);
            return Mathf.Max(0.05f, dauer);
        }

        /// <summary>
        /// Rechnet die Zielwinkel und die Dauer. Ohne Kette oder ohne
        /// Loesung bleibt <see cref="_ptpAktiv"/> aus, und <see cref="Schritt"/>
        /// faehrt wie bisher ueber <see cref="IkSolver.SolveIK"/>.
        /// </summary>
        private void PtpVorbereiten()
        {
            _ptpAktiv = false;
            if (RobotIK == null || CurrentTarget == null) return;

            int n = RobotIK.ChainDof;
            if (n == 0) return;

            float[] von = RobotIK.CurrentJoints();
            if (von == null) return;
            var nach = new float[n];
            if (!RobotIK.TrySolveJoints(CurrentTarget, nach)) return;

            _ptpVon = von;
            _ptpNach = nach;
            if (_ptpSoll == null || _ptpSoll.Length != n) _ptpSoll = new float[n];
            _ptpZeit = 0f;
            _ptpZielOrt = CurrentTarget.transform.position;
            _ptpZielDrehung = CurrentTarget.transform.rotation;

            float strecke = Vector3.Distance(RobotIK.GetTCPPosGlobal(), _ptpZielOrt);
            float mps = PtpAtLeastLinearTime ? CurrentTarget.LinearSpeedToTarget * 0.001f : 0f;
            _ptpDauer = PtpDuration(von, nach, PtpJointSpeed, strecke, mps);
            _ptpAktiv = true;

            if (DebugPath)
                Debug.Log($"[IkPath] {name}: PTP to '{CurrentTarget.name}' in {_ptpDauer:F2} s.", this);
        }

        /// <summary>
        /// Schiebt die Gelenksollwerte ein Stueck weiter. Weich an- und
        /// auslaufend (smoothstep): Die Spitze liegt beim 1,5-fachen der
        /// mittleren Geschwindigkeit, dafuer ruckt nichts am Anfang und Ende.
        ///
        /// Wurde das Ziel waehrend der Fahrt verschoben, werden die
        /// Zielwinkel neu gerechnet; Zeit und Startwinkel bleiben.
        /// </summary>
        private void PtpFortschreiben(float dt)
        {
            Transform z = CurrentTarget.transform;
            if ((z.position - _ptpZielOrt).sqrMagnitude > 1e-6f
                || Quaternion.Angle(z.rotation, _ptpZielDrehung) > 0.5f)
            {
                _ptpZielOrt = z.position;
                _ptpZielDrehung = z.rotation;
                RobotIK.TrySolveJoints(CurrentTarget, _ptpNach);
            }

            _ptpZeit += dt;
            float s = Mathf.Clamp01(_ptpZeit / Mathf.Max(1e-4f, _ptpDauer));
            float p = s * s * (3f - 2f * s);
            for (int i = 0; i < _ptpSoll.Length; i++)
                _ptpSoll[i] = Mathf.Lerp(_ptpVon[i], _ptpNach[i], p);
            RobotIK.DriveJoints(_ptpSoll);
        }

        private void OnDisable()
        {
            PathIsActive = false;
            LinearPathActive = false;
            _ptpAktiv = false;
        }
    }
}
