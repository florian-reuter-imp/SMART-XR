using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SmartXR.Showcase;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using Sample = UnityEditor.PackageManager.UI.Sample;

/// <summary>
/// Prueft, ob das mitgelieferte XR-Rig vollstaendig ist, und sagt sonst
/// genau, welche Unity-Beispiele fehlen.
///
/// DIE LAGE
/// --------
/// Seit dem 24.11. liefert SMART-XR <c>Assets/Resources/showcase/rig.prefab</c>
/// mit. Es ist eine Prefab-Variante von <i>XR Origin Hands (XR Rig)</i> aus
/// der Hands Interaction Demo der XR Interaction Toolkit, und die reicht in
/// die Starter Assets und in den HandVisualizer von XR Hands. Diese Beispiele
/// liefert Unity unter eigener Lizenz aus; sie kommen ueber die
/// Paketverwaltung und nicht mit dem Repository. Der Import legt sie mit
/// denselben GUIDs an, die die Variante nennt, also passt das Rig danach
/// <b>ohne weiteren Schritt</b>.
///
/// Bis dahin ist die Variante ein Platzhalter ohne Kamera. Die Schau laeuft
/// dann mit der Ersatzkamera (<see cref="ShowcaseRig"/>). Damit das nicht
/// still passiert, sagt es dieses Skript an drei Stellen:
///
/// 1. <b>Beim Laden des Projekts</b>, einmal je Sitzung: Fehler im Protokoll
///    und ein Dialog mit dem Weg zur Paketverwaltung.
/// 2. <b>Vor dem Play-Modus</b>: Fehler im Protokoll.
/// 3. <b>Vor dem Build</b>: Der Build bricht ab, denn ein Player mit
///    Platzhalter-Rig ist in der Brille wertlos. Nur fuer Pruefbuilds ohne
///    Beispiele (Release-Baum) laesst die Umgebungsvariable
///    <see cref="Ausnahme"/> = 1 ihn mit einer lauten Warnung durch.
///
/// Dazu das Menue <b>SMART-XR > Showcase > Check XR samples</b>.
///
/// Im Stapelbetrieb kommt kein Dialog und statt des Fehlers eine Warnung:
/// Tests und Pruefbaeume laufen ohne Beispiele, und das ist dort gewollt.
/// </summary>
[InitializeOnLoad]
public sealed class SmartXrXrSamples : IPreprocessBuildWithReport
{
    public const string RigPfad = "Assets/Resources/showcase/rig.prefab";

    /// <summary>Setzt man sie auf 1, bricht ein Build mit unvollstaendigem Rig nicht ab.</summary>
    public const string Ausnahme = "SMARTXR_ALLOW_INCOMPLETE_RIG";

    private const string Menue = "SMART-XR/Showcase/Check XR samples";
    private const string SitzungsSchluessel = "SmartXR.XrSamples.Gemeldet";

    /// <summary>Paket und die Beispiele daraus, die das Rig braucht, in der Reihenfolge der Paketverwaltung.</summary>
    private static readonly (string Paket, string Anzeige, string[] Beispiele)[] Gebraucht =
    {
        ("com.unity.xr.interaction.toolkit", "XR Interaction Toolkit",
            new[] { "Starter Assets", "XR Interaction Simulator", "Hands Interaction Demo" }),
        ("com.unity.xr.hands", "XR Hands",
            new[] { "HandVisualizer" }),
    };

    static SmartXrXrSamples()
    {
        EditorApplication.delayCall += BeimLaden;
        EditorApplication.playModeStateChanged += VorDemSpiel;
    }

    /// <summary>Was die Pruefung gefunden hat.</summary>
    public sealed class Befund
    {
        /// <summary>rig.prefab liegt im Projekt.</summary>
        public bool RigDa;
        /// <summary>Das Rig ist vollstaendig: Vorbild da, Kamera da, nichts fehlt darin.</summary>
        public bool RigGanz;
        /// <summary>Was am Rig fehlt, in einem Satz, oder leer.</summary>
        public string RigMangel = "";
        /// <summary>Fehlende Beispiele als "Paket: Beispiel".</summary>
        public readonly List<string> Fehlend = new List<string>();

        public bool Gut => RigDa && RigGanz && Fehlend.Count == 0;

        public string Text()
        {
            if (Gut) return "XR samples imported, the showcase rig is complete.";

            var t = new System.Text.StringBuilder();
            if (!RigDa)
                t.Append($"There is no rig at {RigPfad}; the showcase runs with a "
                         + "plain camera. ");
            else if (!RigGanz)
                t.Append($"The showcase rig ({RigPfad}) is incomplete: {RigMangel} ");

            if (Fehlend.Count > 0)
            {
                t.Append("Missing XR samples: ").Append(string.Join(", ", Fehlend)).Append(". ");
                t.Append("Import them in Window > Package Manager, select the package, "
                         + "tab Samples, button Import. ");
                if (RigDa) t.Append("The rig then works without further steps.");
            }
            if (!RigDa)
                t.Append("To create the rig file again: menu SMART-XR > Showcase > Register rig.");
            return t.ToString().Trim();
        }
    }

