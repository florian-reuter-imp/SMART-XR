using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SmartXR.Blocks;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using SmartXR.Kinematics.Labels;
using SmartXR.Kinematics.Visuals;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Baut eine Reihe von Staenden auf, von denen jeder **ein** Stueck der
    /// Pakete vorfuehrt, und zwar im Betrieb und nicht als Bild.
    ///
    /// WOZU
    /// ----
    /// Damit man in einem Durchgang sieht, was die Bibliothek kann, ohne eine
    /// Szene zu suchen, in der es zufaellig eingebaut ist. Jeder Stand steht
    /// fuer sich: Faellt einer aus, laufen die anderen weiter.
    ///
    /// Alles wird **im Code erzeugt**, nichts liegt in der Szenendatei. Das
    /// ist Absicht und hat an diesem Projekt einen konkreten Anlass: Eine
    /// Szene, die Objekte ueber GUIDs an Skripte bindet, verliert diese
    /// Bindung, sobald ein Skript den Ordner wechselt. Genau das ist hier am
    /// 20.10. passiert, als drei Zeichenhilfen ins Paket wanderten und Szene 3
    /// still auseinanderfiel. Was im Code steht, kann so nicht brechen: Ein
    /// Umbenennen faellt beim Uebersetzen auf, nicht beim Aufsetzen der
    /// Brille.
    ///
    /// MASSE
    /// -----
    /// Staende auf einem Ring, alle <see cref="ShowcaseStation.Spacing"/>
    /// Meter einer, mit Blick nach innen; alles Sehenswerte zwischen 1,0 und
    /// 2,0 m ueber dem Boden, Tafeln 0,8 x 0,5 m mit 4 bis 6 cm Schrift. Die
    /// Regeln stehen in <see cref="ShowcaseStyle"/> und
    /// <see cref="ShowcaseStation"/>.
    /// </summary>
    public sealed class FeatureShowcase : MonoBehaviour
    {
        [Tooltip("Speed of the demonstrations. 1 is leisurely.")]
        public float Tempo = 1f;

        /// <summary>
        /// Masse eines mittelgrossen Sechsachsers. Dieselben sieben Zahlen
        /// wie in den Tests des Pakets, damit man Gesehenes und Gemessenes
        /// nebeneinanderlegen kann.
        /// </summary>
        private static readonly OpwParameters Masse = new OpwParameters
        {
            a1 = 0.025f, a2 = -0.035f, b = 0f,
            c1 = 0.4f, c2 = 0.56f, c3 = 0.515f, c4 = 0.08f
        };

        /// <summary>
        /// Ein Stand mit allem, was er zum Leben braucht.
        ///
        /// WARUM NUR EINER LAEUFT
        /// ----------------------
        /// Weil mehrere Staende sonst um dieselben Dinge streiten: um die
        /// Eingabekarte, um den zuletzt angemeldeten Roboter, um die
        /// Verbindung nach ROS. Zehn gleichzeitig aktive Vorfuehrungen sind
        /// nicht zehnmal so lehrreich, sondern ein Durcheinander.
        ///
        /// Entschieden wird ueber <b>Naehe</b> und nicht ueber einen Knopf.
        /// Das ist der einzige Weg, der die Eingabekarte gar nicht erst
        /// belegt: Man geht hin, und der Stand wacht auf. In der Brille ist
        /// das ohnehin die natuerliche Geste.
        /// </summary>
        private sealed class Stand
        {
            public ShowcaseStation Station;
            public Action<float> Tick;
            public Action Wake;
            public Action Sleep;
            public bool Active;

            /// <summary>Der Baustein des Standes, auf seiner Wurzel. Er sperrt die Buehne, solange der Stand schlaeft.</summary>
            public FeatureBlock Block;

            /// <summary>Die Naehe-Aktivierung des Standes, oder null, wenn jemand sie entfernt hat.</summary>
            public ShowcaseActivation Activation;

            /// <summary>Ob der Stand wach sein soll: was sein Baustein sagt.</summary>
            public bool Wanted
            {
                get
                {
                    if (Block != null) return Block.IsActive;
                    return Activation == null || Activation.Wanted;
                }
            }

            /// <summary>
            /// Angehalten: Der Takt bekommt weiter seine Zeit, aber die
            /// steht still.
            ///
            /// Angehalten wird ueber die <b>Zeit</b> und nicht ueber ein
            /// uebersprungenes Update. Das ist der Unterschied zwischen
            /// „eingefroren" und „aus": Ein Stand, dessen Takt gar nicht mehr
            /// laeuft, schreibt auch keine Messwerte mehr und sieht aus, als
            /// haette er sich aufgehaengt. So bleibt alles stehen und
            /// trotzdem lesbar.
            /// </summary>
            public bool Paused;
            public float DwellTime;
            public float Offset;

            /// <summary>
            /// Sortierschluessel innerhalb der Anmeldungen. Gleiche Werte
            /// werden nach Titel sortiert, damit die Reihenfolge auch ohne
            /// Zutun festliegt.
            /// </summary>
            public int Order;

            public float LocalTime(float jetzt)
            {
                if (Paused) return DwellTime;
                DwellTime = jetzt - Offset;
                return DwellTime;
            }

            public void Toggle()
            {
                Paused = !Paused;
                if (!Paused) Offset = Time.time - DwellTime;
            }
        }

        /// <summary>
        /// Bis zu welchem Abstand ein Stand als besucht gilt. Etwas mehr als
        /// der halbe Standabstand, damit zwischen zwei Staenden immer genau
        /// einer gewinnt und nicht beide ruhen.
        /// </summary>
        private const float Reichweite = ShowcaseStation.Spacing * 0.6f;

        // joint_a1..a6 from the KR10 R1100 sixx URDF, in radians.

        /// <summary>
        /// Die Bahn des Zweigstandes, gefunden am 11.11. durch
        /// <see cref="BesteZweigbahn"/>.
        ///
        /// Die Zahlen hinter den Werten sind das Ergebnis der Suche und
        /// stehen hier als Beleg: Auf dieser Bahn sind an jeder Stelle
        /// mindestens zwei von acht Zweigen fahrbar, im Mittel
        /// 3,9. Mehr war mit den Gelenkgrenzen des KR 10 nicht zu
        /// erreichen, und das ist kein Mangel der Suche: Achse 2 laesst nur
        /// -190 bis 45 Grad zu, Achse 5 nur plus/minus 120, und damit sind
        /// einige der acht Haltungen an einer gegebenen Lage einfach nicht
        /// fahrbar. Genau das soll der Stand ja zeigen.
        /// </summary>
        private static readonly Zweigbahn FesteZweigbahn = new Zweigbahn
        {
            // Gesucht am 11.11. ueber Mitte, Radius, Hoehe, Neigung und
            // Rollung (18816 Kreise, 32 Proben je Kreis): Erst ein Kreis
            // neben der Saeule laesst vier Haltungen ueberall zu. Ueber der
            // Saeule waren es nie mehr als zwei, weil Schulter hinten A1 um
            // 180 Grad dreht und A1 bei 170 endet. Mehr als vier gab es
            // nirgends, siehe das Protokoll der Suche und den Tafeltext.
            CenterX = -0.75f,
            CenterZ = 0f,
            Radius = 0.25f,
            Height = 0.15f,
            Tilt = 0.96f,
            RollAngle = 0f,
            Worst = 4,
            Mean = 4.7f,
        };

        /// <summary>
        /// Auf true gesetzt sucht die Schau die Zweigbahn beim Aufbauen neu
        /// und schreibt sie ins Protokoll, statt die feste zu nehmen.
        ///
        /// Fuer den Test und fuer den Fall, dass sich die Kennwerte oder die
        /// Gelenkgrenzen aendern: Dann ist die feste Bahn eine Behauptung
        /// ueber einen Roboter, den es nicht mehr gibt.
        /// </summary>
        public static bool BranchSearch;

        internal static readonly float[] Kr10UntereGrenzen =
        {
            -2.9670597f, -3.3161256f, -2.0943951f,
            -3.2288591f, -2.0943951f, -6.1086524f
        };

        internal static readonly float[] Kr10ObereGrenzen =
        {
            2.9670597f, 0.7853982f, 2.7227136f,
            3.2288591f, 2.0943951f, 6.1086524f
        };

        /// <summary>
        /// Legt den Rechenrahmen des Roboters um einen Loeser: Was
        /// hereinkommt und herausgeht, ist im Rahmen des Standes.
        ///
        /// Vorher hiess das <c>UnityUpKinematics</c> und drehte fest um
        /// -90 Grad, also „Z oben nach Y oben". Seit das Modell die Wahrheit
        /// ist, kommt der Rahmen aus der Ableitung und ist keine saubere
        /// Vierteldrehung mehr. Die Drehung steckt in
        /// <see cref="ShowcaseChain.RobotFrame"/>, damit Skelett und
        /// Loeser dieselbe benutzen.
        /// </summary>
        internal sealed class RahmenKinematik : IRobotKinematics
        {
            private readonly IRobotKinematics roboter;

            public RahmenKinematik(IRobotKinematics roboter) => this.roboter = roboter;
            public string TypeName => roboter.TypeName;
            public int JointCount => roboter.JointCount;
            public int SolutionCount => roboter.SolutionCount;

            public Pose Forward(float[] joints)
                => ShowcaseChain.RobotPoseToUnity(roboter.Forward(joints));

            public int SolveAll(Pose target, IkSolution[] results)
                => roboter.SolveAll(ShowcaseChain.UnityPoseToRobot(target), results);
        }

        private readonly List<Stand> staende = new List<Stand>();

        /// <summary>
        /// Die angemeldeten Staende in Ringfolge. Zum Lesen, etwa fuer Tests,
        /// die einen bestimmten Stand wecken und bedienen.
        /// </summary>
        public IReadOnlyList<ShowcaseStation> Stations
        {
            get
            {
                var liste = new List<ShowcaseStation>(staende.Count);
                foreach (Stand s in staende) liste.Add(s.Station);
                return liste;
            }
        }

        private SerialChain kette;
        private IRobotKinematics roboter;

        /// <summary>
        /// Derselbe Loeser ohne die Rahmenumrechnung, im Loeserrahmen. Fuer
        /// das, was nur OPW kennt, etwa den Handgelenkmittelpunkt.
        /// </summary>
        private OpwRobot opw;

        private void Start()
        {
            // DIE SCHAU SPRICHT ENGLISCH, ALSO AUCH IHRE ZAHLEN
            // -------------------------------------------------
            // Jede Formatierung ohne Kultur richtet sich nach der Sprache des
            // Rechners. Auf einem deutschen Windows standen damit Kommas in
            // englischen Saetzen: "0,535 m", "59,7°". Im Bildtest vom 11.11.
            // war das auf jeder Tafel zu sehen. Die unveraenderliche Kultur
            // gilt fuer das ganze Programm; das ist gewollt, denn die
            // Lehrszenen sprechen dieselbe Sprache.
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            ShowcaseChain.ResetFrames();

            // Geteilte Dinge (der ROS-Arm) bekommt der wache Stand. Die
            // vorige Politik kommt beim Zerstoeren zurueck.
            vorigePolitik = ResourceArbiter.Policy;
            politik = new ShowcasePolicy(Contains);
            ResourceArbiter.Policy = politik;

            // Abstands- und Zonen-Aktivierungen anderer Bausteine in dieser
            // Szene messen gegen denselben Betrachter wie die Schau.
            vorigerBetrachter = BlockViewer.Provider;
            BlockViewer.Provider = () => ShowcaseRig.Viewer;

            // Zuerst der Betrachter: Ohne Kamera weckt die Schau immer
            // denselben Stand, und das sieht aus wie ein Fehler im Ring.
            ShowcaseRig.Ensure(transform);

            Bedienbarkeit();
            OpwParameters kennwerte = KennwerteAusDemModell();

            kette = OpwChain.Build(kennwerte);
            for (int i = 0; i < kette.Dof; i++)
            {
                ChainJoint joint = kette.Joints[i];
                joint.Lower = Kr10UntereGrenzen[i];
                joint.Upper = Kr10ObereGrenzen[i];
                kette.Joints[i] = joint;
            }
            opw = new OpwRobot(kennwerte);
            roboter = new RahmenKinematik(opw);

            // Sucht die beigelegten Robotermodelle. Laeuft nebenher: Kein
            // Stand wartet darauf, weil keiner sie braucht. Wer sie benutzen
            // will, haengt sich an ShowcaseRobots.Geladen.
            StartCoroutine(ShowcaseRobots.Load());

            Boden();

            int n = 0;
            StandVorwaerts(n++);
            StandRueckwaerts(n++);
            StandKonfigurationen(n++);
            StandJacobi(n++);
            StandNachgiebigkeit(n++);
            StandSingularitaeten(n++);
            StandArbeitsraum(n++);
            StandFuenfachser(n++);
            StandMatrixtafel(n++);
            StandVektoren(n++);

            naechsteNummer = n;
            int eigene = n;
            Extend?.Invoke(this);
            SzenenInhalte();
            Ordnen(eigene);

            Debug.Log($"[Showcase] {naechsteNummer} stations on the ring, "
                      + $"{ShowcaseStation.Slots} slots, radius "
                      + $"{ShowcaseStation.Radius:F1} m, spacing "
                      + $"{ShowcaseStation.Spacing} m.");

            // Lieber eine Warnung als zwei Staende, die ineinander stehen:
            // Der Ring laeuft bei Platz Plaetze wieder bei 0 los, und das
            // sieht in der Brille wie ein Darstellungsfehler aus.
            if (naechsteNummer > ShowcaseStation.Slots)
                Debug.LogWarning($"[Showcase] {naechsteNummer} stations on only "
                                 + $"{ShowcaseStation.Slots} slots: the ring wraps "
                                 + "around and stations overlap. "
                                 + "Raise ShowcaseStation.Slots.");
        }


        /// <summary>
        /// Sorgt dafuer, dass die Knoepfe der Schau ueberhaupt gedrueckt
        /// werden koennen.
        ///
        /// WAS AM 10.11. FEHLTE
        /// --------------------
        /// Alles. Die Szene der Schau enthielt das XR-Rig und sonst nur ein
        /// Licht: <b>kein EventSystem</b>. Ohne das verarbeitet uGUI keinen
        /// einzigen Zeiger, weder einen Strahl aus der Brille noch die Maus
        /// am Schreibtisch. Jeder Knopf an jedem Stand war eine Attrappe,
        /// und das sieht man dem Code nicht an: Die Knoepfe stehen da, ihre
        /// Zuhoerer haengen dran, nur ruft sie niemand.
        ///
        /// Dazu kommt das Eingabemodul. Die Toolkit bringt ein eigenes mit,
        /// <c>XRUIInputModule</c>, und nur dieses spricht mit den
        /// Interaktoren des Rigs. Das gewoehnliche
        /// <c>StandaloneInputModule</c> kennt sie nicht.
        ///
        /// WARUM IM CODE UND NICHT IN DER SZENE
        /// ------------------------------------
        /// Weil die Schau ein Paket ist und in fremden Szenen landen soll.
        /// Ein Stand, der nur in einer bestimmten Szene bedienbar ist, ist
        /// eine Falle fuer jeden, der ihn woanders einbaut. Liegt schon ein
        /// EventSystem da, bleibt es unangetastet.
        /// </summary>
        private void Bedienbarkeit()
        {
            // Kein ??: Ein zerstoertes Unity-Objekt ist nicht null, sondern
            // tut nur so, und ?? sieht das nicht. == schon.
            EventSystem vorhanden = EventSystem.current;
            if (vorhanden == null)
                vorhanden = FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);

            if (vorhanden != null)
            {
                Debug.Log($"[Showcase] EventSystem '{vorhanden.name}' was already there.");
                return;
            }

            var go = new GameObject("EventSystem", typeof(EventSystem));

            // Das Modul der Toolkit, wenn sie beiliegt. Ueber Reflexion, weil
            // dieses Paket sie nicht referenzieren soll: siehe
            // ShowcaseStyle.XrStrahlenEmpfangen.
            System.Type modul = ShowcaseStyle.XriType(
                "UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule");
            if (modul != null)
            {
                go.AddComponent(modul);
                Debug.Log("[Showcase] EventSystem created, with XRUIInputModule.");
                return;
            }

            // Ohne Toolkit das Modul des neuen Eingabesystems, und ohne
            // beides gar keines: Dann laeuft die Schau als Schaustueck
            // weiter, nur ohne Knoepfe.
            System.Type ersatz = System.Type.GetType(
                "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (ersatz != null)
            {
                go.AddComponent(ersatz);
                Debug.Log("[Showcase] EventSystem created, with InputSystemUIInputModule "
                          + "(no XR Interaction Toolkit found).");
                return;
            }

            Debug.LogWarning("[Showcase] EventSystem created, but no input module "
                             + "found. The stations' buttons stay mute.");
        }

        /// <summary>
        /// Wird gerufen, nachdem die eigenen Staende stehen. Wer von aussen
        /// welche beisteuern will, haengt sich hier ein.
        ///
        /// WOZU DER UMWEG
        /// --------------
        /// Diese Assembly gehoert zur Bibliothek und darf deshalb nichts aus
        /// dem Anwendungsprojekt kennen: Eine asmdef kann <c>Assembly-CSharp</c>
        /// gar nicht referenzieren, die Abhaengigkeit laeuft andersherum.
        ///
        /// Die Vorfuehrungen zu Roboterbibliothek, Bahnplanung und ROS
        /// brauchen aber genau diesen Projektcode. Statt die Schau dorthin zu
        /// verschieben und ihre Gates aufzugeben, melden sich die Staende von
        /// dort hier an. Die Bibliothek bleibt eigenstaendig, und das Projekt
        /// legt oben drauf, was nur es weiss.
        /// </summary>
        public static event Action<FeatureShowcase> Extend;

        private int naechsteNummer;

        /// <summary>
        /// Legt einen weiteren Stand an und meldet ihn gleich an. Fuer
        /// Erweiterungen aus dem Anwendungsprojekt.
        /// </summary>
        public ShowcaseStation NewStation(string titel, string erklaerung,
                                          Action<float> takt,
                                          Action anschalten = null,
                                          Action abschalten = null,
                                          int order = 0)
        {
            var stand = new ShowcaseStation(transform, naechsteNummer++, titel, erklaerung);
            Anmelden(stand, takt, anschalten, abschalten, order);
            return stand;
        }

        /// <summary>
        /// Holt die Staende herein, die als Objekt <b>in der Szene</b>
        /// liegen, und gibt jedem einen Platz auf dem Ring.
        ///
        /// WARUM GESUCHT UND NICHT ANGEMELDET
        /// ----------------------------------
        /// Weil die Reihenfolge von <c>Start</c> zwischen Komponenten nicht
        /// zugesichert ist. Meldete sich jeder Szenenstand selbst an, haette
        /// er manchmal Glueck und manchmal nicht, je nachdem, wer zuerst
        /// aufgerufen wird. Hier ist der Zeitpunkt eindeutig: nachdem die
        /// eigenen Staende stehen und das Projekt seine angehaengt hat.
        ///
        /// Sortiert wird nach <see cref="ShowcaseSceneContent.Order"/>
        /// und dann nach Namen, damit derselbe Stand immer auf demselben
        /// Platz landet. <c>FindObjectsByType</c> sagt ueber seine Reihenfolge
        /// nichts zu.
        /// </summary>
        private void SzenenInhalte()
        {
            ShowcaseSceneContent[] gefunden = FindObjectsByType<ShowcaseSceneContent>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            System.Array.Sort(gefunden, (a, b) =>
            {
                int r = a.Order.CompareTo(b.Order);
                return r != 0 ? r : string.CompareOrdinal(a.name, b.name);
            });

            foreach (ShowcaseSceneContent inhalt in gefunden) inhalt.AttachTo(this);

            if (gefunden.Length > 0)
                Debug.Log($"[Showcase] {gefunden.Length} station(s) from the scene.");
        }

        /// <summary>
        /// Legt einen Stand an, dessen Inhalt aus der Szene kommt.
        ///
        /// Der Inhalt wandert unter die Buehne und bekommt dort die
        /// Nulllage: Gestellt wird er von der Schau, damit alle Staende
        /// gleich stehen. Was er in der Szene fuer eine Lage hatte, war nur
        /// zum Bearbeiten da.
        /// </summary>
        internal ShowcaseStation StationFromScene(ShowcaseSceneContent inhalt)
        {
            var stand = new ShowcaseStation(transform, naechsteNummer++,
                                            inhalt.Title, inhalt.Explanation);

            inhalt.transform.SetParent(stand.Stage, false);
            inhalt.transform.localPosition = Vector3.zero;
            inhalt.transform.localRotation = Quaternion.identity;
            inhalt.Anchor();

            // Kein Takt: Ein Szenenstand bringt sein Verhalten selbst mit.
            // Deshalb bekommt er auch keinen Anhalteknopf, der nichts
            // anhalten wuerde. Sein Sortierschluessel ist der, den er in der
            // Szene traegt.
            Anmelden(stand, null, order: inhalt.Order);
            return stand;
        }

        /// <summary>
        /// Gerufen, wenn die Schau zerstoert wird. Fuer Staende, die sich an
        /// statische Ereignisse gehaengt haben (etwa
        /// VisualMaterial.FramesInFrontChanged) und sich wieder abmelden muessen.
        /// </summary>
        private event Action OnDestroyed;

        /// <summary>Name der Einstellung "Frames in front" beim Vermittler (<see cref="ResourceKey.Setting"/>).</summary>
        public const string FramesInFrontSetting = "framesInFront";

        /// <summary>
        /// Prioritaet, mit der die Schau die Bedienorte globaler Einstellungen
        /// beansprucht: ueber Bausteinen mit Vorgabe 0, damit die Schalter an
        /// Stand 0 bleiben.
        /// </summary>
        public const int SettingsPriority = 1;

        /// <summary>
        /// Der Besitzer der Bedienorte globaler Einstellungen. Kein Stand: Der
        /// Schalter soll auch an einem schlafenden Stand 0 stehen bleiben, und
        /// die Schau-Politik erteilt Staenden nur, solange sie wach sind.
        /// </summary>
        public IResourceOwner Settings => einstellungen ?? (einstellungen = new NamedOwner("Showcase settings"));
        private IResourceOwner einstellungen;

        private IArbiterPolicy vorigePolitik;
        private ShowcasePolicy politik;
        private Func<Transform> vorigerBetrachter;
        private readonly List<ShowcaseActivation> aktivierungen = new List<ShowcaseActivation>();

        /// <summary>Ob dieser Stand zu dieser Schau gehoert.</summary>
        public bool Contains(ShowcaseStation station)
        {
            foreach (Stand s in staende)
                if (s.Station == station) return true;
            return false;
        }

        private void OnDestroy()
        {
            OnDestroyed?.Invoke();
            foreach (Stand s in staende) ResourceArbiter.ReleaseAll(s.Station);
            if (politik != null && ResourceArbiter.Policy == politik)
                ResourceArbiter.Policy = vorigePolitik;
            BlockViewer.Provider = vorigerBetrachter;
        }

        private void Update()
        {
            // Der zweite Fall aus ShowcaseRig: Ein Rig, das erst nach dem
            // Start geladen wird. Der Aufruf kostet nichts, solange keines
            // kommt, denn er liest zuerst nur die Zahl der Kameras.
            ShowcaseRig.Rescan();

            // Wer wach sein soll, sagen die Aktivierungen der Staende
            // (ShowcaseActivation, die Naehe-Regel von frueher) ueber ihre
            // Bausteine. Erst schlafen die, die nicht mehr wollen, dann wachen
            // die neuen auf: So gibt der alte Stand seine Dinge ab, bevor der
            // neue sie will.
            aktivierungen.Clear();
            foreach (Stand st in staende) aktivierungen.Add(st.Activation);
            ShowcaseActivation.Choose(aktivierungen, ShowcaseRig.Viewer, Reichweite);

            bool gewechselt = false;
            foreach (Stand st in staende)
            {
                if (!st.Active || st.Wanted) continue;
                st.Active = false;
                st.Sleep?.Invoke();
                st.Station.Sleep();
                // Was der Stand vergessen hat freizugeben, gibt die Schau frei.
                ResourceArbiter.ReleaseAll(st.Station);
                gewechselt = true;
            }
            foreach (Stand st in staende)
            {
                if (st.Active || !st.Wanted) continue;
                st.Active = true;
                st.Station.Wake();
                st.Wake?.Invoke();
                gewechselt = true;
            }
            // Die Politik haengt am wachen Stand: neu entscheiden.
            if (gewechselt) ResourceArbiter.Reevaluate();

            float jetzt = Time.time * Tempo;
            foreach (Stand st in staende)
                if (st.Active) st.Tick?.Invoke(st.LocalTime(jetzt));
        }

        /// <summary>Meldet einen Stand an. Ohne das laeuft er nie.</summary>
        /// <summary>
        /// Bringt die angemeldeten Staende in eine festliegende Reihenfolge.
        ///
        /// WARUM DAS NOETIG IST
        /// --------------------
        /// Die ersten <paramref name="eigene"/> Staende baut die Schau
        /// selbst, in fester Folge. Alles danach meldet sich ueber
        /// <see cref="Extend"/> an, und wer zuerst anmeldet, haengt davon ab,
        /// in welcher Folge Unity die Assemblies laedt. Zugesichert ist das
        /// nicht. Derselbe Stand landete damit heute auf Platz 13 und morgen
        /// auf Platz 10, und ein Bild aus der Brille passte zu keinem
        /// zweiten.
        ///
        /// Sortiert wird nach dem Schluessel und dann nach Titel. Der Titel
        /// ist der Teil, der auch ohne Zutun festliegt: Zwei Staende mit
        /// gleichem Schluessel und gleichem Titel waeren ohnehin derselbe.
        /// </summary>
        private void Ordnen(int eigene)
        {
            if (staende.Count <= eigene) return;

            List<Stand> spaeter = staende.GetRange(eigene, staende.Count - eigene);
            spaeter.Sort((a, b) =>
            {
                int r = a.Order.CompareTo(b.Order);
                return r != 0 ? r
                    : string.CompareOrdinal(a.Station.Title, b.Station.Title);
            });

            for (int i = 0; i < spaeter.Count; i++)
            {
                spaeter[i].Station.MoveToSlot(eigene + i);
                staende[eigene + i] = spaeter[i];
            }

            var namen = new List<string>();
            foreach (Stand s in spaeter) namen.Add(s.Station.Root.name);
            Debug.Log($"[Showcase] Order fixed: {string.Join(", ", namen)}");
        }


        private void Anmelden(ShowcaseStation station, Action<float> takt,
                              Action anschalten = null, Action abschalten = null,
                              int order = 0)
        {
            var stand = new Stand
            {
                Station = station,
                Tick = takt,
                Wake = anschalten,
                Sleep = abschalten,
                Order = order,
            };
            staende.Add(stand);

            // Erst die Aktivierung, dann der Baustein: Er findet sie beim
            // Einschalten und beginnt inaktiv, die Buehne gesperrt.
            stand.Activation = station.Root.gameObject.AddComponent<ShowcaseActivation>();
            stand.Activation.Station = station;
            stand.Block = station.Root.gameObject.AddComponent<FeatureBlock>();
            stand.Block.DisplayName = station.Title;
            stand.Block.ClaimsAs = station;
            stand.Block.InputRoot = station.Stage;

            // Jeder Stand mit einem Takt bekommt denselben ersten Knopf. Das
            // ist keine Bequemlichkeit: Eine laufende Vorfuehrung in Ruhe
            // ansehen zu koennen, ist bei allen zehn dieselbe Not, und zehnmal
            // dieselbe Zeile zu schreiben waere zehnmal die Gelegenheit, sie
            // verschieden zu nennen.
            if (takt != null)
            {
                // Knopf und Station teilen sich den Zustand. Ein Stand, der
                // von sich aus anhalten muss (etwa weil sein Werkzeugpunkt
                // gezogen wird), ruft station.SetPaused(true), und der Knopf
                // zeigt dann "Play". Umgekehrt stellt der Knopf ueber die
                // Station um, und wer sich angemeldet hat, erfaehrt es.
                Button knopf = station.AddButton("Pause", null);
                knopf.onClick.AddListener(() => station.SetPaused(!station.Paused));
                station.PausedChanged += an =>
                {
                    if (stand.Paused != an) stand.Toggle();
                    ShowcaseStyle.SetButtonLabel(knopf, an ? "Play" : "Pause");
                };
            }

            // Jede Tafel als Compositor-Ebene anbieten (BoardLayerHook). Ob sie
            // eine wird, entscheidet die Schicht: nur an einem wachen Stand und
            // nur, wenn es Ebenen gibt oder jemand sie verlangt.
            BoardLayerHook.Melden(new BoardLayerHook(station, this, station.Board));

            station.Sleep();
        }


        /// <summary>
        /// Holt die Kennwerte aus dem <b>Modell</b>, wenn eines beiliegt,
        /// und sonst aus <see cref="Masse"/>.
        ///
        /// DAS MODELL IST DIE WAHRHEIT
        /// ---------------------------
        /// Diese Entscheidung loest ein Problem, das
        /// mit einer Zuordnungstabelle nicht zu loesen war: Skelett und
        /// Modell lagen 1,4 m auseinander, weil die Schau aus sieben Zahlen
        /// einen Roboter baute, den es so nicht gibt. Nullpunkte,
        /// Drehrichtungen und der Fussrahmen des importierten Modells waren
        /// alle anders.
        ///
        /// Jetzt kommt alles aus einer Quelle: <see cref="OpwFromChain"/>
        /// liest die Kette des Modells und leitet daraus die sieben Laengen,
        /// die Vorzeichen, die Nullpunkte, den Fussrahmen und den
        /// Werkzeugrahmen ab. Stimmt die Gegenrechnung, rechnet die Schau
        /// damit, und Skelett und Modell koennen nicht auseinanderlaufen.
        ///
        /// WARUM DIE GEGENRECHNUNG DARUEBER ENTSCHEIDET
        /// --------------------------------------------
        /// <c>OpwDerivation.Usable</c> steht erst nach einer Probe fest, in
        /// der das abgeleitete Modell gegen die Kette vorwaerts gerechnet
        /// wird. Schlaegt sie fehl, bleibt es bei den eingetragenen Werten:
        /// Dann sieht man wieder zwei Roboter, aber kein falsches Ergebnis.
        /// </summary>
        internal static OpwParameters KennwerteAusDemModell()
        {
            OpwDerivation d = ShowcaseRobots.DeriveParameters(Sechsachser);
            if (d == null) return Masse;

            if (!d.Usable)
            {
                Debug.LogWarning($"[Showcase] No closed-form solution could be "
                                 + $"derived from '{Sechsachser}': {d.Verdict} "
                                 + "Keeping the stored parameters.");
                return Masse;
            }

            // BEIDE brauchen d.Base. Die erste Lesart war falsch:
            //
            // Die Spalten der Rechenprobe waren verwechselt, und daraus
            // daraus geschlossen, das Skelett brauche keinen Rahmen. Der
            // Play-Modus-Test hat es widerlegt: Achse 1 stand im Modell
            // senkrecht und in der Kette waagerecht, 90 Grad daneben.
            //
            // Der Grund ist einfach: OpwChain.Build baut immer eine
            // Z-oben-Kette ("in der Ruhelage zeigt der Oberarm nach +z"),
            // egal welche Kennwerte man hineingibt. d.Base ist genau die
            // Drehung, die diese Kette auf das Modell legt.
            ShowcaseChain.RobotFrame = d.Base;
            ShowcaseChain.SolverBase = d.Base;
            ShowcaseChain.ToolFrame = d.Tool;

            Debug.Log($"[Showcase] Parameters derived from '{Sechsachser}'. {d.Verdict}");
            return d.Parameters;
        }

        // --- Umgebung -------------------------------------------------------

        private void Boden()
        {
            GameObject boden = GameObject.CreatePrimitive(PrimitiveType.Plane);
            boden.name = "Boden";
            boden.transform.SetParent(transform, false);
            // Gross genug fuer den ganzen Ring plus Rand: Die Plane ist 10 m
            // breit, gebraucht werden 2 * (Radius + 4) Meter.
            //
            // Die Plane bleibt eine Plane und wird keine Scheibe, obwohl eine
            // Scheibe runder zum Ring passt. Der Grund ist ihr Collider: Die
            // Plane bringt einen Mesh Collider mit, auf dem die Fortbewegung
            // des XR-Rigs landet. Ein flachgedrueckter Zylinder braechte eine
            // Kapsel mit, und eine 25 m breite, 1 cm hohe Kapsel ist keine
            // Ebene, sondern ein Kissen.
            const float rand = (ShowcaseStation.Radius + 4f) * 2f / 10f;
            boden.transform.localPosition = Vector3.zero;
            boden.transform.localScale = new Vector3(rand, 1f, rand);
            boden.GetComponent<MeshRenderer>().sharedMaterial =
                VisualMaterial.Unlit(new Color(0.13f, 0.14f, 0.17f, 1f));
        }


        /// <summary>
        /// Der Name des Sechsachsers, den die Schau mitbringt. Er traegt
        /// dieselben Masse und Grenzen, mit denen hier gerechnet wird.
        /// </summary>
        internal const string Sechsachser = "kr10r1100sixx";

        /// <summary>
        /// Der Name des Fuenfachsers, den die Schau mitbringt: SO-101, aus
        /// dem Modellpaket, derselbe Roboter wie im ROS-Stapel.
        /// </summary>
        private const string Fuenfachser = "SO101Articulation";


        /// <summary>
        /// Stellt das echte Modell auf die Buehne eines Standes und legt den
        /// Knopf dazu. Null, wenn kein Modell beiliegt -- dann bleibt das
        /// Skelett allein, und das ist kein Fehler.
        ///
        /// Angetrieben wird es nicht aus einer zweiten Rechnung, sondern aus
        /// <see cref="ShowcaseChain.QRadians"/>: aus genau den Winkeln, die das
        /// Skelett schon zeichnet. Damit koennen die beiden nicht
        /// auseinanderlaufen, und der Aufrufer braucht eine Zeile.
        /// </summary>
        private ShowcaseModel Modell(ShowcaseStation stand, ShowcaseChain skelett)
        {
            ShowcaseModel m = ShowcaseModel.Place(stand.Stage, Sechsachser);
            if (m == null) return null;

            // Ein schlafender Stand schaltet seine Buehne ab, und davon
            // erholt sich eine Articulation-Hierarchie nicht von selbst.
            stand.OnWake(m.Follow);

            bool skelettAn = true;
            stand.AddButton("Skeleton on/off", () =>
            {
                skelettAn = !skelettAn;
                skelett.Visible(skelettAn);
            });

            // Das Gegenstueck: das Modell weg, das Skelett allein. Befund:
            // An manchen Staenden verdeckt der Roboter, worum es geht, etwa
            // die Kugeln und Achsen am Handgelenk. Ueber die Renderer
            // (ShowcaseModel.Visible), nicht ueber SetActive; der Vorhang
            // schaltet nur ein, was er selbst ausgeschaltet hat, also bleibt
            // ein verborgenes Modell auch nach Schlafen und Wecken verborgen.
            bool modellAn = true;
            stand.AddButton("Model on/off", () =>
            {
                modellAn = !modellAn;
                m.Visible(modellAn);
            });
            return m;
        }

        // --- 0: Vorwaertstransformation --------------------------------------

        private void StandVorwaerts(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Forward kinematics",
                "Joint angles in, tool pose out. Six numbers yield exactly "
                + "one pose of the tool, and without iteration: six "
                + "transformations are chained together.\n\n"
                + "<b>Each frame is a joint frame.</b> "
                + "<color=#ff5555>Red is x</color>, "
                + "<color=#55dd55>green is y</color>, "
                + "<color=#6688ff>blue is z</color>, and <b>z is the "
                + "rotation axis</b> of that joint. What A4 turns about is "
                + "therefore the blue line.\n\n"
                + "<b>Below, the six angles run alongside their limits.</b> "
                + "One that comes within 10 degrees of its limit turns "
                + "orange. The limits are those of the KUKA KR 10 R1100 sixx "
                + "and come from its URDF.\n\n"
                + "That three frames at the wrist lie on top of each other "
                + "is not a drawing error: in this design, axes 4, 5 and 6 "
                + "intersect in one point. The Singularities station shows "
                + "what follows from that.\n\n"
                + "<b>Settings for all stations.</b> <i>Frames</i> switches every "
                + "frame and triad on the ring between <i>in front</i> (drawn over "
                + "the robots, so a frame inside a joint stays visible) and "
                + "<i>depth tested</i> (the robot hides what lies behind it, which "
                + "shows better where a frame is in space). <i>All panels</i>, "
                + "where the headset supports it, shows the boards as compositor "
                + "layers (sharper, steadier text) or as ordinary surfaces in the "
                + "scene. Layers need a running headset session: without one, "
                + "for instance in the desktop simulator, there is no compositor "
                + "to draw them, so the boards stay in the scene and the button "
                + "says so.");

            var kette2 = new ShowcaseChain(stand.Stage, kette,
                                           new Color(0.45f, 0.72f, 0.95f));
            var zeichner = Zeichner(stand.Stage, 0.09f);

            ShowcaseModel modell = Modell(stand, kette2);

            float[] q = new float[6];

            // DER ARM FUHR DURCH DIE TAFEL
            // ----------------------------
            // Befund aus der Brille: *"bewegt sich der Roboter durch das
            // Panel"*.
            //
            // Das war Geometrie und kein Zufall. A1 schwang um 0 Grad, und
            // bei A1 = 0 zeigt der Arm in Richtung Roboter-x. Der Rahmen
            // der Schau dreht Roboter-x auf Unity-x, und die Tafel haengt
            // bei x = +0,90 m. Der Arm zeigte also von Haus aus auf die
            // Tafel, und mit 1,155 m Reichweite kam er dort auch an.
            //
            // Jetzt schwingt A1 um 90 Grad. Dort zeigt der Arm nach -z, also
            // zur Ringmitte und damit zum Betrachter, und beide Flaechen
            // haengen bei z = -0,60 m seitlich daneben. Der Ausschlag von
            // 30 Grad ist gerechnet und nicht geraten: Bei 60 Grad kreuzt
            // der Arm die Ebene z = -0,60 bei einem Radius von 0,69 m und
            // damit bei x = 0,35 m, waehrend die Tafel erst bei x = 0,40 m
            // anfaengt (0,90 m Mitte minus 0,50 m halbe Breite).
            const float A1Mitte = 90f;
            const float A1Ausschlag = 30f;

            bool rahmenAn = true;
            Anmelden(stand, t =>
            {
                q[0] = Mathf.Clamp(
                    A1Mitte + Mathf.Sin(t * 0.4f) * A1Ausschlag,
                    Kr10UntereGrenzen[0] * Mathf.Rad2Deg,
                    Kr10ObereGrenzen[0] * Mathf.Rad2Deg);
                for (int i = 1; i < 6; i++)
                    q[i] = Mathf.Clamp(
                        Mathf.Sin(t * 0.4f + i * 0.9f) * 50f,
                        Kr10UntereGrenzen[i] * Mathf.Rad2Deg,
                        Kr10ObereGrenzen[i] * Mathf.Rad2Deg);
                kette2.Set(q);
                modell?.Set(kette2.QRadians);

                // Nur zeichnen, wenn der Knopf es will. Vorher stand hier
                // kein if: Der Knopf schaltete den FrameDrawer ab, aber
                // DrawFrame ist ein gewoehnlicher Aufruf und fragt nicht,
                // ob seine Komponente an ist. Der naechste Takt zeichnete
                // alles neu, und die Dreibeine waren "immer da".
                // REALE RAHMEN WIE AN STAND 13
                // ----------------------------
                // Entscheidung vom 24.11.: *"die rahmen von stand 13 nehmen
                // wir dann ueberall"*. Fuss und TCP sind die Rahmen des
                // Modells (URDF-Fuss, tool0), gezeichnet wie dort mit
                // DrawPose. Die Gelenkrahmen gehoeren der OPW-Kette; ihr
                // reales Bild haette die Drehachse auf -x, darum z auf die
                // reale Gelenkachse (RealFrame.JointTriadInUnity), wie der
                // Text es sagt.
                if (rahmenAn)
                {
                    zeichner.DrawPose("fuss", kette2.ModelBase, 0.15f, 1f, true, "Base");
                    for (int i = 0; i < kette2.JointFrame.Length; i++)
                        zeichner.DrawFrame($"g{i}", kette2.JointTriad(i),
                                           0.15f, 1f, false, "A" + (i + 1));
                    zeichner.DrawPose("tcp", kette2.ModelTcp, 0.17f, 1f, false, "TCP");
                }

                // DIE GRENZEN BLEIBEN SICHTBAR
                // ----------------------------
                // Befund aus der Brille: *"Gelenke, deren Limits und
                // Richtungen erkennbar bleiben"*.
                //
                // Sie standen vorher genau einmal da, naemlich in einem
                // Readout vor dem ersten Takt, und der erste Takt
                // ueberschrieb sie. Lesbar waren sie damit nie.
                //
                // Jetzt steht je Achse der laufende Wert neben seinen
                // Grenzen, und wer seiner Grenze nahe kommt, faerbt sich.
                // Das macht aus einer Zahlenreihe eine Beobachtung: Man
                // sieht, welche Achse zuerst ansteht.
                stand.Readout(Gelenkzeile(q) + ZeilenUmbruch
                                + $"TCP  x {kette2.Tcp.position.x:F3}   "
                                + $"y {kette2.Tcp.position.y:F3}   "
                                + $"z {kette2.Tcp.position.z:F3}  m");
            });

            // Der Knopf hiess "Koordinatensysteme" und sagte damit, was er
            // zeigt, aber nicht, was er tut. In der Brille liest man die
            // Beschriftung eines Knopfes als Versprechen: Was passiert, wenn
            // ich drucke. Also die Taetigkeit in den Namen.
            stand.AddButton("Frames on/off", () =>
            {
                rahmenAn = !rahmenAn;
                if (!rahmenAn) zeichner.HideAll();
            });

            // DER EINE UMSCHALTER FUER ALLE TAFELN
            // ------------------------------------
            // Der Prototyp hatte hier die einzige Ebene der Schau und ihren
            // Knopf. Nach dem Befund aus der Brille (*"der layer modus ist
            // deutlich besser, bitte fuer alle so machen"*) bietet jeder Stand
            // seine Tafel in Anmelden an, und hier haengt nur noch der eine
            // Umschalter fuer alle: Stand 0 ist der erste, vor dem man steht.
            // Fehlt die Schicht (ohne Composition-Layers-Paket), meldet sich
            // niemand, kein Knopf erscheint, und es bleibt bei den Tafeln als
            // Weltflaechen.
            // RAHMEN IM VORDERGRUND, EINE EINSTELLUNG FUER ALLE
            // -------------------------------------------------
            // Vorgabe: eine globale Einstellung, Vorgabe "im Vordergrund",
            // umschaltbar auf gewoehnliche Tiefenpruefung. Sie wirkt am
            // Material (VisualMaterial.SetFramesInFront) und damit an allen
            // Staenden zugleich, auch an Rahmen, die schon gezeichnet sind.
            // Stand 0 traegt sie, weil es keinen Einstellungsstand gibt und
            // man hier zuerst steht; der Umschalter fuer die Tafeln sitzt
            // gleich daneben.
            Button rahmenKnopf = stand.AddButton("Frames: in front", null);
            void RahmenBeschriften(bool vorn)
            {
                ShowcaseStyle.SetButtonLabel(rahmenKnopf, vorn ? "Frames: in front" : "Frames: depth tested");
                ShowcaseStyle.SetButtonLit(rahmenKnopf, vorn);
            }
            RahmenBeschriften(VisualMaterial.FramesInFront);
            rahmenKnopf.onClick.AddListener(() =>
                VisualMaterial.SetFramesInFront(!VisualMaterial.FramesInFront));
            VisualMaterial.FramesInFrontChanged += RahmenBeschriften;
            OnDestroyed += () => VisualMaterial.FramesInFrontChanged -= RahmenBeschriften;

            // Den Schalter zeigt, wer den Bedienort der Einstellung haelt
            // (Vermittler, Setting). In der Schau ist das Stand 0, mit
            // Vorrang vor Bausteinen, die dieselbe Einstellung bedienen
            // wollen; die Einstellung selbst bleibt global.
            Claim rahmenOrt = SettingControl.Bind(Settings, FramesInFrontSetting,
                                                  rahmenKnopf.gameObject, SettingsPriority);
            OnDestroyed += rahmenOrt.Release;

            BoardLayerHook.MeldenSchalter(stand);
        }

        /// <summary>
        /// Die sechs Gelenkwinkel mit ihren Grenzen, in zwei Zeilen.
        ///
        /// Faerbt, was innerhalb von <see cref="GrenzNaehe"/> an seiner
        /// Grenze steht. Das ist der Unterschied zwischen einer Zahlenreihe
        /// und einer Aussage: Man liest nicht sechs Winkel, sondern sieht,
        /// welche Achse zuerst ansteht.
        /// </summary>
        private static string Gelenkzeile(float[] qGrad)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 6; i++)
            {
                float unten = Kr10UntereGrenzen[i] * Mathf.Rad2Deg;
                float oben = Kr10ObereGrenzen[i] * Mathf.Rad2Deg;
                bool knapp = qGrad[i] - unten < GrenzNaehe
                             || oben - qGrad[i] < GrenzNaehe;

                string wert = $"{qGrad[i],6:F0}";
                if (knapp) wert = $"<color=#ffb86b>{wert}</color>";

                sb.Append($"A{i + 1} {wert} [{unten:F0}..{oben:F0}]  ");
                if (i == 2) sb.Append(ZeilenUmbruch);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Ab wie vielen Grad vor einer Gelenkgrenze gewarnt wird. Zehn
        /// Grad sind bei einem Arm, der mit 50 Grad Ausschlag schwingt, etwa
        /// eine Fuenftelsekunde Vorlauf: genug, um hinzusehen, bevor es
        /// ansteht.
        /// </summary>
        private const float GrenzNaehe = 10f;

        // --- 1: Rueckwaertstransformation -------------------------------------

        private void StandRueckwaerts(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Inverse kinematics",
                "The other way round: pose in, joint angles out. Closed-form "
                + "solution after OPW, no iteration.\n\n"
                + "<b>The yellow sphere is the target.</b> Its handle shows the "
                + "full pose: red, green and blue are the real x, y and z axes, "
                + "the small gripper points its fingers where the tool points, "
                + "and the orange finger marks +y. The pale copy of it sits on "
                + "the robot's tool frame. When the robot reaches the target, "
                + "both coincide in position and rotation; when it cannot, "
                + "they come apart. The target travels along a "
                + "path. For each of its poses OPW computes all eight possible "
                + "postures; shown is the one that lies within the joint limits "
                + "and is closest to the previous one. That keeps the arm on its "
                + "branch instead of jumping.\n\n"
                + "<b>The two frames are coordinate systems.</b> Red is x, "
                + "green y, blue z. <b>Target</b> is the pose that goes in, "
                + "<b>TCP</b> the pose that comes back out of the computed "
                + "angles. They must coincide: their distance is shown below "
                + "and is the measure of whether the computation works out.\n\n"
                + "If the target on its path leaves the workspace, the arm "
                + "stays where it was. A frozen robot is more honest than one "
                + "that jumps into an impossible posture.\n\n"
                + "<b>Two steps.</b> The white sphere is the <b>wrist "
                + "center</b>, where axes 4, 5 and 6 intersect. It lies a fixed "
                + "distance behind the target along the tool axis (the pink "
                + "line, c4 in OPW terms). So the solution splits: "
                + "<color=#5ab8ff>axes 1 to 3 (blue)</color> place the wrist "
                + "center, <color=#ff73d9>axes 4 to 6 (pink)</color> only rotate "
                + "the hand about it. <b>Steps</b> shows each part on its own.\n\n"
                + "<b>Grab the yellow sphere</b> and the path pauses; the target "
                + "follows your hand, position and rotation, and the arm follows "
                + "it live, as on the other stands where you drag the tool. Turn "
                + "it in place: the wrist center only moves on a small sphere "
                + "around the target, the pink axes do the turning. Where no "
                + "posture within the joint limits reaches the target, the arm "
                + "stays as close as it can and the pale copy shows where it got; "
                + "the readout turns orange and gives the gap. <b>Play</b> "
                + "resumes the path.\n\n"
                + "<b>Target frame</b> shows or hides the frame on the target. "
                + "It stays on the sphere even where the arm cannot follow, so "
                + "you always see which way the tool is meant to point.");

            var arm = new ShowcaseChain(stand.Stage, kette,
                                        new Color(0.45f, 0.95f, 0.62f));
            ShowcaseModel modell = Modell(stand, arm);

            // ZIEL UND FLANSCH ALS POSENBILD
            // ------------------------------
            // Befund aus der Brille vom 24.11.: *"die gelbe kugel am IK stand
            // koennte auch so ein frame vertragen, und der flansch ebenso,
            // damit man sieht, dass dieser auch die rotation matcht"*. Das
            // Ziel ist jetzt ein leerer Rahmen mit dem Griff aus PoseGlyph:
            // gelbe Kugel (Collider, greifbar wie vorher), Dreibein und
            // Greifer. Der Werkzeugrahmen des Modells bekommt dasselbe Bild
            // blass. Erreicht der Arm das Ziel, liegen beide deckungsgleich.
            //
            // Die Anfahrrichtung kommt aus der Kette (Handgelenk zum
            // Werkzeugpunkt), einmal in der Nullstellung gelesen; sie haengt
            // nicht von der Stellung ab.
            arm.SetRadians(new float[arm.Chain.Dof]);
            Vector3 anfahrt = PoseGlyph.ApproachFrom(arm.ModelTcp,
                arm.JointFrame[Mathf.Max(0, arm.Chain.Dof - 2)].position);
            Transform ziel = new GameObject("Ziel").transform;
            ziel.SetParent(stand.Stage, false);
            PoseGlyph.Create(ziel, PoseGlyph.GlyphStyle.Solid, 0.16f, anfahrt,
                             grabCollider: true, ballColor: new Color(1f, 0.78f, 0.25f),
                             ballDiameter: 0.09f);
            PoseGlyph flanschGeist = PoseGlyph.Create(stand.Stage, PoseGlyph.GlyphStyle.Ghost,
                                                      0.16f, anfahrt, name: "Flansch-Geist");
            void GeistSetzen()
            {
                Pose flansch = arm.ModelTcp;
                flanschGeist.transform.SetPositionAndRotation(flansch.position, flansch.rotation);
            }
            GeistSetzen();

            var rahmen = Zeichner(stand.Stage, 0.15f);

            var loesungen = new IkSolution[8];
            var letzteQ = new float[6];
            bool letzteGueltig = false;

            // LIVE FOLGEN, AUCH OHNE EXAKTE LOESUNG
            // -------------------------------------
            // Befund aus der Brille: *"bei der ik gerne auch live folgen so wie
            // der so101"*. Am SO-101 (Roboterbibliothek) loest der
            // RobotController in jedem Bild und wendet auch eine nur
            // angenaeherte Loesung an: Der Arm streckt sich zum Griff, auch
            // wenn er ihn nicht ganz erreicht. Hier blieb der Arm stehen,
            // sobald keine der acht OPW-Haltungen in den Grenzen lag, und mit
            // einer frei gedrehten Hand ist das beim KR 10 oft der Fall
            // (Achse 5 nur +-120 Grad). Gezogen sah das aus wie ein Arm, der
            // nicht folgt.
            //
            // Jetzt rechnet, solange das Ziel in der Hand ist und OPW nichts
            // Fahrbares liefert, ein numerischer Loeser die naechste Haltung
            // innerhalb der Grenzen, ausgehend von der letzten. Der Geist zeigt,
            // wo der Flansch dann steht, und die Tafel die Luecke. Auf der Bahn
            // bleibt es beim Stehenbleiben: Dort soll man den Rand des
            // Arbeitsraums sehen und nicht eine Naeherung.
            var naeherungsLoeser = new NumericIkSolver
            {
                MaxIterations = 40,
                LocalRestarts = 1,
                Restarts = 0,
            };
            var naeherung = new float[kette.Dof];

            // LAGE UND ORIENTIERUNG GETRENNT
            // ------------------------------
            // Vorgabe: zeigen, dass die geschlossene Loesung in zwei Schritten
            // geht. Der Handgelenkmittelpunkt liegt c4 hinter dem Ziel, gegen
            // die Werkzeugachse; ihn stellen allein die Achsen 1 bis 3, und die
            // Achsen 4 bis 6 drehen die Hand nur um ihn herum. Dafuer: eine
            // weisse Kugel am Handgelenk, eine rosa Linie zum Ziel, das
            // Skelett in zwei Farben, und ein Knopf, der die Schritte einzeln
            // zeigt. Im ersten Schritt stehen die Handachsen auf null: Das
            // Handgelenk sitzt schon, das Werkzeug zeigt noch nicht richtig.
            var armFarbe = new Color(0.35f, 0.72f, 1f);
            var handFarbe = new Color(1f, 0.45f, 0.85f);
            var blass = new Color(0.6f, 0.6f, 0.65f, 0.3f);
            int schritt = 0;   // 0 beide, 1 nur Lage, 2 Orientierung hervorgehoben
            void Faerben()
            {
                Color a = schritt == 2 ? blass : armFarbe;
                Color h = schritt == 1 ? blass : handFarbe;
                arm.Paint(new[] { a, a, a, h, h, h });
            }
            Faerben();

            Transform handKugel = Kugel(stand.Stage, 0.045f, Color.white, name: "Handgelenk");
            var handLinie = new GameObject("Handgelenk-Ziel").AddComponent<LineRenderer>();
            handLinie.transform.SetParent(stand.Stage, false);
            handLinie.useWorldSpace = true;
            handLinie.positionCount = 2;
            handLinie.startWidth = 0.010f;
            handLinie.endWidth = 0.010f;
            handLinie.sharedMaterial = VisualMaterial.Unlit(handFarbe);

            // DAS ZIEL IN DER HAND
            // --------------------
            // Gegriffen wird ueber IkTargetHook, die Schau kennt XRI nicht.
            // Solange das Ziel gehalten wird oder nach dem Loslassen die Bahn
            // noch steht, gilt seine Lage und nicht die Bahn. "Play" gibt das
            // Ziel an die Bahn zurueck.
            var haken = new IkTargetHook(stand, ziel);
            bool vonHand = false;
            bool zielKreuz = true;
            stand.PausedChanged += an =>
            {
                if (!an && !haken.Held) vonHand = false;
            };

            Anmelden(stand, t =>
            {
                if (haken.Held)
                {
                    vonHand = true;
                    if (!stand.Paused) stand.SetPaused(true);
                }

                // DAS WERKZEUG ZEIGT NACH UNTEN UND NACH AUSSEN
                // ---------------------------------------------
                // Vorgabe: Werkzeugdrehungen nach unten und aussen statt
                // nach innen.
                //
                // Die alte Bahn liess das Werkzeug zur eigenen Achse zeigen,
                // also nach innen. Das ist nicht nur ungewohnt -- so
                // arbeitet kein Roboter, die Hand greift nach unten auf ein
                // Werkstueck -- es ist auch die Haltung, in der die
                // Handgelenkgrenzen am haertesten zuschlagen: Achse 5 muss
                // weit aufmachen, damit die Hand nach innen sieht.
                //
                // Jetzt zeigt das Werkzeug von der Achse weg und zugleich
                // nach unten. Das ist die Greifhaltung, und sie liegt
                // bequemer in den Grenzen.
                var ort = new Vector3(0.72f * Mathf.Cos(t * 0.8f),
                                      0.60f + 0.22f * Mathf.Sin(t * 0.9f),
                                      0.72f * Mathf.Sin(t * 0.8f));

                Vector3 hinaus = new Vector3(ort.x, 0f, ort.z).normalized;
                Vector3 blick = Vector3.Slerp(hinaus, Vector3.down,
                                              0.55f + 0.25f * Mathf.Sin(t * 0.5f))
                                       .normalized;
                var poseUnity = new Pose(ort,
                    Quaternion.LookRotation(blick, Vector3.up));
                // DIE ZIELPOSE AUS DER WELT, NICHT AUS DER LOKALEN LAGE
                // -----------------------------------------------------
                // Befund aus dem Windows-Player: Beim Ziehen war der Arm fast
                // gestreckt und bewegte sich kaum, beim Loslassen sprang er in
                // die richtige Haltung. Ursache: XRGrabInteractable haengt das
                // Gegriffene in Grab() aus (SetParent(null), Vorgabe
                // unparentTransformOnGrab) und erst in Drop() wieder unter die
                // Buehne. Solange es gehalten wurde, war localPosition also die
                // Weltlage, und der Stand loeste fuer einen Punkt, der um die
                // Lage des Standes im Ring verschoben war, meist mehrere Meter
                // weit weg. Der Naeherungsloeser streckte den Arm dorthin.
                // Jetzt wird die Pose immer aus der Weltlage relativ zur Buehne
                // gelesen und so auch gesetzt, egal wer gerade Eltern ist.
                Transform buehne = stand.Stage;
                if (vonHand)
                    poseUnity = new Pose(buehne.InverseTransformPoint(ziel.position),
                                         Quaternion.Inverse(buehne.rotation) * ziel.rotation);
                else
                    ziel.SetPositionAndRotation(buehne.TransformPoint(ort),
                                                buehne.rotation * poseUnity.rotation);

                // Der Handgelenkmittelpunkt zu diesem Ziel, im Loeserrahmen
                // gerechnet und wie das Ziel selbst in die Welt gesetzt.
                Pose poseRoboter = ShowcaseChain.UnityPoseToRobot(poseUnity);
                Pose zielWelt = SerialChain.Compose(
                    arm.Base, poseRoboter.position, poseRoboter.rotation);
                Vector3 handWelt = SerialChain.Compose(
                    arm.Base, opw.WristCenter(poseRoboter), Quaternion.identity).position;
                handKugel.position = handWelt;
                handLinie.SetPosition(0, handWelt);
                handLinie.SetPosition(1, zielWelt.position);
                string handHinweis = vonHand
                    ? $"{ZeilenUmbruch}<color=#ffd27f>Target from your hand. Play resumes the path.</color>"
                    : "";

                // DAS ZIELKREUZ HAENGT AM ZIEL, NICHT AN DER LOESUNG
                // --------------------------------------------------
                // Befund aus dem Windows-Player am 23.11.: Man bewege nur eine
                // Kugel, die Ausrichtung sehe man nicht, und genau auf sie
                // kommt es bei den Achsen 4 bis 6 an. Das Kreuz wurde erst
                // nach einer fahrbaren Loesung gezeichnet und blieb ausserhalb
                // des Arbeitsraums stehen, wo es zuletzt war. Jetzt steht es in
                // jedem Bild am Ziel, ob der Arm hinkommt oder nicht, und
                // laesst sich mit "Target frame" abschalten.
                // Das Kreuz zeigt den realen Werkzeugrahmen des Modells
                // (tool0), also zielWelt mit dem Werkzeug hinten dran. Das ist
                // genau die Pose des gegriffenen Ziels: zielWelt kam aus ihr
                // ohne Werkzeug. Gedreht wird also, was angefahren wird.
                if (zielKreuz)
                    rahmen.DrawPose("Ziel", arm.WithTool(zielWelt), 0.15f, 1f, true, "Target");
                else rahmen.HideFrame("Ziel");

                int treffer = roboter.SolveAll(poseUnity, loesungen);

                // NICHT DIE ERSTE LOESUNG, SONDERN DIE NAECHSTE FAHRBARE
                // ------------------------------------------------------
                // Befund: Der Roboter drehte ueber den Gelenkwinkel hinaus
                // und sprang dort, an Achse 1. Beides kam aus derselben
                // Zeile: Die alte Fassung nahm die erste Loesung, die
                // Reachable meldete.
                //
                // Reachable heisst aber nur, dass die Geometrie aufgeht --
                // OpwRobot kennt die Gelenkgrenzen gar nicht. Und WELCHE
                // Loesung in der Liste zuerst steht, wechselt entlang der
                // Bahn: An jeder Stelle, an der ein Zweig wegfaellt, rueckt
                // ein anderer nach, und der Arm schlaegt in eine voellig
                // andere Haltung um. Das war das Springen.
                //
                // Jetzt entscheiden zwei Dinge: Die Haltung muss innerhalb
                // der Grenzen liegen, und unter denen gewinnt die, die der
                // vorigen am naechsten ist. Damit bleibt der Arm auf seinem
                // Zweig, solange es diesen Zweig gibt.
                int gewaehlt = -1;
                int fahrbar = 0;
                float beste = float.MaxValue;
                for (int i = 0; i < treffer; i++)
                {
                    if (!loesungen[i].Reachable) continue;
                    if (!AufGrenzenBringen(loesungen[i].Joints)) continue;

                    // AufGrenzenBringen hat die Haltung dabei gleich auf die
                    // Umdrehung gelegt, auf der sie fahrbar ist. Der Vergleich
                    // des Gelenkwegs rechnet damit mit den Zahlen, die der
                    // Antrieb nachher auch bekommt.
                    fahrbar++;
                    float weg = letzteGueltig ? Gelenkweg(letzteQ, loesungen[i].Joints) : 0f;
                    if (weg < beste) { beste = weg; gewaehlt = i; }
                }

                if (gewaehlt < 0 && vonHand && letzteGueltig)
                {
                    naeherungsLoeser.Solve(kette, arm.Base, zielWelt, letzteQ, naeherung);
                    for (int i = 0; i < letzteQ.Length && i < naeherung.Length; i++)
                        letzteQ[i] = naeherung[i];
                    arm.SetRadians(naeherung);
                    modell?.Set(arm.QRadians);
                    GeistSetzen();
                    rahmen.DrawPose("TCP", arm.ModelTcp, 0.17f, 1f, false, "TCP");

                    float luecke = Vector3.Distance(zielWelt.position, arm.Tcp.position);
                    float drehLuecke = Quaternion.Angle(zielWelt.rotation, arm.Tcp.rotation);
                    stand.Readout("<color=#ffb86b>" + (treffer > 0
                                      ? "All exact solutions lie outside the joint limits."
                                      : "Target outside the workspace.")
                                  + "</color> The arm shows the closest posture within the "
                                  + $"limits: {luecke * 1000f:F0} mm and {drehLuecke:F0} deg off."
                                  + handHinweis);
                    return;
                }

                if (gewaehlt < 0)
                {
                    // Nichts Fahrbares. Der Arm bleibt stehen, wo er war:
                    // Ein eingefrorener Roboter ist ehrlicher als einer, der
                    // in eine unmoegliche Haltung springt.
                    stand.Readout((treffer > 0
                        ? "<color=#ffb86b>All solutions lie outside the joint "
                          + "limits.</color>"
                        : "<color=#ff8080>Target outside the workspace</color>")
                        + handHinweis);
                    return;
                }

                float[] gewinner = loesungen[gewaehlt].Joints;
                for (int i = 0; i < letzteQ.Length && i < gewinner.Length; i++)
                    letzteQ[i] = gewinner[i];
                letzteGueltig = true;

                // Schritt 1 allein: die Armachsen aus der Loesung, die
                // Handachsen auf null.
                if (schritt == 1)
                {
                    var nurLage = new float[gewinner.Length];
                    for (int i = 0; i < 3 && i < gewinner.Length; i++) nurLage[i] = gewinner[i];
                    arm.SetRadians(nurLage);
                }
                else arm.SetRadians(gewinner);
                modell?.Set(arm.QRadians);
                GeistSetzen();

                rahmen.DrawPose("TCP", arm.ModelTcp, 0.17f, 1f, false, "TCP");

                // DIE ABWEICHUNG ALS ZAHL
                // -----------------------
                // Befund aus der Brille: Der Werkzeugpunkt stimme nicht mit
                // der gelben Kugel ueberein. Nach Augenmass ist das nicht
                // zu entscheiden, denn zwei Dreibeine im Abstand von einem
                // Zentimeter sehen aus wie eines, und eines im Abstand von
                // zehn sieht aus wie zwei falsche.
                //
                // Also die Zahl auf die Tafel. Geht die Rueckwaertsrechnung
                // auf, steht hier 0,000 m; steht etwas anderes, ist es
                // entweder die Grenzenbehandlung oder die Kugel selbst, und
                // die Zahl sagt, welche Groessenordnung gesucht wird.
                float abweichung = Vector3.Distance(zielWelt.position,
                                                    arm.Tcp.position);
                string abFarbe = abweichung < 0.002f ? "#9fe8b0" : "#ffb86b";

                // Wo das Handgelenk des Skeletts steht: Die Rahmen der Achsen
                // 4 bis 6 liegen bei OPW alle im Handgelenkmittelpunkt.
                float handAb = arm.JointFrame.Length > 3
                    ? Vector3.Distance(handWelt, arm.JointFrame[3].position) : 0f;
                string handAbFarbe = handAb < 0.002f ? "#9fe8b0" : "#ffb86b";

                if (schritt == 1)
                    stand.Readout("<b>Step 1: wrist position.</b> <color=#5ab8ff>Axes 1 to 3"
                                  + "</color> place the wrist center "
                                  + $"{opw.WristToFlange * 1000f:F0} mm behind the target."
                                  + $"{ZeilenUmbruch}Wrist center off by "
                                  + $"<color={handAbFarbe}>{handAb * 1000f:F1} mm</color>. "
                                  + "Axes 4 to 6 stay at zero, so the tool does not "
                                  + "point along the target yet." + handHinweis);
                else if (schritt == 2)
                    stand.Readout("<b>Step 2: orientation.</b> The wrist center stays; "
                                  + "<color=#ff73d9>axes 4 to 6</color> only rotate the "
                                  + "hand about it until the tool frame meets the target."
                                  + $"{ZeilenUmbruch}Target to TCP: "
                                  + $"<color={abFarbe}>{abweichung * 1000f:F1} mm</color>"
                                  + handHinweis);
                else
                    stand.Readout($"{treffer} solutions, {fahrbar} of them within the "
                                  + $"joint limits.{ZeilenUmbruch}Shown: "
                                  + $"{ZweigName(gewaehlt)}, the one closest to the previous."
                                  + $"{ZeilenUmbruch}Target to TCP: "
                                  + $"<color={abFarbe}>{abweichung * 1000f:F1} mm</color>. "
                                  + "<color=#5ab8ff>Axes 1-3</color> place the wrist, "
                                  + "<color=#ff73d9>axes 4-6</color> only rotate."
                                  + handHinweis);
            });

            // Schritte einzeln: beide, nur Lage, nur Orientierung.
            Button schrittKnopf = stand.AddButton("Steps: both", null);
            schrittKnopf.onClick.AddListener(() =>
            {
                schritt = (schritt + 1) % 3;
                ShowcaseStyle.SetButtonLabel(schrittKnopf,
                    schritt == 1 ? "Step 1: wrist position"
                    : schritt == 2 ? "Step 2: orientation" : "Steps: both");
                Faerben();
            });

            // Das Zielkreuz an und aus. Vorgabe ist an: Ohne Kreuz zeigt die
            // Kugel nur die Lage, und die Ausrichtung ist das, was die
            // Handachsen stellen.
            Button kreuzKnopf = stand.AddButton("Target frame: on", null);
            ShowcaseStyle.SetButtonLit(kreuzKnopf, true);
            kreuzKnopf.onClick.AddListener(() =>
            {
                zielKreuz = !zielKreuz;
                ShowcaseStyle.SetButtonLabel(kreuzKnopf, zielKreuz ? "Target frame: on" : "Target frame: off");
                ShowcaseStyle.SetButtonLit(kreuzKnopf, zielKreuz);
            });

            IkTargetHook.Melden(haken);
        }

        // --- 2: Acht Konfigurationen ------------------------------------------

        private void StandKonfigurationen(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Eight configurations",
                "The same tool pose, eight different postures: shoulder "
                + "front or back, elbow up or down, wrist flipped or not. "
                + "The closed-form OPW solution delivers all eight at "
                + "once.\n\n"
                + "<b>Eight computed does not mean eight drivable.</b> OPW "
                + "knows the lengths of the arm but not its joint limits. A "
                + "posture can be computed cleanly and still be impossible "
                + "on the real robot, for instance because axis 2 stops at "
                + "-190 degrees and the solution asks for -210.\n\n"
                + "Below is the number for the current spot, split into "
                + "<i>drivable</i> and <i>geometric only</i>. That it does "
                + "not always say eight is the point of this station, not a "
                + "defect.\n\n"
                + "Postures are shown one after another, because eight "
                + "translucent arms in the same pose are a tangle. "
                + "<b>Show</b> switches between one and all, <b>Next "
                + "posture</b> pages by hand, <b>Auto-advance</b> pages by "
                + "itself every few seconds.");

            var arme = new ShowcaseChain[8];
            for (int i = 0; i < 8; i++)
                arme[i] = new ShowcaseChain(stand.Stage, kette,
                                            Color.HSVToRGB(i / 8f, 0.8f, 1f),
                                            0.035f, 0.78f);

            // ROTE GEISTER STATT STILLSTAND
            // -----------------------------
            // Vorgabe: Eine Haltung, die nur geometrisch aufgeht, faehrt als
            // rotes durchscheinendes Skelett weiter mit. Ein stehender
            // Roboter sah aus wie ein Fehler. Eigene Ketten, weil
            // ShowcaseChain ihre Farbe beim Bau festlegt.
            var geister = new ShowcaseChain[8];
            for (int i = 0; i < 8; i++)
            {
                geister[i] = new ShowcaseChain(stand.Stage, kette,
                                               new Color(1f, 0.22f, 0.18f),
                                               0.035f, 0.40f);
                geister[i].Visible(false);
            }

            // EINE NACH DER ANDEREN, NICHT ALLE ZUGLEICH
            // ------------------------------------------
            // Acht durchscheinende Arme in derselben Lage sind ein Knaeuel:
            // Befund an einem Nachbarstand, der hier genauso gilt: Alle
            // Straenge liegen fast uebereinander. Man sieht, dass es
            // viele sind, aber keine einzige Haltung.
            //
            // Deshalb laeuft der Stand sie durch: eine Haltung, benannt, ein
            // paar Sekunden, dann die naechste. Wer vergleichen will, schaltet
            // auf alle zugleich; wer eine festhalten will, drueckt „Weiter"
            // und dann „Anhalten".
            bool einzeln = true;
            bool automatisch = true;
            int zweig = 0;
            float letzterWechsel = 0f;
            const float Verweildauer = 2.5f;

            var loesungen = new IkSolution[8];
            ShowcaseModel modellK = ShowcaseModel.Place(stand.Stage, Sechsachser);

            // DREI KNOEPFE, DREI ZUSTAENDE, UND JEDER STEHT DRAUF
            // --------------------------------------------------
            // Befund aus der Brille: *"unterscheide weiter bei branch und
            // play pause damit der user weiss, was was ist"*. Vorher hiessen
            // sie "Einzeln / alle", "Weiter", "Automatisch", und keiner
            // zeigte seinen Zustand. Jetzt steht auf jedem, was gerade gilt;
            // "Pause" daneben haelt die Zeit an und ist etwas anderes.
            Button einzelKnopf = stand.AddButton("Show: one posture", null);
            Button autoKnopf = stand.AddButton("Auto-advance: on", null);
            void Beschriften()
            {
                ShowcaseStyle.SetButtonLabel(einzelKnopf,
                    einzeln ? "Show: one posture" : "Show: all postures");
                ShowcaseStyle.SetButtonLabel(autoKnopf,
                    automatisch ? "Auto-advance: on" : "Auto-advance: off");
            }
            einzelKnopf.onClick.AddListener(() => { einzeln = !einzeln; Beschriften(); });
            autoKnopf.onClick.AddListener(() =>
            {
                automatisch = !automatisch;
                einzeln = true;
                Beschriften();
            });

            // WARUM WEITER DIE AUTOMATIK ABSCHALTET
            // ------------------------------------
            // Die erste Fassung setzte den Zeitpunkt des letzten Wechsels auf
            // minus unendlich, damit die neue Haltung sofort erscheint. Damit
            // war aber auch die Verweildauer sofort abgelaufen, und der Takt
            // rueckte im naechsten Bild gleich weiter. Wer von Hand blaettern
            // wollte, kam nicht zum Stehen.
            //
            // Jetzt haelt „Weiter" die Automatik an. Ein zweiter Knopf
            // schaltet sie wieder ein.
            stand.AddButton("Next posture", () =>
            {
                einzeln = true;
                automatisch = false;
                zweig = (zweig + 1) % 8;
                Beschriften();
            });

            // EINE FESTE BAHN, EINMAL GESUCHT
            // -------------------------------
            // Vorgabe: Eine feste Bahn genuegt, weil der Stand nur die
            // Eigenschaft zeigen soll.
            //
            // Also steht sie fest. Geraten ist sie trotzdem nicht: Die drei
            // Zahlen kommen aus <see cref="BesteZweigbahn"/>, das 5544 Bahnen
            // an je 32 Stellen geprueft hat. Das sind 1,4 Millionen
            // Rueckwaertsrechnungen, und die will niemand beim Betreten der
            // Szene abwarten.
            //
            // Nachrechnen laesst sich das jederzeit: <see cref="BranchSearch"/>
            // auf true setzen, und die Schau sucht beim Aufbauen erneut und
            // schreibt das Ergebnis ins Protokoll. Der Play-Modus-Test tut
            // genau das.
            Zweigbahn bahn = BranchSearch ? BesteZweigbahn() : FesteZweigbahn;
            LineRenderer neutraleBahn = Sollbahn(stand.Stage, bahn);

            // DER KREIS JE HALTUNG GEFAERBT
            // -----------------------------
            // Einmal beim Aufbauen, 64 Stellen je Haltung: gruen, wo sie
            // fahrbar ist, rot, wo nicht. Der Takt faehrt den Winkel
            // t * 0.45, die Proben liegen im selben Winkelmass.
            const int BahnProben = 64;
            var fahrbarAuf = new bool[8][];
            for (int i = 0; i < 8; i++) fahrbarAuf[i] = new bool[BahnProben];
            bool nurGrenzen = true;
            var probeLoesungen = new IkSolution[8];
            for (int s = 0; s < BahnProben; s++)
            {
                Pose probePose = AufDerBahn(bahn, s * Mathf.PI * 2f / BahnProben);
                int probeTreffer = roboter.SolveAll(probePose, probeLoesungen);
                for (int i = 0; i < 8; i++)
                {
                    bool geo = i < probeTreffer && probeLoesungen[i].Reachable;
                    if (!geo) nurGrenzen = false;
                    fahrbarAuf[i][s] = geo && AufGrenzenBringen(probeLoesungen[i].Joints);
                }
            }
            var farbBahnen = new GameObject[8];
            for (int i = 0; i < 8; i++)
            {
                farbBahnen[i] = FarbigeSollbahn(stand.Stage, bahn, fahrbarAuf[i],
                                                $"Sollbahn Haltung {i + 1}");
                farbBahnen[i].SetActive(false);
            }
            int gezeigteBahn = -2;
            void BahnZeigen(int haltung)
            {
                if (haltung == gezeigteBahn) return;
                gezeigteBahn = haltung;
                if (neutraleBahn != null) neutraleBahn.enabled = haltung < 0;
                for (int i = 0; i < farbBahnen.Length; i++)
                    farbBahnen[i].SetActive(i == haltung);
            }

            var balken = new Grenzbalken(stand.Root);

            stand.Explain(Konfigurationstext(bahn) + Rotlegende(nurGrenzen)
                          + Haltungsbilanz(bahn));

            // Das feste Modell folgt der gewaehlten Haltung, auch einer
            // roten. Bei "all postures" ist es ausgeblendet.
            bool modellZuSehen = true;
            void ModellZeigen(bool an)
            {
                if (an == modellZuSehen) return;
                modellK?.Visible(an);
                modellZuSehen = an;
            }

            // DAS MODELL AUCH IN DER ROTEN HALTUNG
            // ------------------------------------
            // Vorgabe: das feste Modell auch mit den verletzten Winkeln
            // zeigen. Set klemmt auf die Grenzen des Articulation Body;
            // SetBeyondLimits weitet sie nur an diesem Modell und nur fuer
            // die Anzeige. Ob die Haltung fahrbar ist, entscheidet weiter
            // AufGrenzenBringen. Rot gefaerbt, das blockierte Glied kraeftig.
            var geistWinkel = new float[Kr10UntereGrenzen.Length];
            var geistVerletzt = new bool[Kr10UntereGrenzen.Length];
            void ModellNormal(float[] gelenke)
            {
                if (modellK == null) return;
                modellK.MarkNotDrivable(null);
                modellK.RestoreLimits();
                modellK.Set(gelenke);
            }
            void ModellRot(float[] gelenke)
            {
                if (modellK == null) return;
                for (int i = 0; i < geistWinkel.Length && i < gelenke.Length; i++)
                {
                    geistWinkel[i] = Kr10Beurteilt(i, gelenke[i], out bool passt);
                    geistVerletzt[i] = !passt;
                }
                modellK.SetBeyondLimits(geistWinkel);
                modellK.MarkNotDrivable(geistVerletzt);
            }

            Anmelden(stand, t =>
            {
                Pose pose = AufDerBahn(bahn, t * 0.45f);

                int treffer = roboter.SolveAll(pose, loesungen);

                // GEOMETRISCH ERREICHBAR IST NICHT ERREICHBAR
                // -------------------------------------------
                // Vermutung beim Zusehen: Manche Stellungen in den Zweigen
                // liegen nicht innerhalb der Gelenkgrenzen.
                // Genau so ist es, und es ist kein Fehler, sondern der
                // Lehrinhalt.
                //
                // OpwRobot rechnet rein geometrisch: Es kennt die Laengen,
                // aber keine Grenzen. Eine Loesung kann also sauber
                // gerechnet und am echten Roboter unfahrbar sein, etwa weil
                // Achse 2 bei -190 Grad aufhoert und die Loesung -210
                // verlangt.
                //
                // Beides wird deshalb getrennt gezaehlt und auf der Tafel
                // getrennt genannt.
                bool Geometrisch(int i) => i < treffer && loesungen[i].Reachable;
                bool Erreichbar(int i) => Geometrisch(i)
                                          && AufGrenzenBringen(loesungen[i].Joints);

                int gezeigt = 0, nurGeometrisch = 0;
                for (int i = 0; i < arme.Length; i++)
                {
                    if (Erreichbar(i)) gezeigt++;
                    else if (Geometrisch(i)) nurGeometrisch++;
                }

                if (einzeln)
                {
                    // Die Automatik besucht alle Haltungen, die rechnerisch
                    // aufgehen, auch die roten: Gerade die zeigen, was
                    // Gelenkgrenzen bedeuten. Uebersprungen wird nur, was es
                    // an dieser Stelle gar nicht gibt.
                    if (automatisch && t - letzterWechsel >= Verweildauer)
                    {
                        letzterWechsel = t;
                        for (int s = 1; s <= 8; s++)
                        {
                            int kandidat = (zweig + s) % 8;
                            if (!Geometrisch(kandidat)) continue;
                            zweig = kandidat;
                            break;
                        }
                    }

                    bool fahrbarHier = Erreichbar(zweig);
                    bool geistHier = !fahrbarHier && Geometrisch(zweig);

                    ModellZeigen(fahrbarHier || geistHier);
                    BahnZeigen(zweig);
                    for (int i = 0; i < arme.Length; i++)
                    {
                        bool zeigen = i == zweig && fahrbarHier;
                        arme[i].Visible(zeigen);
                        if (zeigen) arme[i].SetRadians(loesungen[i].Joints);

                        bool rot = i == zweig && geistHier;
                        geister[i].Visible(rot);
                        if (rot) geister[i].SetRadians(loesungen[i].Joints);
                    }
                    if (fahrbarHier) ModellNormal(loesungen[zweig].Joints);
                    else if (geistHier) ModellRot(loesungen[zweig].Joints);
                    balken.Zeigen(zweig, Geometrisch(zweig) ? loesungen[zweig].Joints : null);

                    stand.Readout(
                        $"Posture {zweig + 1} of 8"
                        + (automatisch ? "" : ", by hand")
                        + $": {ZweigName(zweig)}\n"
                        + $"{gezeigt} of 8 drivable"
                        + (nurGeometrisch > 0
                            ? $", {nurGeometrisch} geometric only"
                            : "")
                        + (fahrbarHier ? ""
                           : geistHier
                               ? "\n<color=#ff8080>Red: not drivable here, "
                                 + Grenzverstoss(loesungen[zweig].Joints)
                                 + ". The robot shows it in red, the "
                                 + "blocking link strongest.</color>"
                               : "\n<i>This posture does not exist here.</i>"));
                }
                else
                {
                    ModellZeigen(false);
                    BahnZeigen(-1);
                    balken.Zeigen(-1, null);
                    for (int i = 0; i < arme.Length; i++)
                    {
                        bool gut = Erreichbar(i);
                        arme[i].Visible(gut);
                        if (gut) arme[i].SetRadians(loesungen[i].Joints);

                        bool rot = !gut && Geometrisch(i);
                        geister[i].Visible(rot);
                        if (rot) geister[i].SetRadians(loesungen[i].Joints);
                    }
                    stand.Readout($"All at once: {gezeigt} of 8 drivable"
                                    + (nurGeometrisch > 0
                                        ? $", {nurGeometrisch} in red: computed, "
                                          + "but outside the joint limits"
                                        : "")
                                    + ".");
                }
            });
        }



        /// <summary>
        /// Eine Kreisbahn vor dem Roboter, beschrieben durch die drei Zahlen,
        /// die sie festlegen, und begleitet von dem, was sie taugt.
        /// </summary>
        /// <summary>
        /// Der Tafeltext mit den Zahlen der gewaehlten Bahn. Die Zahlen
        /// stehen nicht im Text, sondern kommen aus der Suche: Als die Bahn
        /// noch ueber der Saeule lag, hiess es "knapp vier von acht", und
        /// das stimmt seit dem 11.11. nicht mehr.
        /// </summary>
        private static string Konfigurationstext(Zweigbahn b)
        {
            string wo = Mathf.Abs(b.CenterX) + Mathf.Abs(b.CenterZ) < 0.01f
                ? "centred over the column"
                : $"{Mathf.Sqrt(b.CenterX * b.CenterX + b.CenterZ * b.CenterZ):F2} m beside the column";
            return "The same tool pose, eight different postures: shoulder "
                + "front or back, elbow up or down, wrist flipped or not. "
                + "The closed-form OPW solution delivers all eight at "
                + "once.\n\n"
                + "<b>Eight computed does not mean eight drivable.</b> OPW "
                + "knows the lengths of the arm but not its joint limits. A "
                + "posture can be computed cleanly and still be impossible "
                + "on the real robot, for instance because axis 2 stops at "
                + "-190 degrees and the solution asks for -210.\n\n"
                + $"<b>The circle</b> lies {wo}, radius {b.Radius:F2} m. "
                + $"It was chosen so that at least <b>{b.Worst} of eight</b> "
                + $"postures are drivable everywhere on it, {b.Mean:F1} on "
                + "average. Directly over the column it would be two at "
                + "most, because shoulder back means axis 1 turned by 180 "
                + "degrees, and axis 1 stops at 170.\n\n"
                + "Below is the number for the current spot, split into "
                + "<i>drivable</i> and <i>geometric only</i>. That it does "
                + "not always say eight is the point of this station, not a "
                + "defect.\n\n"
                + "Postures are shown one after another, because eight "
                + "translucent arms in the same pose are a tangle. "
                + "<b>Show</b> switches between one and all, <b>Next "
                + "posture</b> pages by hand, <b>Auto-advance</b> pages by "
                + "itself every few seconds and visits all eight, the red "
                + "ones included. While all postures are shown, the solid "
                + "robot is hidden: it could follow only one of them.";
        }

        /// <summary>
        /// Was Rot auf diesem Stand bedeutet, als Absatz fuer die Tafel.
        /// <paramref name="nurGrenzen"/> sagt, ob auf der Bahn alle acht
        /// Haltungen rechnerisch immer aufgehen.
        /// </summary>
        private static string Rotlegende(bool nurGrenzen)
            => "\n\n<b>Red means: computed, but not drivable.</b> Such a "
               + "posture keeps moving as a red ghost, and the readout names "
               + "the axis that blocks it, for example \"A1: 183° > 170°\". "
               + "The robot model still takes that posture so you can see "
               + "it, tinted red, with the link behind the blocking axis in "
               + "strong red. The real robot could not go there. "
               + (nurGrenzen
                   ? "On this circle the cause is always a joint limit, never "
                     + "the reach: all eight postures exist at every point. "
                   : "")
               + "The circle is coloured for the selected posture: "
               + "<color=#7fe39a>green</color> where it is drivable, "
               + "<color=#ff8080>red</color> where it is not. The bars under "
               + "this board show its six axes between their limits; a red "
               + "row is an axis outside.";

        /// <summary>
        /// Der Winkel, an dem <see cref="AufGrenzenBringen"/> eine Achse
        /// misst: die erste Umdrehung, die passt, sonst die, die der Grenze
        /// am naechsten liegt. In Bogenmass, aendert nichts.
        /// </summary>
        private static float Kr10Beurteilt(int achse, float q, out bool passt)
        {
            // Dieselbe Nachsicht wie in AufGrenzenBringen.
            const float Luft = 0.0017f;
            float unten = Kr10UntereGrenzen[achse];
            float oben = Kr10ObereGrenzen[achse];

            float naechster = q;
            float kleinsterAbstand = float.MaxValue;
            for (int k = -2; k <= 2; k++)
            {
                float v = q + k * 2f * Mathf.PI;
                if (v >= unten - Luft && v <= oben + Luft)
                {
                    passt = true;
                    return v;
                }
                float abstand = v < unten ? unten - v : v - oben;
                if (abstand < kleinsterAbstand)
                {
                    kleinsterAbstand = abstand;
                    naechster = v;
                }
            }
            passt = false;
            return naechster;
        }

        /// <summary>
        /// Die Achsen, an denen eine Haltung scheitert, als Text,
        /// etwa "A1: 183° > 170°".
        /// </summary>
        private static string Grenzverstoss(float[] gelenke)
        {
            if (gelenke == null) return "";
            var teile = new List<string>();
            for (int i = 0; i < Kr10UntereGrenzen.Length && i < gelenke.Length; i++)
            {
                float wert = Kr10Beurteilt(i, gelenke[i], out bool passt) * Mathf.Rad2Deg;
                if (passt) continue;
                bool drueber = wert > Kr10ObereGrenzen[i] * Mathf.Rad2Deg;
                float grenze = (drueber ? Kr10ObereGrenzen[i] : Kr10UntereGrenzen[i])
                               * Mathf.Rad2Deg;
                // Eine Nachkommastelle nur, wenn ganze Grad gleich aussaehen.
                string format = Mathf.RoundToInt(wert) == Mathf.RoundToInt(grenze)
                    ? "F1" : "F0";
                teile.Add($"A{i + 1}: {wert.ToString(format)}° "
                          + $"{(drueber ? ">" : "<")} {grenze.ToString(format)}°");
            }
            return teile.Count == 0 ? "joint limit" : string.Join(", ", teile);
        }

        /// <summary>
        /// Die sechs Achsen einer Haltung als Balken zwischen ihren Grenzen,
        /// auf einer kleinen Tafel unter der Erklaerung. Eine Zeile ist rot,
        /// wenn die Achse ausserhalb liegt.
        /// </summary>
        private sealed class Grenzbalken
        {
            private const float BalkenX = 110f;
            private const float BalkenBreite = 470f;
            private const float ZeileHoehe = 54f;
            private const float ObenY = 76f;
            private const float MarkeBreite = 12f;

            private static readonly Color Spur = new Color(0.30f, 0.36f, 0.45f, 1f);
            private static readonly Color SpurRot = new Color(0.75f, 0.20f, 0.18f, 1f);
            private static readonly Color Marke = new Color(0.95f, 0.95f, 0.95f, 1f);
            private static readonly Color Rot = new Color(1f, 0.50f, 0.50f, 1f);

            private readonly TMPro.TextMeshProUGUI kopf;
            private readonly TMPro.TextMeshProUGUI[] namen = new TMPro.TextMeshProUGUI[6];
            private readonly TMPro.TextMeshProUGUI[] werte = new TMPro.TextMeshProUGUI[6];
            private readonly Image[] spuren = new Image[6];
            private readonly Image[] marken = new Image[6];

            public Grenzbalken(Transform wurzel)
            {
                // Gleiche Lage wie der Katalog an seinem Stand: unter der
                // Tafel, gleiche Seite, gleiche Neigung.
                Canvas flaeche = ShowcaseStyle.Surface(wurzel, "Gelenkgrenzen", 1.0f, 0.42f);
                flaeche.transform.localPosition = new Vector3(
                    ShowcaseStation.BoardSide, 0.80f, ShowcaseStation.BoardDistance);
                flaeche.transform.localRotation = ShowcaseStation.SurfaceRotation(+1f);
                Transform f = flaeche.transform;

                kopf = ShowcaseStyle.Text(f, "", ShowcaseStyle.FontSmall,
                                          ShowcaseStyle.TextColor,
                                          TMPro.TextAlignmentOptions.Left);
                ShowcaseStyle.Set((RectTransform)kopf.transform, 30f, 14f, 940f, 50f);

                for (int i = 0; i < 6; i++)
                {
                    float y = ObenY + i * ZeileHoehe;
                    namen[i] = ShowcaseStyle.Text(f, $"A{i + 1}", ShowcaseStyle.FontSmall,
                                                  ShowcaseStyle.TextColor,
                                                  TMPro.TextAlignmentOptions.Left);
                    ShowcaseStyle.Set((RectTransform)namen[i].transform, 30f, y, 70f, ZeileHoehe);

                    spuren[i] = Flaeche(f, BalkenX, y + 17f, BalkenBreite, 20f, Spur);
                    marken[i] = Flaeche(f, BalkenX, y + 5f, MarkeBreite, 44f, Marke);

                    werte[i] = ShowcaseStyle.Text(f, "", ShowcaseStyle.FontSmall,
                                                  ShowcaseStyle.TextColor,
                                                  TMPro.TextAlignmentOptions.Left);
                    ShowcaseStyle.Set((RectTransform)werte[i].transform,
                                      BalkenX + BalkenBreite + 24f, y, 370f, ZeileHoehe);
                }
            }

            private static Image Flaeche(Transform eltern, float x, float y,
                                         float breite, float hoehe, Color farbe)
            {
                var go = new GameObject("Balken", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(eltern, false);
                ShowcaseStyle.Set((RectTransform)go.transform, x, y, breite, hoehe);
                var bild = go.GetComponent<Image>();
                bild.color = farbe;
                bild.raycastTarget = false;
                return bild;
            }

            /// <summary>
            /// Zeigt die Achsen der Haltung <paramref name="haltung"/>, oder
            /// einen Hinweis, wenn keine einzelne gewaehlt ist.
            /// </summary>
            public void Zeigen(int haltung, float[] gelenke)
            {
                if (haltung < 0 || gelenke == null)
                {
                    kopf.text = haltung < 0
                        ? "Joint limits: shown for one posture at a time."
                        : "Joint limits: this posture does not exist here.";
                    for (int i = 0; i < 6; i++)
                    {
                        marken[i].enabled = false;
                        spuren[i].color = Spur;
                        namen[i].color = ShowcaseStyle.TextColor;
                        werte[i].text = "";
                    }
                    return;
                }

                kopf.text = $"Posture {haltung + 1}: each axis between its limits";
                for (int i = 0; i < 6 && i < gelenke.Length; i++)
                {
                    float wert = Kr10Beurteilt(i, gelenke[i], out bool passt);
                    float unten = Kr10UntereGrenzen[i];
                    float oben = Kr10ObereGrenzen[i];
                    float anteil = Mathf.InverseLerp(unten, oben, wert);

                    marken[i].enabled = true;
                    var rt = (RectTransform)marken[i].transform;
                    rt.anchoredPosition = new Vector2(
                        BalkenX + anteil * BalkenBreite - MarkeBreite * 0.5f,
                        -(ObenY + i * ZeileHoehe + 5f));

                    spuren[i].color = passt ? Spur : SpurRot;
                    namen[i].color = passt ? ShowcaseStyle.TextColor : Rot;
                    werte[i].color = passt ? ShowcaseStyle.TextColor : Rot;

                    float grad = wert * Mathf.Rad2Deg;
                    float untenGrad = unten * Mathf.Rad2Deg;
                    float obenGrad = oben * Mathf.Rad2Deg;
                    werte[i].text = passt
                        ? $"{grad:F0}°  ({untenGrad:F0} to {obenGrad:F0})"
                        : grad > obenGrad
                            ? $"{grad:F0}° > {obenGrad:F0}°"
                            : $"{grad:F0}° < {untenGrad:F0}°";
                }
            }
        }

        /// <summary>
        /// Welche Haltungen auf der Bahn ueberall, manchmal oder nie fahrbar
        /// sind, als Satz fuer die Tafel. Gezaehlt beim Aufbauen ueber 32
        /// Proben, nicht hingeschrieben: Die Antwort haengt am Roboter und
        /// an der Bahn, und beide duerfen sich aendern.
        /// </summary>
        private string Haltungsbilanz(Zweigbahn b)
        {
            const int Proben = 32;
            var loesungen = new IkSolution[8];
            var zaehler = new int[8];
            for (int s = 0; s < Proben; s++)
            {
                Pose pose = AufDerBahn(b, s * Mathf.PI * 2f / Proben);
                int treffer = roboter.SolveAll(pose, loesungen);
                for (int i = 0; i < treffer; i++)
                    if (loesungen[i].Reachable
                        && AufGrenzenBringen(loesungen[i].Joints)) zaehler[i]++;
            }

            var immer = new List<string>();
            var manchmal = new List<string>();
            var nie = new List<string>();
            for (int i = 0; i < 8; i++)
            {
                string name = ZweigName(i).ToLowerInvariant();
                if (zaehler[i] == Proben) immer.Add(name);
                else if (zaehler[i] == 0) nie.Add(name);
                else manchmal.Add($"{name} ({zaehler[i] * 100 / Proben} %)");
            }

            string Liste(List<string> l) => l.Count == 0 ? "none" : string.Join("; ", l);
            return "\n\n<b>On this circle:</b> drivable everywhere: " + Liste(immer)
                + ". Sometimes: " + Liste(manchmal)
                + ". Never: " + Liste(nie)
                + ". A posture that never works would need an axis beyond its "
                + "limit at every point of the circle.";
        }

        private struct Zweigbahn
        {
            /// <summary>Mitte des Kreises in der Buehnenebene. Vor dem 11.11. stand sie immer ueber der Saeule.</summary>
            public float CenterX;
            public float CenterZ;
            public float Radius;
            public float Height;

            /// <summary>
            /// Wie stark das Werkzeug nach unten statt zur Achse zeigt,
            /// 0 waagerecht bis 1 senkrecht.
            /// </summary>
            public float Tilt;

            /// <summary>
            /// Drehung des Werkzeugs um seine eigene Achse, in Grad.
            ///
            /// Die unscheinbarste der drei Zahlen und die wirksamste fuer
            /// die Zweige: Sie aendert die Position nicht, verteilt aber die
            /// noetige Drehung anders auf A4, A5 und A6. Ob eine
            /// durchgeschlagene Handgelenkstellung innerhalb der Grenzen
            /// liegt, haengt genau daran.
            /// </summary>
            public float RollAngle;

            /// <summary>Wie viele Zweige an der <b>schlechtesten</b> Stelle fahrbar sind.</summary>
            public int Worst;

            /// <summary>Wie viele im Mittel ueber die ganze Bahn.</summary>
            public float Mean;
        }

        /// <summary>Die Lage des Werkzeugs an der Stelle t einer Bahn.</summary>
        private static Pose AufDerBahn(Zweigbahn b, float winkel)
        {
            var ort = new Vector3(b.CenterX + b.Radius * Mathf.Cos(winkel), b.Height,
                                  b.CenterZ + b.Radius * Mathf.Sin(winkel));

            // Zur Achse hin, und um Neigung nach unten gekippt. Das Kippen
            // ist das Entscheidende: Zeigt das Werkzeug streng waagerecht,
            // verlangen die durchgeschlagenen Handgelenkstellungen Winkel,
            // die Achse 5 nicht hergibt.
            Vector3 hin = new Vector3(-ort.x, 0f, -ort.z).normalized;
            Vector3 blick = Vector3.Slerp(hin, Vector3.down, b.Tilt).normalized;
            Quaternion lage = Quaternion.LookRotation(blick, Vector3.up);
            return new Pose(ort, lage * Quaternion.Euler(0f, 0f, b.RollAngle));
        }

        /// <summary>
        /// Sucht eine Bahn, auf der an <b>jeder</b> Stelle alle acht Zweige
        /// fahrbar sind.
        ///
        /// WARUM GESUCHT UND NICHT EINGETRAGEN
        /// -----------------------------------
        /// Vorgabe fuer Stand 2: eine Bahn finden, die mit allen Zweigen
        /// geht. Die eingetragene Bahn war geraten:
        /// Radius in halber Hoehe, gewaehlt, weil er sicher im Arbeitsraum
        /// liegt. Im Arbeitsraum liegen heisst aber nur, dass <b>eine</b>
        /// Loesung existiert, und der Stand will alle acht zeigen.
        ///
        /// Eine Bahn von Hand zu finden, auf der alle acht innerhalb der
        /// Gelenkgrenzen bleiben, ist Probieren. Also probiert es die Schau
        /// selbst, einmal beim Aufbauen: ein grobes Gitter aus Radius, Hoehe
        /// und Neigung, jede Bahn an <see cref="Proben"/> Stellen geprueft.
        ///
        /// Entschieden wird nach der <b>schlechtesten</b> Stelle und nicht
        /// nach dem Mittel: Eine Bahn, die neunzig Prozent der Zeit alle acht
        /// zeigt und dann kurz einbricht, ist genau die Bahn, auf der der
        /// Stand flackert. Bei Gleichstand gewinnt der groessere Radius, weil
        /// ein weit ausholender Arm mehr zeigt als ein eingeklappter.
        ///
        /// Findet sich nichts Besseres, bleibt die beste gefundene Bahn
        /// stehen und die Tafel sagt, wie viele es dort sind. Lieber sechs
        /// von acht mit ehrlicher Zahl als acht von acht mit erfundener.
        /// </summary>
        private Zweigbahn BesteZweigbahn()
        {
            const int Proben = 32;
            var loesungen = new IkSolution[8];

            Zweigbahn beste = default;
            beste.Worst = -1;

            // DER KREIS DARF VON DER SAEULE WEG
            // ---------------------------------
            // Befund aus der Brille: *"schiebe den kreis dorthin, wo alle
            // konfigs meistens gehen"*. Ueber der Saeule geht das nicht:
            // Schulter hinten heisst A1 um 180 Grad gedreht, und A1 endet
            // bei 170. Erst ein Kreis seitlich, bei A1 um 90, laesst beide
            // Schulterlagen innerhalb der Grenzen. Deshalb sucht die Bahn
            // jetzt auch ihre Mitte, nicht nur Radius, Hoehe und Neigung.
            for (int xi = -3; xi <= 3; xi++)
            for (int zi = -3; zi <= 3; zi++)
            for (int ri = 0; ri < 4; ri++)
            for (int hi = 0; hi < 6; hi++)
            for (int ni = 0; ni < 4; ni++)
            for (int wi = 0; wi < 4; wi++)
            {
                var kandidat = new Zweigbahn
                {
                    CenterX = xi * 0.25f,
                    CenterZ = zi * 0.25f,
                    Radius = 0.15f + ri * 0.10f,
                    Height = -0.45f + hi * 0.30f,
                    Tilt = ni * 0.32f,
                    RollAngle = wi * 90f,
                };

                int schlechteste = 8;
                int summe = 0;
                for (int s = 0; s < Proben; s++)
                {
                    Pose pose = AufDerBahn(kandidat, s * Mathf.PI * 2f / Proben);
                    int treffer = roboter.SolveAll(pose, loesungen);

                    int fahrbar = 0;
                    for (int i = 0; i < treffer; i++)
                        if (loesungen[i].Reachable
                            && AufGrenzenBringen(loesungen[i].Joints)) fahrbar++;

                    summe += fahrbar;
                    if (fahrbar < schlechteste) schlechteste = fahrbar;
                    if (schlechteste == 0) break;   // hoffnungslos, naechster
                }

                kandidat.Worst = schlechteste;
                kandidat.Mean = summe / (float)Proben;

                bool besser = kandidat.Worst > beste.Worst
                              || (kandidat.Worst == beste.Worst
                                  && (kandidat.Mean > beste.Mean + 0.01f
                                      || (Mathf.Abs(kandidat.Mean - beste.Mean) <= 0.01f
                                          && kandidat.Radius > beste.Radius)));
                if (besser) beste = kandidat;
            }

            // Welche Haltungen es sind, die ueberall gehen: je Index die
            // Zahl der Proben, an denen sie fahrbar war.
            var jeHaltung = new int[8];
            for (int s = 0; s < Proben; s++)
            {
                Pose pose = AufDerBahn(beste, s * Mathf.PI * 2f / Proben);
                int treffer = roboter.SolveAll(pose, loesungen);
                for (int i = 0; i < treffer; i++)
                    if (loesungen[i].Reachable
                        && AufGrenzenBringen(loesungen[i].Joints)) jeHaltung[i]++;
            }
            var haltungsnamen = new string[8];
            for (int i = 0; i < 8; i++) haltungsnamen[i] = ZweigName(i);
            Debug.Log("[Showcase] Branch path, drivable samples per posture "
                      + $"(of {Proben}): " + string.Join(", ", jeHaltung)
                      + "; postures: " + string.Join(" | ", haltungsnamen));
            Debug.Log($"[Showcase] Branch path searched: centre ({beste.CenterX:F2}, "
                      + $"{beste.CenterZ:F2}), radius {beste.Radius:F2} m, "
                      + $"height {beste.Height:F2} m, tilt {beste.Tilt:F2}, "
                      + $"roll {beste.RollAngle:F0}; at least {beste.Worst} of 8 "
                      + $"drivable everywhere, {beste.Mean:F1} on average.");
            return beste;
        }

        /// <summary>
        /// Zeichnet die gefundene Bahn als Linie, damit man sieht, worauf
        /// sich die acht Haltungen beziehen.
        /// </summary>
        private static LineRenderer Sollbahn(Transform buehne, Zweigbahn b)
        {
            var linie = new GameObject("Sollbahn").AddComponent<LineRenderer>();
            linie.transform.SetParent(buehne, false);
            linie.useWorldSpace = false;
            linie.loop = true;
            linie.positionCount = 96;
            linie.startWidth = 0.006f;
            linie.endWidth = 0.006f;
            var farbe = new Color(1f, 0.78f, 0.25f, 0.55f);
            linie.sharedMaterial = VisualMaterial.Unlit(farbe);
            linie.startColor = farbe;
            linie.endColor = farbe;
            for (int i = 0; i < linie.positionCount; i++)
                linie.SetPosition(i, AufDerBahn(
                    b, i * Mathf.PI * 2f / linie.positionCount).position);
            return linie;
        }

        /// <summary>
        /// Dieselbe Bahn, in Stuecke zerlegt: gruen, wo die Haltung fahrbar
        /// ist, rot, wo nicht. Je Farbe ein eigenes Material, weil URP
        /// Unlit die Vertexfarben nicht nimmt. Jedes Stueck reicht eine
        /// halbe Probe ueber seine Proben hinaus, damit keine Luecken
        /// bleiben.
        /// </summary>
        private static GameObject FarbigeSollbahn(Transform buehne, Zweigbahn b,
                                                  bool[] fahrbar, string name)
        {
            var wurzel = new GameObject(name);
            wurzel.transform.SetParent(buehne, false);

            int n = fahrbar.Length;
            if (n == 0) return wurzel;
            float schritt = Mathf.PI * 2f / n;
            Material gruen = VisualMaterial.Unlit(new Color(0.45f, 0.90f, 0.55f, 1f));
            Material rot = VisualMaterial.Unlit(new Color(1f, 0.30f, 0.25f, 1f));

            // An einem Farbwechsel beginnen, damit kein Stueck ueber das
            // Ende des Feldes reicht.
            int anfang = 0;
            for (int i = 0; i < n; i++)
                if (fahrbar[i] != fahrbar[(i + n - 1) % n]) { anfang = i; break; }

            int erledigt = 0;
            while (erledigt < n)
            {
                int von = anfang + erledigt;
                bool zustand = fahrbar[von % n];
                int laenge = 1;
                while (erledigt + laenge < n && fahrbar[(von + laenge) % n] == zustand)
                    laenge++;

                bool ganz = laenge == n;
                var linie = new GameObject(zustand ? "fahrbar" : "nicht fahrbar")
                    .AddComponent<LineRenderer>();
                linie.transform.SetParent(wurzel.transform, false);
                linie.useWorldSpace = false;
                linie.loop = ganz;
                linie.startWidth = 0.010f;
                linie.endWidth = 0.010f;
                linie.sharedMaterial = zustand ? gruen : rot;
                linie.startColor = Color.white;
                linie.endColor = Color.white;

                // Zwei Punkte je Probe; das geschlossene Stueck ohne den
                // doppelten Endpunkt.
                int punkte = ganz ? 2 * n : 2 * laenge + 1;
                linie.positionCount = punkte;
                float a0 = (von - 0.5f) * schritt;
                for (int p = 0; p < punkte; p++)
                    linie.SetPosition(p, AufDerBahn(b, a0 + p * 0.5f * schritt).position);

                erledigt += laenge;
            }
            return wurzel;
        }


        /// <summary>
        /// Der Winkel von Achse 3, bei dem der Arm gestreckt ist.
        ///
        /// WARUM GESUCHT UND NICHT GERECHNET
        /// ---------------------------------
        /// Rechnen liesse sich das aus a2 und c3, und genau das waere die
        /// Stelle, an der eine Vorzeichenkonvention sich raecht. Die Kette
        /// weiss es besser: Gestreckt ist der Arm, wenn der
        /// Handgelenkpunkt am weitesten von der Schulter weg ist. Also
        /// einmal durchfahren und nachsehen.
        ///
        /// Bei einem OPW-Arm schneiden sich die Achsen 4, 5 und 6 in einem
        /// Punkt, deshalb ist der Rahmen von Achse 4 der Handgelenkpunkt und
        /// der von Achse 2 die Schulter.
        ///
        /// Das Ergebnis steht in <b>Grad</b>, weil der Stand in Grad rechnet.
        /// </summary>
        private float EllbogenGestreckt()
        {
            var punkte = new Vector3[kette.Dof];
            var achsen = new Vector3[kette.Dof];
            var q = new float[kette.Dof];
            q[1] = -Mathf.PI * 0.5f;

            float bester = 0f;
            float weiteste = -1f;

            // Ein Grad Schrittweite ueber den ganzen zulaessigen Bereich.
            float unten = Kr10UntereGrenzen[2];
            float oben = Kr10ObereGrenzen[2];
            for (float a = unten; a <= oben; a += Mathf.Deg2Rad)
            {
                q[2] = a;
                kette.Frames(q, Pose.identity, punkte, achsen);
                float d = Vector3.Distance(punkte[1], punkte[3]);
                if (d > weiteste) { weiteste = d; bester = a; }
            }

            Debug.Log($"[Showcase] Elbow stretched at A3 = "
                      + $"{bester * Mathf.Rad2Deg:F1} degrees, shoulder to "
                      + $"wrist {weiteste:F3} m.");
            return bester * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Der Winkel von A2, bei dem der Handgelenkpunkt genau ueber der
        /// Achse 1 steht, bei A3 = <see cref="SchulterA3"/>. Das ist die
        /// Schultersingularitaet, und sie wird gesucht statt geschaetzt.
        ///
        /// WARUM GESUCHT
        /// -------------
        /// Vorher stand hier -160 Grad mit 40 Grad Hub, also -200 bis -120.
        /// A2 des KR 10 endet bei -190. Die Bahn lief in die Grenze, wurde
        /// dort abgeschnitten und stand eine Weile still. In der Brille
        /// sah das aus wie eine Kollision: *"die dritte Singularitaet hat
        /// einen pfad, der lange an einem ende anhaelt"*. Jetzt liegt die
        /// Bahn um den gefundenen Winkel, mit einem Hub, der vor den
        /// Grenzen umkehrt.
        /// </summary>
        private float SchulterUmschlag()
        {
            var punkte = new Vector3[kette.Dof];
            var achsen = new Vector3[kette.Dof];
            var q = new float[kette.Dof];
            q[2] = SchulterA3 * Mathf.Deg2Rad;

            float bester = 0f;
            float naechster = float.MaxValue;
            for (float a = Kr10UntereGrenzen[1]; a <= Kr10ObereGrenzen[1]; a += Mathf.Deg2Rad)
            {
                q[1] = a;
                kette.Frames(q, Pose.identity, punkte, achsen);

                // Abstand des Handgelenkpunkts (Ursprung von A5) von der
                // Geraden der Achse 1.
                Vector3 a1 = achsen[0].normalized;
                Vector3 d = punkte[4] - punkte[0];
                float abstand = (d - a1 * Vector3.Dot(d, a1)).magnitude;
                if (abstand < naechster) { naechster = abstand; bester = a; }
            }
            Debug.Log($"[Showcase] Shoulder singularity at A2 = "
                      + $"{bester * Mathf.Rad2Deg:F1} degrees (A3 = {SchulterA3:F0}), "
                      + $"wrist {naechster * 1000f:F1} mm off axis 1.");
            return bester * Mathf.Rad2Deg;
        }

        /// <summary>A3 waehrend der Schultersingularitaet: angewinkelt, damit das Handgelenk ueber die Saeule kommt.</summary>
        private const float SchulterA3 = 140f;

        /// <summary>
        /// Wie die achte Loesung heisst, die <see cref="OpwRobot.SolveAll"/>
        /// an diesen Platz schreibt.
        ///
        /// Die Reihenfolge ist keine Vermutung, sie steht im Loeser:
        /// Er baut vier Armstellungen (Achse 1 vorwaerts oder rueckwaerts
        /// greifend, mal zwei Ellbogenlagen) und gibt zu jeder <b>zwei</b>
        /// Handgelenkstellungen aus, normal und durchgeschlagen. Der Index
        /// ist also <c>Armstellung * 2 + Handgelenk</c>.
        /// </summary>
        private static string ZweigName(int index)
        {
            int arm = index / 2;
            bool hinten = (arm % 2) == 1;
            bool ellbogenUnten = arm >= 2;
            bool durchgeschlagen = (index % 2) == 1;

            return (hinten ? "Shoulder back" : "Shoulder front")
                   + (ellbogenUnten ? ", elbow down" : ", elbow up")
                   + (durchgeschlagen ? ", wrist flipped" : ", wrist normal");
        }

        // --- 3: Jacobi und Manipulierbarkeit -----------------------------------

        private void StandJacobi(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Jacobian and manipulability",
                "The Jacobian matrix tells how a joint motion acts at the "
                + "tool. The ellipsoid shows in which direction the arm is "
                + "easily fast and in which it is not.");

            var arm = new ShowcaseChain(stand.Stage, kette,
                                        new Color(0.75f, 0.75f, 0.8f));
            ShowcaseModel modell = Modell(stand, arm);
            Transform ellipsoid = Kugel(stand.Stage, 1f, new Color(0.3f, 0.7f, 1f, 0.33f), true);
            var achsenGedaechtnis = new[] { Vector3.right, Vector3.up, Vector3.forward };

            float[] q = new float[6];
            Anmelden(stand, t =>
            {
                q[0] = 20f * Mathf.Sin(t * 0.3f);
                q[1] = -45f + 25f * Mathf.Sin(t * 0.45f);
                q[2] = 70f + 20f * Mathf.Cos(t * 0.35f);
                q[3] = 0f; q[4] = 55f; q[5] = 0f;
                arm.Set(q);
                modell?.Set(arm.QRadians);

                // Bogenmass, nicht Grad: Die Kette rechnet intern so, und
                // ShowcaseChain hat gerade umgerechnet.
                double[,] j = kette.Jacobian(arm.QRadians, arm.Base);
                JacobianAnalysis a = JacobianAnalysis.Compute(j);

                Hauptachsen(ellipsoid, arm.Tcp.position,
                            a.TranslationalDirections, a.TranslationalValues, 0.35f, achsenGedaechtnis);

                stand.Readout($"Semi-axes  {a.TranslationalValues[0]:F3} / "
                                + $"{a.TranslationalValues[1]:F3} / "
                                + $"{a.TranslationalValues[2]:F3}");
            });
        }

        // --- 4: Nachgiebigkeit ------------------------------------------------

        private void StandNachgiebigkeit(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Cartesian compliance",
                "From the Jacobian and the joint stiffnesses follows how far "
                + "the tool yields under a force. <b>The long axis is the "
                + "soft direction</b>, not the stiff one.");

            var arm = new ShowcaseChain(stand.Stage, kette,
                                        new Color(0.95f, 0.72f, 0.45f));
            ShowcaseModel modell = Modell(stand, arm);
            Transform ellipsoid = Kugel(stand.Stage, 1f, new Color(1f, 0.45f, 0.35f, 0.33f), true);
            var achsenGedaechtnis = new[] { Vector3.right, Vector3.up, Vector3.forward };

            var steifigkeit = new float[6];
            for (int i = 0; i < 6; i++) steifigkeit[i] = 2.0e5f;   // Nm/rad

            float[] q = new float[6];
            Anmelden(stand, t =>
            {
                q[0] = 15f * Mathf.Sin(t * 0.25f);
                q[1] = -40f + 30f * Mathf.Sin(t * 0.4f);
                q[2] = 65f + 25f * Mathf.Cos(t * 0.3f);
                q[3] = 0f; q[4] = 50f; q[5] = 0f;
                arm.Set(q);
                modell?.Set(arm.QRadians);

                double[,] j = kette.Jacobian(arm.QRadians, arm.Base);
                ComplianceResult c = CartesianCompliance.Compute(j, steifigkeit);

                Hauptachsen(ellipsoid, arm.Tcp.position,
                            c.TranslationalAxes, c.TranslationalValues, 4.0e4f, achsenGedaechtnis);

                double weich = c.TranslationalValues[0];
                stand.Readout($"softest direction {weich * 1e6:F1} um/N   "
                                + $"stiffest {c.TranslationalValues[2] * 1e6:F1} um/N   "
                                + $"joints {steifigkeit[0] / 1000f:F0} kNm/rad");
            });

            // Die Gelenksteifigkeit ist die Eingangsgroesse, aus der die
            // ganze Nachgiebigkeit folgt. Sie veraendern zu koennen macht den
            // Zusammenhang anfassbar: Halb so steife Gelenke, doppelt so
            // langes Ellipsoid.
            stand.AddButton("Stiffer", () =>
            {
                for (int i = 0; i < steifigkeit.Length; i++) steifigkeit[i] *= 2f;
            });
            stand.AddButton("Softer", () =>
            {
                for (int i = 0; i < steifigkeit.Length; i++) steifigkeit[i] *= 0.5f;
            });
        }

        // --- 5: Singularitaeten -------------------------------------------------

        private void StandSingularitaeten(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Singularities",
                Singularitaetstext(0));

            var arm = new ShowcaseChain(stand.Stage, kette,
                                        new Color(0.8f, 0.8f, 0.85f));
            ShowcaseModel modell = Modell(stand, arm);
            var zeichner = Zeichner(stand.Stage, 0.15f);

            // ZWEI LANGE LINIEN STATT SECHS DREIBEINE
            // ---------------------------------------
            // Befund aus der Brille: Sichtbar sind vier Achsen, waehrend der
            // Text von Achse 4, 5 und 6 spricht.
            //
            // Das ist richtig gesehen und trotzdem kein Fehler. Bei einem
            // OPW-Arm schneiden sich die Achsen 4, 5 und 6 in einem Punkt,
            // dem Handgelenkpunkt. Drei Dreibeine an derselben Stelle sehen
            // aus wie eines, und von sechs bleiben sichtbar vier.
            //
            // Genau das ist der Lehrinhalt: Bei Achse 5 = 0 fallen die
            // <b>Linien</b> von Achse 4 und Achse 6 zusammen, und der Arm
            // verliert eine Drehrichtung. Eine Linie zeigt das, ein Dreibein
            // am selben Punkt nicht. Also zwei lange Linien durch das
            // Handgelenk, und der Winkel zwischen ihnen auf der Tafel: Er
            // laeuft sichtbar gegen null und wieder auf.
            //
            // Dass von sechs Achsen vier zu sehen sind, steht seit dem
            // 11.11. auch im Tafeltext. Eine Darstellung, die man erklaeren
            // muss, muss sich auch erklaeren.
            LineRenderer Achslinie(Color farbe)
            {
                var l = new GameObject("Achslinie").AddComponent<LineRenderer>();
                l.transform.SetParent(stand.Stage, false);
                l.useWorldSpace = true;
                l.positionCount = 2;
                l.startWidth = 0.012f;
                l.endWidth = 0.012f;
                l.sharedMaterial = VisualMaterial.Overlay(farbe);
                l.startColor = Color.white;
                l.endColor = Color.white;
                return l;
            }

            LineRenderer linie4 = Achslinie(new Color(0.35f, 0.75f, 1f, 0.9f));
            LineRenderer linie6 = Achslinie(new Color(1f, 0.55f, 0.35f, 0.9f));

            // Die verlorene Richtung, magenta, durch den Werkzeugpunkt. Sie
            // erscheint nur, solange die Einteilung eine Singularitaet
            // meldet; sonst gibt es nichts zu zeigen.
            LineRenderer linieVerloren = Achslinie(new Color(1f, 0.3f, 0.9f, 0.95f));
            linieVerloren.enabled = false;

            var punkte = new Vector3[kette.Dof];
            var achsen = new Vector3[kette.Dof];

            // DREI ARTEN, NICHT NUR EINE
            // --------------------------
            // Vorgabe: ein Knopf, der auch die Ellbogensingularitaet zeigt.
            //
            // Die Handgelenkssingularitaet ist die haeufigste und die am
            // leichtesten zu zeigende, aber sie ist nicht die einzige, und
            // <see cref="JacobianAnalysis"/> kennt alle drei. Der Knopf
            // schaltet durch sie hindurch, und der Klassifizierer sagt
            // jeweils, was er sieht -- die Schau behauptet es nicht, sie
            // fragt nach.
            int art = 0;
            string[] arten = { "wrist", "elbow", "shoulder" };
            float gestreckt = EllbogenGestreckt();
            float umschlag = SchulterUmschlag();
            // Hub so, dass die Bahn 2 Grad vor den Grenzen von A2 umkehrt.
            float umschlagHub = Mathf.Min(40f,
                umschlag - Kr10UntereGrenzen[1] * Mathf.Rad2Deg - 2f,
                Kr10ObereGrenzen[1] * Mathf.Rad2Deg - umschlag - 2f);

            // STILLSTEHEN IN DER SINGULARITAET
            // --------------------------------
            // Vorgabe: ein Knopf, der in die jeweilige Singularitaet springt
            // und dort stillsteht.
            //
            // Das ist mehr als Bequemlichkeit. Im Vorbeifahren ist der
            // singulaere Punkt genau ein Augenblick lang da, und wer
            // hinsieht, hat ihn schon verpasst. Im Stillstand kann man um
            // den Arm herumgehen und nachsehen, dass die beiden Linien
            // wirklich eine sind.
            //
            // Gehalten wird nicht die Zeit, sondern die Lage: <c>halten</c>
            // setzt die Winkel auf genau die Stelle, an der die Art ihre
            // Singularitaet hat. Ein eingefrorener Takt waere ungenau, denn
            // er haelt da an, wo der Finger war.
            bool halten = false;

            // DER NULLRAUM
            // ------------
            // Befund aus der Brille: *"wir sollten den nun fehlenden
            // Freiheitsgrad darstellen... und vielleicht auch den nullraum
            // indem man mit einer loesung des homogenen LGS ansteuert. dann
            // sieht man auch, dass die Singularitaet meist lokal ist."*
            //
            // In der Singularitaet verliert die Jacobi-Matrix einen Rang.
            // Zwei Dinge folgen daraus, und beide sind hier zu sehen:
            // Links verschwindet eine Richtung des Werkzeugs (die magenta
            // Linie), rechts entsteht ein Nullraum der Gelenke: ein Vektor
            // q' mit J q' = 0, also eine Gelenkbewegung, die den
            // Werkzeugpunkt nicht bewegt. Er ist der Eigenvektor von J^T J
            // zum kleinsten Eigenwert. Die Nullraumfahrt pendelt die Gelenke
            // entlang dieses Vektors; die Tafel zeigt, wie weit der
            // Werkzeugpunkt dabei driftet und wie sigma_min wieder steigt,
            // sobald die Gelenke die Stelle verlassen. Das ist der Beleg,
            // dass eine Singularitaet ein Ort ist und kein Gebiet.
            bool nullraum = false;
            float[] singulaer = new float[6];
            double[] nullvektor = null;
            Vector3 festerTcp = Vector3.zero;
            double sigmaFest = 0.0;
            const float NullHub = 25f;
            stand.AddButton("Other singularity", () =>
            {
                art = (art + 1) % arten.Length;
                nullvektor = null;
                stand.Explain(Singularitaetstext(art));
            });
            // DREI ZUSTAENDE, DIE SICH AUSSCHLIESSEN
            // ------------------------------------
            // Befund vom 16.11.: "Keep moving" und "Jump in" sollen sich
            // gegenseitig abschalten. Vorher liess "Keep moving" die
            // Nullraumfahrt an, und der Arm hing zwischen zwei Modi. Jetzt
            // gilt: Bewegen, Halten oder Nullraum, und jeder Knopf fuehrt
            // in genau einen davon. Der aktive Knopf leuchtet.
            Button halteKnopf = stand.AddButton("Jump in", null);
            Button nullKnopf = stand.AddButton("Null-space motion", null);
            void Knoepfe()
            {
                ShowcaseStyle.SetButtonLabel(
                    halteKnopf, halten ? "Keep moving" : "Jump in");
                ShowcaseStyle.SetButtonLit(halteKnopf, halten && !nullraum);
                ShowcaseStyle.SetButtonLabel(
                    nullKnopf, nullraum ? "Null-space: on" : "Null-space motion");
                ShowcaseStyle.SetButtonLit(nullKnopf, nullraum);
            }
            halteKnopf.onClick.AddListener(() =>
            {
                // Halten oder Nullraum verlassen heisst: weiterfahren.
                halten = !halten;
                nullraum = false;
                nullvektor = null;
                Knoepfe();
            });
            nullKnopf.onClick.AddListener(() =>
            {
                nullraum = !nullraum;
                nullvektor = null;
                // Die Nullraumfahrt braucht die gehaltene Lage; sie zu
                // beenden laesst den Arm in der Singularitaet stehen.
                halten = true;
                Knoepfe();
            });

            void Nullraumfahrt(float[] werte, float zeit)
            {
                if (nullvektor == null)
                {
                    System.Array.Copy(werte, singulaer, 6);
                    var rad = new float[6];
                    for (int i = 0; i < 6; i++) rad[i] = singulaer[i] * Mathf.Deg2Rad;

                    double[,] j = kette.Jacobian(rad, arm.Base);
                    SymmetricEigen.Decompose(
                        SmallMatrix.Multiply(SmallMatrix.Transpose(j), j),
                        out double[] eigen, out double[,] vektoren);

                    // Eigenwerte kommen absteigend, der Nullraum ist die
                    // letzte Spalte. Skaliert auf 1 in der groessten
                    // Komponente, damit NullHub ein Winkel in Grad ist.
                    int letzte = eigen.Length - 1;
                    nullvektor = new double[6];
                    double groesster = 1e-9;
                    for (int i = 0; i < 6; i++)
                    {
                        nullvektor[i] = vektoren[i, letzte];
                        groesster = System.Math.Max(groesster, System.Math.Abs(nullvektor[i]));
                    }
                    for (int i = 0; i < 6; i++) nullvektor[i] /= groesster;

                    festerTcp = kette.Frames(rad, arm.Base, (Pose[])null).position;
                    sigmaFest = JacobianAnalysis.Compute(j, 0.5f).SmallestSingularValue;
                }

                float hub = Mathf.Sin(zeit * 1.2f) * NullHub;
                for (int i = 0; i < 6; i++)
                    werte[i] = singulaer[i] + (float)nullvektor[i] * hub;
            }

            float[] q = new float[6];
            Anmelden(stand, t =>
            {
                if (halten)
                {
                    // Die Lage, in der die jeweilige Art genau singulaer
                    // ist. Fuer das Handgelenk ist das A5 = 0, fuer den
                    // Ellbogen die gestreckte Lage, fuer die Schulter der
                    // Punkt, an dem das Handgelenk auf Achse 1 steht.
                    switch (art)
                    {
                        case 1:
                            q[0] = 0f; q[1] = -90f; q[2] = gestreckt;
                            q[3] = 0f; q[4] = 45f; q[5] = 0f;
                            break;
                        case 2:
                            q[0] = 0f; q[1] = umschlag; q[2] = SchulterA3;
                            q[3] = 0f; q[4] = 45f; q[5] = 0f;
                            break;
                        default:
                            q[0] = 0f; q[1] = -30f; q[2] = 60f;
                            q[3] = 0f; q[4] = 0f; q[5] = 0f;
                            break;
                    }
                    if (nullraum) Nullraumfahrt(q, t);
                    Zeigen(q);
                    return;
                }

                switch (art)
                {
                    case 1:
                        // ELLBOGEN: Der Arm faehrt durch seine gestreckte
                        // Lage. Dort liegen Oberarm und Unterarm auf einer
                        // Linie, und die Hand kann nicht weiter hinaus --
                        // jede Bewegung nach aussen braucht unendliche
                        // Gelenkgeschwindigkeit.
                        //
                        // Welcher Winkel das ist, wird nicht geraten:
                        // EllbogenGestreckt sucht ihn aus der Kette.
                        q[0] = 0f; q[1] = -90f;
                        q[2] = gestreckt + 35f * Mathf.Sin(t * 0.6f);
                        q[3] = 0f; q[4] = 45f; q[5] = 0f;
                        break;

                    case 2:
                        // SCHULTER: Der Handgelenkpunkt wandert ueber die
                        // Achse 1 hinweg. Steht er genau darauf, dreht
                        // Achse 1 den Punkt nicht mehr -- der Arm muss
                        // umschlagen, um seitlich weiterzukommen.
                        q[0] = 0f;
                        q[1] = umschlag + umschlagHub * Mathf.Sin(t * 0.5f);
                        q[2] = SchulterA3;
                        q[3] = 0f; q[4] = 45f; q[5] = 0f;
                        break;

                    default:
                        // Achse 5 durch null fahren: das ist die
                        // Handgelenkssingularitaet.
                        q[0] = 0f; q[1] = -30f; q[2] = 60f; q[3] = 0f;
                        q[4] = 60f * Mathf.Sin(t * 0.65f);
                        q[5] = 0f;
                        break;
                }

                Zeigen(q);
            });

            // Alles, was nach dem Setzen der Winkel zu tun ist. Steht fuer
            // sich, weil es der Halteknopf genauso braucht wie der Takt: Im
            // Stillstand sollen Linien, Dreibeine und Messwerte dieselben
            // sein wie in der Fahrt, nur eben stehend.
            void Zeigen(float[] werte)
            {
                for (int i = 0; i < 6; i++)
                    werte[i] = Mathf.Clamp(werte[i],
                                           Kr10UntereGrenzen[i] * Mathf.Rad2Deg,
                                           Kr10ObereGrenzen[i] * Mathf.Rad2Deg);

                arm.Set(werte);
                modell?.Set(arm.QRadians);

                // Die ersten drei Dreibeine bleiben, sie sitzen weit
                // auseinander. Am Handgelenk nur noch eines, damit die
                // beiden Linien nicht in einem Knaeuel verschwinden.
                // z auf der realen Gelenkachse, wie an Stand 0.
                for (int i = 0; i < 4 && i < arm.JointFrame.Length; i++)
                    zeichner.DrawFrame("A" + (i + 1), arm.JointTriad(i),
                        0.14f, 1f, false, "A" + (i + 1));

                kette.Frames(arm.QRadians, arm.Base, punkte, achsen);
                Vector3 handgelenk = punkte[kette.Dof - 1];
                Vector3 a4 = achsen[3].normalized;
                Vector3 a6 = achsen[5].normalized;

                linie4.SetPosition(0, handgelenk - a4 * 0.32f);
                linie4.SetPosition(1, handgelenk + a4 * 0.32f);
                linie6.SetPosition(0, handgelenk - a6 * 0.26f);
                linie6.SetPosition(1, handgelenk + a6 * 0.26f);

                // Der Winkel zwischen zwei Geraden, nicht zwischen zwei
                // Pfeilen: 180 Grad ist dieselbe Gerade wie 0 Grad, und beide
                // bedeuten dieselbe verlorene Richtung.
                float winkel = Vector3.Angle(a4, a6);
                if (winkel > 90f) winkel = 180f - winkel;

                SingularityDiagnosis d = JacobianAnalysis.Classify(kette, arm.QRadians, arm.Base);
                string farbe = d.Kind == SingularityKind.None ? "#9fe8b0" : "#ffb86b";

                // DIE VERLORENE RICHTUNG
                // ----------------------
                // Die Singulaerwerte des Verschiebungs- und des Drehteils
                // kommen absteigend, die dritte Richtung ist also die
                // schwaechste. Beim Handgelenk ist eine Drehung verloren,
                // beim Ellbogen und an der Schulter eine Verschiebung.
                double[,] jacobi = kette.Jacobian(arm.QRadians, arm.Base);
                JacobianAnalysis a = JacobianAnalysis.Compute(jacobi, 0.5f);
                bool verloren = d.Kind != SingularityKind.None;
                linieVerloren.enabled = verloren;
                string verlorenText = "";
                if (verloren)
                {
                    bool drehung = d.Kind == SingularityKind.Wrist;
                    Vector3 richtung = drehung ? a.RotationalDirections[2]
                                               : a.TranslationalDirections[2];
                    Vector3 tcp = arm.Tcp.position;
                    linieVerloren.SetPosition(0, tcp - richtung * 0.3f);
                    linieVerloren.SetPosition(1, tcp + richtung * 0.3f);
                    verlorenText = drehung
                        ? $"{ZeilenUmbruch}<color=#ff4de6>Magenta</color>: the lost rotation axis through the tool point."
                        : $"{ZeilenUmbruch}<color=#ff4de6>Magenta</color>: the lost direction of motion at the tool point.";
                }

                string nullText = "";
                if (nullraum && nullvektor != null)
                {
                    float drift = Vector3.Distance(arm.Tcp.position, festerTcp);
                    nullText = $"{ZeilenUmbruch}Null space: the joints follow J·q̇ = 0, "
                               + $"the tool point drifts {drift * 1000f:F1} mm.  "
                               + $"σ_min now {a.SmallestSingularValue:F4}, "
                               + $"at the singularity {sigmaFest:F4}.";
                }

                stand.Readout($"Shown: {arten[art]}   A5 = {q[4]:F1}°   "
                                + $"<color=#5bbfff>A4</color> to "
                                + $"<color=#ff8c59>A6</color>: {winkel:F1}°"
                                + $"{ZeilenUmbruch}<color={farbe}>{d.Kind}</color>  "
                                + $"{d.Reason}  (closeness {d.Closeness:F3})"
                                + verlorenText + nullText);
            }
        }

        /// <summary>
        /// Die Erklaerung zu einer der drei Arten von Singularitaet.
        ///
        /// WARUM JE ART EINE
        /// -----------------
        /// Befund aus der Brille: *"der text beschreibt die q5 Singularitaet
        /// auch wenn ich durch die anderen durchklicke"*. Der Stand zeigte
        /// drei Dinge und erklaerte eines. Wer den Ellbogen sieht und das
        /// Handgelenk liest, sucht den Fehler bei sich.
        /// </summary>
        private static string Singularitaetstext(int art)
        {
            const string gemeinsam =
                "\n\nAxes 4, 5 and 6 intersect in one point. Three frames "
                + "in the same place look like one, so of six axes only four "
                + "can be told apart. That is why the two "
                + "<color=#5bbfff>lines</color> of A4 and "
                + "<color=#ff8c59>A6</color> are shown.\n\n"
                + "<b>Jump in</b> holds the arm exactly in the singularity "
                + "so you can walk around it. While it is singular, a "
                + "<color=#ff4de6>magenta line</color> at the tool point "
                + "marks the lost degree of freedom: a direction it cannot "
                + "move in, or an axis it cannot turn about.\n\n"
                + "<b>Null-space motion</b> holds the singular pose and moves "
                + "the joints along a solution of J·q̇ = 0: the joints move, "
                + "the tool point does not. Watch σ_min below. It rises as "
                + "soon as the joints leave the exact spot: a singularity is "
                + "a place, not a region.";

            switch (art)
            {
                case 1:
                    return "<b>Elbow singularity.</b> The arm passes through "
                           + "its stretched pose. There, upper arm and forearm "
                           + "lie on one line, and the hand cannot go any "
                           + "further out: any motion outward would need "
                           + "infinite joint velocity. Lost is the direction "
                           + "<b>radially outward</b>."
                           + gemeinsam;
                case 2:
                    return "<b>Shoulder singularity.</b> The wrist point "
                           + "passes over axis 1. When it sits exactly on it, "
                           + "axis 1 no longer moves it anywhere, and the arm "
                           + "has to flip over to continue sideways. Lost is "
                           + "the direction <b>tangential around the "
                           + "column</b>."
                           + gemeinsam;
                default:
                    return "<b>Wrist singularity.</b> At axis 5 = 0 the "
                           + "rotation axes 4 and 6 lie on one line. Then there "
                           + "are two axes for one rotation, and one direction "
                           + "is lost: the tool can no longer turn <b>about the "
                           + "missing transverse axis</b>."
                           + gemeinsam;
            }
        }

        // --- 6: Arbeitsraum -----------------------------------------------------

        private void StandArbeitsraum(int nr)
        {
            // Der Tafeltext ohne Flaeche. Die Flaeche baut das Modul
            // Workspace an (WorkspaceStationHook) und ergaenzt dann den Text.
            const string erklaerung =
                "Where can the hand get to? OPW model after the dimensions "
                + "of the KUKA KR 10 R1100 sixx, joint limits from its "
                + "URDF. The hand is the centre of the flange, the tool "
                + "point without a tool.\n\n"
                + "<b>Two questions, two answers.</b> The button "
                + "<b>Reachable / dexterous</b> switches between them. Four "
                + "tool orientations are tested: a reference orientation, "
                + "the same turned a quarter turn left and right about the "
                + "vertical, and tilted a quarter turn about the sideways "
                + "axis.\n"
                + "<b>Reachable</b> means: the hand gets to this point in "
                + "<i>at least one</i> of them. A single posture is enough.\n"
                + "<b>Dexterous</b> means: the hand gets to this point in "
                + "<i>all four</i>. There you can work, not just reach.\n\n"
                + "The dexterous space is much smaller, and that is the point "
                + "of this station: a data sheet quotes the reach, planning "
                + "has to use the dexterous space.\n\n"
                + "<color=#9fe8b0>Green</color> dots lie on the outer "
                + "boundary: on each ray from the foot, the farthest point "
                + "the hand can reach. <color=#ffb86b>Orange</color> dots "
                + "lie on the boundary of the hollow around the shoulder, "
                + "measured on rays from its middle. The hand cannot get in "
                + "there because axis 3 cannot fold the forearm all the way "
                + "onto the upper arm. In the dexterous reading there is no "
                + "such hollow, because nothing near the foot is dexterous: "
                + "there the orange dots are searched on the same rays as "
                + "the green ones, from the outer boundary inwards until the "
                + "hand no longer manages all four orientations. Between "
                + "orange and green lies the dexterous space.\n\n"
                + "<b>Symmetry.</b> Everything is mirror-symmetric about the "
                + "vertical plane in which the arm stands at axis 1 = 0, "
                + "because the robot and the four orientations are. Front "
                + "and back differ: the limits of axes 2 and 3 are not "
                + "symmetric, and axis 1 stops 10 degrees short of pointing "
                + "straight back.\n\n"
                + "<b>An approximation.</b> Only a finite number of rays and "
                + "four orientations are tested, between the boundaries "
                + "everything counts as reachable, and there is no "
                + "collision check: the arm may pass through its own base. "
                + "<b>Resample</b> recomputes the dots.";

            var stand = new ShowcaseStation(transform, nr, "Workspace", erklaerung);

            var hilfsarm = new ShowcaseChain(stand.Stage, kette,
                                             new Color(0.5f, 0.55f, 0.6f), 0.02f, 0.5f);
            hilfsarm.Set(new float[6]);
            ShowcaseModel modell = Modell(stand, hilfsarm);
            modell?.Set(hilfsarm.QRadians);

            // Deutlich grober als die Vorgabe (48 x 24, 25 Vorschritte, 10
            // Halbierungen). Der Grund ist nicht Bequemlichkeit, sondern die
            // Brille: Die Abtastung laeuft in Start() auf dem Hauptfaden, und
            // jede Richtung kostet eine Reihe von Rueckwaertsrechnungen. Mit
            // der Vorgabe steht das Bild beim Betreten der Szene mehrere
            // Sekunden still, und ein stehendes Bild ist in VR nicht nur
            // unschoen, sondern unangenehm.
            //
            // 16 x 8 = 128 Richtungen reichen, um die Form und vor allem die
            // Luecke in der Mitte zu zeigen -- und darum geht es hier.
            EnvelopeSettings e = EnvelopeSettings.Default;
            e.Meridians = 16;
            e.Parallels = 8;
            e.CoarseSteps = 14;
            e.Refinements = 6;
            // Vier Ausrichtungen, und zwar spiegelbildlich zur Armebene bei
            // A1 = 0 (die y-z-Ebene der Buehne). Gemessen am 16.11.
            // (ArbeitsraumProbeTests): Mit den frueheren drei (ohne die
            // Drehung um -90 Grad) wich die Aussenschale an gespiegelten
            // Strahlen bis 110 mm ab, geschickt bis 529 mm. Mit gespiegelter
            // Menge war es 0 mm: Die Schiefe kam allein aus der Auswahl der
            // Ausrichtungen, nicht aus Gitter, Suche oder Rahmen.
            e.Orientations = new[]
            {
                Quaternion.identity,
                Quaternion.Euler(0f, 90f, 0f),
                Quaternion.Euler(0f, -90f, 0f),
                Quaternion.Euler(90f, 0f, 0f)
            };
            e.Kind = ReachabilityKind.Reachable;
            e.JointFilter = InnerhalbKr10Grenzen;

            // Die Vorgabe steht auf 1,20 m. Dieser Arm reicht aber 1,21 m
            // waagerecht (a1+c2+c3+c4) und 1,56 m gestreckt nach oben
            // (c1+c2+c3+c4): Die Abtastung war also genau an der Reichweite
            // abgeschnitten, und der Arm ragte sichtbar ueber seine eigene
            // Huelle hinaus. Am 21.10. in der Brille aufgefallen.
            //
            // 1,70 m laesst Luft nach oben, ohne die Suche nennenswert zu
            // verteuern: Sie laeuft von aussen nach innen und findet den Rand
            // dort, wo er ist.
            e.MaxRadius = 1.7f;

            stand.Readout("Sampling the workspace ...");

            // Dieser Stand hat keinen Takt: Die Punktwolke steht still,
            // sobald sie gebaut ist. Angemeldet wird er trotzdem, sonst
            // bliebe seine Buehne dauerhaft sichtbar und er waere der
            // einzige Stand, der nie schlaeft.
            //
            // Gebaut wird erst, wenn jemand davorsteht. Zehn Staende, die
            // beim Start alle rechnen, waeren genau das lange erste Bild,
            // das in VR die Sitzung gefaehrdet.
            bool gebaut = false;
            Transform huelle = null;
            int wolkenLauf = 0;

            // Was ein Anbau ueber den Haken setzt: eine eigene Zeile unter
            // den Messwerten und ein Filter, welche Punkte zu sehen sind.
            string wolkenText = "Sampling the workspace ...";
            string anbauZeile = "";
            Func<Vector3, bool> punktFilter = null;
            WorkspaceStationHook haken = null;

            Anmelden(stand, null,
                anschalten: () =>
                {
                    if (gebaut) return;
                    gebaut = true;
                    WolkeBauen();
                });

            // Der Unterschied zwischen beiden Mengen ist der eigentliche
            // Lehrinhalt dieses Standes: Der geschickte Arbeitsraum ist
            // deutlich kleiner, weil dort jede Ausrichtung erreichbar sein
            // muss und nicht nur irgendeine.
            stand.AddButton("Reachable / dexterous", () =>
            {
                e.Kind = e.Kind == ReachabilityKind.Reachable
                    ? ReachabilityKind.Dexterous
                    : ReachabilityKind.Reachable;
                NeuAbtasten();
                haken?.MeldeEinstellungen();
            });

            stand.AddButton("Resample", () =>
            {
                NeuAbtasten();
                haken?.MeldeNeuabtastung();
            });

            // Der Haken fuer Anbauten, etwa die Flaeche aus dem Modul
            // Workspace. Ihre Knoepfe kommen nach diesen beiden.
            haken = new WorkspaceStationHook(stand, this, roboter, () => e,
                InnenlochMitte, InnenlochGrenze, InnenVonAussen, erklaerung,
                zeile => { anbauZeile = zeile; Melden(); },
                filter => { punktFilter = filter; Filtern(); });
            WorkspaceStationHook.Melden(haken);

            void NeuAbtasten()
            {
                // Die alte Wolke sofort weg, die neue traegt die Koroutine
                // nach. Sie erst im Rueckruf zu ersetzen waere falsch: Dann
                // staende die alte noch da, waehrend die neue schon waechst,
                // und man saehe beide uebereinander.
                if (huelle != null) Destroy(huelle.gameObject);
                huelle = null;
                wolkenText = "Sampling the workspace ...";
                Melden();
                WolkeBauen();
            }

            void WolkeBauen()
            {
                // Ein Lauf, der von einem neueren ueberholt wurde, raeumt
                // seine Punkte selbst weg, sonst stuenden zwei Wolken da.
                int lauf = ++wolkenLauf;
                StartCoroutine(ArbeitsraumAufbauen(stand, e,
                    h =>
                    {
                        if (lauf != wolkenLauf)
                        {
                            if (h != null) Destroy(h.gameObject);
                            return;
                        }
                        huelle = h;
                        Filtern();
                    },
                    t =>
                    {
                        if (lauf != wolkenLauf) return;
                        wolkenText = t;
                        Melden();
                    }));
            }

            // Blendet die Punkte nach dem Filter des Anbaus ein und aus, etwa
            // die vor der Schnittebene. Ohne Filter sind alle zu sehen.
            void Filtern()
            {
                if (huelle == null) return;
                foreach (Transform punkt in huelle)
                    punkt.gameObject.SetActive(punktFilter == null
                                               || punktFilter(punkt.localPosition));
            }

            void Melden()
                => stand.Readout(anbauZeile.Length > 0
                    ? wolkenText + "\n" + anbauZeile
                    : wolkenText);
        }

        /// <summary>
        /// Tastet den Arbeitsraum ab und baut die Punktwolke ueber mehrere
        /// Bilder auf.
        ///
        /// WARUM NICHT EINFACH IN START
        /// ----------------------------
        /// Weil ein ueberlanges erstes Bild in VR nicht nur unschoen ist,
        /// sondern die Sitzung gefaehrdet: OpenXR erwartet, dass der
        /// Hauptfaden seine Bildfristen einhaelt. Haelt er sie nicht ein,
        /// stoppt und startet der Restarter die Sitzung neu -- und das sieht
        /// von aussen aus wie ein eingefrorener Editor.
        ///
        /// Am 21.10. ist genau das passiert, als die Schau zum ersten Mal mit
        /// Brille lief. Die Hauptursache lag woanders (eine stockende
        /// Air-Link-Verbindung hielt den Hauptfaden in <c>xrWaitFrame</c>),
        /// aber ein Aufbau, der Abtastung und ueber hundert Objekte in ein
        /// Bild packt, macht es sicher nicht besser.
        ///
        /// Also: erst zwei Bilder Ruhe, damit die Sitzung steht, dann rechnen,
        /// dann die Kugeln in kleinen Gruppen anlegen.
        /// </summary>
        private System.Collections.IEnumerator ArbeitsraumAufbauen(
            ShowcaseStation stand, EnvelopeSettings e, Action<Transform> fertig = null,
            Action<string> melden = null)
        {
            // Ohne melden schreibt die Wolke selbst auf die Tafel; der Stand
            // gibt melden mit, weil er Wolke und Flaeche zusammen anzeigt.
            if (melden == null) melden = stand.Readout;

            yield return null;
            yield return null;

            EnvelopeSample[] proben;
            try
            {
                proben = ReachabilityEnvelope.Sample(roboter, e);
            }
            catch (Exception ex)
            {
                // Lieber ein lesbarer Hinweis auf der Tafel als ein stiller
                // leerer Stand: Die Abtastung ist der einzige Schritt hier,
                // der rechnen und dabei scheitern kann.
                melden($"<color=#ff8080>Sampling failed: {ex.Message}</color>");
                yield break;
            }

            Material m = VisualMaterial.Unlit(new Color(0.55f, 0.9f, 0.6f, 1f));
            Material innenMaterial = VisualMaterial.Unlit(new Color(1f, 0.38f, 0.2f));
            var huelle = new GameObject("Huelle").transform;
            huelle.SetParent(stand.Stage, false);

            int gefunden = 0;
            int innenlochRichtungen = 0;
            int imBild = 0;

            // Der Hohlraum liegt um die Schulter, nicht am Fuss: Seine Grenze
            // wird von seiner Mitte aus gemessen (InnenlochMitte). Gibt es
            // keinen, etwa im geschickten Arbeitsraum, wird die innere Grenze
            // auf denselben Strahlen von der aeusseren aus nach innen gesucht.
            bool vonAussen = InnenVonAussen(e);
            Vector3? innenMitte = InnenlochMitte(e);
            foreach (EnvelopeSample p in proben)
            {
                if (!p.Found) continue;
                gefunden++;

                GameObject punkt = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(punkt.GetComponent<Collider>());
                punkt.transform.SetParent(huelle, false);
                punkt.transform.localPosition = p.Direction.normalized * p.Radius;
                punkt.transform.localScale = Vector3.one * 0.022f;
                punkt.GetComponent<MeshRenderer>().sharedMaterial = m;

                if (++imBild >= 16) { imBild = 0; yield return null; }

                // Von aussen: Die aeussere Grenze dieses Strahls ist schon
                // bekannt, also nicht ein zweites Mal suchen.
                float innenRadius = vonAussen
                    ? ReachabilityEnvelope.InnerRadiusFromOuter(roboter, p.Direction, p.Radius, e)
                    : innenMitte.HasValue
                        ? InnenlochGrenze(innenMitte.Value, p.Direction, e) : 0f;
                if (innenRadius > 0f)
                {
                    innenlochRichtungen++;
                    GameObject grenzpunkt = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(grenzpunkt.GetComponent<Collider>());
                    grenzpunkt.name = "Grenze Innenloch";
                    grenzpunkt.transform.SetParent(huelle, false);
                    grenzpunkt.transform.localPosition = innenMitte.Value + p.Direction * innenRadius;
                    grenzpunkt.transform.localScale = Vector3.one * 0.03f;
                    grenzpunkt.GetComponent<MeshRenderer>().sharedMaterial = innenMaterial;
                    if (++imBild >= 16) { imBild = 0; yield return null; }
                }
            }

            // Eine Zeile: Darunter kommt noch die Zeile der Flaeche, und der
            // Kasten fuer Messwerte fasst nicht mehr als drei.
            melden($"Dots ({e.Meridians} x {e.Parallels}): {gefunden} of {proben.Length} "
                            + (e.Kind == ReachabilityKind.Dexterous
                                ? "dexterous" : "reachable")
                            + "; "
                            + (vonAussen
                                ? $"inner boundary on {innenlochRichtungen} rays, "
                                  + "searched inwards from the outer one."
                                : innenMitte.HasValue
                                ? $"hollow {innenMitte.Value.y:F2} m up, "
                                  + $"{innenlochRichtungen} edge points."
                                : "no hollow found on axis 1."));
            fertig?.Invoke(huelle);
        }


        /// <summary>Ein Zeilenumbruch fuer Zeichenketten mit Interpolation.</summary>
        private const string ZeilenUmbruch = "\n";

        /// <summary>
        /// Wie weit zwei Haltungen auseinanderliegen, in Bogenmass summiert.
        ///
        /// Die Achsen zaehlen absteigend: Achse 1 bewegt den ganzen Arm,
        /// Achse 6 nur das Werkzeug. Ohne diese Gewichtung waere ein Sprung
        /// um 180 Grad in der Hand genauso teuer wie einer im Fuss, und der
        /// Arm wuerde sichtbar umschlagen, um sich eine Handdrehung zu
        /// sparen.
        /// </summary>
        internal static float Gelenkweg(float[] a, float[] b)
        {
            if (a == null || b == null) return float.MaxValue;

            float summe = 0f;
            int n = Mathf.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
                summe += Mathf.Abs(a[i] - b[i]) * (n - i);
            return summe;
        }

        private bool InnerhalbKr10Grenzen(float[] gelenke)
            => AufGrenzenBringen(gelenke, false);

        /// <summary>
        /// Prueft, ob eine Haltung fahrbar ist, und bringt sie dabei auf die
        /// Umdrehung, auf der sie es ist.
        ///
        /// DER FEHLER, DEN DAS BEHEBT
        /// --------------------------
        /// Gemessen am 11.11., nachdem die Suche nach einer Zweigbahn
        /// "ueberall mindestens 0 von 8 fahrbar" meldete -- null, auf allen
        /// 528 geprueften Bahnen. Das war kein Befund ueber den Roboter,
        /// sondern ueber die Pruefung selbst.
        ///
        /// Die geschlossene Loesung gibt Winkel aus, die nicht auf
        /// (-180, 180] gefaltet sind. Zu einem Ziel vor dem Roboter kamen
        /// etwa heraus:
        ///
        ///   A3 = 277,8 Grad   und das ist dieselbe Stellung wie -82,2
        ///   A5 = 331,4 Grad   und das ist dieselbe Stellung wie -28,6
        ///
        /// Beide liegen bequem innerhalb der Grenzen (-120..156 und
        /// -120..120) -- als Stellung. Als Zahl liegen sie weit darueber.
        /// Die alte Pruefung verglich die Zahl und verwarf fast jede Loesung.
        ///
        /// WARUM PRUEFEN UND SETZEN ZUSAMMENGEHOEREN
        /// -----------------------------------------
        /// Weil es nicht genuegt, 277,8 Grad als fahrbar zu <b>erkennen</b>.
        /// Dieser Wert geht an den Articulation Body weiter, und der hat die
        /// Gelenkgrenzen aus dem URDF: Er klemmt auf 156 Grad ab. Das Modell
        /// stuende dann woanders als das Skelett, und zwar genau dort, wo man
        /// es nicht erklaeren kann.
        ///
        /// Mit <paramref name="setzen"/> wird die Haltung deshalb an Ort und
        /// Stelle auf die passende Umdrehung gebracht. Die Stellung des
        /// Roboters aendert sich dadurch nicht, nur die Zahl, mit der man sie
        /// hinschreibt.
        /// </summary>
        internal static bool AufGrenzenBringen(float[] gelenke, bool setzen = true)
        {
            if (gelenke == null || gelenke.Length < Kr10UntereGrenzen.Length)
                return false;

            // Ein Zehntelgrad Nachsicht: Die Grenzen aus dem URDF und die
            // Loesung sind beides Gleitkommazahlen, und eine Haltung genau
            // auf der Grenze soll nicht an der letzten Stelle scheitern.
            const float Luft = 0.0017f;

            for (int i = 0; i < Kr10UntereGrenzen.Length; i++)
            {
                float q = gelenke[i];
                bool passt = false;

                // Zwei Umdrehungen in jede Richtung reichen: A6 laesst
                // -350..350 Grad zu, das ist nicht einmal eine ganze
                // Umdrehung mehr als die Loesung je liefert.
                for (int k = -2; k <= 2 && !passt; k++)
                {
                    float v = q + k * 2f * Mathf.PI;
                    if (v < Kr10UntereGrenzen[i] - Luft) continue;
                    if (v > Kr10ObereGrenzen[i] + Luft) continue;

                    passt = true;
                    if (setzen) gelenke[i] = v;
                }

                if (!passt) return false;
            }
            return true;
        }

        /// <summary>Wie weit von der Mitte des Hohlraums nach seiner Grenze gesucht wird.</summary>
        private const float InnenlochSuchweite = 0.8f;

        /// <summary>
        /// Mitte des Hohlraums um die Schulter, oder null.
        ///
        /// WARUM NICHT VOM FUSS AUS
        /// ------------------------
        /// Gemessen am 16.11. mit dem KR 10 aus dem Modell: Vom Fuss aus ist
        /// 0,1 m in allen 512 Richtungen erreichbar (keine
        /// Kollisionspruefung, der Arm darf durch den Sockel). Die alte Suche
        /// ab dem Fuss meldete deshalb "0 Punkte" und keine orange Schale,
        /// obwohl auf der Hochachse 0,2 bis 0,5 m unerreichbar sind. Der
        /// Hohlraum sitzt um die Schulter; von seiner Mitte aus ist er
        /// sternfoermig.
        ///
        /// Gesucht auf der Achse 1, die senkrecht durch den Ursprung der
        /// Buehne geht (ebenfalls gemessen), in 1-cm-Schritten.
        /// </summary>
        private Vector3? InnenlochMitte(EnvelopeSettings e)
        {
            // Wird von aussen gesucht, gehen die Strahlen vom Ursprung aus.
            if (InnenVonAussen(e)) return Vector3.zero;
            return HohlraumAufAchse1(e);
        }

        /// <summary>
        /// Der Hohlraum auf der Achse 1, je Lesart einmal gesucht. Die
        /// Ausrichtungen und Achsgrenzen dieses Standes aendern sich nicht,
        /// nur die Lesart; und gefragt wird je Strahl.
        /// </summary>
        private Vector3? HohlraumAufAchse1(EnvelopeSettings e)
        {
            if (hohlraumJeLesart.TryGetValue(e.Kind, out Vector3? gemerkt)) return gemerkt;
            Vector3? mitte = ReachabilityEnvelope.FindHollowOnLine(roboter, Vector3.zero, Vector3.up,
                                                         e.MaxRadius, 0.01f, e,
                                                         out Vector3 m, out float _)
                ? m
                : (Vector3?)null;
            hohlraumJeLesart[e.Kind] = mitte;
            return mitte;
        }

        private readonly Dictionary<ReachabilityKind, Vector3?> hohlraumJeLesart =
            new Dictionary<ReachabilityKind, Vector3?>();

        /// <summary>
        /// Ob die innere Grenze von der aeusseren aus nach innen gesucht wird
        /// statt um die Mitte eines Hohlraums.
        ///
        /// Befund: Im geschickten Arbeitsraum stand "no hollow found on axis
        /// 1", und es gab keine orangen Punkte. Kein Wunder: Nahe am Fuss ist
        /// nichts geschickt, das Muster erreichbar, unerreichbar, erreichbar
        /// auf der Achse 1 gibt es dort nicht. Also fuer Geschickt immer, und
        /// fuer Erreichbar dann, wenn auf der Achse kein Hohlraum zu finden ist.
        /// </summary>
        private bool InnenVonAussen(EnvelopeSettings e)
            => e.Kind == ReachabilityKind.Dexterous || !HohlraumAufAchse1(e).HasValue;

        // Die Suche selbst liegt im Kinematikpaket, damit Punkte und Flaeche
        // (Modul Workspace) dieselbe innere Grenze zeigen.
        private float InnenlochGrenze(Vector3 mitte, Vector3 richtung, EnvelopeSettings e)
            => InnenVonAussen(e)
                ? ReachabilityEnvelope.InnerRadiusFromOuter(roboter, richtung, e)
                : ReachabilityEnvelope.InnerRadius(roboter, mitte, richtung, InnenlochSuchweite, e);

        // --- 7: Fuenfachser ------------------------------------------------------

        private void StandFuenfachser(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Five-axis arm",
                "A full tool pose has six numbers: three for the position, "
                + "three for the orientation. This arm has five axes, so "
                + "it can meet only five of them. <b>With five axes you have "
                + "to decide what to give up.</b>\n\n"
                + "<b>Here the choice is: keep position, pitch and roll, "
                + "give up the yaw.</b> Yaw is the rotation about the "
                + "vertical through the tool point, the <b>blue line</b>. "
                + "This design cannot set it on its own: axis 1 would turn "
                + "it, but axis 1 swings the whole arm and moves the point "
                + "with it. So the solver never asks for it. Five conditions "
                + "for five axes: the problem is exactly determined, and the "
                + "wrist axes always work. Watch the wrist tilt and roll "
                + "with the target.\n\n"
                + "The yellow sphere is the <b>desired pose</b>, the frame "
                + "marked Reached is what the arm does. The small gripper on "
                + "each shows the same: fingers along the tool, the orange "
                + "finger marks +y; the pale one is the arm. The <b>orange "
                + "wedge</b> is the yaw that was given up, also as a number "
                + "below. It does not go to zero, however well the solver "
                + "computes. On the six-axis arm next door it does.\n\n"
                + "<b>Target and Reached differ only by a turn about the "
                + "blue line.</b> Seen from above, one frame is the other "
                + "turned like a weather vane. From the side this is harder "
                + "to see, because tilted axes sweep a cone when they turn "
                + "about the vertical. The readout gives the angle between "
                + "the axis of the remaining rotation and the vertical; it "
                + "stays near zero.\n\n"
                + "The target is built so that position, pitch and roll are "
                + "always within the joint limits. Should pitch or roll ever "
                + "hit a limit, the position still comes first and the "
                + "readout shows how far the orientation is off.");

            // DER ECHTE FUENFACHSER, WENN EINER BEILIEGT
            // ------------------------------------------
            // Vorgabe: den SO-101 fuer den Fuenfachsstand umsetzen. Er liegt
            // im Modellpaket und ist der Roboter des ROS-Stapels.
            //
            // Seine Kette kommt aus dem Modell und nicht aus Kennwerten: Fuer
            // fuenf Achsen gibt es keine geschlossene OPW-Loesung, wohl aber
            // eine Kette, und darauf arbeiten FiveAxisProjection und der
            // numerische Loeser ohnehin.
            //
            // Liegt kein Modell bei, bleibt die gerechnete Kette. Dann zeigt
            // der Stand dasselbe an einem Skelett.
            SerialChain fuenf = ShowcaseRobots.DeriveChain(Fuenfachser,
                                                             out Pose fuenfRahmen);
            bool ausModell = fuenf != null && fuenf.Dof == 5;

            if (fuenf != null && !ausModell)
            {
                Debug.LogWarning($"[Showcase] Model '{Fuenfachser}' has {fuenf.Dof} "
                                 + "joints, five are expected. The station keeps "
                                 + "the computed arm.");
            }

            // Auf die Tafel, nicht nur ins Protokoll: Wer in der Brille
            // steht, liest kein Protokoll. Der Satz sagt, ob man einen
            // echten Roboter sieht oder einen gerechneten Arm, und das ist
            // am Bild nicht zu unterscheiden.
            string herkunftFuenf = ausModell
                ? $"Chain and model from '{Fuenfachser}'."
                : $"<color=#ffb86b>No model '{Fuenfachser}' found, "
                  + "the arm is computed.</color>";

            if (!ausModell)
            {
                fuenf = Fuenfachskette();
                fuenfRahmen = new Pose(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            }

            var arm = new ShowcaseChain(stand.Stage, fuenf,
                                        new Color(0.85f, 0.6f, 0.95f),
                                        rahmen: fuenfRahmen);

            ShowcaseModel fuenfModell = ausModell
                ? ShowcaseModel.Place(stand.Stage, Fuenfachser) : null;

            if (fuenfModell != null)
            {
                stand.OnWake(fuenfModell.Follow);
                bool skelettAn = true;
                stand.AddButton("Skeleton on/off", () =>
                {
                    skelettAn = !skelettAn;
                    arm.Visible(skelettAn);
                });
                // Wie bei Modell(): das Modell ausblenden koennen.
                bool modellAn = true;
                stand.AddButton("Model on/off", () =>
                {
                    modellAn = !modellAn;
                    fuenfModell.Visible(modellAn);
                });
            }
            // Ziel und erreichter Werkzeugpunkt als Posenbild wie am IK-Stand
            // (Befund vom 24.11., alles einheitlich). Nicht greifbar, also
            // ohne Collider. Hier zeigt das Bild, was der Text sagt: Der
            // Geist ist der Griff, nur um die Senkrechte gedreht.
            arm.SetRadians(new float[arm.Chain.Dof]);
            Vector3 fuenfAnfahrt = PoseGlyph.ApproachFrom(arm.ModelTcp,
                arm.JointFrame[Mathf.Max(0, arm.Chain.Dof - 2)].position);
            Transform ziel = new GameObject("Ziel").transform;
            ziel.SetParent(stand.Stage, false);
            PoseGlyph.Create(ziel, PoseGlyph.GlyphStyle.Solid, 0.10f, fuenfAnfahrt,
                             ballColor: new Color(1f, 0.78f, 0.25f), ballDiameter: 0.05f);
            PoseGlyph fuenfGeist = PoseGlyph.Create(stand.Stage, PoseGlyph.GlyphStyle.Ghost,
                                                    0.10f, fuenfAnfahrt, name: "Flansch-Geist");
            var zeichner = Zeichner(stand.Stage, 0.12f);
            var bahn = new GameObject("Sollbahn").AddComponent<LineRenderer>();
            bahn.transform.SetParent(stand.Stage, false);
            bahn.useWorldSpace = false;
            bahn.loop = true;
            bahn.positionCount = 64;
            bahn.startWidth = 0.008f;
            bahn.endWidth = 0.008f;
            bahn.sharedMaterial = VisualMaterial.Unlit(new Color(1f, 0.78f, 0.25f, 0.8f));
            bahn.startColor = new Color(1f, 0.78f, 0.25f, 0.8f);
            bahn.endColor = bahn.startColor;
            // DER RICHTIGE LOESER FUER FUENF ACHSEN
            // -------------------------------------
            // Hier stand ein NumericIkSolver, also der allgemeine. Das war
            // der Fehler, den Florian als *"der so101 rendert aber bewegt
            // sich nicht"* gesehen hat, und er ist gemessen: Von zwoelf
            // geprueften Stellen der alten Bahn war <b>keine einzige</b>
            // loesbar, Restfehler 180 bis 476 mm. Der Arm blieb deshalb in
            // seiner Nullstellung stehen, und das Skelett sah dort wie eine
            // senkrechte Linie aus.
            //
            // Der Grund steht in FiveAxisIk: Gibt man einem allgemeinen
            // Loeser eine Pose, die ein Fuenfachser nicht einnehmen kann,
            // verteilt er den Fehler nach seinen Gewichten und verfehlt dann
            // auch den Punkt, obwohl der erreichbar waere. FiveAxisIk hat
            // eine Rangfolge: erst die Position, dann die Ausrichtung. Mit
            // ihm sind es 24 von 24 Stellen, groesster Fehler 0,1 mm.
            var ik = new FiveAxisIk();
            float[] start = new float[fuenf.Dof];

            // Pose.identity ist hier richtig und kein Versehen: Die Projektion
            // und der Loeser rechnen im lokalen Roboterrahmen, so wie
            // OpwRobot es ohnehin tut. Wo der Fuss in der Welt steht, aendert
            // keinen Gelenkwinkel -- das besorgt beim Zeichnen die Basis von
            // ShowcaseChain.
            // Pose.identity ist richtig: Die Projektion und der Loeser rechnen
            // im lokalen Rahmen der Kette, und ShowcaseChain legt sie beim
            // Zeichnen ueber ihren Rahmen in die Welt.
            bool analysierbar = FiveAxisProjection.TryAnalyze(
                fuenf, Pose.identity, out FiveAxisStructure bau, out string hindernis);

            if (!analysierbar)
            {
                // Kein Fuenfachser der beschriebenen Bauart: Dann gibt es
                // nichts zu zeigen, und der Stand sagt es einmal statt
                // jeden Takt.
                Anmelden(stand, t => stand.Readout(
                    $"<color=#ff8080>Not a five-axis arm: {hindernis}</color>"
                    + $"{ZeilenUmbruch}{herkunftFuenf}"));
                return;
            }

            // DIE BAHN FOLGT AUS DEM ROBOTER, NICHT AUS FESTEN ZAHLEN
            // -------------------------------------------------------
            // Hier stand ein Kreis mit Radius 0,28 m auf Hoehe 0,30 m. Diese
            // Zahlen passten zum gerechneten Arm, der vorher hier stand. Der
            // SO-101 ist ein Tischarm: voll gestreckt 0,56 m, und sein
            // Werkzeugpunkt steht in Mittelstellung 0,46 m vom Fuss. Ein
            // Kreis um den Fuss mit 0,28 m Radius liegt fuer ihn an einer
            // ganz anderen Stelle.
            //
            // Jetzt wird die Bahn <b>aus der Kette abgeleitet</b>: ein Kreis
            // um die Mittelstellung, und sein Radius wird gesucht statt
            // gesetzt. Damit stimmt sie fuer jedes Modell, das jemand
            // beilegt, und nicht nur fuer dieses.
            var mitte = new float[fuenf.Dof];
            for (int i = 0; i < fuenf.Dof; i++)
                mitte[i] = fuenf.Joints[i].HasLimits
                    ? 0.5f * (fuenf.Joints[i].Lower + fuenf.Joints[i].Upper)
                    : 0f;
            Pose heim = fuenf.Forward(mitte, Pose.identity);

            // Zwei Richtungen quer zur Senkrechten, aus der Bauform geholt.
            // Feste x/z waeren wieder eine Annahme ueber den Fussrahmen, und
            // genau die hat diesen Stand kaputt gemacht.
            Vector3 hoch = bau.Up.sqrMagnitude > 1e-6f ? bau.Up.normalized : Vector3.up;
            Vector3 quer1 = Vector3.Cross(hoch, bau.PlaneNormalAtZero);
            if (quer1.sqrMagnitude < 1e-6f) quer1 = Vector3.Cross(hoch, Vector3.right);
            quer1.Normalize();
            Vector3 quer2 = Vector3.Cross(hoch, quer1).normalized;

            // DIE WUNSCHLAGE: EINE ERREICHBARE LAGE PLUS EINE GIERUNG
            // -------------------------------------------------------
            // Befund aus der Brille: Der Rest zwischen Target und Reached sah
            // nicht wie eine reine Drehung um die Senkrechte aus. Der Loeser
            // ist es nicht (nachgerechnet an der Kette aus dem URDF: Achse
            // hoechstens 0,05 Grad neben der Senkrechten, solange kein
            // Gelenk anschlaegt). Die alte Wunschlage aber verlangte Nicken
            // und Rollen um eine Mittelstellung, ohne zu pruefen, ob das
            // Handgelenk dorthin kommt. Wo nicht, blieb ein Rest in Nicken
            // oder Rollen, und der ist keine Gierung.
            //
            // Jetzt kommt die Wunschlage aus der Vorwaertsrechnung einer
            // Gelenkbahn innerhalb der Grenzen: Position, Nicken und Rollen
            // sind damit sicher erreichbar. Dazu kommt nur eine Gierung um
            // die Senkrechte durch den Werkzeugpunkt. Genau die bleibt als
            // Rest, und das ist die Aussage des Standes.
            var mitteUrsprung = new Vector3[fuenf.Dof];
            var mitteAchsen = new Vector3[fuenf.Dof];
            fuenf.Frames(mitte, Pose.identity, mitteUrsprung, mitteAchsen);
            Vector3 rollLokal = (Quaternion.Inverse(heim.rotation) * mitteAchsen[4]).normalized;

            // Je Gelenk ein Anteil der halben Spannweite, eine Taktzahl und
            // eine Phase. Ganze Taktzahlen, damit die Bahn sich schliesst.
            float[] wegAnteil = { 0.35f, 0.30f, 0.30f, 0.45f, 0.50f };
            int[] wegTakt = { 1, 2, 1, 2, 3 };
            float[] wegPhase = { 0f, 0.5f, 1.3f, 2.0f, 0.7f };
            const float Grundfrequenz = 0.3f;     // rad/s, ein Umlauf in 21 s
            const float Gierbereich = 60f;
            var wegHub = new float[fuenf.Dof];
            for (int i = 0; i < fuenf.Dof; i++)
                wegHub[i] = fuenf.Joints[i].HasLimits
                    ? 0.5f * (fuenf.Joints[i].Upper - fuenf.Joints[i].Lower)
                    : 0.5f * Mathf.PI;
            var wegGelenke = new float[fuenf.Dof];

            Pose ErreichbareLage(float zeit)
            {
                for (int i = 0; i < fuenf.Dof; i++)
                {
                    int k = Mathf.Min(i, wegAnteil.Length - 1);
                    wegGelenke[i] = mitte[i] + wegAnteil[k] * wegHub[i]
                                    * Mathf.Sin(wegTakt[k] * Grundfrequenz * zeit + wegPhase[k]);
                }
                return fuenf.Forward(wegGelenke, Pose.identity);
            }

            Pose ZielKette(float zeit)
            {
                Pose lage = ErreichbareLage(zeit);
                return new Pose(lage.position,
                    Quaternion.AngleAxis(Gierbereich * Mathf.Sin(zeit * 0.55f), hoch)
                    * lage.rotation);
            }

            Debug.Log("[Showcase] Five-axis arm: target from a joint path within "
                      + $"the limits plus yaw, full stretch {Streckung(fuenf):F3} m.");

            // Die Sollbahn zeichnen, in Buehnenkoordinaten: ein ganzer Umlauf
            // der Gelenkbahn, einmal vom Kettenrahmen umgesetzt.
            bahn.positionCount = 160;
            for (int i = 0; i < bahn.positionCount; i++)
            {
                float zeit = i * 2f * Mathf.PI / (Grundfrequenz * bahn.positionCount);
                Pose p = ZielKette(zeit);
                bahn.SetPosition(i, SerialChain.Compose(
                    fuenfRahmen, p.position, p.rotation).position);
            }

            System.Array.Copy(mitte, start, fuenf.Dof);

            // DIE GIERACHSE UND DER AUFGEGEBENE WINKEL
            // ----------------------------------------
            // Eine senkrechte Linie durch den Werkzeugpunkt, 20 cm, und ein
            // Keil um sie herum von der erreichten zur gewuenschten Lage.
            // Overlay, damit beides nicht im Arm verschwindet.
            LineRenderer StandLinie(string name, Color farbe, int punkte, float breite)
            {
                var l = new GameObject(name).AddComponent<LineRenderer>();
                l.transform.SetParent(stand.Stage, false);
                l.useWorldSpace = false;
                l.positionCount = punkte;
                l.startWidth = breite;
                l.endWidth = breite;
                l.sharedMaterial = VisualMaterial.Overlay(farbe);
                l.startColor = Color.white;
                l.endColor = Color.white;
                return l;
            }
            LineRenderer gierachse = StandLinie("Gierachse", new Color(0.45f, 0.80f, 1f, 0.95f), 2, 0.005f);
            const int Bogenstuecke = 24;
            LineRenderer gierkeil = StandLinie("Gierkeil", new Color(1f, 0.60f, 0.20f, 0.95f),
                                               Bogenstuecke + 3, 0.004f);
            const float AchsenLaenge = 0.20f;
            const float KeilRadius = 0.07f;

            // Von Kettenrahmen in Buehnenkoordinaten, wie bei der Kugel.
            Vector3 InBuehne(Vector3 punktKette)
                => SerialChain.Compose(fuenfRahmen, punktKette, Quaternion.identity).position;

            void GierungZeichnen(Pose erreicht, float gierGrad)
            {
                Vector3 mittelpunkt = erreicht.position;
                gierachse.SetPosition(0, InBuehne(mittelpunkt - hoch * (AchsenLaenge * 0.5f)));
                gierachse.SetPosition(1, InBuehne(mittelpunkt + hoch * (AchsenLaenge * 0.5f)));

                // Bezug ist die Rollachse des Werkzeugs, waagerecht gelegt.
                Vector3 bezug = erreicht.rotation * rollLokal;
                bezug -= hoch * Vector3.Dot(bezug, hoch);
                if (bezug.sqrMagnitude < 1e-6f)
                {
                    bezug = erreicht.rotation * Vector3.Cross(rollLokal, Vector3.up);
                    bezug -= hoch * Vector3.Dot(bezug, hoch);
                }
                if (bezug.sqrMagnitude < 1e-6f) bezug = quer1;
                bezug.Normalize();

                // Mitte, Bogen von erreicht nach gewuenscht, zurueck zur Mitte.
                gierkeil.SetPosition(0, InBuehne(mittelpunkt));
                for (int k = 0; k <= Bogenstuecke; k++)
                {
                    float w = gierGrad * k / Bogenstuecke;
                    Vector3 r = Quaternion.AngleAxis(w, hoch) * bezug;
                    gierkeil.SetPosition(k + 1, InBuehne(mittelpunkt + r * KeilRadius));
                }
                gierkeil.SetPosition(Bogenstuecke + 2, InBuehne(mittelpunkt));
            }

            Anmelden(stand, t =>
            {
                // EIN RAHMEN FUER ALLES
                // ---------------------
                // Hier lag der zweite Fehler, und er war der sichtbarere:
                // *"die gelbe kugel und die frames soll/erreichbar liegen
                // auseinander"*. Die Kugel wurde in Buehnenkoordinaten
                // gesetzt, die Zielpose aber mit dem <b>statischen</b>
                // Rahmen der Schau umgerechnet (Euler(-90,0,0)) und dann mit
                // dem <b>eigenen</b> Fussrahmen des SO-101 (Einheit)
                // zusammengesetzt. Gemessen lagen Kugel und Dreibein
                // zwischen 317 und 657 mm auseinander.
                //
                // Alle anderen Staende zeigen den KR 10, dessen Rahmen
                // zufaellig der statische ist. Deshalb fiel es nur hier auf.
                //
                // Jetzt wird im Kettenrahmen gerechnet und genau einmal in
                // Buehnenkoordinaten umgesetzt.
                Pose zielKette = ZielKette(t);
                Pose zielBuehne = SerialChain.Compose(
                    fuenfRahmen, zielKette.position, zielKette.rotation);
                ziel.localPosition = zielBuehne.position;
                ziel.localRotation = zielBuehne.rotation;

                FiveAxisIkResult r = ik.Solve(fuenf, bau, Pose.identity,
                                              zielKette, start);

                // Immer setzen und nicht nur bei Erfolg: FiveAxisIk gibt
                // stets die beste gefundene Stellung zurueck. Ein Arm, der
                // bei knappem Ziel stehen bleibt, sieht kaputt aus, waehrend
                // er in Wahrheit nur 3 mm fehlt.
                arm.SetRadians(r.Joints);
                fuenfModell?.Set(r.Joints);
                Pose fuenfFlansch = arm.ModelTcp;
                fuenfGeist.transform.SetPositionAndRotation(fuenfFlansch.position, fuenfFlansch.rotation);
                System.Array.Copy(r.Joints, start, fuenf.Dof);

                Pose sollWelt = SerialChain.Compose(arm.Base, zielKette.position,
                                                    zielKette.rotation);
                Pose erreichtWelt = SerialChain.Compose(arm.Base, r.Reached.position,
                                                         r.Reached.rotation);
                // Reale Rahmen wie ueberall; beide aus derselben Rechnung,
                // also bleibt der Vergleich Soll gegen Erreicht derselbe.
                zeichner.DrawPose("Soll", sollWelt, 0.14f, 1f, true, "Target");
                zeichner.DrawPose("Erreichbar", erreichtWelt, 0.14f, 1f, false, "Reached");

                GierungZeichnen(r.Reached, r.DroppedYawSignedDegrees);

                string ortFarbe = r.PositionReached ? "#9fe8b0" : "#ffb86b";
                string lageFarbe = r.OrientationSacrificed ? "#ffb86b" : "#9fe8b0";

                // Nachpruefbar in der Brille: Wie weit liegt die Achse der
                // ganzen Restdrehung neben der Senkrechten? Unter 0,5 Grad
                // Rest ist sie unbestimmt.
                bool achseBestimmt = Quaternion.Angle(r.Reached.rotation, zielKette.rotation) >= 0.5f;
                string achsFarbe = r.ErrorAxisDeviationDegrees < 2f ? "#9fe8b0" : "#ffb86b";
                string achse = achseBestimmt
                    ? $"Axis of the remaining rotation: <color={achsFarbe}>"
                      + $"{r.ErrorAxisDeviationDegrees:F1}°</color> from the vertical."
                    : "No remaining rotation right now.";

                stand.Readout(
                    $"Given up: yaw <b>{r.DroppedYawDegrees:F0}°</b> "
                    + "(orange wedge about the blue axis)."
                    + $"{ZeilenUmbruch}Kept: position <color={ortFarbe}>"
                    + $"{r.PositionError * 1000f:F1} mm</color> off, "
                    + $"pitch and roll <color={lageFarbe}>"
                    + $"{r.PitchRollErrorDegrees:F1}°</color> off"
                    + (r.OrientationSacrificed ? " (joint limit or reach)." : ".")
                    + $"{ZeilenUmbruch}{achse}"
                    + $"{ZeilenUmbruch}{herkunftFuenf}");
            });
        }

        /// <summary>
        /// Wie weit eine Kette voll gestreckt reicht, ab ihrem Fuss.
        ///
        /// Die Summe der Gliedlaengen ist eine obere Schranke und keine
        /// Reichweite: Gelenkgrenzen und die Bauform nehmen davon etwas weg.
        /// Als <b>Mass</b> genuegt sie, denn gebraucht wird sie, um
        /// Vorfuehrungen zu skalieren, und dafuer ist die Groessenordnung
        /// richtig.
        /// </summary>
        private static float Streckung(SerialChain kette)
        {
            float s = 0f;
            for (int i = 0; i < kette.Dof; i++)
                s += kette.Joints[i].OriginPosition.magnitude;
            return s + kette.TcpPosition.magnitude;
        }

        // --- 8: Matrixtafel -------------------------------------------------------

        private void StandMatrixtafel(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Matrix board",
                "The tool pose as a 4x4 matrix, live, down in front of the "
                + "pedestal.\n\n"
                + "<b>Top left the 3x3 rotation.</b> Its three columns are "
                + "the axes of the tool frame expressed in the base frame: "
                + "first column x, second y, third z. When the tool turns, "
                + "these nine numbers move, and their magnitudes stay 1.\n\n"
                + "<b>On the right the highlighted fourth column</b> is the "
                + "translation in metres, i.e. where the tool point is.\n\n"
                + "<b>At the bottom 0 0 0 1.</b> This row takes no part in "
                + "the computation; it makes the matrix square and thus "
                + "multipliable. That is exactly why poses are written this "
                + "way: two poses in sequence are a matrix product.\n\n"
                + "<b>Three frames by button.</b> <b>Tool frame</b> is the "
                + "frame the matrix describes. <b>Base frame</b> is the frame "
                + "it is expressed in: the three rotation columns are the "
                + "tool axes measured here. <b>Base rotation at tool</b> sits "
                + "at the tool point but keeps the base orientation: from the "
                + "base frame to it is the translation column alone, from it "
                + "to the tool frame the rotation alone. <b>Model on/off</b> "
                + "hides the model so the frames stand free.");

            var arm = new ShowcaseChain(stand.Stage, kette,
                                        new Color(0.6f, 0.8f, 0.95f));
            ShowcaseModel modell = Modell(stand, arm);

            // DIE TAFEL STAND VERKEHRT UND AN DER SEITE
            // -----------------------------------------
            // Befund aus der Brille: *"matrixtafel ist gespiegelt/verkehrt
            // rum. gerne unten vor das Podest mittig"*.
            //
            // Ursache der Spiegelung: die 180 Grad hier. Sie stammen aus der
            // Zeit, als die lesbare Seite einer Flaeche fuer +z gehalten
            // wurde. Gemessen ist seit dem 21.10. das Gegenteil, und
            // ShowcaseStation.FrontIsPlusZ steht seither auf false: Die
            // lesbare Seite ist -z, und -z zeigt an jedem Platz schon zur
            // Ringmitte. Die Drehung hier hat die Tafel also von der
            // richtigen Richtung weggedreht, und man sah ihre Rueckseite.
            // Eine UI-Flaeche schneidet nicht weg, deshalb ist sie von
            // hinten sichtbar und spiegelverkehrt.
            //
            // Die Lage: unten mittig vor dem Podest. Die Tafel ist 0,50 m
            // breit und 0,375 m hoch; auf -0,45 unter der Buehne steht sie
            // zwischen 0,31 und 0,69 m ueber dem Boden, also unter dem Arm
            // und nicht in ihm. Dazu 20 Grad Neigung um x: Aus 1,6 m
            // Augenhoehe sieht man auf sie herab, und eine senkrechte Tafel
            // auf Huefthoehe liest sich schlecht.
            var go = new GameObject("Matrixtafel", typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(stand.Stage, false);
            go.transform.localPosition = new Vector3(0f, -0.45f, -0.45f);
            go.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            var tafel = go.AddComponent<MatrixDisplayPanel>();

            // DREI RAHMEN PER KNOPF, UND DER ROBOTER WEG
            // ------------------------------------------
            // Befund aus der Brille: *"per button einblendbar: tcp frame,
            // world frame, tcp frame mit world rotation. und der Roboter
            // sollte ausblendbar sein (mesh). dann kann man die translation
            // und rotation nachvollziehen. bunte rgb Dreibeine bitte, ca
            // 15 cm je achse"*.
            //
            // Die Matrix beschreibt den Werkzeugrahmen im Fussrahmen. Drei
            // Dreibeine machen ihre Teile sichtbar: das Werkzeug (was die
            // Matrix beschreibt), der Fuss (worin sie es beschreibt) und ein
            // drittes am Werkzeugpunkt mit der Drehung des Fusses. Vom Fuss
            // zu diesem ist allein die vierte Spalte, von diesem zum
            // Werkzeug allein die 3x3-Drehung.
            var zeichner = Zeichner(stand.Stage, 0.15f);
            const float Achse = 0.15f;
            bool werkzeugAn = true, fussAn = true, verschobenAn = false;

            // Reale Rahmen wie an Stand 13 (DrawPose). Die Tafel zeigt
            // deshalb auch die reale Matrix, sonst passten Spalten und
            // Achsen nicht zusammen.
            void Rahmen(string schluessel, bool an, Vector3 ort, Quaternion dreh,
                        bool blass, string text)
            {
                if (an) zeichner.DrawPose(schluessel, new Pose(ort, dreh), Achse, 1f, blass, text);
                else zeichner.HideFrame(schluessel);
            }

            float[] q = new float[6];
            Anmelden(stand, t =>
            {
                q[0] = 30f * Mathf.Sin(t * 0.3f);
                q[1] = -35f; q[2] = 65f; q[3] = 0f;
                q[4] = 50f + 20f * Mathf.Sin(t * 0.5f); q[5] = 0f;
                arm.Set(q);
                modell?.Set(arm.QRadians);

                // Im Fussrahmen und nicht in Weltkoordinaten. Vorher stand
                // hier die Weltpose, und die Tafel hiess trotzdem "im
                // Fussrahmen"; auf dem Ring faellt das auf, denn der Fuss
                // steht 12 m von der Weltmitte.
                // Fuss und Werkzeug des Modells (URDF-Fuss, tool0), real
                // gerechnet wie an Stand 13: Die Matrix ist dann die, die
                // ein URDF-Werkzeug oder RViz fuer diese Stellung nennt.
                Pose fuss = arm.ModelBase;
                Pose werkzeug = arm.ModelTcp;
                Pose imFuss = RealFrame.PoseToReal(SerialChain.Relative(fuss, werkzeug));
                tafel.SetHeader("Tool in base frame");
                tafel.SetMatrix(Matrix4x4.TRS(imFuss.position, imFuss.rotation, Vector3.one));
                tafel.HighlightColumn(3, new Color(0.3f, 0.69f, 0.94f, 0.45f));

                Rahmen("Tool", werkzeugAn, werkzeug.position, werkzeug.rotation, false, "Tool");
                Rahmen("Base", fussAn, fuss.position, fuss.rotation, true, "Base");
                Rahmen("Shifted", verschobenAn, werkzeug.position, fuss.rotation,
                       true, "Base rotation");
            });

            stand.AddButton("Tool frame on/off", () => werkzeugAn = !werkzeugAn);
            stand.AddButton("Base frame on/off", () => fussAn = !fussAn);
            stand.AddButton("Base rotation at tool on/off", () => verschobenAn = !verschobenAn);
            // Modell ein/aus kommt aus Modell(); der eigene Knopf "Robot
            // on/off" ist entfallen, sonst gaebe es zwei Knoepfe mit je
            // eigenem Zustand fuer dasselbe Modell.
        }

        // --- 9: Vektoren -----------------------------------------------------------

        private void StandVektoren(int nr)
        {
            var stand = new ShowcaseStation(transform, nr, "Velocity vector",
                "What a moving tool point is doing right now cannot be seen "
                + "in a still image. This station makes it visible.\n\n"
                + "<b>The yellow arrow</b> is the velocity of the tool "
                + "point. It sits at the point, is tangent to its path and "
                + "points where the point is heading. Its length is the "
                + "speed: long means fast, short means slow.\n\n"
                + "<b>The blue line</b> is the path the tool point has "
                + "travelled. Watch both together: the line is the way, the "
                + "arrow is the pace along the way. Where the motion turns "
                + "around, the arrow shrinks to nothing and comes back "
                + "pointing the other way.\n\n"
                + "Mathematically the arrow is the Jacobian times the joint "
                + "velocities; the lesson board next to this one has the "
                + "details.");

            var arm = new ShowcaseChain(stand.Stage, kette,
                                        new Color(0.7f, 0.75f, 0.85f));
            ShowcaseModel modell = Modell(stand, arm);
            var zeichner = new GameObject("Vektoren").AddComponent<VectorDrawer>();
            zeichner.transform.SetParent(stand.Stage, false);

            // MASSE FUER DIE BRILLE, NICHT FUER DEN BILDSCHIRM
            // -----------------------------------------------
            // Befund: Die Spur war nicht zu erkennen und der Pfeil der
            // Geschwindigkeit zu klein. Beides lag an den Vorgaben des
            // Zeichners: 6 mm Liniendicke, 25 mm Spitze und 24 gemerkte
            // Punkte. Zwei Meter entfernt ist das ein Haar mit einem
            // Staubkorn daran, und 24 Punkte sind bei 60 Bildern je Sekunde
            // 0,4 Sekunden Spur.
            zeichner.LineWidth = 0.016f;
            zeichner.TipLength = 0.07f;
            zeichner.MaxTracePoints = 300;   // etwa fuenf Sekunden

            // Zusaetzlich die Bahn des Werkzeugpunkts selbst. Die Spur des
            // Zeichners zeigt, wo die Pfeil<b>spitze</b> war, und die wandert
            // mit Betrag und Richtung -- lehrreich, aber schwer zu lesen,
            // solange man die Bahn nicht daneben hat.
            var bahn = new GameObject("Werkzeugbahn").AddComponent<LineRenderer>();
            bahn.transform.SetParent(stand.Stage, false);
            bahn.useWorldSpace = true;
            bahn.positionCount = 0;
            bahn.startWidth = 0.009f;
            bahn.endWidth = 0.009f;
            var bahnfarbe = new Color(0.45f, 0.72f, 0.95f, 0.8f);
            bahn.sharedMaterial = VisualMaterial.Unlit(bahnfarbe);
            bahn.startColor = bahnfarbe;
            bahn.endColor = bahnfarbe;
            var bahnpunkte = new List<Vector3>();

            float[] q = new float[6];
            Vector3 vorher = Vector3.zero;
            bool erst = true;

            Anmelden(stand, t =>
            {
                q[0] = 45f * Mathf.Sin(t * 0.6f);
                q[1] = -30f + 20f * Mathf.Sin(t * 0.9f);
                q[2] = 60f; q[3] = 0f; q[4] = 45f; q[5] = 0f;
                arm.Set(q);
                modell?.Set(arm.QRadians);

                Vector3 jetzt = arm.Tcp.position;
                if (!erst)
                {
                    Vector3 v = (jetzt - vorher) / Mathf.Max(Time.deltaTime, 1e-4f);
                    zeichner.DrawVector("v", jetzt, v * 1.4f,
                                        new Color(1f, 0.85f, 0.3f), false, false);

                    // Nur bei merklicher Bewegung einen Punkt setzen: Sonst
                    // fuellt sich die Bahn im Stillstand mit identischen
                    // Punkten, und die Spur reicht nur noch Sekundenbruchteile
                    // zurueck.
                    if (bahnpunkte.Count == 0
                        || (jetzt - bahnpunkte[bahnpunkte.Count - 1]).sqrMagnitude > 1e-5f)
                    {
                        bahnpunkte.Add(jetzt);
                        if (bahnpunkte.Count > 600) bahnpunkte.RemoveAt(0);
                        bahn.positionCount = bahnpunkte.Count;
                        bahn.SetPositions(bahnpunkte.ToArray());
                    }

                    stand.Readout($"Magnitude {v.magnitude:F3} m/s   "
                                    + $"path {bahnpunkte.Count} points"
                                    + $"{ZeilenUmbruch}Yellow: velocity, "
                                    + "blue: path travelled");
                }
                vorher = jetzt;
                erst = false;
            });

            stand.AddButton("Clear path", () =>
            {
                zeichner.ClearAll();
                bahnpunkte.Clear();
                bahn.positionCount = 0;
            });
        }

        // --- Hilfen ------------------------------------------------------------------

        private static FrameDrawer Zeichner(Transform eltern, float laenge)
        {
            var go = new GameObject("Rahmen");
            go.transform.SetParent(eltern, false);
            var zeichner = go.AddComponent<FrameDrawer>();
            zeichner.LabelSize = RaumSchrift;
            zeichner.LineWidth = RaumLinie;
            return zeichner;
        }

        /// <summary>
        /// Schriftgroesse der Beschriftungen an Dreibeinen, in den Einheiten
        /// von TextMeshPro im Raum. Die Vorgabe des FrameDrawers ist 2,2 und
        /// war in der Brille deutlich zu gross: *"der text ist noch deutlich
        /// zu gross"*, an Stand 7 und an Stand 13.
        ///
        /// Erst auf 1,2 gesetzt und im Bildtest nachgesehen: Das Wort
        /// "Basis" war so hoch wie der Fuss des KR 10. Bei 0,45 sind die
        /// Buchstaben rund 5 cm hoch, ein Drittel der Achsenlaenge.
        /// </summary>
        private const float RaumSchrift = 0.45f;

        /// <summary>
        /// Breite der Achsenlinien an Dreibeinen, in Metern. Die Vorgabe des
        /// FrameDrawers ist 3 mm und im Bildtest aus 2 m Abstand kaum zu
        /// sehen; 8 mm sind es, ohne dass sie das Modell verdecken.
        /// </summary>
        private const float RaumLinie = 0.008f;

        /// <param name="name">Der Name im Baum. Steht nicht zum Schmuck da:
        /// Ein Test, der einen Stand von aussen pruefen soll, findet seine
        /// Teile nur ueber Namen, und "Sphere" ist keiner.</param>
        /// <param name="greifbar">Collider behalten, damit eine XR-Schicht
        /// die Kugel greifbar machen kann (siehe <see cref="IkTargetHook"/>).</param>
        private static Transform Kugel(Transform eltern, float durchmesser, Color farbe,
                                       bool durchsichtig = false, string name = "Kugel",
                                       bool greifbar = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            if (!greifbar) Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(eltern, false);
            go.transform.localScale = Vector3.one * durchmesser;
            go.GetComponent<MeshRenderer>().sharedMaterial =
                durchsichtig ? VisualMaterial.Translucent(farbe) : VisualMaterial.Unlit(farbe);
            return go.transform;
        }

        /// <summary>
        /// Legt eine Kugel als Ellipsoid auf drei Hauptachsen. Die Werte
        /// werden mit <paramref name="massstab"/> in sichtbare Laengen
        /// umgerechnet: Nachgiebigkeiten sind winzig, Geschwindigkeiten nicht.
        /// </summary>
        /// <summary>
        /// Legt eine Kugel als Ellipsoid auf drei Hauptachsen.
        ///
        /// ZWEI FEHLER, DIE HIER STECKTEN
        /// ------------------------------
        /// <b>Erstens die Zuordnung.</b> Vorher stand hier
        /// <c>LookRotation(achsen[2], achsen[0])</c>. Das legt die z-Achse auf
        /// die dritte Hauptachse, berechnet die x-Achse aber daraus -- sie ist
        /// dann <em>nicht</em> die erste Hauptachse. Skaliert wurde x
        /// trotzdem mit dem ersten Eigenwert. Das Ellipsoid zeigte also die
        /// richtigen Laengen in den falschen Richtungen.
        ///
        /// Jetzt werden die drei Achsen unmittelbar als Spalten einer Matrix
        /// gesetzt. Dann ist lokal x die erste Hauptachse, y die zweite,
        /// z die dritte -- und die Skalierung passt dazu.
        ///
        /// <b>Zweitens die Vorzeichen.</b> Ein Eigenvektor und sein Negatives
        /// sind gleich gueltig, und <see cref="SymmetricEigen3"/> legt keine
        /// Konvention fest. Von Bild zu Bild kippte deshalb eine Achse um
        /// 180 Grad, und das Ellipsoid sprang. Am 21.10. in der Brille
        /// aufgefallen.
        ///
        /// Abhilfe: Jede Achse wird am vorigen Bild ausgerichtet. Das ist
        /// kein Schoenheitsmittel -- ein springendes Ellipsoid behauptet eine
        /// Aenderung, die es nicht gibt.
        /// </summary>
        private static void Hauptachsen(Transform t, Vector3 mitte,
                                        Vector3[] achsen, double[] werte,
                                        float massstab, Vector3[] vorher)
        {
            if (achsen == null || achsen.Length < 3 || werte == null || werte.Length < 3) return;

            Vector3 x = achsen[0].normalized;
            Vector3 y = achsen[1].normalized;
            Vector3 z = achsen[2].normalized;

            // Am vorigen Bild ausrichten, damit nichts umklappt.
            if (vorher != null && vorher.Length >= 3)
            {
                if (Vector3.Dot(x, vorher[0]) < 0f) x = -x;
                if (Vector3.Dot(y, vorher[1]) < 0f) y = -y;
                if (Vector3.Dot(z, vorher[2]) < 0f) z = -z;
            }

            // Rechtshaendig halten: Sonst waere die Matrix eine Spiegelung,
            // und Quaternion.rotation liefert dafuer kein sinnvolles Ergebnis.
            if (Vector3.Dot(Vector3.Cross(x, y), z) < 0f) z = -z;

            if (vorher != null && vorher.Length >= 3)
            {
                vorher[0] = x; vorher[1] = y; vorher[2] = z;
            }

            var m = new Matrix4x4();
            m.SetColumn(0, x);
            m.SetColumn(1, y);
            m.SetColumn(2, z);
            m.SetColumn(3, new Vector4(0f, 0f, 0f, 1f));

            t.position = mitte;
            t.rotation = m.rotation;

            // Ein Mindestmass, damit eine entartete Richtung nicht zur
            // Scheibe ohne Dicke wird und unsichtbar verschwindet.
            float Mass(double w) => Mathf.Max(0.02f, (float)w * massstab);
            t.localScale = new Vector3(Mass(werte[0]), Mass(werte[1]), Mass(werte[2]));
        }

        /// <summary>
        /// Ein Fuenfachser: senkrechte erste Achse, drei parallele Nickachsen,
        /// eine Rolle um die Werkzeugachse. Genau der Aufbau, den
        /// <see cref="FiveAxisProjection"/> erkennt. Was fehlt, ist die
        /// zweite Gierung im Handgelenk.
        ///
        /// DIE KETTE RECHNET MIT Z NACH OBEN
        /// ---------------------------------
        /// Das ist die Konvention von <see cref="OpwChain"/> und damit die des
        /// ganzen Pakets: Der Oberarm zeigt in der Ruhelage nach <b>+z</b>,
        /// die Gierachsen sind <c>Vector3.forward</c>, die Nickachsen
        /// <c>Vector3.up</c>, und jeder Ursprung verschiebt entlang +z.
        /// <see cref="ShowcaseChain"/> dreht erst beim Zeichnen nach Unitys
        /// Y-oben.
        ///
        /// Bis zum 27.10. stand hier eine Kette mit <b>Y</b> nach oben:
        /// Gierachsen <c>Vector3.up</c>, Verschiebungen entlang +y. Beim
        /// Zeichnen wurde sie dann wie eine Z-oben-Kette gedreht, und der
        /// Arm lag waagerecht in die Tafel hinein, waehrend die Sollbahn
        /// waagerecht ueber dem Podest kreiste. In der Brille sah man eine
        /// Kugel um eine senkrechte Linie fliegen, und es war unklar, was
        /// das zeigen soll.
        ///
        /// Nichts hat sich beschwert, weil beide Konventionen gueltige Ketten
        /// sind. Falsch war nur, zwei davon im selben Bild zu mischen.
        /// </summary>
        private static SerialChain Fuenfachskette()
        {
            var c = new SerialChain();
            c.Joints = new[]
            {
                Gelenk("A1", Vector3.forward, new Vector3(0f, 0f, 0.08f)),
                Gelenk("A2", Vector3.up,      new Vector3(0f, 0f, 0.06f)),
                Gelenk("A3", Vector3.up,      new Vector3(0f, 0f, 0.16f)),
                Gelenk("A4", Vector3.up,      new Vector3(0f, 0f, 0.14f)),
                Gelenk("A5", Vector3.forward, new Vector3(0f, 0f, 0.05f)),
            };
            c.TcpPosition = new Vector3(0f, 0f, 0.06f);
            c.TcpRotation = Quaternion.identity;
            return c;
        }

        private static ChainJoint Gelenk(string name, Vector3 achse, Vector3 ursprung)
        {
            return new ChainJoint
            {
                Name = name,
                Kind = JointKind.Revolute,
                OriginPosition = ursprung,
                OriginRotation = Quaternion.identity,
                Axis = achse,
                Lower = -170f * Mathf.Deg2Rad,
                Upper = 170f * Mathf.Deg2Rad,
            };
        }
    }
}
