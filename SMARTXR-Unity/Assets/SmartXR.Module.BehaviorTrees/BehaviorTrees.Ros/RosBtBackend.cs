using System;
using System.Collections.Generic;
using RosMessageTypes.Sensor;
using RosMessageTypes.Std;
using SmartXR.BehaviorTrees;
using SmartXR.Blocks;
using SmartXR.Ros;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;

namespace SmartXR.BehaviorTrees.Ros
{
    /// <summary>
    /// Fuehrt einen Ablauf im ROS-Stapel aus, also mit BehaviorTree.CPP.
    ///
    /// Die Oberflaeche in der Szene baut den Ablauf, dieser Baustein schickt
    /// ihn als XML hinueber und zeigt den Zustand zurueck. Gerechnet wird
    /// drueben: Die Bewegungsknoten gehen durch MoveIt, und ein Ablauf laeuft
    /// weiter, auch wenn Unity gerade einen Bildaufbau braucht.
    ///
    /// Dasselbe XML liest Groot2. Wer es hat, kann sich auf Port 1667 des
    /// Containers legen und den Baum live mitlesen; notwendig ist es nicht.
    ///
    /// EINRICHTEN
    /// ----------
    /// Diesen Baustein irgendwo in die Szene legen, dazu die uebliche
    /// ROS-Verbindung (ROSConnection mit der Adresse des Containers). Das
    /// Bedienfeld findet ihn von selbst.
    /// </summary>
    public class RosBtBackend : MonoBehaviour, IBtBackend, IBtJointStateSource, IResourceOwner, IResourceUser
    {
        // --- Besitz am Arm ---------------------------------------------
        //
        // Der Baum faehrt denselben Arm wie der Stand "ROS interface". Senden
        // darf die Bruecke deshalb nur, solange ihr Auftraggeber den Arm
        // haelt (RosArmService, ResourceArbiter). Wer sie benutzt, traegt sich
        // in ActingFor ein und stellt den Anspruch selbst; ohne Auftraggeber
        // beansprucht die Bruecke den Arm fuer sich, sobald ein Baum geladen
        // oder gestartet wird.

        /// <summary>Fuer "in use by X", wenn die Bruecke fuer sich selbst faehrt.</summary>
        public string DisplayName { get; set; } = "Behavior trees";

        string IResourceOwner.OwnerId => "bt-bridge#" + GetInstanceID();

        /// <summary>Fuer wen die Bruecke faehrt. null: fuer sich selbst.</summary>
        public IResourceOwner ActingFor { get; set; }

        /// <summary>Der Arm, den diese Bruecke faehrt.</summary>
        public ResourceKey Resource => Dienst.Key;

        /// <summary>Der Auftraggeber haelt den Arm.</summary>
        public virtual bool Ready => Dienst.IsReady(Besitzer);

        /// <summary>Warum zuletzt nicht gesendet wurde, oder wer den Arm hat.</summary>
        public string BusyText => Dienst.BusyText(Besitzer);

        private IResourceOwner Besitzer => ActingFor ?? this;

        private RosArmService Dienst => _dienst != null ? _dienst : (_dienst = RosArmService.For(Connection, Namespace));

        private void Beanspruchen()
        {
            if (ActingFor != null) return;
            if (ResourceArbiter.ClaimOf(this, Dienst.Key) == null) ResourceArbiter.Request(this, Dienst.Key);
        }

        [Header("Connection")]
        [Tooltip("Empty: the scene's default connection (ROSConnection.GetOrCreateInstance).")]
        public ROSConnection Connection;

        [Tooltip("Prefix for all topics, e.g. /so101_b. Empty: none.")]
        public string Namespace = "";

        [Header("Topics")]
        public string TreeTopic = "/smartxr/bt_tree";
        public string CommandTopic = "/smartxr/bt_command";
        public string StatusTopic = "/smartxr/bt_status";

        [Tooltip("Sensors and actuator signals are published below this, "
                 + "the name is appended.")]
        public string SignalPrefix = "/smartxr/signal/";

        [Tooltip("Without a status message within this time the server counts as gone.")]
        public float TimeoutSeconds = 5f;

        // Seit dem 13.11. sendet bt_server.cpp auch waehrend eines Laufs
        // einmal je Sekunde einen Herzschlag. Vorher meldete er dann nur
        // Aenderungen, und eine Bewegung von bis zu 30 s zwang hier 40 s ab.
        [Tooltip("Same while a tree runs. The server sends a heartbeat every second.")]
        public float RunningTimeoutSeconds = 5f;

