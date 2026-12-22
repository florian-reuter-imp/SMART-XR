using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using SmartXR.Kinematics.Labels;
using SmartXR.Kinematics.Visuals;
using SmartXR.Showcase;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.ForwardKinematics.Showcase
{
    /// <summary>
    /// Der Stand „URDF gegen DH", gebaut aus den Ansichten dieses Moduls.
    ///
    /// WARUM DER STAND IM MODUL LIEGT UND NICHT IN DER SCHAU
    /// -----------------------------------------------------
    /// Weil der Inhalt hier liegt. <see cref="ConventionView"/> zeigt diesen
    /// Vergleich seit dem 20.10.; am 11.11. ist dieselbe Aussage im Paket
    /// <c>showcase</c> ein zweites Mal gebaut worden, ohne das Modul zu
    /// kennen. Zwei Dateien, ein Lehrsatz, und ab da zwei Stellen fuer jede
    /// Korrektur.
    ///
    /// Entschieden am 11.11.: Das Modul besitzt seinen Stand, das Paket
    /// besitzt die Huelle. Diese Datei ist das Muster dafuer -- so sollen die
    /// uebrigen Module ihre Staende bekommen.
    ///
    /// WIE DIE ABHAENGIGKEIT LAEUFT
    /// ----------------------------
    /// Nur in eine Richtung: Dieses Modul kennt das Paket, das Paket kennt
    /// kein Modul. Moeglich macht das <see cref="FeatureShowcase.Extend"/>,
    /// ein Ereignis, in das sich jeder eintragen kann, der einen Stand
    /// beisteuern will. Die Integrationsschicht des Projekts tut das seit dem
    /// 09.11. fuer Bibliothek, Bahnplanung und ROS.
    ///
    /// Diese Assembly verschwindet ohne das Paket: <c>defineConstraints</c>
    /// auf <c>SMARTXR_SHOWCASE</c>, gesetzt von einem <c>versionDefine</c>
    /// auf <c>com.github.hka-imp.showcase</c>. Dasselbe Muster wie bei
    /// <c>Kursanbindung/</c> und <c>SMARTXR_TCS</c>. Wer das Modul ohne Schau
    /// uebernimmt, bekommt den Kern und merkt von dieser Datei nichts.
    ///
    /// WAS DER STAND SELBST BEITRAEGT
    /// ------------------------------
    /// Nur das Drumherum: ein Modell, eine Bewegung, zwei Knoepfe und die
    /// Zahlen auf der Tafel. Gezeichnet wird von
    /// <see cref="ConventionView"/>, gerechnet von
    /// <see cref="ForwardKinematicsField"/>, und die Ableitung des
    /// geschlossenen Modells macht <c>KinematicModelChooser</c>.
    /// </summary>
    public static class ConventionStation
    {
        /// <summary>
        /// Das Modell, an dem der Vergleich gezeigt wird.
        ///
        /// Ein Name und kein Verweis: Die Schau sucht ihre Modelle selbst und
        /// laeuft auch ohne. Fehlt dieses, sagt die Tafel das in einem Satz.
        /// </summary>
        private const string Modellname = "kr10r1100sixx";

        /// <summary>
        /// Ob die erste gelungene Messung schon im Protokoll steht.
        ///
        /// WOFUER EINE ZEILE IM PROTOKOLL GUT IST
        /// --------------------------------------
        /// Damit die Aussage dieses Standes nachprüfbar ist, ohne die Brille
        /// aufzusetzen. Im Stapelbetrieb ist diese Zeile der Beleg: Steht
        /// dort null Millimeter, stimmen Kette und abgeleitetes Modell
        /// ueberein, und der Stand zeigt, was er behauptet. Steht dort etwas
        /// anderes, ist eine der beiden Beschreibungen falsch -- und das ist
        /// ein Befund und kein Darstellungsfehler.
        ///
        /// Einmal je Sitzung, nicht je Bild.
        /// </summary>
        private static bool gemeldet;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Anmelden()
        {
            gemeldet = false;

            // Erst abmelden, dann anmelden: Beim zweiten Szenenstart im
            // Editor laeuft diese Methode erneut, und ein zweites Mal
            // angemeldet baute den Stand doppelt.
            FeatureShowcase.Extend -= Aufbauen;
            FeatureShowcase.Extend += Aufbauen;
        }

        private static void Aufbauen(FeatureShowcase schau)
        {
            ShowcaseStation stand = null;
            ShowcaseModel modell = null;
            ForwardKinematicsField feld = null;
            ConventionView ansicht = null;
            FrameDrawer zeichner = null;

            RobotController steuerung = null;
            bool modellAn = true;
            float[] q = null;

            stand = schau.NewStation("URDF versus DH",
                "The same kinematics, two descriptions. <b>Full colours</b> "
                + "are the URDF chain from the model, <b>pale dashed</b> ones "
                + "the derived DH model. The DH frames follow the modified "
                + "convention (Craig): z lies on the joint axis, x on the "
                + "common normal to the next axis.\n\n"
                + "<b>At the flange both show the same frame.</b> The two "
                + "descriptions differ only by two fixed transformations: "
                + "one at the base (URDF base to <b>DH 0</b>) and one at the "
                + "tool (last DH frame to the flange). The DH flange is "
                + "DH 0 · joint rows · tool, and it lands exactly on the URDF "
                + "flange; the readout gives the remaining distance.\n\n"
                + "<b>Two skeletons, two colours.</b> "
                + "<color=#5bbfff>Blue</color> is the URDF chain as the "
                + "model brings it. <color=#ffb377>Orange</color> is the "
                + "derived closed-form DH model. If both coincide, they "
                + "describe the same arm; if they diverge, you see where and "
                + "by how much.\n\n"
                + "<b>Reading the frames:</b> <color=#ff5555>red is x</color>, "
                + "<color=#55dd55>green is y</color>, "
                + "<color=#6688ff>blue is z</color>. These are the real, "
                + "right-handed frames, as in RViz or a textbook: the URDF "
                + "link frames and the DH frames, with z of a DH frame "
                + "pointing along its joint axis in the positive turning "
                + "sense. Each frame carries the "
                + "number of its joint. <b>URDF frames</b> and <b>DH "
                + "frames</b> switch each side on its own, so one description "
                + "can be looked at alone.\n\n"
                + "<b>The table</b> below this board lists the numbers each "
                + "frame is built from, one row per joint; the red row is the "
                + "highlighted joint. The URDF rows are as in the URDF file, "
                + "only in mm and degrees. Pause and recompute one step by "
                + "hand, and <b>Table</b> switches between DH and URDF. "
                + "<b>Helper frames</b> show, pale, where the highlighted "
                + "frame would sit with its joint angle at zero: the fixed "
                + "part of the step. The arc and its label are the angle "
                + "added on top; a positive angle follows the right-hand rule "
                + "about the joint axis (for DH: from x towards y).\n\n"
                + "<b>Grab the tool point</b> and the motion pauses; frames "
                + "and model then follow your hand. <b>Play</b> resumes the "
                + "path. The handle shows the full pose: red, green and blue "
                + "are the real x, y and z axes, the small gripper points its "
                + "fingers where the tool points, the orange finger marks +y. "
                + "Its pale copy sits on the flange; while the robot reaches "
                + "the handle, both coincide in position and rotation.",
                takt: t =>
                {
                    if (modell == null || q == null) return;

                    // ZIEHEN PAUSIERT, PLAY FAEHRT WEITER
                    // -----------------------------------
                    // Befund aus der Brille: *"Draggen des tcp controllers
                    // macht frames und mesh/Modell asynchron"*. Der Griff
                    // schaltet die Steuerung in den Werkzeugpunkt-Modus, und
                    // die loest die Rueckwaertsrechnung; dieser Takt befahl
                    // trotzdem weiter Gelenkwinkel. Zwei Herren, ein Arm.
                    //
                    // Jetzt haelt der Stand an, sobald der Werkzeugpunkt
                    // gezogen wird. Die Rahmen folgen der Steuerung, also
                    // dem Modell. "Play" stellt auf Gelenkmodus zurueck und
                    // spielt die Bahn weiter.
                    if (steuerung != null && !stand.Paused
                        && steuerung.ControlMode == RobotController.Mode.Tcp)
                    {
                        stand.SetPaused(true);
                        stand.Readout("Paused: the tool point is being dragged. "
                                      + "Frames and model now follow the controller. "
                                      + "Play resumes the motion.");
                    }
                    if (stand.Paused) return;

                    Bewegen(modell, q, t);
                    modell.SetDegrees(q);
                    Beschriften(stand, ansicht, feld);
                });

            modell = ShowcaseModel.Place(stand.Stage, Modellname);
            if (modell == null)
            {
                stand.Readout($"<color=#ffb86b>Model {Modellname} missing.</color>  "
                                + ShowcaseRobots.Origin);
                return;
            }

            // Das Modell wird beim Wecken nachgezogen: Ein Stand, der
            // geschlafen hat, steht sonst in der Ruhelage des Physikmotors.
            stand.OnWake(modell.Follow);

            // DER CONTROLLER IST HIER NUR DIE QUELLE
            // --------------------------------------
            // Er steuert nichts: Im Gelenkmodus kehrt sein LateUpdate sofort
            // um. Gebraucht wird er, weil er seit 0.6.2 IKinematicState
            // umsetzt, und das ist der Vertrag, den die Ansichten dieses
            // Moduls erwarten. Vorher musste jedes Projekt dafuer einen
            // eigenen Adapter schreiben.
            steuerung = modell.Instance.GetComponent<RobotController>();
            if (steuerung == null) steuerung = modell.Instance.AddComponent<RobotController>();
            if (!steuerung.IsReady) steuerung.Rebuild();

            if (!steuerung.HasChain)
            {
                stand.Readout("<color=#ff8080>No chain readable from the "
                                + $"model: {steuerung.Problem}</color>");
                return;
            }

            // Nach der Gelenkzahl des Modells und nicht nach der der Kette:
            // SetzenGrad erwartet genau so viele Werte, wie das Modell
            // Kettengelenke zugeordnet hat. Bei einem Modell, dessen Kette
            // der Controller anders liest, waere das Feld sonst zu lang oder
            // zu kurz.
            q = new float[modell.JointCount];

            // DER FLANSCH ALS GEIST
            // ---------------------
            // Befund aus der Brille vom 24.11.: Der Flansch soll dasselbe Bild
            // tragen wie der Ziehgriff, damit man sieht, dass er auch die
            // Drehung trifft. Der Geist folgt in jedem Bild dem Werkzeugpunkt
            // der Kette (RobotController.Tcp), blass und ohne Collider. Beim
            // Ziehen liegen Griff und Geist deckungsgleich, solange der Arm
            // hinkommt.
            PoseGlyph geist = PoseGlyph.Create(stand.Stage, PoseGlyph.GlyphStyle.Ghost,
                                               steuerung.TargetMarkerSize, steuerung.ApproachReal,
                                               name: "Flansch-Geist");
            geist.Follow = steuerung.Tcp;

            // Play nach dem Ziehen: zurueck in den Gelenkmodus, sonst hielte
            // die Rueckwaertsrechnung den Arm am gezogenen Ziel fest.
            stand.PausedChanged += an =>
            {
                if (!an && steuerung != null
                    && steuerung.ControlMode == RobotController.Mode.Tcp)
                    steuerung.SetMode(RobotController.Mode.Joints);
            };

            // Eigenes Kindobjekt je Ansicht, nicht alles auf die Buehne:
            // ConventionView sucht seinen Zeichner am eigenen Objekt, und
            // dessen HideAll loescht alle Kreuze dieses Zeichners. Zwei
            // Ansichten auf einem Zeichner loeschten einander.
            var traeger = new GameObject("Konventionen");
            traeger.transform.SetParent(stand.Stage, false);

            feld = traeger.AddComponent<ForwardKinematicsField>();
            feld.Source = steuerung;
            feld.Rebind();

            zeichner = traeger.AddComponent<FrameDrawer>();

            // Vor der ersten Zeichnung setzen, sonst behalten die Linien die
            // Vorgabe von 3 mm -- in zwei Metern Entfernung ein Haar.
            zeichner.LineWidth = 0.008f;

            // SCHRIFT KLEINER, WEIL HIER ZWEI RAHMEN JE GELENK STEHEN
            // ------------------------------------------------------
            // Befund aus der Brille: *"textgroesse anpassen - aktuell zu
            // gross und dadurch ueberlappend"*.
            //
            // 3,2 war fuer die Staende gewaehlt, die <b>ein</b> Dreibein je
            // Gelenk zeigen. Dieser zeigt <b>zwei</b>, oft nur Zentimeter
            // auseinander, und dazu den Fussrahmen. (Bis zum 24.11. lagen
            // auch die Flanschkreuze mit PairOffset = 4 cm auseinander.) Drei Beschriftungen
            // in 4 cm Abstand ueberlagern sich bei dieser Groesse
            // zwangslaeufig.
            //
            // 2,0 ist die Groesse, bei der zwei Marken 4 cm auseinander noch
            // getrennt stehen. Lesbarkeit kommt hier nicht aus der Schrift,
            // sondern aus der Farbe: x rot, y gruen, z blau, und das
            // abgeleitete Modell blass.
            zeichner.LabelSize = 0.45f;

            ansicht = traeger.AddComponent<ConventionView>();
            ansicht.Field = feld;
            ansicht.Drawer = zeichner;
            ansicht.AxisLength = 0.16f;

            // FLANSCH AUFEINANDER, KEINE MATRIXTAFEL
            // --------------------------------------
            // Befunde aus der Brille vom 24.11.: *"urdf und dh flange weichen
            // ab"* und *"die matrix ..., die einfach nur zeigt, dass urdf und
            // dh passen, ist als nutzer nicht interessant"*. Die Abweichung
            // war der Seitenversatz von je 4 cm (gerechnet: 0,000 mm), also
            // liegen die beiden Flanschkreuze jetzt aufeinander. Die Tafel
            // mit inv(URDF) · DH entsteht nicht mehr; die Zahl steht knapp
            // im Readout.
            ansicht.PairOffset = 0f;
            ansicht.CreatePanel = false;

            stand.AddButton("Next joint", () =>
            {
                ansicht.NextJoint();
                stand.Readout($"Joint {ansicht.SelectedJoint + 1} of "
                                + $"{ansicht.ComparableJoints} highlighted.");
            });

            stand.AddButton("URDF frames on/off", () =>
                ansicht.ShowChainFrames = !ansicht.ShowChainFrames);
            stand.AddButton("DH frames on/off", () =>
                ansicht.ShowModelFrames = !ansicht.ShowModelFrames);

            stand.AddButton("Model on/off", () =>
            {
                modellAn = !modellAn;
                modell.Visible(modellAn);
            });

            // Tafel mit einer Zeile je Gelenk, unter der Erklaerung.
            ConventionTable tabelle = ConventionTable.Create(stand, ansicht);
            // Zwei Zeilen: Die Tabelle bricht nicht selbst um (Spalten).
            tabelle.NegativeD1Note =
                "z<sub>0</sub> points down as in the KUKA URDF (axis 0 0 -1), hence "
                + "d<sub>1</sub> is negative.\nTextbooks often point z<sub>0</sub> up: "
                + "d<sub>1</sub> = +400 mm and A1 turns the other way.";

            // Knoepfe 6 und 7 (mit Pause): Tabelle und Hilfsrahmen.
            Button tabellenKnopf = stand.AddButton("Table: DH", null);
            tabellenKnopf.onClick.AddListener(() =>
            {
                tabelle.Toggle();
                ShowcaseStyle.SetButtonLabel(tabellenKnopf,
                    tabelle.ShowDh ? "Table: DH" : "Table: URDF");
            });

            Button hilfsKnopf = stand.AddButton("Helper frames: off", null);
            hilfsKnopf.onClick.AddListener(() =>
            {
                ansicht.ShowHelperFrames = !ansicht.ShowHelperFrames;
                ShowcaseStyle.SetButtonLabel(hilfsKnopf, ansicht.ShowHelperFrames
                    ? "Helper frames: on" : "Helper frames: off");
                ShowcaseStyle.SetButtonLit(hilfsKnopf, ansicht.ShowHelperFrames);
            });
        }

        /// <summary>
        /// Eine ruhige Bewegung innerhalb der Grenzen, die das Modell selbst
        /// nennt.
        ///
        /// Die Grenzen kommen aus den Antrieben und nicht aus einer Tabelle:
        /// Dieser Stand soll an jedem Roboter laufen, den die Schau findet,
        /// und eine eingetragene KR-10-Tabelle waere genau die Art
        /// Festschreibung, gegen die dieses Modul argumentiert.
        /// </summary>
        private static void Bewegen(ShowcaseModel modell, float[] q, float t)
        {
            for (int i = 0; i < q.Length; i++)
            {
                float wert = Mathf.Sin(t * 0.25f + i * 1.1f) * 40f;

                IJointActuator antrieb = modell.Actuator(i);
                if (antrieb != null && antrieb.HasLimits)
                {
                    wert = Mathf.Clamp(wert,
                                       antrieb.Lower * Mathf.Rad2Deg,
                                       antrieb.Upper * Mathf.Rad2Deg);
                }

                q[i] = wert;
            }
        }

        /// <summary>
        /// Schreibt auf die Tafel, was die Ansicht gemessen hat.
        ///
        /// Die Zahlen sind nicht Beiwerk, sondern die Aussage: Null
        /// Millimeter und null Grad heisst, dass beide Beschreibungen
        /// denselben Arm beschreiben.
        /// </summary>
        private static void Beschriften(ShowcaseStation stand, ConventionView ansicht,
                                        ForwardKinematicsField feld)
        {
            if (stand == null || ansicht == null || feld == null) return;

            if (!feld.IsReady)
            {
                stand.Readout($"<color=#ffb86b>{feld.Problem ?? "No chain read yet."}</color>");
                return;
            }

            if (!ansicht.HasModel)
            {
                stand.Readout("<color=#ffb86b>No closed-form model "
                                + $"derivable.</color>  {ansicht.Verdict}");
                return;
            }

            if (!gemeldet)
            {
                gemeldet = true;
                Debug.Log($"[Conventions] Flange: "
                          + $"{ansicht.FlangeDistance * 1000f:F3} mm, "
                          + $"{ansicht.FlangeAngle:F3} degrees.  Largest "
                          + $"frame distance along the way: "
                          + $"{ansicht.MaxJointDistance * 1000f:F1} mm over "
                          + $"{ansicht.ComparableJoints} joints.  "
                          + (ansicht.Dh != null
                              ? $"DH table check: {ansicht.Dh.CheckDistance * 1000f:F3} mm, "
                                + $"{ansicht.Dh.CheckAngle:F3} degrees.  "
                              : "No DH table.  ")
                          + $"{ansicht.Verdict}");
            }

            // DIE BEIDEN ZAHLEN SIND DER GANZE STAND
            // --------------------------------------
            // Links die Abweichung am Werkzeug: null. Rechts die groesste
            // Abweichung unterwegs: zweistellige Zentimeter. Zusammen sind
            // sie der Satz, den dieser Stand zeigen soll -- unterwegs
            // verschieden, am Ende gleich.
            string farbe = ansicht.FlangeDistance < 0.001f ? "#9fe8b0" : "#ffd34d";
            stand.Readout(
                $"Flange: <color={farbe}>{ansicht.FlangeDistance * 1000f:F2} mm</color>, "
                + $"<color={farbe}>{ansicht.FlangeAngle:F2}°</color>."
                + $"   Joint {ansicht.SelectedJoint + 1}: "
                + $"<color=#ffd34d>{ansicht.SelectedJointDistance * 1000f:F0} mm</color>, "
                + $"<color=#ffd34d>{ansicht.SelectedJointAngle:F0}°</color>"
                + $"   (largest distance along the way "
                + $"{ansicht.MaxJointDistance * 1000f:F0} mm)"
                + $"\n{ansicht.Verdict}");
        }
    }
}
