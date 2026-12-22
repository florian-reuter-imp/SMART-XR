using System.Collections.Generic;
using SmartXR.Kinematics.Visuals;
using TMPro;
using UnityEngine;

namespace SmartXR.Kinematics.Labels
{
    /// <summary>
    /// Zeichnet Koordinatensysteme als drei farbige Achsen mit Beschriftung.
    /// Rot ist X, gruen ist Y, blau ist Z -- die Festlegung, die Unity, ROS
    /// und jedes Lehrbuch teilen.
    ///
    /// Jedes Koordinatensystem hat einen Schluessel. Derselbe Schluessel im
    /// naechsten Bild bewegt dasselbe Kreuz, statt ein zweites anzulegen.
    ///
    /// WARUM IN EINER EIGENEN ASSEMBLY
    /// -------------------------------
    /// Wegen der Beschriftung. Sie braucht TextMeshPro, und das Paket wirbt
    /// damit, dass der rechnende Teil reines C# ohne Fremdpakete ist. Wer
    /// nur rechnet, soll keine Schriftbibliothek mitziehen; wer Kreuze mit
    /// Namen zeichnet, verweist zusaetzlich auf
    /// <c>SmartXR.Kinematics.Labels</c>.
    ///
    /// Die Assembly haengt deshalb an <c>defineConstraints: ["SMARTXR_TMP"]</c>
    /// und verschwindet, wenn im Projekt weder <c>com.unity.ugui</c> noch
    /// <c>com.unity.textmeshpro</c> liegt -- dieselbe Bauweise wie bei
    /// unseren optionalen Anbauten. In der Praxis ist eines von beiden
    /// immer da; die Gatterung ist dafuer, dass das Paket es nicht
    /// voraussetzen muss.
    ///
    /// WAS BEIM VERSCHIEBEN KORRIGIERT WURDE
    /// -------------------------------------
    /// 1. <c>Shader.Find("Universal Render Pipeline/Unlit")</c> stand hart
    ///    im Code -- in einem Built-in- oder HDRP-Projekt waren alle Achsen
    ///    magenta. Jetzt ueber <see cref="VisualMaterial"/>.
    /// 2. <c>CreateVisual</c> legte das Beschriftungsobjekt mit
    ///    <c>new GameObject(...).AddComponent&lt;TextMeshPro&gt;()</c> an --
    ///    <b>ohne Eltern</b>. Es landete in der Szenenwurzel und blieb dort
    ///    liegen, auch nach <c>ClearAll</c>.
    /// 3. Je Achse entstand ein eigenes Material, und <c>ClearAll</c>
    ///    zerstoerte nur die GameObjects. Jetzt ein gemeinsames Material:
    ///    Die Farbe kommt bei einem <see cref="LineRenderer"/> aus dem
    ///    Verlauf, nicht aus dem Material.
    /// 4. <see cref="Camera.main"/> wurde je Bild und je Kreuz gesucht. Das
    ///    ist eine Suche ueber alle Kameras der Szene; bei sieben Kreuzen
    ///    siebenmal pro Bild.
    /// </summary>
    public class FrameDrawer : MonoBehaviour
    {
        [SerializeField] private float defaultAxisLength = 0.15f;
        [SerializeField] private float defaultLineWidth = 0.003f;

        [Tooltip("Schriftgroesse der Beschriftung in Welteinheiten.")]
        [SerializeField] private float labelSize = 2.2f;

        /// <summary>
        /// Achsen und Beschriftungen immer obenauf zeichnen, auch durch den
        /// Roboter hindurch. Ein Gelenkrahmen sitzt im Gelenk, also im Netz;
        /// ohne das sieht man ihn nicht. Vor dem ersten DrawFrame zu setzen.
        /// </summary>
        [Tooltip("Achsen und Beschriftungen immer obenauf, auch durch den Roboter hindurch.")]
        public bool AlwaysOnTop = true;

        /// <summary>
        /// Laenge der Achsen in Metern, wenn <c>DrawFrame</c> keine angibt.
        ///
        /// Wirkt sofort: Die Laenge wird bei jedem Zeichnen neu gerechnet.
        /// </summary>
        public float AxisLength
        {
            get => defaultAxisLength;
            set => defaultAxisLength = value;
        }