        // Der Server abonniert jetzt alle Signale des Baums schon beim Laden.
        // Einen Wert, der vor dem Abonnement gesendet wurde, bekommt er aber
        // trotzdem nicht: Die Unity-Bruecke (ros_tcp_endpoint 0.7.0) verlegt
        // immer fluechtig (volatile), und ein nachtraeglich zustellendes
        // Abonnement waere damit gar nicht vertraeglich. Deshalb bleibt die
        // Wiederholung als Rueckfall: Spaetestens nach dieser Zeit stimmt der
        // Wert drueben.
        [Tooltip("All known signals are published again at this interval.")]
        public float SignalRepeatSeconds = 1f;
        private float _letzteWiederholung;

        [Tooltip("Joint state of the robot the tree drives, for showing it in the scene.")]
        public string JointStateTopic = "/joint_states";

        private readonly Dictionary<string, float> _gelenke = new Dictionary<string, float>();

        /// <summary>Siehe <see cref="IBtJointStateSource"/>.</summary>
        public float JointStateTime { get; private set; } = float.NegativeInfinity;

        public bool TryGetJoint(string name, out float radians)
            => _gelenke.TryGetValue(name, out radians);

        private void OnJointState(JointStateMsg msg)
        {
            if (msg.name == null || msg.position == null) return;
            int n = Math.Min(msg.name.Length, msg.position.Length);
            for (int i = 0; i < n; i++)
                if (!string.IsNullOrEmpty(msg.name[i])) _gelenke[msg.name[i]] = (float)msg.position[i];
            JointStateTime = Time.realtimeSinceStartup;
        }

        public string Name => "in ROS (BehaviorTree.CPP)";
        public bool IsAvailable => _connected;
        public BtStatus Status { get; } = new BtStatus { State = BtRunState.NoBackend };

        private ROSConnection _ros;

        /// <summary>Topic im Namensraum dieser Bruecke.</summary>
        private string T(string topic) => RosEndpoint.Topic(Namespace, topic);
        private bool _connected;
        private float _lastStatus = -999f;

        private RosArmService _dienst;
        private bool _eigeneAbos;

        private void Awake()
        {
            BtBackends.Register(this);
        }

        // Ohne das blieb nach dem Zerstoeren ein toter Eintrag in der Liste,
        // und Preferred haette ihn weiter gefragt.
        private void OnDestroy()
        {
            BtBackends.Unregister(this);
            ResourceArbiter.ReleaseAll(this);
        }

        private void OnEnable()
        {
            try
            {
                _ros = RosEndpoint.Resolve(Connection);
                Dienst.Announce<StringMsg>(TreeTopic);
                Dienst.Announce<StringMsg>(CommandTopic);

                // Status und Gelenke ueber den Dienst der Verbindung: ein
                // Abonnement fuer alle, und Abmelden hier nimmt dem Stand
                // "ROS interface" nichts. Bis zum 26.11. abonnierte diese
                // Bruecke den Status bei jedem Einschalten neu.
                if (StatusTopic == RosArmService.BtStatusTopic) Dienst.BtStatusReceived += OnStatusJson;
                if (JointStateTopic == RosArmService.JointStatesTopic) Dienst.JointStateReceived += OnJointState;

                // Abweichende Themen: selbst, einmal im Leben, nie abgemeldet.
                if (!_eigeneAbos)
                {
                    _eigeneAbos = true;
                    if (StatusTopic != RosArmService.BtStatusTopic)
                        _ros.Subscribe<StringMsg>(T(StatusTopic), m => { if (isActiveAndEnabled) OnStatusJson(m.data); });
                    if (JointStateTopic != RosArmService.JointStatesTopic)
                        _ros.Subscribe<JointStateMsg>(T(JointStateTopic), m => { if (isActiveAndEnabled) OnJointState(m); });
                }
                BtSignals.Changed += OnSignalChanged;
            }
            catch (Exception e)
            {
                // Ohne ROS-Verbindung bleibt dieser Ausfuehrer einfach
                // unbenutzbar; die Oberflaeche nimmt dann den lokalen.
                Debug.LogWarning("[RosBtBackend] No ROS connection: " + e.Message, this);
                Status.State = BtRunState.NoBackend;
                Status.Message = e.Message;
            }
        }

