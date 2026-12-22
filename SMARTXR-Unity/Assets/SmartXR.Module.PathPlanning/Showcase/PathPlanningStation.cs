using System.Linq;
using System.Collections.Generic;
using SmartXR.Blocks;
using SmartXR.Kinematics.Drives;
using SmartXR.Showcase;
using SmartXR.Interaction;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace SmartXR.PathPlanning.Showcase
{
    /// <summary>
    /// Der Stand "Path planning" der Schau (Platz 10), als Teil des Moduls
    /// Bahnplanung. Bis zum 02.12. lag er in <c>ShowcaseIntegration</c> und
    /// damit in Assembly-CSharp; jetzt in der optionalen Assembly
    /// <c>SmartXR.PathPlanning.Showcase</c>, die nur mit der Schau
    /// uebersetzt wird. Inhalt und Ablauf sind unveraendert.
    ///
    /// Der Roboter des Standes wird ueber <c>BlockRobot</c> (xrcontrols) dem
    /// Baustein des Standes zugewiesen: Joystick und Bedienfelder steuern ihn,
    /// solange der Stand aktiv ist, statt den zuletzt angemeldeten Roboter
    /// (<c>RobotController.Latest</c>) zu nehmen.
    /// </summary>
    public static class PathPlanningStation
    {
        // --- Bahnplanung ---------------------------------------------------------

        /// <summary>
        /// Der Ablauf, so wie er in einer Lehrszene laeuft: Punkt setzen,
        /// greifen und verschieben, Art der Bewegung waehlen, Bahn starten.
        ///
        /// Benutzt wird der <b>echte</b> Spawner aus dem Projekt und nicht eine
        /// Nachbildung. Sonst pruefte dieser Stand den Nachbau statt des
        /// Ablaufs, den der Kurs tatsaechlich zeigt -- und genau das soll er
        /// nicht.
        /// </summary>
        /// <summary>
        /// Baut den Stand "Path planning" an die Schau und gibt ihn zurueck.
        /// Gerufen aus dem Projekt (ShowcaseIntegration), damit der Stand
        /// seinen Platz im Ring behaelt.
        /// </summary>
        public static ShowcaseStation Build(FeatureShowcase schau)
        {
            ShowcaseStation stand = null;
            GameObject roboter = null;
            GameObject manager = null;
            IkPath bahn = null;
            RuntimeIKTargetPrefabSpawner spawner = null;

            // Die gesetzten Zielpunkte ueberleben das Verlassen des Standes.
            // Siehe Merkpunkt: Die Punkte selbst koennen es nicht, weil sie
            // Kinder des Roboters sind.
            var gemerkt = new List<Merkpunkt>();

            // AUSWAHL, ZUSTAND AUF DEN KNOEPFEN, KREUZE AN DEN PUNKTEN
            // --------------------------------------------------------
            // Befund vom 13.11.: Die Bewegungsart liess sich nur am letzten
            // Punkt setzen, Start und Stopp waren zwei Knoepfe, und "Loop"
            // zeigte nicht, ob es an ist. Jetzt gibt es einen gewaehlten
            // Punkt (gelb), und jeder Umschalter traegt seinen Zustand.
            int gewaehlt = -1;          // -1 heisst: der zuletzt gesetzte
            Button artKnopf = null, startKnopf = null, loopKnopf = null;
            Button neuKnopf = null, zurueckKnopf = null, wegKnopf = null, zweigKnopf = null;
            PathBranchPlanner planer = null;
            SmartXR.Kinematics.Labels.FrameDrawer kreuze = null;
            int kreuzeGezeigt = 0;
            float meldungBis = 0f;

            // Anfahrachse im Rahmen des Werkzeugpunkts, beim Anschalten aus dem Modell gelesen
            Vector3 anfahrt = TargetGripperShape.DefaultApproach;

            // DER WERKZEUGGRIFF IST DAS SETZWERKZEUG
            // --------------------------------------
            // Befund aus dem Windows-Player am 23.11.: *"Der KR 10 hat noch
            // den Rahmen, der ihn in den IK-Ziehmodus zwingt; danach startet
            // die Bahn nicht. Dieses Werkzeug mit den Bahnpunkten
            // zusammenlegen: mit dem TCP-Werkzeug platzieren, und 'Add point'
            // setzt dort den Punkt. Wenn irgendetwas gezogen wird, folgt der
            // Roboter live als Vorschau. Bei Play wird der Rahmen inaktiv."*
            //
            // Der Rahmen ist der Griff aus xrcontrols (TcpTargetGrab), den
            // jeder RobotController bekommt. Er schaltete den Controller in
            // den Werkzeugpunkt-Modus, und der setzt in jedem LateUpdate die
            // Gelenke auf sein Ziel, also gegen die Bahn. Darum hier:
            //
            // 1. Der Griff schaltet nicht um (switchToTcpModeOnGrab aus). Dem
            //    Griff und jedem gezogenen Bahnpunkt folgt der Stand selbst
            //    (Mitfuehren), mit derselben Zweiglogik wie die Bahn: der
            //    Zweig, in dem der Arm gerade steht, sonst der naechste.
            // 2. "Add point" setzt den Punkt auf die Pose des Griffs und haelt
            //    den Zweig des Griffs als gewaehlt fest.
            // 3. Waehrend die Bahn faehrt, ist der Griff weg; danach kommt er
            //    am Werkzeugpunkt wieder. IkPath schaltet den Controller beim
            //    Start ohnehin in den Gelenkmodus (siehe dort).
            RobotController steuerung = null;
            SmartXR.Interaction.TcpTargetGrab griff = null;
            IkSolver vorschauLoeser = null;

            // DER FLANSCH ALS GEIST
            // ---------------------
            // Befund aus der Brille vom 24.11.: *"der flansch ebenso [ein
            // frame], damit man sieht, dass dieser auch die rotation
            // matcht"*. Derselbe Koerper wie der Griff, blass, und er folgt in
            // jedem Bild dem Werkzeugpunkt des Modells. Erreicht der Arm den
            // Griff, liegen beide deckungsgleich; ausser Reichweite klaffen sie.
            SmartXR.Kinematics.Visuals.PoseGlyph flanschGeist = null;
            int griffZweig = -1;
            bool griffErreichbar = true;
            Pose griffZuletzt = default;
            var punktZuletzt = new Dictionary<IkTarget, Pose>();
            var punktGriffe = new Dictionary<IkTarget, XRGrabInteractable[]>();
            var vorschauZweige = new float[SmartXR.Kinematics.OpwBranches.Count][];

            int Auswahl()
            {
                if (bahn == null || bahn.Path.Count == 0) return -1;
                return gewaehlt >= 0 && gewaehlt < bahn.Path.Count
                    ? gewaehlt : bahn.Path.Count - 1;
            }

            // Eine Meldung bleibt vier Sekunden stehen. Vorher ueberschrieb
            // der Takt sie im naechsten Bild, und "Path not started" war nie
            // zu lesen.
            void Melden(string text)
            {
                stand.Readout(text);
                meldungBis = Time.time + 4f;
            }

            // Die Nummer des gewaehlten Punktes steht auf jedem Knopf, der auf
            // ihn wirkt. So sagt das Bedienfeld selbst, welcher Punkt gemeint
            // ist, und man muss nicht erst auf die Tafel schauen.
            void Knoepfe()
            {
                int a = Auswahl();
                IkTarget ziel = a < 0 ? null : bahn.Path[a];
                bool linear = ziel != null
                    && ziel.InterpolationToTarget == IkTarget.InterpolationMode.Linear;
                string art = linear ? "linear" : "point-to-point";
                ShowcaseStyle.SetButtonLabel(artKnopf, ziel == null
                    ? "Switch motion"
                    : $"Switch motion of point {a + 1} (now: {art})");

                ShowcaseStyle.SetButtonLabel(neuKnopf, a < 0 ? "Add point" : $"Add point after {a + 1}");
                int anzahl = bahn != null ? bahn.Path.Count : 0;
                ShowcaseStyle.SetButtonLabel(zurueckKnopf, a < 0
                    ? "Move point later"
                    : (a == anzahl - 1 && anzahl > 1
                        ? $"Move point {a + 1} to the front"
                        : $"Move point {a + 1} later"));

                PathBranchPlanner.PointInfo zweig = planer != null ? planer.Info(a) : null;
                ShowcaseStyle.SetButtonLabel(zweigKnopf, zweig == null || zweig.Selected < 0
                    ? (a < 0 ? "Next branch" : $"Next branch for point {a + 1}")
                    : $"Next branch for point {a + 1} (now {zweig.Selected + 1}, {zweig.Reachable} of 8)");
                ShowcaseStyle.SetButtonLabel(wegKnopf, a < 0 ? "Delete point" : $"Delete point {a + 1}");

                bool laeuft = bahn != null && bahn.PathIsActive;
                ShowcaseStyle.SetButtonLabel(startKnopf, laeuft ? "Stop path" : "Start path");
                ShowcaseStyle.SetButtonLit(startKnopf, laeuft);

                bool schleife = bahn != null && bahn.LoopPath;
                ShowcaseStyle.SetButtonLabel(loopKnopf, schleife ? "Loop: on" : "Loop: off");
                ShowcaseStyle.SetButtonLit(loopKnopf, schleife);
            }

            // Die Bahn zaehlt ihr Ziel ueber den Index (NumTarget) und haelt
            // zugleich das Ziel selbst (CurrentTarget). Wird die Liste waehrend
            // der Fahrt umgestellt, zeigt der Index auf einen anderen Punkt als
            // das Ziel, und beim Weiterschalten wuerde ein Punkt uebersprungen
            // oder doppelt angefahren. Also den Index dem Ziel nachziehen.
            void Nachfuehren()
            {
                if (bahn == null || !bahn.PathIsActive || bahn.CurrentTarget == null) return;
                int i = bahn.Path.IndexOf(bahn.CurrentTarget);
                if (i >= 0) bahn.NumTarget = i;
            }

            // WAEHLEN DURCH GREIFEN
            // ---------------------
            // In der Brille greift man den Punkt, den man meint. Der Knopf
            // "Select next point" ist dafuer entfallen: Er kostete einen Platz
            // im Bedienfeld, und Durchschalten ist umstaendlicher als Hinfassen.
            // Gesucht wird der Index erst beim Greifen, weil sich die
            // Reihenfolge seit dem Setzen geaendert haben kann.
            void Greifbar(GameObject punkt)
            {
                if (punkt == null) return;
                IkTarget ziel = punkt.GetComponentInChildren<IkTarget>(true);
                if (ziel == null) return;
                XRGrabInteractable[] griffe = punkt.GetComponentsInChildren<XRGrabInteractable>(true);
                punktGriffe[ziel] = griffe;
                foreach (XRGrabInteractable g in griffe)
                {
                    g.selectEntered.AddListener(_ =>
                    {
                        int i = bahn != null ? bahn.Path.IndexOf(ziel) : -1;
                        if (i < 0) return;
                        gewaehlt = i;
                        Knoepfe();
                    });
                }
            }

            bool Gehalten(IkTarget ziel)
            {
                if (ziel == null || !punktGriffe.TryGetValue(ziel, out XRGrabInteractable[] griffe)) return false;
                foreach (XRGrabInteractable g in griffe)
                    if (g != null && g.isSelected) return true;
                return false;
            }

            // Faehrt den Arm als Vorschau auf eine Pose: im Zweig wunsch,
            // wenn es ihn dort gibt, sonst im naechsten zur aktuellen
            // Stellung. Ohne geschlossene Loesung numerisch ueber den
            // Controller. False, wenn die Pose nicht erreichbar ist; dann
            // bleibt der Arm stehen.
            bool Vorschau(Pose ziel, int wunsch, out int zweig)
            {
                zweig = -1;
                if (vorschauLoeser == null || steuerung == null) return false;
                float[] jetzt = vorschauLoeser.CurrentJoints();
                if (jetzt == null) return false;

                if (vorschauLoeser.HasClosedForm)
                {
                    if (vorschauLoeser.SolveBranches(ziel, vorschauZweige, jetzt) <= 0) return false;
                    zweig = SmartXR.Kinematics.OpwBranches.IsReachable(vorschauZweige, wunsch)
                        ? wunsch
                        : SmartXR.Kinematics.OpwBranches.Nearest(vorschauZweige, jetzt);
                    return zweig >= 0 && vorschauLoeser.DriveJoints(vorschauZweige[zweig]);
                }
                return steuerung.MoveTcpTo(ziel, immediate: false).Converged;
            }

            void PunktVorschau(int i)
            {
                if (bahn == null || i < 0 || i >= bahn.Path.Count || bahn.Path[i] == null) return;
                IkTarget ziel = bahn.Path[i];
                PathBranchPlanner.PointInfo info = planer != null ? planer.Info(i) : null;
                int wunsch = info != null && info.Selected >= 0 ? info.Selected : ziel.Branch;
                Vorschau(PoseVon(ziel.transform), wunsch, out _);
            }

            // Je Bild, solange der Stand wach ist: Griff zeigen oder
            // verstecken, und dem folgen, was gerade gezogen wird.
            void Mitfuehren()
            {
                if (bahn == null || steuerung == null || vorschauLoeser == null) return;
                Transform g = steuerung.TcpTarget;
                if (g == null) return;

                if (bahn.PathIsActive)
                {
                    // Bei Play ist der Griff weg; die Bahnpunkte bleiben
                    // greifbar, die Bahn faehrt.
                    if (g.gameObject.activeSelf) g.gameObject.SetActive(false);
                    foreach (KeyValuePair<IkTarget, XRGrabInteractable[]> p in punktGriffe)
                        foreach (XRGrabInteractable gr in p.Value)
                            if (gr != null && !gr.enabled) gr.enabled = true;
                    return;
                }

                // Auf diesem Stand fuehrt der Stand nach, nicht der Controller.
                // Schaltet jemand anderes (Joystick) in den Werkzeugpunkt-Modus,
                // zurueck damit; der Joystick schiebt dann eben den Griff.
                if (steuerung.ControlMode == RobotController.Mode.Tcp)
                    steuerung.ControlMode = RobotController.Mode.Joints;

                if (!g.gameObject.activeSelf)
                {
                    // Die Bahn ist durch oder angehalten: Griff am
                    // Werkzeugpunkt wieder einblenden.
                    steuerung.ResetTargetToTcp();
                    g.gameObject.SetActive(true);
                    griffZweig = vorschauLoeser.CurrentBranch();
                    griffErreichbar = true;
                    griffZuletzt = PoseVon(g);
                }

                // Die Bahnpunkte zuerst ablesen, damit ihre letzte Lage immer
                // stimmt, auch in einem Bild, in dem der Griff gewinnt.
                int bewegterPunkt = -1;
                for (int i = 0; i < bahn.Path.Count; i++)
                {
                    IkTarget ziel = bahn.Path[i];
                    if (ziel == null) continue;
                    Pose p = PoseVon(ziel.transform);
                    bool bekannt = punktZuletzt.TryGetValue(ziel, out Pose vorher);
                    punktZuletzt[ziel] = p;
                    bool gehalten = Gehalten(ziel);
                    if (bewegterPunkt < 0 && (gehalten || (bekannt && Bewegt(p, vorher))))
                        bewegterPunkt = i;

                    // Liegt der Griff auf einem Punkt (nach "Add point" oder
                    // am Ende der Bahn), greift die Hand dort den Griff und
                    // nicht den Punkt. Sonst risse man beim Weiterziehen den
                    // eben gesetzten Punkt mit.
                    if (punktGriffe.TryGetValue(ziel, out XRGrabInteractable[] griffe))
                    {
                        bool verdeckt = !gehalten && Vector3.Distance(p.position, g.position) < 0.05f;
                        foreach (XRGrabInteractable gr in griffe)
                            if (gr != null && gr.enabled == verdeckt) gr.enabled = !verdeckt;
                    }
                }

                // Geloeschte Punkte vergessen.
                if (punktZuletzt.Count > bahn.Path.Count)
                {
                    foreach (IkTarget weg in punktZuletzt.Keys.Where(k => k == null).ToList())
                    {
                        punktZuletzt.Remove(weg);
                        punktGriffe.Remove(weg);
                    }
                }

                Pose gp = PoseVon(g);
                bool griffBewegt = (griff != null && griff.IsHeld) || Bewegt(gp, griffZuletzt);
                griffZuletzt = gp;
                if (griffBewegt)
                {
                    griffErreichbar = Vorschau(gp, griffZweig, out int z);
                    if (z >= 0) griffZweig = z;
                    return;
                }

                if (bewegterPunkt >= 0) PunktVorschau(bewegterPunkt);
            }

            string GriffZeile()
            {
                if (steuerung == null || steuerung.TcpTarget == null || bahn == null || bahn.PathIsActive)
                    return "";
                if (!griffErreichbar) return "\ntool handle: <color=#ff8080>not reachable</color>";
                return griffZweig >= 0
                    ? $"\ntool handle: {SmartXR.Kinematics.OpwBranches.Id(griffZweig)}, 'Add point' sets a point there"
                    : "\ntool handle: 'Add point' sets a point there";
            }

            stand = schau.NewStation("Path planning",
                "Place target points with the tool handle, choose the type of "
                + "motion, run the path. <b>Point-to-point</b> moves all axes "
                + "together in joint space, the tool point describes an arc. "
                + "<b>Linear</b> keeps it on the straight line. Both run at a "
                + "comparable, controlled speed.\n\n"
                + "<b>The tool handle</b> is the frame at the tool point. Grab "
                + "it and move it: the robot follows live, so you see the "
                + "posture you will get. It shows the full pose: red, green "
                + "and blue are the real x, y and z axes, and the small gripper "
                + "points its fingers where the tool points; the orange finger "
                + "marks +y. A pale copy of it sits on the robot's flange. When "
                + "the robot reaches the handle, both coincide in position and "
                + "rotation; out of reach they come apart. <b>Add point</b> sets a target point "
                + "exactly there, position and rotation, in the branch the "
                + "robot is in. Then move the handle on for the next one. "
                + "Grabbing a point and moving it also lets the robot follow. "
                + "While the handle sits on a point, your hand takes the "
                + "handle; move it away to grab the point. During <b>Start "
                + "path</b> the handle is gone; when the path stops it comes "
                + "back at the tool point.\n\n"
                + "<b>Every point carries its own motion type</b>: it says "
                + "how the robot travels <i>to</i> this point. The label "
                + "above a point shows its number and PTP or LIN. Each point "
                + "carries a smaller copy of the handle, with a light blue "
                + "sphere: it shows how the tool will sit there. The fingers "
                + "point where the tool points, the orange finger and its nub "
                + "mark +y, so a half turn is easy to spot. Turn the point to "
                + "turn the tool.\n\n"
                + "<b>Grab a point to select it.</b> The selected point is "
                + "yellow and shows its red, green and blue axes. Every "
                + "button with a point number acts on it.\n\n"
                + "<b>Add point after</b> puts the new point behind the "
                + "selected one in the order. Behind the last point it extends "
                + "the path. Between two points it takes the motion type of "
                + "the stretch it splits. <b>Move later</b> changes the order; from the last "
                + "place the point goes to the front. A point keeps its motion "
                + "type when it moves. "
                + "While the path runs, yellow marks the point the robot is "
                + "heading for.\n\n"
                + "<b>Loop</b> lets the path continue from the last point "
                + "back to the first, with the motion type of the first.\n\n"
                + "<b>Branches.</b> The arm reaches most poses in up to eight "
                + "postures: shoulder front or back, elbow up or down, wrist "
                + "flipped or not. The label at each point names the branch the "
                + "robot will use there and how many of the eight reach it. By "
                + "default a point keeps the branch of the point before; "
                + "<b>Next branch</b> picks another one. A <color=#59e673>green</color> "
                + "stretch stays in one branch, so it can run linear. An "
                + "<color=#ff9933>orange</color> one changes the branch or "
                + "leaves it on the way: the arm has to reconfigure, so it runs "
                + "point-to-point even if linear is set.",
                takt: t =>
                {
                    if (bahn == null) return;
                    int n = bahn.Path.Count;
                    Mitfuehren();
                    Knoepfe();

                    // Die Lage zeigt der Greifer an jedem Punkt. Das Dreibein
                    // nur noch am hervorgehobenen Punkt, wie das gelbe Schild.
                    if (kreuze != null)
                    {
                        int hervor = bahn.PathIsActive ? bahn.NumTarget : Auswahl();
                        for (int i = 0; i < n; i++)
                        {
                            if (i != hervor || bahn.Path[i] == null) { kreuze.HideFrame("p" + i); continue; }
                            Transform p = bahn.Path[i].transform;
                            // Realer Rahmen wie an Stand 13 und am Griff:
                            // dieselbe Drehung, die der Roboter anfaehrt.
                            kreuze.DrawPose("p" + i, new Pose(p.position, p.rotation), 0.08f);
                        }
                        for (int i = n; i < kreuzeGezeigt; i++) kreuze.HideFrame("p" + i);
                        kreuzeGezeigt = n;
                    }

                    if (Time.time < meldungBis) return;

                    int a = Auswahl();
                    stand.Readout(
                        $"{n} target(s)   "
                        + (bahn.PathIsActive
                            ? $"heading for point {Mathf.Min(bahn.NumTarget + 1, n)}, "
                              + (bahn.LinearPathActive
                                  ? $"linear, {bahn.LinearPathPos * 100f:F0} %"
                                  : "point-to-point")
                            : "<i>path stopped</i>")
                        + (a < 0 ? "" : $"   selected: point {a + 1}")
                        + ZweigZeile(a)
                        + GriffZeile());
                },
                anschalten: () =>
                {
                    GameObject vorbild = Prefab("kr10r1100sixx");
                    if (vorbild == null)
                    {
                        stand.Readout("<color=#ffb86b>Model kr10r1100sixx missing.</color>  "
                                        + ShowcaseRobots.Origin
                                        + "   docs/Roboter-holen.md says where to get it.");
                        return;
                    }

                    roboter = Object.Instantiate(vorbild, stand.Stage);
                    roboter.transform.localPosition = Vector3.zero;
                    AmPodestVerankern(roboter);

                    // Das Modell bringt nur Articulation Bodies mit. Steuerung,
                    // Rueckwaertsrechnung und Bahn kommen zur Laufzeit dazu --
                    // und genau so soll es in einer Lehrszene auch gehen.
                    RobotController rc = Steuerbar(roboter);
                    if (rc.Chain == null)
                    {
                        stand.Readout("<color=#ff8080>No readable chain from the model.</color>");
                        return;
                    }
                    anfahrt = TargetGripperShape.ApproachAxis(rc);

                    // Explizit statt RobotController.Latest: Joystick und
                    // Bedienfelder steuern diesen Roboter, solange der Stand
                    // aktiv ist (BlockRobot, Befund G12).
                    BlockRobot.Assign(stand.Root.gameObject, rc);

                    var loeser = roboter.AddComponent<IkSolver>();
                    var achsen = new Component[rc.Joints.Count];
                    for (int i = 0; i < achsen.Length; i++) achsen[i] = rc.Joints[i].Source;
                    loeser.Axis = achsen;
                    loeser.TCP = rc.Tcp;
                    loeser.UseChainSolver = true;

                    // Der Griff wird zum Setzwerkzeug, siehe oben. Er haengt
                    // schon am Controller (TcpTargetGrab meldet sich bei
                    // RobotController.Activated an); fehlt er, etwa in einem
                    // Test ohne xrcontrols-Start, kommt er hier dazu.
                    steuerung = rc;
                    vorschauLoeser = loeser;
                    rc.ControlMode = RobotController.Mode.Joints;
                    griff = rc.GetComponent<SmartXR.Interaction.TcpTargetGrab>();
                    if (griff == null) griff = rc.gameObject.AddComponent<SmartXR.Interaction.TcpTargetGrab>();
                    griff.switchToTcpModeOnGrab = false;
                    griff.ReachableOverride = () => griffErreichbar;
                    rc.ResetTargetToTcp();
                    if (flanschGeist != null) Object.Destroy(flanschGeist.gameObject);
                    flanschGeist = SmartXR.Kinematics.Visuals.PoseGlyph.Create(
                        stand.Stage, SmartXR.Kinematics.Visuals.PoseGlyph.GlyphStyle.Ghost,
                        rc.TargetMarkerSize, anfahrt, name: "Flansch-Geist");
                    flanschGeist.Follow = rc.Tcp;
                    griffZweig = loeser.CurrentBranch();
                    griffErreichbar = true;
                    griffZuletzt = rc.TcpTarget != null ? PoseVon(rc.TcpTarget) : default;

                    bahn = roboter.AddComponent<IkPath>();
                    bahn.RobotIK = loeser;
                    bahn.Path.Clear();

                    GameObject vorlage = Prefab("IKManager");
                    if (vorlage == null)
                    {
                        stand.Readout("<color=#ff8080>IKManager prefab not found.</color>");
                        return;
                    }

                    manager = Object.Instantiate(vorlage, stand.Stage);
                    spawner = manager.GetComponentInChildren<RuntimeIKTargetPrefabSpawner>();
                    spawner?.SetIKPathComponent(bahn);

                    if (planer != null)
                    {
                        planer.Path = bahn;
                        planer.Solver = loeser;
                    }

                    int wieder = Wiederherstellen(stand, spawner, gemerkt, anfahrt, planer);
                    foreach (IkTarget ziel in bahn.Path)
                        if (ziel != null) Greifbar(ziel.gameObject);
                    if (wieder > 0)
                        Melden($"{wieder} target point(s) restored, in their order.");
                },
                abschalten: () =>
                {
                    // Erst merken, dann abraeumen.
                    Merken(stand, bahn, gemerkt, planer);
                    planer?.Clear();

                    if (bahn != null) bahn.stopPath();
                    if (manager != null) Object.Destroy(manager);
                    if (roboter != null) Object.Destroy(roboter);
                    if (flanschGeist != null) Object.Destroy(flanschGeist.gameObject);
                    flanschGeist = null;
                    manager = null; roboter = null; bahn = null; spawner = null;
                    steuerung = null; griff = null; vorschauLoeser = null;
                    punktZuletzt.Clear();
                    punktGriffe.Clear();
                });

            // Nummern ueber den Punkten: 1, 2, 3. Die Liste gehoert der Bahn
            // und ist beim Aufbauen noch leer; das Schild fragt je Bild nach.
            var nummern = stand.Stage.gameObject.AddComponent<WaypointLabels>();
            nummern.Count = () => bahn != null ? bahn.Path.Count : 0;
            nummern.At = i => bahn != null && i < bahn.Path.Count && bahn.Path[i] != null
                ? bahn.Path[i].transform : null;

            nummern.Highlighted = () => bahn == null
                ? -1 : (bahn.PathIsActive ? bahn.NumTarget : Auswahl());
            // Der Planer haengt an derselben Buehne wie die Schilder. Er wird
            // beim Wecken mit Roboter und Bahn verbunden, siehe PathBranchPlanner.
            planer = stand.Stage.gameObject.AddComponent<PathBranchPlanner>();

            nummern.Suffix = i =>
            {
                if (bahn == null || i >= bahn.Path.Count || bahn.Path[i] == null) return null;
                IkTarget ziel = bahn.Path[i];
                bool linear = ziel.InterpolationToTarget == IkTarget.InterpolationMode.Linear;
                string art = !linear ? "PTP" : (ziel.LinearAllowed ? "LIN" : "LIN, runs as PTP");
                string zweigText = planer != null ? planer.LabelFor(i) : null;
                return string.IsNullOrEmpty(zweigText)
                    ? art
                    : art + "\n<size=45%>" + zweigText + "</size>";
            };

            var kreuzGo = new GameObject("Zielkreuze");
            kreuzGo.transform.SetParent(stand.Stage, false);
            kreuze = kreuzGo.AddComponent<SmartXR.Kinematics.Labels.FrameDrawer>();
            kreuze.LineWidth = 0.006f;

            // DAS BEDIENFELD
            // -------------
            // Es fasst acht Knoepfe, und der erste ist das Pause der Schau.
            // Bleiben sieben: fuenf fuer den gewaehlten Punkt (einfuegen,
            // frueher, spaeter, Bewegungsart, loeschen), dann zwei fuer die
            // Bahn (Start/Stopp, Schleife). Kein zweites Feld und keine
            // zweite Seite: Ein zweites Feld haette keinen Platz, links
            // haengt die Lektion, rechts die Tafel, und eine zweite Seite
            // versteckt Knoepfe, die man in der Brille dann sucht.
            //
            // Platz gemacht haben zwei Zusammenlegungen. "Set point" steckt
            // in "Add point after n": Ist der letzte gewaehlt, und das ist er
            // ohne eigene Wahl, haengt der Knopf hinten an, genau wie vorher.
            // So fuegt auch das KUKA-Handbediengeraet ein: hinter der Zeile,
            // auf der der Cursor steht. "Select next point" ist durch das
            // Greifen ersetzt, siehe Greifbar.
            //
            // EINFUEGEN UEBER DEN ECHTEN PUNKTSETZER
            // --------------------------------------
            // Auch ein eingefuegter Punkt entsteht ueber SpawnAtTcpOrLast. Nur
            // so bekommt er, was der Punktsetzer jedem Punkt mitgibt: den
            // Rechner der Bahn, die Auswahl am Griff, die Verbindung zur Bahn
            // im Greifskript und die Pruefung der Erreichbarkeit im naechsten
            // Bild. Der Punktsetzer haengt ihn hinten an; hier wird er danach
            // auf die Pose des Griffs gestellt und an seinen Platz in der
            // Liste umgesetzt. Die Pruefung im naechsten Bild sieht dann schon
            // die neue Lage. (Bis zum 23.11. stand ein eingefuegter Punkt auf
            // halbem Weg zwischen seinen Nachbarn; seit der Griff das
            // Setzwerkzeug ist, steht er dort, wo der Griff steht.) Loeschen und das Aufraeumen leerer Eintraege suchen
            // das Ziel ueber die Liste und nicht ueber eine Nummer; die
            // Reihenfolge stoert sie also nicht.
            neuKnopf = stand.AddButton("Add point", () =>
            {
                if (spawner == null || bahn == null)
                {
                    Melden("<color=#ff8080>No point setter. Is the station up?</color>");
                    return;
                }

                if (bahn.PathIsActive)
                {
                    Melden("<color=#ffb86b>Stop the path first; the tool handle is back then.</color>");
                    return;
                }

                // Gesetzt wird dort, wo der Griff steht, mit Lage und Drehung.
                // Ohne Griff setzt der Punktsetzer selbst, wie vorher.
                Transform werkzeug = steuerung != null ? steuerung.TcpTarget : null;

                int a = Auswahl();
                bool dazwischen = a >= 0 && a < bahn.Path.Count - 1
                    && bahn.Path[a] != null && bahn.Path[a + 1] != null;
                IkTarget.InterpolationMode streckenArt = dazwischen
                    ? bahn.Path[a + 1].InterpolationToTarget
                    : IkTarget.InterpolationMode.PointToPoint;

                GameObject neuerPunkt = Fertig(spawner.SpawnAtTcpOrLast(), anfahrt);
                if (neuerPunkt == null)
                {
                    Melden("<color=#ff8080>No point set.</color>");
                    return;
                }
                Greifbar(neuerPunkt);
                if (werkzeug != null)
                    neuerPunkt.transform.SetPositionAndRotation(werkzeug.position, werkzeug.rotation);

                IkTarget neu = neuerPunkt.GetComponentInChildren<IkTarget>(true);
                if (neu != null)
                {
                    // Der neue Punkt ist kein "gezogener": keine Vorschau
                    // seinetwegen, der Arm steht ja schon dort.
                    punktZuletzt[neu] = PoseVon(neu.transform);

                    // Mit dem Zweig, in dem der Arm dem Griff gerade folgt.
                    int zweig = griffZweig >= 0 ? griffZweig
                        : (vorschauLoeser != null ? vorschauLoeser.CurrentBranch() : -1);
                    if (zweig >= 0) planer?.Choose(neu, zweig);
                }

                int hinten = neu != null ? bahn.Path.IndexOf(neu) : -1;
                if (dazwischen && hinten >= 0)
                {
                    bahn.Path.RemoveAt(hinten);
                    bahn.Path.Insert(a + 1, neu);
                    // Der neue Punkt teilt die Strecke zum alten Nachfolger.
                    // Beide Haelften fahren so, wie die ganze Strecke fuhr.
                    neu.InterpolationToTarget = streckenArt;
                    gewaehlt = a + 1;
                }
                else
                {
                    gewaehlt = -1;
                }
                Nachfuehren();
                Knoepfe();

                int nr = Auswahl() + 1;
                Melden(dazwischen
                    ? $"Point {nr} inserted after {nr - 1}, at the tool handle. Move the handle on for the next one."
                    : $"Point {nr} added at the tool handle. Move the handle on for the next one.");
            });

            // Tauscht den gewaehlten Punkt mit seinem Nachbarn. Die Auswahl
            // wandert mit, so laesst sich ein Punkt mit mehreren Druecken
            // ueber die ganze Bahn schieben. Die Bewegungsart gehoert zum
            // Punkt und wandert ebenfalls mit; die Schilder lesen die Liste
            // in jedem Bild und stimmen sofort.
            void Verschieben(int schritt)
            {
                int a = Auswahl();
                if (a < 0)
                {
                    Melden("<color=#ffb86b>Add a point first.</color>");
                    return;
                }
                int b = a + schritt;
                if (b < 0 || b >= bahn.Path.Count)
                {
                    Melden(b < 0
                        ? $"<color=#ffb86b>Point {a + 1} is already the first.</color>"
                        : $"<color=#ffb86b>Point {a + 1} is already the last.</color>");
                    return;
                }

                (bahn.Path[a], bahn.Path[b]) = (bahn.Path[b], bahn.Path[a]);
                gewaehlt = b;
                Nachfuehren();
                Knoepfe();
                Melden($"Point {a + 1} is now point {b + 1}.");
            }

            // EIN KNOPF ZUM UMSTELLEN STATT ZWEIEN
            // ----------------------------------
            // Das Feld fasst acht Knoepfe, und "Next branch" brauchte einen
            // Platz. "Move point earlier" ist dafuer entfallen: "Move point
            // later" laeuft am Ende im Kreis und setzt den letzten Punkt an
            // den Anfang. So ist jede Stelle erreichbar, nur manchmal mit ein
            // paar Druecken mehr.
            zurueckKnopf = stand.AddButton("Move point later", () =>
            {
                int a = Auswahl();
                if (a >= 0 && bahn != null && a == bahn.Path.Count - 1 && bahn.Path.Count > 1)
                {
                    IkTarget ende = bahn.Path[a];
                    bahn.Path.RemoveAt(a);
                    bahn.Path.Insert(0, ende);
                    gewaehlt = 0;
                    Nachfuehren();
                    Knoepfe();
                    Melden($"Point {a + 1} is now point 1.");
                    return;
                }
                Verschieben(+1);
            });

            // DER ZWEIG JE PUNKT
            // ------------------
            // Schaltet den gewaehlten Punkt durch die Zweige, die ihn
            // erreichen. Die folgenden Punkte ziehen mit, soweit sie
            // koennen: Sie nehmen per Vorgabe den Zweig ihres Vorgaengers.
            zweigKnopf = stand.AddButton("Next branch", () =>
            {
                int a = Auswahl();
                if (a < 0 || planer == null)
                {
                    Melden("<color=#ffb86b>Add a point first.</color>");
                    return;
                }
                Melden(planer.NextBranch(a));
                // Gleich zeigen, wie der Arm in diesem Zweig dort steht.
                if (bahn != null && !bahn.PathIsActive) PunktVorschau(a);
                Knoepfe();
            });

            // Eine Zeile fuer die Tafel: Zweig des gewaehlten Punktes und wie
            // viele Strecken linear gehen.
            string ZweigZeile(int a)
            {
                if (planer == null || bahn == null || bahn.Path.Count == 0) return "";
                if (!planer.ClosedForm) return "\nNo closed-form solution: branches are not shown.";
                int lin = 0, ptp = 0;
                for (int i = 1; i < bahn.Path.Count; i++)
                {
                    PathBranchPlanner.PointInfo p = planer.Info(i);
                    if (p == null) continue;
                    if (p.Incoming == SmartXR.Kinematics.OpwBranches.Segment.LinPossible) lin++;
                    else if (p.Incoming == SmartXR.Kinematics.OpwBranches.Segment.PtpOnly) ptp++;
                }
                PathBranchPlanner.PointInfo w = planer.Info(a);
                string gewaehlterZweig = w == null ? ""
                    : (w.Selected < 0
                        ? $"point {a + 1}: <color=#ff8080>no branch reaches it</color>   "
                        : $"point {a + 1}: {SmartXR.Kinematics.OpwBranches.Id(w.Selected)} of {w.Reachable}   ");
                return $"\n{gewaehlterZweig}<color=#59e673>{lin} LIN possible</color>, "
                       + $"<color=#ff9933>{ptp} PTP only</color>";
            }

            artKnopf = stand.AddButton("Switch motion", () =>
            {
                int a = Auswahl();
                if (a < 0 || bahn.Path[a] == null)
                {
                    Melden("<color=#ffb86b>Add a point first.</color>");
                    return;
                }
                IkTarget ziel = bahn.Path[a];
                bool wirdLinear = ziel.InterpolationToTarget != IkTarget.InterpolationMode.Linear;
                ziel.InterpolationToTarget = wirdLinear
                    ? IkTarget.InterpolationMode.Linear
                    : IkTarget.InterpolationMode.PointToPoint;
                Knoepfe();
                Melden(wirdLinear
                    ? $"Point {a + 1}: <b>linear</b>. The tool point stays on the straight line to it."
                    : $"Point {a + 1}: <b>point-to-point</b>. Each axis moves at its own speed, the tool point describes an arc.");
            });

            // Ueber den Punktsetzer loeschen und nicht selbst: Er nimmt das Ziel
            // aus der Liste, raeumt leere Eintraege nach und loest den Griff des
            // Verschiebewerkzeugs.
            //
            // Danach ist der Vorgaenger gewaehlt (beim ersten Punkt der neue
            // erste). "Add point after" setzt dann genau an die Stelle, an der
            // der geloeschte Punkt stand.
            wegKnopf = stand.AddButton("Delete point", () =>
            {
                int a = Auswahl();
                if (a < 0) return;

                IkTarget weg = bahn.Path[a];
                if (weg == null) bahn.Path.RemoveAt(a);
                else if (spawner != null) spawner.DeleteTarget(weg.gameObject);
                else
                {
                    bahn.Path.RemoveAt(a);
                    Object.Destroy(weg.gameObject);
                }

                gewaehlt = a > 0 ? a - 1 : 0;
                Nachfuehren();
                Knoepfe();
                Melden($"Point {a + 1} deleted. {bahn.Path.Count} target point(s).");
            });

            // Der Punktsetzer bringt eine Pruefung mit, die der direkte Aufruf
            // umgeht: StartPathNowSafe rechnet jedes Ziel einmal rueckwaerts
            // durch und faengt die Faelle ab, in denen ein Punkt ausserhalb
            // des Arbeitsraums liegt.
            startKnopf = stand.AddButton("Start path", () =>
            {
                if (bahn == null) return;
                if (bahn.PathIsActive)
                {
                    bahn.stopPath();
                    Knoepfe();
                    Melden("Path stopped.");
                    return;
                }
                if (bahn.Path.Count == 0)
                {
                    Melden("<color=#ffb86b>Add points first.</color>");
                    return;
                }

                // Der Controller gibt die Gelenke frei; IkPath tut das beim
                // Start auch selbst, hier steht es, damit es lesbar ist.
                if (steuerung != null) steuerung.ControlMode = RobotController.Mode.Joints;

                if (spawner != null) spawner.StartPathNowSafe();
                else bahn.startPath();
                Mitfuehren();   // Griff sofort weg, nicht erst im naechsten Takt
                Knoepfe();

                if (!bahn.PathIsActive)
                    Melden("<color=#ffb86b>Path not started: at least "
                           + "one target is not reachable like this. Move "
                           + "the point closer to the robot.</color>");
            });

            loopKnopf = stand.AddButton("Loop: off", () =>
            {
                if (bahn == null) return;
                bahn.LoopPath = !bahn.LoopPath;
                Knoepfe();
            });
            return stand;
        }

        /// <summary>
        /// Ein gesetzter Zielpunkt, aufgeschrieben in der Lage der Buehne.
        ///
        /// WARUM DAS NOETIG IST
        /// --------------------
        /// Befund: Bahnpunkte waren nach dem Entfernen eines Standes nicht
        /// mehr gespeichert. Das war richtig, und der Grund steht im
        /// Punktsetzer: Er haengt jeden Zielpunkt unter das Objekt, das die
        /// <c>IkPath</c>-Komponente traegt, und das ist der Roboter. Beim
        /// Einschlafen wird der Roboter zerstoert, und die Punkte gehen mit.
        ///
        /// Die Punkte stehen zu lassen waere falsch: Sie zeigen auf einen
        /// Rechner, den es nicht mehr gibt, und ihre Erreichbarkeitspruefung
        /// greift ins Leere. Also wird aufgeschrieben, wo sie standen, und beim
        /// Wecken stellt der <b>echte</b> Punktsetzer sie dort wieder auf.
        ///
        /// Aufgeschrieben wird in Buehnenkoordinaten und nicht in Weltlage: So
        /// stehen die Punkte auch dann richtig, wenn die Schau als Ganzes
        /// verschoben oder gedreht wurde.
        /// </summary>
        private struct Merkpunkt
        {
            public Vector3 Ort;
            public Quaternion Drehung;
            public IkTarget.InterpolationMode Art;

            /// <summary>Der Zweig, wenn er mit "Next branch" gewaehlt wurde, sonst -1.</summary>
            public int Zweig;
        }

        /// <summary>
        /// Schreibt die gesetzten Zielpunkte auf, bevor sie fallen.
        ///
        /// In der Reihenfolge der Bahn und mit der Bewegungsart je Punkt.
        /// <see cref="Wiederherstellen"/> laesst den Punktsetzer hinten
        /// anhaengen, also kommt dieselbe Reihenfolge wieder heraus, auch
        /// wenn Punkte eingefuegt oder umgestellt wurden.
        /// </summary>
        private static void Merken(ShowcaseStation stand, IkPath bahn,
                                   List<Merkpunkt> hinein, PathBranchPlanner planer = null)
        {
            hinein.Clear();
            if (stand == null || bahn == null) return;

            Transform buehne = stand.Stage;
            foreach (IkTarget ziel in bahn.Path)
            {
                if (ziel == null) continue;
                hinein.Add(new Merkpunkt
                {
                    Ort = buehne.InverseTransformPoint(ziel.transform.position),
                    Drehung = Quaternion.Inverse(buehne.rotation) * ziel.transform.rotation,
                    Art = ziel.InterpolationToTarget,
                    Zweig = planer != null && planer.IsChosen(ziel) ? ziel.Branch : -1,
                });
            }
        }

        /// <summary>
        /// Stellt die aufgeschriebenen Zielpunkte wieder auf und gibt zurueck,
        /// wie viele es waren.
        /// </summary>
        private static int Wiederherstellen(ShowcaseStation stand,
                                            RuntimeIKTargetPrefabSpawner spawner,
                                            List<Merkpunkt> daraus, Vector3 anfahrt,
                                            PathBranchPlanner planer = null)
        {
            if (stand == null || spawner == null || daraus.Count == 0) return 0;

            Transform buehne = stand.Stage;
            int gestellt = 0;

            foreach (Merkpunkt m in daraus)
            {
                GameObject punkt = Fertig(spawner.SpawnAtTcpOrLast(), anfahrt);
                if (punkt == null) break;

                punkt.transform.SetPositionAndRotation(
                    buehne.TransformPoint(m.Ort), buehne.rotation * m.Drehung);

                IkTarget ziel = punkt.GetComponentInChildren<IkTarget>(true);
                if (ziel != null) ziel.InterpolationToTarget = m.Art;
                if (ziel != null && m.Zweig >= 0) planer?.Choose(ziel, m.Zweig);
                gestellt++;
            }

            return gestellt;
        }

        /// <summary>
        /// Was an jedem frisch gesetzten Zielpunkt noch zu tun ist.
        ///
        /// Erstens die Fehlfarbe nehmen. Das Zielpunkt-Prefab verweist fuer
        /// seinen Marker auf ein Material, das es in keinem der beiden
        /// Projekte gibt, und Unity zeichnet so etwas rosa. Warum das hier
        /// und nicht im Prefab behoben wird, steht in
        /// <see cref="ShowcaseStyle.HealMaterials"/>.
        ///
        /// Zweitens den Greifer anbauen, siehe <see cref="TargetGripperShape"/>.
        /// Erst heilen, dann anbauen: So trifft das Heilen nur das Prefab.
        /// Mehrfacher Aufruf baut keinen zweiten Greifer.
        /// </summary>
        private static Pose PoseVon(Transform t) => new Pose(t.position, t.rotation);

        /// <summary>
        /// Hat sich die Pose seit dem letzten Bild geaendert? Schwellen von
        /// 0,1 mm und 0,05 Grad, damit Rundungsrauschen keine Vorschau
        /// ausloest.
        /// </summary>
        private static bool Bewegt(Pose jetzt, Pose vorher)
            => (jetzt.position - vorher.position).sqrMagnitude > 1e-8f
               || Quaternion.Angle(jetzt.rotation, vorher.rotation) > 0.05f;

        private static GameObject Fertig(GameObject punkt, Vector3 anfahrt)
        {
            if (punkt == null) return null;
            ShowcaseStyle.HealMaterials(punkt, new Color(0.36f, 0.78f, 1f));
            TargetGripperShape.AttachTo(punkt, anfahrt);
            return punkt;
        }

        // --- Aus ShowcaseIntegration mitgenommen ---------------------------

        /// <summary>Das Prefab eines Roboters oder Werkzeugs: beigelegt, sonst im Editor gesucht.</summary>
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

        /// <summary>Haengt die Steuerung an ein reines Modell und liefert sie zurueck.</summary>
        private static RobotController Steuerbar(GameObject modell)
        {
            var rc = modell.GetComponentInChildren<RobotController>();
            if (rc == null) rc = modell.AddComponent<RobotController>();
            if (!rc.IsReady) rc.Rebuild();
            return rc;
        }

        /// <summary>Stellt ein Modell so auf das Podest, dass es dort bleibt (ShowcaseRobots.Anchor).</summary>
        private static string AmPodestVerankern(GameObject modell)
        {
            string bericht = ShowcaseRobots.Anchor(modell);
            Debug.Log($"[Showcase] '{modell.name}' anchored: {bericht}");
            return bericht;
        }
    }
}
