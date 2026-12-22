using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Stellt Materialien der alten Renderpipeline auf URP um.
///
/// Der URDF-Datensatz bringt Materialien mit, die auf dem Standard-Shader
/// beruhen. In URP gibt es den nicht — solche Materialien erscheinen
/// magenta. Betroffen waren 70 der 229 Roboter, darunter der UR5 aus
/// unserer Auslieferung.
///
/// <b>Warum als Werkzeug und nicht als Reparatur im Datensatz:</b> Die
/// Materialien liegen unter <c>Assets/Robots/repo</c>, also im geklonten
/// Datensatz, der nicht im Repo liegt. Eine Änderung dort wäre nach dem
/// nächsten Klonen verschwunden. Dieses Werkzeug gehört dagegen zum
/// Projekt und lässt sich jederzeit erneut laufen lassen — am besten gleich
/// nach dem Import.
/// </summary>
public static class SmartXrMaterialUpgrade
{
    private const string SearchFolder = "Assets/Robots";

    /// <summary>Welche Eigenschaft der alten Welt welcher neuen entspricht.</summary>
    private static readonly (string from, string to)[] ColorMap =
    {
        ("_Color", "_BaseColor"),
        ("_EmissionColor", "_EmissionColor")
    };

    private static readonly (string from, string to)[] TextureMap =
    {
        ("_MainTex", "_BaseMap"),
        ("_BumpMap", "_BumpMap"),
        ("_OcclusionMap", "_OcclusionMap")
    };

    private static readonly (string from, string to)[] FloatMap =
    {
        ("_Metallic", "_Metallic"),
        ("_Glossiness", "_Smoothness"),
        ("_BumpScale", "_BumpScale")
    };

