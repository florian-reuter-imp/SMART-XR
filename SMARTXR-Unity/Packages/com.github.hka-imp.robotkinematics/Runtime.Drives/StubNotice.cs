using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Meldet einmalig, dass eine noch nicht ausimplementierte Stelle
    /// aufgerufen wurde. Alle Platzhalter tragen den Marker SMARTXR_IK_STUB
    /// im Kommentar, damit sie per Volltextsuche auffindbar sind.
    /// </summary>
    public static class StubNotice
    {
        private static readonly HashSet<string> Seen = new HashSet<string>();

        public static void Once(string member, Object context = null)
        {
            if (!Seen.Add(member)) return;
            Debug.LogWarning(
                $"[SMARTXR_IK_STUB] {member} ist noch ein Platzhalter und liefert " +
                "einen neutralen Wert. Suche nach SMARTXR_IK_STUB, um die offenen " +
                "Stellen zu finden.", context);
        }

        public static void Reset() => Seen.Clear();
    }
}
