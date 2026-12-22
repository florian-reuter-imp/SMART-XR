using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.BehaviorTrees
{
    public enum BtNodeStatus { Idle, Running, Success, Failure }

    public enum BtRunState { NoBackend, NoTree, Idle, Running, Success, Failure, Error }

    /// <summary>Was die Oberflaeche anzeigt: Gesamtzustand plus Zustand je Knoten.</summary>
    public sealed class BtStatus
    {
        public BtRunState State = BtRunState.NoTree;
        public long Tick;
        public string Message = "";

        /// <summary>Zustand je Knotenname. Der Name ist der Schluessel, weil
        /// er das einzige ist, was Oberflaeche und Server gemeinsam kennen.</summary>
        public readonly Dictionary<string, BtNodeStatus> Nodes =
            new Dictionary<string, BtNodeStatus>();

        /// <summary>
        /// Wie jeder Knoten zuletzt geendet hat, Erfolg oder Misserfolg.
        ///
        /// Noetig, weil BehaviorTree.CPP fertige Kinder sofort auf Idle
        /// zuruecksetzt: Ohne dieses Gedaechtnis saehe man von einer
        /// gescheiterten Bedingung nichts mehr, sobald der Fallback weiter
        /// ist. Je Lauf geleert.
        /// </summary>
        public readonly Dictionary<string, BtNodeStatus> LastResults =
            new Dictionary<string, BtNodeStatus>();

        public BtNodeStatus Of(BtNode node)
            => node != null && Nodes.TryGetValue(node.Name ?? "", out BtNodeStatus s)
               ? s : BtNodeStatus.Idle;

        /// <summary>Letztes Ende des Knotens in diesem Lauf, sonst Idle.</summary>
        public BtNodeStatus LastOf(BtNode node)
            => node != null && LastResults.TryGetValue(node.Name ?? "", out BtNodeStatus s)
               ? s : BtNodeStatus.Idle;

        public string StateText => State switch
        {
            BtRunState.NoBackend => "no runner",
            BtRunState.NoTree => "no tree loaded",
            BtRunState.Idle => "ready",
            BtRunState.Running => "running",
            BtRunState.Success => "success",
            BtRunState.Failure => "failure",
            _ => "error"
        };
    }

    /// <summary>
    /// Wer einen Ablauf ausfuehren kann.
    ///
    /// Zwei Umsetzungen: <see cref="LocalBtRunner"/> rechnet in Unity,
    /// <c>RosBtBackend</c> schickt den Baum an den Server in ROS. Die
    /// Oberflaeche kennt nur diese Schnittstelle — deshalb laesst sich mit
    /// und ohne Docker arbeiten, und der Unterschied ist eine Zeile in der
    /// Anzeige.
    /// </summary>
    public interface IBtBackend
    {
        string Name { get; }
        bool IsAvailable { get; }

        void Load(BtTree tree);
        void Start();
        void Stop();

        /// <summary>Jeden Frame aufgerufen. Der lokale Laeufer rechnet hier.</summary>
        void Update();

        BtStatus Status { get; }
    }

    /// <summary>
    /// Fuer einen Ausfuehrer, der einen Roboter ausserhalb von Unity faehrt
    /// (<c>RosBtBackend</c>): die Gelenkstellung dieses Roboters, damit die
    /// Szene ihn zeigen kann.
    ///
    /// WARUM EINE EIGENE SCHNITTSTELLE
    /// -------------------------------
    /// Der Stand "Behavior trees" zeigt im ROS-Betrieb den SO-101 des
    /// Containers live. Die Gelenkwerte kommen aus /joint_states, also aus ROS,
    /// und diese Assembly darf ROS nicht kennen. Die Bruecke liest sie, der
    /// Stand fragt ueber diese Schnittstelle. Wer sie nicht umsetzt, hat eben
    /// keinen Roboter zu zeigen.
    /// </summary>
    public interface IBtJointStateSource
    {
        /// <summary>
        /// Zeitpunkt der letzten Gelenkstellung (Time.realtimeSinceStartup),
        /// NegativeInfinity, solange keine kam.
        /// </summary>
        float JointStateTime { get; }

        /// <summary>Der letzte Wert des Gelenks mit diesem Namen, in Bogenmass.</summary>
        bool TryGetJoint(string name, out float radians);
    }

    /// <summary>
    /// Ziel fuer Bewegungsknoten, wenn der Ablauf in Unity laeuft.
    ///
    /// Absichtlich so klein: Die Baeume sollen nichts ueber Antriebe wissen.
    /// Wer einen Roboter in der Szene hat, setzt eine Umsetzung davon neben
    /// das Bedienfeld — mit realvirtual, mit eigenen Antrieben oder gar
    /// nicht. Fehlt sie, scheitern nur die Bewegungsknoten, und das sagt die
    /// Anzeige auch.
    /// </summary>
    public interface IBtMotionTarget
    {
        bool BeginJoints(float[] radians, out string problem);
        bool BeginPose(Vector3 position, Quaternion rotation, out string problem);

        /// <summary>Laeuft die Bewegung noch, ist sie fertig oder gescheitert?</summary>
        BtNodeStatus Poll();

        /// <summary>
        /// Bricht die laufende Bewegung ab. Gerufen, wenn der Baum den
        /// Bewegungsknoten anhaelt (onHalted in BehaviorTree.CPP). Mit leerer
        /// Vorgabe, damit bestehende Ziele weiter uebersetzen.
        /// </summary>
        void Halt() { }
    }

    /// <summary>
    /// Sensoren und Stellsignale, bei Namen genannt.
    ///
    /// Das ist die Stelle, an der die Szene an den Ablauf andockt — und zwar
    /// unabhaengig davon, woher ein Signal kommt: ein realvirtual-Sensor,
    /// ein Kollisionsbereich, eine Taste oder spaeter ein echter Geber. Alle
    /// schreiben hier denselben Namen, und der Ablauf fragt ihn ab.
    /// </summary>
    public static class BtSignals
    {
        private static readonly Dictionary<string, bool> Werte = new Dictionary<string, bool>();

        /// <summary>Wird gerufen, wenn sich ein Signal aendert — die
        /// ROS-Anbindung haengt sich hier ein und sendet es weiter.</summary>
        public static event Action<string, bool> Changed;

        public static bool Get(string name)
            => !string.IsNullOrEmpty(name) && Werte.TryGetValue(name, out bool w) && w;

        public static void Set(string name, bool wert)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (Werte.TryGetValue(name, out bool alt) && alt == wert) return;
            Werte[name] = wert;
            Changed?.Invoke(name, wert);
        }

        public static IEnumerable<KeyValuePair<string, bool>> All => Werte;

        /// <summary>Nur fuer Tests.</summary>
        public static void Clear() => Werte.Clear();
    }
}
