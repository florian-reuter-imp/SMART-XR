using System;
using System.Collections.Generic;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Safety
{
    /// <summary>Was gerade gilt.</summary>
    public enum SafetyLevel
    {
        /// <summary>Keine Zone besetzt.</summary>
        Clear,

        /// <summary>Langsamzone besetzt.</summary>
        Slow,

        /// <summary>Haltezone besetzt, oder nach einem Halt noch verriegelt.</summary>
        Stop
    }

    /// <summary>
    /// Bremst und haelt den Roboter, solange jemand in einer Sicherheitszone
    /// steht.
    ///
    /// DIE ZWEI BREMSWEGE, UND WARUM ES ZWEI SEIN MUESSEN
    /// --------------------------------------------------
    /// 1. <b>Die Bahn</b> (<see cref="IkPath.SpeedOverride"/> und
    ///    <see cref="IkPath.ForceStop"/>). Sie gibt die Sollwerte vor, also
    ///    wirkt sie <b>immer</b> -- auch auf Articulation Bodies, die nur
    ///    dem Sollwert folgen.
    /// 2. <b>Die Gelenke</b> (<see cref="ISpeedGovernor"/>). Sie wirkt nur
    ///    dort, wo ein Antrieb <b>eigenstaendig faehrt</b>: Ein
    ///    realvirtual-Drive bekommt ein Ziel und bewegt sich danach selbst
    ///    dorthin. Bremst man nur die Bahn, faehrt er sein altes Ziel in
    ///    alter Geschwindigkeit weiter an.
    ///
    /// Wer nur Weg 1 geht, bremst realvirtual-Drives nicht. Wer nur Weg 2
    /// geht, bremst Articulation Bodies nicht. Dieses Bauteil geht beide.
    /// <see cref="GovernedJoints"/> sagt, wie viele Gelenke den zweiten Weg
    /// befolgt haben -- und <b>null ist bei Articulation Bodies richtig</b>,
    /// kein Fehler.
    ///
    /// WARUM GEZAEHLT UND NICHT GESCHALTET WIRD
    /// ----------------------------------------
    /// Zonen duerfen sich ueberlappen. Wer beim Eintritt einen Schalter setzt
    /// und beim Austritt loescht, hebt beim Verlassen der ersten Zone die
    /// Bremse auf, obwohl der Mensch noch in der zweiten steht. Also werden
    /// Ein- und Austritte gezaehlt.
    ///
    /// DIE VERRIEGELUNG NACH EINEM HALT
    /// --------------------------------
    /// Nach einem Halt bleibt der Roboter stehen, bis <b>beide</b> Zonen frei
    /// sind -- nicht nur die Haltezone. Wer aus der Haltezone in die
    /// Langsamzone tritt, steht also noch im Weg, und ein Roboter, der genau
    /// dann langsam losfaehrt, ist genau das Verhalten, das eine
    /// Sicherheitszone verhindern soll.
    ///
    /// Das ist bewusst strenger als notwendig und laesst sich ueber
    /// <see cref="LatchAfterStop"/> abschalten.
    /// </summary>
    [AddComponentMenu("SMART-XR/Sicherheitszonen-Regler")]
    public class SafetyZoneController : MonoBehaviour
    {
        [Tooltip("The path that gets slowed down. Empty: looked up on this "
                 + "GameObject and then on the children.")]
        public IkPath Path;

        [Header("Behaviour")]
        [Tooltip("Speed is reduced to this much in the slow zone.")]
        [Range(0.05f, 1f)] public float SlowFactor = 0.3f;

        [Tooltip("After a stop, stay put until both zones are clear.")]
        public bool LatchAfterStop = true;

        [Tooltip("For point-to-point moves, slow down only from the next target on. "
                 + "Applies only to independent drives; see the comment.")]
        public bool DeferSlowDuringPtp = true;

        private readonly List<IJointActuator> _joints = new List<IJointActuator>();
        private int _slowContacts;
        private int _stopContacts;
        private bool _latched;
        private bool _slowDeferred;
        private IkTarget _deferredFrom;

        /// <summary>Was gerade gilt.</summary>
        public SafetyLevel Level { get; private set; } = SafetyLevel.Clear;

        /// <summary>Wie viele Koerper in Langsamzonen stehen.</summary>
        public int SlowContacts => _slowContacts;

        /// <summary>Wie viele Koerper in Haltezonen stehen.</summary>
        public int StopContacts => _stopContacts;

        /// <summary>
        /// Wie viele Gelenke sich ueber <see cref="ISpeedGovernor"/> bremsen
        /// lassen. Null heisst: Es bremst allein die Bahn -- der Normalfall
        /// bei Articulation Bodies.
        /// </summary>
        public int GovernedJoints { get; private set; }

        /// <summary>Was fehlt, oder null.</summary>
        public string Problem { get; private set; }

        /// <summary>Wird nach jedem Wechsel der Stufe gemeldet.</summary>
        public event Action<SafetyLevel> LevelChanged;

        private void Awake() => Bind();

        private void OnEnable() => Apply();

        private void OnDisable()
        {
            // Ein abgeschaltetes Sicherheitsbauteil darf den Roboter nicht
            // gebremst oder gehalten zuruecklassen -- sonst steht er und
            // niemand findet den Grund.
            Release();
        }

        private void Update() => Poll();

        /// <summary>
        /// Prueft, ob ein aufgeschobenes Bremsen jetzt greifen darf.
        ///
        /// Wird normalerweise von <c>Update</c> gerufen. Oeffentlich, damit
        /// eine Pruefung oder eine Ansteuerung mit festem Schritt den Regler
        /// weiterstellen kann, ohne auf Unitys Bildtakt zu warten.
        /// </summary>
        public void Poll()
        {
            if (_slowDeferred) UpdateDeferredSlow();
        }

        /// <summary>
        /// Sucht Bahn, Gelenke und Zonen neu. Nach einem Roboterwechsel
        /// aufrufen.
        /// </summary>
        public void Bind()
        {
            if (Path == null)
                Path = GetComponent<IkPath>() ?? GetComponentInChildren<IkPath>(true);

            foreach (SafetyZoneTrigger t in GetComponentsInChildren<SafetyZoneTrigger>(true))
                if (t.Controller == null) t.Controller = this;

            CollectJoints();
        }

        /// <summary>
        /// Setzt die Gelenkliste ausdruecklich, statt sie aus der Bahn zu
        /// lesen.
        ///
        /// WOFUER
        /// ------
        /// Fuer Roboter, deren Gelenke nicht ueber <see cref="IkPath"/>
        /// laufen -- und fuer Pruefungen, die eine bestimmte Antriebsart
        /// nachstellen wollen, ohne sie in der Szene zu haben.
        ///
        /// Ein spaeteres <see cref="Bind"/> ueberschreibt die Liste wieder.
        /// </summary>
        public void UseJoints(IList<IJointActuator> joints)
        {
            _joints.Clear();
            if (joints != null) _joints.AddRange(joints);

            GovernedJoints = SpeedGovernors.Count(_joints);
            Problem = null;
        }

        private void CollectJoints()
        {
            _joints.Clear();
            GovernedJoints = 0;

            if (Path == null)
            {
                Problem = "No IkPath found. Without a path there is nothing to slow down.";
                return;
            }

            Component[] axis = Path.RobotIK != null ? Path.RobotIK.Axis : null;
            if (axis == null || axis.Length == 0)
            {
                Problem = "The path knows no robot with axes.";
                return;
            }

            // Ueber die eigene Abstraktion: Welche Komponente ein Gelenk
            // antreibt, weiss die Antriebsschicht. Dieses Bauteil muss die
            // Bauart nicht kennen -- und kennt deshalb auch kein
            // Fremdpaket.
            for (int i = 0; i < axis.Length; i++)
            {
                IJointActuator a = RobotChainBuilder.Wrap(axis[i]);
                if (a != null) _joints.Add(a);
            }

            GovernedJoints = SpeedGovernors.Count(_joints);
            Problem = _joints.Count == 0
                ? "No joints recognised. Then only the path slows down."
                : null;
        }

        // ── Zonen melden sich ───────────────────────────────────────────────

        public void OnZoneEnter(SafetyZoneKind kind)
        {
            if (kind == SafetyZoneKind.Stop) _stopContacts++;
            else _slowContacts++;

            ArmDeferredSlow();
            Apply();
        }

        public void OnZoneExit(SafetyZoneKind kind)
        {
            if (kind == SafetyZoneKind.Stop) _stopContacts = Mathf.Max(0, _stopContacts - 1);
            else _slowContacts = Mathf.Max(0, _slowContacts - 1);

            if (_slowContacts == 0) ClearDeferredSlow();
            Apply();
        }

        /// <summary>
        /// Setzt alle Zaehler zurueck und gibt den Roboter frei. Fuer einen
        /// Szenenwechsel oder einen Neustart der Uebung.
        /// </summary>
        public void Reset()
        {
            _slowContacts = 0;
            _stopContacts = 0;
            _latched = false;
            ClearDeferredSlow();
            Apply();
        }

        // ── Die Entscheidung ────────────────────────────────────────────────

        private void Apply()
        {
            SafetyLevel ziel = Decide();

            if (ziel == SafetyLevel.Stop) DoStop();
            else if (ziel == SafetyLevel.Slow) DoSlow();
            else Release();

            if (ziel == Level) return;

            Level = ziel;
            LevelChanged?.Invoke(ziel);
        }

        private SafetyLevel Decide()
        {
            if (_stopContacts > 0)
            {
                _latched = LatchAfterStop;
                return SafetyLevel.Stop;
            }

            // Verriegelt: stehen bleiben, bis beide Zonen frei sind.
            if (_latched)
            {
                if (_slowContacts > 0) return SafetyLevel.Stop;
                _latched = false;
            }

            if (_slowContacts == 0) return SafetyLevel.Clear;

            // Bremsen aufgeschoben: noch in alter Geschwindigkeit fahren,
            // bis das naechste Ziel beginnt.
            return _slowDeferred ? SafetyLevel.Clear : SafetyLevel.Slow;
        }

        private void DoStop()
        {
            if (Path != null)
            {
                Path.ForceStop = true;
                Path.SpeedOverride = 0f;
            }

            SpeedGovernors.Halt(_joints);
            ClearDeferredSlow();
        }

        private void DoSlow()
        {
            if (Path != null)
            {
                Path.ForceStop = false;
                Path.SpeedOverride = SlowFactor;
            }

            SpeedGovernors.Release(_joints);
            SpeedGovernors.Apply(_joints, SlowFactor);
        }

        private void Release()
        {
            if (Path != null)
            {
                Path.ForceStop = false;
                Path.SpeedOverride = 1f;
            }

            SpeedGovernors.Release(_joints);
        }

        // ── Die Punkt-zu-Punkt-Feinheit ─────────────────────────────────────

        /// <summary>
        /// Schiebt das Bremsen auf, wenn gerade eine Punkt-zu-Punkt-Fahrt
        /// laeuft.
        ///
        /// WARUM
        /// -----
        /// Bei einer Punkt-zu-Punkt-Fahrt bekommt jeder Antrieb ein Ziel und
        /// faehrt selbst dorthin. Dass alle gleichzeitig ankommen, haengt an
        /// den Geschwindigkeiten, die beim <b>Start</b> der Fahrt gesetzt
        /// wurden. Bremst man mitten darin, laufen die Achsen auseinander --
        /// und der Werkzeugpunkt nimmt einen anderen Weg als geplant. In
        /// einer Sicherheitszone ist ein unerwarteter Weg das Letzte, was man
        /// will.
        ///
        /// Also: bis zum Ende des laufenden Abschnitts in alter
        /// Geschwindigkeit, ab dem naechsten Ziel gebremst.
        ///
        /// WARUM NUR BEI EIGENSTAENDIGEN ANTRIEBEN
        /// ---------------------------------------
        /// Folgen die Gelenke nur einem Sollwert (Articulation Bodies), gibt
        /// es nichts auseinanderzulaufen: Die Bahn rechnet den Sollwert, und
        /// langsamer rechnen aendert den Weg nicht, nur das Tempo. Dann wird
        /// sofort gebremst, was das sicherere Verhalten ist.
        ///
        /// Dass diese Unterscheidung ueberhaupt moeglich ist, liegt an
        /// <see cref="GovernedJoints"/> -- die Zahl sagt, welcher Fall
        /// vorliegt.
        /// </summary>
        private void ArmDeferredSlow()
        {
            if (!DeferSlowDuringPtp || GovernedJoints == 0) return;
            if (Path == null || Path.LinearPathActive) return;
            if (_stopContacts > 0 || _latched) return;
            if (_slowContacts == 0 || _slowDeferred) return;

            _slowDeferred = true;
            _deferredFrom = Path.CurrentTarget;
        }

        private void UpdateDeferredSlow()
        {
            if (Path == null)
            {
                ClearDeferredSlow();
                return;
            }

            // Bei einer Linearfahrt gibt es keine Synchronisation zu
            // schuetzen -- sofort bremsen.
            if (Path.LinearPathActive || _slowContacts == 0 || _stopContacts > 0)
            {
                ClearDeferredSlow();
                Apply();
                return;
            }

            // Sobald das Ziel wechselt, hat der naechste Abschnitt begonnen.
            if (Path.CurrentTarget != _deferredFrom)
            {
                ClearDeferredSlow();
                Apply();
            }
        }

        private void ClearDeferredSlow()
        {
            _slowDeferred = false;
            _deferredFrom = null;
        }

        /// <summary>Kurzfassung des Zustands, fuer eine Anzeige in der Szene.</summary>
        public string Summary()
        {
            string stufe = Level switch
            {
                SafetyLevel.Stop => _stopContacts > 0 ? "STOP" : "STOP (latched)",
                SafetyLevel.Slow => $"SLOW ({SlowFactor:P0})",
                _ => _slowDeferred ? "clear (slowing from next target)" : "clear"
            };

            string wege = GovernedJoints > 0
                ? $"path and {GovernedJoints} joints"
                : "path only (joints follow the setpoint)";

            return $"{stufe}: {_slowContacts} slow, {_stopContacts} stop, brakes {wege}";
        }
    }
}