    /// <summary>
    /// Der eigentliche Hebel: Viele Materialien stecken in den Modelldateien
    /// (.dae aus dem Datensatz) und sind dort nicht aenderbar. Unity legt sie
    /// beim Import an — mit dem Standard-Shader, wenn der Importeur im alten
    /// Modus steht. Umgestellt auf "ueber die Materialbeschreibung" erzeugt
    /// er Materialien fuer die aktive Renderpipeline, also URP.
    ///
    /// Das betrifft nur den geklonten Datensatz, der nicht im Repo liegt —
    /// deshalb gehoert dieser Schritt nach jedem frischen Klonen ausgefuehrt.
    /// </summary>
    [MenuItem("Tools/SMART-XR/Modelle fuer URP neu importieren")]
    public static void FixModelImporters()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { SearchFolder });
        var touched = new List<string>();

        try
        {
            AssetDatabase.StartAssetEditing();

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;

                if (importer.materialImportMode == ModelImporterMaterialImportMode.ImportViaMaterialDescription)
                    continue;
                if (importer.materialImportMode == ModelImporterMaterialImportMode.None)
                    continue;   // Modelle ohne eigene Materialien in Ruhe lassen

                if (EditorUtility.DisplayCancelableProgressBar("Modelle fuer URP",
                        Path.GetFileName(path), (float)i / guids.Length))
                    break;

                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.SaveAndReimport();
                touched.Add(path);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.Refresh();
        Debug.Log($"[Materialien] {touched.Count} Modelldateien neu importiert " +
                  $"(von {guids.Length} geprueften).");
    }

    public static void FixModelImportersBatch() => FixModelImporters();

    /// <summary>
    /// Loest die in Modelldateien eingebetteten Materialien heraus und stellt
    /// sie auf URP um.
    ///
    /// Collada-Dateien (.dae) bringen eigene Materialien mit. Unity legt sie
    /// beim Import im Modell selbst an, wo sie sich nicht aendern lassen —
    /// und beim Umweg ueber die Materialbeschreibung greift fuer Collada
    /// keine URP-Zuordnung, es bleibt beim Standard-Shader. Deshalb werden
    /// sie hier zu eigenen Dateien gemacht (der Importeur legt sie neben das
    /// Modell) und anschliessend umgestellt.
    /// </summary>
    [MenuItem("Tools/SMART-XR/Eingebettete Materialien herausloesen und umstellen")]
    public static void ExtractAndUpgrade()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { SearchFolder });
        var extracted = new List<string>();

        try
        {
            AssetDatabase.StartAssetEditing();

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;
                if (importer.materialLocation == ModelImporterMaterialLocation.External) continue;
                if (!HasLegacyEmbeddedMaterial(path)) continue;

                if (EditorUtility.DisplayCancelableProgressBar("Materialien herausloesen",
                        Path.GetFileName(path), (float)i / guids.Length))
                    break;

                importer.materialLocation = ModelImporterMaterialLocation.External;
                importer.SaveAndReimport();
                extracted.Add(path);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.Refresh();
        Debug.Log($"[Materialien] {extracted.Count} Modelle mit eingebetteten Materialien herausgeloest.");

        // Jetzt liegen sie als eigene Dateien vor und lassen sich umstellen.
        Upgrade(dryRun: false);
    }

    public static void ExtractAndUpgradeBatch() => ExtractAndUpgrade();

    private static bool HasLegacyEmbeddedMaterial(string modelPath)
    {
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
        {
            if (asset is Material m && m.shader != null && NeedsUpgrade(m.shader.name))
                return true;
        }
        return false;
    }

    [MenuItem("Tools/SMART-XR/Materialien auf URP umstellen")]
    public static void Run() => Upgrade(dryRun: false);

    [MenuItem("Tools/SMART-XR/Materialien pruefen (ohne Aenderung)")]
    public static void Check() => Upgrade(dryRun: true);

    public static void RunBatch() => Upgrade(dryRun: false);

    private static void Upgrade(bool dryRun)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null)
        {
            Debug.LogError("[Materialien] URP-Shader nicht gefunden. Laeuft das Projekt auf URP?");
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { SearchFolder });
        var changed = new List<string>();
        var untouched = new Dictionary<string, int>();

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null || material.shader == null) continue;

            string shaderName = material.shader.name;
            if (!NeedsUpgrade(shaderName))
            {
                untouched[shaderName] = untouched.TryGetValue(shaderName, out int n) ? n + 1 : 1;
                continue;
            }

            if (EditorUtility.DisplayCancelableProgressBar("Materialien auf URP",
                    Path.GetFileName(path), (float)i / guids.Length))
                break;

            if (!dryRun) Convert(material, lit);
            changed.Add(path);
        }

        EditorUtility.ClearProgressBar();

        if (!dryRun && changed.Count > 0)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        var log = new StringBuilder();
        log.AppendLine(dryRun
            ? $"[Materialien] {changed.Count} von {guids.Length} wuerden umgestellt."
            : $"[Materialien] {changed.Count} von {guids.Length} umgestellt.");

        foreach (var kv in untouched)
            log.AppendLine($"  unveraendert: {kv.Value}x {kv.Key}");

        for (int i = 0; i < changed.Count && i < 10; i++)
            log.AppendLine("  " + changed[i]);
        if (changed.Count > 10) log.AppendLine($"  ... und {changed.Count - 10} weitere");

        Debug.Log(log.ToString());
    }

    private static bool NeedsUpgrade(string shaderName)
        => shaderName == "Standard" ||
           shaderName.StartsWith("Standard (") ||
           shaderName.StartsWith("Legacy Shaders/") ||
           shaderName == "Diffuse" ||
           shaderName == "Specular";

    /// <summary>
    /// Uebernimmt Farbe, Texturen und Kennwerte in die URP-Entsprechungen.
    /// Was es drueben nicht gibt, faellt weg — bei den Materialien aus dem
    /// Datensatz ist das nichts Wesentliches, sie sind meist einfarbig.
    /// </summary>
    private static void Convert(Material material, Shader lit)
    {
        var colors = new Dictionary<string, Color>();
        var textures = new Dictionary<string, Texture>();
        var floats = new Dictionary<string, float>();
        bool transparent = material.shader.name.Contains("Transparent");

        foreach (var (from, to) in ColorMap)
            if (material.HasProperty(from)) colors[to] = material.GetColor(from);

        foreach (var (from, to) in TextureMap)
            if (material.HasProperty(from)) textures[to] = material.GetTexture(from);

        foreach (var (from, to) in FloatMap)
            if (material.HasProperty(from)) floats[to] = material.GetFloat(from);

        material.shader = lit;

        foreach (var kv in colors)
            if (material.HasProperty(kv.Key)) material.SetColor(kv.Key, kv.Value);
        foreach (var kv in textures)
            if (kv.Value != null && material.HasProperty(kv.Key)) material.SetTexture(kv.Key, kv.Value);
        foreach (var kv in floats)
            if (material.HasProperty(kv.Key)) material.SetFloat(kv.Key, kv.Value);

        // Durchsichtige Materialien brauchen in URP eine eigene Einstellung,
        // sonst werden sie deckend gezeichnet.
        bool needsAlpha = transparent ||
                          (colors.TryGetValue("_BaseColor", out Color c) && c.a < 0.99f);
        if (needsAlpha)
        {
            material.SetFloat("_Surface", 1f);           // transparent
            material.SetFloat("_Blend", 0f);             // Alpha
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }

        EditorUtility.SetDirty(material);
    }
}