        private void OnDisable()
        {
            BtSignals.Changed -= OnSignalChanged;
            if (_dienst != null)
            {
                _dienst.BtStatusReceived -= OnStatusJson;
                _dienst.JointStateReceived -= OnJointState;
            }
        }

        // --- Gewollter Zustand -------------------------------------------
        //
        // Der Arm kann gerade jemand anderem gehoeren, oder die Uebergabe
        // laeuft noch. Statt dann Befehle zu verlieren, merkt sich die
        // Bruecke, was sein soll (Baum, Takt, laufen oder nicht), und sendet
        // es, sobald ihr Auftraggeber den Arm hat: beim ersten Mal, und jedes
        // Mal, wenn er ihn zurueckbekommt (etwa nachdem der Stand "ROS
        // interface" ihn benutzt hatte; die Uebergabe hat den Baum dort
        // angehalten).

        private string _sollXml;
        private float _sollTakt;
        private bool _sollLaufen;
        private bool _warBereit;

        /// <summary>Ob der Baum laufen soll, sobald die Bruecke senden darf.</summary>
        public bool WantsRunning => _sollLaufen;

        public void Load(BtTree tree)
        {
            if (tree == null || _ros == null) return;
            Beanspruchen();
            Status.Nodes.Clear();
            Status.LastResults.Clear();
            // Ohne TreeNodesModel: So geht der Baum seit dem Selbsttest an
            // den Server, und das Modell ist nur fuer Groot2.
            _sollXml = tree.ToXml(false);
            _sollLaufen = false;
            if (Ready)
            {
                _warBereit = true;
                BaumSenden();
            }
            else
            {
                Status.Message = Wartetext();
            }
        }

        /// <summary>Wie oft der Baum hinausging, beim Laden und beim Nachsenden. Fuer Tests.</summary>
        public int TreesSent { get; private set; }

        // Ob bt_server seit dem letzten Senden einen Zustand ausser no_tree
        // gemeldet hat. Meldet er danach no_tree, hat er den Baum verloren
        // (bt_server neu gestartet), und die Bruecke schickt ihn nach.
        private bool _baumBestaetigt;

        private void BaumSenden()
        {
            if (_sollXml == null) return;
            TreesSent++;
            _baumBestaetigt = false;
            if (Dienst.Send(Besitzer, TreeTopic, new StringMsg(_sollXml)))
                Status.Message = "Flow sent.";
            else
                Status.Message = Dienst.LastRejection;
        }

        private string Wartetext()
        {
            string b = BusyText;
            return b.Length > 0 ? b : "Waiting for the ROS arm.";
        }

        public void Start() { _sollLaufen = true; Command("start"); }
        public void Stop() { _sollLaufen = false; Command("stop"); }

        // Nicht Teil von IBtBackend. Die Schau ruft diese drei ueber ihren
        // Namen auf, weil ihre Assembly diese hier nicht kennen darf.

        /// <summary>Genau ein Tick, danach steht der Baum (bt_command "tick").</summary>
        public void Tick() { _sollLaufen = false; Command("tick"); }

        /// <summary>Takt anhalten, Baum bleibt stehen, wo er ist ("pause").
        /// Anders als <see cref="Stop"/> wird nichts zurueckgesetzt.</summary>
        public void Pause() { _sollLaufen = false; Command("pause"); }

        /// <summary>Takt des Servers in Hertz ("tick_rate").</summary>
        public void SetTickRate(float hz)
        {
            if (!(hz > 0f)) return;
            _sollTakt = hz;
            Command(TaktBefehl(hz));
        }

        private static string TaktBefehl(float hz)
            => "tick_rate " + hz.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private bool Command(string befehl)
        {
            if (_ros == null) return false;
            // Anhalten nimmt niemandem den Arm weg; alles andere faehrt ihn.
            if (befehl != "stop" && befehl != "pause") Beanspruchen();
            // Ohne Arm gilt der Befehl als gewollt und geht beim naechsten
            // Bereitwerden hinaus (Nachsenden).
            if (!Ready) return false;
            return Dienst.Send(Besitzer, CommandTopic, new StringMsg(befehl));
        }

        /// <summary>Baum, Takt und Lauf hinterherschicken, nachdem der Arm (wieder) da ist.</summary>
        private void Nachsenden()
        {
            if (_sollXml == null) return;
            BaumSenden();
            if (_sollTakt > 0f) Dienst.Send(Besitzer, CommandTopic, new StringMsg(TaktBefehl(_sollTakt)));
            if (_sollLaufen) Dienst.Send(Besitzer, CommandTopic, new StringMsg("start"));
        }

