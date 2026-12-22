using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Sagt, woher die Materialien eines Roboters stammen.</summary>
public static class SmartXrMaterialProbe
{
    public static void Run()
    {
        var sb = new StringBuilder("Materialherkunft\n");
        foreach (string name in new[] { "kr5_arc", "universalUR5", "kr10r900_2" })
        {
            string path = $"Assets/Robots/Prefabs/{name}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { sb.AppendLine($"{name}: nicht gefunden"); continue; }

            var seen = new HashSet<string>();
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { seen.Add("(kein Material)"); continue; }
                string matPath = AssetDatabase.GetAssetPath(m);
                seen.Add($"{m.name} | {(m.shader != null ? m.shader.name : "kein Shader")} | {(string.IsNullOrEmpty(matPath) ? "eingebettet" : matPath)}");
            }

            sb.AppendLine($"--- {name} ({seen.Count} verschiedene)");
            int i = 0;
            foreach (string s in seen) { sb.AppendLine("   " + s); if (++i >= 4) break; }
        }
        Debug.Log(sb.ToString());
    }
}
