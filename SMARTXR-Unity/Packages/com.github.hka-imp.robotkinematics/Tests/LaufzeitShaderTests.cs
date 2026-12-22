using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SmartXR.Kinematics.Visuals;
using UnityEditor;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Sind die Shader, die der Laufzeitcode nur ueber ihren Namen sucht,
    /// sicher im Build?
    ///
    /// WARUM ES DIESEN TEST GIBT
    /// -------------------------
    /// Befund aus dem Windows-Player am 23.11.: Dreibeine wieder im Roboter
    /// versteckt, der Griff am SO-101 rosa. Im Editor war beides richtig,
    /// denn dort findet <c>Shader.Find</c> jeden Shader des Projekts; im
    /// Player nur die mitgebauten. Kein Test im Editor sah den Fehler, weil
    /// keiner die Frage stellte, die der Build stellt: Haelt irgendetwas
    /// diesen Shader fest?
    ///
    /// Das prueft dieser Test, ohne zu bauen. Ein Shader gilt als sicher, wenn
    /// er selbst in einem Resources-Ordner liegt, wenn ein Material in einem
    /// Resources-Ordner ihn benutzt oder wenn er in den Always Included
    /// Shaders steht. Fehlt ein Shader im Projekt ganz (eine andere
    /// Pipeline), gibt es nichts zu halten, und der Fall zaehlt nicht.
    /// </summary>
    public class LaufzeitShaderTests
    {
        private static readonly string[] Namen =
        {
            VisualMaterial.OverlayShaderName,
            VisualMaterial.TextOverlayShaderName,
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Lit",
        };

        [Test]
        public void ObenaufShaderLiegtInEinemResourcesOrdner()
        {
            Shader s = Shader.Find(VisualMaterial.OverlayShaderName);
            Assert.IsNotNull(s, "SmartXR/Overlay belongs to this package.");
            StringAssert.Contains("/Resources/", AssetDatabase.GetAssetPath(s),
                                  "Only a shader in a Resources folder survives the build without a material.");
        }

        [Test]
        public void JederLaufzeitShaderWirdMitgebaut()
        {
            List<Material> gehalten = ResourcesMaterialien();
            HashSet<Shader> immer = ImmerMitgebaut();
            var fehlt = new List<string>();

            foreach (string name in Namen)
            {
                Shader s = Shader.Find(name);
                if (s == null) continue;

                bool sicher = AssetDatabase.GetAssetPath(s).Contains("/Resources/")
                              || immer.Contains(s)
                              || gehalten.Any(m => m.shader == s);
                if (!sicher) fehlt.Add(name);
            }

            Assert.IsEmpty(fehlt, "Found by name at runtime, but nothing keeps it in a player build: "
                                  + string.Join(", ", fehlt));
        }

        /// <summary>
        /// Durchscheinend schaltet URP Unlit ueber einen Schalter, den es
        /// nur als shader_feature kennt. Ohne ein Material mit diesem
        /// Schalter faellt genau die Variante heraus, und alle Huellen und
        /// Ellipsoide waeren im Player deckend.
        /// </summary>
        [Test]
        public void DurchscheinendeUnlitVarianteWirdMitgebaut()
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) Assert.Ignore("No URP in this project.");

            bool da = ResourcesMaterialien().Any(m => m.shader == s
                                                       && m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
            Assert.IsTrue(da, "No material in a Resources folder keeps the transparent variant of URP Unlit.");
        }

        private static List<Material> ResourcesMaterialien()
        {
            var liste = new List<Material>();
            foreach (string pfad in AssetDatabase.GetAllAssetPaths())
            {
                if (!pfad.EndsWith(".mat") || !pfad.Contains("/Resources/")) continue;
                var m = AssetDatabase.LoadAssetAtPath<Material>(pfad);
                if (m != null) liste.Add(m);
            }
            return liste;
        }

        private static HashSet<Shader> ImmerMitgebaut()
        {
            var menge = new HashSet<Shader>();
            var einstellungen = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (einstellungen == null) return menge;

            SerializedProperty liste = new SerializedObject(einstellungen).FindProperty("m_AlwaysIncludedShaders");
            if (liste == null) return menge;
            for (int i = 0; i < liste.arraySize; i++)
                if (liste.GetArrayElementAtIndex(i).objectReferenceValue is Shader s) menge.Add(s);
            return menge;
        }
    }
}
