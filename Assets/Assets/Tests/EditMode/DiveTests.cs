using NUnit.Framework;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class DiveTests
    {
        private static PlayerBody Body(int side = -1, double x = -6.0, double z = 0.0)
        {
            return new PlayerBody(side, new Vec3d(x, 0.0, z));
        }

        private static void Run(PlayerBody b, BodyInput i, int ticks) { for (int n = 0; n < ticks; n++) b.Step(i); }

        [Test]
        public void Dive_GoesAlongTheStick_AtDiveSpeed_ForTheLunge()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0, 1, false, true));
            Assert.IsTrue(b.IsDiving);
            Assert.IsTrue(b.IsDown);
            Assert.AreEqual(5.5, b.Velocity.Z, 1e-9);
            Assert.AreEqual(0.0, b.Velocity.X, 1e-9);
            Run(b, BodyInput.None, 30);
            Assert.AreEqual(5.5, b.Velocity.Z, 1e-9);   // still lunging at full speed
        }

        [Test]
        public void Dive_TotalDistance_LungePlusSlide()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0, 1, false, true));
            Run(b, BodyInput.None, 400);
            double expected = 5.5 * 0.3 + 5.5 * 5.5 / (2.0 * 10.0);   // 3.16 m
            Assert.AreEqual(expected, b.Position.Z, 0.1);
            Assert.AreEqual(0.0, b.HorizontalSpeed, 1e-12);
        }

        [Test]
        public void DiveTimeline_LungeSlideGetUp_ThenControlReturns()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0, 1, false, true));
            int ticks = 1;
            while (b.IsDiving && ticks < 1000) { b.Step(BodyInput.None); ticks++; }
            Assert.AreEqual(0.3 + 0.55, ticks / 120.0, 0.03);          // lunge + slide
            Assert.IsFalse(b.IsDiving);
            Assert.IsTrue(b.IsDown);                                   // getting up
            while (b.IsDown && ticks < 2000) { b.Step(BodyInput.None); ticks++; }
            Assert.AreEqual(0.3 + 0.55 + 0.5, ticks / 120.0, 0.04);
            Assert.IsFalse(b.IsDown);
            double z = b.Position.Z;
            Run(b, new BodyInput(0, -1), 30);
            Assert.Less(b.Position.Z, z);                              // can move again
        }

        [Test]
        public void WhileDown_NoSteering_NoJump_NoSecondDive()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0, 1, false, true));
            Run(b, new BodyInput(0, -1, true, true), 20);
            Assert.AreEqual(5.5, b.Velocity.Z, 1e-9);
            Assert.AreEqual(0.0, b.Position.Y, 1e-12);
            // lying still in the get-up phase: the stick does nothing
            while (b.IsDiving) b.Step(BodyInput.None);
            double z = b.Position.Z;
            Run(b, new BodyInput(0, -1), 30);
            Assert.AreEqual(z, b.Position.Z, 1e-12);
        }

        [Test]
        public void IdleStick_DivesTheWayTheyFace_OrTowardsTheNet()
        {
            PlayerBody b = Body(-1, -6.0, 0.0);
            Run(b, new BodyInput(0, -1), 10);
            Run(b, BodyInput.None, 60);
            b.Step(new BodyInput(0, 0, false, true));
            Assert.Less(b.Velocity.Z, 0.0);
            PlayerBody c = Body(-1, -6.0, 0.0);
            c.Step(new BodyInput(0, 0, false, true));
            Assert.AreEqual(5.5, c.Velocity.X, 1e-9);           // side -1: the net is at +X
            PlayerBody d = Body(1, 6.0, 0.0);
            d.Step(new BodyInput(0, 0, false, true));
            Assert.AreEqual(-5.5, d.Velocity.X, 1e-9);
        }

        [Test]
        public void CannotDive_InTheAir()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0, 0, true));
            b.Step(new BodyInput(1, 0, false, true));
            Assert.IsFalse(b.IsDown);
            Assert.IsTrue(b.IsAirborne);
        }

        [Test]
        public void HandsAreLow_WhileDown()
        {
            PlayerBody b = Body();
            Assert.AreEqual(2.45, b.HandHeight, 1e-12);
            b.Step(new BodyInput(0, 1, false, true));
            Assert.AreEqual(0.3, b.HandHeight, 1e-12);
            Run(b, BodyInput.None, 400);
            Assert.AreEqual(2.45, b.HandHeight, 1e-12);
        }

        [Test]
        public void CanPlay_Dive_Bounds_AndOnlyWhileDiving()
        {
            PlayerBody b = Body(-1, -6.0, 0.0);
            Assert.IsFalse(b.CanPlay(ContactAction.Dive, new Vec3d(-6.0, 0.3, 0.0)));   // not diving
            b.Step(new BodyInput(0, 1, false, true));
            Vec3d at = new Vec3d(b.Position.X, 0.3, b.Position.Z);
            Assert.IsTrue(b.CanPlay(ContactAction.Dive, at));
            Assert.IsTrue(b.CanPlay(ContactAction.Dive, new Vec3d(b.Position.X, 0.1, b.Position.Z)));
            Assert.IsFalse(b.CanPlay(ContactAction.Dive, new Vec3d(b.Position.X, 0.09, b.Position.Z)));
            Assert.IsTrue(b.CanPlay(ContactAction.Dive, new Vec3d(b.Position.X, 0.7, b.Position.Z)));
            Assert.IsFalse(b.CanPlay(ContactAction.Dive, new Vec3d(b.Position.X, 0.71, b.Position.Z)));
            Assert.IsTrue(b.CanPlay(ContactAction.Dive, new Vec3d(b.Position.X + 1.0, 0.3, b.Position.Z)));
            Assert.IsFalse(b.CanPlay(ContactAction.Dive, new Vec3d(b.Position.X + 1.01, 0.3, b.Position.Z)));
        }

        [Test]
        public void WhileDown_NormalContactsAreImpossible()
        {
            PlayerBody b = Body(-1, -6.0, 0.0);
            b.Step(new BodyInput(0, 1, false, true));
            Vec3d at = new Vec3d(b.Position.X, 1.0, b.Position.Z);
            Assert.IsFalse(b.CanPlay(ContactAction.Receive, at));
            Assert.IsFalse(b.CanPlay(ContactAction.Set, new Vec3d(b.Position.X, 1.5, b.Position.Z)));
            // sliding and then getting up: no dive save any more once the slide is over
            while (b.IsDiving) b.Step(BodyInput.None);
            Assert.IsFalse(b.CanPlay(ContactAction.Dive, new Vec3d(b.Position.X, 0.3, b.Position.Z)));
        }

        [Test]
        public void DiveSave_IsAScrambledHighBall_ToTheAim()
        {
            PlayerBody b = Body(-1, -6.0, 0.0);
            b.Step(new BodyInput(0, 1, false, true));
            Vec3d ball = new Vec3d(b.Position.X, 0.3, b.Position.Z);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Dive, ball, new Vec3d(-3.0, 0, 0.0), CourtSpec.Men, BallPhysicsConfig.Default);
            Assert.IsTrue(r.Success);
            Assert.GreaterOrEqual(r.Solution.FlightTime, 1.6);
            Assert.LessOrEqual(r.Solution.FlightTime, 2.2);
            Assert.AreEqual(-3.0, r.Flight.LandingPosition.X, 0.05);
            Assert.IsFalse(r.SendsOver);
        }

        [Test]
        public void DiveContact_FailsWhenNotInDiveReach()
        {
            PlayerBody b = Body(-1, -6.0, 0.0);
            b.Step(new BodyInput(0, 1, false, true));
            ContactResult r = ContactResolver.Touch(b, ContactAction.Dive, new Vec3d(b.Position.X, 0.3, b.Position.Z + 2.0), new Vec3d(-3, 0, 0), CourtSpec.Men, BallPhysicsConfig.Default);
            Assert.AreEqual(ContactFailure.NotPlayable, r.Failure);
        }

        [Test]
        public void Dive_StopsAtTheNetGap_AndTheCourtMargin()
        {
            PlayerBody b = Body(-1, -1.0, 0.0);
            b.Step(new BodyInput(1, 0, false, true));
            Run(b, BodyInput.None, 400);
            Assert.AreEqual(-0.3, b.Position.X, 1e-9);
            PlayerBody c = Body(-1, -6.0, 6.0);
            c.Step(new BodyInput(0, 1, false, true));
            Run(c, BodyInput.None, 400);
            Assert.AreEqual(7.5, c.Position.Z, 1e-9);
        }

        [Test]
        public void Dive_Mirrors()
        {
            PlayerBody a = Body(-1, -6.0, 1.0), c = Body(1, 6.0, 1.0);
            a.Step(new BodyInput(0.5, 1, false, true)); c.Step(new BodyInput(-0.5, 1, false, true));
            Run(a, BodyInput.None, 100); Run(c, BodyInput.None, 100);
            Assert.AreEqual(a.Position.X, -c.Position.X, 1e-12);
            Assert.AreEqual(a.Position.Z, c.Position.Z, 1e-12);
        }

        [Test]
        public void DivingState_IsPartOfTheReplayHash_AndReplaysAreExact()
        {
            PlayerBody a = Body(), c = Body();
            a.Step(new BodyInput(0, 1, false, true)); c.Step(new BodyInput(0, 1));
            Assert.IsTrue(a.StateHash() != c.StateHash());
            ulong h1 = Replay(9), h2 = Replay(9);
            Assert.AreEqual(h1, h2);
            Assert.IsTrue(h1 != Replay(10));
        }

        private static ulong Replay(ulong seed)
        {
            DeterministicRng rng = new DeterministicRng(seed);
            PlayerBody b = Body();
            for (int n = 0; n < 8000; n++)
                b.Step(new BodyInput(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1, rng.NextDouble() < 0.01, rng.NextDouble() < 0.01));
            return b.StateHash();
        }
    }
}