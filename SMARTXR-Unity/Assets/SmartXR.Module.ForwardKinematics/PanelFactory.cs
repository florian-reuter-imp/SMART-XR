using SmartXR.Kinematics.Labels;
using UnityEngine;

namespace SmartXR.ForwardKinematics
{
    /// <summary>
    /// Legt eine Matrixtafel an, wenn keine zugewiesen ist.
    ///
    /// WOFUER
    /// ------
    /// Damit das Prefab dieses Moduls aus nichts als Transforms und
    /// Bauteilen besteht. Eine Tafel braucht ein <see cref="Canvas"/> im
    /// Weltraum samt <c>RectTransform</c>, und beides von Hand in eine
    /// Prefab-Datei zu schreiben ist fehleranfaellig -- ein falsches Feld,
    /// und Unity meldet eine beschaedigte Datei statt eines Tippfehlers.
    ///
    /// <see cref="MatrixDisplayPanel"/> baut seinen Inhalt ohnehin selbst
    /// auf. Dass es sich auch selbst anlegen kann, ist derselbe Gedanke
    /// einen Schritt weiter: Es gibt kein Asset, das fehlen oder falsch
    /// eingestellt ankommen kann.
    ///
    /// WANN NICHT
    /// ----------
    /// Wer die Tafel irgendwo anders in der Szene haben will -- an der Wand,
    /// am Handgelenk, auf einem Monitor --, weist sie dem Feld
    /// <c>Panel</c> zu. Dann wird hier nichts angelegt.
    /// </summary>
    public static class PanelFactory
    {
        /// <summary>
        /// Eine Tafel unter <paramref name="parent"/>, um
        /// <paramref name="offset"/> verschoben.
        /// </summary>
        public static MatrixDisplayPanel Create(Transform parent, string name, Vector3 offset)
        {
            // Canvas zuerst: MatrixDisplayPanel verlangt ihn ueber
            // RequireComponent, und Unity legt den RectTransform mit an.
            var go = new GameObject(name, typeof(Canvas));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = offset;

            return go.AddComponent<MatrixDisplayPanel>();
        }
    }
}
