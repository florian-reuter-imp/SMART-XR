using Unity.XR.CompositionLayers.Rendering.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.CompositionLayers;

namespace SmartXR.Showcase.Layers.Editor
{
    /// <summary>
    /// Schaltet die OpenXR-Features ein, die die Tafel als Compositor-Ebene
    /// braucht, fuer Android (Quest) und Windows (PC ueber Link).
    ///
    /// WARUM EIN SKRIPT UND NICHT DIE EINSTELLUNGSDATEI
    /// ------------------------------------------------
    /// Die OpenXR-Einstellungen sind ein Asset mit einem Unterobjekt je
    /// Feature und Plattform. Von Hand eingetragene Zeilen passen nicht zu
    /// den Kennungen, die Unity beim naechsten Oeffnen erwartet, und ein
    /// Fehler dort faellt erst beim Bauen auf. Dieses Skript geht ueber
    /// dieselbe Schnittstelle wie das Einstellungsfenster und ist
    /// wiederholbar: Ein zweiter Lauf aendert nichts.
    ///
    /// Aufruf im Batch:
    /// <c>Unity -batchmode -quit -projectPath ... -executeMethod
    /// SmartXR.Showcase.Layers.Editor.ShowcaseLayersSetup.Enable</c>
    /// </summary>
    public static class ShowcaseLayersSetup
    {
        private static readonly BuildTargetGroup[] Plattformen =
        {
            BuildTargetGroup.Android,
            BuildTargetGroup.Standalone,
        };

        [MenuItem("SMART-XR/Showcase/Enable composition layer features")]
        public static void Enable()
        {
            int geaendert = 0;
            foreach (BuildTargetGroup gruppe in Plattformen)
            {
                // Legt die Unterobjekte fuer neu hinzugekommene Features an,
                // etwa nach dem Einbau des Composition-Layers-Pakets.
                FeatureHelpers.RefreshFeatures(gruppe);

                OpenXRSettings einstellungen = OpenXRSettings.GetSettingsForBuildTargetGroup(gruppe);
                if (einstellungen == null)
                {
                    Debug.LogWarning($"[Showcase] No OpenXR settings for {gruppe}; "
                                     + "is OpenXR enabled in XR Plug-in Management?");
                    continue;
                }

                geaendert += Einschalten<OpenXRCompositionLayersFeature>(einstellungen, gruppe);
                geaendert += Einschalten<MetaLayerFilterFeature>(einstellungen, gruppe);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Showcase] Composition layer features: {geaendert} switched on, "
                      + "the rest was already on.");
            IncludeShaders();
        }

        /// <summary>
        /// Nimmt die Shader des Composition-Layers-Pakets in die Always
        /// Included Shaders auf.
        ///
        /// WARUM
        /// -----
        /// Befund aus dem Player-Log des Windows-Builds: *"Can't find
        /// Unlit/XRCompositionLayers/Uber. Treat this layer as invisible."*
        /// Wo der Compositor eine Ebene nicht selbst zeigt, zeichnet das Paket
        /// sie nach (Emulation), und dafuer sucht es diesen Shader mit
        /// Shader.Find. Im Player findet das nur, was mitgebaut wurde, und den
        /// Shader benutzt kein Material einer Szene: Die Tafel war dann
        /// unsichtbar. Das Paket nimmt ihn selbst nur auf, wenn beim Oeffnen
        /// des Editors schon ein PC-Ziel eingestellt ist und die Emulation im
        /// Standalone an ist; darauf ist kein Verlass.
        ///
        /// Ueber die Hilfsfunktion des Pakets und nicht von Hand in
        /// GraphicsSettings.asset: Sie traegt den Verweis so ein, wie das
        /// Einstellungsfenster es taete, und ein zweiter Lauf aendert nichts.
        /// Laeuft auch vor jedem Build (<see cref="ShaderVorDemBau"/>).
        ///
        /// Aufruf im Batch:
        /// <c>Unity -batchmode -quit -projectPath ... -executeMethod
        /// SmartXR.Showcase.Layers.Editor.ShowcaseLayersSetup.IncludeShaders</c>
        /// </summary>
        [MenuItem("SMART-XR/Showcase/Include composition layer shaders")]
        public static void IncludeShaders()
        {
            int neu = 0;
            if (GraphicsSettingsHelpers.AddAlwaysIncludedShaders(GraphicsSettingsHelpers.ShaderType.Uber)) neu++;
            if (GraphicsSettingsHelpers.AddAlwaysIncludedShaders(GraphicsSettingsHelpers.ShaderType.ColorScaleBias)) neu++;
            if (GraphicsSettingsHelpers.AddAlwaysIncludedShaders(GraphicsSettingsHelpers.ShaderType.BlitCopyHDR)) neu++;
            Debug.Log($"[Showcase] Composition layer shaders: {neu} added to Always Included Shaders, "
                      + "the rest was already there.");
        }

        /// <summary>Haelt die Shader vor jedem Build in der Liste, falls jemand sie entfernt hat.</summary>
        internal sealed class ShaderVorDemBau : IPreprocessBuildWithReport
        {
            public int callbackOrder => 0;

            public void OnPreprocessBuild(BuildReport report) => IncludeShaders();
        }

        private static int Einschalten<T>(OpenXRSettings einstellungen, BuildTargetGroup gruppe)
            where T : OpenXRFeature
        {
            T feature = einstellungen.GetFeature<T>();
            if (feature == null)
            {
                Debug.LogWarning($"[Showcase] OpenXR feature {typeof(T).Name} not found for {gruppe}.");
                return 0;
            }
            if (feature.enabled) return 0;

            feature.enabled = true;
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(einstellungen);
            Debug.Log($"[Showcase] OpenXR feature {typeof(T).Name} switched on for {gruppe}.");
            return 1;
        }
    }
}
