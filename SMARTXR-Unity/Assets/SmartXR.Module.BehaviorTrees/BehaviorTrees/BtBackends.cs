using System.Collections.Generic;

namespace SmartXR.BehaviorTrees
{
    /// <summary>
    /// Wer gerade einen Ablauf ausfuehren kann.
    ///
    /// Die Oberflaeche darf den ROS-Ausfuehrer nicht kennen — sonst braeuchte
    /// sie das ROS-Paket, und dann liefe das Lehrsystem nicht mehr ohne
    /// Docker. Deshalb tragen sich die Ausfuehrer hier ein, und das
    /// Bedienfeld sucht sich einen aus. Der lokale Laeufer ist immer dabei,
    /// als Rueckfall.
    /// </summary>
    public static class BtBackends
    {
        private static readonly List<IBtBackend> Liste = new List<IBtBackend>();

        public static IReadOnlyList<IBtBackend> All => Liste;

        public static void Register(IBtBackend backend)
        {
            if (backend != null && !Liste.Contains(backend))
                Liste.Add(backend);
        }

        public static void Unregister(IBtBackend backend) => Liste.Remove(backend);

        /// <summary>
        /// Der bevorzugte Ausfuehrer: der erste eingetragene, der bereit ist.
        /// Das ist in der Regel ROS, wenn der Stapel laeuft, sonst der
        /// lokale.
        /// </summary>
        public static IBtBackend Preferred(IBtBackend rueckfall)
        {
            foreach (IBtBackend b in Liste)
                if (b != null && b.IsAvailable && b != rueckfall)
                    return b;
            return rueckfall;
        }
    }
}
