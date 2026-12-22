using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using TeachingContentSystem.Runtime.Core;
using UnityEngine;

/// <summary>
/// Prüft die Sprachfassungen der Kursinhalte.
///
/// Übersetzt wird je Datei: Neben <c>kapitel.json</c> liegt
/// <c>kapitel.de.json</c>. Das ist bequem für Übersetzer, hat aber eine
/// Schwäche — die beiden Fassungen können auseinanderlaufen, ohne dass es
/// jemand merkt. Genau davor schützen diese Tests.
/// </summary>
public class TcsLanguageTests
{
    private static string ContentRoot =>
        Path.Combine(Application.streamingAssetsPath, "TCS", "FinalScenes");

    private static IEnumerable<string> TranslatedChapters()
        => Directory.Exists(ContentRoot)
            ? Directory.GetFiles(ContentRoot, "*.de.json", SearchOption.AllDirectories)
            : System.Array.Empty<string>();

    [Test]
    public void VariantPathCarriesTheLanguageCode()
    {
        string variant = TcsLanguage.Variant(Path.Combine("kurs", "kapitel.json"), "de");

        Assert.AreEqual("kapitel.de.json", Path.GetFileName(variant));
        Assert.AreEqual("kurs", Path.GetFileName(Path.GetDirectoryName(variant)));
    }

    [Test]
    public void EveryTranslationHasAnOriginal()
    {
        foreach (string translated in TranslatedChapters())
        {
            string original = translated.Replace(".de.json", ".json");
            Assert.IsTrue(File.Exists(original),
                $"Übersetzung ohne Grundfassung: {Path.GetFileName(translated)}");
        }
    }

    /// <summary>
    /// Gleiche Bausteine in gleicher Reihenfolge. Sonst springt der Kurs
    /// beim Sprachwechsel an eine andere Stelle — oder verliert Inhalte.
    /// </summary>
    [Test]
    public void TranslationsKeepTheSameBlocks()
    {
        int checkedFiles = 0;

        foreach (string translated in TranslatedChapters())
        {
            string original = translated.Replace(".de.json", ".json");
            if (!File.Exists(original)) continue;

            List<string> Ids(string path) =>
                (JObject.Parse(File.ReadAllText(path))["blocks"] as JArray)
                ?.Select(b => (string)b["id"]).ToList() ?? new List<string>();

            List<string> Types(string path) =>
                (JObject.Parse(File.ReadAllText(path))["blocks"] as JArray)
                ?.Select(b => (string)b["type"]).ToList() ?? new List<string>();

            string name = Path.GetFileName(translated);
            CollectionAssert.AreEqual(Ids(original), Ids(translated),
                $"{name}: andere Bausteine oder andere Reihenfolge als in der Grundfassung");
            CollectionAssert.AreEqual(Types(original), Types(translated),
                $"{name}: andere Bausteinarten als in der Grundfassung");
            checkedFiles++;
        }

        Assert.Greater(checkedFiles, 0, "keine Übersetzung gefunden — liegt sie am richtigen Ort?");
    }

    /// <summary>
    /// Das Kapitel zur Fünfachs-Kinematik soll es in beiden Sprachen geben;
    /// es erklärt, was die Vorschau in der Szene zeigt.
    /// </summary>
    [Test]
    public void TheFiveAxisChapterExistsInBothLanguages()
    {
        string chapter = Path.Combine(ContentRoot, "scene3_robot_mechanics", "chapters", "five_axis_arm.json");

        Assert.IsTrue(File.Exists(chapter), "englische Fassung fehlt");
        Assert.IsTrue(File.Exists(TcsLanguage.Variant(chapter, "de")), "deutsche Fassung fehlt");

        string course = File.ReadAllText(Path.Combine(ContentRoot, "scene3_robot_mechanics", "course.json"));
        StringAssert.Contains("five_axis_arm.json", course, "Kapitel ist nicht in der Gliederung eingetragen");
    }
}
