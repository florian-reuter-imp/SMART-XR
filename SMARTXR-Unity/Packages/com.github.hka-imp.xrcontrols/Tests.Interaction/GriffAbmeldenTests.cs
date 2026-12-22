using NUnit.Framework;
using SmartXR.Blocks;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Interaction.Tests
{
    /// <summary>
    /// Wer keinen automatischen Griff am Werkzeugpunkt will
    /// (<see cref="TcpTargetGrab"/>), meldet sich ab: ueber
    /// <see cref="RobotController.ExternallyDriven"/>, einen
    /// <see cref="NoAutoGrab"/> am Roboter oder darueber, oder einen
    /// <see cref="FeatureBlock"/> mit <c>AutoGrabRobots = false</c>.
    /// </summary>
    public class GriffAbmeldenTests
    {
        private GameObject wurzel;

        [TearDown]
        public void Aufraeumen()
        {
            if (wurzel != null) Object.DestroyImmediate(wurzel);
            ResourceArbiter.Reset();
        }

        private RobotController Roboter()
        {
            wurzel = new GameObject("Baustein");
            var r = new GameObject("Roboter");
            r.transform.SetParent(wurzel.transform);
            return r.AddComponent<RobotController>();
        }

        [Test]
        public void OhneAbmeldungBekommtErEinenGriff()
        {
            Assert.IsFalse(TcpTargetGrab.OptedOut(Roboter()));
        }

        [Test]
        public void VonRosGefahrenKeinGriff()
        {
            RobotController r = Roboter();
            r.ExternallyDriven = true;
            Assert.IsTrue(TcpTargetGrab.OptedOut(r));
        }

        [Test]
        public void MarkerDarueberKeinGriff()
        {
            RobotController r = Roboter();
            wurzel.AddComponent<NoAutoGrab>();
            Assert.IsTrue(TcpTargetGrab.OptedOut(r));
        }

        [Test]
        public void BausteinOhneGriffeKeinGriff()
        {
            RobotController r = Roboter();
            FeatureBlock b = wurzel.AddComponent<FeatureBlock>();
            Assert.IsFalse(TcpTargetGrab.OptedOut(r), "Vorgabe: Griffe erlaubt.");
            b.AutoGrabRobots = false;
            Assert.IsTrue(TcpTargetGrab.OptedOut(r));
        }
    }
}
