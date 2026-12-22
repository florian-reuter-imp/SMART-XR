using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Geht die ganze Roboterbibliothek durch und schreibt auf, was mit welchem
/// Roboter nicht stimmt.
///
/// Geprueft wird, was sich aus dem Prefab selbst ablesen laesst:
/// <list type="bullet">
///   <item><b>Aufstellung.</b> Steht der Roboter aufrecht? Nach dem Import
///   aus URDF muss die erste Achse senkrecht stehen. Liegt sie waagerecht,
///   wurde die Z-nach-oben-Konvention des URDF nicht umgerechnet — der
///   Roboter liegt dann auf der Seite.</item>
///   <item><b>Kette.</b> Laesst sich vom Fuss bis zum Werkzeugpunkt eine
///   Kette lesen, und wie viele Gelenke hat sie?</item>
///   <item><b>Bauart.</b> Ortho-parallele Basis mit spaerischem Handgelenk
///   (dann geschlossen loesbar) oder nicht.</item>
///   <item><b>Geometrie.</b> Fehlende Meshes, fehlende Materialien,
///   Materialien aus der alten Renderpipeline (in URP magenta), absurde
///   Groesse.</item>
/// </list>
///
/// Der Bericht landet als Markdown-Tabelle in RobotImportLogs/.
/// </summary>
public static class SmartXrRobotAudit
{
    private const string PrefabFolder = "Assets/Robots/Prefabs";

    private sealed class Finding
    {
        public string Name;
        public int Joints;
        public int Dof;
        public string Tcp = "—";
        public string Build = "";
        public bool Opw;
        public float HeightMetres;
        public readonly List<string> Problems = new List<string>();
        public string Severity = "ok";
        public string Kind = "unklar";

        /// <summary>Abweichung der Gegenrechnung in Millimetern; -1, wenn nicht geprueft.</summary>
        public float ResidualMm = -1f;
    }

