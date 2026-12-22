using SmartXR.Blocks;
using SmartXR.Blocks.Editor;
using UnityEngine;
using ResourceRequest = SmartXR.Blocks.ResourceRequest;

namespace SmartXR.Showcase.Editor
{
    /// <summary>
    /// Bauer der Baustein-Prefabs dieses Pakets. Laeuft ueber
    /// <see cref="BlockPrefabs.BuildAll"/>, auch im Batchbetrieb.
    /// </summary>
    public static class ShowcasePrefabs
    {
        /// <summary>Ordner der Prefabs dieses Pakets.</summary>
        public const string Folder = "Packages/com.github.hka-imp.showcase/Prefabs";

        /// <summary>Pfad des IK-Podests.</summary>
        public const string IkPedestalPath = Folder + "/IkPedestal.prefab";

        /// <summary>
        /// Das IK-Podest: Wurzel mit <see cref="FeatureBlock"/> (optional die
        /// rechte Hand), <see cref="DistanceActivation"/> und
        /// <see cref="IkPedestal"/>. Alles Weitere baut der Baustein zur
        /// Laufzeit, das Modell eingeschlossen.
        /// </summary>
        [BlockPrefabBuilder("IK pedestal")]
        public static string BuildIkPedestal()
        {
            var wurzel = new GameObject("IK Pedestal");
            FeatureBlock block = wurzel.AddComponent<FeatureBlock>();
            block.DisplayName = "IK pedestal";
            // Ohne feste Kennung: Zwei Podeste in einer Szene sind zwei
            // Besitzer (OwnerId aus Name und Instanz).
            block.Needs.Add(ResourceRequest.OptionalOf(ResourceKey.HandRight));

            wurzel.AddComponent<DistanceActivation>();
            wurzel.AddComponent<IkPedestal>();
            return BlockPrefabs.Save(wurzel, IkPedestalPath);
        }
    }
}
