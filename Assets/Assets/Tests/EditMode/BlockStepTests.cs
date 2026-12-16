using System.Collections.Generic;
using NUnit.Framework;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class BlockStepTests
    {
        private static readonly BallPhysicsConfig Cfg = BallPhysicsConfig.Default;
        private static readonly CourtSpec Court = CourtSpec.Men;

        private static TrajectoryResult Attack(int side, double z = 0.0)
        {
            return TrajectorySimulator.Simulate(new Vec3d(side * 2.0, 3.6, z), new Vec3d(-side * 14.0, -5.0, 0.0), Cfg);
        }

        // step the same flight a tick at a time and return the first block found
        private static BlockResult Live(int side, IList<Blocker> bl, double z = 0.0, BlockSettings s = null)
        {
            BallState cur = new BallState(new Vec3d(side * 2.0, 3.6, z), new Vec3d(-side * 14.0, -5.0, 0.0), 0.0);
            for (int i = 0; i < 400; i++)
            {
                BallState next = KinematicBall.Step(cur, Cfg);
                BlockResult r = BlockPlanner.CheckStep(cur, next, next.Time, side, bl, Cfg, s);
                if (r.Blocked) return r;
                cur = next;
            }
            return new BlockResult();
        }

        private static double ProbeY(int side, double z = 0.0)
        {
            return BlockPlanner.Resolve(Attack(side, z), side, new[] { new Blocker(1, z, 10.0, 0.0, 10.0) }, Court, Cfg,
                new BlockSettings { PadHeight = 100.0 }).ContactPosition.Y;
        }

        [Test]
        public void StepByStep_FindsTheSameBlock_AsTheWholeFlight()
        {
            double y = ProbeY(-1) + 0.1;
            Blocker[] bl = { new Blocker(11, 0.0, y, 0.0, 10.0) };
            BlockResult whole = BlockPlanner.Resolve(Attack(-1), -1, bl, Court, Cfg);
            BlockResult live = Live(-1, bl);
            Assert.IsTrue(whole.Blocked && live.Blocked);
            Assert.AreEqual(whole.BlockerId, live.BlockerId);
            Assert.AreEqual(whole.ContactPosition.X, live.ContactPosition.X, 1e-9);
            Assert.AreEqual(whole.ContactPosition.Y, live.ContactPosition.Y, 0.01);
            Assert.AreEqual(whole.OutgoingVelocity.X, live.OutgoingVelocity.X, 0.05);
            Assert.AreEqual(whole.OutgoingVelocity.Y, live.OutgoingVelocity.Y, 0.1);
            Assert.AreEqual(whole.ContactTime, live.ContactTime, 0.01);
        }

        [Test]
        public void Mirrored_Side_Works()
        {
            double y = ProbeY(1) + 0.1;
            BlockResult r = Live(1, new[] { new Blocker(11, 0.0, y, 0.0, 10.0) });
            Assert.IsTrue(r.Blocked);
            Assert.Greater(r.OutgoingVelocity.X, 0.0);
            Assert.AreEqual(Cfg.Radius + BlockSettings.Default.HandsOverNet, r.ContactPosition.X, 1e-9);
        }

        [Test]
        public void HeightAndSidewaysAndWindow_Boundaries()
        {
            double y = ProbeY(-1);
            Assert.IsFalse(Live(-1, new[] { new Blocker(1, 0.0, y - Cfg.Radius - 0.01, 0.0, 10.0) }).Blocked);
            Assert.IsTrue(Live(-1, new[] { new Blocker(1, 0.0, y - Cfg.Radius + 0.01, 0.0, 10.0) }).Blocked);
            double top = y + BlockSettings.Default.PadHeight + Cfg.Radius;
            Assert.IsFalse(Live(-1, new[] { new Blocker(1, 0.0, top + 0.01, 0.0, 10.0) }).Blocked);
            double edge = BlockSettings.Default.HalfWidth + Cfg.Radius;
            Assert.IsTrue(Live(-1, new[] { new Blocker(1, edge - 0.01, y + 0.1, 0.0, 10.0) }).Blocked);
            Assert.IsFalse(Live(-1, new[] { new Blocker(1, edge + 0.01, y + 0.1, 0.0, 10.0) }).Blocked);
            double t = Live(-1, new[] { new Blocker(1, 0.0, y + 0.1, 0.0, 10.0) }).ContactTime;
            Assert.IsFalse(Live(-1, new[] { new Blocker(1, 0.0, y + 0.1, t + 0.02, 10.0) }).Blocked);
            Assert.IsFalse(Live(-1, new[] { new Blocker(1, 0.0, y + 0.1, 0.0, t - 0.02) }).Blocked);
        }

        [Test]
        public void NotCrossing_OrMovingAway_OrNoBlockers_IsNoBlock()
        {
            Blocker[] bl = { new Blocker(1, 0.0, 3.0, 0.0, 10.0) };
            BallState a = new BallState(new Vec3d(-2.0, 3.0, 0.0), new Vec3d(10, 0, 0), 0.0);
            BallState b = new BallState(new Vec3d(-1.9, 3.0, 0.0), new Vec3d(10, 0, 0), 0.01);
            Assert.IsFalse(BlockPlanner.CheckStep(a, b, 0.01, -1, bl, Cfg).Blocked);          // does not reach the hands this tick
            BallState c = new BallState(new Vec3d(-0.1, 3.0, 0.0), new Vec3d(-10, 0, 0), 0.0);
            BallState d = new BallState(new Vec3d(-0.2, 3.0, 0.0), new Vec3d(-10, 0, 0), 0.01);
            Assert.IsFalse(BlockPlanner.CheckStep(c, d, 0.01, -1, bl, Cfg).Blocked);           // already past the hands, moving away
            Assert.IsFalse(BlockPlanner.CheckStep(a, b, 0.01, -1, new Blocker[0], Cfg).Blocked);
            Assert.IsFalse(BlockPlanner.CheckStep(a, b, 0.01, -1, null, Cfg).Blocked);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => BlockPlanner.CheckStep(a, b, 0.0, 0, bl, Cfg));
        }

        [Test]
        public void BackRowFlag_IsPassedThrough()
        {
            double y = ProbeY(-1) + 0.1;
            Assert.IsTrue(Live(-1, new[] { new Blocker(1, 0.0, y, 0.0, 10.0, true) }).BackRow);
            Assert.IsFalse(Live(-1, new[] { new Blocker(1, 0.0, y, 0.0, 10.0, false) }).BackRow);
        }

        [Test]
        public void ContactPoint_IsInterpolatedOnThePlane()
        {
            Blocker[] bl = { new Blocker(1, 0.0, 3.0, 0.0, 10.0) };
            double planeX = BlockSettings.Default.HandsOverNet + Cfg.Radius;
            BallState a = new BallState(new Vec3d(-planeX - 0.1, 3.0, 0.0), new Vec3d(10, 0, 0), 0.0);
            BallState b = new BallState(new Vec3d(-planeX + 0.1, 2.8, 0.0), new Vec3d(10, -2, 0), 0.02);
            BlockResult r = BlockPlanner.CheckStep(a, b, 0.02, -1, bl, Cfg);
            Assert.IsTrue(r.Blocked);
            Assert.AreEqual(-planeX, r.ContactPosition.X, 1e-12);
            Assert.AreEqual(2.9, r.ContactPosition.Y, 1e-9);
            Assert.AreEqual(-BlockSettings.Default.Restitution * 10.0, r.OutgoingVelocity.X, 1e-9);
        }
    }
}