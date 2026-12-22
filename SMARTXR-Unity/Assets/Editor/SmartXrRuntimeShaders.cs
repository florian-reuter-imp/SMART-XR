using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Haelt die Shader im Build, die der Laufzeitcode nur ueber ihren Namen
/// sucht.
///
/// WAS SCHIEFGING
/// --------------
/// Befund aus dem Windows-Player am 23.11.: Dreibeine wieder im Roboter
/// versteckt, der Griff am SO-101 rosa, im Editor beides richtig. Der Grund
/// ist eine Eigenheit von <c>Shader.Find</c>: Im Editor findet es jeden
/// Shader des Projekts, im Player nur die mitgebauten. Mitgebaut wird ein
/// Shader, wenn ein Material einer Szene ihn benutzt, wenn er in einem
/// Resources-Ordner liegt oder wenn er in den Always Included Shaders steht.
/// Unsere Laufzeitmaterialien (Dreibeine, Beschriftungen, Griffe, Bahnlinien)
/// entstehen im Code; ihr Shader stand in keiner dieser Listen.
///
/// WARUM MATERIALIEN IN EINEM RESOURCES-ORDNER
/// -------------------------------------------
/// Drei Wege waren moeglich:
///
/// 1. <b>Always Included Shaders.</b> Nimmt jede Variante eines Shaders mit.
///    Fuer URP Lit und Unlit sind das Tausende; Bauzeit und Groesse, gerade
///    fuer die Quest, wuerden spuerbar wachsen.
/// 2. <b>Den Shader selbst in einen Resources-Ordner.</b> Geht nur fuer
///    eigene Shader: <c>SmartXR/Overlay</c> liegt deshalb seit heute in
///    robotkinematics unter Runtime.Visuals/Resources.
/// 3. <b>Ein Material je Shader in einem Resources-Ordner.</b> Haelt den
///    Shader im Build, und zwar mit genau den Schaltern, die das Material
///    traegt. Das braucht der durchscheinende Fall: URP Unlit kennt
///    <c>_SURFACE_TYPE_TRANSPARENT</c> nur als shader_feature, also nur,
///    wenn ein Material ihn benutzt.
///
/// Fuer fremde Shader (URP, TextMeshPro) also Weg 3. Die Materialien liegen
/// in <see cref="Ordner"/>, bei den Rendereinstellungen, weil sie zur
/// Pipeline des Projekts gehoeren und nicht in ein Paket: Das Paket
/// robotkinematics verspricht, mit jeder Pipeline zu laufen, und wuerde mit
/// einem URP-Material dieses Versprechen brechen.
///
/// Dieses Skript legt die Materialien an (Menue, oder von selbst vor jedem
/// Build, falls eines fehlt). Sie sind eingecheckt; im Normalfall tut der
/// Build-Schritt also nichts ausser einer Zeile im Log.
/// </summary>
public sealed class SmartXrRuntimeShaders : IPreprocessBuildWithReport
{
    public const string Ordner = "Assets/Settings/Resources/SmartXR.RuntimeShaders";

    /// <summary>Ein Material, das einen Shader im Build haelt.</summary>
    public readonly struct Halter
    {
        public readonly string Datei;
        public readonly string Shader;
        public readonly bool Durchscheinend;

        public Halter(string datei, string shader, bool durchscheinend = false)
        {
            Datei = datei;
            Shader = shader;
            Durchscheinend = durchscheinend;
        }
    }

    /// <summary>
    /// Was der Laufzeitcode mit Namen sucht und nicht selbst mitbringt.
    /// VisualMaterial (Unlit deckend und durchscheinend), TargetGripperShape
    /// (Lit), FrameDrawer, WaypointLabels, PathBranchPlanner und
    /// ConventionView (TextMeshPro obenauf).
    /// </summary>
    public static readonly Halter[] Halterliste =
    {
        new Halter("URP Unlit.mat", "Universal Render Pipeline/Unlit"),
        new Halter("URP Unlit Transparent.mat", "Universal Render Pipeline/Unlit", true),
        new Halter("URP Lit.mat", "Universal Render Pipeline/Lit"),
        new Halter("TMP Distance Field Overlay.mat", "TextMeshPro/Distance Field Overlay"),
    };

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        List<string> neu = Anlegen();
        Debug.Log("[Build] Runtime shaders held by materials in " + Ordner
                  + (neu.Count == 0 ? ", all present." : ", created: " + string.Join(", ", neu)));
    }

    [MenuItem("SMART-XR/Build/Create runtime shader materials")]
    public static void AusDemMenue()
    {
        List<string> neu = Anlegen();
        Debug.Log(neu.Count == 0
            ? "[SmartXrRuntimeShaders] All runtime shader materials are present."
            : "[SmartXrRuntimeShaders] Created: " + string.Join(", ", neu));
    }

    /// <summary>Legt fehlende Materialien an und gibt ihre Namen zurueck.</summary>
    public static List<string> Anlegen()
    {
        var neu = new List<string>();
        OrdnerAnlegen(Ordner);

        foreach (Halter h in Halterliste)
        {
            string pfad = Ordner + "/" + h.Datei;
            if (AssetDatabase.LoadAssetAtPath<Material>(pfad) != null) continue;

            Shader shader = Shader.Find(h.Shader);
            if (shader == null)
            {
                // Ein Projekt ohne URP oder ohne TextMeshPro: Dann sucht der
                // Laufzeitcode diesen Shader auch nicht erfolgreich, und das
                // Log des Players sagt es (VisualMaterial.FindNamed).
                Debug.LogWarning($"[SmartXrRuntimeShaders] Shader {h.Shader} not in this project, "
                                 + $"{h.Datei} not created.");
                continue;
            }

            var m = new Material(shader) { name = Path.GetFileNameWithoutExtension(h.Datei) };
            if (h.Durchscheinend) Durchscheinend(m);
            AssetDatabase.CreateAsset(m, pfad);
            neu.Add(h.Datei);
        }

        if (neu.Count > 0) AssetDatabase.SaveAssets();
        return neu;
    }

    /// <summary>Legt den Ordner Stufe fuer Stufe ueber die AssetDatabase an.</summary>
    private static void OrdnerAnlegen(string pfad)
    {
        if (AssetDatabase.IsValidFolder(pfad)) return;
        string eltern = Path.GetDirectoryName(pfad).Replace('\\', '/');
        OrdnerAnlegen(eltern);
        AssetDatabase.CreateFolder(eltern, Path.GetFileName(pfad));
    }

    /// <summary>
    /// Dieselben Schalter wie VisualMaterial.MakeTransparent zur Laufzeit,
    /// damit genau diese Variante mitgebaut wird.
    /// </summary>
    private static void Durchscheinend(Material m)
    {
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }
}