    /// <summary>Prueft Rig und Beispiele. Heilt nebenbei einen veralteten Import des Rigs.</summary>
    public static Befund Pruefen()
    {
        var b = new Befund();

        foreach (var (paket, anzeige, beispiele) in Gebraucht)
        {
            PackageInfo info = PackageInfo.GetAllRegisteredPackages()
                .FirstOrDefault(p => p.name == paket);
            if (info == null)
            {
                foreach (string s in beispiele) b.Fehlend.Add($"{anzeige} (package not installed): {s}");
                continue;
            }

            List<Sample> vorhanden;
            try { vorhanden = Sample.FindByPackage(paket, info.version).ToList(); }
            catch (Exception) { vorhanden = new List<Sample>(); }

            foreach (string s in beispiele)
            {
                Sample treffer = vorhanden.FirstOrDefault(x => x.displayName == s);
                bool da = treffer.displayName == s
                    ? treffer.isImported
                    : Directory.Exists($"Assets/Samples/{anzeige}/{info.version}/{s}");
                if (!da) b.Fehlend.Add($"{anzeige} {info.version}: {s}");
            }
        }

        b.RigDa = File.Exists(RigPfad);
        if (!b.RigDa) return b;

        b.RigMangel = RigMangel();
        if (b.RigMangel.Length > 0 && !b.RigMangel.StartsWith("its base prefab"))
        {
            // Vorbild da, Rig trotzdem leer: Der Import des Rigs stammt aus
            // der Zeit vor den Beispielen. Einmal neu importieren genuegt.
            AssetDatabase.ImportAsset(RigPfad, ImportAssetOptions.ForceUpdate);
            b.RigMangel = RigMangel();
        }
        b.RigGanz = b.RigMangel.Length == 0;
        return b;
    }

    /// <summary>Was am Rig fehlt, oder leer.</summary>
    private static string RigMangel()
    {
        // Das Vorbild steht als GUID in der Datei. Gelesen wird der Text,
        // nicht das geladene Prefab: Fehlt das Vorbild, liefert Unity einen
        // Platzhalter, und an dem steht nicht mehr, wessen Platz er haelt.
        Match m = Regex.Match(File.ReadAllText(RigPfad),
            @"m_SourcePrefab: \{fileID: -?\d+, guid: ([0-9a-f]{32})");
        if (m.Success)
        {
            string vorbild = AssetDatabase.GUIDToAssetPath(m.Groups[1].Value);
            if (string.IsNullOrEmpty(vorbild) || !File.Exists(vorbild))
                return $"its base prefab (GUID {m.Groups[1].Value}, XR Origin Hands "
                       + "(XR Rig) from the Hands Interaction Demo) is missing.";
        }

        var go = AssetDatabase.LoadAssetAtPath<GameObject>(RigPfad);
        if (go == null) return "Unity cannot load it.";
        if (go.GetComponentInChildren<Camera>(true) == null) return "it has no camera.";

        int ohneSkript = 0, ohnePrefab = 0;
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
        {
            ohneSkript += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
            if (PrefabUtility.IsPrefabAssetMissing(t.gameObject)) ohnePrefab++;
        }
        if (ohnePrefab > 0) return $"{ohnePrefab} nested prefab(s) are missing.";
        if (ohneSkript > 0) return $"{ohneSkript} script(s) are missing.";
        return "";
    }

    // ------------------------------------------------------------------

    [MenuItem(Menue, false, 20)]
    public static void Menu()
    {
        Befund b = Pruefen();
        if (b.Gut) Debug.Log("[XR samples] " + b.Text());
        else Debug.LogError("[XR samples] " + b.Text());
        Zeigen(b, b.Gut ? "OK" : "Later");
    }

    private static void BeimLaden()
    {
        if (SessionState.GetBool(SitzungsSchluessel, false)) return;
        SessionState.SetBool(SitzungsSchluessel, true);

        Befund b = Pruefen();
        if (b.Gut) return;
        Melden(b);
        // Kein Rig, aber alle Beispiele da: das private Arbeitsprojekt. Dort
        // reicht die Zeile im Protokoll, ein Dialog bei jedem Start waere laestig.
        if (!Application.isBatchMode && b.Fehlend.Count > 0) Zeigen(b, "Later");
    }

    private static void VorDemSpiel(PlayModeStateChange zustand)
    {
        if (zustand != PlayModeStateChange.ExitingEditMode) return;
        Befund b = Pruefen();
        if (!b.Gut) Melden(b);
    }

    /// <summary>Fehler im Editor, Warnung im Stapelbetrieb (dort ohne Beispiele gewollt).</summary>
    private static void Melden(Befund b)
    {
        bool ernst = b.Fehlend.Count > 0 || (b.RigDa && !b.RigGanz);
        string text = "[XR samples] " + b.Text();
        if (ernst && !Application.isBatchMode) Debug.LogError(text);
        else Debug.LogWarning(text);
    }

    private static void Zeigen(Befund b, string nein)
    {
        if (Application.isBatchMode) return;
        if (b.Fehlend.Count == 0)
        {
            EditorUtility.DisplayDialog("SMART-XR: XR samples", b.Text(), "OK");
            return;
        }
        if (EditorUtility.DisplayDialog("SMART-XR: XR samples missing", b.Text(),
                                        "Open Package Manager", nein))
            UnityEditor.PackageManager.UI.Window.Open(Gebraucht[0].Paket);
    }

    // ------------------------------------------------------------------

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        Befund b = Pruefen();
        if (b.Gut)
        {
            Debug.Log("[XR samples] Build: rig complete.");
            return;
        }

        // Ohne rig.prefab gibt es nichts Halbes im Build: Die Schau nimmt
        // die Ersatzkamera. Laut sagen, aber bauen.
        if (!b.RigDa || b.RigGanz)
        {
            Debug.LogWarning("[XR samples] Build: " + b.Text());
            return;
        }

        string text = "The build would ship an incomplete XR rig. " + b.Text();
        if (Environment.GetEnvironmentVariable(Ausnahme) == "1")
        {
            Debug.LogWarning($"[XR samples] {Ausnahme}=1, building anyway. " + text);
            return;
        }
        throw new BuildFailedException("[XR samples] " + text
                                       + $" (For a test build without the rig: set {Ausnahme}=1.)");
    }
}
