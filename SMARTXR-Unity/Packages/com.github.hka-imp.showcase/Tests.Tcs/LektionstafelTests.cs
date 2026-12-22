using NUnit.Framework;
using TeachingContentSystem.Runtime.Core;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tcs.Tests
{
    /// <summary>
    /// Die Lektionstafel als Bauteil: Kapitel laden, Sprache wechseln und
    /// die Folie behalten, am Ende ohne Umlauf stehen bleiben. Gelesen wird
    /// aus einem Vorrat im Speicher (<see cref="LessonSources.Override"/>),
    /// nicht aus Dateien des Projekts.
    /// </summary>
    public class LektionstafelTests
    {
        private const string Datei = "Tests/kapitel.json";
        private GameObject go;
        private string spracheVorher;
        private bool umlaufVorher;

        private static string Kapitel(string name, params string[] titel)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"chapter\":\"").Append(name).Append("\",\"blocks\":[");
            for (int i = 0; i < titel.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"type\":\"Slide\",\"data\":{\"title\":\"").Append(titel[i])
                  .Append("\",\"text\":[\"a\",\"b\"]}}");
            }
            sb.Append(",{\"type\":\"Quiz\",\"data\":{}}]}");
            return sb.ToString();
        }

        [SetUp]
        public void Anlegen()
        {
            // Laeuft im Play Mode: ShowcaseStyle raeumt beim Bau mit
            // Object.Destroy auf, was im Edit Mode als Fehler gemeldet wird.
            spracheVorher = TcsLanguage.Current;
            umlaufVorher = TcsSettings.WrapAtEnd;
            TcsLanguage.Set("en");
            TcsSettings.WrapAtEnd = false;
            var vorrat = new MemorySource("Test");
            vorrat.Set(Datei, Kapitel("Inverse kinematics", "One", "Two", "Three"));
            vorrat.Set(LessonSources.Variant(Datei, "de"), Kapitel("Inverse Kinematik", "Eins", "Zwei", "Drei"));
            LessonSources.Override = new ContentResolver(vorrat);
        }

        [TearDown]
        public void Aufraeumen()
        {
            if (go != null) Object.Destroy(go);
            LessonSources.Override = null;
            TcsSettings.WrapAtEnd = umlaufVorher;
            TcsLanguage.Set(spracheVorher);
        }

        private LessonBoard Tafel(string datei)
        {
            go = new GameObject("Tafel");
            LessonBoard t = go.AddComponent<LessonBoard>();
            t.ChapterFile = datei;
            t.Build();
            return t;
        }

        [Test]
        public void KapitelLaden()
        {
            LessonBoard t = Tafel(Datei);
            Assert.IsNotNull(t.Board);
            Assert.AreEqual("Inverse kinematics", t.ChapterName);
            Assert.AreEqual(3, t.SlideCount, "Nur Folien, kein Quiz.");
            Assert.AreEqual("One", t.SlideTitle);
        }

        [Test]
        public void FehlendesKapitelSagtEs()
        {
            LessonBoard t = Tafel("Tests/gibt-es-nicht.json");
            Assert.AreEqual(1, t.SlideCount);
            Assert.AreEqual("Chapter not available", t.SlideTitle);
        }

        [Test]
        public void SpracheWechselnBehaeltDieFolie()
        {
            LessonBoard t = Tafel(Datei);
            t.Next();
            Assert.AreEqual("Two", t.SlideTitle);
            t.ToggleLanguage();
            Assert.AreEqual("de", TcsLanguage.Current, "Global umgestellt.");
            Assert.AreEqual("de", t.Language);
            Assert.AreEqual("Zwei", t.SlideTitle, "Dieselbe Folie, andere Sprache.");
            Assert.AreEqual("Inverse Kinematik", t.ChapterName);
        }

        [Test]
        public void EndeOhneUmlauf()
        {
            LessonBoard t = Tafel(Datei);
            Assert.IsFalse(t.CanPrevious, "Auf der ersten Folie kein Zurueck.");
            t.Previous();
            Assert.AreEqual(0, t.SlideIndex);
            t.Next();
            t.Next();
            Assert.AreEqual(2, t.SlideIndex);
            Assert.IsFalse(t.CanNext, "Auf der letzten Folie kein Weiter.");
            t.Next();
            Assert.AreEqual(2, t.SlideIndex, "Bleibt stehen.");

            TcsSettings.WrapAtEnd = true;
            Assert.IsTrue(t.CanNext);
            t.Next();
            Assert.AreEqual(0, t.SlideIndex, "Mit Umlauf wieder vorn.");
        }
    }
}
