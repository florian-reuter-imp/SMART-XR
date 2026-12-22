using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace SmartXR.Blocks.Editor
{
    /// <summary>
    /// Kennzeichnet eine statische Methode ohne Parameter, die ein
    /// Baustein-Prefab baut und speichert. Sie gibt den Pfad des Prefabs
    /// zurueck (oder null, wenn sie nichts gebaut hat).
    /// <see cref="BlockPrefabs.BuildAll"/> findet und ruft alle.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class BlockPrefabBuilderAttribute : Attribute
    {
        /// <summary>Wofuer im Menue und im Protokoll.</summary>
        public string Name { get; }

        public BlockPrefabBuilderAttribute(string name) => Name = name;
    }

    /// <summary>
    /// Baut die Prefabs der Bausteine aus Code, auch im Batchbetrieb:
    /// <c>Unity -batchmode -projectPath ... -executeMethod
    /// SmartXR.Blocks.Editor.BlockPrefabs.BuildAll -quit</c>.
    ///
    /// WARUM AUS CODE
    /// --------------
    /// Prefab-YAML von Hand ist fehleranfaellig, und ein Prefab, das nur im
    /// offenen Editor entsteht, kann niemand nachbauen. Ein Bauer je
    /// Baustein legt fest, was im Prefab steht; Modelle laedt der Baustein
    /// zur Laufzeit, damit das Prefab keine Verweise auf Dateien traegt, die
    /// nicht jeder hat.
    /// </summary>
    public static class BlockPrefabs
    {
        /// <summary>Alle Bauer, gefunden ueber <see cref="BlockPrefabBuilderAttribute"/>.</summary>
        public static IReadOnlyList<MethodInfo> Builders()
        {
            var liste = new List<MethodInfo>();
            foreach (MethodInfo m in TypeCache.GetMethodsWithAttribute<BlockPrefabBuilderAttribute>())
            {
                if (!m.IsStatic || m.GetParameters().Length != 0)
                {
                    Debug.LogWarning($"[Blocks] {m.DeclaringType}.{m.Name}: a prefab builder must be static and take no parameters.");
                    continue;
                }
                liste.Add(m);
            }
            liste.Sort((a, b) => string.CompareOrdinal(a.DeclaringType + "." + a.Name, b.DeclaringType + "." + b.Name));
            return liste;
        }

        /// <summary>Ruft alle Bauer und gibt die gebauten Pfade zurueck.</summary>
        [MenuItem("SMART-XR/Blocks/Build all block prefabs")]
        public static void BuildAll()
        {
            var gebaut = new List<string>();
            int fehler = 0;
            foreach (MethodInfo m in Builders())
            {
                string name = m.GetCustomAttribute<BlockPrefabBuilderAttribute>().Name;
                try
                {
                    object pfad = m.Invoke(null, null);
                    if (pfad is string p && !string.IsNullOrEmpty(p))
                    {
                        gebaut.Add(p);
                        Debug.Log($"[Blocks] Built {name}: {p}");
                    }
                }
                catch (Exception ex)
                {
                    fehler++;
                    Exception inner = ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex;
                    Debug.LogError($"[Blocks] Building {name} failed: {inner}");
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Blocks] {gebaut.Count} block prefab(s) built, {fehler} failed.");
            if (Application.isBatchMode && fehler > 0) EditorApplication.Exit(1);
        }

        /// <summary>
        /// Speichert eine Wurzel als Prefab und raeumt sie weg. Legt den
        /// Ordner an. Fuer Bauer.
        /// </summary>
        public static string Save(GameObject wurzel, string pfad)
        {
            string ordner = Path.GetDirectoryName(pfad)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(ordner) && !AssetDatabase.IsValidFolder(ordner))
            {
                string oben = Path.GetDirectoryName(ordner)?.Replace('\\', '/');
                AssetDatabase.CreateFolder(oben, Path.GetFileName(ordner));
            }
            PrefabUtility.SaveAsPrefabAsset(wurzel, pfad, out bool ok);
            UnityEngine.Object.DestroyImmediate(wurzel);
            if (!ok) throw new InvalidOperationException("Could not save " + pfad);
            return pfad;
        }
    }
}
