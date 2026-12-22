using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Kinematics.Visuals
{
    /// <summary>
    /// Zeichnet Vektoren als Linie mit Spitze, auf Wunsch gestrichelt und
    /// mit einer Spur der letzten Spitzenpositionen.
    ///
    /// Jeder Vektor hat einen Schluessel. Derselbe Schluessel in einem
    /// spaeteren Bild bewegt denselben Pfeil, statt einen zweiten anzulegen
    /// -- so laesst sich je Bild zeichnen, ohne dass die Szene volllaeuft.
    ///
    /// WOFUER DIE SPUR
    /// ---------------
    /// Ein Geschwindigkeitsvektor am Werkzeugpunkt aendert sich schneller,
    /// als man hinsehen kann. Die Spur zeigt, woher er kam, und macht damit
    /// erst sichtbar, dass er in der Naehe einer Singularitaet ausschlaegt.
    ///
    /// WAS BEIM VERSCHIEBEN INS PAKET KORRIGIERT WURDE
    /// -----------------------------------------------
    /// Diese Klasse lag vorher im Anwendungsprojekt und hatte drei Fehler,
    /// die dort nicht auffielen:
    ///
    /// 1. Sie suchte zweimal hart <c>Shader.Find("Universal Render
    ///    Pipeline/Unlit")</c>. In einem Built-in- oder HDRP-Projekt war das
    ///    Ergebnis null und alles magenta -- die Zusage „jede
    ///    Renderpipeline" war gebrochen, ohne dass es jemand merkte. Jetzt
    ///    geht es ueber <see cref="VisualMaterial"/>.
    /// 2. Die Spitze wurde mit <c>Quaternion.LookRotation(richtung)</c>
    ///    gedreht. Das entartet, sobald der Vektor senkrecht steht, weil
    ///    LookRotation eine zweite, nicht parallele Achse braucht -- und ein
    ///    senkrechter Geschwindigkeitsvektor ist bei einem Roboter kein
    ///    Randfall. Jetzt <see cref="Quaternion.FromToRotation"/>.
    /// 3. <c>ClearAll</c> zerstoerte die GameObjects, nicht die Materialien.
    ///    Bei jedem Neuaufbau blieben sie im Speicher liegen; Unity sammelt
    ///    Materialien nicht selbst ein.
    /// </summary>
    public class VectorDrawer : MonoBehaviour
    {
        [SerializeField] private float lineWidth = 0.006f;
        [SerializeField] private float coneLength = 0.025f;

        [Tooltip("Wie viele Spitzenpositionen die Spur behaelt.")]
        [SerializeField] private int maxTracePoints = 24;

        /// <summary>
        /// Dicke der Linie in Metern.
        ///
        /// WARUM STELLBAR UND NICHT NUR SERIALISIERT
        /// -----------------------------------------
        /// Weil ein Zeichner, der zur Laufzeit per <c>AddComponent</c>
        /// entsteht, keine Werte aus dem Inspektor mitbringt: Er bekommt die
        /// Vorgaben aus dem Quelltext. Die Vorgaben sind fuer einen Blick auf
        /// den Bildschirm gewaehlt, und auf einem Bildschirm ist 6 mm eine
        /// gut sichtbare Linie.
        ///
        /// In der Brille, zwei Meter entfernt, ist sie ein Haar. Befund am
        /// Vektorstand: Der Pfeil der Geschwindigkeit war zu klein, und die
        /// Spur war gar nicht zu sehen. Wer in VR zeichnet, braucht andere Masse,
        /// und das ist keine Geschmacksfrage, sondern eine der
        /// Winkelauflösung.
        ///
        /// Gesetzt werden muss sie <b>vor</b> dem ersten
        /// <see cref="DrawVector"/>: Die Linien entstehen dort und behalten
        /// ihre Dicke.
        /// </summary>
        public float LineWidth
        {
            get => lineWidth;
            set => lineWidth = Mathf.Max(0.0005f, value);
        }

        /// <summary>Laenge der Pfeilspitze in Metern. Wirkt sofort.</summary>
        public float TipLength
        {
            get => coneLength;
            set => coneLength = Mathf.Max(0.002f, value);
        }

        /// <summary>
        /// Wie viele Spitzenpositionen die Spur behaelt. Wirkt sofort.
        ///
        /// Die Vorgabe 24 ist bei 60 Bildern je Sekunde nicht einmal eine
        /// halbe Sekunde. Das ist keine Spur, das ist ein Strich hinter dem
        /// Pfeil.
        /// </summary>
        public int MaxTracePoints
        {
            get => maxTracePoints;
            set => maxTracePoints = Mathf.Max(2, value);
        }

        private sealed class VectorVisual
        {
            public LineRenderer MainLine;
            public LineRenderer TraceLine;
            public GameObject Tip;
            public Material TipMaterial;
            public readonly Queue<Vector3> TraceTips = new Queue<Vector3>();
        }

        private readonly Dictionary<string, VectorVisual> visuals =
            new Dictionary<string, VectorVisual>();

        private Mesh tipMesh;
        private Material lineMaterial;

        /// <summary>
        /// Zeichnet oder bewegt den Vektor mit diesem Schluessel.
        /// </summary>
        /// <param name="origin">Fusspunkt in Weltkoordinaten.</param>
        /// <param name="direction">Richtung und Laenge in Metern.</param>
        /// <param name="dashed">Gestrichelt, etwa fuer eine Sollrichtung.</param>
        /// <param name="trace">Spur der letzten Spitzenpositionen zeigen.</param>
        public void DrawVector(string key, Vector3 origin, Vector3 direction,
                               Color color, bool dashed, bool trace)
        {
            if (!visuals.TryGetValue(key, out VectorVisual v))
            {
                v = CreateVisual(key);
                visuals[key] = v;
            }

            float mag = direction.magnitude;
            if (mag < 1e-6f)
            {
                // Ein Vektor der Laenge null hat keine Richtung. Ihn
                // auszublenden ist richtiger, als eine beliebige zu waehlen.
                v.MainLine.enabled = false;
                if (v.Tip != null) v.Tip.SetActive(false);
                return;
            }

            Vector3 unit = direction / mag;
            Vector3 end = origin + direction;

            DrawLine(v.MainLine, origin, end, dashed);
            v.MainLine.enabled = true;
            v.MainLine.startColor = color;
            v.MainLine.endColor = color;

            v.Tip.SetActive(true);
            v.Tip.transform.position = end;
            v.Tip.transform.rotation = Quaternion.FromToRotation(Vector3.forward, unit);
            v.Tip.transform.localScale =
                new Vector3(coneLength * 0.65f, coneLength * 0.9f, coneLength);
            VisualMaterial.Tint(v.TipMaterial, color);

            if (trace)
            {
                v.TraceTips.Enqueue(end);
                while (v.TraceTips.Count > maxTracePoints) v.TraceTips.Dequeue();
                UpdateTrace(v, color);
            }
            else
            {
                v.TraceTips.Clear();
                v.TraceLine.enabled = false;
            }
        }

        /// <summary>Loescht alle Vektoren und gibt ihren Speicher frei.</summary>
        public void ClearAll()
        {
            foreach (KeyValuePair<string, VectorVisual> kv in visuals)
            {
                VectorVisual v = kv.Value;
                if (v.MainLine != null) Destroy(v.MainLine.gameObject);
                if (v.TraceLine != null) Destroy(v.TraceLine.gameObject);
                if (v.Tip != null) Destroy(v.Tip);

                // Das Material gehoert mit weg. Unity zerstoert es nicht
                // zusammen mit dem Renderer.
                if (v.TipMaterial != null) Destroy(v.TipMaterial);
            }

            visuals.Clear();
        }

        /// <summary>
        /// Blendet alles aus, ohne es zu zerstoeren -- fuer das Abschalten
        /// eines Features, das gleich wieder an sein kann.
        /// </summary>
        public void HideAll()
        {
            foreach (KeyValuePair<string, VectorVisual> kv in visuals)
            {
                VectorVisual v = kv.Value;
                if (v.MainLine != null) v.MainLine.enabled = false;
                if (v.TraceLine != null) v.TraceLine.enabled = false;
                if (v.Tip != null) v.Tip.SetActive(false);
                v.TraceTips.Clear();
            }
        }

        private void OnDestroy()
        {
            if (lineMaterial != null) Destroy(lineMaterial);
            if (tipMesh != null) Destroy(tipMesh);
        }

        private static void DrawLine(LineRenderer lr, Vector3 from, Vector3 to, bool dashed)
        {
            if (!dashed)
            {
                lr.positionCount = 2;
                lr.SetPosition(0, from);
                lr.SetPosition(1, to);
                return;
            }

            // Gestrichelt ohne Textur: zehn kurze Stuecke mit Luecken. Eine
            // gestrichelte Textur waere feiner, waere aber ein Asset, das
            // mitgeliefert werden muesste.
            const int segments = 10;
            lr.positionCount = segments * 2;
            for (int i = 0; i < segments; i++)
            {
                float t0 = (float)i / segments;
                float t1 = t0 + 0.5f / segments;
                lr.SetPosition(i * 2, Vector3.Lerp(from, to, t0));
                lr.SetPosition(i * 2 + 1, Vector3.Lerp(from, to, Mathf.Min(1f, t1)));
            }
        }

        private VectorVisual CreateVisual(string key)
        {
            var v = new VectorVisual
            {
                MainLine = CreateLine(key + "_Linie", lineWidth),
                TraceLine = CreateLine(key + "_Spur", lineWidth * 0.66f)
            };

            var tip = new GameObject(key + "_Spitze");
            tip.transform.SetParent(transform, false);
            tip.AddComponent<MeshFilter>().sharedMesh = GetTipMesh();

            // Je Spitze ein eigenes Material: Die Farbe steht im Material,
            // und zwei Pfeile sollen verschiedene Farben haben koennen.
            v.TipMaterial = VisualMaterial.Unlit(Color.white);
            tip.AddComponent<MeshRenderer>().sharedMaterial = v.TipMaterial;
            v.Tip = tip;

            return v;
        }

        private LineRenderer CreateLine(string name, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);

            var lr = go.AddComponent<LineRenderer>();

            // Ein Material fuer alle Linien: Die Farbe kommt bei einem
            // LineRenderer aus dem Verlauf, nicht aus dem Material. Je Linie
            // eines anzulegen waere Speicher ohne Wirkung.
            lr.sharedMaterial = GetLineMaterial();
            lr.useWorldSpace = true;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.numCapVertices = 2;
            lr.positionCount = 2;
            return lr;
        }

        private Material GetLineMaterial()
        {
            if (lineMaterial == null)
            {
                lineMaterial = VisualMaterial.Unlit(Color.white);
                if (lineMaterial == null)
                {
                    Debug.LogWarning(
                        $"[{nameof(VectorDrawer)}] Kein Shader gefunden. Dann fehlt im "
                        + "Projekt mehr als dieses Modul.", this);
                }
            }
            return lineMaterial;
        }

        private static void UpdateTrace(VectorVisual v, Color color)
        {
            int count = v.TraceTips.Count;
            if (count < 2)
            {
                v.TraceLine.enabled = false;
                return;
            }

            v.TraceLine.enabled = true;
            v.TraceLine.positionCount = count;

            int i = 0;
            foreach (Vector3 p in v.TraceTips) v.TraceLine.SetPosition(i++, p);

            // Nach hinten durchsichtig: So liest man die Richtung der Zeit
            // ab, ohne eine Beschriftung.
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(0.05f, 0f), new GradientAlphaKey(0.45f, 1f) });
            v.TraceLine.colorGradient = gradient;
        }

        /// <summary>
        /// Die Pfeilspitze: eine abgeflachte Pyramide in +Z, absichtlich
        /// unsymmetrisch. Eine symmetrische Spitze sieht aus jeder Richtung
        /// gleich aus -- man sieht dann nicht, ob der Pfeil sich um seine
        /// eigene Achse dreht.
        /// </summary>
        private Mesh GetTipMesh()
        {
            if (tipMesh != null) return tipMesh;

            tipMesh = new Mesh { name = "Pfeilspitze" };

            var apex = new Vector3(0f, 0f, 1f);
            var b0 = new Vector3(-0.45f, -0.25f, 0f);
            var b1 = new Vector3(0.45f, -0.25f, 0f);
            var b2 = new Vector3(0.35f, 0.18f, 0f);
            var b3 = new Vector3(-0.35f, 0.28f, 0f);

            tipMesh.vertices = new[] { apex, b0, b1, apex, b1, b2, apex, b2, b3, apex, b3, b0 };
            tipMesh.triangles = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
            tipMesh.RecalculateNormals();
            return tipMesh;
        }
    }
}
