using UnityEngine;

namespace SmartXR.Kinematics.Visuals
{
    /// <summary>
    /// Besorgt Materialien fuer Darstellungen, ohne eine Renderpipeline
    /// vorauszusetzen.
    ///
    /// WARUM NICHT EINFACH EIN MATERIAL MITLIEFERN
    /// -------------------------------------------
    /// Ein Material verweist auf einen Shader, und der kommt je nach
    /// Pipeline aus einem anderen Paket. Ein mitgeliefertes URP-Material
    /// macht das Modul von URP abhaengig -- im Built-in-Projekt des
    /// Empfaengers waere die Darstellung magenta, und er wuesste nicht
    /// warum. Deshalb wird der Shader zur Laufzeit gesucht.
    ///
    /// WARUM HIER UND NICHT IM MODUL
    /// -----------------------------
    /// Diese Klasse lag zuerst im Modul Steifigkeit. Beim zweiten Modul --
    /// Jacobi und Singularitaeten -- brauchte sie das zweite genauso, und
    /// ein Modul, das von einem anderen Modul abhaengt, waere zwei
    /// unabhaengige Features aneinandergekettet.
    ///
    /// Ins Kinematikpaket, aber in eine <b>eigene Assembly</b>: Der
    /// rechnende Teil (SmartXR.Kinematics) bleibt damit frei von
    /// Darstellung, also Stufe 0 im Sinne von docs/Modul-Vertraeglichkeit.md.
    /// Wer nur rechnet, zieht keine Shader-Suche mit; wer zeichnet, verweist
    /// zusaetzlich auf SmartXR.Kinematics.Visuals.
    ///
    /// WARUM SIE NICHT MEHR EllipsoidMaterial HEISST
    /// ---------------------------------------------
    /// Weil sie das nie war. Sie besorgt ein Material, und dass die ersten
    /// beiden Nutzer Ellipsoide zeichneten, war Zufall. Mit der
    /// Arbeitsraumhuelle kam ein dritter Nutzer ohne Ellipsoid, mit
    /// <see cref="VectorDrawer"/> ein vierter, der ein <b>deckendes</b>
    /// Material braucht -- und <c>EllipsoidMaterial.Unlit()</c> fuer eine
    /// Pfeilspitze haette man auf Dauer jedem erklaeren muessen.
    /// </summary>
    public static class VisualMaterial
    {
        /// <summary>
        /// Shader in der Reihenfolge, in der gesucht wird. Die ersten drei
        /// decken die drei Pipelines ab, der letzte ist der Notnagel: Er ist
        /// in jedem Projekt vorhanden, kann aber nicht durchscheinen.
        /// </summary>
        public static readonly string[] Kandidaten =
        {
            "Universal Render Pipeline/Unlit",
            "HDRP/Unlit",
            "Legacy Shaders/Transparent/Diffuse",
            "Unlit/Color"
        };

        /// <summary>
        /// Der erste Shader der Liste, der im Projekt vorhanden ist, oder
        /// null. Oeffentlich, damit ein Aufrufer selbst entscheiden kann,
        /// was er mit dem Shader tut.
        /// </summary>
        public static Shader FindShader()
        {
            foreach (string name in Kandidaten)
            {
                Shader s = Shader.Find(name);
                if (s != null) return s;
            }
            Warnen(string.Join(", ", Kandidaten));
            return null;
        }

        /// <summary>Name des Obenauf-Shaders, siehe <see cref="Overlay"/>.</summary>
        public const string OverlayShaderName = "SmartXR/Overlay";

        /// <summary>
        /// Der Obenauf-Shader von TextMeshPro fuer Beschriftungen, die nicht
        /// im Roboter verschwinden sollen.
        /// </summary>
        public const string TextOverlayShaderName = "TextMeshPro/Distance Field Overlay";

