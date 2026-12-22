using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Kinematics.Visuals
{
    /// <summary>
    /// Ein Koerper, der eine volle 6-DoF-Pose zeigt: echtes rechtshaendiges
    /// Dreibein plus ein kleiner Parallelgreifer.
    ///
    /// WARUM EIN GEMEINSAMES BAUTEIL
    /// -----------------------------
    /// Befund aus der Brille vom 24.11.: *"die gelbe kugel am IK stand
    /// koennte auch so ein frame vertragen, und der flansch ebenso, damit man
    /// sieht, dass dieser auch die rotation matcht ... einheitlich fuer IK,
    /// pfadpunkte und alles andere"*. Bis dahin gab es vier Bauarten: die
    /// gelbe Kugel ohne Drehung am IK-Stand, den Ziehgriff mit Kugel und
    /// Balken im <c>RobotController</c>, den Greifer an den Bahnpunkten und
    /// die gruene Kugel mit Pfeil der Vorschau. Jetzt baut jede dieser
    /// Stellen dasselbe Bauteil, nur in Groesse und Stil verschieden.
    ///
    /// WARUM DREIBEIN UND GREIFER
    /// --------------------------
    /// Das Dreibein allein sagt alles, aber nur dem, der die Farben kennt.
    /// Der Greifer ist das, was man ohne Lehrbuch liest: Die Finger zeigen,
    /// wohin das Werkzeug zeigt, und sie oeffnen entlang realem y. Ein
    /// Zweifingergreifer sieht nach einer halben Drehung um die Anfahrachse
    /// gleich aus; deshalb ist der Finger auf +y orange und traegt eine
    /// Marke.
    ///
    /// ZWEI STILE
    /// ----------
    /// <b>Solid</b> ist der Griff: kraeftige Farben und eine Kugel als
    /// Greifflaeche, die als einziges Teil einen Collider tragen darf.
    /// <b>Ghost</b> ist die Wirklichkeit, etwa der Flansch des Roboters: blass,
    /// durchscheinend, ohne Kugel und ohne Collider. Erreicht der Roboter das
    /// Ziel, liegen beide deckungsgleich; sonst klaffen sie sichtbar.
    ///
    /// GERECHNET WIRD NICHT HIER
    /// -------------------------
    /// Die Wurzel des Bauteils ist die Pose, in Unity-Rechnung. Das Bild
    /// zeigt deren reale Achsen (<see cref="RealFrame.XInUnity"/> usw.),
    /// dieselben wie <see cref="RealFrame.TriadInUnity"/>. Wer greift, dreht
    /// also genau den Rahmen, den der Roboter anfaehrt.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    [DisallowMultipleComponent]
    public sealed class PoseGlyph : MonoBehaviour
    {
        public enum GlyphStyle
        {
            /// <summary>Der greifbare Griff: kraeftig, mit Kugel.</summary>
            Solid,

            /// <summary>Blass und durchscheinend, ohne Kugel, ohne Collider.</summary>
            Ghost
        }

        /// <summary>
        /// Name der Kugel. Nicht beliebig: <c>TcpTargetGrab</c> sucht sie
        /// unter diesem Namen und faerbt sie rot, wenn das Ziel ausser
        /// Reichweite liegt.
        /// </summary>
        public const string BallName = "Kugel";

        public const string GripperName = "Greifer";
        public const string PalmName = "Grundplatte";
        public const string MarkedFingerName = "Finger markiert";
        public const string FingerName = "Finger";
        public const string MarkName = "Marke";

        /// <summary>Namen der drei Balken, in der Reihenfolge reales x, y, z.</summary>
        public static readonly string[] AxisNames = { "Achse x", "Achse y", "Achse z" };

        /// <summary>
        /// Anfahrrichtung im realen Rahmen der Pose, wenn niemand eine
        /// andere nennt: +z, wie bei tool0 nach REP 199.
        /// </summary>
        public static readonly Vector3 DefaultApproach = new Vector3(0f, 0f, 1f);

        /// <summary>Gelb wie bisher die Zielkugel und der Ziehgriff.</summary>
        public static readonly Color DefaultBallColor = new Color(1f, 0.8f, 0.1f);

        // Farben des Greifers: nicht gelb (Auswahl) und nicht reines Rot,
        // Gruen, Blau (Dreibein). Uebernommen vom Greifer der Bahnpunkte.
        private static readonly Color PalmColor = new Color(0.30f, 0.34f, 0.42f);
        private static readonly Color FingerColor = new Color(0.86f, 0.88f, 0.92f);
        private static readonly Color MarkColor = new Color(1f, 0.45f, 0.08f);

        private static readonly Color[] SolidAxisColors = { Color.red, Color.green, Color.blue };

        private static readonly Color[] GhostAxisColors =
        {
            new Color(1f, 0.35f, 0.35f, 0.45f),
            new Color(0.35f, 1f, 0.35f, 0.45f),
            new Color(0.4f, 0.55f, 1f, 0.45f),
        };

        private static readonly Color GhostBodyColor = new Color(0.92f, 0.94f, 1f, 0.28f);
        private static readonly Color GhostMarkColor = new Color(1f, 0.6f, 0.3f, 0.4f);

        public GlyphStyle Style { get; private set; }

        /// <summary>Laenge der Dreibeinbalken in Metern; der Greifer waechst mit.</summary>
        public float Size { get; private set; }

        /// <summary>Anfahrrichtung im realen Rahmen der Pose, Einheitslaenge.</summary>
        public Vector3 Approach { get; private set; } = DefaultApproach;

        /// <summary>Die Greifflaeche, nur im Stil Solid, sonst null.</summary>
        public Renderer Ball { get; private set; }

        /// <summary>Wurzel des Greifers. Lokal: +z Anfahrt, +x Finger auf realem +y.</summary>
        public Transform Gripper { get; private set; }

        /// <summary>
        /// Optional: Diesem Transform folgt das Bauteil in jedem Bild, Lage
        /// und Drehung. Fuer den Geist am Flansch.
        /// </summary>
        public Transform Follow;

        private readonly Transform[] balken = new Transform[3];
        private Transform grundplatte, fingerMarkiert, finger;
        private readonly List<Renderer> koerperTeile = new List<Renderer>();
        private readonly List<float> koerperAlpha = new List<float>();
        private bool eigeneMaterialien;
        private Color? farbe;

        private static readonly List<PoseGlyph> aktive = new List<PoseGlyph>();

        // ------------------------------------------------------------
        // Bauen

        /// <summary>
        /// Baut ein Bauteil als Kind von <paramref name="parent"/>, lokal an
        /// dessen Ursprung und ohne Drehung. Die Pose ist also die des
        /// Elternteils, oder man setzt sie danach am Bauteil selbst.
        /// </summary>
        /// <param name="size">Laenge der Dreibeinbalken in Metern.</param>
        /// <param name="approach">Anfahrrichtung im realen Rahmen der Pose;
        /// ohne Angabe reales +z.</param>
        /// <param name="grabCollider">Nur Solid: Die Kugel behaelt ihren
        /// Collider, damit man sie greifen kann. Alle anderen Teile haben nie
        /// einen.</param>
        /// <param name="ballColor">Nur Solid: Farbe der Kugel.</param>
        /// <param name="ballDiameter">Nur Solid: Durchmesser der Kugel; ohne
        /// Angabe die halbe Balkenlaenge wie beim alten Ziehgriff.</param>
        public static PoseGlyph Create(Transform parent, GlyphStyle style, float size,
                                       Vector3? approach = null, bool grabCollider = false,
                                       Color? ballColor = null, float ballDiameter = -1f,
                                       string name = null)
        {
            var go = new GameObject(name ?? (style == GlyphStyle.Solid ? "Griff" : "Geist"));
            if (parent != null)
            {
                go.layer = parent.gameObject.layer;
                go.transform.SetParent(parent, false);
            }

            var g = go.AddComponent<PoseGlyph>();
            g.Style = style;
            g.Size = Mathf.Max(size, 1e-4f);
            g.Bauen(approach ?? DefaultApproach, grabCollider, ballColor ?? DefaultBallColor,
                    ballDiameter > 0f ? ballDiameter : g.Size * 0.5f);
            return g;
        }

        private void Bauen(Vector3 approach, bool collider, Color ballColor, float ballDiameter)
        {
            bool geist = Style == GlyphStyle.Ghost;
            Vector3[] richtungen = { RealFrame.XInUnity, RealFrame.YInUnity, RealFrame.ZInUnity };
            for (int i = 0; i < 3; i++)
            {
                Color c = geist ? GhostAxisColors[i] : SolidAxisColors[i];
                // Die Achsen ueber das Obenauf-Material: Sie sind ein Rahmen wie
                // die Dreibeine von FrameDrawer und folgen derselben globalen
                // Einstellung (VisualMaterial.FramesInFront). Kugel und Greifer
                // bleiben Koerper und werden verdeckt wie alles andere.
                balken[i] = Balken(transform, AxisNames[i], richtungen[i], AchsenMaterial(c));
            }

            if (!geist)
            {
                GameObject kugel;
                if (collider)
                {
                    // Das einzige Teil mit Collider: die Kugel, wie beim
                    // alten Griff, gleich gross, also gleich gut zu fassen.
                    kugel = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    kugel.name = BallName;
                    kugel.layer = gameObject.layer;
                    kugel.transform.SetParent(transform, false);
                }
                else
                {
                    kugel = Teil(transform, BallName, PrimitiveType.Sphere);
                }
                kugel.transform.localScale = Vector3.one * ballDiameter;
                Ball = kugel.GetComponent<Renderer>();
                Ball.sharedMaterial = MaterialFuer(ballColor, false, false);
            }

            SetApproach(approach);
        }

        /// <summary>
        /// Setzt die Anfahrrichtung neu, im realen Rahmen der Pose, und baut
        /// den Greifer dafuer um. Gebraucht, wenn die Kette erst nach dem
        /// Griff erkannt wird.
        /// </summary>
        public void SetApproach(Vector3 approachReal)
        {
            Vector3 a = approachReal.sqrMagnitude > 1e-8f ? approachReal.normalized : DefaultApproach;
            if (Gripper != null && Vector3.Angle(a, Approach) < 0.01f) return;
            Approach = a;

            if (Gripper != null) Weg(Gripper.gameObject);
            koerperTeile.Clear();
            koerperAlpha.Clear();
            eigeneMaterialien = false;

            // Oeffnungsrichtung: reales y, senkrecht zur Anfahrt gelegt. Faellt
            // die Anfahrt selbst auf y, oeffnet der Greifer entlang z.
            Vector3 offen = Vector3.ProjectOnPlane(new Vector3(0f, 1f, 0f), a);
            if (offen.sqrMagnitude < 1e-4f) offen = Vector3.ProjectOnPlane(new Vector3(0f, 0f, 1f), a);
            offen.Normalize();

            Vector3 vorU = RealFrame.DirectionToUnity(a);
            Vector3 offenU = RealFrame.DirectionToUnity(offen);

            var wurzel = new GameObject(GripperName);
            wurzel.layer = gameObject.layer;
            Gripper = wurzel.transform;
            Gripper.SetParent(transform, false);
            // LookRotation: lokales +z auf die Anfahrt, lokales +x auf die
            // Oeffnung. Unitys rechts ist Cross(oben, vorn), also oben =
            // Cross(vorn, rechts).
            Gripper.localRotation = Quaternion.LookRotation(vorU, Vector3.Cross(vorU, offenU));

            bool geist = Style == GlyphStyle.Ghost;
            Color platte = geist ? GhostBodyColor : PalmColor;
            Color fingerFarbe = geist ? GhostBodyColor : FingerColor;
            Color marke = geist ? GhostMarkColor : MarkColor;
            float s = Size;

            // Masse in Vielfachen der Balkenlaenge. Der Ursprung ist die
            // Flanschflaeche: Stummel zum Roboter hin, Finger in Anfahrrichtung.
            Koerper("Stummel", PrimitiveType.Cylinder, platte,
                    new Vector3(0f, 0f, 0.075f * s), Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(0.2f * s, 0.075f * s, 0.2f * s));
            grundplatte = Koerper(PalmName, PrimitiveType.Cube, platte,
                                  new Vector3(0f, 0f, 0.2f * s), Quaternion.identity,
                                  new Vector3(0.75f * s, 0.2f * s, 0.1f * s));

            var fingerMass = new Vector3(0.12f * s, 0.16f * s, 0.44f * s);
            fingerMarkiert = Koerper(MarkedFingerName, PrimitiveType.Cube, marke,
                                     new Vector3(0.31f * s, 0f, 0.47f * s), Quaternion.identity, fingerMass);
            finger = Koerper(FingerName, PrimitiveType.Cube, fingerFarbe,
                             new Vector3(-0.31f * s, 0f, 0.47f * s), Quaternion.identity, fingerMass);

            // Die Marke sitzt aussen am Finger auf +y, nahe der Spitze.
            Koerper(MarkName, PrimitiveType.Cube, marke,
                    new Vector3(0.31f * s + 0.06f * s + 0.045f * s, 0f, 0.6f * s),
                    Quaternion.identity, Vector3.one * 0.09f * s);

            if (farbe.HasValue)
            {
                Color c = farbe.Value;
                farbe = null;
                SetTint(c);
            }
        }

        /// <summary>
        /// Faerbt den Greifer um, das Dreibein bleibt rot, gruen, blau. Fuer
        /// die Vorschau, die mit der Farbe sagt, ob die Pose geht. Die
        /// Deckkraft jedes Teils bleibt.
        /// </summary>
        public void SetTint(Color c)
        {
            if (farbe.HasValue && farbe.Value == c) return;
            farbe = c;

            if (!eigeneMaterialien)
            {
                // Erst hier eigene Kopien: Ungefaerbte Bauteile teilen sich
                // ihre Materialien, und eine Faerbung darf nicht auf alle
                // anderen Griffe durchschlagen.
                for (int i = 0; i < koerperTeile.Count; i++)
                    if (koerperTeile[i] != null && koerperTeile[i].sharedMaterial != null)
                        koerperTeile[i].sharedMaterial = new Material(koerperTeile[i].sharedMaterial);
                eigeneMaterialien = true;
            }

            for (int i = 0; i < koerperTeile.Count; i++)
            {
                if (koerperTeile[i] == null) continue;
                VisualMaterial.Tint(koerperTeile[i].sharedMaterial,
                                    new Color(c.r, c.g, c.b, koerperAlpha[i]));
            }
        }

        // ------------------------------------------------------------
        // Abfragen, vor allem fuer Tests

        /// <summary>
        /// Die Richtung, in die Balken <paramref name="i"/> (0 x, 1 y, 2 z)
        /// wirklich zeigt, in Weltkoordinaten. Aus dem gebauten Koerper
        /// gelesen, nicht aus der Formel: Ein Test soll pruefen, was man sieht.
        /// </summary>
        public Vector3 AxisInWorld(int i)
            => (balken[i].position - transform.position).normalized;

        /// <summary>Wohin die Finger zeigen: von der Grundplatte zur Mitte der Finger.</summary>
        public Vector3 FingerDirectionInWorld
            => ((fingerMarkiert.position + finger.position) * 0.5f - grundplatte.position).normalized;

        /// <summary>Vom unmarkierten zum markierten Finger, also reales +y, wenn die Anfahrt z ist.</summary>
        public Vector3 MarkedSideInWorld
            => (fingerMarkiert.position - finger.position).normalized;

        /// <summary>Folgt gerade ein aktives Bauteil diesem Transform?</summary>
        public static bool IsFollowed(Transform t)
        {
            if (t == null) return false;
            foreach (PoseGlyph g in aktive)
                if (g != null && g.Follow == t && g.isActiveAndEnabled) return true;
            return false;
        }

        /// <summary>
        /// Die Anfahrrichtung im realen Rahmen einer Werkzeugpose: vom
        /// Handgelenk zum Werkzeugpunkt. Diese Richtung liegt auf der Achse
        /// des letzten Gelenks und haengt deshalb nicht von der Stellung ab.
        ///
        /// WARUM NICHT IMMER +z
        /// --------------------
        /// Weil der Werkzeugpunkt des KR 10 der Flansch ist, und dessen
        /// reales x zeigt aus dem Flansch heraus (ROS-Industrial), waehrend
        /// tool0 dafuer z nimmt. Ein Greifer, der fest auf z zeigte, stuende
        /// am Flansch quer.
        ///
        /// Liegt die Richtung bis auf fuenf Grad auf einer Hauptachse, wird
        /// sie darauf gelegt; dann ist das Bild sauber und die Rechnung
        /// unveraendert.
        /// </summary>
        public static Vector3 ApproachFrom(Pose tool, Vector3 wrist)
        {
            Vector3 lokal = Quaternion.Inverse(tool.rotation) * (tool.position - wrist);
            if (lokal.magnitude < 0.01f) return DefaultApproach;
            Vector3 real = RealFrame.DirectionToReal(lokal.normalized);

            float grenze = Mathf.Cos(5f * Mathf.Deg2Rad);
            for (int i = 0; i < 3; i++)
            {
                Vector3 e = Vector3.zero;
                e[i] = 1f;
                float d = Vector3.Dot(real, e);
                if (d > grenze) return e;
                if (d < -grenze) return -e;
            }
            return real;
        }

        // ------------------------------------------------------------

        private void OnEnable() => aktive.Add(this);

        private void OnDisable() => aktive.Remove(this);

        private void LateUpdate()
        {
            // Spaet in der Reihenfolge (DefaultExecutionOrder), damit der
            // Geist die Stellung zeigt, die der Regler in diesem Bild gesetzt
            // hat, und nicht die vom letzten.
            if (Follow != null)
                transform.SetPositionAndRotation(Follow.position, Follow.rotation);
        }

        // ------------------------------------------------------------
        // Teile

        private Transform Balken(Transform eltern, string titel, Vector3 dir, Material mat)
        {
            GameObject bar = Teil(eltern, titel, PrimitiveType.Cube);
            bar.transform.localPosition = dir * Size * 0.5f;
            // Betrag der Richtung: Reales y ist Unity-links, also -x, und
            // eine negative Skalierung stuelpte den Wuerfel um.
            var betrag = new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z));
            bar.transform.localScale = Vector3.one * Size * 0.08f + betrag * Size * 0.92f;
            bar.GetComponent<Renderer>().sharedMaterial = mat;
            return bar.transform;
        }

        private Transform Koerper(string titel, PrimitiveType art, Color c,
                                  Vector3 pos, Quaternion rot, Vector3 scale)
        {
            bool geist = Style == GlyphStyle.Ghost;
            GameObject go = Teil(Gripper, titel, art);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = MaterialFuer(c, geist, !geist);
            koerperTeile.Add(r);
            koerperAlpha.Add(c.a);
            return go.transform;
        }

        /// <summary>
        /// Ein Teil ohne Collider: nur Netz und Material, damit Greifen und
        /// Physik unberuehrt bleiben. Das Netz kommt aus einem kurz erzeugten
        /// Primitiv, das gleich wieder wegfaellt.
        /// </summary>
        private GameObject Teil(Transform eltern, string titel, PrimitiveType art)
        {
            var go = new GameObject(titel);
            go.layer = gameObject.layer;
            go.transform.SetParent(eltern, false);
            go.AddComponent<MeshFilter>().sharedMesh = Netz(art);
            go.AddComponent<MeshRenderer>();
            return go;
        }

        private static readonly Dictionary<PrimitiveType, Mesh> netze = new Dictionary<PrimitiveType, Mesh>();

        private static Mesh Netz(PrimitiveType art)
        {
            if (netze.TryGetValue(art, out Mesh m) && m != null) return m;
            GameObject tmp = GameObject.CreatePrimitive(art);
            tmp.SetActive(false);
            m = tmp.GetComponent<MeshFilter>().sharedMesh;
            Weg(tmp);
            netze[art] = m;
            return m;
        }

        private static readonly Dictionary<(Color, int), Material> materialien =
            new Dictionary<(Color, int), Material>();

        /// <summary>
        /// Ein geteiltes Material je Farbe und Art. Durchscheinend fuer den
        /// Geist; fuer den Koerper des festen Greifers schattiert, wenn es
        /// URP Lit gibt (das Projekt haelt es im Build, siehe
        /// SmartXrRuntimeShaders), sonst wie alles andere unbeleuchtet aus
        /// <see cref="VisualMaterial"/>.
        /// </summary>
        private static Material MaterialFuer(Color c, bool durchscheinend, bool schattiert)
        {
            int art = durchscheinend ? 1 : (schattiert ? 2 : 0);
            if (materialien.TryGetValue((c, art), out Material m) && m != null) return m;

            if (durchscheinend) m = VisualMaterial.Translucent(c);
            else if (schattiert) m = Schattiert(c);
            else m = VisualMaterial.Unlit(c);

            if (m != null) m.name = "Posenbild (zur Laufzeit erzeugt)";
            materialien[(c, art)] = m;
            return m;
        }

        private static readonly Dictionary<Color, Material> achsenMaterialien =
            new Dictionary<Color, Material>();

        /// <summary>
        /// Ein geteiltes Material je Achsenfarbe, aus <see cref="VisualMaterial.Overlay"/>:
        /// im Vordergrund oder verdeckt, je nach <see cref="VisualMaterial.FramesInFront"/>.
        /// Der Geist hat blasse Farben mit Alpha; der Obenauf-Shader mischt sie.
        /// </summary>
        private static Material AchsenMaterial(Color c)
        {
            if (achsenMaterialien.TryGetValue(c, out Material m) && m != null) return m;
            m = VisualMaterial.Overlay(c);
            if (m != null) m.name = "Posenbild-Achse (zur Laufzeit erzeugt)";
            achsenMaterialien[c] = m;
            return m;
        }

        private static Material Schattiert(Color c)
        {
            // Shader.Find statt FindNamed: Fehlt Lit (anderes Projekt, andere
            // Pipeline), ist das kein Fehler, sondern der Fall fuer Unlit.
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return VisualMaterial.Unlit(c);
            var m = new Material(lit);
            VisualMaterial.Tint(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.3f);
            return m;
        }

        /// <summary>Destroy im Spiel, DestroyImmediate im EditMode-Test.</summary>
        private static void Weg(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