        public void Update()
        {
            bool bereit = _ros != null && Ready;
            if (bereit && !_warBereit) Nachsenden();
            else if (!bereit && _sollXml != null) Status.Message = Wartetext();
            _warBereit = bereit;

            // Der Server meldet sich auch im Leerlauf. Bleibt das aus, ist
            // er weg — und das soll die Oberflaeche sagen, nicht verschweigen.
            float grenze = Status.State == BtRunState.Running ? RunningTimeoutSeconds : TimeoutSeconds;
            if (_connected && Time.time - _lastStatus > grenze)
            {
                _connected = false;
                Status.State = BtRunState.NoBackend;
                Status.Message = "The server no longer responds.";
            }

            if (_connected && _ros != null && Time.time - _letzteWiederholung > SignalRepeatSeconds)
            {
                _letzteWiederholung = Time.time;
                foreach (KeyValuePair<string, bool> s in BtSignals.All)
                    OnSignalChanged(s.Key, s.Value);
            }
        }

        private void OnSignalChanged(string name, bool wert)
        {
            if (_ros == null || string.IsNullOrEmpty(name)) return;
            // Signale ohne Besitzpruefung: Sensorwerte, keine Fahrbefehle.
            Dienst.SendSignal(name, wert, SignalPrefix);
        }

        private void OnStatusJson(string json)
        {
            _lastStatus = Time.time;
            _connected = true;
            try
            {
                Meldung m = JsonUtility.FromJson<Meldung>(json);
                if (m == null) return;

                if (m.state != "no_tree")
                {
                    _baumBestaetigt = true;
                }
                else if (_baumBestaetigt && _sollXml != null && Ready)
                {
                    // Der Server kennt den Baum nicht mehr, obwohl er ihn hatte.
                    Debug.Log("[RosBtBackend] bt_server reports no_tree after it had the tree; "
                              + "sending it again.", this);
                    Nachsenden();
                }

                Status.Tick = m.tick;
                Status.State = m.state switch
                {
                    "running" => BtRunState.Running,
                    "success" => BtRunState.Success,
                    "failure" => BtRunState.Failure,
                    "idle" => BtRunState.Idle,
                    "no_tree" => BtRunState.NoTree,
                    _ => BtRunState.Error
                };

                Status.Nodes.Clear();
                if (m.nodes == null) return;
                foreach (Knoten k in m.nodes)
                {
                    if (string.IsNullOrEmpty(k.name)) continue;
                    BtNodeStatus s = k.status switch
                    {
                        "RUNNING" => BtNodeStatus.Running,
                        "SUCCESS" => BtNodeStatus.Success,
                        "FAILURE" => BtNodeStatus.Failure,
                        _ => BtNodeStatus.Idle
                    };
                    Status.Nodes[k.name] = s;

                    // Seit dem 13.11. traegt jeder Knoten auch sein letztes
                    // Ende im gemeldeten Tick ("result"), selbst wenn der
                    // Server ihn im selben Tick schon wieder auf Idle gesetzt
                    // hat. Aeltere Server senden das Feld nicht; dann gilt
                    // wie vorher nur, was als Zustand ankam.
                    if (k.result == "SUCCESS")
                        Status.LastResults[k.name] = BtNodeStatus.Success;
                    else if (k.result == "FAILURE")
                        Status.LastResults[k.name] = BtNodeStatus.Failure;
                    else if (s == BtNodeStatus.Success || s == BtNodeStatus.Failure)
                        Status.LastResults[k.name] = s;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[RosBtBackend] Status not readable: " + e.Message, this);
            }
        }

        // Muss zu dem JSON passen, das bt_server.cpp schreibt.
        [Serializable]
        private class Meldung
        {
            public string state;
            public long tick;
            public bool paused;          // seit 13.11.: nach "pause" oder "tick"
            public long motion_halts;    // seit 13.11.: angehaltene Bewegungen
            public Knoten[] nodes;
        }

        [Serializable]
        private class Knoten
        {
            public int uid;
            public string name;
            public string type;
            public string status;
            public string result;        // seit 13.11.: SUCCESS/FAILURE in diesem Tick, sonst leer
        }
    }
}
