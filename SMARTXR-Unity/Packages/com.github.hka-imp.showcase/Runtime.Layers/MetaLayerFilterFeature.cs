using UnityEngine.XR.OpenXR.Features;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace SmartXR.Showcase.Layers
{
    /// <summary>
    /// Fordert beim Start von OpenXR die Erweiterung
    /// <c>XR_FB_composition_layer_settings</c> an, damit
    /// <see cref="MetaLayerFilter"/> den Compositor um Supersampling bitten
    /// darf.
    ///
    /// WARUM EIN EIGENES FEATURE
    /// -------------------------
    /// Eine OpenXR-Erweiterung muss beim Anlegen der Instanz verlangt
    /// werden, und das geht in Unity nur ueber ein Feature in den
    /// OpenXR-Einstellungen. Das Meta-Quest-Feature von OpenXR 1.16 verlangt
    /// diese Erweiterung nicht. Kennt die Laufzeit sie nicht, laeuft alles
    /// weiter, nur ohne Filter; das Feature verlangt sie, es erzwingt sie
    /// nicht.
    ///
    /// Eingeschaltet wird es mit
    /// <c>SmartXR.Showcase.Layers.Editor.ShowcaseLayersSetup.Enable</c>,
    /// nicht von Hand in der Einstellungsdatei.
    /// </summary>
#if UNITY_EDITOR
    [UnityEditor.XR.OpenXR.Features.OpenXRFeature(
        UiName = "SMART-XR Layer Filtering (Meta)",
        BuildTargetGroups = new[] { BuildTargetGroup.Android, BuildTargetGroup.Standalone },
        Company = "SMART-XR",
        Desc = "Requests XR_FB_composition_layer_settings so that composition "
               + "layers of the showcase can ask the compositor for super sampling.",
        DocumentationLink = "",
        OpenxrExtensionStrings = MetaLayerFilter.Extension,
        Version = "0.1.0",
        FeatureId = FeatureId)]
#endif
    public sealed class MetaLayerFilterFeature : OpenXRFeature
    {
        /// <summary>Kennung des Features in den OpenXR-Einstellungen.</summary>
        public const string FeatureId = "com.github.hka-imp.showcase.layerfilter";
    }
}
