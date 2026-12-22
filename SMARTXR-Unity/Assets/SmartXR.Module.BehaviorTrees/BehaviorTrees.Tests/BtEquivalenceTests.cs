using System;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using UnityEngine;

namespace SmartXR.BehaviorTrees.Tests
{
    /// <summary>
    /// Goldene Spuren: Der lokale Laeufer muss Tick fuer Tick denselben
    /// Zustand je Knoten melden, den BehaviorTree.CPP v4 nach den Regeln
    /// seiner Knoten haette.
    ///
    /// Die Faelle stehen als Daten in <c>Equivalence/*.json</c>: Baum als
    /// XML, je Schritt Uhrzeit, Signale und die Antwort des Bewegungsziels,
    /// dazu das erwartete Ergebnis und der Zustand jedes Knotens. Hergeleitet
    /// von Hand aus den Quellen von BehaviorTree.CPP v4, die Regel steht im
    /// Feld <c>rule</c>. Dieselben Dateien kann ein Pruefstand auf der
    /// ROS-Seite gegen die echte Bibliothek abspielen.
    /// </summary>
    public class BtEquivalenceTests
    {
        [SetUp]
        public void Setup() => BtSignals.Clear();

        // Sequence merkt sich das laufende Kind; fertige Kinder werden nicht
        // erneut getickt, am Ende alle auf Idle (sequence_node.cpp).
        [Test]
        public void SequenceOfActions() => Abspielen("sequence_of_actions");

        // Fallback merkt sich das laufende Kind und prueft eine gescheiterte
        // Bedingung nicht erneut (fallback_node.cpp).
        [Test]
        public void FallbackKeepsItsPlace() => Abspielen("fallback_keeps_its_place");

        // ReactiveFallback beginnt jeden Tick vorn; eine erfuellte Bedingung
        // haelt die laufende Aktion an (reactive_fallback.cpp).
        [Test]
        public void ReactiveFallbackConditionFlips() => Abspielen("reactive_fallback_condition_flips");

        // ReactiveSequence prueft den Waechter jeden Tick; faellt er weg, wird
        // die Aktion angehalten und die Sequenz scheitert (reactive_sequence.cpp).
        [Test]
        public void ReactiveSequenceGuard() => Abspielen("reactive_sequence_guard");

        // Wait ist eine StatefulActionNode: erster Tick RUNNING, dann nach der
        // Zeit SUCCESS (bt_server.cpp, action_node.cpp).
        [Test]
        public void WaitThenSignal() => Abspielen("wait_then_signal");

        // Verschachtelt: jeder Steuerknoten fuehrt seinen eigenen Index und
        // setzt seine Kinder bei Abschluss zurueck.
        [Test]
        public void NestedFallbackInSequence() => Abspielen("nested_fallback_in_sequence");

        // ------------------------------------------------------------------

        [Serializable]
        private class Fall
        {
            public string name;
            public string rule;
            public string xml;
            public Schritt[] steps;
        }

        [Serializable]
        private class Schritt
        {
            public float time;
            public string motion;
            public Signal[] signals;
            public string result;
            public bool motion_halted;
            public Eintrag[] nodes;
        }

        [Serializable]
        private class Signal
        {
            public string name;
            public bool value;
        }

        [Serializable]
        private class Eintrag
        {
            public string name;
            public string status;
        }

        /// <summary>Bewegungsziel, das antwortet, was der Schritt vorgibt.</summary>
        private sealed class Drehbuch : IBtMotionTarget
        {
            public BtNodeStatus Antwort = BtNodeStatus.Running;
            public bool Angehalten;

            public bool BeginJoints(float[] radians, out string problem)
            {
                problem = null;
                return true;
            }

            public bool BeginPose(Vector3 position, Quaternion rotation, out string problem)
            {
                problem = null;
                return true;
            }

            public BtNodeStatus Poll() => Antwort;

            public void Halt() => Angehalten = true;
        }

        private static string Ordner([CallerFilePath] string pfad = "")
            => Path.Combine(Path.GetDirectoryName(pfad) ?? "", "Equivalence");

        private static BtNodeStatus Lesen(string text)
        {
            switch ((text ?? "").ToUpperInvariant())
            {
                case "RUNNING": return BtNodeStatus.Running;
                case "SUCCESS": return BtNodeStatus.Success;
                case "FAILURE": return BtNodeStatus.Failure;
                default: return BtNodeStatus.Idle;
            }
        }

        private static string Ergebnis(BtRunState s)
            => s == BtRunState.Running ? "RUNNING"
             : s == BtRunState.Success ? "SUCCESS"
             : s == BtRunState.Failure ? "FAILURE"
             : s.ToString().ToUpperInvariant();

        private static void Abspielen(string name)
        {
            string datei = Path.Combine(Ordner(), name + ".json");
            Assert.That(File.Exists(datei), Is.True, "Fall fehlt: " + datei);
            Fall fall = JsonUtility.FromJson<Fall>(File.ReadAllText(datei));
            Assert.IsNotNull(fall?.steps, "Fall nicht lesbar: " + datei);

            BtTree baum = BtTree.FromXml(fall.xml);
            float uhr = 0f;
            var ziel = new Drehbuch();
            var l = new LocalBtRunner { Motion = ziel, Clock = () => uhr };
            l.Load(baum);
            l.Start();
            Assert.AreEqual(BtRunState.Running, l.Status.State, l.Status.Message);

            int anzahl = 0;
            foreach (BtNode n in baum.Root.Flatten()) anzahl++;

            for (int i = 0; i < fall.steps.Length; i++)
            {
                Schritt s = fall.steps[i];
                string wo = $"{fall.name}, tick {i + 1}";

                uhr = s.time;
                if (s.signals != null)
                    foreach (Signal sig in s.signals) BtSignals.Set(sig.name, sig.value);
                ziel.Antwort = Lesen(string.IsNullOrEmpty(s.motion) ? "running" : s.motion);
                ziel.Angehalten = false;

                l.Update();

                Assert.AreEqual(s.result, Ergebnis(l.Status.State), wo + ": result. " + l.Status.Message);
                Assert.AreEqual(s.motion_halted, ziel.Angehalten, wo + ": motion halted");
                Assert.AreEqual(anzahl, s.nodes.Length, wo + ": every node must be listed");
                foreach (Eintrag e in s.nodes)
                {
                    BtNode knoten = null;
                    foreach (BtNode n in baum.Root.Flatten())
                        if (n.Name == e.name) knoten = n;
                    Assert.IsNotNull(knoten, wo + ": no node named " + e.name);
                    Assert.AreEqual(Lesen(e.status), l.Status.Of(knoten), wo + ": node " + e.name);
                }
            }
        }
    }
}
