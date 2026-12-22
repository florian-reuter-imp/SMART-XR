using System;
using RosMessageTypes.Sensor;
using RosMessageTypes.Std;
using RosMessageTypes.Trajectory;
using SmartXR.Blocks;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;

namespace SmartXR.Ros
{
    /// <summary>
    /// Der ROS-Arm hinter einer Verbindung und einem Namensraum, als ein
    /// Dienst fuer alle, die ihn zeigen oder fahren wollen.
    ///
    /// WARUM EIN DIENST
    /// ----------------
    /// Bis zum 26.11. abonnierte jede Komponente selbst: der Empfaenger des
    /// Standes "ROS interface", die Bruecke der Verhaltensbaeume, die
    /// Quittung. Zwei Folgen: <c>ROSConnection.Unsubscribe</c> nimmt einem
    /// Thema <b>alle</b> Zuhoerer, also haette das Abmelden des einen den
    /// anderen taub gemacht; und jede Komponente, die sich beim Wecken neu
    /// anmeldete, haengte einen weiteren Rueckruf an. Hier gibt es je Thema
    /// genau ein Abonnement, nie ein Abmelden, und verteilt wird ueber eigene
    /// Ereignisse, von denen man sich gefahrlos abmelden kann.
    ///
    /// EMPFANGEN DARF JEDER
    /// --------------------
    /// Der Arm ist fuer alle sichtbar; gefahren wird er nur von einem
    /// (siehe Senden).
    ///
    /// SELBST ANGELEGT
    /// ---------------
    /// <see cref="For"/> findet den Dienst am Objekt der Verbindung oder legt
    /// ihn dort an, einen je Namensraum.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class RosArmService : MonoBehaviour, IResourceHandover
    {
        public const string JointStatesTopic = "/joint_states";
        public const string MotionDoneTopic = "/smartxr/motion_done";
        public const string PlannedTrajectoryTopic = "/unity_planned_trajectory";
        public const string BtStatusTopic = "/smartxr/bt_status";

        public const string WaypointsTopic = "/unity_waypoints";
        public const string StartPlanningTopic = "/unity_start_planning";
        public const string ExecuteTopic = "/unity_execute_trajectory";
        public const string JointGoalTopic = "/unity_joint_goal";
        public const string BtTreeTopic = "/smartxr/bt_tree";
        public const string BtCommandTopic = "/smartxr/bt_command";
        public const string CancelMotionTopic = "/smartxr/cancel_motion";
        public const string SignalPrefix = "/smartxr/signal/";

        /// <summary>Die Verbindung; null bei einem Dienst mit Ersatzverbindung (Tests).</summary>
        public ROSConnection Connection { get; private set; }

        /// <summary>"" oder "/name".</summary>
        public string Namespace { get; private set; } = "";

        /// <summary>Adresse der Verbindung, z. B. "127.0.0.1:10000".</summary>
        public string Endpoint { get; private set; } = "";

        /// <summary>Der Schluessel des Arms beim Vermittler.</summary>
        public ResourceKey Key { get; private set; }

        public IRosLink Link { get; private set; }

        /// <summary>Uhr fuer alle Zeitstempel. Fuer Tests austauschbar.</summary>
        public Func<float> Clock = () => Time.realtimeSinceStartup;

        // --- Empfangen ----------------------------------------------------

        public event Action<JointStateMsg> JointStateReceived;
        public event Action<bool> MotionDoneReceived;
        public event Action<JointTrajectoryMsg> TrajectoryReceived;
        /// <summary>Rohes JSON von bt_server.</summary>
        public event Action<string> BtStatusReceived;

        public float LastJointStateTime { get; private set; } = float.NegativeInfinity;
        public float LastMotionDoneTime { get; private set; } = float.NegativeInfinity;
        public float LastTrajectoryTime { get; private set; } = float.NegativeInfinity;
        public float LastBtStatusTime { get; private set; } = float.NegativeInfinity;

        /// <summary>Zeit der letzten Nachricht auf irgendeinem Thema dieses Dienstes.</summary>
        public float LastMessageTime { get; private set; } = float.NegativeInfinity;

        /// <summary>Wie viele Meldungen auf /smartxr/motion_done kamen, und was die letzte sagte.</summary>
        public int MotionDoneCount { get; private set; }
        public bool LastMotionDone { get; private set; }

        /// <summary>Die letzte geplante Bahn, oder null.</summary>
        public JointTrajectoryMsg LatestTrajectory { get; private set; }

        /// <summary>Zustand aus der letzten Statusmeldung von bt_server ("idle", "running", "no_tree", ...).</summary>
        public string LastBtState { get; private set; } = "";

        public string LastBtStatusJson { get; private set; } = "";

        /// <summary>Vergisst die letzte Bahn, etwa wenn der Plan verworfen wird.</summary>
        public void ClearTrajectory() => LatestTrajectory = null;

        private bool _bereit;

        /// <summary>
        /// Der Dienst fuer diese Verbindung (null: die Standardverbindung) und
        /// diesen Namensraum. Angelegt am Objekt der Verbindung, falls es ihn
        /// noch nicht gibt.
        /// </summary>
        public static RosArmService For(ROSConnection connection, string ns)
        {
            ROSConnection c = RosEndpoint.Resolve(connection);
            string n = RosEndpoint.NormalizeNamespace(ns);
            foreach (RosArmService s in c.GetComponents<RosArmService>())
                if (s._bereit && s.Namespace == n) return s;

            RosArmService neu = c.gameObject.AddComponent<RosArmService>();
            neu.Einrichten(c, RosEndpoint.Key(c), n, new ConnectionLink(c));
            return neu;
        }

        /// <summary>
        /// Ein Dienst mit einer Ersatzverbindung, an einem beliebigen Objekt.
        /// Fuer Tests und fuer Bruecken, die nicht ueber ROSConnection laufen.
        /// </summary>
        public static RosArmService Create(GameObject host, IRosLink link, string endpoint, string ns)
        {
            RosArmService neu = host.AddComponent<RosArmService>();
            neu.Einrichten(null, endpoint ?? "", RosEndpoint.NormalizeNamespace(ns), link);
            return neu;
        }

        private void Einrichten(ROSConnection c, string endpoint, string ns, IRosLink link)
        {
            Connection = c;
            Endpoint = endpoint;
            Namespace = ns;
            Link = link;
            Key = ResourceKey.RosArm(endpoint, ns);
            _bereit = true;
            ResourceArbiter.RegisterHandover(Key, this);

            // Je Thema genau ein Abonnement, fuer die Lebenszeit des Dienstes.
            link.Subscribe<JointStateMsg>(T(JointStatesTopic), EmpfangeGelenke);
            link.Subscribe<BoolMsg>(T(MotionDoneTopic), EmpfangeQuittung);
            link.Subscribe<JointTrajectoryMsg>(T(PlannedTrajectoryTopic), EmpfangeBahn);
            link.Subscribe<StringMsg>(T(BtStatusTopic), EmpfangeStatus);
        }

        /// <summary>Topic im Namensraum dieses Dienstes.</summary>
        public string T(string topic) => RosEndpoint.Topic(Namespace, topic);

        private void Nachricht()
        {
            float jetzt = Clock();
            bool warStill = _still;
            LastMessageTime = jetzt;
            if (warStill)
            {
                _still = false;
                Wiederverbunden(jetzt);
            }
        }

        // --- Wiederverbinden ------------------------------------------------
        //
        // WARUM DER DIENST DAS SELBST ERKENNEN MUSS
        // ----------------------------------------
        // Der Connector verbindet sich nach einem Abbruch von selbst neu und
        // meldet dabei alle Themen wieder an (RosTopicState,
        // OnConnectionEstablished). Was er nicht tut: den Zustand auf der
        // ROS-Seite wiederherstellen. Nach einem Neustart des Containers kennt
        // bt_server keinen Baum mehr, der Planer keine Wegpunkte. Ein Ereignis
        // "verbunden" gibt es nicht, und HasConnectionError ist statisch, gilt
        // also fuer alle Verbindungen zugleich.
        //
        // Deshalb zaehlt hier die eigene Verbindung: Kommt laenger als
        // SilentSeconds nichts (joint_states kommt laufend, bt_status jede
        // Sekunde), gilt sie als weg. Die erste Nachricht danach ist ein
        // Wiederverbinden: Ereignis Reconnected, und bis frischer Status und
        // frische Gelenkwerte da sind, ist niemand "bereit" (IsReady) und
        // niemand darf senden. Der Besitzer schickt seinen Zustand danach neu.

        /// <summary>Nach dieser Stille gilt die Verbindung als weg.</summary>
        public float SilentSeconds = 2f;

        /// <summary>Wie lange nach dem Wiederverbinden hoechstens auf frischen Zustand gewartet wird.</summary>
        public float ReacquireTimeoutSeconds = 3f;

        /// <summary>Die Verbindung war weg und ist wieder da. Der Besitzer schickt seinen Zustand neu.</summary>
        public event Action Reconnected;

        /// <summary>Seit SilentSeconds kam nichts mehr.</summary>
        public bool Silent => _still;

        /// <summary>Nach dem Wiederverbinden, solange frischer Status und frische Gelenkwerte fehlen.</summary>
        public bool Reacquiring => _wiederSeit > float.NegativeInfinity;

        /// <summary>Wie oft wiederverbunden wurde.</summary>
        public int ReconnectCount { get; private set; }

        private bool _still;
        private float _wiederSeit = float.NegativeInfinity;

        /// <summary>
        /// Haelt der Besitzer den Arm, ist die Uebergabe durch und die
        /// Verbindung nicht still oder gerade wieder da? Erst dann zeigt ein
        /// Baustein "bereit".
        /// </summary>
        public bool IsReady(IResourceOwner owner)
            => owner != null && ResourceArbiter.Holds(owner, Key) && !_still && !Reacquiring;

        private void Wiederverbunden(float jetzt)
        {
            ReconnectCount++;
            _wiederSeit = jetzt;
            Debug.Log($"[RosArmService] {Endpoint}{Namespace}: connection back after silence; "
                      + "waiting for fresh state before anyone may send.", this);
            if (Reconnected == null) return;
            foreach (Delegate d in Reconnected.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private void EmpfangeGelenke(JointStateMsg msg)
        {
            Nachricht();
            LastJointStateTime = LastMessageTime;
            Verteilen(JointStateReceived, msg);
            Poll();
        }

        private void EmpfangeQuittung(BoolMsg msg)
        {
            Nachricht();
            LastMotionDoneTime = LastMessageTime;
            LastMotionDone = msg.data;
            MotionDoneCount++;
            // Nur Fehlschlaege ins Log: Jede Bewegung des Verhaltensbaums
            // meldet sich hier, und eine Zeile je Erfolg fuellte das Log.
            if (!msg.data)
                Debug.LogWarning($"[RosArmService] {T(MotionDoneTopic)}: false (planning or execution failed).");
            Verteilen(MotionDoneReceived, msg.data);
        }

        private void EmpfangeBahn(JointTrajectoryMsg msg)
        {
            Nachricht();
            LastTrajectoryTime = LastMessageTime;
            LatestTrajectory = msg;
            Verteilen(TrajectoryReceived, msg);
        }

        [Serializable]
        private class Kopf
        {
            public string state;
        }

        private void EmpfangeStatus(StringMsg msg)
        {
            Nachricht();
            LastBtStatusTime = LastMessageTime;
            LastBtStatusJson = msg.data ?? "";
            try
            {
                Kopf k = JsonUtility.FromJson<Kopf>(LastBtStatusJson);
                LastBtState = k?.state ?? "";
            }
            catch (Exception)
            {
                LastBtState = "";
            }
            Verteilen(BtStatusReceived, LastBtStatusJson);
            Poll();
        }

        // --- Senden --------------------------------------------------------
        //
        // NUR DER BESITZER FAEHRT
        // -----------------------
        // Bis zum 26.11. sendete jeder, der eine Verbindung hatte: Der Stand
        // "ROS interface" plante, waehrend der Baum von Stand 14 im Container
        // weiterlief und dieselben Themen benutzte (bt_server.cpp, um Zeile
        // 622). Eine Bahn des einen konnte der andere ausfuehren oder
        // quittieren. Jetzt traegt jeder Sendeaufruf seinen Besitzer, und
        // gesendet wird nur, wenn er den Anspruch auf den Arm haelt
        // (ResourceArbiter, Schluessel Key).
        //
        // Ohne Besitzer (null) sendet nur, wer in einer Szene ohne Ansprueche
        // arbeitet: Solange irgendjemand den Arm haelt oder er uebergeben
        // wird, wird ein Aufruf ohne Besitzer verworfen. So laufen die
        // einfachen Komponenten des Moduls in einer eigenen Szene wie
        // vorher, und in der Schau koennen sie keinem Stand dazwischenfahren.

        /// <summary>Warum zuletzt etwas nicht gesendet wurde, oder leer.</summary>
        public string LastRejection { get; private set; } = "";

        /// <summary>Ein Sendeaufruf wurde verworfen, mit dem Grund.</summary>
        public event Action<string> Rejected;

        private readonly System.Collections.Generic.HashSet<string> _publisher =
            new System.Collections.Generic.HashSet<string>();
        private float _letzteWarnung = float.NegativeInfinity;

        /// <summary>Darf dieser Besitzer jetzt senden?</summary>
        public bool MaySend(IResourceOwner owner)
        {
            if (_still || Reacquiring) return false;
            if (owner != null) return ResourceArbiter.Holds(owner, Key);
            return ResourceArbiter.OwnerOf(Key) == null && !ResourceArbiter.IsHandingOver(Key);
        }

        /// <summary>
        /// Wer den Arm gerade hat, fuer die Tafel: "in use by X", oder
        /// leer, wenn <paramref name="owner"/> ihn haelt oder er frei ist.
        /// </summary>
        public string BusyText(IResourceOwner owner)
        {
            if (_still) return "Connection to ROS lost; waiting for it to come back.";
            if (Reacquiring) return "Connection to ROS is back; waiting for fresh state.";
            if (owner != null && ResourceArbiter.Holds(owner, Key)) return "";
            IResourceOwner wer = ResourceArbiter.OwnerOf(Key);
            if (wer != null && wer != owner) return "ROS arm in use by " + wer.DisplayName + ".";
            if (ResourceArbiter.IsHandingOver(Key))
            {
                IResourceOwner neu = ResourceArbiter.Incoming(Key);
                return neu != null && neu == owner
                    ? "Taking over the ROS arm: waiting for fresh state from ROS."
                    : "The ROS arm is being handed over.";
            }
            return "";
        }

        /// <summary>
        /// Sendet eine Nachricht auf ein Thema (ohne Namensraum angegeben),
        /// wenn <paramref name="owner"/> den Arm haelt. false: verworfen,
        /// der Grund steht in <see cref="LastRejection"/>.
        /// </summary>
        public bool Send<TMsg>(IResourceOwner owner, string topic, TMsg msg) where TMsg : Unity.Robotics.ROSTCPConnector.MessageGeneration.Message
        {
            if (!MaySend(owner))
            {
                string grund = BusyText(owner);
                if (grund.Length == 0) grund = "The ROS arm is not claimed by " + (owner?.DisplayName ?? "this sender") + ".";
                LastRejection = grund;
                float jetzt = Clock();
                if (jetzt - _letzteWarnung > 2f)
                {
                    _letzteWarnung = jetzt;
                    Debug.LogWarning($"[RosArmService] Not sent on {T(topic)}: {grund}", this);
                }
                Rejected?.Invoke(grund);
                return false;
            }
            SendRaw(topic, msg);
            return true;
        }

        /// <summary>
        /// Meldet einen Publisher schon vor dem ersten Senden an, damit der
        /// Endpunkt ihn kennt, bevor die erste Nachricht kommt.
        /// </summary>
        public void Announce<TMsg>(string topic) where TMsg : Unity.Robotics.ROSTCPConnector.MessageGeneration.Message
        {
            string t = T(topic);
            if (_publisher.Add(t)) Link.RegisterPublisher<TMsg>(t);
        }

        /// <summary>Sendet ohne Pruefung. Nur fuer den Dienst selbst und fuer Signale.</summary>
        private void SendRaw<TMsg>(string topic, TMsg msg) where TMsg : Unity.Robotics.ROSTCPConnector.MessageGeneration.Message
        {
            string t = T(topic);
            if (_publisher.Add(t)) Link.RegisterPublisher<TMsg>(t);
            Link.Publish(t, msg);
        }

        public bool SendWaypoints(IResourceOwner owner, RosMessageTypes.Geometry.PoseArrayMsg msg)
            => Send(owner, WaypointsTopic, msg);

        public bool SendStartPlanning(IResourceOwner owner) => Send(owner, StartPlanningTopic, new BoolMsg(true));

        public bool SendExecute(IResourceOwner owner) => Send(owner, ExecuteTopic, new BoolMsg(true));

        public bool SendJointGoal(IResourceOwner owner, JointStateMsg msg) => Send(owner, JointGoalTopic, msg);

        public bool SendBtTree(IResourceOwner owner, string xml) => Send(owner, BtTreeTopic, new StringMsg(xml));

        public bool SendBtCommand(IResourceOwner owner, string command) => Send(owner, BtCommandTopic, new StringMsg(command));

        public bool SendCancelMotion(IResourceOwner owner) => Send(owner, CancelMotionTopic, new BoolMsg(true));

        /// <summary>
        /// Ein Signal fuer den Baum (<c>/smartxr/signal/&lt;name&gt;</c>). Ohne
        /// Besitzpruefung: Signale sind Sensorwerte, keine Fahrbefehle, und ein
        /// Baum, der nicht laeuft, liest sie nicht.
        /// </summary>
        public void SendSignal(string name, bool value, string prefix = SignalPrefix)
            => SendRaw((prefix ?? SignalPrefix) + name, new BoolMsg(value));

        // --- Uebergabe -----------------------------------------------------
        //
        // WAS BEIM BESITZERWECHSEL PASSIEREN MUSS
        // ---------------------------------------
        // Release (alter Besitzer): Ein Baum im Container faehrt sonst weiter,
        // und eine laufende Bahn auch. Also bt_command "stop" (haelt den Baum
        // an und bricht einen haengenden Bewegungsknoten ab) und
        // /smartxr/cancel_motion (bricht eine Bahn am Regler ab, auch eine,
        // die der Stand "ROS interface" von Hand ausfuehren liess). Fertig ist
        // die Freigabe, sobald bt_server danach "idle" oder "no_tree"
        // meldet. Beides geht fluechtig hinaus (ros_tcp_endpoint 0.7.0);
        // kommt nach einer Sekunde keine Quittung, wird es einmal wiederholt.
        // Laeuft kein bt_server (keine Statusmeldung in den letzten
        // drei Sekunden), ist nach dem Senden nichts abzuwarten.
        //
        // Acquire (neuer Besitzer): Der neue soll erst "bereit" zeigen, wenn
        // er weiss, wo der Arm steht. Also auf die erste Statusmeldung NACH
        // dem Wechsel warten (falls ein bt_server laeuft) und auf
        // /joint_states, die nach dem Wechsel kamen.
        //
        // Kommt nichts, erteilt der Vermittler nach TimeoutSeconds trotzdem.

        /// <summary>Hoechstdauer je Phase der Uebergabe.</summary>
        public float HandoverTimeoutSeconds = 2.5f;

        /// <summary>Ab wann ein bt_server als weg gilt.</summary>
        public const float BtServerSilentSeconds = 3f;

        float IResourceHandover.TimeoutSeconds => HandoverTimeoutSeconds;

        private Action _freigabeFertig;
        private float _freigabeSeit;
        private bool _freigabeWiederholt;

        private Action _bereitFertig;
        private float _bereitSeit;

        /// <summary>Ob ein bt_server in den letzten Sekunden gemeldet hat.</summary>
        public bool BtServerAlive => Clock() - LastBtStatusTime < BtServerSilentSeconds;

        /// <summary>Laeuft gerade eine Uebergabe dieses Arms?</summary>
        public bool HandingOver => _freigabeFertig != null || _bereitFertig != null;

        public void Release(IResourceOwner from, Action done)
        {
            AnhaltenSenden();
            _freigabeSeit = Clock();
            _freigabeWiederholt = false;
            if (!BtServerAlive)
            {
                done();
                return;
            }
            _freigabeFertig = done;
        }

        public void Acquire(IResourceOwner to, Action ready)
        {
            _bereitSeit = Clock();
            _bereitFertig = ready;
            Poll();
        }

        private void AnhaltenSenden()
        {
            SendRaw(BtCommandTopic, new StringMsg("stop"));
            SendRaw(CancelMotionTopic, new BoolMsg(true));
        }

        /// <summary>
        /// Prueft die laufende Uebergabe. Laeuft je Bild und bei jeder
        /// Nachricht; Tests rufen es selbst.
        /// </summary>
        public void Poll()
        {
            float jetzt = Clock();

            if (!_still && LastMessageTime > float.NegativeInfinity && jetzt - LastMessageTime > SilentSeconds)
            {
                _still = true;
                Debug.LogWarning($"[RosArmService] {Endpoint}{Namespace}: nothing from ROS for "
                                 + $"{SilentSeconds:F0} s; the connection counts as lost.", this);
            }

            if (Reacquiring)
            {
                bool status = !BtServerAlive || LastBtStatusTime > _wiederSeit;
                bool gelenke = LastJointStateTime > _wiederSeit;
                if ((status && gelenke) || jetzt - _wiederSeit > ReacquireTimeoutSeconds)
                    _wiederSeit = float.NegativeInfinity;
            }

            if (_freigabeFertig != null)
            {
                bool quittiert = LastBtStatusTime > _freigabeSeit
                                 && (LastBtState == "idle" || LastBtState == "no_tree");
                if (quittiert)
                {
                    Action d = _freigabeFertig;
                    _freigabeFertig = null;
                    d();
                }
                else if (!_freigabeWiederholt && jetzt - _freigabeSeit > 1f)
                {
                    _freigabeWiederholt = true;
                    AnhaltenSenden();
                }
            }

            if (_bereitFertig != null)
            {
                bool status = !BtServerAlive || LastBtStatusTime > _bereitSeit;
                bool gelenke = LastJointStateTime > _bereitSeit;
                if (status && gelenke)
                {
                    Action r = _bereitFertig;
                    _bereitFertig = null;
                    r();
                }
            }
        }

        private void Update() => Poll();

        private void OnDestroy()
        {
            if (_bereit) ResourceArbiter.UnregisterHandover(Key, this);
        }

        // Ein Zuhoerer, der wirft, darf die anderen nicht taub machen.
        private static void Verteilen<TArg>(Action<TArg> ereignis, TArg wert)
        {
            if (ereignis == null) return;
            foreach (Delegate d in ereignis.GetInvocationList())
            {
                try { ((Action<TArg>)d)(wert); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
