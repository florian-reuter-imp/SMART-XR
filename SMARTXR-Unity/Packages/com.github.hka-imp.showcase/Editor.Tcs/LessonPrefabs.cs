using SmartXR.Blocks;
using SmartXR.Blocks.Editor;
using UnityEngine;

namespace SmartXR.Showcase.Tcs.Editor
{
    /// <summary>
    /// Bauer fuer <c>LessonBoard.prefab</c>. Laeuft ueber
    /// <see cref="BlockPrefabs.BuildAll"/>, nur mit dem TCS-Paket im Projekt.
    /// </summary>
    public static class LessonPrefabs
    {
        /// <summary>Pfad der Lektionstafel.</summary>
        public const string LessonBoardPath = "Packages/com.github.hka-imp.showcase/Prefabs/LessonBoard.prefab";

        /// <summary>
        /// Eine Lektionstafel als Baustein: Wurzel mit <see cref="FeatureBlock"/>
        /// (keine Ansprueche), <see cref="DistanceActivation"/> und
        /// <see cref="LessonBoard"/>. Das Kapitel traegt man am Bauteil ein
        /// (<see cref="LessonBoard.ChapterFile"/>); die Flaeche entsteht zur
        /// Laufzeit.
        /// </summary>
        [BlockPrefabBuilder("Lesson board")]
        public static string BuildLessonBoard()
        {
            var wurzel = new GameObject("LessonBoard");
            FeatureBlock block = wurzel.AddComponent<FeatureBlock>();
            block.DisplayName = "Lesson board";
            wurzel.AddComponent<DistanceActivation>();
            wurzel.AddComponent<LessonBoard>();
            return BlockPrefabs.Save(wurzel, LessonBoardPath);
        }
    }
}