        /// <summary>
        /// Dicke der Achsenlinien in Metern.
        ///
        /// <b>Vor dem ersten <c>DrawFrame</c> setzen.</b> Die Linien
        /// entstehen beim ersten Zeichnen eines Schluessels und behalten ihre
        /// Dicke; ein spaeterer Wert gilt nur fuer Kreuze, die danach noch
        /// dazukommen.
        ///
        /// Die Vorgabe von 3 mm ist fuer einen Blick auf den Bildschirm
        /// gedacht. Zwei Meter entfernt in einer Brille ist sie ein Haar --
        /// dieselbe Erfahrung wie beim <c>VectorDrawer</c> in 0.6.1.
        /// </summary>
        public float LineWidth
        {
            get => defaultLineWidth;
            set => defaultLineWidth = value;
        }

        /// <summary>
        /// Schriftgroesse der Beschriftung in Welteinheiten.
        ///
        /// Ebenfalls vor dem ersten <c>DrawFrame</c> zu setzen: Die
        /// Beschriftung entsteht mit ihrem Schluessel.
        /// </summary>
        public float LabelSize
        {
            get => labelSize;
            set => labelSize = value;
        }

        private sealed class FrameVisual
        {
            public LineRenderer X, Y, Z;
            public TextMeshPro Label;
        }

        private readonly Dictionary<string, FrameVisual> visuals =
            new Dictionary<string, FrameVisual>();

        private readonly Dictionary<(Color, bool), Material> materials =
            new Dictionary<(Color, bool), Material>();
        private Camera cachedCamera;

        /// <summary>
        /// Zeichnet oder bewegt das Koordinatensystem mit diesem Schluessel.
        /// </summary>
        /// <param name="pose">Lage in Weltkoordinaten.</param>
        /// <param name="axisLength">Achsenlaenge in Metern; 0 oder negativ nimmt die Vorgabe.</param>
        /// <param name="alpha">Deckkraft -- damit sich ein hervorgehobenes Kreuz von den uebrigen abhebt.</param>
        /// <param name="pastel">Aufgehellte Farben, etwa fuer ein Vergleichskreuz.</param>
        /// <param name="indexLabel">Beschriftung, oder leer fuer keine.</param>
        /// <param name="dashed">Gestrichelte Achsen, etwa um zwei Beschreibungen desselben Arms zu trennen.</param>
        /// <param name="labelColor">Farbe der Beschriftung; Standard (Alpha 0) heisst weiss.</param>
        public void DrawFrame(string key, Matrix4x4 pose, float axisLength = -1f,
                              float alpha = 1f, bool pastel = false, string indexLabel = "",
                              bool dashed = false, Color labelColor = default)
        {
            if (!visuals.TryGetValue(key, out FrameVisual fv))
            {
                fv = CreateVisual(key);
                visuals[key] = fv;
            }

            float len = axisLength > 0f ? axisLength : defaultAxisLength;

            Vector3 p = pose.GetColumn(3);
            Vector3 x = ((Vector3)pose.GetColumn(0)).normalized;
            Vector3 y = ((Vector3)pose.GetColumn(1)).normalized;
            Vector3 z = ((Vector3)pose.GetColumn(2)).normalized;

            SetAxis(fv.X, p, p + x * len, WithStyle(Color.red, alpha, pastel), dashed);
            SetAxis(fv.Y, p, p + y * len, WithStyle(Color.green, alpha, pastel), dashed);
            SetAxis(fv.Z, p, p + z * len, WithStyle(Color.blue, alpha, pastel), dashed);

            UpdateLabel(fv, key, indexLabel, p, x + y + z, len,
                        labelColor.a > 0f ? labelColor : Color.white);
        }

