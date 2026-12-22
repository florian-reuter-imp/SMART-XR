using System.Collections.Generic;
using System.Linq;
using SmartXR.Blocks;
using SmartXR.Kinematics.Drives;
using SmartXR.Showcase;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace SmartXR.Ros.Showcase
{
    /// <summary>
    /// Der Stand "ROS interface" der Schau (Platz 11), als Teil des
    /// ROS-Moduls. Bis zum 02.12. lag er in <c>ShowcaseIntegration</c> und
    /// damit in Assembly-CSharp; jetzt in der optionalen Assembly
    /// <c>SmartXR.Ros.Showcase</c>, die nur mit der Schau uebersetzt
    /// wird. XRI wird ueber Reflexion angehaengt, wie in der Schau selbst. Inhalt und Ablauf sind unveraendert: drei
    /// nummerierte Schritte, motion_done, Besitz des Arms ueber
    /// <see cref="RosArmService"/>.
    ///
    /// ALS BAUSTEIN
    /// ------------
    /// Der Stand traegt wie jeder Stand einen <see cref="FeatureBlock"/>
    /// (Anmelden in der Schau): Schlaeft er, sind seine Wegpunkte nicht
    /// greifbar (Eingabefilter), und Ansprueche laufen im Namen des Standes.
    /// Den Arm beansprucht er weiter selbst beim Wecken, weil er dabei den
    /// Dienst erst aufloest (siehe D.4).
    /// </summary>
    public static class RosStation
    {
        // --- ROS -----------------------------------------------------------------

        /// <summary>
        /// Die Vorgabebahn des ROS-Standes als Gelenkstellungen des SO-101,
        /// in Bogenmass, Gelenk 1 bis 5 wie im URDF (so101_base.xacro).
        ///
        /// WARUM GELENKSTELLUNGEN UND NICHT PUNKTE
        /// ---------------------------------------
        /// Befund: *"Load default path"* ergab jedes Mal eine andere Bahn. Sie
        /// hing am Werkzeugpunkt, also daran, wo der Arm gerade stand. Nach
        /// einer Ausfuehrung lag sie woanders, und manchmal ausserhalb dessen,
        /// was der Arm erreicht.
        ///
        /// Jetzt kommen die Punkte aus der Vorwaertsrechnung der Kette, aus
        /// festen Stellungen innerhalb der Gelenkgrenzen. Daraus folgen zwei
        /// Dinge auf einmal: Die Bahn ist immer dieselbe, im Rahmen des
        /// Roboterfusses und damit auch an jedem Platz auf dem Ring. Und jeder
        /// Punkt ist erreichbar, samt Ausrichtung, denn der Arm hat ihn selbst
        /// eingenommen -- beim Fuenfachser ist das keine Selbstverstaendlichkeit.
        ///
        /// Der Empfaenger setzt die Werte aus /joint_states unveraendert auf die
        /// Gelenke (<see cref="RosArticulationStateReceiver"/>); die Zahlen hier
        /// sind also dieselben, die ROS fuer diese Stellungen meldet. Gewaehlt
        /// in der Naehe der Stellungen, die der Stand "Behavior trees" schon im
        /// Container faehrt (0.6;0.3;0.3;0.8;0), als Bogen vor dem Arm von
        /// rechts nach links.
        ///
        /// ANFANG WEIT VOM ENDE
        /// --------------------
        /// Befund: Zweimal ausgefuehrt, bewegte sich der Arm beim zweiten Mal
        /// kaum. Der Planer fuhr nur den letzten Punkt an, und dort stand der
        /// Arm nach der ersten Fahrt schon. Jetzt faehrt er durch alle Punkte
        /// (unity_planner_node.py), und Anfang und Ende des Bogens liegen 1,2
        /// rad an Achse 1 auseinander: Die zweite Fahrt geht vom Ende zurueck
        /// an den Anfang und wieder ueber den Bogen, sichtbar in jedem Fall.
        /// </summary>
        internal static readonly float[][] RosVorgabeStellungen =
        {
            new[] { -0.6f, 0.3f, 0.3f, 0.8f, 0f },
            new[] { -0.2f, 0.1f, 0.5f, 0.7f, 0f },
            new[] {  0.2f, 0.1f, 0.5f, 0.7f, 0f },
            new[] {  0.6f, 0.3f, 0.3f, 0.8f, 0f },
        };

        /// <summary>
        /// Wie lange auf die Bahn gewartet wird, bevor die Tafel es sagt. Der
        /// Planer rechnet je Wegpunkt eine IK und plant je Wegpunkt ein Stueck;
        /// bei vier Punkten sind das acht Anfragen nacheinander.
        /// </summary>
        private const float RosPlanWartezeit = 20f;

        /// <summary>
        /// Abstand zwischen dem Senden der Wegpunkte und dem Startsignal.
        ///
        /// WARUM EINE PAUSE
        /// ----------------
        /// Wegpunkte und Startsignal laufen ueber zwei verschiedene Themen. ROS
        /// sichert die Reihenfolge nur innerhalb eines Themas zu, nicht
        /// zwischen zweien. Kaeme das Startsignal zuerst an, plante der Planer
        /// zu den Punkten von vorhin, oder er meldete "no waypoints received".
        /// Eine Drittelsekunde merkt am Stand niemand.
        /// </summary>
        private const float RosStartVerzug = 0.3f;

        /// <summary>In welchem Schritt der ROS-Stand gerade steht.</summary>
        private enum RosSchritt
        {
            /// <summary>Nichts angestossen, oder das Letzte ist abgeschlossen.</summary>
            Bereit,
            /// <summary>Wegpunkte gesendet, Startsignal folgt gleich.</summary>
            StartFolgt,
            /// <summary>Wartet auf die Bahn oder auf die Meldung, dass sie scheiterte.</summary>
            Plant,
            /// <summary>Wartet auf die Quittung des Ausfuehrers.</summary>
            Faehrt,
        }

        /// <summary>
        /// Baut den Stand "ROS interface" an die Schau und gibt ihn zurueck.
        /// Gerufen aus dem Projekt (ShowcaseIntegration), damit der Stand
        /// seinen Platz im Ring behaelt.
        /// </summary>
        public static ShowcaseStation Build(FeatureShowcase schau)
        {
            ShowcaseStation stand = null;
            GameObject roboter = null;
            GameObject halter = null;
            RosArticulationStateReceiver empfaenger = null;
            ROSConnection verbindung = null;
            // EIN BESITZER FUER DEN ARM
            // ------------------------
            // Bis zum 26.11. hingen Sender und Empfaenger dieses Standes am
            // Objekt der Verbindung und sendeten, ob der Arm frei war oder
            // nicht. Jetzt laeuft alles ueber den Dienst der Verbindung
            // (RosArmService): Der Stand beansprucht den Arm beim Wecken,
            // gibt ihn beim Schlafen frei, und gesendet wird nur, solange er
            // ihn haelt.
            RosArmService dienst = null;
            // Der Stand selbst ist der Besitzer (ShowcaseStation ist ein
            // IResourceOwner); gesetzt, sobald er gebaut ist.
            IResourceOwner besitzer = null;
            Claim anspruch = null;
            GameObject anbindung = null;
            RobotController steuerung = null;
            List<Transform> wegpunkte = new List<Transform>();

            // DER ABLAUF ALS ZUSTAND
            // ----------------------
            // Befund: Ein gescheiterter Plan blieb stumm. Der Planer meldet
            // das zwar auf /smartxr/motion_done, aber niemand in Unity hoerte
            // zu, und auf der Tafel stand weiter "waiting for the trajectory".
            // Dazu kam, dass der Takt die Zeile jedes Bild neu schrieb: Was ein
            // Knopf meldete, war im naechsten Bild wieder weg.
            //
            // Jetzt merkt sich der Stand, worauf er wartet, und der Takt setzt
            // die Tafel aus drei Teilen zusammen: Verbindung, letzte Meldung,
            // naechster Schritt. Eine Meldung bleibt stehen, bis eine neue
            // kommt.
            RosSchritt schritt = RosSchritt.Bereit;
            float seit = 0f;
            int quittungenVorher = 0;
            int wiederVorher = 0;
            float bahnZeitVorher = float.NegativeInfinity;
            string meldung = "";
            bool planGueltig = false;
            bool ausGelenkziel = false;
            var geplant = new List<Pose>();

            float Jetzt() => Time.realtimeSinceStartup;

            void Melden(string text) => meldung = text;

            // Ob die Wegpunkte seit der Planung bewegt, geloescht oder ergaenzt
            // wurden. Dann gehoert der Plan zu Punkten, die es nicht mehr gibt.
            bool WegpunkteGeaendert()
            {
                if (geplant.Count != wegpunkte.Count) return true;
                for (int i = 0; i < wegpunkte.Count; i++)
                {
                    if (wegpunkte[i] == null) return true;
                    Pose jetzt = new Pose(wegpunkte[i].localPosition, wegpunkte[i].localRotation);
                    if (Bewegt(jetzt, geplant[i])) return true;
                }
                return false;
            }

            void PlanVerwerfen()
            {
                planGueltig = false;
                if (dienst != null) dienst.ClearTrajectory();
            }

            string NaechsterSchritt()
            {
                switch (schritt)
                {
                    case RosSchritt.StartFolgt:
                    case RosSchritt.Plant:
                        return $"Planning... ({Jetzt() - seit:F0} s)";
                    case RosSchritt.Faehrt:
                        return "The arm is moving. Wait for the result.";
                }
                if (planGueltig && !ausGelenkziel && WegpunkteGeaendert())
                    return "Next: waypoints changed since planning, press <b>2 Plan</b> again.";
                if (planGueltig)
                    return "Next: press <b>3 Execute</b>.";
                if (wegpunkte.Count == 0)
                    return "Next: press <b>1 Load default path</b> or <b>1 Set waypoint</b>.";
                return "Next: press <b>2 Plan</b>.";
            }

            // Wertet aus, was seit dem letzten Bild aus ROS kam.
            void Beobachten()
            {
                // Die Verbindung war weg: Was der Planer hatte, ist verloren
                // (nach einem Neustart des Containers ohnehin), und eine
                // Antwort auf einen Auftrag von vorher kommt nicht mehr.
                if (dienst != null && dienst.ReconnectCount != wiederVorher)
                {
                    wiederVorher = dienst.ReconnectCount;
                    if (planGueltig || schritt != RosSchritt.Bereit)
                    {
                        schritt = RosSchritt.Bereit;
                        PlanVerwerfen();
                        Melden("<color=#ffb86b>The connection to ROS was lost.</color> "
                               + "The plan is gone: press 2 Plan again.");
                    }
                }

                bool neueQuittung = dienst != null && dienst.MotionDoneCount != quittungenVorher;
                bool quittungOk = neueQuittung && dienst.LastMotionDone;
                if (dienst != null) quittungenVorher = dienst.MotionDoneCount;

                bool neueBahn = dienst != null
                                && dienst.LastTrajectoryTime != bahnZeitVorher
                                && dienst.LatestTrajectory != null;
                if (dienst != null) bahnZeitVorher = dienst.LastTrajectoryTime;

                switch (schritt)
                {
                    case RosSchritt.StartFolgt:
                        if (Jetzt() - seit < RosStartVerzug) return;
                        if (dienst == null || !dienst.SendStartPlanning(besitzer))
                        {
                            schritt = RosSchritt.Bereit;
                            Melden(Belegt());
                            return;
                        }
                        schritt = RosSchritt.Plant;
                        return;

                    case RosSchritt.Plant:
                        if (neueBahn)
                        {
                            schritt = RosSchritt.Bereit;
                            planGueltig = true;
                            Melden($"<color=#80e080>Plan received:</color> "
                                   + $"{dienst.LatestTrajectory.points.Length} "
                                   + "trajectory points"
                                   + (ausGelenkziel ? " to the joint goal."
                                      : $" through all {geplant.Count} waypoints, in order."));
                            return;
                        }
                        if (neueQuittung && !quittungOk)
                        {
                            schritt = RosSchritt.Bereit;
                            PlanVerwerfen();
                            Melden(ausGelenkziel
                                ? "<color=#ff8080>Planning failed</color> for the joint goal."
                                : "<color=#ff8080>Planning failed.</color> A waypoint is probably "
                                  + "out of reach for the five-axis arm (the planner log names "
                                  + "which one): move it closer and press 2 Plan again.");
                            return;
                        }
                        if (Jetzt() - seit > RosPlanWartezeit)
                        {
                            schritt = RosSchritt.Bereit;
                            PlanVerwerfen();
                            Melden($"<color=#ffb86b>No trajectory after {RosPlanWartezeit:F0} s.</color> "
                                   + "Is unity_planner running in the container? "
                                   + "Press 2 Plan again.");
                        }
                        return;

                    case RosSchritt.Faehrt:
                        if (!neueQuittung) return;
                        schritt = RosSchritt.Bereit;
                        // Eine gefahrene Bahn ist verbraucht: Sie beginnt dort,
                        // wo der Arm vorher stand. Noch einmal abgespielt,
                        // spraenge er erst an ihren Anfang zurueck.
                        PlanVerwerfen();
                        Melden(quittungOk
                            ? "<color=#80e080>Execution finished.</color> Press 2 Plan to run "
                              + "the path again from here, or move waypoints first."
                            : "<color=#ff8080>Execution failed</color> (controller rejected or "
                              + "aborted the trajectory). Plan again.");
                        return;
                }
            }

            stand = schau.NewStation("ROS interface",
                "ROS is the source of the joint state: the SO-101 here follows "
                + "/joint_states of the ROS stack live. realvirtual is not needed "
                + "for that.\n\n"
                + "<b>Three steps.</b> <b>1</b> Load default path puts four "
                + "fixed waypoints in front of the arm, always the same ones. Set "
                + "waypoint adds one more; every waypoint can be grabbed and moved "
                + "with the controller. <b>2 Plan</b> sends the waypoints to ROS "
                + "and asks MoveIt for a trajectory. <b>3 Execute</b> lets the "
                + "trajectory executor drive the arm along it. The line at the "
                + "bottom always names the next step.\n\n"
                + "<b>The arm passes every waypoint, in order.</b> The planner "
                + "computes the joint angles for each point (position only: a "
                + "five-axis arm cannot hold every orientation), each time starting "
                + "from the solution of the point before. MoveIt then plans one "
                + "segment per point, each beginning where the last one ended, and "
                + "joins them into a single trajectory. It starts where the arm "
                + "stands, so after an execution 2 and 3 run the path again from the "
                + "last point back to the first. If planning fails, a point is "
                + "probably out of reach: move it closer to the arm and press 2 "
                + "again.\n\n"
                + "<b>Out of order.</b> Execute without a plan only shows a message. "
                + "Pressing 2 again replaces the old plan. Moving, adding or "
                + "deleting a waypoint after planning makes the plan stale: plan "
                + "again. After execution the plan is used up.\n\n"
                + "<b>Extra buttons.</b> <i>Send waypoints</i> only sends the points; "
                + "nothing is planned. <i>Send joint goal</i> sends the joint values "
                + "of the model here as the goal, and MoveIt plans to them without "
                + "solving IK. Since the model mirrors ROS, that goal is where the "
                + "arm already is, so the plan barely moves; in the course scenes "
                + "the model is posed in Unity first. Its plan also needs 3 Execute.\n\n"
                + "The ROS stack runs in Docker on a PC (docs/Docker.md). Use it "
                + "from the Editor or the Windows build; the standalone headset app "
                + "cannot reach it yet.",
                takt: t =>
                {
                    Beobachten();
                    string status = RosZustand(verbindung, empfaenger);
                    // "Bereit" erst, wenn der Stand den Arm haelt, die Uebergabe
                    // durch ist und frische Gelenkwerte da sind; sonst sagt die
                    // erste Zeile, worauf er wartet.
                    if (dienst != null)
                    {
                        string belegt = dienst.BusyText(besitzer);
                        if (belegt.Length > 0)
                            status = $"<color=#ffb86b>{belegt}</color>\n" + status;
                        else if (dienst.MaySend(besitzer)
                                 && Time.realtimeSinceStartup - dienst.LastJointStateTime < 2f)
                            status = "<color=#80e080>ROS arm ready.</color>\n" + status;

                        // Hat ein anderer den Arm, darf man ihn hier uebernehmen.
                        IResourceOwner wer = ResourceArbiter.OwnerOf(dienst.Key);
                        bool fremd = wer != null && wer != besitzer;
                        stand.ShowBusy(fremd ? belegt : "",
                                       fremd ? () => anspruch = ResourceArbiter.TakeOver(besitzer, dienst.Key)
                                             : (UnityEngine.Events.UnityAction)null);
                    }
                    status += $"\n{wegpunkte.Count} waypoint(s)";
                    if (!string.IsNullOrEmpty(meldung)) status += $"\n{meldung}";
                    status += $"\n{NaechsterSchritt()}";
                    stand.Readout(status);
                },
                anschalten: () =>
                {
                    GameObject vorbild = Prefab("SO101Articulation");
                    if (vorbild == null)
                    {
                        stand.Readout("<color=#ffb86b>SO101Articulation missing.</color>  "
                                        + ShowcaseRobots.Origin
                                        + "   docs/Roboter-holen.md says where to get it.");
                        return;
                    }

                    halter = new GameObject("ROS SO-101");
                    halter.SetActive(false);
                    halter.transform.SetParent(stand.Stage, false);
                    roboter = Object.Instantiate(vorbild, halter.transform);
                    roboter.name = "SO-101 (ROS-Zustand)";
                    roboter.transform.localPosition = Vector3.zero;
                    roboter.transform.localRotation = Quaternion.identity;

                    verbindung = RosEndpoint.Resolve(null);
                    dienst = RosArmService.For(verbindung, "");

                    // Der Empfaenger haengt an einem Objekt des Standes, nicht
                    // mehr an der Verbindung, und hoert ueber den Dienst: Beim
                    // Schlafen meldet er sich dort ab, ohne anderen das Thema
                    // zu nehmen.
                    if (anbindung == null)
                    {
                        anbindung = new GameObject("ROS-Anbindung");
                        anbindung.transform.SetParent(stand.Root, false);
                        empfaenger = anbindung.AddComponent<RosArticulationStateReceiver>();
                    }
                    empfaenger.Connection = verbindung;
                    empfaenger.SetRobotRoot(roboter.transform);

                    anspruch = ResourceArbiter.Request(besitzer, dienst.Key);

                    // Was vor dem Wecken ankam, gehoert nicht zu diesem Besuch.
                    quittungenVorher = dienst.MotionDoneCount;
                    wiederVorher = dienst.ReconnectCount;
                    bahnZeitVorher = dienst.LastTrajectoryTime;
                    dienst.ClearTrajectory();
                    schritt = RosSchritt.Bereit;
                    planGueltig = false;
                    meldung = "";

                    wegpunkte.Clear();
                    halter.SetActive(true);

                    // Erst jetzt verankern und nicht oben beim Anlegen: Ein
                    // ruhender Koerper nimmt weder Lage noch Gelenkstellung an,
                    // und der Halter war bis zu dieser Zeile abgeschaltet.
                    AmPodestVerankern(roboter);

                    // WOZU HIER EIN RobotController HAENGT
                    // ------------------------------------
                    // Nicht zum Steuern: Die Gelenkwerte kommen aus ROS. Er
                    // liest nur die Kette, fuer den Knopf „Gelenkziel senden"
                    // und fuer die Vorgabebahn. Der Sender nimmt sonst
                    // <c>RobotController.Latest</c>, also den Roboter, der
                    // zuletzt irgendwo in der Schau angemeldet wurde -- im
                    // schlechten Fall den KR 10 von einem anderen Stand. Dann
                    // schickt dieser Stand die Stellung eines Roboters, der hier
                    // nicht steht.
                    //
                    // Im Gelenkmodus fasst der Controller nichts an: Sein
                    // LateUpdate kehrt sofort um, solange kein Werkzeugziel
                    // gesetzt ist. Er kommt dem ROS-Empfaenger also nicht in die
                    // Quere.
                    //
                    // ExternallyDriven, und zwar VOR dem ersten Rebuild: Befund
                    // aus dem Windows-Build vom 26.11. Der Container plante und
                    // fuhr, das Modell hier blieb stehen. Der Controller bekam
                    // automatisch einen Griff (TcpTargetGrab); einmal
                    // angefasst, stand er im Werkzeugpunkt-Modus und schrieb in
                    // jedem Bild seine IK ueber die Werte aus /joint_states.
                    steuerung = roboter.GetComponentInChildren<RobotController>();
                    if (steuerung == null) steuerung = roboter.AddComponent<RobotController>();
                    steuerung.ExternallyDriven = true;
                    steuerung.ControlMode = RobotController.Mode.Joints;
                    if (!steuerung.IsReady) steuerung.Rebuild();

                    if (empfaenger.MatchedJointCount == 0)
                        Melden("<color=#ff8080>No ROS joints recognised in the SO-101.</color>");
                },
                abschalten: () =>
                {
                    if (empfaenger != null) empfaenger.ClearRobotRoot();
                    if (anspruch != null) anspruch.Release();
                    anspruch = null;
                    foreach (Transform punkt in wegpunkte)
                        if (punkt != null) Object.Destroy(punkt.gameObject);
                    wegpunkte.Clear();
                    if (halter != null) Object.Destroy(halter);
                    halter = null;
                    roboter = null;
                    steuerung = null;
                    schritt = RosSchritt.Bereit;
                    planGueltig = false;
                });

            besitzer = stand;

            // DIE VORGABEBAHN
            // ---------------
            // Vorgabe aus der Brille: *"bitte gib dem stand eine default
            // bahn, die man auch wieder laden kann"*.
            //
            // Der Grund ist handfest: Vier Wegpunkte von Hand zu setzen und
            // dann einen nach dem anderen mit dem Controller an die richtige
            // Stelle zu ziehen, dauert in VR eine Minute. Wer nur sehen
            // will, ob Planung und Ausfuehrung laufen, braucht das nicht
            // jedes Mal. Und wer etwas vorfuehrt, braucht dieselbe Bahn
            // zweimal -- darum kommt sie aus festen Gelenkstellungen
            // (RosVorgabeStellungen) und nicht mehr vom Werkzeugpunkt.
            Transform Werkzeugrahmen()
            {
                return roboter == null ? null
                    : roboter.GetComponentsInChildren<Transform>(true)
                        .FirstOrDefault(x => x.name == "tcp");
            }

            void WegpunktSetzen(Vector3 ort, Quaternion dreh)
            {
                // Ein Wegpunkt ist eine Pose, gesendet wird auch die Drehung
                // (UnityWaypointSender). Darum dasselbe Posenbild wie Griff
                // und Bahnpunkte statt einer Kugel; die Kugel bleibt als
                // Greifflaeche, gleich gross wie vorher, und traegt als
                // einziges Teil den Collider.
                var marker = new GameObject($"ROS-Wegpunkt-{wegpunkte.Count + 1}");
                marker.transform.SetParent(halter.transform, true);
                marker.transform.SetPositionAndRotation(ort, dreh);
                SmartXR.Kinematics.Visuals.PoseGlyph.Create(
                    marker.transform, SmartXR.Kinematics.Visuals.PoseGlyph.GlyphStyle.Solid, 0.04f,
                    TargetGripperShape.ApproachAxis(steuerung), grabCollider: true,
                    ballColor: new Color(1f, 0.75f, 0.3f), ballDiameter: 0.025f);

                // WARUM DER KOERPER VOR DEM GRIFF KOMMT
                // -------------------------------------
                // <c>XRGrabInteractable</c> verlangt einen Rigidbody und legt
                // sich einen an, wenn keiner da ist: mit Schwerkraft und nicht
                // kinematisch. Ein Wegpunkt faellt dann zu Boden, sobald er
                // gesetzt ist.
                //
                // Nachtraeglich umstellen hilft nicht. Der Griff merkt sich in
                // seinem Awake, wie der Koerper eingestellt war, und stellt das
                // beim Loslassen wieder her -- der Punkt faellt also erst nach
                // dem ersten Anfassen. Deshalb erst der Koerper, dann der Griff.
                Rigidbody koerper = marker.AddComponent<Rigidbody>();
                koerper.useGravity = false;
                koerper.isKinematic = true;

                // Nicht werfen: Ein kinematischer Koerper laesst sich nicht
                // werfen, und der Player meldete das bei jedem Loslassen
                // ("Cannot throw a kinematic Rigidbody").
                Griff(marker);

                // Die Materialien kommen aus VisualMaterial (PoseGlyph); das
                // fruehere Heilen des Standardmaterials entfaellt damit.
                wegpunkte.Add(marker.transform);
            }

            void WegpunkteLeeren()
            {
                foreach (Transform punkt in wegpunkte)
                    if (punkt != null) Object.Destroy(punkt.gameObject);
                wegpunkte.Clear();
            }

            // Was der Dienst sagt, wenn er nicht senden durfte.
            string Belegt()
            {
                string grund = dienst != null ? dienst.LastRejection : "";
                if (string.IsNullOrEmpty(grund)) grund = "The ROS arm is not available.";
                return $"<color=#ffb86b>{grund}</color> Nothing was sent.";
            }

            bool StandBereit()
            {
                if (roboter != null && halter != null) return true;
                Melden("<color=#ffb86b>Activate the ROS station first.</color>");
                return false;
            }

            // Ein Knopf, der etwas am Plan aendert, darf das nicht tun, waehrend
            // ROS noch an einem Auftrag arbeitet: Die Antwort kaeme sonst zu
            // einem Zustand, den es nicht mehr gibt.
            bool Beschaeftigt()
            {
                if (schritt == RosSchritt.Bereit) return false;
                Melden(schritt == RosSchritt.Faehrt
                    ? "<color=#ffb86b>The arm is still moving.</color> Wait for the result."
                    : "<color=#ffb86b>Still planning.</color> Wait for the result.");
                return true;
            }

            var nummern = stand.Stage.gameObject.AddComponent<WaypointLabels>();
            nummern.Count = () => wegpunkte.Count;
            nummern.At = i => i < wegpunkte.Count ? wegpunkte[i] : null;

            // WARUM DIE KNOEPFE NUMMERN TRAGEN
            // --------------------------------
            // Befund: Die Reihenfolge "Wegpunkte, planen, ausfuehren" stand
            // nirgends, und die Knoepfe hingen in der Reihenfolge, in der sie
            // gebaut wurden. Wer "Execute" zuerst drueckte, sah nichts und hielt
            // ROS fuer kaputt. Jetzt sind die Schritte nummeriert, stehen oben
            // und in dieser Folge, und die beiden Knoepfe fuer Fortgeschrittene
            // stehen unten mit "Extra" davor.
            stand.AddButton("1 Load default path", () =>
            {
                if (!StandBereit() || Beschaeftigt()) return;
                if (steuerung == null || !steuerung.HasChain)
                {
                    Melden("<color=#ff8080>The SO-101 chain is not readable; no default path.</color>");
                    return;
                }

                WegpunkteLeeren();
                PlanVerwerfen();

                // Vorwaerts gerechnet im Fussrahmen des Roboters, so wie er
                // gerade steht: Steht der Stand woanders, wandert die Bahn mit.
                SmartXR.Kinematics.SerialChain kette = steuerung.Chain;
                Pose fuss = steuerung.BasePose;
                foreach (float[] stellung in RosVorgabeStellungen)
                {
                    var q = new float[kette.Dof];
                    for (int i = 0; i < q.Length; i++)
                        q[i] = kette.Joints[i].Clamp(i < stellung.Length ? stellung[i] : 0f);
                    Pose p = kette.Forward(q, fuss);
                    WegpunktSetzen(p.position, p.rotation);
                }

                Melden($"Default path loaded: {wegpunkte.Count} fixed waypoints "
                       + "(an arc in front of the arm). Each can be moved with the controller.");
            });

            stand.AddButton("1 Set waypoint", () =>
            {
                if (!StandBereit() || Beschaeftigt()) return;

                Transform tcp = Werkzeugrahmen();
                if (tcp == null)
                {
                    Melden("<color=#ff8080>TCP frame missing in the SO-101 prefab.</color>");
                    return;
                }

                Transform vorgaenger = wegpunkte.Count == 0 ? tcp : wegpunkte[wegpunkte.Count - 1];
                WegpunktSetzen(vorgaenger.position + vorgaenger.forward * 0.03f,
                               vorgaenger.rotation);
                Melden($"Waypoint {wegpunkte.Count} set. Grab it with the controller "
                       + "to move it; the arm passes the points in order.");
            });

            stand.AddButton("Delete last waypoint", () =>
            {
                if (Beschaeftigt()) return;
                if (wegpunkte.Count == 0)
                {
                    Melden("No waypoint to delete.");
                    return;
                }
                int index = wegpunkte.Count - 1;
                Transform punkt = wegpunkte[index];
                wegpunkte.RemoveAt(index);
                if (punkt != null) Object.Destroy(punkt.gameObject);
                Melden($"Waypoint {index + 1} deleted.");
            });

            // WARUM DIESER KNOPF SELBST SENDET
            // --------------------------------
            // Weil „erst senden, dann planen" eine Reihenfolge ist, die der Stand
            // kennt und der Benutzer nicht. Vorher liess sich die Planung
            // anstossen, ohne dass ROS die Punkte hatte: Dann plante MoveIt zu
            // den Punkten von vorhin, oder zu gar keinen, und auf der Tafel sah
            // das aus wie eine kaputte Verbindung.
            //
            // Das Startsignal geht nicht sofort hinterher, sondern im Takt nach
            // RosStartVerzug (siehe dort).
            stand.AddButton("2 Plan (sends waypoints)", () =>
            {
                if (!StandBereit() || Beschaeftigt()) return;
                if (wegpunkte.Count == 0)
                {
                    Melden("<color=#ffb86b>No waypoints yet.</color> Press 1 first.");
                    return;
                }
                PlanVerwerfen();
                if (!dienst.SendWaypoints(besitzer, UnityWaypointSender.BuildMessage(roboter.transform, wegpunkte)))
                {
                    Melden(Belegt());
                    return;
                }

                geplant.Clear();
                foreach (Transform w in wegpunkte)
                    geplant.Add(new Pose(w.localPosition, w.localRotation));
                ausGelenkziel = false;
                schritt = RosSchritt.StartFolgt;
                seit = Jetzt();
                Melden($"{wegpunkte.Count} waypoint(s) sent, planning through all of them in order.");
            });

            stand.AddButton("3 Execute", () =>
            {
                if (!StandBereit() || Beschaeftigt()) return;
                if (!planGueltig || dienst.LatestTrajectory == null)
                {
                    Melden("<color=#ffb86b>No plan to execute.</color> Press 2 Plan first.");
                    return;
                }
                if (!ausGelenkziel && WegpunkteGeaendert())
                {
                    Melden("<color=#ffb86b>The waypoints changed after planning.</color> "
                           + "Press 2 Plan again first.");
                    return;
                }
                if (!dienst.SendExecute(besitzer))
                {
                    Melden(Belegt());
                    return;
                }
                schritt = RosSchritt.Faehrt;
                seit = Jetzt();
                Melden($"Executing {dienst.LatestTrajectory.points.Length} "
                       + "trajectory points.");
            });

            stand.AddButton("Extra: send waypoints", () =>
            {
                if (!StandBereit() || Beschaeftigt()) return;
                if (wegpunkte.Count == 0)
                {
                    Melden("<color=#ffb86b>No waypoints yet.</color> Press 1 first.");
                    return;
                }
                if (!dienst.SendWaypoints(besitzer, UnityWaypointSender.BuildMessage(roboter.transform, wegpunkte)))
                {
                    Melden(Belegt());
                    return;
                }
                Melden($"{wegpunkte.Count} waypoint(s) sent to /unity_waypoints. Nothing "
                       + "is planned until 2 Plan.");
            });

            // Die Aktionen rufen Methoden auf Komponenten, die es in der Szene
            // geben muss. Fehlt eine, sagt der Stand das -- statt still nichts
            // zu tun und den Eindruck zu hinterlassen, ROS sei kaputt.
            //
            // Der Planer plant ein Gelenkziel wie eine Bahn zu Wegpunkten und
            // schickt das Ergebnis auf dasselbe Thema; deshalb wartet der Stand
            // hier genauso, und 3 Execute gilt auch fuer diesen Plan.
            stand.AddButton("Extra: send joint goal", () =>
            {
                if (!StandBereit() || Beschaeftigt()) return;
                if (steuerung == null || !steuerung.HasChain)
                {
                    Melden("<color=#ffb86b>No readable chain on the SO-101.</color>");
                    return;
                }

                PlanVerwerfen();
                if (!dienst.SendJointGoal(besitzer, RobotJointGoalSender.BuildGoal(steuerung)))
                {
                    Melden(Belegt());
                    return;
                }
                ausGelenkziel = true;
                schritt = RosSchritt.Plant;
                seit = Jetzt();
                Melden($"Joint goal sent: {steuerung.Chain.Dof} values (the model's "
                       + $"current pose) to {dienst.T(RosArmService.JointGoalTopic)}; planning without IK.");
            });
            return stand;
        }

        private static ArticulationBody ArticulationRoot(Transform model)
        {
            foreach (ArticulationBody body in model.GetComponentsInChildren<ArticulationBody>(true))
            {
                bool hasArticulationAncestor = false;
                for (Transform parent = body.transform.parent; parent != null; parent = parent.parent)
                {
                    if (parent.GetComponent<ArticulationBody>() == null) continue;
                    hasArticulationAncestor = true;
                    break;
                }
                if (!hasArticulationAncestor) return body;
            }
            return null;
        }

        /// <summary>
        /// Zeigt den Zustand des Handshakes mit dem ROS-TCP-Endpoint.
        /// </summary>
        private static string RosZustand(ROSConnection verbindung, RosArticulationStateReceiver empfaenger)
        {
            if (verbindung == null)
                return "No ROSConnection object. Expected: 127.0.0.1:10000.";

            string adresse = $"{verbindung.RosIPAddress}:{verbindung.RosPort}";

            // WARUM DIE BRILLE ALLEIN EINEN EIGENEN SATZ BEKOMMT
            // --------------------------------------------------
            // Der Docker-Stapel laeuft auf dem PC und bindet nur an
            // 127.0.0.1. Die App auf der Quest sucht 127.0.0.1 aber auf der
            // Brille selbst und findet dort nie etwas. Freigeben ins Netz
            // (BIND=0.0.0.0) ist bewusst keine Vorgabe: Der Endpunkt hat keine
            // Anmeldung, und im eduroam waere er fuer jeden offen. Bis es einen
            // sicheren Weg gibt, sagt die Tafel das, statt endlos "retrying"
            // zu zeigen. Editor und Windows-Build verbinden sich wie gehabt.
            string ohneBrilleHinweis = Application.platform == RuntimePlatform.Android
                ? "\n<color=#ffb86b>Not yet supported in the standalone headset app.</color> "
                  + "Run the Editor or the Windows build on the PC with Docker "
                  + "(Quest via Link works)."
                : "";

            if (!verbindung.HasConnectionThread)
                return $"No connection to {adresse}. Connection attempt starting."
                       + ohneBrilleHinweis;

            if (verbindung.HasConnectionError)
                return $"No ROS connection to {adresse}; retrying." + ohneBrilleHinweis;

            if (empfaenger == null)
                return $"Connected to ROS: {adresse}, but no joint receiver active.";

            float sekunden = Time.realtimeSinceStartup - empfaenger.LastMessageTime;
            if (float.IsNegativeInfinity(empfaenger.LastMessageTime) || sekunden > 2f)
                return $"Connected to ROS: {adresse}\n"
                       + $"/joint_states: waiting for joint values ({empfaenger.MatchedJointCount} "
                       + "Unity joints mapped).";

            return $"SO-101 in sync: {empfaenger.LastMatchedJointCount}/"
                   + $"{empfaenger.MatchedJointCount} joints, "
                   + $"{sekunden:F1} s old (ROS /joint_states).";
        }

        /// <summary>
        /// Haengt einen XRGrabInteractable an, ohne XRI zu referenzieren
        /// (das Modul bleibt Stufe 1). Ohne XRI bleibt der Punkt ein Objekt.
        /// </summary>
        private static void Griff(GameObject ziel)
        {
            const string Name = "UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable";
            System.Type typ = System.Type.GetType(Name + ", Unity.XR.Interaction.Toolkit");
            if (typ == null)
                foreach (System.Reflection.Assembly a in System.AppDomain.CurrentDomain.GetAssemblies())
                    if ((typ = a.GetType(Name, false)) != null) break;
            if (typ == null) return;
            Component g = ziel.AddComponent(typ);
            System.Reflection.PropertyInfo werfen = typ.GetProperty("throwOnDetach");
            if (werfen != null && werfen.CanWrite) werfen.SetValue(g, false);
        }

        // --- Aus ShowcaseIntegration mitgenommen ---------------------------

        /// <summary>Das Prefab eines Roboters: beigelegt, sonst im Editor gesucht.</summary>
        private static GameObject Prefab(string name)
        {
            GameObject beigelegt = ShowcaseRobots.Template(name);
            if (beigelegt != null) return beigelegt;
#if UNITY_EDITOR
            foreach (string guid in AssetDatabase.FindAssets($"\"{name}\" t:Prefab"))
            {
                string pfad = AssetDatabase.GUIDToAssetPath(guid);
                if (pfad.EndsWith($"/{name}.prefab"))
                    return AssetDatabase.LoadAssetAtPath<GameObject>(pfad);
            }
#endif
            return null;
        }

        /// <summary>Stellt ein Modell so auf das Podest, dass es dort bleibt (ShowcaseRobots.Anchor).</summary>
        private static string AmPodestVerankern(GameObject modell)
        {
            string bericht = ShowcaseRobots.Anchor(modell);
            Debug.Log($"[Showcase] '{modell.name}' anchored: {bericht}");
            return bericht;
        }

        /// <summary>Pose bewegt? Schwellen 0,1 mm und 0,05 Grad.</summary>
        private static bool Bewegt(Pose jetzt, Pose vorher)
            => (jetzt.position - vorher.position).sqrMagnitude > 1e-8f
               || Quaternion.Angle(jetzt.rotation, vorher.rotation) > 0.05f;
    }
}
