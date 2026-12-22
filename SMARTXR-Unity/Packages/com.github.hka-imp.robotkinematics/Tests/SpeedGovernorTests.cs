using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Begrenzung von Antriebsgeschwindigkeiten.
    ///
    /// Die Umsetzung fuer realvirtual-Drives laesst sich hier nicht pruefen
    /// -- sie braucht das Fremdpaket. Pruefbar ist das, worauf ein
    /// Sicherheitsbauteil sich verlassen muss: dass die Gelenkliste richtig
    /// abgearbeitet wird, dass nicht-regelbare Gelenke uebersprungen statt
    /// uebergangen werden, und dass die Zahl zurueckkommt, mit der man einen
    /// stillen Ausfall von einem richtigen Ergebnis unterscheidet.
    /// </summary>
    public class SpeedGovernorTests
    {
        /// <summary>Ein Gelenk, das sich bremsen laesst -- wie ein realvirtual-Drive.</summary>
        private sealed class GovernedJoint : IJointActuator, ISpeedGovernor
        {
            public float Nominal = 1f;
            public float Effective = 1f;
            public bool Halted;
            public int Haltungen, Freigaben;

            public float SpeedFactor
            {
                get => _factor;
                set
                {
                    _factor = Mathf.Max(0f, value);
                    if (!Halted) Effective = Nominal * _factor;
                }
            }
            private float _factor = 1f;

            public bool IsHalted => Halted;

            public void Halt()
            {
                Halted = true;
                Effective = 0f;
                Haltungen++;
            }

            public void Release()
            {
                Halted = false;
                Effective = Nominal * _factor;
                Freigaben++;
            }

            public string Name => "gebremst";
            public Transform Transform => null;
            public Component Source => null;
            public JointKind Kind => JointKind.Revolute;
            public Vector3 AxisInOwnFrame => Vector3.up;
            public float Position => 0f;
            public bool HasLimits => false;
            public float Lower => 0f;
            public float Upper => 0f;
            public void SetPosition(float value, bool immediate) { }
        }

        /// <summary>
        /// Ein Gelenk, das sich nicht bremsen laesst -- wie ein Articulation
        /// Body, der nur seinem Sollwert folgt.
        /// </summary>
        private sealed class PlainJoint : IJointActuator
        {
            public string Name => "ungebremst";
            public Transform Transform => null;
            public Component Source => null;
            public JointKind Kind => JointKind.Revolute;
            public Vector3 AxisInOwnFrame => Vector3.up;
            public float Position => 0f;
            public bool HasLimits => false;
            public float Lower => 0f;
            public float Upper => 0f;
            public void SetPosition(float value, bool immediate) { }
        }

        private static List<IJointActuator> Gemischt(int gebremst, int ungebremst)
        {
            var liste = new List<IJointActuator>();
            for (int i = 0; i < gebremst; i++) liste.Add(new GovernedJoint());
            for (int i = 0; i < ungebremst; i++) liste.Add(new PlainJoint());
            return liste;
        }

        // ── Zaehlen ─────────────────────────────────────────────────────────

        [Test]
        public void GezaehltWerdenNurDieGelenkeDieEsKoennen()
        {
            Assert.AreEqual(4, SpeedGovernors.Count(Gemischt(4, 2)));
            Assert.AreEqual(0, SpeedGovernors.Count(Gemischt(0, 6)));
        }

        [Test]
        public void NullRegelbareGelenkeSindKeinFehlerSondernDerArticulationFall()
        {
            // Bei Articulation Bodies ist null der richtige Wert: Dort
            // bremst die Bahn, nicht das Gelenk. Deshalb darf hier nichts
            // werfen und nichts klagen -- die Zahl ist die Auskunft.
            List<IJointActuator> nurEinfach = Gemischt(0, 6);

            Assert.AreEqual(0, SpeedGovernors.Apply(nurEinfach, 0.3f));
            Assert.AreEqual(0, SpeedGovernors.Halt(nurEinfach));
            Assert.AreEqual(0, SpeedGovernors.Release(nurEinfach));
        }

        [Test]
        public void EineLeereOderFehlendeListeWirftNicht()
        {
            // Ein Sicherheitsbauteil ruft das in Awake, bevor die Kette
            // gelesen ist. Eine Ausnahme waere dort das Letzte, was man
            // will.
            Assert.AreEqual(0, SpeedGovernors.Count(null));
            Assert.AreEqual(0, SpeedGovernors.Apply(null, 0.5f));
            Assert.AreEqual(0, SpeedGovernors.Halt(null));
            Assert.AreEqual(0, SpeedGovernors.Release(null));
            Assert.AreEqual(0, SpeedGovernors.Apply(new List<IJointActuator>(), 0.5f));
        }

        // ── Bremsen ─────────────────────────────────────────────────────────

        [Test]
        public void DerFaktorWirktAufAlleRegelbarenGelenke()
        {
            List<IJointActuator> liste = Gemischt(3, 1);

            Assert.AreEqual(3, SpeedGovernors.Apply(liste, 0.25f));

            foreach (IJointActuator j in liste)
            {
                if (j is GovernedJoint g)
                    Assert.AreEqual(0.25f, g.Effective, 1e-6f);
            }
        }

        [Test]
        public void ZweimalBremsenBremstNichtZweimal()
        {
            // Der Fehler, den die alte Fassung von Hand umgehen musste: Weil
            // SpeedOverride ein absoluter Wert ist und kein Faktor, bremst
            // zweimal 0,5 auf ein Viertel -- und der Weg zurueck auf die
            // ursprueng­liche Geschwindigkeit ist verloren. Der Faktor
            // bezieht sich deshalb immer auf den gemerkten Ausgangswert.
            var j = new GovernedJoint { Nominal = 2f };
            var liste = new List<IJointActuator> { j };

            SpeedGovernors.Apply(liste, 0.5f);
            SpeedGovernors.Apply(liste, 0.5f);

            Assert.AreEqual(1f, j.Effective, 1e-6f, "2 * 0,5 = 1, nicht 0,5.");
        }

        [Test]
        public void DerWegZurueckAufEinsFuehrtZurAusgangsgeschwindigkeit()
        {
            var j = new GovernedJoint { Nominal = 1.75f };
            var liste = new List<IJointActuator> { j };

            SpeedGovernors.Apply(liste, 0.1f);
            SpeedGovernors.Apply(liste, 1f);

            Assert.AreEqual(1.75f, j.Effective, 1e-6f);
        }

        [Test]
        public void EinNegativerFaktorWirdAufNullBegrenzt()
        {
            var j = new GovernedJoint();
            SpeedGovernors.Apply(new List<IJointActuator> { j }, -3f);

            Assert.AreEqual(0f, j.SpeedFactor, 1e-6f);
            Assert.AreEqual(0f, j.Effective, 1e-6f);
        }

        // ── Anhalten ────────────────────────────────────────────────────────

        [Test]
        public void HaltenIstNichtDasselbeWieFaktorNull()
        {
            // Beides laesst den Antrieb stehen, aber nur das Halten verwirft
            // sein Ziel. Nach Faktor 0 faehrt er beim Freigeben zum alten
            // Ziel los -- in einer Haltezone genau das, was nicht passieren
            // darf.
            var mitFaktor = new GovernedJoint();
            var mitHalt = new GovernedJoint();

            SpeedGovernors.Apply(new List<IJointActuator> { mitFaktor }, 0f);
            SpeedGovernors.Halt(new List<IJointActuator> { mitHalt });

            Assert.AreEqual(0f, mitFaktor.Effective, 1e-6f);
            Assert.AreEqual(0f, mitHalt.Effective, 1e-6f);

            Assert.IsFalse(mitFaktor.IsHalted, "Faktor 0 ist kein Halt.");
            Assert.IsTrue(mitHalt.IsHalted);
        }

        [Test]
        public void FreigebenNimmtHaltUndBremseZurueck()
        {
            // Sonst bleibt nach einer Haltezone die Bremse der Langsamzone
            // liegen, und der Roboter ist danach dauerhaft langsam, ohne
            // dass eine Zone aktiv ist. Das ist der Fehler, den man erst
            // Minuten spaeter bemerkt.
            var j = new GovernedJoint { Nominal = 1f };
            var liste = new List<IJointActuator> { j };

            SpeedGovernors.Apply(liste, 0.3f);
            SpeedGovernors.Halt(liste);
            SpeedGovernors.Release(liste);

            Assert.IsFalse(j.IsHalted);
            Assert.AreEqual(1f, j.SpeedFactor, 1e-6f, "Die Bremse muss mit weg.");
            Assert.AreEqual(1f, j.Effective, 1e-6f);
        }

        [Test]
        public void HaltenWaehrendEinerBremseUeberschreibtSieNichtDauerhaft()
        {
            var j = new GovernedJoint();
            var liste = new List<IJointActuator> { j };

            SpeedGovernors.Apply(liste, 0.4f);
            SpeedGovernors.Halt(liste);

            Assert.AreEqual(0.4f, j.SpeedFactor, 1e-6f,
                "Der Faktor bleibt gemerkt, auch wenn der Halt ihn ueberdeckt.");
            Assert.AreEqual(0f, j.Effective, 1e-6f);
        }

        [Test]
        public void JedesGelenkWirdGenauEinmalAngefasst()
        {
            List<IJointActuator> liste = Gemischt(3, 3);

            SpeedGovernors.Halt(liste);
            SpeedGovernors.Release(liste);

            foreach (IJointActuator a in liste)
            {
                if (!(a is GovernedJoint g)) continue;
                Assert.AreEqual(1, g.Haltungen);
                Assert.AreEqual(1, g.Freigaben);
            }
        }
    }
}
