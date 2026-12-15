using NUnit.Framework;
using BenchToBanner.AI;
using BenchToBanner.Match;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class FormationTests
    {
        private static bool Legal(int side, int rotations, FormationPhase phase)
        {
            TeamRotation t = new TeamRotation(new[] { 1, 2, 3, 4, 5, 6 });
            for (int i = 0; i < rotations; i++) t.Rotate();
            return t.IsLegalAtService(
                p => PosOf(t, side, p, phase).X,
                p => PosOf(t, side, p, phase).Z,
                side);
        }

        private static Vec3d PosOf(TeamRotation t, int side, int player, FormationPhase phase)
        {
            if (phase == FormationPhase.Defence && player == t.Server) return Formation.ServerSpot(side);   // the server stands to serve
            return Formation.Spot(side, t.PositionOf(player), phase);
        }

        [Test]
        public void BothLayouts_AreOverlapLegal_AllRotations_BothSides()
        {
            foreach (FormationPhase ph in new[] { FormationPhase.ServeReceive, FormationPhase.Defence })
                for (int side = -1; side <= 1; side += 2)
                    for (int r = 0; r < 6; r++)
                        Assert.IsTrue(Legal(side, r, ph), ph + " side " + side + " rotation " + r);
        }

        [Test]
        public void Legality_Check_IsReallyTested_ABrokenLayoutFails()
        {
            // the same spots with two players swapped sideways in the front row must NOT be legal
            TeamRotation t = new TeamRotation(new[] { 1, 2, 3, 4, 5, 6 });
            bool legal = t.IsLegalAtService(
                p => Formation.Spot(-1, p == 4 ? 2 : (p == 2 ? 4 : p), FormationPhase.ServeReceive).X,
                p => Formation.Spot(-1, p == 4 ? 2 : (p == 2 ? 4 : p), FormationPhase.ServeReceive).Z, -1);
            Assert.IsFalse(legal);
        }

        [Test]
        public void Spots_AreOnTheirOwnHalf_AndInsideTheCourt()
        {
            for (int side = -1; side <= 1; side += 2)
                for (int pos = 1; pos <= 6; pos++)
                    foreach (FormationPhase ph in new[] { FormationPhase.ServeReceive, FormationPhase.Defence })
                    {
                        Vec3d s = Formation.Spot(side, pos, ph);
                        Assert.Greater(side * s.X, 0.0);
                        Assert.IsTrue(CourtSpec.Men.IsInCourt(s));
                        Assert.AreEqual(0.0, s.Y, 1e-12);
                    }
        }

        [Test]
        public void TheOtherSide_IsTheMirrorImage()
        {
            for (int pos = 1; pos <= 6; pos++)
            {
                Vec3d a = Formation.Spot(-1, pos, FormationPhase.ServeReceive), b = Formation.Spot(1, pos, FormationPhase.ServeReceive);
                Assert.AreEqual(a.X, -b.X, 1e-12);
                Assert.AreEqual(a.Z, -b.Z, 1e-12);
            }
        }

        [Test]
        public void KnownSpots_Position2AndServer()
        {
            Vec3d p2 = Formation.Spot(-1, 2, FormationPhase.ServeReceive);
            Assert.AreEqual(-2.5, p2.X, 1e-12);
            Assert.AreEqual(-3.0, p2.Z, 1e-12);
            Vec3d sv = Formation.ServerSpot(-1);
            Assert.AreEqual(-10.0, sv.X, 1e-12);
            Assert.IsTrue(System.Math.Abs(sv.X) >= CourtSpec.Men.HalfLength + 0.3);
            Assert.IsTrue(System.Math.Abs(sv.Z) <= 4.5);
        }

        [Test]
        public void Defence_FrontRowAtTheNet_BackRowDeep()
        {
            for (int pos = 2; pos <= 4; pos++) Assert.Less(System.Math.Abs(Formation.Spot(1, pos, FormationPhase.Defence).X), 2.0);
            Assert.AreEqual(1.0, System.Math.Abs(Formation.Spot(1, 3, FormationPhase.Defence).X), 1e-12);
            foreach (int pos in new[] { 1, 5, 6 }) Assert.Greater(System.Math.Abs(Formation.Spot(1, pos, FormationPhase.Defence).X), 5.0);
        }

        [Test]
        public void SetterAndApproachSpots_AreSensible()
        {
            Vec3d set = Formation.SetterSpot(-1);
            Assert.AreEqual(-1.5, set.X, 1e-12);
            Assert.AreEqual(-1.5, set.Z, 1e-12);                       // right of a -1 team is -z
            Assert.Greater(System.Math.Abs(Formation.ApproachSpot(1, -1).X), CourtSpec.AttackLine);   // behind the attack line
            Assert.AreEqual(-Formation.ApproachSpot(1, 1).Z, Formation.ApproachSpot(1, -1).Z, 1e-12);
            Assert.AreEqual(Formation.ApproachSpot(-1, 1).Z, -Formation.ApproachSpot(1, 1).Z, 1e-12);
        }

        [Test]
        public void BadArguments_Throw()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Formation.Spot(0, 1, FormationPhase.Defence));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Formation.Spot(1, 0, FormationPhase.Defence));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Formation.Spot(1, 7, FormationPhase.Defence));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Formation.ServerSpot(0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Formation.SetterSpot(2));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Formation.ApproachSpot(1, 2));
            Assert.AreEqual(0.0, Formation.ApproachSpot(1, 0).Z, 1e-12);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => Formation.ApproachSpot(0, 1));
        }
    }

    [TestFixture]
    public class AiSteerTests
    {
        private static PlayerBody Body(double x, double z, int side = -1) { return new PlayerBody(side, new Vec3d(x, 0, z)); }

        private static int RunTo(PlayerBody b, Vec3d target, int maxTicks, out double maxSpeed)
        {
            maxSpeed = 0.0;
            for (int n = 0; n < maxTicks; n++)
            {
                b.Step(AiSteer.Toward(b, target));
                if (b.HorizontalSpeed > maxSpeed) maxSpeed = b.HorizontalSpeed;
                if (PlayerAgent.Distance2D(b.Position, target) < 0.05 && b.HorizontalSpeed < 0.05) return n + 1;
            }
            return -1;
        }

        [Test]
        public void Arrives_AndStops_NearAndFar()
        {
            foreach (double d in new[] { 0.3, 1.0, 3.0, 8.0 })
            {
                PlayerBody b = Body(-10.0, 0.0);
                double ms;
                int ticks = RunTo(b, new Vec3d(-10.0 + d, 0, 0), 120 * 8, out ms);
                Assert.Greater(ticks, 0, "distance " + d);
                Assert.LessOrEqual(ticks / 120.0, d / 4.5 + 1.2, "distance " + d);
                Assert.LessOrEqual(ms, 4.5 + 1e-9);
            }
        }

        [Test]
        public void NeverOvershoots_InAStraightRun()
        {
            PlayerBody b = Body(-10.0, 0.0);
            Vec3d target = new Vec3d(-4.0, 0, 0);
            double farthest = -10.0;
            for (int n = 0; n < 1200; n++)
            {
                b.Step(AiSteer.Toward(b, target));
                if (b.Position.X > farthest) farthest = b.Position.X;
            }
            Assert.LessOrEqual(farthest, -4.0 + 0.03);
            Assert.AreEqual(-4.0, b.Position.X, 0.03);
        }

        [Test]
        public void Diagonal_AndFromAMovingStart_StillArrive()
        {
            PlayerBody b = Body(-6.0, 2.0);
            for (int n = 0; n < 90; n++) b.Step(new BodyInput(-1, -1));   // running the wrong way
            double ms;
            Assert.Greater(RunTo(b, new Vec3d(-3.0, 0, -4.0), 120 * 10, out ms), 0);
        }

        [Test]
        public void AtTarget_StickIsReleased_AndTinyDistancesGiveTinyInput()
        {
            PlayerBody b = Body(-5.0, 1.0);
            BodyInput i = AiSteer.Toward(b, new Vec3d(-5.0, 0, 1.0));
            Assert.AreEqual(0.0, i.MoveX, 1e-12);
            Assert.AreEqual(0.0, i.MoveZ, 1e-12);
            Assert.AreEqual(0.0, AiSteer.Toward(b, new Vec3d(-5.0 + 0.019, 0, 1.0)).MoveX, 1e-12);
            BodyInput small = AiSteer.Toward(b, new Vec3d(-5.0 + 0.03, 0, 1.0));
            Assert.Greater(small.MoveX, 0.0);
            Assert.Less(small.MoveX, 0.25);
            Assert.IsFalse(small.Jump);
        }

        [Test]
        public void FarTarget_AsksForFullSpeed()
        {
            PlayerBody b = Body(-10.0, 0.0);
            BodyInput i = AiSteer.Toward(b, new Vec3d(-1.0, 0, 0));
            Assert.AreEqual(1.0, i.MoveX, 1e-12);
        }

        [Test]
        public void TargetBehindTheNet_BodyStopsAtTheNetGap_NoNaN()
        {
            PlayerBody b = Body(-3.0, 0.0);
            for (int n = 0; n < 600; n++) b.Step(AiSteer.Toward(b, new Vec3d(2.0, 0, 0)));
            Assert.AreEqual(-0.3, b.Position.X, 1e-9);
            Assert.IsFalse(double.IsNaN(b.Position.Z));
        }

        [Test]
        public void SameRun_SameResult_AndNullThrows()
        {
            PlayerBody a = Body(-8.0, 3.0), c = Body(-8.0, 3.0);
            for (int n = 0; n < 500; n++)
            {
                a.Step(AiSteer.Toward(a, new Vec3d(-2.0, 0, -2.0)));
                c.Step(AiSteer.Toward(c, new Vec3d(-2.0, 0, -2.0)));
            }
            Assert.AreEqual(a.StateHash(), c.StateHash());
            Assert.Throws<System.ArgumentNullException>(() => AiSteer.Toward(null, Vec3d.Zero));
        }

        [Test]
        public void SlowBody_StillStops_WithoutOvershoot()
        {
            PlayerBody b = new PlayerBody(-1, new Vec3d(-8.0, 0, 0), new BodySettings { Acceleration = 5.0, MaxSpeed = 6.0 });
            Vec3d target = new Vec3d(-3.0, 0, 0);
            double far = -8.0;
            for (int n = 0; n < 1500; n++) { b.Step(AiSteer.Toward(b, target)); if (b.Position.X > far) far = b.Position.X; }
            Assert.LessOrEqual(far, -3.0 + 0.05);
            Assert.AreEqual(-3.0, b.Position.X, 0.05);
        }
    }
}