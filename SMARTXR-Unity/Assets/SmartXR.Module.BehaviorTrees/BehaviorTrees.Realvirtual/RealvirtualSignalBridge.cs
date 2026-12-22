using System.Collections.Generic;
using realvirtual;
using SmartXR.BehaviorTrees;
using UnityEngine;

namespace SmartXR.BehaviorTrees.Realvirtual
{
    /// <summary>
    /// Verbindet die Signale eines Ablaufs mit realvirtual.
    ///
    /// Diese Baugruppe uebersetzt nur Namen in Komponenten und zurueck. Sie
    /// wird uebersetzt, wenn realvirtual Starter im Projekt liegt, und
    /// bleibt sonst weg — der Ablauf selbst, die Oberflaeche und der
    /// ROS-Server haengen nicht daran. Wer realvirtual nicht hat, nimmt
    /// <see cref="BtColliderSignal"/> und kommt zum selben Ergebnis.
    ///
    /// RICHTUNGEN
    /// ----------
    /// Im Ablauf ist der Verhaltensbaum die Steuerung. Also:
    ///   Sensor.Occupied   -> Signal   (die Anlage meldet der Steuerung etwas)
    ///   PLCInputBool      -> Signal   (Eingang der Steuerung, von der Anlage)
    ///   Signal            -> PLCOutputBool  (Ausgang der Steuerung an die Anlage)
    ///
    /// Das entspricht der Zaehlweise von realvirtual: Ein PLCOutput kommt
    /// von der Steuerung, ein PLCInput geht zu ihr. Wer das verwechselt,
    /// baut einen Ablauf, der sich selbst zuhoert.
    ///
    /// EINRICHTEN
    /// ----------
    /// Baustein in die Szene legen. Ohne Eintraege sucht er selbst: jeder
    /// <c>Sensor</c> wird unter seinem Objektnamen in Kleinbuchstaben
    /// veroeffentlicht. Fuer sprechende Namen die Liste benutzen.
    /// </summary>
    public class RealvirtualSignalBridge : MonoBehaviour
    {
        [System.Serializable]
        public class SensorBinding
        {
            [Tooltip("Name of the signal in the flow.")]
            public string SignalName;

            public Sensor Sensor;
        }

        [System.Serializable]
        public class OutputBinding
        {
            [Tooltip("Name of the signal in the flow.")]
            public string SignalName;

            [Tooltip("Set when the flow sets the signal.")]
            public PLCOutputBool Output;
        }

        [Header("Plant reports to the flow")]
        public List<SensorBinding> Sensors = new List<SensorBinding>();
        public List<PLCInputBool> Inputs = new List<PLCInputBool>();

        [Header("Flow actuates the plant")]
        public List<OutputBinding> Outputs = new List<OutputBinding>();

        [Tooltip("Without entries, find all sensors of the scene automatically.")]
        public bool FindSensorsAutomatically = true;

        private readonly Dictionary<string, PLCOutputBool> _ausgaenge =
            new Dictionary<string, PLCOutputBool>();

        private void OnEnable()
        {
            if (FindSensorsAutomatically && Sensors.Count == 0)
            {
                foreach (Sensor s in FindObjectsByType<Sensor>(FindObjectsSortMode.None))
                    Sensors.Add(new SensorBinding { SignalName = Normalize(s.name), Sensor = s });
                if (Sensors.Count > 0)
                    Debug.Log($"[RealvirtualSignalBridge] {Sensors.Count} sensors found.", this);
            }

            _ausgaenge.Clear();
            foreach (OutputBinding o in Outputs)
                if (o?.Output != null && !string.IsNullOrEmpty(o.SignalName))
                    _ausgaenge[o.SignalName] = o.Output;

            BtSignals.Changed += OnSignalChanged;
        }

        private void OnDisable() => BtSignals.Changed -= OnSignalChanged;

        private void Update()
        {
            // Sensoren abfragen. BtSignals meldet nur echte Wechsel weiter,
            // deshalb ist das billiger, als es aussieht.
            foreach (SensorBinding b in Sensors)
            {
                if (b?.Sensor == null || string.IsNullOrEmpty(b.SignalName)) continue;
                BtSignals.Set(b.SignalName, b.Sensor.Occupied);
            }

            foreach (PLCInputBool e in Inputs)
            {
                if (e == null) continue;
                BtSignals.Set(Normalize(e.name), e.Value);
            }
        }

        private void OnSignalChanged(string name, bool wert)
        {
            if (_ausgaenge.TryGetValue(name, out PLCOutputBool ausgang) && ausgang != null)
                ausgang.Value = wert;
        }

        private static string Normalize(string name)
            => string.IsNullOrEmpty(name) ? name : name.Trim().ToLowerInvariant().Replace(' ', '_');
    }
}
