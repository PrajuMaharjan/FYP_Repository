using NUnit.Framework;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class ContactTests
    {
        private static readonly BallPhysicsConfig Cfg = BallPhysicsConfig.Default;
        private static readonly CourtSpec Court = CourtSpec.Men;

        private static PlayerBody Body(int side, double x, double z = 0.0)
        {
            return new PlayerBody(side, new Vec3d(x, 0.0, z));
        }

        private static PlayerBody Airborne(int side, double x, double z = 0.0, int ticks = 45)
        {
            PlayerBody b = Body(side, x, z);
            b.Step(new BodyInput(0, 0, true));
            for (int i = 1; i < ticks; i++) b.Step(BodyInput.None);
            return b;
        }

        private static void NearAim(ContactResult r, double tol = 0.05)
        {
            Assert.IsTrue(r.Flight.Landed);
            Assert.AreEqual(r.Aim.X, r.Flight.LandingPosition.X, tol);
            Assert.AreEqual(r.Aim.Z, r.Flight.LandingPosition.Z, tol);
        }

        // ---------------------------------------------------------------- receive and set
        [Test]
        public void Receive_FliesToTheAimPoint_WithinFlightBand_NotOverTheNet()
        {
            PlayerBody b = Body(-1, -6.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.0, 0.2), new Vec3d(-3.0, 0, 0.5), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(ContactFailure.None, r.Failure);
            NearAim(r);
            Assert.GreaterOrEqual(r.Solution.FlightTime, 1.2);
            Assert.LessOrEqual(r.Solution.FlightTime, 2.2);
            Assert.IsFalse(r.SendsOver);
            Assert.IsFalse(r.IsAttackHit);
            Assert.AreEqual(0, r.Quality);
        }

        [Test]
        public void Receive_FurtherAim_TakesLonger()
        {
            PlayerBody b = Body(-1, -6.0);
            ContactResult near = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.0, 0), new Vec3d(-5.0, 0, 0), Court, Cfg);
            ContactResult far = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.0, 0), new Vec3d(-1.0, 0, 5.0), Court, Cfg);
            Assert.Greater(far.Solution.FlightTime, near.Solution.FlightTime);
        }

        [Test]
        public void Receive_FlightTimeIsCapped_ForVeryFarAims()
        {
            PlayerBody b = Body(-1, -1.0, -6.5);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-1.0, 1.0, -6.5), new Vec3d(-11.0, 0, 6.5), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(2.2, r.Solution.FlightTime, 1e-9);
        }

        [Test]
        public void Set_UsesTheSetBand_NotThePassBand()
        {
            PlayerBody b = Body(-1, -5.0);
            ContactResult set = ContactResolver.Touch(b, ContactAction.Set, new Vec3d(-5.0, 2.0, 0), new Vec3d(-5.0, 0, 0.05), Court, Cfg);
            ContactResult pass = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-5.0, 1.0, 0), new Vec3d(-5.0, 0, 0.05), Court, Cfg);
            Assert.AreEqual(1.2, set.Solution.FlightTime, 0.01);
            Assert.AreEqual(1.2, pass.Solution.FlightTime, 0.01);
            ContactResult setFar = ContactResolver.Touch(b, ContactAction.Set, new Vec3d(-5.0, 2.0, 0), new Vec3d(-5.0, 0, 6.5), Court, Cfg);
            Assert.Less(setFar.Solution.FlightTime, 1.91);
            Assert.Greater(setFar.Solution.FlightTime, 1.8);
        }

        [Test]
        public void SetStruckAboveTheNetTape_ThatStaysOnTheSide_IsNotAnAttackHit()
        {
            PlayerBody b = Body(-1, -2.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Set, new Vec3d(-2.0, 2.44, 0), new Vec3d(-1.5, 0, 2.0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.IsFalse(r.SendsOver);
            Assert.IsFalse(r.IsAttackHit);
        }

        [Test]
        public void StandingPlayer_HasNoTakeoffInFrontOfTheLine()
        {
            PlayerBody b = Body(-1, -2.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-2.0, 1.0, 0), new Vec3d(-3.0, 0, 0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.IsFalse(r.TakeoffInFrontOfAttackLine);
        }

        [Test]
        public void Receive_AimedOverTheNet_IsAnOverpass()
        {
            PlayerBody b = Body(-1, -3.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-3.0, 1.2, 0), new Vec3d(5.0, 0, 0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.IsTrue(r.SendsOver);
        }

        [Test]
        public void Receive_FailsWhenBallOutOfReachOrHeight()
        {
            PlayerBody b = Body(-1, -6.0);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.8, 0), new Vec3d(-3, 0, 0), Court, Cfg).Failure);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-5.0, 1.0, 0), new Vec3d(-3, 0, 0), Court, Cfg).Failure);
            Assert.IsFalse(ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-5.0, 1.0, 0), new Vec3d(-3, 0, 0), Court, Cfg).Success);
        }

        [Test]
        public void Touch_OnTheOtherSideOfTheNet_IsWrongSide()
        {
            PlayerBody b = Body(-1, -0.3);   // against the net
            ContactResult r = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(0.2, 1.0, 0), new Vec3d(-3, 0, 0), Court, Cfg);
            Assert.AreEqual(ContactFailure.WrongSide, r.Failure);
        }

        [Test]
        public void WildAim_IsKeptNearTheCourt()
        {
            PlayerBody b = Body(-1, -6.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.0, 0), new Vec3d(-500.0, 0, 500.0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(-11.0, r.Aim.X, 1e-12);
            Assert.AreEqual(6.5, r.Aim.Z, 1e-12);
            Assert.AreEqual(Cfg.Radius, r.Aim.Y, 1e-12);
        }

        [Test]
        public void Set_FliesToTheAim_InTheSetFlightBand()
        {
            PlayerBody b = Body(-1, -5.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Set, new Vec3d(-5.0, 2.0, 0), new Vec3d(-1.5, 0, 2.0), Court, Cfg);
            Assert.IsTrue(r.Success);
            NearAim(r);
            Assert.GreaterOrEqual(r.Solution.FlightTime, 1.2);
            Assert.LessOrEqual(r.Solution.FlightTime, 1.9);
            Assert.IsFalse(r.SendsOver);
        }

        [Test]
        public void Set_TooLowForOverheadFails()
        {
            PlayerBody b = Body(-1, -5.0);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Touch(b, ContactAction.Set, new Vec3d(-5.0, 1.0, 0), new Vec3d(-1.5, 0, 2.0), Court, Cfg).Failure);
        }

        [Test]
        public void TriesOtherFlightTimes_WhenTooFastToLaunch()
        {
            PlayerBody b = Body(-1, -6.0);
            ContactResult normal = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.0, 0), new Vec3d(-1.0, 0, 4.0), Court, Cfg);
            double cap = normal.Solution.Speed - 0.2;
            ContactResult r = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.0, 0), new Vec3d(-1.0, 0, 4.0), Court, Cfg, new ContactSettings { MaxLaunchSpeed = cap });
            Assert.IsTrue(r.Success);
            Assert.LessOrEqual(r.Solution.Speed, cap);
            Assert.AreNotEqual(normal.Solution.FlightTime, r.Solution.FlightTime);
            ContactResult none = ContactResolver.Touch(b, ContactAction.Receive, new Vec3d(-6.0, 1.0, 0), new Vec3d(-1.0, 0, 4.0), Court, Cfg, new ContactSettings { MaxLaunchSpeed = 1.0 });
            Assert.AreEqual(ContactFailure.NoSolution, none.Failure);
        }

        // ---------------------------------------------------------------- spike
        [Test]
        public void Spike_LandsOnTheAim_IsLegal_AndFlagsAnAttackHit()
        {
            PlayerBody b = Airborne(-1, -1.0);
            Vec3d ball = new Vec3d(b.Position.X, 3.1, b.Position.Z);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Spike, ball, new Vec3d(6.0, 0, 1.0), Court, Cfg);
            Assert.IsTrue(r.Success);
            NearAim(r);
            Assert.IsTrue(r.LegalCrossing);
            Assert.IsTrue(r.SendsOver);
            Assert.IsTrue(r.IsAttackHit);
            Assert.IsFalse(r.HitNet);
            Assert.IsTrue(r.TakeoffInFrontOfAttackLine);
            Assert.GreaterOrEqual(r.Solution.Speed, 14.0);
            Assert.LessOrEqual(r.Solution.Speed, 30.0);
        }

        [Test]
        public void Spike_TakeoffFromBehindTheAttackLine_IsFlagged()
        {
            PlayerBody b = Airborne(-1, -5.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Spike, new Vec3d(b.Position.X, 3.1, b.Position.Z), new Vec3d(5.0, 0, 0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.IsFalse(r.TakeoffInFrontOfAttackLine);
        }

        [Test]
        public void Spike_NeedsToBeInTheAir()
        {
            PlayerBody b = Body(-1, -2.0);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Touch(b, ContactAction.Spike, new Vec3d(-2.0, 2.8, 0), new Vec3d(5, 0, 0), Court, Cfg).Failure);
        }

        [Test]
        public void Spike_AimOnOwnSide_IsPushedOverTheNet()
        {
            PlayerBody b = Airborne(-1, -1.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Spike, new Vec3d(b.Position.X, 3.1, b.Position.Z), new Vec3d(-4.0, 0, 0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(1.0, r.Aim.X, 1e-12);
        }

        [Test]
        public void Spike_ThatCannotClearTheNet_IsPlayedAndHitsIt()
        {
            PlayerBody b = Airborne(-1, -0.4);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Spike, new Vec3d(b.Position.X, 2.9, b.Position.Z), new Vec3d(1.0, 0, 0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.IsTrue(r.HitNet);
            Assert.IsFalse(r.LegalCrossing);
            Assert.IsTrue(r.SendsOver);
            Assert.Less(r.Flight.LandingPosition.X, 0.0);   // dropped on the hitter's side
        }

        [Test]
        public void Spike_AimedOutside_StaysOut()
        {
            PlayerBody b = Airborne(-1, -1.0);
            ContactResult r = ContactResolver.Touch(b, ContactAction.Spike, new Vec3d(b.Position.X, 3.1, b.Position.Z), new Vec3d(10.5, 0, 0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.IsFalse(Court.IsBallIn(r.Flight.LandingPosition));
        }

        [Test]
        public void Spike_Mirrors_ForTheOtherSide()
        {
            PlayerBody a = Airborne(-1, -1.0, 1.0), c = Airborne(1, 1.0, 1.0);
            ContactResult ra = ContactResolver.Touch(a, ContactAction.Spike, new Vec3d(a.Position.X, 3.1, a.Position.Z), new Vec3d(5.0, 0, 2.0), Court, Cfg);
            ContactResult rc = ContactResolver.Touch(c, ContactAction.Spike, new Vec3d(c.Position.X, 3.1, c.Position.Z), new Vec3d(-5.0, 0, 2.0), Court, Cfg);
            Assert.AreEqual(ra.Solution.Velocity.X, -rc.Solution.Velocity.X, 1e-9);
            Assert.AreEqual(ra.Solution.Velocity.Z, rc.Solution.Velocity.Z, 1e-9);
        }

        [Test]
        public void SameCall_SameFlight()
        {
            PlayerBody b = Airborne(-1, -1.0);
            Vec3d ball = new Vec3d(b.Position.X, 3.1, b.Position.Z);
            Assert.AreEqual(ContactResolver.Touch(b, ContactAction.Spike, ball, new Vec3d(5, 0, 1), Court, Cfg).Flight.Fingerprint(),
                            ContactResolver.Touch(b, ContactAction.Spike, ball, new Vec3d(5, 0, 1), Court, Cfg).Flight.Fingerprint());
        }

        // ---------------------------------------------------------------- serve
        [Test]
        public void FloatServe_FromBehindTheLine_LandsOnTheAim_Legally()
        {
            PlayerBody b = Body(-1, -10.0, 1.0);
            ContactResult r = ContactResolver.Serve(b, ServeKind.Float, new Vec3d(5.0, 0, 2.0), Court, Cfg);
            Assert.IsTrue(r.Success);
            NearAim(r);
            Assert.IsTrue(r.LegalCrossing);
            Assert.IsTrue(r.SendsOver);
            Assert.AreEqual(2.3, r.Contact.Y, 1e-12);
            Assert.AreEqual(-10.0, r.Contact.X, 1e-12);
        }

        [Test]
        public void Serve_FootFault_Boundaries()
        {
            Assert.IsTrue(ContactResolver.Serve(Body(-1, -9.0), ServeKind.Float, new Vec3d(5, 0, 0), Court, Cfg).Success);
            Assert.AreEqual(ContactFailure.FootFault, ContactResolver.Serve(Body(-1, -8.99), ServeKind.Float, new Vec3d(5, 0, 0), Court, Cfg).Failure);
            Assert.IsTrue(ContactResolver.Serve(Body(-1, -10.0, 4.5), ServeKind.Float, new Vec3d(5, 0, 0), Court, Cfg).Success);
            Assert.AreEqual(ContactFailure.FootFault, ContactResolver.Serve(Body(-1, -10.0, 4.51), ServeKind.Float, new Vec3d(5, 0, 0), Court, Cfg).Failure);
            Assert.AreEqual(ContactFailure.FootFault, ContactResolver.Serve(Body(-1, -10.0, -4.51), ServeKind.Float, new Vec3d(5, 0, 0), Court, Cfg).Failure);
            Assert.IsTrue(ContactResolver.Serve(Body(1, 10.0), ServeKind.Float, new Vec3d(-5, 0, 0), Court, Cfg).Success);
            Assert.AreEqual(ContactFailure.FootFault, ContactResolver.Serve(Body(1, 8.99), ServeKind.Float, new Vec3d(-5, 0, 0), Court, Cfg).Failure);
        }

        [Test]
        public void ServeAim_OnOwnSide_IsPushedPastTheNet()
        {
            ContactResult r = ContactResolver.Serve(Body(-1, -10.0), ServeKind.Float, new Vec3d(-3.0, 0, 0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(2.0, r.Aim.X, 1e-12);
        }

        [Test]
        public void JumpServe_NeedsAJump_FloatServeNeedsTheGround()
        {
            PlayerBody ground = Body(-1, -10.0);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Serve(ground, ServeKind.Jump, new Vec3d(5, 0, 0), Court, Cfg).Failure);
            PlayerBody air = Airborne(-1, -10.0, 0.0, 10);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Serve(air, ServeKind.Float, new Vec3d(5, 0, 0), Court, Cfg).Failure);
        }

        [Test]
        public void JumpServe_UsesTheTakeoffSpotForTheFootFault_NotWhereTheBodyIsNow()
        {
            PlayerBody b = Body(-1, -9.5);
            for (int i = 0; i < 24; i++) b.Step(new BodyInput(1, 0));   // run towards the line
            b.Step(new BodyInput(1, 0, true));
            for (int i = 0; i < 10; i++) b.Step(BodyInput.None);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Serve(b, ServeKind.Jump, new Vec3d(8, 0, 0), Court, Cfg).Failure);   // hands not high enough yet
            for (int i = 0; i < 20; i++) b.Step(BodyInput.None);
            Assert.IsTrue(b.TakeoffPosition.X < -9.0);                   // left the floor behind the line
            Assert.IsTrue(b.Position.X > b.TakeoffPosition.X);           // and has carried on forward
            ContactResult ok = ContactResolver.Serve(b, ServeKind.Jump, new Vec3d(8, 0, 0), Court, Cfg);
            Assert.IsTrue(ok.Success);
            Assert.AreEqual(b.HandHeight, ok.Contact.Y, 1e-12);
            Assert.AreEqual(b.Position.X, ok.Contact.X, 1e-12);
            Assert.IsTrue(ok.LegalCrossing);

            PlayerBody inside = Body(-1, -8.0);
            inside.Step(new BodyInput(0, 0, true));
            for (int i = 0; i < 30; i++) inside.Step(BodyInput.None);
            Assert.AreEqual(ContactFailure.FootFault, ContactResolver.Serve(inside, ServeKind.Jump, new Vec3d(8, 0, 0), Court, Cfg).Failure);
        }

        [Test]
        public void SkyBall_NullBodyThrows()
        {
            Assert.Throws<System.ArgumentNullException>(() => ContactResolver.Serve(null, ServeKind.SkyBall, new Vec3d(5, 0, 0), Court, Cfg));
            Assert.Throws<System.ArgumentNullException>(() => ContactResolver.Serve(null, ServeKind.Float, new Vec3d(5, 0, 0), Court, Cfg));
            Assert.Throws<System.ArgumentNullException>(() => ContactResolver.Touch(null, ContactAction.Receive, Vec3d.Zero, Vec3d.Zero, Court, Cfg));
        }

        [Test]
        public void SkyBall_HitLow_PeaksHigh_ClearsTheNet_AndLandsInTheAimedCourt()
        {
            PlayerBody b = Body(-1, -10.0);
            ContactResult r = ContactResolver.Serve(b, ServeKind.SkyBall, new Vec3d(5.0, 0, 1.0), Court, Cfg);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(ContactSettings.Default.SkyBallContactY, r.Contact.Y, 1e-9);
            TrajectoryResult t = TrajectorySimulator.Simulate(r.Contact, r.Solution.Velocity, Cfg);
            Assert.Greater(t.ApexHeight - r.Contact.Y, 8.0);                 // lofted: the sky-ball band is an 8 m rise or more
            Assert.IsTrue(t.CrossesNetLegally(Court, Cfg, 0.15));
            Assert.IsTrue(Court.IsBallIn(t.LandingPosition));
            Assert.Greater(t.LandingPosition.X, 0.0);
            Assert.Less(PlayerAgent.Distance2D(t.LandingPosition, new Vec3d(5.0, 0, 1.0)), 0.5);
            Assert.IsTrue(r.SendsOver);
        }

        [Test]
        public void SkyBall_IsStandingOnly_AndFromBehindTheEndLine()
        {
            PlayerBody air = Airborne(-1, -10.0);
            Assert.AreEqual(ContactFailure.NotPlayable, ContactResolver.Serve(air, ServeKind.SkyBall, new Vec3d(5, 0, 0), Court, Cfg).Failure);
            PlayerBody inside = Body(-1, -6.0);
            Assert.AreEqual(ContactFailure.FootFault, ContactResolver.Serve(inside, ServeKind.SkyBall, new Vec3d(5, 0, 0), Court, Cfg).Failure);
        }

        // ---------------------------------------------------------------- the body's takeoff spot
        [Test]
        public void TakeoffPosition_IsWhereTheJumpStarted()
        {
            PlayerBody b = Body(-1, -6.0);
            Assert.AreEqual(-6.0, b.TakeoffPosition.X, 1e-12);
            for (int i = 0; i < 20; i++) b.Step(new BodyInput(1, 0));
            double x = b.Position.X;
            b.Step(new BodyInput(1, 0, true));
            for (int i = 0; i < 20; i++) b.Step(BodyInput.None);
            Assert.AreEqual(x, b.TakeoffPosition.X, 1e-12);
            Assert.Greater(b.Position.X, x);
            b.Reset(new Vec3d(-7.0, 0, 0));
            Assert.AreEqual(-7.0, b.TakeoffPosition.X, 1e-12);
        }
    }
}