        /// <summary>
        /// Sucht einen Shader ueber seinen Namen und meldet einmal je Name,
        /// wenn es ihn nicht gibt.
        ///
        /// WARUM NICHT EINFACH Shader.Find
        /// -------------------------------
        /// Befund aus dem Windows-Player am 23.11.: Dreibeine wieder im
        /// Roboter versteckt, der Griff am SO-101 rosa. Im Editor war alles
        /// richtig. <c>Shader.Find</c> findet im Editor jeden Shader des
        /// Projekts, im Player aber nur die, die mitgebaut wurden: von einem
        /// Material der Szenen benutzt, in einem Resources-Ordner oder in
        /// den Always Included Shaders. Ein Shader, den nur Code mit Namen
        /// sucht, faellt beim Bauen heraus, und <c>Shader.Find</c> liefert
        /// still null. Diese Meldung macht das Fehlen im Player-Log sichtbar.
        ///
        /// Mitgebaut wird bei uns so: <c>Overlay.shader</c> liegt im
        /// Resources-Ordner dieser Assembly, die Shader aus anderen Paketen
        /// (URP, TextMeshPro) haelt das Projekt ueber Materialien in einem
        /// Resources-Ordner fest (Assets/Settings/Resources, angelegt von
        /// SmartXrRuntimeShaders im Editor).
        /// </summary>
        public static Shader FindNamed(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Shader s = Shader.Find(name);
            if (s == null) Warnen(name);
            return s;
        }

        private static readonly System.Collections.Generic.HashSet<string> gemeldet =
            new System.Collections.Generic.HashSet<string>();

        private static void Warnen(string name)
        {
            if (!gemeldet.Add(name)) return;
            Debug.LogWarning($"[VisualMaterial] Shader not in this build: {name}. Code finds it "
                             + "by name only; reference it from a material in a Resources folder "
                             + "so that the build keeps it.");
        }

        /// <summary>
        /// Durchscheinendes Material -- fuer Koerper, die etwas umhuellen:
        /// Ellipsoide um den Werkzeugpunkt, die Arbeitsraumhuelle um den
        /// Roboter. Ein undeckendes Material verdeckt dort genau das, worum
        /// es geht.
        ///
        /// Gibt null zurueck, wenn kein Shader gefunden wurde -- dann fehlt
        /// im Projekt mehr als dieses Modul.
        /// </summary>
        /// <param name="color">Farbe samt Deckkraft im Alphakanal.</param>
        /// <summary>
        /// Ein Material, das immer obenauf zeichnet: ZTest Always, kein
        /// Tiefenschreiben, durchscheinend. Fuer Dreibeine, Hilfslinien und
        /// Beschriftungen, die sonst im Netz des Roboters verschwinden.
        /// Befund aus der Brille am 12.11.: *"ui Elemente in vorderes layer"*.
        ///
        /// Der Shader liegt als <c>Resources/Overlay.shader</c> neben dieser
        /// Datei und nimmt Vertexfarben mit; <paramref name="textur"/> erlaubt
        /// gestrichelte Linien ueber eine gekachelte Textur. Fehlt der
        /// Shader, gibt es das gewoehnliche durchscheinende Material, damit
        /// nichts unsichtbar wird.
        ///
        /// Im Resources-Ordner, weil ihn sonst kein Material benutzt: Bis zum
        /// 23.11. lag er neben dieser Datei, fiel beim Bauen heraus, und im
        /// Player lagen alle Dreibeine wieder im Roboter (siehe
        /// <see cref="FindNamed"/>).
        /// </summary>
        public static Material Overlay(Color color, Texture textur = null)
        {
            Shader shader = FindNamed(OverlayShaderName);
            if (shader == null) return Translucent(color);

            var m = new Material(shader) { name = "Obenauf (zur Laufzeit erzeugt)" };
            m.SetColor("_BaseColor", color);
            if (textur != null) m.mainTexture = textur;
            TiefeSetzen(m);
            obenauf.Add(m);
            return m;
        }

