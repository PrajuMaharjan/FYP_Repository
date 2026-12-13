using NUnit.Framework;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class PlayerBodyTests
    {
        private static PlayerBody Body(int side = -1, double x = -5.0, double z = 0.0, BodySettings s = null)
        {
            return new PlayerBody(side, new Vec3d(x, 0.0, z), s);
        }

        private static void Run(PlayerBody b, BodyInput i, int ticks) { for (int n = 0; n < ticks; n++) b.Step(i); }

        // ---------------------------------------------------------------- movement
        [Test]
        public void Standing_StaysPut()
        {
            PlayerBody b = Body();
            Run(b, BodyInput.None, 120);
            Assert.AreEqual(-5.0, b.Position.X, 1e-12);
            Assert.AreEqual(0.0, b.HorizontalSpeed, 1e-12);
            Assert.IsTrue(b.Tick == 120);
            Assert.AreEqual(1.0, b.Time, 1e-12);
        }

        [Test]
        public void Accelerates_ToTopSpeed_InExpectedTime_ThenCaps()
        {
            PlayerBody b = Body(-1, -8.0, 0.0);
            double tTop = 4.5 / 18.0;   // 0.25 s
            Run(b, new BodyInput(1, 0), (int)(tTop * 120) - 2);
            Assert.Less(b.HorizontalSpeed, 4.5 - 1e-6);
            Run(b, new BodyInput(1, 0), 10);
            Assert.AreEqual(4.5, b.HorizontalSpeed, 1e-9);
            Run(b, new BodyInput(1, 0), 30);
            Assert.AreEqual(4.5, b.HorizontalSpeed, 1e-9);
        }

        [Test]
        public void Diagonal_IsNotFaster_AndOversizedInputIsCapped()
        {
            PlayerBody a = Body(-1, -8.0, 0.0), c = Body(-1, -8.0, 0.0);
            Run(a, new BodyInput(1, 1), 120);
            Run(c, new BodyInput(50, 0), 120);
            Assert.AreEqual(4.5, a.HorizontalSpeed, 1e-9);
            Assert.AreEqual(4.5, c.HorizontalSpeed, 1e-9);
        }

        [Test]
        public void HalfStick_GivesHalfSpeed()
        {
            PlayerBody b = Body(-1, -8.0, 0.0);
            Run(b, new BodyInput(0, 0.5), 120);
            Assert.AreEqual(2.25, b.HorizontalSpeed, 1e-9);
        }

        [Test]
        public void ReleasingStick_Stops_InExpectedTime()
        {
            PlayerBody b = Body(-1, -8.0, 0.0);
            Run(b, new BodyInput(1, 0), 120);
            Run(b, BodyInput.None, 29);
            Assert.Greater(b.HorizontalSpeed, 0.0);
            Run(b, BodyInput.None, 3);
            Assert.AreEqual(0.0, b.HorizontalSpeed, 1e-9);
        }

        [Test]
        public void Reversing_TakesLongerThanStopping()
        {
            PlayerBody b = Body(-1, -8.0, 0.0);
            Run(b, new BodyInput(1, 0), 120);
            Run(b, new BodyInput(-1, 0), 30);   // 0.25 s: only just stopped
            Assert.AreEqual(0.0, b.Velocity.X, 0.2);
            Run(b, new BodyInput(-1, 0), 30);
            Assert.AreEqual(-4.5, b.Velocity.X, 1e-9);
        }

        [Test]
        public void Acceleration_NeverOvershoots_WhenItDoesNotDivideTheSpeed()
        {
            PlayerBody b = Body(-1, -8.0, 0.0, new BodySettings { Acceleration = 17.0 });
            for (int n = 0; n < 60; n++) { b.Step(new BodyInput(1, 0)); Assert.LessOrEqual(b.HorizontalSpeed, 4.5 + 1e-12); }
            Assert.AreEqual(4.5, b.HorizontalSpeed, 1e-12);
            for (int n = 0; n < 60; n++) { b.Step(BodyInput.None); Assert.GreaterOrEqual(b.Velocity.X, -1e-12); }
            Assert.AreEqual(0.0, b.HorizontalSpeed, 1e-12);
        }

        [Test]
        public void Facing_UpdatesEvenForAGentleStick()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0.1, 0));
            Assert.AreEqual(1.0, b.Facing.X, 1e-12);
        }

        [Test]
        public void Facing_FollowsInput_AndKeepsLastDirection()
        {
            PlayerBody b = Body();
            Assert.AreEqual(0.0, b.Facing.SqrMagnitude, 1e-12);
            b.Step(new BodyInput(0, -3));
            Assert.AreEqual(0.0, b.Facing.X, 1e-12);
            Assert.AreEqual(-1.0, b.Facing.Z, 1e-12);
            b.Step(BodyInput.None);
            Assert.AreEqual(-1.0, b.Facing.Z, 1e-12);
        }

        [Test]
        public void NonFiniteInput_IsTreatedAsNothing()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(double.NaN, double.PositiveInfinity));
            Assert.AreEqual(0.0, b.HorizontalSpeed, 1e-12);
            Assert.IsFalse(double.IsNaN(b.Position.X));
        }

        // ---------------------------------------------------------------- bounds
        [Test]
        public void CannotCrossTheNet_EitherSide()
        {
            PlayerBody a = Body(-1, -3.0, 0.0);
            Run(a, new BodyInput(1, 0), 600);
            Assert.AreEqual(-0.3, a.Position.X, 1e-12);
            Assert.AreEqual(0.0, a.Velocity.X, 1e-12);
            PlayerBody b = Body(1, 3.0, 0.0);
            Run(b, new BodyInput(-1, 0), 600);
            Assert.AreEqual(0.3, b.Position.X, 1e-12);
        }

        [Test]
        public void StopsAtCourtMargin_AllFourWays()
        {
            PlayerBody a = Body(-1, -5.0, 0.0);
            Run(a, new BodyInput(-1, 0), 1200);
            Assert.AreEqual(-12.0, a.Position.X, 1e-12);
            PlayerBody b = Body(-1, -5.0, 0.0);
            Run(b, new BodyInput(0, 1), 1200);
            Assert.AreEqual(7.5, b.Position.Z, 1e-12);
            PlayerBody c = Body(-1, -5.0, 0.0);
            Run(c, new BodyInput(0, -1), 1200);
            Assert.AreEqual(-7.5, c.Position.Z, 1e-12);
            PlayerBody d = Body(1, 5.0, 0.0);
            Run(d, new BodyInput(1, 0), 1200);
            Assert.AreEqual(12.0, d.Position.X, 1e-12);
        }

        [Test]
        public void StartingOutsideBounds_IsPulledIn()
        {
            Assert.AreEqual(-0.3, Body(-1, 4.0, 0.0).Position.X, 1e-12);   // wrong side: put on own side
            Assert.AreEqual(7.5, Body(-1, -5.0, 99.0).Position.Z, 1e-12);
        }

        [Test]
        public void Constructor_Validates()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new PlayerBody(0, Vec3d.Zero));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new PlayerBody(-1, Vec3d.Zero, null, 0.0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new PlayerBody(-1, Vec3d.Zero, new BodySettings { MaxSpeed = 0.0 }));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new PlayerBody(-1, Vec3d.Zero, new BodySettings { Acceleration = 0.0 }));
        }

        // ---------------------------------------------------------------- jumping
        [Test]
        public void Jump_ReachesConfiguredHeight_AndLandsInExpectedTime()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0, 0, true));
            double apex = 0.0; int ticks = 1;
            while (b.IsAirborne && ticks < 1000) { if (b.Position.Y > apex) apex = b.Position.Y; b.Step(BodyInput.None); ticks++; }
            Assert.AreEqual(0.75, apex, 0.01);
            double expected = 2.0 * System.Math.Sqrt(2.0 * 9.81 * 0.75) / 9.81;   // about 0.78 s
            Assert.AreEqual(expected, ticks / 120.0, 0.02);
            Assert.AreEqual(0.0, b.Position.Y, 1e-12);
            Assert.AreEqual(0.0, b.Velocity.Y, 1e-12);
        }

        [Test]
        public void HandHeight_IsStandingReachPlusJump()
        {
            PlayerBody b = Body();
            Assert.AreEqual(2.45, b.HandHeight, 1e-12);
            b.Step(new BodyInput(0, 0, true));
            Run(b, BodyInput.None, 45);
            Assert.AreEqual(2.45 + b.Position.Y, b.HandHeight, 1e-12);
            Assert.Greater(b.HandHeight, 3.0);
        }

        [Test]
        public void InTheAir_NoSteeringAndNoSecondJump_MomentumKept()
        {
            PlayerBody b = Body(-1, -8.0, 0.0);
            Run(b, new BodyInput(1, 0), 120);
            b.Step(new BodyInput(1, 0, true));
            double vx = b.Velocity.X;
            Run(b, new BodyInput(-1, 1, true), 20);        // pushing the other way and jumping again does nothing
            Assert.AreEqual(vx, b.Velocity.X, 1e-12);
            Assert.AreEqual(0.0, b.Velocity.Z, 1e-12);
            Assert.Less(b.Velocity.Y, 5.0);                // no second launch
            Assert.IsTrue(b.IsAirborne);
        }

        [Test]
        public void JumpAgain_AfterLanding()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(0, 0, true));
            Run(b, BodyInput.None, 200);
            Assert.IsFalse(b.IsAirborne);
            b.Step(new BodyInput(0, 0, true));
            Assert.IsTrue(b.IsAirborne);
        }

        [Test]
        public void CannotJump_WhenJumpHeightIsZero()
        {
            PlayerBody b = Body(-1, -5.0, 0.0, new BodySettings { JumpHeight = 0.0 });
            b.Step(new BodyInput(0, 0, true));
            Assert.IsFalse(b.IsAirborne);
        }

        [Test]
        public void JumpingIntoTheNet_StopsAtTheNetGap()
        {
            PlayerBody b = Body(-1, -3.0, 0.0);
            Run(b, new BodyInput(1, 0), 120);
            b.Step(new BodyInput(1, 0, true));
            Run(b, BodyInput.None, 100);
            Assert.AreEqual(-0.3, b.Position.X, 1e-12);
        }

        // ---------------------------------------------------------------- can play
        [Test]
        public void CanPlay_Receive_HeightAndReachBoundaries()
        {
            PlayerBody b = Body(-1, -5.0, 0.0);
            Assert.IsTrue(b.CanPlay(ContactAction.Receive, new Vec3d(-5.0, 0.4, 0.0)));
            Assert.IsFalse(b.CanPlay(ContactAction.Receive, new Vec3d(-5.0, 0.39, 0.0)));
            Assert.IsTrue(b.CanPlay(ContactAction.Receive, new Vec3d(-5.0, 1.6, 0.0)));
            Assert.IsFalse(b.CanPlay(ContactAction.Receive, new Vec3d(-5.0, 1.61, 0.0)));
            Assert.IsTrue(b.CanPlay(ContactAction.Receive, new Vec3d(-5.0 + 0.6, 1.0, 0.0)));
            Assert.IsFalse(b.CanPlay(ContactAction.Receive, new Vec3d(-5.0 + 0.61, 1.0, 0.0)));
            Assert.IsFalse(b.CanPlay(ContactAction.Receive, new Vec3d(-5.0, 1.0, 0.61)));
        }

        [Test]
        public void CanPlay_Set_NeedsOverheadHeight_UpToHandHeight()
        {
            PlayerBody b = Body(-1, -5.0, 0.0);
            Assert.IsFalse(b.CanPlay(ContactAction.Set, new Vec3d(-5.0, 1.39, 0.0)));
            Assert.IsTrue(b.CanPlay(ContactAction.Set, new Vec3d(-5.0, 1.4, 0.0)));
            Assert.IsTrue(b.CanPlay(ContactAction.Set, new Vec3d(-5.0, 2.45, 0.0)));
            Assert.IsFalse(b.CanPlay(ContactAction.Set, new Vec3d(-5.0, 2.46, 0.0)));
        }

        [Test]
        public void CanPlay_Spike_NeedsToBeAirborne_AndHighBall()
        {
            PlayerBody b = Body(-1, -3.0, 0.0);
            Assert.IsFalse(b.CanPlay(ContactAction.Spike, new Vec3d(-3.0, 2.8, 0.0)));   // on the floor
            b.Step(new BodyInput(0, 0, true));
            Run(b, BodyInput.None, 45);
            Assert.IsTrue(b.IsAirborne);
            double hand = b.HandHeight;
            Assert.IsTrue(b.CanPlay(ContactAction.Spike, new Vec3d(-3.0, hand, 0.0)));
            Assert.IsFalse(b.CanPlay(ContactAction.Spike, new Vec3d(-3.0, hand + 0.01, 0.0)));
            Assert.IsFalse(b.CanPlay(ContactAction.Spike, new Vec3d(-3.0, 2.69, 0.0)));
            Assert.IsTrue(b.CanPlay(ContactAction.Spike, new Vec3d(-3.0, 2.7, 0.0)));
        }

        // ---------------------------------------------------------------- planners and replay
        [Test]
        public void CanPlay_Spike_OnTheFloor_IsNeverAllowed_EvenWithLongArms()
        {
            PlayerBody b = Body(-1, -3.0, 0.0, new BodySettings { StandingReach = 3.2 });
            Assert.IsFalse(b.CanPlay(ContactAction.Spike, new Vec3d(-3.0, 2.8, 0.0)));
            b.Step(new BodyInput(0, 0, true));
            Assert.IsTrue(b.CanPlay(ContactAction.Spike, new Vec3d(-3.0, 2.8, 0.0)));
        }

        [Test]
        public void StateHash_DependsOnTheTick()
        {
            PlayerBody a = Body(), b = Body();
            Run(a, BodyInput.None, 10);
            Run(b, BodyInput.None, 20);
            Assert.IsTrue(a.StateHash() != b.StateHash());
        }

        [Test]
        public void ToAgent_MatchesTheBody()
        {
            PlayerBody b = Body(1, 4.0, -2.0);
            PlayerAgent a = b.ToAgent();
            Assert.AreEqual(1, a.Side);
            Assert.AreEqual(4.0, a.Position.X, 1e-12);
            Assert.AreEqual(-2.0, a.Position.Z, 1e-12);
            Assert.AreEqual(0.0, a.ReactionTime, 1e-12);
            Assert.AreEqual(b.Settings.Reach, a.Reach, 1e-12);
            Assert.AreEqual(b.Settings.MaxSpeed, a.MaxSpeed, 1e-12);
            Assert.AreEqual(b.Settings.JumpHeight, a.JumpHeight, 1e-12);
            Assert.AreEqual(b.Settings.StandingReach, a.StandingReach, 1e-12);
        }

        private static ulong Replay(ulong seed, int ticks)
        {
            DeterministicRng rng = new DeterministicRng(seed);
            PlayerBody b = Body(-1, -6.0, 1.0);
            for (int n = 0; n < ticks; n++)
                b.Step(new BodyInput(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1, rng.NextDouble() < 0.01));
            return b.StateHash();
        }

        [Test]
        public void SameInputLog_GivesBitIdenticalBody_DifferentLogDiffers()
        {
            Assert.AreEqual(Replay(3, 6000), Replay(3, 6000));
            Assert.IsTrue(Replay(3, 6000) != Replay(4, 6000));
        }

        [Test]
        public void MirroredSide_GivesMirroredMotion()
        {
            PlayerBody a = Body(-1, -6.0, 1.0), b = Body(1, 6.0, 1.0);
            for (int n = 0; n < 300; n++)
            {
                bool jump = n == 100;
                a.Step(new BodyInput(1, 0.3, jump));
                b.Step(new BodyInput(-1, 0.3, jump));
            }
            Assert.AreEqual(a.Position.X, -b.Position.X, 1e-12);
            Assert.AreEqual(a.Position.Z, b.Position.Z, 1e-12);
            Assert.AreEqual(a.Position.Y, b.Position.Y, 1e-12);
        }

        [Test]
        public void Reset_PutsBodyOnTheFloorAtRest()
        {
            PlayerBody b = Body();
            b.Step(new BodyInput(1, 0, true));
            b.Reset(new Vec3d(-7.0, 5.0, 2.0));
            Assert.IsFalse(b.IsAirborne);
            Assert.AreEqual(0.0, b.HorizontalSpeed, 1e-12);
            Assert.AreEqual(-7.0, b.Position.X, 1e-12);
        }
    }
}