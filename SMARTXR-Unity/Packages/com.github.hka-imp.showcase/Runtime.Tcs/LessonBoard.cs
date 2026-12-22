using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TeachingContentSystem.Runtime.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.Showcase.Tcs
{
    /// <summary>
    /// Eine Lektionstafel: zeigt ein TCS-Kapitel Folie fuer Folie, folgt der
    /// globalen Sprache (<see cref="TcsLanguage"/>) und blaettert ohne
    /// Umlauf, solange <see cref="TcsSettings.WrapAtEnd"/> aus ist.
    ///
    /// Bis zum 02.12. war das die innere Klasse <c>Lektion</c> von
    /// <c>ShowcaseLessons</c> (Assembly-CSharp) und fand ihr Kapitel ueber
    /// den Namen der Stand-Wurzel. Jetzt ist sie ein Bauteil mit einem Feld
    /// <see cref="ChapterFile"/>, als Prefab <c>LessonBoard.prefab</c> in
    /// jeder Szene benutzbar, und die Schau setzt sie an ihre Staende.
    ///
    /// Gelesen wird ueber <see cref="LessonSources"/>: im Editor aus Assets,
    /// im Spieler aus dem beim Start gelesenen Vorrat in StreamingAssets,
    /// davor ein Ordner auf dem Geraet.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Showcase/Lesson board")]
    public sealed class LessonBoard : MonoBehaviour
    {
        [Tooltip("Chapter file relative to Assets (in a player: relative to StreamingAssets/" + LessonSources.StreamingFolder + ").")]
        public string ChapterFile = "";

        [Tooltip("Build the board in Start. Off when a script builds it itself.")]
        public bool BuildOnStart = true;

        /// <summary>Die Flaeche der Tafel, oder null vor <see cref="Build"/>.</summary>
        public Canvas Board { get; private set; }

        /// <summary>Name des Kapitels, wie es die Datei nennt.</summary>
        public string ChapterName { get; private set; } = "";

        /// <summary>Die gezeigte Sprache.</summary>
        public string Language { get; private set; } = TcsLanguage.Fallback;

        /// <summary>Zahl der Folien (mindestens eine, notfalls die Fehlerfolie).</summary>
        public int SlideCount => folien.Count;

        /// <summary>Die gezeigte Folie, ab 0.</summary>
        public int SlideIndex => folie;

        /// <summary>Titel der gezeigten Folie.</summary>
        public string SlideTitle => folien.Count > 0 ? folien[folie].Titel : "";

        /// <summary>Ob "Next" gerade etwas tut.</summary>
        public bool CanNext => folien.Count > 0 && (Umlauf || folie < folien.Count - 1);

        /// <summary>Ob "Previous" gerade etwas tut.</summary>
        public bool CanPrevious => folien.Count > 0 && (Umlauf || folie > 0);

        private bool Umlauf => TcsSettings.WrapAtEnd && folien.Count > 1;

        private struct Folie
        {
            public string Titel;
            public string Text;
        }

        private TextMeshProUGUI kopf;
        private TextMeshProUGUI folientitel;
        private TextMeshProUGUI text;
        private TextMeshProUGUI zaehler;
        private Button sprachKnopf;
        private Button zurueck;
        private Button weiter;
        private ScrollRect rolle;
        private List<Folie> folien = new List<Folie>();
        private int folie;
        private bool angemeldet;

        private void Start()
        {
            if (BuildOnStart) Build();
        }

        private void OnDestroy()
        {
            if (angemeldet) TcsLanguage.Changed -= SpracheGewechselt;
            angemeldet = false;
        }

        /// <summary>Baut die Flaeche und laedt das Kapitel. Baut nur einmal.</summary>
        public void Build()
        {
            if (Board != null) return;

            Canvas tafel = ShowcaseStyle.Surface(transform, "Lektion",
                ShowcaseStyle.PanelWidth * ShowcaseStyle.UnitsPerMeter,
                ShowcaseStyle.PanelHeight * ShowcaseStyle.UnitsPerMeter);
            tafel.transform.localPosition = Vector3.zero;
            tafel.transform.localRotation = Quaternion.identity;
            Board = tafel;

            var inhalt = new GameObject("Inhalt", typeof(RectTransform));
            inhalt.transform.SetParent(tafel.transform, false);
            ShowcaseStyle.Fill((RectTransform)inhalt.transform, ShowcaseStyle.PanelPadding);

            kopf = ShowcaseStyle.Text(inhalt.transform, "", ShowcaseStyle.FontSmall, ShowcaseStyle.Accent);
            Oben(kopf, 0f, 40f);

            folientitel = ShowcaseStyle.Text(inhalt.transform, "", ShowcaseStyle.FontHeading, ShowcaseStyle.TextColor);
            folientitel.textWrappingMode = TextWrappingModes.NoWrap;
            folientitel.enableAutoSizing = true;
            folientitel.fontSizeMax = ShowcaseStyle.FontHeading;
            folientitel.fontSizeMin = 30f;
            folientitel.overflowMode = TextOverflowModes.Ellipsis;
            Oben(folientitel, 45f, 80f);

            rolle = ShowcaseStyle.ScrollArea(inhalt.transform, out RectTransform rollInhalt);
            var rolleRt = (RectTransform)rolle.transform;
            rolleRt.anchorMin = Vector2.zero;
            rolleRt.anchorMax = Vector2.one;
            rolleRt.offsetMin = new Vector2(0f, 115f);
            rolleRt.offsetMax = new Vector2(0f, -135f);
            text = ShowcaseStyle.Text(rollInhalt, "", ShowcaseStyle.FontBody, ShowcaseStyle.TextColor);

            // Die Knoepfe unten: zurueck, weiter, Sprache, dazu der Zaehler.
            zurueck = ShowcaseStyle.MakeButton(inhalt.transform, "Previous", Previous);
            Unten(zurueck, 0f, 250f);
            weiter = ShowcaseStyle.MakeButton(inhalt.transform, "Next", Next);
            Unten(weiter, 265f, 250f);
            sprachKnopf = ShowcaseStyle.MakeButton(inhalt.transform, "Deutsch", ToggleLanguage);
            Unten(sprachKnopf, 670f, 250f);
            zaehler = ShowcaseStyle.Text(inhalt.transform, "", ShowcaseStyle.FontSmall,
                                         ShowcaseStyle.Dimmed, TextAlignmentOptions.Center);
            var zRt = (RectTransform)zaehler.transform;
            zRt.anchorMin = new Vector2(0f, 0f);
            zRt.anchorMax = new Vector2(0f, 0f);
            zRt.pivot = new Vector2(0f, 0f);
            zRt.anchoredPosition = new Vector2(530f, 20f);
            zRt.sizeDelta = new Vector2(130f, 60f);

            TcsLanguage.Changed += SpracheGewechselt;
            angemeldet = true;

            Language = TcsLanguage.Current;
            KnopfBeschriften();
            Reload();
        }

        /// <summary>Eine Folie weiter; am Ende nur mit Umlauf.</summary>
        public void Next() => Blaettern(+1);

        /// <summary>Eine Folie zurueck; am Anfang nur mit Umlauf.</summary>
        public void Previous() => Blaettern(-1);

        /// <summary>Stellt die globale Sprache um (fuer alle Tafeln).</summary>
        public void ToggleLanguage() => TcsLanguage.Set(Language == "de" ? "en" : "de");

        private static void Oben(TextMeshProUGUI t, float von, float hoehe)
        {
            var rt = (RectTransform)t.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(0f, -(von + hoehe));
            rt.offsetMax = new Vector2(0f, -von);
        }

        private static void Unten(Button knopf, float x, float breite)
        {
            var rt = (RectTransform)knopf.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(breite, ShowcaseStyle.ButtonHeight);
        }

        /// <summary>Folgt TcsLanguage.Changed und behaelt die Folie.</summary>
        private void SpracheGewechselt()
        {
            if (kopf == null) return;
            string neu = TcsLanguage.Current;
            if (neu == Language) return;
            Language = neu;
            KnopfBeschriften();
            int merken = folie;
            Reload();
            folie = Mathf.Clamp(merken, 0, Mathf.Max(0, folien.Count - 1));
            Zeigen();
        }

        private void KnopfBeschriften()
            => ShowcaseStyle.SetButtonLabel(sprachKnopf, Language == "de" ? "English" : "Deutsch");

        private void Blaettern(int schritt)
        {
            if (folien.Count == 0) return;
            int ziel = folie + schritt;
            if (ziel < 0 || ziel >= folien.Count)
            {
                if (!TcsSettings.WrapAtEnd) return;
                ziel = (ziel % folien.Count + folien.Count) % folien.Count;
            }
            folie = ziel;
            Zeigen();
        }

        /// <summary>
        /// Graut einen Knopf aus oder macht ihn bedienbar; die Beschriftung
        /// wird mitgedimmt, damit man den Zustand auch aus zwei Metern sieht.
        /// </summary>
        private static void Bedienbar(Button knopf, bool an)
        {
            if (knopf == null) return;
            knopf.interactable = an;
            var beschriftung = knopf.GetComponentInChildren<TextMeshProUGUI>(true);
            if (beschriftung != null)
            {
                Color farbe = an ? ShowcaseStyle.TextColor : ShowcaseStyle.Dimmed;
                farbe.a = an ? 1f : 0.45f;
                beschriftung.color = farbe;
            }
        }

        /// <summary>Liest das Kapitel in der gezeigten Sprache neu, ab der ersten Folie.</summary>
        public void Reload()
        {
            folien = new List<Folie>();
            folie = 0;
            string inhalt = null;
            if (string.IsNullOrEmpty(ChapterFile))
            {
                ChapterName = "Lesson";
                folien.Add(new Folie { Titel = "No chapter", Text = "This board has no chapter file set (LessonBoard.ChapterFile)." });
                Zeigen();
                return;
            }
            if (!LessonSources.Resolver.TryRead(ChapterFile, Language, out inhalt, out _, out _))
                inhalt = null;

            if (inhalt == null)
            {
                ChapterName = "Lesson";
                folien.Add(new Folie
                {
                    Titel = "Chapter not available",
                    Text = "The chapter file was not found"
                           + (Application.isEditor ? " in the project's Assets folder" : " in this build")
                           + ".\n\n" + ChapterFile,
                });
                Zeigen();
                return;
            }

            try
            {
                JObject wurzel = JObject.Parse(inhalt);
                ChapterName = (string)wurzel["chapter"] ?? "Lesson";
                foreach (JToken block in wurzel["blocks"] ?? new JArray())
                {
                    if ((string)block["type"] != "Slide") continue;
                    JToken daten = block["data"];
                    if (daten == null) continue;
                    JToken rohtext = daten["text"];
                    string textzeilen = rohtext is JArray zeilen
                        ? string.Join("\n\n", zeilen.ToObject<List<string>>())
                        : (string)rohtext ?? "";
                    folien.Add(new Folie { Titel = (string)daten["title"] ?? "", Text = textzeilen });
                }
            }
            catch (System.Exception e)
            {
                ChapterName = "Lesson";
                folien.Add(new Folie { Titel = "Chapter not readable", Text = e.Message });
            }

            if (folien.Count == 0)
                folien.Add(new Folie { Titel = "No slides", Text = "This chapter has no slides." });
            Zeigen();
        }

        private void Zeigen()
        {
            if (folien.Count == 0 || kopf == null) return;
            Folie f = folien[folie];
            kopf.text = ChapterName;
            folientitel.text = f.Titel;
            text.text = f.Text;
            zaehler.text = $"{folie + 1} / {folien.Count}";
            if (rolle != null) rolle.verticalNormalizedPosition = 1f;
            Bedienbar(zurueck, CanPrevious);
            Bedienbar(weiter, CanNext);
        }
    }
}