    [MenuItem("Tools/SMART-XR/Roboterbibliothek pruefen")]
    public static void Run()
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder });
        var findings = new List<Finding>();

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (EditorUtility.DisplayCancelableProgressBar("Roboterbibliothek",
                    Path.GetFileNameWithoutExtension(path), (float)i / guids.Length))
                break;

            findings.Add(Inspect(path));
        }

        EditorUtility.ClearProgressBar();
        Write(findings);
    }

    public static void RunBatch() => Run();

    // ------------------------------------------------------------

    private static Finding Inspect(string path)
    {
        var f = new Finding { Name = Path.GetFileNameWithoutExtension(path) };
        GameObject root = null;

        try
        {
            root = PrefabUtility.LoadPrefabContents(path);

            // --- Geometrie
            int missingMeshes = 0, missingMaterials = 0, builtInShaders = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh == null) missingMeshes++;

            var bounds = new Bounds(root.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);

                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) { missingMaterials++; continue; }
                    if (m.shader != null && (m.shader.name.StartsWith("Standard") ||
                                             m.shader.name.Contains("Legacy Shaders")))
                        builtInShaders++;
                }
            }

            f.HeightMetres = any ? bounds.size.y : 0f;

            if (!any) f.Problems.Add("nichts Sichtbares");
            if (missingMeshes > 0) f.Problems.Add($"{missingMeshes} Meshes fehlen");
            if (missingMaterials > 0) f.Problems.Add($"{missingMaterials} Materialien fehlen");
            if (builtInShaders > 0) f.Problems.Add($"{builtInShaders} Materialien aus der alten Pipeline (magenta in URP)");
            if (any && bounds.size.magnitude < 0.05f) f.Problems.Add($"winzig ({bounds.size.magnitude:F3} m)");
            if (any && bounds.size.magnitude > 15f) f.Problems.Add($"riesig ({bounds.size.magnitude:F1} m)");

            // --- Kette
            var actuators = RobotChainBuilder.FindActuators(root.transform, JointBackend.ArticulationBodies);
            f.Joints = actuators.Count;

            if (actuators.Count == 0)
            {
                f.Problems.Add("keine beweglichen Gelenke");
            }
            else
            {
                Transform tcp = RobotChainBuilder.FindTcp(root.transform, actuators);
                f.Tcp = tcp != null ? tcp.name : "—";

                if (RobotChainBuilder.TryBuild(actuators, tcp, out var built, out string problem))
                {
                    f.Dof = built.Chain.Dof;
                    var analysis = ChainAnalysis.Analyze(built.Chain);
                    f.Opw = analysis.IsOpwConformant;

                    // Die Bauart allein genuegt nicht. Ob geschlossen
                    // gerechnet werden kann, haengt daran, ob sich aus der
                    // Geometrie Kennwerte ableiten lassen, die die Kette
                    // nachrechnen. Diese Entscheidung faellt an einer
                    // Stelle, damit Prueflauf und Laufzeit nicht
                    // auseinanderlaufen.
                    var wahl = KinematicModelChooser.Choose(built.Chain);
                    f.Build = wahl.Closed ? "geschlossen" : "numerisch";
                    if (wahl.Derivation != null)
                        f.ResidualMm = wahl.Derivation.MaxPositionError * 1000f;
                    if (analysis.IsOpwConformant && !wahl.Closed)
                        f.Problems.Add("OPW-Bauart, aber die abgeleiteten Kennwerte "
                                + "rechnen die Kette nicht nach");

                    f.Kind = Kind(f.Dof, analysis, actuators.Count);

                    // Aufstellung nur dort pruefen, wo sie etwas heisst: Ein
                    // Industriearm steht aufrecht. Bei Fahrgestellen,
                    // Greifern und Doppelarmen ist eine waagerechte erste
                    // Achse richtig, nicht falsch.
                    if (analysis.IsOpwConformant)
                    {
                        Vector3 firstAxis = actuators[built.ChainToActuator[0]].Transform
                            .TransformDirection(actuators[built.ChainToActuator[0]].AxisInOwnFrame).normalized;
                        if (Mathf.Abs(Vector3.Dot(firstAxis, Vector3.up)) < 0.9f)
                            f.Problems.Add("erste Achse steht nicht senkrecht — Z-nach-oben nicht umgerechnet?");
                    }

                    if (f.Dof < 6) f.Problems.Add($"nur {f.Dof} Gelenke in der Kette");
                    if (f.Dof > 6) f.Problems.Add($"{f.Dof} Gelenke in der Kette");
                    if (f.Dof != actuators.Count)
                        f.Problems.Add($"{actuators.Count - f.Dof} Gelenke liegen neben der Kette (Greifer?)");
                }
                else
                {
                    f.Build = "—";
                    f.Problems.Add("keine Kette: " + problem);
                }
            }
        }
        catch (Exception e)
        {
            f.Problems.Add("Fehler beim Lesen: " + e.Message);
        }
        finally
        {
            if (root != null) PrefabUtility.UnloadPrefabContents(root);
        }

        f.Severity = Severity(f);
        return f;
    }

    /// <summary>
    /// Wie schlimm: unbrauchbar, eingeschraenkt oder in Ordnung. Entscheidend
    /// ist, ob sich der Roboter ueberhaupt bewegen und anzeigen laesst.
    /// </summary>
    /// <summary>Grobe Bauform, damit die Befunde einzuordnen sind.</summary>
    private static string Kind(int dof, ChainAnalysis analysis, int joints)
    {
        if (analysis.IsOpwConformant) return "Industriearm (OPW)";
        if (dof >= 6 && analysis.SixRevolute) return "Arm, 6 Drehgelenke";
        if (dof >= 6) return "Arm, andere Bauart";
        if (dof >= 2) return "Teilkette";
        return "einzelnes Gelenk";
    }

    private static string Severity(Finding f)
    {
        foreach (string p in f.Problems)
            if (p.StartsWith("keine beweglichen") || p.StartsWith("keine Kette") ||
                p.StartsWith("nichts Sichtbares") || p.StartsWith("Fehler beim Lesen"))
                return "unbrauchbar";

        foreach (string p in f.Problems)
            if (p.Contains("Meshes fehlen") || p.Contains("erste Achse") ||
                p.StartsWith("winzig") || p.StartsWith("riesig"))
                return "fehlerhaft";

        return f.Problems.Count > 0 ? "kleine Maengel" : "ok";
    }

    private static void Write(List<Finding> findings)
    {
        findings.Sort((a, b) =>
        {
            int rank = Rank(a.Severity).CompareTo(Rank(b.Severity));
            return rank != 0 ? rank : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
        });

        var sb = new StringBuilder();
        sb.AppendLine("# Roboterbibliothek: Befunde");
        sb.AppendLine();
        sb.AppendLine($"Stand: {DateTime.Now:dd.MM.yyyy}, {findings.Count} Prefabs aus `{PrefabFolder}`.");
        sb.AppendLine();

        var counts = new Dictionary<string, int>();
        foreach (var f in findings)
            counts[f.Severity] = counts.TryGetValue(f.Severity, out int c) ? c + 1 : 1;

        foreach (var kv in counts)
            sb.AppendLine($"- {kv.Key}: {kv.Value}");
        sb.AppendLine();

        sb.AppendLine("| Roboter | Bewertung | Bauform | Gelenke | Kette | Loesung | Gegenrechnung | Werkzeugpunkt | Hoehe | Befund |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");

        foreach (var f in findings)
        {
            string gegenrechnung = f.ResidualMm >= 0f ? $"{f.ResidualMm:F2} mm" : "—";
            sb.AppendLine($"| `{f.Name}` | {f.Severity} | {f.Kind} | {f.Joints} | {f.Dof} | {f.Build} | " +
                          $"{gegenrechnung} | {f.Tcp} | {f.HeightMetres:F2} m | {string.Join("; ", f.Problems)} |");
        }

        string outPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "RobotImportLogs", "Bibliothek.md");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        File.WriteAllText(outPath, sb.ToString());

        Debug.Log($"[Bibliothek] {findings.Count} Roboter geprueft, Bericht: {outPath}\n" +
                  string.Join(", ", CountsLine(counts)));
    }

    private static IEnumerable<string> CountsLine(Dictionary<string, int> counts)
    {
        foreach (var kv in counts) yield return $"{kv.Key}: {kv.Value}";
    }

    private static int Rank(string severity) => severity switch
    {
        "unbrauchbar" => 0,
        "fehlerhaft" => 1,
        "kleine Maengel" => 2,
        _ => 3
    };
}
