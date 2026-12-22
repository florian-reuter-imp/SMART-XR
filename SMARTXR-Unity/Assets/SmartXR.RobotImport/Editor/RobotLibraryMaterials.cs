using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Keeps the library free of magenta: materials of the old built-in
    /// pipeline do not render in URP.
    ///
    /// TWO SOURCES OF OLD MATERIALS
    /// ----------------------------
    /// 1. Collada files (.dae) of the dataset carry their own materials.
    ///    Unity creates them inside the model asset with the Standard shader,
    ///    where they cannot be edited. <see cref="PrepareDataset"/> extracts
    ///    them into files next to the model and converts them. That has to
    ///    happen <b>before</b> the robots are imported, so the prefabs point
    ///    at the converted files.
    /// 2. Anything else that is a material file with a legacy shader is
    ///    converted in place (<see cref="ConvertAll"/>), and once more per
    ///    robot when its prefab is written.
    ///
    /// The URDF importer itself already creates URP materials when the
    /// project runs on URP.
    /// </summary>
    public static class RobotLibraryMaterials
    {
        public sealed class Summary
        {
            public int ModelsChecked;
            public int ModelsExtracted;
            public int MaterialsChecked;
            public int MaterialsConverted;
            public int LegacyLeft;
            public readonly List<string> Problems = new List<string>();
        }

        private static readonly (string from, string to)[] ColorMap =
        {
            ("_Color", "_BaseColor"),
            ("_EmissionColor", "_EmissionColor"),
        };

        private static readonly (string from, string to)[] TextureMap =
        {
            ("_MainTex", "_BaseMap"),
            ("_BumpMap", "_BumpMap"),
            ("_OcclusionMap", "_OcclusionMap"),
        };

        private static readonly (string from, string to)[] FloatMap =
        {
            ("_Metallic", "_Metallic"),
            ("_Glossiness", "_Smoothness"),
            ("_BumpScale", "_BumpScale"),
        };

        public static Shader UrpLit => Shader.Find("Universal Render Pipeline/Lit");

        /// <summary>True for shaders that render magenta (or not at all) in URP.</summary>
        public static bool IsLegacy(Shader shader)
        {
            if (shader == null) return true;
            string n = shader.name;
            return n == "Standard" || n.StartsWith("Standard (") || n.StartsWith("Legacy Shaders/")
                   || n == "Diffuse" || n == "Specular" || n == "Hidden/InternalErrorShader";
        }

        /// <summary>
        /// Extracts embedded legacy materials from all models under
        /// <paramref name="folder"/> and converts every legacy material file
        /// there. Run once after cloning the dataset, before importing.
        /// </summary>
        public static Summary PrepareDataset(string folder, bool interactive)
        {
            var s = new Summary();
            if (UrpLit == null)
            {
                s.Problems.Add("URP Lit shader not found; is the project on URP?");
                return s;
            }

            string[] models = AssetDatabase.FindAssets("t:Model", new[] { folder });
            s.ModelsChecked = models.Length;
            var toExtract = new List<string>();

            for (int i = 0; i < models.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(models[i]);
                if (interactive && EditorUtility.DisplayCancelableProgressBar("Robot library: materials",
                        "checking " + Path.GetFileName(path), (float)i / models.Length))
                    break;
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;
                if (importer.materialLocation == ModelImporterMaterialLocation.External) continue;
                if (HasLegacyEmbeddedMaterial(path)) toExtract.Add(path);
            }

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (string path in toExtract)
                {
                    var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                    importer.materialLocation = ModelImporterMaterialLocation.External;
                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                if (interactive) EditorUtility.ClearProgressBar();
            }

            s.ModelsExtracted = toExtract.Count;
            AssetDatabase.Refresh();
            ConvertAll(folder, s);
            return s;
        }

        /// <summary>Converts every legacy material file under the folder.</summary>
        public static void ConvertAll(string folder, Summary s)
        {
            Shader lit = UrpLit;
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { folder });
            s.MaterialsChecked += guids.Length;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".mat")) continue;  // sub-assets of models are not editable
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || !IsLegacy(m.shader)) continue;
                Convert(m, lit);
                s.MaterialsConverted++;
            }

            AssetDatabase.SaveAssets();

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is Material m && IsLegacy(m.shader)) s.LegacyLeft++;
            }
        }

        /// <summary>
        /// Repairs one robot before it is saved: converts legacy material
        /// files it uses, and fills empty material slots with
        /// <paramref name="fallback"/>. Returns the number of filled slots;
        /// <paramref name="legacyLeft"/> counts materials that could not be
        /// converted (embedded in a model).
        /// </summary>
        public static int RepairRenderers(GameObject robot, Material fallback, out int legacyLeft)
        {
            legacyLeft = 0;
            int filled = 0;
            Shader lit = UrpLit;

            foreach (Renderer r in robot.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool slotChanged = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null)
                    {
                        mats[i] = fallback;
                        filled++;
                        slotChanged = true;
                        continue;
                    }

                    if (!IsLegacy(mats[i].shader)) continue;
                    string path = AssetDatabase.GetAssetPath(mats[i]);
                    if (path.EndsWith(".mat") && lit != null)
                    {
                        Convert(mats[i], lit);
                    }
                    else
                    {
                        legacyLeft++;
                    }
                }
                if (slotChanged) r.sharedMaterials = mats;
            }
            return filled;
        }

        /// <summary>A grey URP material shared by all robots for empty slots.</summary>
        public static Material Fallback()
        {
            string folder = RobotLibraryOptions.GeneratedRoot + "/_shared";
            string path = folder + "/RobotDefault.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;

            UrdfResolver.EnsureFolder(folder);
            m = new Material(UrpLit) { name = "RobotDefault" };
            m.SetColor("_BaseColor", new Color(0.55f, 0.55f, 0.55f, 1f));
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static bool HasLegacyEmbeddedMaterial(string modelPath)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
                if (asset is Material m && m.shader != null && IsLegacy(m.shader))
                    return true;
            return false;
        }

        /// <summary>Carries colour, textures and values over to URP Lit.</summary>
        public static void Convert(Material material, Shader lit)
        {
            var colors = new Dictionary<string, Color>();
            var textures = new Dictionary<string, Texture>();
            var floats = new Dictionary<string, float>();
            bool transparent = material.shader != null && material.shader.name.Contains("Transparent");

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

            bool alpha = transparent || (colors.TryGetValue("_BaseColor", out Color c) && c.a < 0.99f);
            if (alpha)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            EditorUtility.SetDirty(material);
        }
    }
}