        /// <summary>
        /// Zeichnet eine Unity-Pose als <b>realen</b>, rechtshaendigen
        /// Rahmen: rot x, gruen y, blau z wie im URDF, in RViz und im
        /// Lehrbuch (<see cref="RealFrame.TriadInUnity"/>).
        ///
        /// WARUM DAS DER NORMALWEG IST
        /// ---------------------------
        /// Entscheidung vom 24.11.: *"die rahmen von stand 13 nehmen wir
        /// dann ueberall"*. Vorher zeichnete jeder Stand mit
        /// <c>Matrix4x4.TRS</c>, also Unitys linkshaendige Achsen, und Stand
        /// 13 als einziger die realen. Zwei Bilder fuer dieselbe Pose. Jetzt
        /// geht jeder Stand ueber diese eine Stelle.
        /// </summary>
        public void DrawPose(string key, Pose unityPose, float axisLength = -1f,
                             float alpha = 1f, bool pastel = false, string indexLabel = "",
                             bool dashed = false, Color labelColor = default)
            => DrawFrame(key, RealFrame.TriadInUnity(unityPose), axisLength, alpha,
                         pastel, indexLabel, dashed, labelColor);

        public void HideFrame(string key)
        {
            if (!visuals.TryGetValue(key, out FrameVisual fv)) return;
            Hide(fv);
        }

        public void HideAll()
        {
            foreach (KeyValuePair<string, FrameVisual> pair in visuals)
                Hide(pair.Value);
        }

        /// <summary>Loescht alle Kreuze und gibt ihren Speicher frei.</summary>
        public void ClearAll()
        {
            foreach (KeyValuePair<string, FrameVisual> pair in visuals)
            {
                FrameVisual fv = pair.Value;
                if (fv.X != null) Destroy(fv.X.gameObject);
                if (fv.Y != null) Destroy(fv.Y.gameObject);
                if (fv.Z != null) Destroy(fv.Z.gameObject);
                if (fv.Label != null) Destroy(fv.Label.gameObject);
            }

            visuals.Clear();
        }

        private void OnDestroy()
        {
            foreach (Material m in materials.Values)
                if (m != null) Destroy(m);
            materials.Clear();
        }

        private static void Hide(FrameVisual fv)
        {
            if (fv.X != null) fv.X.enabled = false;
            if (fv.Y != null) fv.Y.enabled = false;
            if (fv.Z != null) fv.Z.enabled = false;
            if (fv.Label != null) fv.Label.gameObject.SetActive(false);
        }

        /// <summary>
        /// Stellt die Beschriftung zur Kamera. Sie steht leicht ausserhalb
        /// des Kreuzes, in der Richtung, in die alle drei Achsen gemeinsam
        /// zeigen -- so verdeckt sie keine davon.
        /// </summary>
        private void UpdateLabel(FrameVisual fv, string key, string text,
                                 Vector3 origin, Vector3 away, float len, Color farbe)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (fv.Label != null) fv.Label.gameObject.SetActive(false);
                return;
            }

            if (fv.Label == null) fv.Label = CreateLabel(key);

            fv.Label.gameObject.SetActive(true);
            fv.Label.text = text;
            fv.Label.color = farbe;
            fv.Label.color = farbe;
            fv.Label.transform.position = origin + away.normalized * (len * 0.55f);

