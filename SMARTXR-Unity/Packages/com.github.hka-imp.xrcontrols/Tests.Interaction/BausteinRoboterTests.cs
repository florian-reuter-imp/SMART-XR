using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Blocks;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Interaction.Tests
{
    /// <summary>
    /// Der Roboter eines Bausteins (<see cref="BlockRobot"/>): gilt fuer den
    /// Joystick nur, solange der Baustein aktiv ist; sonst bleibt es bei
    /// RobotController.Latest. Edit Mode, Refresh von Hand.
    /// </summary>
    public class BausteinRoboterTests
    {
        private readonly List<GameObject> weg = new List<GameObject>();

        [SetUp]
        public void Leeren() => ResourceArbiter.Reset();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject g in weg) if (g != null) Object.DestroyImmediate(g);
            weg.Clear();
            ResourceArbiter.Reset();
        }

        private GameObject Neu(string name)
        {
            var g = new GameObject(name);
            weg.Add(g);
            return g;
        }

        [Test]
        public void NurAktiverBausteinBestimmtDenRoboter()
        {
            RobotController rc = Neu("Roboter").AddComponent<RobotController>();
            GameObject wurzel = Neu("Baustein");
            ButtonActivation knopf = wurzel.AddComponent<ButtonActivation>();
            FeatureBlock block = wurzel.AddComponent<FeatureBlock>();
            block.Refresh();
            Assert.IsFalse(block.IsActive);

            BlockRobot.Assign(wurzel, rc);
            Assert.IsNull(BlockRobot.Current, "Inaktiv: kein Roboter vom Baustein.");

            knopf.TurnOn();
            block.Refresh();
            Assert.IsTrue(block.IsActive);
            Assert.AreSame(rc, BlockRobot.Current);
            Assert.AreSame(rc, BlockRobot.Target);

            knopf.TurnOff();
            block.Refresh();
            Assert.IsNull(BlockRobot.Current, "Deaktiviert: zurueck zu Latest.");
            Assert.AreSame(RobotController.Latest, BlockRobot.Target);
        }

        [Test]
        public void ZuweisenAnAktivemBausteinGiltSofort()
        {
            RobotController rc = Neu("Roboter").AddComponent<RobotController>();
            GameObject wurzel = Neu("Baustein");
            FeatureBlock block = wurzel.AddComponent<FeatureBlock>();
            block.Refresh();
            Assert.IsTrue(block.IsActive);
            BlockRobot.Assign(wurzel, rc);
            Assert.AreSame(rc, BlockRobot.Current);
        }
    }
}