        // --- Rahmen im Vordergrund, eine Einstellung fuer alle ---------------

        /// <summary>
        /// Ob Rahmen, Dreibeine und ihre Beschriftungen vor allem anderen
        /// gezeichnet werden (true, Vorgabe) oder wie gewoehnliche Koerper vom
        /// Roboter verdeckt werden koennen (false).
        ///
        /// WARUM EINE EINSTELLUNG UND NICHT JE ZEICHNER EINE
        /// -------------------------------------------------
        /// Vorgabe aus der Brille: eine globale Einstellung "Rahmen im
        /// Vordergrund", Vorgabe an. Obenauf sieht man ein Dreibein auch im
        /// Gelenk, also im Netz des Roboters; dafuer verliert man das Gefuehl,
        /// wo es im Raum liegt, weil nichts es verdeckt. Beides ist zum
        /// Vergleichen da, und zwar an jedem Stand gleich, deshalb ein Schalter.
        ///
        /// Umgeschaltet wird am Material und nicht am Zeichner: Alle Materialien
        /// aus <see cref="Overlay"/> und <see cref="TextOverlay"/> merkt sich
        /// diese Klasse, und der Schalter stellt sie um, auch die schon
        /// gezeichneten. Ein Zeichner muss davon nichts wissen.
        /// </summary>
        public static bool FramesInFront { get; private set; } = true;

        /// <summary>
        /// Zu Beginn jeder Sitzung zurueck auf die Vorgabe. Ohne Domain-Reload
        /// blieben sonst Wahl, Zuhoerer und Materialien aus dem letzten
        /// Play-Lauf stehen.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Zuruecksetzen()
        {
            FramesInFront = true;
            FramesInFrontChanged = null;
            obenauf.Clear();
            textObenauf.Clear();
        }

        /// <summary>Gerufen, wenn <see cref="FramesInFront"/> sich aendert, mit dem neuen Wert.</summary>
        public static event System.Action<bool> FramesInFrontChanged;

        /// <summary>Stellt <see cref="FramesInFront"/> um, fuer alle Materialien, die es schon gibt.</summary>
        public static void SetFramesInFront(bool vorn)
        {
            if (FramesInFront == vorn) return;
            FramesInFront = vorn;

            obenauf.RemoveAll(m => m == null);
            foreach (Material m in obenauf) TiefeSetzen(m);

            textObenauf.RemoveAll(e => e.Material == null);
            foreach (TextEintrag e in textObenauf) TextSetzen(e);

            FramesInFrontChanged?.Invoke(vorn);
        }

        /// <summary>
        /// Eine Kopie des Schriftmaterials <paramref name="basis"/>, die
        /// <see cref="FramesInFront"/> folgt: im Vordergrund mit dem
        /// Obenauf-Shader von TextMeshPro, sonst mit dem Shader von
        /// <paramref name="basis"/>. Null, wenn <paramref name="basis"/> null ist.
        /// </summary>
        public static Material TextOverlay(Material basis)
        {
            if (basis == null) return null;
            var e = new TextEintrag
            {
                Material = new Material(basis),
                Gewoehnlich = basis.shader,
                Oben = FindNamed(TextOverlayShaderName),
            };
            TextSetzen(e);
            textObenauf.Add(e);
            return e.Material;
        }

        /// <summary>
        /// Die Werte von _ZTest im Obenauf-Shader: 8 heisst Always, 4
        /// LessEqual (<c>UnityEngine.Rendering.CompareFunction</c>).
        /// </summary>
        public const float ZTestAlways = 8f, ZTestLessEqual = 4f;

        private static void TiefeSetzen(Material m)
        {
            if (m != null && m.HasProperty("_ZTest"))
                m.SetFloat("_ZTest", FramesInFront ? ZTestAlways : ZTestLessEqual);
        }

