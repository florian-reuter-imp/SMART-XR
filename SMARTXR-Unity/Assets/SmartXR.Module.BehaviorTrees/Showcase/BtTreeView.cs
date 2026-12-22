using System.Collections.Generic;
using SmartXR.Showcase;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.BehaviorTrees.Showcase
{
    /// <summary>
    /// Ein Baum als Bild auf einer Weltflaeche: Kaesten fuer Knoten, Striche
    /// fuer Kanten, gefaerbt nach dem Zustand, den der Laeufer meldet.
    ///
    /// WARUM NICHT BtEditorPanel
    /// -------------------------
    /// Das Bedienfeld des Moduls ist UI Toolkit auf einem UIDocument mit
    /// projekteigenen PanelSettings, also eine Bildschirmflaeche. Die Schau
    /// braucht eine Flaeche im Raum, die nur zeigt. Gelesen wird dasselbe:
    /// <see cref="BtStatus"/> und der <see cref="BtTree"/>.
    ///
    /// FLAECHE UND STREIFEN
    /// --------------------
    /// Die Flaeche zeigt den Zustand des Knotens jetzt, genau wie der
    /// Ausfuehrer ihn meldet; in BehaviorTree.CPP sind fertige Kinder nach
    /// dem Abschluss ihres Elternknotens wieder Idle, also grau. Der Streifen
    /// unten zeigt, wie der Knoten in diesem Lauf zuletzt geendet hat
    /// (<see cref="BtStatus.LastResults"/>). Gleich fuer beide Ausfuehrer:
    /// gefuettert wird aus dem <see cref="BtStatus"/> des aktiven.
    /// </summary>
    public sealed class BtTreeView : MonoBehaviour
    {
        public static readonly Color Grau = new Color(0.20f, 0.23f, 0.29f, 1f);
        public static readonly Color Gelb = new Color(0.95f, 0.70f, 0.15f, 1f);
        public static readonly Color Gruen = new Color(0.25f, 0.68f, 0.36f, 1f);
        public static readonly Color Rot = new Color(0.86f, 0.28f, 0.24f, 1f);

        private static readonly Color Dunkel = new Color(0.07f, 0.08f, 0.10f, 1f);
        private static readonly Color KanteGrau = new Color(0.36f, 0.40f, 0.47f, 1f);

        // Masse in Canvas-Einheiten, also Millimetern.
        private const float Rand = 30f;
        private const float Kopf = 125f;
        private const float KastenHoehe = 92f;

        private sealed class Kasten
        {
            public BtNode Node;
            public Image Flaeche;
            public Outline Rahmen;
            public Image Streifen;
            public TextMeshProUGUI Art;
            public TextMeshProUGUI Name;
            public float X, Y; // Mitte oben, y nach unten
            public BtNodeStatus Zustand;
        }

        private sealed class Kante
        {
            public Kasten Kind;
            public Image Strich;
        }

        private readonly List<Kasten> _kaesten = new List<Kasten>();
        private readonly Dictionary<BtNode, Kasten> _nachKnoten = new Dictionary<BtNode, Kasten>();
        private readonly List<Kante> _kanten = new List<Kante>();
        private TextMeshProUGUI _kopf;
        private BtTree _baum;
        private float _breite, _hoehe, _kastenBreite;

        /// <summary>
        /// Legt die Flaeche an und zeichnet den Baum. Groesse in Metern.
        /// </summary>
        public static BtTreeView Create(Transform eltern, BtTree baum, float breite, float hoehe)
        {
            Canvas flaeche = ShowcaseStyle.Surface(eltern, "Behavior tree", breite, hoehe);
            var view = flaeche.gameObject.AddComponent<BtTreeView>();
            view._baum = baum;
            view._breite = breite / ShowcaseStyle.UnitsPerMeter;
            view._hoehe = hoehe / ShowcaseStyle.UnitsPerMeter;
            view.Bauen((RectTransform)flaeche.transform);
            return view;
        }

        private void Bauen(RectTransform wurzel)
        {
            _kopf = ShowcaseStyle.Text(wurzel, "", ShowcaseStyle.FontSmall, ShowcaseStyle.TextColor);
            _kopf.enableAutoSizing = true;
            _kopf.fontSizeMin = 20f;
            _kopf.fontSizeMax = 30f;
            ShowcaseStyle.Set((RectTransform)_kopf.transform, Rand, Rand * 0.6f,
                              _breite - 2f * Rand, Kopf - Rand * 0.6f);

            if (_baum?.Root == null) return;

            // Blaetter von links nach rechts durchzaehlen, Eltern mittig
            // ueber ihre Kinder.
            int blaetter = 0;
            int tiefe = 0;
            Zaehlen(_baum.Root, 0, ref blaetter, ref tiefe);

            float spalte = (_breite - 2f * Rand) / Mathf.Max(1, blaetter);
            _kastenBreite = Mathf.Min(220f, spalte - 14f);
            float zeile = tiefe > 0
                ? (_hoehe - Kopf - Rand - KastenHoehe) / tiefe
                : 0f;
            zeile = Mathf.Min(zeile, 170f);

            int naechstesBlatt = 0;
            Setzen(_baum.Root, 0, spalte, zeile, ref naechstesBlatt);

            // Erst die Kanten, damit die Kaesten darueber liegen.
            foreach (Kasten k in _kaesten)
                foreach (BtNode kind in k.Node.Children)
                    if (_nachKnoten.TryGetValue(kind, out Kasten kk))
                        _kanten.Add(new Kante { Kind = kk, Strich = Strich(wurzel, k, kk) });

            foreach (Kasten k in _kaesten) KastenZeichnen(wurzel, k);
        }

        private static void Zaehlen(BtNode n, int ebene, ref int blaetter, ref int tiefe)
        {
            tiefe = Mathf.Max(tiefe, ebene);
            if (n.Children.Count == 0) { blaetter++; return; }
            foreach (BtNode kind in n.Children) Zaehlen(kind, ebene + 1, ref blaetter, ref tiefe);
        }

        private float Setzen(BtNode n, int ebene, float spalte, float zeile, ref int blatt)
        {
            float x;
            if (n.Children.Count == 0)
            {
                x = Rand + (blatt + 0.5f) * spalte;
                blatt++;
            }
            else
            {
                float summe = 0f;
                foreach (BtNode kind in n.Children) summe += Setzen(kind, ebene + 1, spalte, zeile, ref blatt);
                x = summe / n.Children.Count;
            }

            var k = new Kasten { Node = n, X = x, Y = Kopf + ebene * zeile };
            _kaesten.Add(k);
            _nachKnoten[n] = k;
            return x;
        }

        private Image Strich(RectTransform wurzel, Kasten oben, Kasten unten)
        {
            Vector2 a = new Vector2(oben.X, -(oben.Y + KastenHoehe));
            Vector2 b = new Vector2(unten.X, -unten.Y);
            Vector2 d = b - a;

            var go = new GameObject("Kante", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(wurzel, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = (a + b) * 0.5f;
            rt.sizeDelta = new Vector2(d.magnitude, 6f);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);

            var bild = go.GetComponent<Image>();
            bild.color = KanteGrau;
            bild.raycastTarget = false;
            return bild;
        }

        private void KastenZeichnen(RectTransform wurzel, Kasten k)
        {
            var go = new GameObject("Knoten " + k.Node.Name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(wurzel, false);
            ShowcaseStyle.Set((RectTransform)go.transform, k.X - _kastenBreite * 0.5f, k.Y,
                              _kastenBreite, KastenHoehe);

            k.Flaeche = go.GetComponent<Image>();
            k.Flaeche.color = Grau;
            k.Flaeche.raycastTarget = false;

            // Rahmen nur am laufenden Blatt: das ist "der Knoten, der gerade arbeitet".
            k.Rahmen = go.AddComponent<Outline>();
            k.Rahmen.effectColor = Color.white;
            k.Rahmen.effectDistance = new Vector2(5f, -5f);
            k.Rahmen.enabled = false;

            var streifen = new GameObject("Letztes Ergebnis", typeof(RectTransform), typeof(Image));
            streifen.transform.SetParent(go.transform, false);
            var sRt = (RectTransform)streifen.transform;
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 0f);
            sRt.pivot = new Vector2(0.5f, 0f);
            sRt.offsetMin = new Vector2(0f, 0f);
            sRt.offsetMax = new Vector2(0f, 12f);
            k.Streifen = streifen.GetComponent<Image>();
            k.Streifen.color = Color.clear;
            k.Streifen.raycastTarget = false;

            k.Art = ShowcaseStyle.Text(go.transform, Art(k.Node), 18f, ShowcaseStyle.Dimmed,
                                       TextAlignmentOptions.Top);
            k.Art.enableWordWrapping = false;
            k.Art.enableAutoSizing = true;
            k.Art.fontSizeMin = 11f;
            k.Art.fontSizeMax = 18f;
            k.Art.raycastTarget = false;
            var artRt = (RectTransform)k.Art.transform;
            artRt.anchorMin = new Vector2(0f, 1f);
            artRt.anchorMax = new Vector2(1f, 1f);
            artRt.pivot = new Vector2(0.5f, 1f);
            artRt.offsetMin = new Vector2(6f, -30f);
            artRt.offsetMax = new Vector2(-6f, -5f);

            k.Name = ShowcaseStyle.Text(go.transform, k.Node.Name, 26f, ShowcaseStyle.TextColor,
                                        TextAlignmentOptions.Center);
            k.Name.enableAutoSizing = true;
            k.Name.fontSizeMin = 16f;
            k.Name.fontSizeMax = 26f;
            k.Name.raycastTarget = false;
            var nameRt = (RectTransform)k.Name.transform;
            nameRt.anchorMin = Vector2.zero;
            nameRt.anchorMax = Vector2.one;
            nameRt.offsetMin = new Vector2(6f, 4f);
            nameRt.offsetMax = new Vector2(-6f, -28f);
        }

        /// <summary>Die Art des Knotens, wie das Modul sie nennt.</summary>
        public static string Art(BtNode n)
        {
            switch (n.Type)
            {
                case "Sequence": return "SEQUENCE";
                case "Fallback": return "FALLBACK";
                case "ReactiveSequence": return "REACTIVE SEQUENCE";
                case "ReactiveFallback": return "REACTIVE FALLBACK";
                case "Wait": return "WAIT";
            }
            switch (n.Kind)
            {
                case BtNodeKind.Condition: return "CONDITION";
                case BtNodeKind.Decorator: return "DECORATOR";
                case BtNodeKind.Control: return "CONTROL";
                default: return "ACTION";
            }
        }

        /// <summary>Schreibt die Kopfzeile ueber dem Baum.</summary>
        public void SetHeader(string text)
        {
            if (_kopf != null && _kopf.text != text) _kopf.text = text;
        }

        /// <summary>Faerbt den Baum nach dem gemeldeten Zustand.</summary>
        public void Refresh(BtStatus status)
        {
            if (_baum?.Root == null) return;

            foreach (Kasten k in _kaesten)
            {
                // Namen gleich, Ausfuehrer egal: Der Zustand kommt ueber den Namen.
                k.Zustand = status != null ? status.Of(k.Node) : BtNodeStatus.Idle;
                Color f = Farbe(k.Zustand, Grau);
                if (k.Flaeche.color != f) k.Flaeche.color = f;

                Color streifen = status != null
                    ? Farbe(status.LastOf(k.Node), Color.clear) : Color.clear;
                if (streifen == Gelb) streifen = Color.clear;
                if (k.Streifen.color != streifen) k.Streifen.color = streifen;

                bool hell = f == Gelb || f == Gruen;
                Color schrift = hell ? Dunkel : ShowcaseStyle.TextColor;
                if (k.Name.color != schrift) k.Name.color = schrift;
                Color art = hell ? Dunkel : ShowcaseStyle.Dimmed;
                if (k.Art.color != art) k.Art.color = art;

                bool arbeitet = k.Zustand == BtNodeStatus.Running && k.Node.Children.Count == 0;
                if (k.Rahmen.enabled != arbeitet) k.Rahmen.enabled = arbeitet;
            }

            foreach (Kante e in _kanten)
            {
                Color f = Farbe(e.Kind.Zustand, KanteGrau);
                if (e.Strich.color != f) e.Strich.color = f;
            }
        }

        private static Color Farbe(BtNodeStatus s, Color leer)
            => s == BtNodeStatus.Running ? Gelb
             : s == BtNodeStatus.Success ? Gruen
             : s == BtNodeStatus.Failure ? Rot
             : leer;
    }
}
