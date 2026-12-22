using System.Collections.Generic;
using System.IO;
using System.Linq;
using SmartXR.Showcase;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Packt die beigelegten Robotermodelle in ein AssetBundle unter
/// <c>Assets/StreamingAssets/roboter/&lt;Plattform&gt;/</c>.
///
/// WANN MAN DAS BRAUCHT, UND WANN NICHT
/// ------------------------------------
/// <b>Nicht</b> fuer den Normalfall. Was unter <see cref="Quelle"/> liegt,
/// also in einem <c>Resources</c>-Ordner, nimmt Unity von selbst in jeden
/// Build mit: PC und Android gleichermassen. Dafuer ist dieses Werkzeug
/// nicht noetig.
///
/// Gebraucht wird es fuer <b>einen</b> Fall: Modelle auf ein <b>fertiges</b>
/// Headset schieben, ohne neu zu bauen. Dann liegt das Bundle unter
/// <c>persistentDataPath</c>, und <see cref="ShowcaseRobots"/> sieht dort
/// zuerst nach.
///
/// WARUM EIN BUNDLE UND NICHT EINFACH DATEIEN
/// ------------------------------------------
/// Was unter <c>StreamingAssets</c> oder auf der Platte liegt, importiert
/// Unity nicht. Ein Prefab ist dort kein Prefab, sondern Text. Ladbar ist
/// nur, was vorher gebaut wurde, und das ist ein AssetBundle.
///
/// WARUM JE PLATTFORM EINES
/// ------------------------
/// Ein Bundle ist plattformgebunden. Eines fuer Windows laedt auf Android
/// nicht, und der Fehler sieht dort aus wie eine kaputte Datei. Deshalb nennt
/// der Ordner die Plattform, und gebaut wird fuer das <b>aktive</b> Ziel:
/// Alles andere waere eine stille Annahme darueber, was gleich gebaut wird.
/// </summary>
public static class SmartXrRoboterBundle
{
    /// <summary>
    /// Wo die importierten Modelle liegen. Gitignoriert, deshalb nicht
    /// vorhanden, solange niemand etwas geholt hat.
    ///
    /// Dass der Ordner <c>Resources/roboter</c> heisst, ist der eigentliche
    /// Trick: Von dort laedt die Schau <b>ohne</b> dieses Werkzeug, im
    /// Editor und in jedem Build gleich. Das Bundle braucht nur, wer Modelle
    /// nachtraeglich auf ein fertiges Headset schieben will.
    /// </summary>
    public const string Quelle = "Assets/SmartXR.Showcase.Robots/Resources/" + ShowcaseRobots.Folder;

    private const string Ziel = "Assets/StreamingAssets/" + ShowcaseRobots.Folder;

    [MenuItem("SMART-XR/Roboter/Bundle bauen")]
    public static void Bauen()
    {
        if (!Directory.Exists(Quelle))
        {
            Debug.LogWarning($"[Roboter] {Quelle} gibt es nicht. Erst Modelle holen "
                             + "und importieren; docs/Roboter-holen.md beschreibt es.");
            return;
        }

        string[] prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { Quelle })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".prefab"))
            .OrderBy(p => p)
            .ToArray();

        if (prefabs.Length == 0)
        {
            Debug.LogWarning($"[Roboter] Keine Prefabs unter {Quelle}. "
                             + "Der URDF-Importer legt sie dort ab, wenn man ihn "
                             + "aus diesem Ordner heraus aufruft.");
            return;
        }

        string plattform = PlatformFolder(EditorUserBuildSettings.activeBuildTarget);
        string ordner = $"{Ziel}/{plattform}";
        Directory.CreateDirectory(ordner);

        var bauplan = new AssetBundleBuild
        {
            assetBundleName = ShowcaseRobots.BundleName,
            assetNames = prefabs,
        };

        AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
            ordner,
            new[] { bauplan },
            BuildAssetBundleOptions.ChunkBasedCompression,
            EditorUserBuildSettings.activeBuildTarget);

        if (manifest == null)
        {
            Debug.LogError("[Roboter] Der Bundlebau ist fehlgeschlagen. "
                           + "Die Ursache steht weiter oben in der Konsole.");
            return;
        }

        AssetDatabase.Refresh();

        var bericht = new List<string>
        {
            $"[Roboter] Bundle gebaut: {ordner}/{ShowcaseRobots.BundleName}",
            $"  Plattform: {EditorUserBuildSettings.activeBuildTarget} -> Ordner '{plattform}'",
            $"  {prefabs.Length} Modelle:",
        };
        bericht.AddRange(prefabs.Select(p => "    " + Path.GetFileNameWithoutExtension(p)));
        bericht.Add("  Ab jetzt geht es mit in den Build. Fuer ein fertiges Geraet "
                    + "stattdessen nach <persistentDataPath>/" + ShowcaseRobots.Folder
                    + "/" + plattform + "/ schieben.");

        Debug.Log(string.Join("\n", bericht));
    }

    /// <summary>
    /// Dieselben Ordnernamen, die <see cref="ShowcaseRobots.PlatformFolder"/>
    /// zur Laufzeit erwartet. Die beiden muessen zusammenpassen, sonst sucht
    /// der Lader an einer Stelle, an der nichts liegt.
    /// </summary>
    private static string PlatformFolder(BuildTarget ziel)
    {
        switch (ziel)
        {
            case BuildTarget.Android:
                return "Android";
            case BuildTarget.StandaloneOSX:
                return "macOS";
            case BuildTarget.StandaloneLinux64:
                return "Linux";
            default:
                return "Windows";
        }
    }

    /// <summary>Einstieg fuer den Stapelbetrieb: <c>-executeMethod</c>.</summary>
    public static void BauenUndBeenden()
    {
        Bauen();
        AssetDatabase.SaveAssets();
    }
}
