using System.Reflection;
using UnityEngine;

namespace SmartXR.Ros
{
    /// <summary>
    /// Liest den URDF-Gelenknamen, ohne die Laufzeit des URDF-Importers zu
    /// brauchen.
    ///
    /// WARUM NICHT DIREKT UrdfJoint
    /// ----------------------------
    /// Befund vom 16.11.: Der Android-Build brach ab. Die Laufzeit-Assembly
    /// des Importers (Unity.Robotics.URDFImporter) ist nur fuer Editor und
    /// Desktop freigegeben, nicht fuer Android. Wer <c>UrdfJoint</c> beim
    /// Namen nennt, uebersetzt fuer die Quest nicht.
    ///
    /// Hier wird die Komponente deshalb ueber ihren Typnamen gesucht und das
    /// Feld <c>jointName</c> gelesen. Im Editor und auf dem PC liefert das
    /// denselben Wert wie vorher. Auf Android fehlt das Skript im Build ganz,
    /// dann kommt null zurueck, und der Aufrufer nimmt den Objektnamen.
    /// </summary>
    public static class UrdfJointNames
    {
        private const string Typname = "UrdfJoint";
        private const string Feld = "jointName";

        /// <summary>Der URDF-Name des Gelenks an diesem Objekt, oder null.</summary>
        public static string Of(Component traeger)
        {
            if (traeger == null) return null;

            foreach (Component c in traeger.GetComponents<Component>())
            {
                if (c == null) continue; // fehlendes Skript
                System.Type t = c.GetType();
                while (t != null && t.Name != Typname) t = t.BaseType;
                if (t == null) continue;

                FieldInfo f = c.GetType().GetField(Feld,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null && f.GetValue(c) is string s && !string.IsNullOrEmpty(s)) return s;

                PropertyInfo p = c.GetType().GetProperty(Feld,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null && p.GetValue(c) is string s2 && !string.IsNullOrEmpty(s2)) return s2;
            }
            return null;
        }
    }
}