        private static void TextSetzen(TextEintrag e)
        {
            Shader s = FramesInFront && e.Oben != null ? e.Oben : e.Gewoehnlich;
            if (s != null && e.Material.shader != s) e.Material.shader = s;
        }

        private sealed class TextEintrag
        {
            public Material Material;
            public Shader Gewoehnlich;
            public Shader Oben;
        }

        // Zerstoerte Materialien fallen beim naechsten Umschalten heraus. Es
        // sind wenige: ein Material je Farbe und Zeichner, eines je Beschriftung.
        private static readonly System.Collections.Generic.List<Material> obenauf =
            new System.Collections.Generic.List<Material>();

        private static readonly System.Collections.Generic.List<TextEintrag> textObenauf =
            new System.Collections.Generic.List<TextEintrag>();

        /// <summary>
        /// Eine zwei Pixel breite Textur, halb deckend, halb durchsichtig.
        /// Auf einer Linie gekachelt ergibt das Striche.
        /// </summary>
        public static Texture2D DashTexture()
        {
            if (dashTexture != null) return dashTexture;
            dashTexture = new Texture2D(2, 1, TextureFormat.RGBA32, false)
            {
                name = "Strich (zur Laufzeit erzeugt)",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Point,
            };
            dashTexture.SetPixels(new[] { Color.white, new Color(1f, 1f, 1f, 0f) });
            dashTexture.Apply();
            return dashTexture;
        }

        private static Texture2D dashTexture;

        public static Material Translucent(Color color)
        {
            Shader shader = FindShader();
            if (shader == null) return null;

            var m = new Material(shader) { name = "Durchscheinend (zur Laufzeit erzeugt)" };
            Tint(m, color);
            MakeTransparent(m);
            return m;
        }

        /// <summary>
        /// Deckendes Material -- fuer Linien, Pfeilspitzen und
        /// Koordinatenkreuze. Was eine Richtung zeigt, soll kraeftig sein;
        /// ein durchscheinender Pfeil verschwindet vor hellem Hintergrund.
        ///
        /// WOFUER ES GEBRAUCHT WURDE
        /// -------------------------
        /// <see cref="VectorDrawer"/> und <see cref="FrameDrawer"/> riefen
        /// vorher beide <c>Shader.Find("Universal Render Pipeline/Unlit")</c>
        /// direkt auf. In einem Built-in- oder HDRP-Projekt war das Ergebnis
        /// null, das Material magenta -- und das Modul haette seine Zusage
        /// „jede Renderpipeline" gebrochen, ohne dass es auffiel.
        /// </summary>
        public static Material Unlit(Color color)
        {
            Shader shader = FindShader();
            if (shader == null) return null;

            var m = new Material(shader) { name = "Deckend (zur Laufzeit erzeugt)" };
            Tint(m, color);
            return m;
        }

        /// <summary>
        /// Setzt die Farbe. Die Pipelines benutzen verschiedene Namen fuer
        /// dieselbe Eigenschaft, deshalb beide versuchen; <c>_Color</c> ist
        /// der Built-in-Name, <c>_BaseColor</c> der von URP und HDRP.
        /// </summary>
        public static void Tint(Material m, Color color)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        }

        /// <summary>
        /// Schaltet das Material auf Durchscheinen um.
        ///
        /// Bei URP und HDRP genuegt es nicht, ein Alpha kleiner eins zu
        /// setzen: Der Shader entscheidet ueber <c>_Surface</c> und die
        /// Blendfaktoren, ob der Alphakanal ueberhaupt beachtet wird. Fehlen
        /// die Eigenschaften -- etwa beim Notnagel <c>Unlit/Color</c> --
        /// bleibt das Material undurchsichtig, und das ist hinnehmbar.
        /// </summary>
        public static void MakeTransparent(Material m)
        {
            if (m == null) return;

            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);   // 1 = Transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);       // 0 = Alpha
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);         // 0 = beide Seiten
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);

            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
}
