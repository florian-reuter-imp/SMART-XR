using SmartXR.Kinematics.Visuals;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Der Maßstab für alle Oberflächen dieser Szene, an einer Stelle.
    ///
    /// DIE REGEL
    /// ---------
    /// Eine Weltflaeche bekommt <see cref="UnitsPerMeter"/> = 0.001 als
    /// Skala. Damit ist **eine Canvas-Einheit genau ein Millimeter**, und
    /// jede Groesse laesst sich direkt ablesen: 800 Einheiten sind 80 cm,
    /// eine Schrift der Groesse 50 ist 5 cm hoch.
    ///
    /// WARUM GERADE SO
    /// ---------------
    /// Weil es im Projekt schon einmal richtig gemacht wurde: Das Panel in
    /// <c>TCS.prefab</c> steht auf 1000 x 700 Einheiten bei Skala 0.001 und
    /// misst damit 1,0 x 0,7 m. Es ist das einzige, das in VR gestimmt hat.
    ///
    /// Die anderen zeigen, was ohne eine solche Regel passiert: In Szene 1
    /// stehen fuenf Flaechen auf 11,44 x 6,73 m, in Szene 3 drei Flaechen auf
    /// 100 x 100 m. Das sind keine Tippfehler, sondern das Ergebnis davon,
    /// dass man am Bildschirm so lange skaliert, bis es passt.
    ///
    /// VORGEGEBENE MASSE
    /// -----------------
    /// Panel 0,5 bis 1 m, Schrift etwa 5 cm, Knoepfe 5 bis 10 cm. Die Werte
    /// hier liegen in diesen Bereichen. Sie sind bewusst als Konstanten
    /// sichtbar und nicht in den Bauroutinen verstreut: Wenn sich beim
    /// Ausprobieren zeigt, dass die Schrift zu klein ist, aendert man eine
    /// Zahl und nicht dreissig.
    /// </summary>
    public static class ShowcaseStyle
    {
        /// <summary>Skala einer Weltflaeche: eine Einheit ist ein Millimeter.</summary>
        public const float UnitsPerMeter = 0.001f;

        // --- Panel ----------------------------------------------------------
        /// <summary>
        /// Breite und Hoehe einer Tafel, in Canvas-Einheiten.
        ///
        /// WARUM GROESSER ALS VORHER
        /// -------------------------
        /// Befund aus der Brille: Die Tafeln waren zu voll und zu klein
        /// fuer ihren Text. Die Tafel war 0,80 x 0,50 m, und davon blieben
        /// nach Kopf, Messwerten und Hinweis noch 0,29 m fuer die Erklaerung.
        /// Der Text passte nur, weil er sich selbst verkleinerte -- bis auf
        /// 3 cm Schrifthoehe, und das ist in der Brille die Grenze.
        ///
        /// Jetzt 1,00 x 0,70 m, und der Fliesstext rollt, statt zu
        /// schrumpfen. Lesbar bleibt damit immer; sichtbar ist notfalls
        /// weniger, und das ist die richtige Richtung.
        /// </summary>
        public const float PanelWidth = 1000f;  // 1,00 m
        public const float PanelHeight = 700f;   // 0,70 m
        public const float PanelPadding = 40f;    // 4 cm

        // --- Schrift --------------------------------------------------------
        public const float FontHeading = 60f;  // 6 cm
        public const float FontBody = 40f;  // 4 cm
        public const float FontSmall = 32f;  // 3,2 cm, fuer Messwerte

        // --- Knoepfe --------------------------------------------------------
        public const float ButtonHeight = 90f;   // 9 cm, im Bereich 5 bis 10 cm
        public const float ButtonWidth = 260f;  // 26 cm

        // --- Farben ---------------------------------------------------------
        public static readonly Color Background = new Color(0.08f, 0.09f, 0.12f, 0.88f);
        public static readonly Color TextColor = new Color(0.94f, 0.95f, 0.97f, 1f);
        public static readonly Color Dimmed = new Color(0.62f, 0.66f, 0.72f, 1f);
        public static readonly Color Accent = new Color(0.30f, 0.69f, 0.94f, 1f);

        /// <summary>
        /// Legt eine Weltflaeche an, deren Groesse in Metern angegeben wird.
        /// Innen wird in Millimetern gerechnet, aussen in Metern: Das ist die
        /// einzige Umrechnung, und sie steht nur hier.
        /// </summary>
        public static Canvas Surface(Transform eltern, string name,
                                     float breiteMeter, float hoeheMeter)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas),
                                    typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(eltern, false);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(breiteMeter / UnitsPerMeter,
                                       hoeheMeter / UnitsPerMeter);
            rt.localScale = Vector3.one * UnitsPerMeter;

            // Dynamische Pixeldichte: Ohne das wirkt Schrift auf einer
            // Weltflaeche in VR ausgefranst, weil die Flaeche in Canvas-
            // Einheiten gross ist, auf dem Display aber wenige Pixel belegt.
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f;
            scaler.referencePixelsPerUnit = 100f;

            var bild = go.AddComponent<Image>();
            bild.color = Background;

            Rueckwand(go.transform, rt.sizeDelta);
            XrStrahlenEmpfangen(go);

            return canvas;
        }

        /// <summary>
        /// Haengt den Raycaster an, auf den die Strahlen des XR-Rigs treffen.
        ///
        /// WARUM DAS NOETIG IST
        /// --------------------
        /// Ein <c>GraphicRaycaster</c> allein genuegt fuer Maus und
        /// Beruehrung. Die Interaktoren der XR Interaction Toolkit gehen
        /// einen anderen Weg: Ihr <c>XRUIInputModule</c> sucht auf dem Canvas
        /// nach einem <c>TrackedDeviceGraphicRaycaster</c> und findet ohne
        /// ihn <b>gar nichts</b>. Kein Treffer, kein Hover, kein Klick.
        ///
        /// Bis zum 10.11. fehlte er an jeder Tafel und an jedem Bedienfeld
        /// der Schau. Alle Knoepfe waren Attrappen, und das faellt nicht auf,
        /// solange man den Code liest statt die Brille aufzusetzen.
        ///
        /// WARUM UEBER REFLEXION
        /// ---------------------
        /// Weil dieses Paket die Toolkit nicht kennen soll. Eine Assembly,
        /// die sie referenziert, laesst sich ohne sie nicht mehr uebersetzen,
        /// und die Schau soll auch am Schreibtisch ohne XR laufen. Liegt die
        /// Toolkit bei, kommt der Raycaster dazu; liegt sie nicht bei,
        /// bleibt es beim gewoehnlichen.
        /// </summary>
        private static void XrStrahlenEmpfangen(GameObject go)
        {
            System.Type t = XriType(
                "UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster");
            if (t == null) return;
            Component strahlen = go.AddComponent(t);

            // VON HINTEN KEIN TREFFER
            // -----------------------
            // Der gewoehnliche GraphicRaycaster ignoriert Flaechen, die vom
            // Strahl weg zeigen. Der der Toolkit hat dieselbe Eigenschaft,
            // setzt sie aber standardmaessig auf false. Deshalb leuchteten
            // Knoepfe auf, wenn man von hinten auf die Tafel zeigte:
            // *"die panels hovern auch von hinten"*. Ueber Reflexion, aus
            // demselben Grund wie der Raycaster selbst.
            t.GetProperty("ignoreReversedGraphics")?.SetValue(strahlen, true);
        }

        /// <summary>
        /// Eine undurchsichtige Rueckseite hinter der Flaeche.
        ///
        /// Eine UI-Flaeche schneidet nicht weg: Von hinten sieht man sie
        /// spiegelverkehrt und durchscheinend. Befund aus der Brille vom
        /// 11.11.: *"die brauchen also eine undurchsichtige Rueckseite"*.
        /// Die Rueckwand ist ein Quad, das nur zur Rueckseite zeigt; von
        /// vorn ist es weggeschnitten und liegt ausserdem hinter der
        /// Flaeche. Die Masse sind Canvas-Einheiten, also Millimeter.
        /// </summary>
        private static void Rueckwand(Transform flaeche, Vector2 groesse)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Rueckwand";
            Object.Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(flaeche, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 3f);
            quad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            quad.transform.localScale = new Vector3(groesse.x, groesse.y, 1f);
            quad.GetComponent<MeshRenderer>().sharedMaterial =
                Kinematics.Visuals.VisualMaterial.Unlit(new Color(0.06f, 0.07f, 0.09f, 1f));
        }

        /// <summary>Ein Typ aus der XR Interaction Toolkit, oder null.</summary>
        internal static System.Type XriType(string voll)
        {
            System.Type t = System.Type.GetType(
                voll + ", Unity.XR.Interaction.Toolkit");
            if (t != null) return t;

            // Der Name der Assembly hat sich zwischen den Fassungen schon
            // geaendert; deshalb notfalls alle durchsehen statt aufzugeben.
            foreach (System.Reflection.Assembly a
                     in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                t = a.GetType(voll);
                if (t != null) return t;
            }
            return null;
        }

        /// <summary>

        /// <summary>
        /// Gibt jedem Netz unter <paramref name="wurzel"/> ein Material, das
        /// sich zeichnen laesst, und sagt, wie viele das nicht hatten.
        ///
        /// WOGEGEN DAS HILFT
        /// -----------------
        /// Gegen Rosa. Unity zeichnet ein Netz in Magenta, wenn sein
        /// Material fehlt oder dessen Shader in dieser Renderpipeline nicht
        /// existiert. Beides sieht im Editor gleich aus und hat dieselbe
        /// Folge: ein leuchtend rosa Klotz, wo ein Werkstueck stehen sollte.
        ///
        /// Befund: Bahnpunkte erschienen rosa. Der Grund stand im
        /// Prefab: <c>Target.prefab</c> verweist fuer seinen Marker auf ein
        /// Material mit der Kennung <c>313aa767...</c>, und dieses Material
        /// liegt in keinem der beiden Projekte. Ein fehlender Verweis bleibt
        /// als Null in der Liste stehen, und Unity nimmt dafuer seine
        /// Fehlfarbe.
        ///
        /// WARUM ZUR LAUFZEIT UND NICHT IM PREFAB
        /// --------------------------------------
        /// Weil das Prefab nicht uns gehoert: Es liegt in den Arbeitsordnern
        /// des Projekts und wird dort weiter gepflegt. Eine Reparatur in der
        /// Datei waere beim naechsten Speichern aus Unity vielleicht wieder
        /// weg, und sie wuerde nur dieses eine Prefab heilen. Dieser Aufruf
        /// heilt jedes, auch das aus einem anderen Projekt mitgebrachte --
        /// und wo nichts fehlt, tut er nichts.
        ///
        /// Der Ersatz ist bewusst sichtbar anders: Wer einen Zielpunkt in
        /// dieser Farbe sieht, weiss, dass dort ein Material fehlt.
        /// </summary>
        public static int HealMaterials(GameObject wurzel, Color ersatz)
        {
            if (wurzel == null) return 0;

            Material heil = null;
            int geheilt = 0;

            foreach (Renderer r in wurzel.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool geaendert = false;

                for (int i = 0; i < mats.Length; i++)
                {
                    if (!Fehlfarbe(mats[i])) continue;

                    if (heil == null)
                    {
                        heil = VisualMaterial.Unlit(ersatz);
                        if (heil == null) return geheilt;
                        heil.name = "Showcase Ersatzmaterial";
                    }

                    mats[i] = heil;
                    geaendert = true;
                    geheilt++;
                }

                if (geaendert) r.sharedMaterials = mats;
            }

            if (geheilt > 0)
                Debug.Log($"[Showcase] '{wurzel.name}': {geheilt} missing "
                          + "material(s) replaced. Without that Unity draws pink.");
            return geheilt;
        }

        /// <summary>
        /// Wuerde dieses Material rosa erscheinen?
        ///
        /// Zwei Faelle: Der Verweis ist leer, oder der Shader dahinter ist es.
        /// Den zweiten erkennt man am Namen, den Unity seinem Notshader gibt
        /// -- ein Material mit einem Built-in-Shader in einem URP-Projekt
        /// landet genau dort.
        /// </summary>
        private static bool Fehlfarbe(Material m)
            => m == null
               || m.shader == null
               || m.shader.name == "Hidden/InternalErrorShader";

        /// Eine rollbare Flaeche fuer laengeren Text, mit schmaler
        /// Bildlaufleiste rechts.
        ///
        /// NACH DEM VORBILD DER TCS-TAFELN
        /// -------------------------------
        /// Vorgabe: den Stil der TCS-Tafeln nachbilden, die Rollbalken
        /// fuer ihren Inhalt hatten. Dort traegt eine <c>ScrollRect</c> den
        /// Lehrtext, und der
        /// Rahmen drumherum kam aus MASTER und faellt weg.
        ///
        /// Nachgebaut ist deshalb nur das Innere: Kopf bleibt stehen, Inhalt
        /// rollt. Das ist das Verhalten, das den Unterschied macht, und es
        /// haengt an keinem fremden Prefab.
        ///
        /// <paramref name="inhalt"/> nimmt auf, was rollen soll. Es waechst
        /// nach unten; der Aufrufer setzt seine Hoehe nicht selbst.
        /// </summary>
        public static ScrollRect ScrollArea(Transform eltern, out RectTransform inhalt)
        {
            const float LeisteBreite = 18f;

            var go = new GameObject("Rollflaeche", typeof(RectTransform));
            go.transform.SetParent(eltern, false);
            var rolle = go.AddComponent<ScrollRect>();

            // Das Sichtfenster schneidet ab, was unten hinausragt. RectMask2D
            // statt Mask: Es braucht kein Stencil und damit keinen zweiten
            // Durchgang -- auf einer Brille zaehlt das.
            var fenster = new GameObject("Fenster", typeof(RectTransform));
            fenster.transform.SetParent(go.transform, false);
            fenster.AddComponent<RectMask2D>();
            var fensterRt = (RectTransform)fenster.transform;
            fensterRt.anchorMin = Vector2.zero;
            fensterRt.anchorMax = Vector2.one;
            fensterRt.offsetMin = Vector2.zero;
            fensterRt.offsetMax = new Vector2(-(LeisteBreite + 10f), 0f);

            var inhaltGo = new GameObject("Inhalt", typeof(RectTransform));
            inhaltGo.transform.SetParent(fenster.transform, false);
            inhalt = (RectTransform)inhaltGo.transform;
            inhalt.anchorMin = new Vector2(0f, 1f);
            inhalt.anchorMax = new Vector2(1f, 1f);
            inhalt.pivot = new Vector2(0.5f, 1f);
            inhalt.offsetMin = Vector2.zero;
            inhalt.offsetMax = Vector2.zero;
            // Layoutgruppe UND Groessenpasser, und beides zusammen.
            //
            // Der Passer allein genuegt nicht: Er fragt den Inhalt nach
            // seiner bevorzugten Hoehe, und ein leeres RectTransform ohne
            // Layoutgruppe antwortet null. Die Rolle waere dann immer genau
            // null hoch und der Text unsichtbar. Erst die Gruppe reicht die
            // Hoehe ihrer Kinder nach oben durch.
            var gruppe = inhaltGo.AddComponent<VerticalLayoutGroup>();
            gruppe.childControlWidth = true;
            gruppe.childControlHeight = true;
            gruppe.childForceExpandWidth = true;
            gruppe.childForceExpandHeight = false;
            gruppe.spacing = 12f;

            var passer = inhaltGo.AddComponent<ContentSizeFitter>();
            passer.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // --- die Leiste -------------------------------------------------
            var leiste = new GameObject("Leiste", typeof(RectTransform), typeof(Image));
            leiste.transform.SetParent(go.transform, false);
            leiste.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.07f);
            var leisteRt = (RectTransform)leiste.transform;
            leisteRt.anchorMin = new Vector2(1f, 0f);
            leisteRt.anchorMax = new Vector2(1f, 1f);
            leisteRt.pivot = new Vector2(1f, 0.5f);
            leisteRt.sizeDelta = new Vector2(LeisteBreite, 0f);
            leisteRt.anchoredPosition = Vector2.zero;

            var griff = new GameObject("Griff", typeof(RectTransform), typeof(Image));
            griff.transform.SetParent(leiste.transform, false);
            griff.GetComponent<Image>().color = Accent;

            var balken = leiste.AddComponent<Scrollbar>();
            balken.direction = Scrollbar.Direction.BottomToTop;
            balken.handleRect = (RectTransform)griff.transform;
            balken.targetGraphic = griff.GetComponent<Image>();
            Fill((RectTransform)griff.transform, 0f);

            rolle.content = inhalt;
            rolle.viewport = fensterRt;
            rolle.verticalScrollbar = balken;
            rolle.horizontal = false;
            rolle.vertical = true;
            rolle.movementType = ScrollRect.MovementType.Clamped;
            rolle.scrollSensitivity = 30f;
            rolle.verticalScrollbarVisibility =
                ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

            return rolle;
        }

        /// <summary>Eine Textzeile auf einer Flaeche, Groesse in Canvas-Einheiten.</summary>
        public static TextMeshProUGUI Text(Transform eltern, string inhalt, float groesse,
                                           Color farbe, TextAlignmentOptions ausrichtung
                                               = TextAlignmentOptions.TopLeft)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(eltern, false);

            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = inhalt;
            t.fontSize = groesse;
            t.color = farbe;
            t.alignment = ausrichtung;
            t.enableWordWrapping = true;
            t.richText = true;
            return t;
        }

        /// <summary>
        /// Ein Knopf auf einer Flaeche.
        ///
        /// Bewusst uGUI und kein eigener Mechanismus: Das XR-Rig bringt seine
        /// Strahlen mit, die auf einen <c>GraphicRaycaster</c> treffen, und
        /// den legt <see cref="Surface"/> ohnehin an. Damit funktioniert
        /// derselbe Knopf in der Brille und am Schreibtisch, ohne dass hier
        /// irgendetwas von XR wissen muss.
        /// </summary>
        public static Button MakeButton(Transform eltern, string beschriftung,
                                   UnityEngine.Events.UnityAction bei)
        {
            var go = new GameObject($"Knopf {beschriftung}", typeof(RectTransform),
                                    typeof(Image), typeof(Button));
            go.transform.SetParent(eltern, false);

            var bild = go.GetComponent<Image>();
            bild.color = new Color(0.17f, 0.22f, 0.30f, 0.95f);

            var knopf = go.GetComponent<Button>();
            ColorBlock farben = knopf.colors;
            farben.normalColor = Color.white;
            farben.highlightedColor = new Color(1.35f, 1.35f, 1.35f, 1f);
            farben.pressedColor = new Color(0.7f, 0.85f, 1f, 1f);
            farben.selectedColor = Color.white;
            // Traege Uebergaenge wirken in VR wie Verzoegerung, weil der Kopf
            // sich weiterbewegt, waehrend die Farbe noch nachzieht.
            farben.fadeDuration = 0.05f;
            knopf.colors = farben;
            // Null ist erlaubt: Wer die Beschriftung des Knopfes im
            // Zuhoerer selbst aendern will, braucht den Knopf, bevor er den
            // Zuhoerer hat, und haengt ihn danach an.
            if (bei != null) knopf.onClick.AddListener(bei);

            var text = Text(go.transform, beschriftung, FontBody, TextColor,
                            TextAlignmentOptions.Center);
            Fill((RectTransform)text.transform, 12f);
            text.enableAutoSizing = true;
            text.fontSizeMin = 26f;
            text.fontSizeMax = FontBody;

            return knopf;
        }

        /// <summary>
        /// Schreibt eine neue Beschriftung auf einen Knopf.
        ///
        /// Fuer Knoepfe, die zwei Zustaende haben: Ein Knopf, der anhaelt und
        /// weiterfahren laesst, muss sagen, was der naechste Druck tut, und
        /// nicht, was der letzte getan hat.
        /// </summary>
        public static void SetButtonLabel(Button knopf, string beschriftung)
        {
            if (knopf == null) return;
            var text = knopf.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) text.text = beschriftung;
        }

        /// <summary>
        /// Faerbt einen Knopf hell, solange sein Zustand "an" ist.
        ///
        /// Befund vom 13.11.: Ein Umschalter wie "Loop" muss auch aus zwei
        /// Metern zeigen, ob er an ist. Die Beschriftung allein liest man
        /// von dort nicht.
        /// </summary>
        public static void SetButtonLit(Button knopf, bool an)
        {
            if (knopf == null) return;
            var bild = knopf.GetComponent<Image>();
            if (bild != null)
                bild.color = an ? new Color(0.16f, 0.50f, 0.74f, 1f)
                                : new Color(0.17f, 0.22f, 0.30f, 0.95f);
        }

        /// <summary>Streckt ein RectTransform ueber seine Eltern, mit Rand.</summary>
        public static RectTransform Fill(RectTransform rt, float rand)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(rand, rand);
            rt.offsetMax = new Vector2(-rand, -rand);
            return rt;
        }

        /// <summary>Setzt ein RectTransform auf feste Groesse an eine Ecke oben links.</summary>
        public static RectTransform Set(RectTransform rt, float x, float y,
                                           float breite, float hoehe)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(breite, hoehe);
            return rt;
        }
    }
}