            Camera cam = GetCamera();
            if (cam != null)
            {
                fv.Label.transform.rotation = Quaternion.LookRotation(
                    fv.Label.transform.position - cam.transform.position);
            }
        }

        /// <summary>
        /// Die Kamera, gemerkt. <see cref="Camera.main"/> sucht jedes Mal
        /// ueber alle Kameras der Szene; bei sieben Kreuzen je Bild siebenmal.
        /// Verschwindet die Kamera -- etwa beim Szenenwechsel --, wird erneut
        /// gesucht.
        /// </summary>
        private Camera GetCamera()
        {
            if (cachedCamera == null) cachedCamera = Camera.main;
            return cachedCamera;
        }

        private FrameVisual CreateVisual(string key) => new FrameVisual
        {
            X = CreateLine(key + "_X"),
            Y = CreateLine(key + "_Y"),
            Z = CreateLine(key + "_Z")

            // Die Beschriftung entsteht erst, wenn eine verlangt wird.
            // Vorher stand hier ein GameObject ohne Eltern, das in der
            // Szenenwurzel liegen blieb.
        };

        private TextMeshPro CreateLabel(string key)
        {
            var go = new GameObject(key + "_Beschriftung");
            go.transform.SetParent(transform, false);

            TextMeshPro label = go.AddComponent<TextMeshPro>();
            label.fontSize = labelSize;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;

            // Obenauf: TextMeshPro bringt dafuer einen eigenen Shader mit.
            // Fehlt er (nicht importiert oder nicht mitgebaut), bleibt die
            // Beschriftung gewoehnlich, und das Log sagt es.
            // Ueber VisualMaterial.TextOverlay, damit die Beschriftung der
            // globalen Einstellung "Rahmen im Vordergrund" folgt wie die Achsen.
            if (AlwaysOnTop && label.fontSharedMaterial != null)
            {
                Material oben = VisualMaterial.TextOverlay(label.fontSharedMaterial);
                if (oben != null) label.fontSharedMaterial = oben;
            }
            return label;
        }

        private LineRenderer CreateLine(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);

            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = MaterialFor(Color.white, false);
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = defaultLineWidth;
            lr.endWidth = defaultLineWidth;
            lr.numCapVertices = 4;
            return lr;
        }

        /// <summary>
        /// Ein Material je Farbe, zur Laufzeit erzeugt und wiederverwendet.
        ///
        /// WARUM NICHT EIN WEISSES MATERIAL UND VERTEXFARBEN
        /// -------------------------------------------------
        /// So war es bis zum 11.11., und in der Brille waren alle Dreibeine
        /// weiss: *"die Dreibeine die ich sehe sind komplett weiss"*.
        /// <c>startColor</c> und <c>endColor</c> eines LineRenderers sind
        /// Vertexfarben, und <c>Universal Render Pipeline/Unlit</c> liest
        /// keine Vertexfarben. Die Farbe wurde also gesetzt und kam nie an.
        /// Jetzt traegt jede Achse ein Material in ihrer Farbe, und das
        /// gilt in jeder Pipeline. Es sind hoechstens ein Dutzend: drei
        /// Farben, blass oder voll, deckend oder durchscheinend.
        /// </summary>
        private Material MaterialFor(Color color, bool dashed)
        {
            if (materials.TryGetValue((color, dashed), out Material m) && m != null) return m;

            if (AlwaysOnTop)
                m = VisualMaterial.Overlay(color, dashed ? VisualMaterial.DashTexture() : null);
            else
                m = color.a < 0.999f ? VisualMaterial.Translucent(color)
                                     : VisualMaterial.Unlit(color);
            if (m == null)
            {
                Debug.LogWarning(
                    $"[{nameof(FrameDrawer)}] Kein Shader gefunden. Dann fehlt im "
                    + "Projekt mehr als dieses Modul.", this);
            }
            materials[(color, dashed)] = m;
            return m;
        }

        private void SetAxis(LineRenderer lr, Vector3 start, Vector3 end, Color color, bool dashed)
        {
            lr.enabled = true;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);

            // Die Farbe traegt das Material. Vertexfarben bleiben weiss, denn
            // der Overlay-Shader multipliziert beide, und Rot mal Rot ist
            // dunkelrot.
            lr.startColor = Color.white;
            lr.endColor = Color.white;
            lr.sharedMaterial = MaterialFor(color, dashed);

            // Striche: die Zwei-Pixel-Textur je 2 cm einmal gekachelt.
            lr.textureMode = dashed ? LineTextureMode.Tile : LineTextureMode.Stretch;
            if (dashed) lr.textureScale = new Vector2(50f, 1f);
        }

        /// <summary>
        /// Farbe mit Deckkraft, auf Wunsch aufgehellt. Das Aufhellen ist
        /// dafuer da, zwei Kreuze am selben Ort unterscheidbar zu machen --
        /// etwa das DH-Kreuz gegen das URDF-Kreuz.
        /// </summary>
        private static Color WithStyle(Color baseColor, float alpha, bool pastel)
        {
            if (pastel) baseColor = Color.Lerp(baseColor, Color.white, 0.55f);
            baseColor.a = alpha;
            return baseColor;
        }
    }
}
