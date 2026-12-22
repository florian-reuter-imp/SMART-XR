using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.ForwardKinematics
{
    /// <summary>
    /// Zeigt an jedem Gelenk seinen Wert: als Zahl und als Kreisbogen.
    ///
    /// DER LEHRINHALT
    /// --------------
    /// Dass die Vorwaertstransformation genau diese Zahlen als Eingabe hat.
    /// Auf einer Folie steht q = (q1 … q6); in der Szene steht jede Zahl
    /// dort, wo sie herkommt, und bewegt sich mit. Wer dann ein Gelenk
    /// dreht, sieht zugleich die Zahl steigen und das Koordinatensystem
    /// wandern -- das ist der Zusammenhang, den dieses Modul lehrt.
    ///
    /// WAS SICH GEGENUEBER DEM VORGAENGER GEAENDERT HAT
    /// ------------------------------------------------
    /// Der Vorgaenger <c>RobotAxisUIManager</c> suchte die Gelenke ueber
    /// <c>realvirtual.Drive</c> und las die Drehachse aus
    /// <c>DIRECTION.RotationX/Y/Z</c>. Dafuer brauchte er das Fremdpaket --
    /// und an einem Roboter mit Articulation Bodies aus dem URDF-Import,
    /// also am gesamten Rest der Bibliothek, fand er gar nichts.
    ///
    /// Beides steht aber in der Kette: welche Gelenke es gibt und um welche
    /// Achse jedes dreht (<c>ChainJoint.Axis</c>). Diese Fassung ist deshalb
    /// nicht nur frei von realvirtual, sie funktioniert auch an mehr
    /// Robotern.
    ///
    /// Und der Wert kommt jetzt aus <see cref="ForwardKinematicsField"/>,
    /// nicht aus <c>localEulerAngles</c> auf einer im Inspektor gewaehlten
    /// Achse. Das ist der Unterschied zwischen „der Gelenkwert" und „wie
    /// Unity die Drehung dieses Transforms gerade zerlegt" -- und bei
    /// Winkeln jenseits von 90 Grad zerlegt Unity sie nicht so, wie man
    /// erwartet.
    ///
    /// NICHTS MITZULIEFERN
    /// -------------------
    /// Die Anzeigen baut sich das Bauteil selbst, samt dem Kreisbogen: Das
    /// Bild dafuer wird zur Laufzeit gezeichnet. Es gibt also kein Prefab,
    /// das verloren gehen kann, und keine Sprite-Datei, die in einem fremden
    /// Projekt fehlt.
    /// </summary>
    public class JointAngleView : MonoBehaviour
    {
        [Header("Placement")]
        [Tooltip("Distance of the display from the joint origin, along its axis.")]
        public float OffsetAlongAxis = 0.08f;

        [Tooltip("Size of the display in metres.")]
        public float Size = 0.09f;

        [Tooltip("Face the camera. Off: the display stands perpendicular to the "
                 + "joint axis, the way the joint turns; more instructive, but "
                 + "sometimes unreadable from the side.")]
        public bool FaceCamera = true;

        [Header("Appearance")]
        public Color TextColor = Color.white;
        public Color ArcColor = new Color(0.3f, 0.75f, 1f, 0.85f);
        public Color ArcBackColor = new Color(0f, 0f, 0f, 0.35f);

        [Tooltip("Decimal places of the angle in degrees.")]
        [Range(0, 3)] public int Decimals = 1;

        [Tooltip("Largest expected magnitude in degrees; that much corresponds "
                 + "to a full arc. For joints with limits from the chain "
                 + "their limit is taken instead.")]
        public float FullArcDegrees = 180f;

        private sealed class Widget
        {
            public GameObject Root;
            public TextMeshProUGUI Text;
            public Image Arc;
        }

        [Tooltip("The computing component. Empty: looked up on this GameObject "
                 + "and then on the parents.")]
        public ForwardKinematicsField Field;

        /// <summary>
        /// Das rechnende Bauteil, bei Bedarf gesucht. Eine Referenz statt
        /// <c>RequireComponent</c>, damit jede Ansicht dieses Moduls auf
        /// ihrem eigenen Kindobjekt mit eigenem Zeichner sitzen kann --
        /// sonst loescht das <c>HideAll</c> der einen die Kreuze der
        /// anderen. Siehe <see cref="FrameView"/>.
        /// </summary>
        private ForwardKinematicsField Get()
        {
            if (Field == null)
            {
                Field = GetComponent<ForwardKinematicsField>()
                        ?? GetComponentInParent<ForwardKinematicsField>();
            }
            return Field;
        }
        private readonly List<Widget> _widgets = new List<Widget>();
        private Sprite _ringSprite;
        private Camera _camera;
        private string _format = "F1";
        private bool _visible = true;

        /// <summary>Ob die Anzeigen zu sehen sind.</summary>
        public bool IsVisible => _visible;

        private void Awake()
        {
            _format = "F" + Decimals;
        }

        private void OnDestroy()
        {
            if (_ringSprite != null)
            {
                // Die Textur gehoert mit weg -- Sprite.Create uebernimmt sie
                // nicht, und Unity sammelt Texturen nicht selbst ein.
                if (_ringSprite.texture != null) Destroy(_ringSprite.texture);
                Destroy(_ringSprite);
            }
        }

        // ── Bedienung, als schlichte Methoden ───────────────────────────────

        public void Toggle() => SetVisible(!_visible);

        public void SetVisible(bool visible)
        {
            _visible = visible;
            foreach (Widget w in _widgets)
                if (w.Root != null) w.Root.SetActive(visible);
        }

        private void LateUpdate()
        {
            if (Get() == null || !Get().IsReady)
            {
                SetWidgetCount(0);
                return;
            }

            SetWidgetCount(Get().Dof);
            if (!_visible) return;

            for (int i = 0; i < Get().Dof; i++)
                UpdateWidget(i, _widgets[i]);
        }

        private void UpdateWidget(int index, Widget w)
        {
            Pose frame = Get().Frames[index];
            Vector3 axis = Get().AxisInWorld(index);
            if (axis.sqrMagnitude < 1e-8f) axis = frame.rotation * Vector3.forward;
            axis.Normalize();

            w.Root.transform.position = frame.position + axis * OffsetAlongAxis;

            if (FaceCamera)
            {
                Camera cam = GetCamera();
                if (cam != null)
                {
                    w.Root.transform.rotation = Quaternion.LookRotation(
                        w.Root.transform.position - cam.transform.position);
                }
            }
            else
            {
                // Senkrecht auf der Achse: Die Scheibe liegt in der Ebene,
                // in der das Gelenk dreht. FromToRotation und nicht
                // LookRotation -- eine senkrechte Achse laesst LookRotation
                // entarten, und senkrechte Achsen sind bei einem Roboter
                // der Normalfall (Achse 1 zeigt nach oben).
                w.Root.transform.rotation = Quaternion.FromToRotation(Vector3.forward, axis);
            }

            bool revolute = Get().IsRevolute(index);
            float value = Get().JointValues[index];

            if (revolute)
            {
                float deg = value * Mathf.Rad2Deg;
                w.Text.text = $"{Get().JointName(index)}\n{deg.ToString(_format)}°";
                SetArc(w.Arc, deg, FullArcDegrees);
            }
            else
            {
                // Schubgelenk: Millimeter statt Grad, und ein Bogen waere
                // irrefuehrend -- es dreht sich nichts.
                w.Text.text = $"{Get().JointName(index)}\n{value * 1000f:F0} mm";
                w.Arc.fillAmount = 0f;
            }
        }

        /// <summary>
        /// Fuellt den Bogen. Positiv im Uhrzeigersinn, negativ dagegen -- so
        /// ist das Vorzeichen auch ohne die Zahl zu sehen.
        /// </summary>
        private static void SetArc(Image arc, float degrees, float full)
        {
            if (arc == null) return;

            float span = Mathf.Max(1f, Mathf.Abs(full));
            arc.fillAmount = Mathf.Clamp01(Mathf.Abs(degrees) / span);
            arc.fillClockwise = degrees >= 0f;
        }

        private Camera GetCamera()
        {
            if (_camera == null) _camera = Camera.main;
            return _camera;
        }

        // ── Aufbau ──────────────────────────────────────────────────────────

        private void SetWidgetCount(int count)
        {
            while (_widgets.Count > count)
            {
                Widget last = _widgets[_widgets.Count - 1];
                if (last.Root != null) Destroy(last.Root);
                _widgets.RemoveAt(_widgets.Count - 1);
            }

            while (_widgets.Count < count)
                _widgets.Add(CreateWidget(_widgets.Count));
        }

        private Widget CreateWidget(int index)
        {
            var go = new GameObject("AxisDisplay_" + (index + 1),
                                    typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 20f;

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(100f, 100f);
            float scale = Size / 100f;
            rect.localScale = new Vector3(scale, scale, scale);

            // Hintergrundring: zeigt, wie weit der Bogen reichen koennte.
            // Ohne ihn sieht ein kleiner Winkel aus wie ein Fehler.
            Image back = CreateRing(go.transform, "Background", ArcBackColor);
            back.fillAmount = 1f;

            Image arc = CreateRing(go.transform, "Arc", ArcColor);

            var txtGo = new GameObject("Value", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            Stretch(txtGo.GetComponent<RectTransform>());

            var txt = txtGo.GetComponent<TextMeshProUGUI>();
            txt.alignment = TextAlignmentOptions.Center;
            txt.fontSize = 18f;
            txt.color = TextColor;
            txt.text = "-";

            var w = new Widget { Root = go, Text = txt, Arc = arc };
            go.SetActive(_visible);
            return w;
        }

        private Image CreateRing(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Stretch(go.GetComponent<RectTransform>());

            var img = go.GetComponent<Image>();
            img.sprite = GetRingSprite();
            img.color = color;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Top;
            img.fillAmount = 0f;
            return img;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// Zeichnet den Ring zur Laufzeit: ein Kreisband, aussen und innen
        /// weich auslaufend.
        ///
        /// WARUM NICHT ALS DATEI MITLIEFERN
        /// --------------------------------
        /// Ein Sprite ist ein Asset, und ein Asset kann in einem fremden
        /// Projekt fehlen oder mit falschen Importeinstellungen ankommen.
        /// Vierzig Zeilen Code sind dagegen immer da.
        /// </summary>
        private Sprite GetRingSprite()
        {
            if (_ringSprite != null) return _ringSprite;

            const int size = 128;
            const float outer = 0.5f;
            const float inner = 0.36f;
            const float soft = 0.012f;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Bogenring",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            float mid = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - mid) / size;
                    float dy = (y - mid) / size;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    // Innen und aussen weich: eine harte Kante flimmert,
                    // sobald die Anzeige klein im Bild steht.
                    float a = Mathf.Clamp01((outer - r) / soft)
                              * Mathf.Clamp01((r - inner) / soft);

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            _ringSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size),
                                        new Vector2(0.5f, 0.5f), 100f);
            _ringSprite.name = "Bogenring";
            return _ringSprite;
        }
    }
}
