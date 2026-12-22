using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Prueft im Player einmal beim Start, ob die Shader da sind, die der
    /// Laufzeitcode nur ueber ihren Namen sucht, und schreibt das Ergebnis in
    /// eine Zeile des Player-Logs.
    ///
    /// WOZU
    /// ----
    /// Befund aus dem Windows-Player am 23.11.: Dreibeine im Roboter
    /// versteckt, ein Griff rosa. Beides lag an Shadern, die beim Bauen
    /// herausfielen (siehe VisualMaterial.FindNamed und, im Editor,
    /// SmartXrRuntimeShaders). Sichtbar wird so etwas erst, wenn ein Stand
    /// das Material anlegt, und dann nur als falsche Farbe. Diese Zeile sagt
    /// es gleich beim Start und laesst sich im Log suchen ("[Shaders]").
    ///
    /// Im Editor findet Shader.Find jeden Shader des Projekts; dort waere die
    /// Pruefung immer gruen und nur Rauschen. Sie laeuft deshalb nur im
    /// Player.
    /// </summary>
    public static class RuntimeShaderCheck
    {
        /// <summary>Die Namen, nach denen der Laufzeitcode sucht.</summary>
        public static readonly string[] Namen =
        {
            VisualMaterial.OverlayShaderName,
            VisualMaterial.TextOverlayShaderName,
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Lit",
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Pruefen()
        {
            if (Application.isEditor) return;

            int da = 0;
            foreach (string name in Namen)
                if (VisualMaterial.FindNamed(name) != null) da++;   // meldet Fehlendes selbst

            if (da == Namen.Length)
                Debug.Log($"[Shaders] All {da} runtime shaders are in the build.");
            else
                Debug.LogWarning($"[Shaders] Only {da} of {Namen.Length} runtime shaders are in the "
                                 + "build; see the warnings above.");
        }
    }
}
