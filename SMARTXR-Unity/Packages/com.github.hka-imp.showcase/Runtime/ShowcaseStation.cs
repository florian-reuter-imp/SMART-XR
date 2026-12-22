using SmartXR.Blocks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Ein Stand der Schau: Sockel, Tafel und ein Platz fuer den Inhalt.
    ///
    /// DIE HOEHEN SIND DAS WESENTLICHE
    /// -------------------------------
    /// Alles Sehenswerte liegt zwischen <see cref="LowerEdge"/> und
    /// <see cref="UpperEdge"/>, also **1,0 bis 2,0 m ueber dem Boden**. Das
    /// ist der Bereich, den ein stehender Mensch ansieht, ohne den Kopf zu
    /// heben oder zu senken.
    ///
    /// Das klingt selbstverstaendlich und ist es nicht: Am Bildschirm baut
    /// man Szenen von oben und legt Dinge auf den Boden, weil dort Platz ist.
    /// In VR steht man daneben und schaut auf seine eigenen Schuhe.
    ///
    /// Die Tafel haengt oben (1,5 bis 2,0 m), der Inhalt darunter
    /// (1,0 bis 1,7 m). Beide schauen zur <b>Mitte des Rings</b>, denn dort
    /// steht der Betrachter, wenn er sich umsieht.
    ///
    /// DER RING
    /// --------
    /// Die Staende stehen auf einem Kreis und schauen nach innen. Aus der
    /// Mitte sind alle gleich weit weg, alle sichtbar, und man geht zu jedem
    /// direkt: Das ist der Grund gegen die Reihe, auf der man 60 m abschritt,
    /// und der Grund gegen ein Rechteck, an dessen Ecken zwei Staende um
    /// dieselbe Blickrichtung streiten.
    ///
    /// Gedreht wird die <b>Wurzel</b> und nicht ihr Inhalt. Deshalb gelten
    /// alle Masse hier unveraendert weiter: Tafel bei z = +0,9 um 180 Grad
    /// gedreht, Bedienfeld links davon. Der Betrachter kommt immer aus
    /// Richtung -z des Standes, nur liegt diese Richtung jetzt in der Mitte.
    /// </summary>
    public sealed class ShowcaseStation : IResourceOwner
    {
        /// <summary>Unterkante des sehenswerten Bereichs ueber dem Boden.</summary>
        public const float LowerEdge = 1.0f;

        /// <summary>Oberkante des sehenswerten Bereichs ueber dem Boden.</summary>
        public const float UpperEdge = 2.0f;

        /// <summary>Hoehe, auf der die Mitte der Tafel haengt.</summary>
        public const float BoardHeight = 1.55f;

        /// <summary>
        /// Wie weit Tafel und Bedienfeld <b>vor</b> dem Stand stehen, zur
        /// Mitte des Rings hin. Negativ, weil die Mitte in Richtung -z liegt.
        ///
        /// WARUM DAVOR UND NICHT DAHINTER
        /// ------------------------------
        /// Bis zum 09.11. hing die Tafel 0,9 m <b>hinter</b> dem Inhalt, also
        /// weiter aussen. Gemessen zeigte sie nach innen, nur stand der
        /// Roboter davor: Wer aus der Mitte kam, hatte erst den Roboter und
        /// dann die Tafel vor sich, und zum Lesen musste er um den Inhalt
        /// herum.
        ///
        /// Die Vorgabe dazu: Tafel nach innen ausgerichtet, aber schraeg vor
        /// dem Stand. Dann steht man naeher an der Tafel als am Stand, und
        /// der Stand bleibt sichtbar. Genau das macht diese Anordnung.
        /// </summary>
        public const float BoardDistance = -0.60f;

        /// <summary>
        /// Wie weit Tafel und Bedienfeld seitlich auseinanderstehen.
        ///
        /// Sie flankieren den Inhalt, statt ihn zu verdecken: Die Tafel steht
        /// rechts, das Bedienfeld links, und dazwischen bleibt eine Luecke,
        /// durch die man den Roboter sieht und auf ihn zugeht.
        ///
        /// Der Wert ist am 10.11. von 0,70 auf 0,90 gewachsen, weil die
        /// Tafel von 0,80 auf 1,00 m breit wurde. Ohne das waere die Luecke
        /// von 0,68 auf 0,35 m geschrumpft, und durch 0,35 m sieht man
        /// keinen Roboter mehr. Jetzt sind es wieder 1,03 m.
        /// </summary>
        public const float BoardSide = 0.90f;

        /// <summary>
        /// Um wie viel Grad beide angeschraegt sind, damit ihre Vorderseite
        /// den Betrachter ansieht, der zwischen ihnen steht.
        ///
        /// Der Wert folgt aus der Geometrie und ist nicht geraten: Vom
        /// Tafelmittelpunkt bei (0,90; -0,60) zu einem Betrachter bei
        /// (0; -2,0) zeigt die Richtung (-0,90; -1,40), und das sind
        /// 32,7 Grad gegen die Senkrechte. Abgerundet auf 32.
        /// </summary>
        public const float BoardTilt = 32f;

        /// <summary>
        /// Ob die <b>lesbare</b> Seite einer Weltflaeche ihre +z-Richtung ist.
        ///
        /// WARUM DAS EINE SCHRAUBE IST UND KEINE GEWISSHEIT
        /// -----------------------------------------------
        /// Weil sie nicht messbar war. <c>Transform.forward</c> ist +z,
        /// und die Probe meldete, dass genau diese Richtung
        /// zur Mitte des Rings zeigt -- bei allen dreizehn Staenden, dot
        /// +0,93. In der Brille ist die Schrift trotzdem von aussen und von
        /// innen spiegelverkehrt.
        ///
        /// Beobachtung schlaegt Rechnung: Die lesbare Seite ist also nicht
        /// +z, sondern -z. Das laesst sich mit UI-Shadern auch nicht am Bild
        /// unterscheiden, weil sie nicht wegschneiden -- eine Flaeche ist von
        /// beiden Seiten zu sehen, nur von hinten gespiegelt.
        ///
        /// Steht hier das Falsche, ist es eine Zeile: Alle Tafeln und
        /// Bedienfelder haengen daran.
        /// </summary>
        public const bool FrontIsPlusZ = false;

        /// <summary>
        /// Wie eine Flaeche gedreht wird, damit ihre lesbare Seite den
        /// Betrachter in der Mitte ansieht. <paramref name="seite"/> ist +1
        /// fuer rechts und -1 fuer links.
        /// </summary>
        public static Quaternion SurfaceRotation(float seite)
            => Quaternion.Euler(
                0f,
                (FrontIsPlusZ ? 180f : 0f) + seite * BoardTilt,
                0f);

        /// <summary>
        /// Hoehe, auf der der Fuss des Roboters steht.
        ///
        /// WARUM 0,95 UND NICHT 0,55
        /// -------------------------
        /// Weil ein KR 10 unter seinen eigenen Fuss greift. Die Schulter
        /// sitzt c1 = 0,40 m ueber dem Fuss, und von dort reicht der Arm
        /// c2 + c3 + c4 = 0,56 + 0,515 + 0,08 = 1,155 m. Senkrecht nach
        /// unten sind das 0,755 m <b>unter</b> dem Fuss.
        ///
        /// Auf einem 0,55 m hohen Podest faehrt er damit 0,2 m in den Boden,
        /// und genau das war an Stand 0 zu sehen. 0,95 m
        /// laesst auch in der tiefsten Haltung 0,2 m Luft.
        ///
        /// Es passt zugleich besser zu <see cref="LowerEdge"/>: Der Inhalt
        /// lag bisher bei 0,55 bis 1,65 m und damit unterhalb des Bereichs,
        /// den ein stehender Mensch ansieht. Jetzt liegt er darin.
        /// </summary>
        public const float ContentHeight = 0.95f;

        /// <summary>Abstand zwischen zwei Staenden, auf dem Ring gemessen.</summary>
        public const float Spacing = 5.0f;

        /// <summary>
        /// Plaetze auf dem Ring.
        ///
        /// Mehr Plaetze als Staende ist Absicht und keine Reserve: Der
        /// unbesetzte Bogen ist der <b>Eingang</b>. Ohne ihn stuende man
        /// beim Betreten mitten in einer geschlossenen Wand aus Tafeln.
        ///
        /// Die Zahl steht fest, damit der Radius feststeht. Haenge die Zahl
        /// an die Zahl der Staende, und jeder neue Stand verschiebt alle
        /// anderen: Dann stimmt kein Schraubenbild aus der Brille mehr mit
        /// dem naechsten ueberein, und niemand findet den Stand wieder, den
        /// er gestern angesehen hat.
        /// </summary>
        public const int Slots = 16;

        /// <summary>
        /// Radius des Rings, gerechnet aus Plaetzen und Abstand: Der Bogen
        /// zwischen zwei Plaetzen ist <see cref="Spacing"/> lang.
        /// </summary>
        public const float Radius = Slots * Spacing / (2f * Mathf.PI);

        /// <summary>Wo Platz <paramref name="nummer"/> auf dem Ring liegt.</summary>
        public static Vector3 SlotPosition(int nummer)
        {
            float w = Winkel(nummer);
            return new Vector3(Mathf.Sin(w), 0f, Mathf.Cos(w)) * Radius;
        }

        /// <summary>
        /// Wie Platz <paramref name="nummer"/> steht, damit sein -z zur
        /// Mitte zeigt.
        /// </summary>
        public static Quaternion SlotFacing(int nummer)
            => Quaternion.Euler(0f, Winkel(nummer) * Mathf.Rad2Deg, 0f);

        private static float Winkel(int nummer) => nummer * 2f * Mathf.PI / Slots;

        public Transform Root { get; }

        /// <summary>Der Platz fuer den Inhalt, Ursprung auf <see cref="ContentHeight"/>.</summary>
        public Transform Stage { get; }

        /// <summary>
        /// Die Tafel als Weltflaeche, eine Canvas-Einheit je Millimeter.
        ///
        /// WARUM SIE NACH AUSSEN GEHT
        /// --------------------------
        /// Fuer den Versuch mit Compositor-Ebenen (<see cref="BoardLayerHook"/>):
        /// Die Schicht dafuer haengt die Tafel unter eine Ebene und zurueck.
        /// Wer sie umhaengt, gibt sie mit derselben lokalen Lage unter
        /// <see cref="Root"/> zurueck; die Schau selbst rechnet nur mit ihren
        /// Texten, nicht mit ihrem Platz in der Hierarchie.
        /// </summary>
        public Canvas Board { get; }

        private readonly TextMeshProUGUI messwerte;
        private readonly TextMeshProUGUI hinweis;

        /// <summary>
        /// Der Fliesstext der Tafel. Gemerkt, damit ein Stand seine
        /// Erklaerung aendern kann: Ein Stand, der auf Knopfdruck etwas
        /// anderes zeigt, muss auch etwas anderes erklaeren, sonst steht
        /// unter dem Ellbogen die Beschreibung des Handgelenks.
        /// </summary>
        private readonly TextMeshProUGUI fliesstext;

        /// <summary>Die Kopfzeile. Gemerkt, weil die Nummer darin mit dem Platz wandern muss.</summary>
        private readonly TextMeshProUGUI kopfzeile;
        private readonly CanvasGroup tafelGruppe;

        /// <summary>Der Titel, wie er auf der Tafel steht.</summary>
        public string Title { get; }

        /// <summary>Der Platz auf dem Ring, von 0.</summary>
        public int Slot { get; private set; }

        /// <summary>
        /// Setzt den Stand auf einen anderen Platz.
        ///
        /// WOFUER DAS GEBRAUCHT WIRD
        /// -------------------------
        /// Die Schau legt ihre eigenen Staende in fester Reihenfolge an. Was
        /// danach kommt, meldet sich ueber <c>Extend</c> an, und die
        /// Reihenfolge der Anmeldungen haengt davon ab, in welcher Folge
        /// Unity die Assemblies laedt. Das ist nicht zugesichert: Derselbe
        /// Stand landete heute auf Platz 13 und morgen auf Platz 10.
        ///
        /// Deshalb wird nach allen Anmeldungen einmal sortiert und neu
        /// gesetzt. Dass der Inhalt dabei mitwandert, besorgt die Hierarchie:
        /// Er haengt unter <see cref="Root"/>.
        /// </summary>
        public void MoveToSlot(int nummer)
        {
            Slot = nummer;
            Root.name = $"{nummer:00} {Title}";

            // Die Nummer in der Kopfzeile wandert mit. Im Bildtest vom 11.11.
            // stand auf Platz 12 eine Tafel mit "10 Roboterbibliothek": Die
            // Kopfzeile trug die Nummer aus dem Bau, der Platz die aus dem
            // Sortieren.
            if (kopfzeile != null) kopfzeile.text = $"{nummer}  {Title}";
            Root.localPosition = SlotPosition(nummer);
            Root.localRotation = SlotFacing(nummer);

            // Befund vom 16.11.: zwei Roboter an einem Stand. Ein Stand wird
            // nach dem Bauen noch auf seinen Platz sortiert, und eine
            // Articulation-Wurzel bleibt dabei in der Welt stehen: Ihre Lage
            // gehoert dem Physikmotor, nicht der Hierarchie. Der Roboter von
            // "URDF versus DH" stand so am Podest des Nachbarn, bis der Stand
            // zum ersten Mal geweckt wurde. Hier wird jede Wurzel sofort an
            // die neue Lage ihres Transforms gesetzt.
            foreach (ArticulationBody k in Root.GetComponentsInChildren<ArticulationBody>())
            {
                if (!k.enabled || !k.isRoot) continue;
                k.TeleportRoot(k.transform.position, k.transform.rotation);
            }
        }

        public ShowcaseStation(Transform eltern, int nummer, string titel, string erklaerung)
        {
            Title = titel;
            Root = new GameObject($"{nummer:00} {titel}").transform;
            Root.SetParent(eltern, false);
            MoveToSlot(nummer);

            Stage = new GameObject("Buehne").transform;
            Stage.SetParent(Root, false);
            Stage.localPosition = new Vector3(0f, ContentHeight, 0f);

            // Der Vorhang sitzt an der Wurzel und nicht an der Buehne: Er
            // muss laufen, und die Buehne gehoert dem Inhalt.
            vorhang = Root.gameObject.AddComponent<StageCurtain>();
            vorhang.Stage = Stage;

            // --- Tafel ------------------------------------------------------
            var tafel = ShowcaseStyle.Surface(Root, "Tafel",
                                              ShowcaseStyle.PanelWidth * ShowcaseStyle.UnitsPerMeter,
                                              ShowcaseStyle.PanelHeight * ShowcaseStyle.UnitsPerMeter);
            tafel.transform.localPosition =
                new Vector3(BoardSide, BoardHeight, BoardDistance);
            // 180 Grad, damit die Vorderseite nach -z sieht, also zur Mitte
            // des Rings; dazu die Schraege, damit sie den Betrachter ansieht,
            // der zwischen Tafel und Bedienfeld steht und nicht genau davor.
            tafel.transform.localRotation = SurfaceRotation(+1f);
            Board = tafel;

            var inhalt = new GameObject("Inhalt", typeof(RectTransform));
            inhalt.transform.SetParent(tafel.transform, false);
            ShowcaseStyle.Fill((RectTransform)inhalt.transform, ShowcaseStyle.PanelPadding);

            // ANKER STATT FESTER ABSTAENDE
            // ----------------------------
            // Die erste Fassung setzte alle drei Felder auf feste Hoehen:
            // Kopf 80, Text 200, Messwerte ab 300. Bei den laengeren
            // Erklaerungen lief der Text aus seinem Kasten heraus und legte
            // sich ueber die Messwerte. Am 21.10. auf den Bildern aus der
            // Brille zu sehen.
            //
            // Jetzt haengt der Kopf oben, die Messwerte haengen **unten**,
            // und der Fliesstext fuellt dazwischen, was uebrig bleibt. Damit
            // kann sich nichts mehr ueberlagern, egal wie lang der Text ist.
            var kopf = ShowcaseStyle.Text(inhalt.transform, $"{nummer}  {titel}",
                                          ShowcaseStyle.FontHeading, ShowcaseStyle.Accent);

            // EINE ZEILE, NOTFALLS KLEINER
            // ----------------------------
            // Befund aus der Brille: Ueberschrift und Text kollidieren.
            // Ursache: Die Ueberschrift durfte umbrechen, ihr Kasten war
            // aber nur eine Zeile hoch. "3  Jacobi und Manipulierbarkeit"
            // braucht bei 6 cm Schrift mehr als die Tafelbreite, brach also
            // auf zwei Zeilen und schob die zweite in den Fliesstext.
            //
            // Ein Titel ist eine Zeile. Passt er nicht, wird er kleiner und
            // nicht laenger. Die Untergrenze ist so gewaehlt, dass er auf
            // einen Meter Abstand noch lesbar bleibt.
            kopf.enableWordWrapping = false;
            kopf.enableAutoSizing = true;
            kopf.fontSizeMax = ShowcaseStyle.FontHeading;
            kopf.fontSizeMin = 34f;
            kopf.overflowMode = TextOverflowModes.Ellipsis;
            kopfzeile = kopf;

            var kopfRt = (RectTransform)kopf.transform;
            kopfRt.anchorMin = new Vector2(0f, 1f);
            kopfRt.anchorMax = new Vector2(1f, 1f);
            kopfRt.pivot = new Vector2(0.5f, 1f);
            kopfRt.offsetMin = new Vector2(0f, -100f);
            kopfRt.offsetMax = Vector2.zero;

            messwerte = ShowcaseStyle.Text(inhalt.transform, "",
                                           ShowcaseStyle.FontSmall, ShowcaseStyle.Dimmed);

            // DER KASTEN WAECHST NICHT NACH OBEN
            // ----------------------------------
            // Im Bildtest vom 11.11. lief ein Messwert mit vier Zeilen ueber
            // seinen Kasten hinaus, nach oben, in den Fliesstext hinein.
            // Deshalb ist der Kasten jetzt 15 cm hoch statt 11, und die
            // Schrift schrumpft bis 2 cm, bevor sie ueberlaeuft.
            messwerte.enableAutoSizing = true;
            messwerte.fontSizeMin = 20f;
            messwerte.fontSizeMax = ShowcaseStyle.FontSmall;
            // Die Messwerte fangen ueber dem Hinweis an und nicht am
            // Rand. Vorher lagen beide im unteren Streifen: Der Hinweis
            // belegte 0 bis 45, die Messwerte 0 bis 110, und die unterste
            // Zeile der Messwerte stand im Hinweis.
            var messRt = (RectTransform)messwerte.transform;
            messRt.anchorMin = new Vector2(0f, 0f);
            messRt.anchorMax = new Vector2(1f, 0f);
            messRt.pivot = new Vector2(0.5f, 0f);
            messRt.offsetMin = new Vector2(0f, 50f);
            messRt.offsetMax = new Vector2(0f, 200f);

            // DER FLIESSTEXT ROLLT, STATT ZU SCHRUMPFEN
            // -----------------------------------------
            // Die alte Fassung liess ihn sich selbst verkleinern, bis er in
            // seinen Kasten passte. Das verhinderte das Ueberlaufen und
            // erzeugte dafuer das andere Problem: Je mehr ein Stand zu
            // erklaeren hatte, desto kleiner wurde seine Schrift. Gerade die
            // wichtigen Staende waren die unleserlichen.
            //
            // Jetzt steht die Schrifthoehe fest, und was nicht hineinpasst,
            // rollt. Nach dem Vorbild der TCS-Tafeln.
            ScrollRect rolle = ShowcaseStyle.ScrollArea(inhalt.transform,
                                                         out RectTransform rollInhalt);
            var rolleRt = (RectTransform)rolle.transform;
            rolleRt.anchorMin = Vector2.zero;
            rolleRt.anchorMax = Vector2.one;
            rolleRt.offsetMin = new Vector2(0f, 205f);
            rolleRt.offsetMax = new Vector2(0f, -110f);

            // Lage und Hoehe stellt die Layoutgruppe der Rollflaeche. Ein
            // eigener Groessenpasser am Text waere ein zweiter Herr ueber
            // dasselbe Rechteck, und Unity meldet dann zu Recht einen
            // Konflikt.
            fliesstext = ShowcaseStyle.Text(rollInhalt, erklaerung,
                                            ShowcaseStyle.FontBody,
                                            ShowcaseStyle.TextColor);

            hinweis = ShowcaseStyle.Text(inhalt.transform, "Come closer",
                                         ShowcaseStyle.FontSmall, ShowcaseStyle.Accent,
                                         TextAlignmentOptions.BottomRight);
            var hinweisRt = (RectTransform)hinweis.transform;
            hinweisRt.anchorMin = new Vector2(0f, 0f);
            hinweisRt.anchorMax = new Vector2(1f, 0f);
            hinweisRt.pivot = new Vector2(0.5f, 0f);
            hinweisRt.offsetMin = Vector2.zero;
            hinweisRt.offsetMax = new Vector2(0f, 45f);

            tafelGruppe = tafel.gameObject.AddComponent<CanvasGroup>();

            // --- Bodenmarke -------------------------------------------------
            // Ein flacher Teller, damit man im Raum sieht, wo ein Stand
            // anfaengt. Ohne ihn stehen die Dinge scheinbar frei in der Luft,
            // und genau das verwirrt in VR.
            GameObject teller = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            teller.name = "Bodenmarke";
            Object.Destroy(teller.GetComponent<Collider>());
            teller.transform.SetParent(Root, false);
            teller.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            teller.transform.localScale = new Vector3(1.6f, 0.01f, 1.6f);
            teller.GetComponent<MeshRenderer>().sharedMaterial =
                Kinematics.Visuals.VisualMaterial.Unlit(new Color(0.18f, 0.2f, 0.25f, 1f));

            // Alle gezeichneten Arme haben ihre Basis auf dieser Hoehe. Ein
            // sichtbares Podest darunter laesst das erste Gelenk als
            // angebauten Roboter lesen und nicht als Kette, die in der Luft
            // haengt.
            GameObject sockel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            sockel.name = "Roboterpodest";
            Object.Destroy(sockel.GetComponent<Collider>());
            sockel.transform.SetParent(Root, false);
            sockel.transform.localPosition = new Vector3(0f, ContentHeight * 0.5f, 0f);
            sockel.transform.localScale = new Vector3(0.55f, ContentHeight * 0.5f, 0.55f);
            sockel.GetComponent<MeshRenderer>().sharedMaterial =
                Kinematics.Visuals.VisualMaterial.Unlit(new Color(0.28f, 0.31f, 0.37f, 1f));
        }

        /// <summary>
        /// Das Bedienfeld neben der Tafel, oder null, solange keiner einen
        /// Knopf verlangt hat.
        ///
        /// Es entsteht erst beim ersten <see cref="Knopf"/>. Ein Stand, der
        /// nichts zu bedienen hat, bekommt auch keine leere Flaeche
        /// danebengehaengt.
        /// </summary>
        private Transform bedienfeld;
        private int knopfzahl;

        /// <summary>
        /// Wie viele Knoepfe ins Bedienfeld passen. Mehr sind in VR keine
        /// Bedienung mehr, sondern eine Liste, und sie fallen ausserdem aus
        /// dem Band zwischen <see cref="LowerEdge"/> und
        /// <see cref="UpperEdge"/> heraus.
        /// </summary>
        public const int MaxButtons = 8;

        /// <summary>
        /// Haengt einen Knopf ins Bedienfeld. Der erste legt das Feld an.
        ///
        /// WARUM NEBEN DER TAFEL UND NICHT DARAUF
        /// --------------------------------------
        /// Die Tafel erklaert, das Feld bedient. Haette beides denselben
        /// Platz, muesste der Text weichen, sobald ein Stand mehr als zwei
        /// Knoepfe braucht -- und der Text ist das, was einen Stand
        /// verstaendlich macht.
        ///
        /// Es steht links, weil die Tafel rechts haengt: So hat man beides
        /// im Blick, ohne den Kopf zu drehen.
        /// </summary>
        public Button AddButton(string beschriftung, UnityEngine.Events.UnityAction bei)
        {
            if (bedienfeld == null) FeldAnlegen();

            Button knopf = ShowcaseStyle.MakeButton(bedienfeld, beschriftung, bei);
            var rt = (RectTransform)knopf.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(0f, 0f);
            rt.offsetMax = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(0f, -knopfzahl * (ShowcaseStyle.ButtonHeight + 16f));
            rt.sizeDelta = new Vector2(0f, ShowcaseStyle.ButtonHeight);

            knopfzahl++;
            if (knopfzahl > MaxButtons)
                Debug.LogWarning($"[Showcase] Station '{Title}' has {knopfzahl} "
                                 + $"buttons, the panel holds {MaxButtons}. The "
                                 + $"button '{beschriftung}' lies outside and "
                                 + "cannot be hit.");
            return knopf;
        }

        private void FeldAnlegen()
        {
            // Hoch genug fuer acht Knoepfe. Es waren sechs, und der
            // ROS-Stand hatte genau sechs: Der siebte waere unsichtbar aus
            // dem Feld gefallen, ohne dass irgendwo etwas gemeldet haette.
            //
            // Acht ist das Ende. Bei 9 cm je Knopf und 1,6 cm Abstand sind
            // das 0,93 m Feldhoehe; mittig auf 1,50 m reicht es von 1,03 bis
            // 1,96 m und bleibt damit genau in dem Band, das ein stehender
            // Betrachter ohne Buecken und Strecken erreicht. Ein neunter
            // Knopf muesste darueber oder darunter hinaus.
            const float hoehe = 8 * (ShowcaseStyle.ButtonHeight + 16f) + 2 * ShowcaseStyle.PanelPadding;

            Canvas feld = ShowcaseStyle.Surface(Root, "Bedienfeld",
                                                0.55f, hoehe * ShowcaseStyle.UnitsPerMeter);
            // Gegenueber der Tafel, spiegelbildlich angeschraegt: Beide
            // flankieren den Inhalt, der Betrachter steht dazwischen.
            feld.transform.localPosition =
                new Vector3(-BoardSide, BoardHeight - 0.05f, BoardDistance);
            feld.transform.localRotation = SurfaceRotation(-1f);

            var inhalt = new GameObject("Knoepfe", typeof(RectTransform));
            inhalt.transform.SetParent(feld.transform, false);
            ShowcaseStyle.Fill((RectTransform)inhalt.transform, ShowcaseStyle.PanelPadding);
            bedienfeld = inhalt.transform;

            bedienfeldGruppe = feld.gameObject.AddComponent<CanvasGroup>();
        }

        private CanvasGroup bedienfeldGruppe;

        /// <summary>
        /// Was gerade unten auf der Tafel steht. Fuer Tests, die einen Stand
        /// bedienen und pruefen wollen, was er meldet, ohne die Tafel in der
        /// Hierarchie zu suchen: Als Compositor-Ebene haengt sie woanders.
        /// </summary>
        public string ReadoutText => messwerte != null ? messwerte.text : "";

        /// <summary>Schreibt die laufenden Messwerte unten auf die Tafel.</summary>
        public void Readout(string text)
        {
            if (messwerte != null) messwerte.text = text;
        }

        /// <summary>
        /// Tauscht die Erklaerung auf der Tafel aus.
        ///
        /// WOFUER
        /// ------
        /// Fuer Staende, die auf Knopfdruck etwas anderes zeigen. Der Stand
        /// Singularitaeten schaltet durch Handgelenk, Ellbogen und Schulter,
        /// erklaerte aber in allen drei Faellen das Handgelenk: In der Brille
        /// liest man dann eine Beschreibung, die nicht zu dem passt, was sich
        /// bewegt. Das ist schlimmer als keine Beschreibung, denn man sucht
        /// den Fehler bei sich.
        ///
        /// Der Unterschied zu <see cref="Readout"/>: Dort stehen Messwerte,
        /// die sich jeden Takt aendern. Hier steht, was der Stand zeigt, und
        /// das aendert sich nur auf Zutun.
        /// </summary>
        public void Explain(string text)
        {
            if (fliesstext != null) fliesstext.text = text;
        }

        /// <summary>
        /// Weckt den Stand: Die Buehne wird sichtbar, die Tafel hell.
        ///
        /// Dass ein ruhender Stand seine Buehne <b>versteckt</b> und nicht
        /// nur anhaelt, ist Absicht. Ein stehengebliebener Roboter sieht aus
        /// wie ein kaputter Roboter. Eine leere Buehne mit lesbarer Tafel
        /// sieht aus wie eine Einladung, naeherzukommen.
        /// </summary>
        public void Wake()
        {
            IsAwake = true;
            Zeigen(true);
            Helligkeit(1f);
            if (hinweis != null) hinweis.gameObject.SetActive(false);
            geweckt?.Invoke();
        }

        /// <summary>
        /// Was geschehen soll, sobald der Stand wieder sichtbar wird.
        ///
        /// WOFUER DAS NOETIG IST
        /// ---------------------
        /// Befund: Der Versatz entsteht beim Entfernen und Wiederannaehern,
        /// also beim Abschalten und neu Laden eines Standes. Das ist kein Zufall,
        /// sondern die Folge von <see cref="Sleep"/>: Es schaltet die
        /// Buehne ab, und eine Articulation-Hierarchie wird dabei im
        /// Physikmotor abgebaut und beim Einschalten neu aufgebaut.
        ///
        /// Dabei geht verloren, was <c>ShowcaseRobots.Anchor</c> gesetzt
        /// hatte: die festgenagelte Wurzel, die Lage im Physikmotor und die
        /// genullten Geschwindigkeiten. Das Modell kommt an einer anderen
        /// Stelle wieder hoch als das Skelett.
        ///
        /// Wer ein Modell aufstellt, haengt sich deshalb hier ein und zieht
        /// es beim Wecken nach.
        /// </summary>
        public void OnWake(System.Action was) => geweckt += was;

        /// <summary>
        /// Was geschehen soll, sobald der Stand schlaeft. Das Gegenstueck zu
        /// <see cref="OnWake"/>, gerufen nach dem Abdunkeln.
        ///
        /// WOFUER
        /// ------
        /// Fuer alles, was nur ein wacher Stand haben darf. Anlass ist die
        /// Tafel als Compositor-Ebene: Der Compositor verkraftet nur eine
        /// Handvoll Ebenen, also bekommt nur der Stand eine, vor dem man
        /// steht, und gibt sie beim Einschlafen wieder ab.
        /// </summary>
        public void OnSleep(System.Action was) => eingeschlafen += was;

        /// <summary>
        /// Ob der Takt des Standes steht.
        ///
        /// WARUM DIE STATION DAS WEISS UND NICHT NUR DER KNOPF
        /// ---------------------------------------------------
        /// Befund aus der Brille: *"ich mag den drag tcp Effekt. aber das
        /// muss dann zB das play automatisch pausieren. und wenn man wieder
        /// play klickt, spielt alles wieder die bahn ab"*. Ein Stand, der
        /// merkt, dass sein Werkzeugpunkt gezogen wird, muss anhalten
        /// koennen, und der Knopf muss das zeigen. Deshalb liegt der
        /// Zustand hier, und Knopf wie Stand sprechen ueber
        /// <see cref="SetPaused"/> und <see cref="PausedChanged"/>.
        /// </summary>
        public bool Paused { get; private set; }

        /// <summary>Wird gerufen, wenn <see cref="Paused"/> sich aendert, mit dem neuen Wert.</summary>
        public event System.Action<bool> PausedChanged;

        /// <summary>Haelt den Takt an oder laesst ihn weiterlaufen. Gleichbleibend: nichts.</summary>
        public void SetPaused(bool an)
        {
            if (Paused == an) return;
            Paused = an;
            PausedChanged?.Invoke(an);
        }


        private System.Action geweckt;
        private System.Action eingeschlafen;

        /// <summary>
        /// Ob der Stand wach ist, also der, vor dem der Betrachter steht.
        /// Ein Zeichner, der teure Arbeit sparen will, kann hier fragen;
        /// fuer die Sichtbarkeit muss er es nicht, die besorgt der Vorhang.
        /// </summary>
        public bool IsAwake { get; private set; }

        private readonly StageCurtain vorhang;

        // --- Besitzer beim Vermittler ---------------------------------------
        //
        // Ein Stand ist der Besitzer, der geteilte Dinge beansprucht (den
        // ROS-Arm zum Beispiel). Die Schau gibt beim Einschlafen alles frei
        // (ResourceArbiter.ReleaseAll), ihre Politik erteilt nur dem wachen.

        string IResourceOwner.OwnerId => "station:" + Title;

        /// <summary>Fuer "in use by X".</summary>
        public string DisplayName => Title;

        private Canvas belegtFeld;
        private TextMeshProUGUI belegtText;
        private Button uebernehmenKnopf;
        private UnityEngine.Events.UnityAction uebernehmen;

        /// <summary>Was das Feld unter dem Bedienfeld gerade sagt, leer wenn es verborgen ist.</summary>
        public string BusyText => belegtFeld != null && belegtFeld.gameObject.activeSelf ? belegtText.text : "";

        /// <summary>Der Knopf "Take over", oder null, solange das Feld nie gebraucht wurde.</summary>
        public Button TakeOverButton => uebernehmenKnopf;

        /// <summary>
        /// Zeigt unter dem Bedienfeld, dass etwas belegt ist ("ROS arm in
        /// use by X"), mit einem Knopf "Take over", oder verbirgt das Feld
        /// (leerer Text). Ohne <paramref name="takeOver"/> nur der Text.
        ///
        /// WARUM EIN EIGENES FELD
        /// ----------------------
        /// Das Bedienfeld ist mit acht Knoepfen voll (<see cref="MaxButtons"/>),
        /// und der Knopf "Take over" darf nicht mit dem Bedienfeld gesperrt
        /// werden: Er ist genau fuer den Fall da, in dem der Stand nicht darf.
        /// </summary>
        public void ShowBusy(string text, UnityEngine.Events.UnityAction takeOver)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (belegtFeld != null && belegtFeld.gameObject.activeSelf)
                    belegtFeld.gameObject.SetActive(false);
                uebernehmen = null;
                return;
            }
            if (belegtFeld == null) BelegtAnlegen();
            if (belegtText.text != text) belegtText.text = text;
            uebernehmen = takeOver;
            if (uebernehmenKnopf.gameObject.activeSelf != (takeOver != null))
                uebernehmenKnopf.gameObject.SetActive(takeOver != null);
            if (!belegtFeld.gameObject.activeSelf) belegtFeld.gameObject.SetActive(true);
        }

        private void BelegtAnlegen()
        {
            const float breite = 0.55f;
            const float hoehe = 0.20f;
            belegtFeld = ShowcaseStyle.Surface(Root, "Belegt", breite, hoehe);
            // Unter dem Bedienfeld, gleich angeschraegt. Das Feld reicht bis
            // etwa 1,03 m hinunter, dieses sitzt knapp darunter.
            belegtFeld.transform.localPosition = new Vector3(-BoardSide, LowerEdge - 0.09f, BoardDistance);
            belegtFeld.transform.localRotation = SurfaceRotation(-1f);

            var inhalt = new GameObject("Inhalt", typeof(RectTransform));
            inhalt.transform.SetParent(belegtFeld.transform, false);
            ShowcaseStyle.Fill((RectTransform)inhalt.transform, ShowcaseStyle.PanelPadding * 0.5f);

            belegtText = ShowcaseStyle.Text(inhalt.transform, "", ShowcaseStyle.FontBody * 0.8f,
                                            new Color(1f, 0.72f, 0.42f, 1f), TextAlignmentOptions.Center);
            var rt = (RectTransform)belegtText.transform;
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            uebernehmenKnopf = ShowcaseStyle.MakeButton(inhalt.transform, "Take over", () => uebernehmen?.Invoke());
            var kr = (RectTransform)uebernehmenKnopf.transform;
            kr.anchorMin = new Vector2(0.2f, 0f);
            kr.anchorMax = new Vector2(0.8f, 0.5f);
            kr.offsetMin = Vector2.zero;
            kr.offsetMax = Vector2.zero;
        }

        /// <summary>Legt den Stand schlafen.</summary>
        public void Sleep()
        {
            IsAwake = false;
            ShowBusy(null, null);
            Zeigen(false);
            Helligkeit(0.45f);
            if (hinweis != null) hinweis.gameObject.SetActive(true);
            eingeschlafen?.Invoke();
        }

        /// <summary>
        /// Zeigt oder verbirgt den Inhalt der Buehne, <b>ohne</b> sie
        /// abzuschalten.
        ///
        /// WARUM NICHT EINFACH SetActive
        /// -----------------------------
        /// Weil eine Articulation-Hierarchie das nicht uebersteht, und das
        /// ist gemessen und nicht vermutet: Entfernen und wieder Annaehern
        /// brachte Skelett und Roboter weiterhin auseinander.
        ///
        /// Der Test <c>VersatzNachSchlafenTests</c> hat es dann gezeigt. Nach
        /// jedem Zyklus aus Schlafen und Wecken:
        ///
        ///   Jeder Gelenkwinkel: befohlen 0,4000, gelesen 0,4000 rad.
        ///   Die Wurzel: unveraendert bei (12.30, 0.95, 4.48).
        ///   Der Werkzeugpunkt: 0 mm, dann 521 mm, dann 867 mm, dann 1038 mm.
        ///
        /// Gelenke richtig, Wurzel richtig, Werkzeug falsch, und der Fehler
        /// <b>summiert sich</b>. Das kann nur eines bedeuten: Beim Einschalten
        /// baut Unity die Articulation aus den <b>Transforms</b> neu auf und
        /// nimmt deren augenblickliche Lage als Ruhelage. Die Transforms
        /// standen aber bei q = 0,4, und auf diese neue Null kommen die
        /// 0,4 rad dann noch einmal obendrauf. Jeder Zyklus legt denselben
        /// Betrag nach.
        ///
        /// Dagegen hilft kein Nachziehen, denn es gibt keine Schnittstelle,
        /// um die Ruhelage zurueckzusetzen. Es hilft nur, die Hierarchie nie
        /// abzuschalten.
        ///
        /// WAS ES STATTDESSEN KOSTET
        /// -------------------------
        /// Die Modelle aller Staende rechnen jetzt immer mit. Teuer ist das
        /// nicht: Sie sind unbeweglich festgenagelt, haben seit dem 10.11.
        /// keine Kontakte mehr, und ohne Takt bewegt sich kein Gelenk. Ein
        /// ruhender Stand kostet damit einen Solver-Durchgang ohne Arbeit.
        /// </summary>
        private void Zeigen(bool an)
        {
            // Ueber den Vorhang und nicht mehr einmal von Hand: Ein einmal
            // abgeschalteter Renderer blieb nicht aus, sobald ein Zeichner
            // mit eigenem LateUpdate ihn wieder einschaltete oder einen neuen
            // anlegte. Der Vorhang haelt die Buehne in jedem Bild dunkel.
            //
            // Linien, Spuren, Dreibeine und Schriften im Raum sind Renderer
            // und sind damit erfasst. Was nicht erfasst ist, sind Partikel,
            // Lichter und Flaechen auf einer Canvas, und die gibt es auf
            // keiner Buehne.
            if (an) vorhang.Open();
            else vorhang.Close();
        }

        private void Helligkeit(float f)
        {
            if (tafelGruppe != null) tafelGruppe.alpha = f;

            if (bedienfeldGruppe == null) return;
            bedienfeldGruppe.alpha = f;
            // Ein ruhender Stand darf nicht bedienbar sein: Sonst drueckt man
            // von weitem einen Knopf an einem Stand, dessen Buehne gar nicht
            // sichtbar ist, und nichts passiert sichtbar.
            bedienfeldGruppe.interactable = f > 0.9f;
            bedienfeldGruppe.blocksRaycasts = f > 0.9f;
        }
    }
}
