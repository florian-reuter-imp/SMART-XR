using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Nummeriert Wegpunkte im Raum: 1, 2, 3 ueber jedem Punkt, zur Kamera
    /// gedreht, immer obenauf.
    ///
    /// Befund aus der Brille am 12.11.: *"kleinen editor fuer pfadpunkte und
    /// Beschriftung an diese im 3d raum (1, 2, 3,)"*. Die Punkte selbst sind
    /// Kugeln, die man greifen kann; ohne Nummer weiss man nach dem dritten
    /// nicht mehr, welcher der erste war und in welcher Reihenfolge die Bahn
    /// faehrt.
    ///
    /// Die Liste gehoert dem Stand; dieses Bauteil fragt sie je Bild ab und
    /// haelt genau so viele Schilder, wie es Punkte gibt.
    /// </summary>
    public sealed class WaypointLabels : MonoBehaviour
    {
        /// <summary>Wie viele Punkte es gerade gibt.</summary>
        public Func<int> Count;

        /// <summary>Der Punkt mit diesem Index, oder null.</summary>
        public Func<int, Transform> At;

        /// <summary>Schriftgroesse in den Einheiten von TextMeshPro im Raum; 0,45 sind rund 5 cm.</summary>
        public float Size = 0.45f;

        /// <summary>Abstand des Schilds ueber dem Punkt in Metern.</summary>
        public float Above = 0.05f;

        /// <summary>Welcher Punkt hervorgehoben wird (gelb und groesser), oder -1.</summary>
        public Func<int> Highlighted;

        /// <summary>Kurzer Zusatz hinter der Nummer, etwa die Bewegungsart.</summary>
        public Func<int, string> Suffix;

        private readonly List<TextMeshPro> schilder = new List<TextMeshPro>();

        private void LateUpdate()
        {
            int n = Count?.Invoke() ?? 0;
            while (schilder.Count < n) schilder.Add(Neu());

            Camera kamera = Camera.main;
            for (int i = 0; i < schilder.Count; i++)
            {
                Transform punkt = i < n ? At?.Invoke(i) : null;
                TextMeshPro schild = schilder[i];
                if (punkt == null)
                {
                    schild.gameObject.SetActive(false);
                    continue;
                }
                schild.gameObject.SetActive(true);
                string zusatz = Suffix?.Invoke(i);
                schild.text = string.IsNullOrEmpty(zusatz)
                    ? (i + 1).ToString()
                    : (i + 1) + " " + zusatz;
                bool hell = Highlighted != null && Highlighted() == i;
                schild.color = hell ? new Color(1f, 0.85f, 0.2f) : Color.white;
                schild.fontSize = hell ? Size * 1.5f : Size;
                schild.transform.position = punkt.position + Vector3.up * Above;
                if (kamera != null)
                    schild.transform.rotation = Quaternion.LookRotation(
                        schild.transform.position - kamera.transform.position);
            }
        }

        private TextMeshPro Neu()
        {
            var go = new GameObject("Wegpunktschild");
            go.transform.SetParent(transform, false);
            TextMeshPro schild = go.AddComponent<TextMeshPro>();
            schild.fontSize = Size;
            // Unten buendig und von unten nach oben: Seit am Schild auch der
            // Zweig steht, hat es mehrere Zeilen, und mittig zentriert
            // wuchsen sie nach unten in die Kugel hinein. Das Rechteck ist
            // flach, der Bezugspunkt seine Unterkante; der Text laeuft nach
            // oben ueber.
            schild.alignment = TextAlignmentOptions.Bottom;
            schild.rectTransform.pivot = new Vector2(0.5f, 0f);
            schild.rectTransform.sizeDelta = new Vector2(2f, 0.05f);
            schild.color = Color.white;

            // Immer obenauf, damit die Nummer nicht in der Kugel oder im
            // Greifer verschwindet.
            Shader oben = SmartXR.Kinematics.Visuals.VisualMaterial.FindNamed(
                SmartXR.Kinematics.Visuals.VisualMaterial.TextOverlayShaderName);
            if (oben != null && schild.fontSharedMaterial != null)
            {
                var m = new Material(schild.fontSharedMaterial) { shader = oben };
                schild.fontSharedMaterial = m;
            }
            return schild;
        }
    }
}
