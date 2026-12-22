namespace SmartXR.Kinematics
{
    /// <summary>
    /// Eine geschlossene Loesung der Rueckwaertstransformation:
    /// Achswinkel in Radiant, dazu die Angabe, ob sie ueberhaupt
    /// zustande kam.
    /// </summary>
    public struct IkSolution
    {
        /// <summary>Wahr, wenn die Pose mit dieser Konfiguration erreichbar ist.</summary>
        public bool Reachable;

        /// <summary>Achswinkel in Radiant, in Herstellerzaehlweise.</summary>
        public float[] Joints;

        /// <summary>Grund, falls nicht erreichbar — sonst leer.</summary>
        public string Note;

        public static IkSolution Unreachable(int jointCount, string note) => new IkSolution
        {
            Reachable = false,
            Joints = new float[jointCount],
            Note = note
        };
    }
}
