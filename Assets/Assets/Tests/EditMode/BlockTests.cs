using System.Collections.Generic;
using NUnit.Framework;
using BenchToBanner.Match;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class BlockTests
    {
        private static readonly BallPhysicsConfig Cfg = BallPhysicsConfig.Default;
        private static readonly CourtSpec Court = CourtSpec.Men;
        private static readonly BlockSettings S = BlockSettings.Default;

        private static TrajectoryResult Attack(int side, double z = 0.0, double vz = 0.0)
        {
            // from the attacker's side towards the net, falling
            return TrajectorySimulator.Simulate(new Vec3d(side * 2.0, 3.6, z), new Vec3d(-side * 14.0, -5.0, vz), Cfg);
        }

        private static Blocker Wide(int id = 11, double z = 0.0)
        {
            return new Blocker(id, z, 100.0, 0.0, 10.0);   // a pad that covers every height (probe)
        }

        private static BlockResult Probe(TrajectoryResult f, int side, double z = 0.0)
        {
            return BlockPlanner.Resolve(f, side, new[] { new Blocker(11, z, 10.0, 0.0, 10.0) { } }, Court, Cfg,
                new BlockSettings { PadHeight = 100.0 });
        }

        [Test]
        public void StraightAtBlocker_IsBlocked_AndBouncesBack()
        {
            TrajectoryResult f = Attack(-1);
            BlockResult p = Probe(f, -1);
            Assert.IsTrue(p.Blocked);
            // put the hands where the ball is
            Blocker b = new Blocker(11, 0.0, p.ContactPosition.Y + 0.1, 0.0, 10.0);
            BlockResult r = BlockPlanner.Resolve(f, -1, new[] { b }, Court, Cfg);
            Assert.IsTrue(r.Blocked);
            Assert.AreEqual(11, r.BlockerId);
            Assert.Less(r.OutgoingVelocity.X, 0.0);                  // came in going +X, leaves going -X
            Assert.AreEqual(-S.Restitution * r.IncomingVelocity.X, r.OutgoingVelocity.X, 1e-9);
            Assert.AreEqual(r.IncomingVelocity.Y * S.TangentialRetention, r.OutgoingVelocity.Y, 1e-9);
            Assert.AreEqual(-(S.HandsOverNet + Cfg.Radius), r.ContactPosition.X, 1e-9);
        }

        [Test]
        public void SteepBlock_LandsOnAttackersSide_AStuff()
        {
            TrajectoryResult f = Attack(-1);
            BlockResult p = Probe(f, -1);
            BlockResult r = BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, p.ContactPosition.Y + 0.1, 0.0, 10.0) }, Court, Cfg);
            Assert.IsTrue(r.After.Landed);
            Assert.Less(r.After.LandingPosition.X, 0.0);
        }

        [Test]
        public void BallAboveHands_NotBlocked_Boundary()
        {
            TrajectoryResult f = Attack(-1);
            double y = Probe(f, -1).ContactPosition.Y;
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y - Cfg.Radius - 1e-6, 0.0, 10.0) }, Court, Cfg).Blocked);
            Assert.IsTrue(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y - Cfg.Radius + 1e-6, 0.0, 10.0) }, Court, Cfg).Blocked);
        }

        [Test]
        public void BallBelowHands_NotBlocked_Boundary()
        {
            TrajectoryResult f = Attack(-1);
            double y = Probe(f, -1).ContactPosition.Y;
            double top = y + S.PadHeight + Cfg.Radius;
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, top + 1e-6, 0.0, 10.0) }, Court, Cfg).Blocked);
            Assert.IsTrue(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, top - 1e-6, 0.0, 10.0) }, Court, Cfg).Blocked);
        }

        [Test]
        public void SidewaysMiss_NotBlocked_Boundary()
        {
            TrajectoryResult f = Attack(-1);
            BlockResult p = Probe(f, -1);
            double y = p.ContactPosition.Y + 0.1;
            double edge = S.HalfWidth + Cfg.Radius;
            Assert.IsTrue(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, edge - 1e-6, y, 0.0, 10.0) }, Court, Cfg).Blocked);
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, edge + 1e-6, y, 0.0, 10.0) }, Court, Cfg).Blocked);
            Assert.IsTrue(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, -(edge - 1e-6), y, 0.0, 10.0) }, Court, Cfg).Blocked);
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, -(edge + 1e-6), y, 0.0, 10.0) }, Court, Cfg).Blocked);
        }

        [Test]
        public void HandsUpTooEarlyOrTooLate_NotBlocked()
        {
            TrajectoryResult f = Attack(-1);
            BlockResult p = Probe(f, -1);
            double y = p.ContactPosition.Y + 0.1, t = p.ContactTime;
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y, t + 1e-6, 10.0) }, Court, Cfg).Blocked);
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y, 0.0, t - 1e-6) }, Court, Cfg).Blocked);
            Assert.IsTrue(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y, t - 1e-6, t + 1e-6) }, Court, Cfg).Blocked);
        }

        [Test]
        public void TwoBlockers_NearestToBallBlocks_TieGoesToFirst()
        {
            TrajectoryResult f = Attack(-1, 0.0);
            double y = Probe(f, -1).ContactPosition.Y + 0.1;
            Blocker far = new Blocker(11, 0.5, y, 0.0, 10.0), near = new Blocker(12, -0.2, y, 0.0, 10.0);
            BlockResult r = BlockPlanner.Resolve(f, -1, new[] { far, near }, Court, Cfg);
            Assert.AreEqual(1, r.BlockerIndex);
            Assert.AreEqual(12, r.BlockerId);
            Blocker l = new Blocker(21, -0.3, y, 0.0, 10.0), rr = new Blocker(22, 0.3, y, 0.0, 10.0);
            Assert.AreEqual(21, BlockPlanner.Resolve(f, -1, new[] { l, rr }, Court, Cfg).BlockerId);
            Assert.AreEqual(22, BlockPlanner.Resolve(f, -1, new[] { rr, l }, Court, Cfg).BlockerId);
        }

        [Test]
        public void BackRowFlag_IsPassedThrough()
        {
            TrajectoryResult f = Attack(-1);
            double y = Probe(f, -1).ContactPosition.Y + 0.1;
            Assert.IsTrue(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y, 0.0, 10.0, true) }, Court, Cfg).BackRow);
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y, 0.0, 10.0, false) }, Court, Cfg).BackRow);
        }

        [Test]
        public void BallAlreadyInsideHandPlane_NotBlocked()
        {
            TrajectoryResult f = TrajectorySimulator.Simulate(new Vec3d(-0.2, 3.0, 0.0), new Vec3d(10.0, -2.0, 0.0), Cfg);
            Blocker b = new Blocker(11, 0.0, 3.0, 0.0, 10.0);   // hands right where the ball is
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { b }, Court, Cfg).Blocked);
            // the same hands do block a ball that starts further back
            TrajectoryResult g = TrajectorySimulator.Simulate(new Vec3d(-1.0, 3.0, 0.0), new Vec3d(10.0, 0.0, 0.0), Cfg);
            Assert.IsTrue(BlockPlanner.Resolve(g, -1, new[] { b }, Court, Cfg).Blocked);
        }

        [Test]
        public void BallNeverReachesTheNet_NotBlocked()
        {
            TrajectoryResult f = TrajectorySimulator.Simulate(new Vec3d(-8.0, 3.0, 0.0), new Vec3d(2.0, 1.0, 0.0), Cfg);
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new[] { Wide() }, Court, Cfg).Blocked);
        }

        [Test]
        public void NoBlockers_NotBlocked_BadSideThrows()
        {
            TrajectoryResult f = Attack(-1);
            Assert.IsFalse(BlockPlanner.Resolve(f, -1, new Blocker[0], Court, Cfg).Blocked);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => BlockPlanner.Resolve(f, 0, new[] { Wide() }, Court, Cfg));
        }

        [Test]
        public void MirroredAttack_GivesMirroredResult()
        {
            TrajectoryResult fa = Attack(-1, 0.3, 0.4), fb = Attack(1, 0.3, 0.4);
            double ya = Probe(fa, -1, 0.3).ContactPosition.Y + 0.1;
            BlockResult a = BlockPlanner.Resolve(fa, -1, new[] { new Blocker(11, 0.3, ya, 0.0, 10.0) }, Court, Cfg);
            BlockResult b = BlockPlanner.Resolve(fb, 1, new[] { new Blocker(11, 0.3, ya, 0.0, 10.0) }, Court, Cfg);
            Assert.IsTrue(a.Blocked && b.Blocked);
            Assert.AreEqual(a.ContactPosition.X, -b.ContactPosition.X, 1e-9);
            Assert.AreEqual(a.OutgoingVelocity.X, -b.OutgoingVelocity.X, 1e-9);
            Assert.AreEqual(a.OutgoingVelocity.Z, b.OutgoingVelocity.Z, 1e-9);
        }

        [Test]
        public void SidewaysSpeed_UsesTangentialRetention()
        {
            TrajectoryResult f = Attack(-1, 0.0, 3.0);
            double y = Probe(f, -1).ContactPosition.Y + 0.1;
            BlockResult r = BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, Probe(f, -1).ContactPosition.Z, y, 0.0, 10.0) }, Court, Cfg);
            Assert.AreEqual(r.IncomingVelocity.Z * S.TangentialRetention, r.OutgoingVelocity.Z, 1e-9);
        }

        [Test]
        public void DeadBlock_DropsStraightDownAtTheHands()
        {
            BlockSettings soft = new BlockSettings { Restitution = 0.0, TangentialRetention = 1.0 };
            TrajectoryResult f = Attack(-1);
            double y = Probe(f, -1).ContactPosition.Y + 0.1;
            BlockResult r = BlockPlanner.Resolve(f, -1, new[] { new Blocker(11, 0.0, y, 0.0, 10.0) }, Court, Cfg, soft);
            Assert.IsTrue(r.Blocked);
            Assert.AreEqual(0.0, r.OutgoingVelocity.X, 1e-9);
            Assert.IsTrue(r.After.Landed);
            Assert.IsFalse(r.After.CrossedNet);
        }

        [Test]
        public void Deterministic_SameInputSameFingerprint()
        {
            TrajectoryResult f = Attack(-1);
            double y = Probe(f, -1).ContactPosition.Y + 0.1;
            Blocker[] bl = { new Blocker(11, 0.0, y, 0.0, 10.0) };
            Assert.AreEqual(BlockPlanner.Resolve(f, -1, bl, Court, Cfg).After.Fingerprint(),
                            BlockPlanner.Resolve(f, -1, bl, Court, Cfg).After.Fingerprint());
        }

        // ---------------------------------------------------------------- with the rally state machine
        private static RallyStateMachine AttackedRally()
        {
            RallyStateMachine m = new RallyStateMachine(-1, 1);
            m.Fire(RallyEvent.ServeHit(-1, 1));
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13, sendsOver: true, attackHit: true));   // side +1 attacks towards side -1
            return m;
        }

        [Test]
        public void StuffBlock_PointToBlockers_ThroughTheRallyMachine()
        {
            // attackers on side +1, blockers on side -1
            TrajectoryResult f = Attack(1);
            double y = BlockPlanner.Resolve(f, 1, new[] { new Blocker(2, 0.0, 100.0, 0.0, 10.0) }, Court, Cfg, new BlockSettings { PadHeight = 100.0 }).ContactPosition.Y + 0.1;
            BlockResult r = BlockPlanner.Resolve(f, 1, new[] { new Blocker(2, 0.0, y, 0.0, 10.0) }, Court, Cfg);
            Assert.IsTrue(r.Blocked);

            RallyStateMachine m = AttackedRally();
            Assert.IsTrue(m.Fire(RallyEvent.Block(-1, r.BlockerId, r.BackRow)));
            Assert.AreEqual(RallyState.Block, m.State);
            int landSide = r.After.LandingPosition.X < 0.0 ? -1 : 1;
            Assert.AreEqual(1, landSide);                                     // bounced back into the attackers' court
            Assert.IsTrue(m.Fire(RallyEvent.Landed(landSide, Court.IsBallIn(r.After.LandingPosition))));
            Assert.AreEqual(-1, m.LastResult.WinnerSide);
        }

        [Test]
        public void BackRowBlocker_ThroughTheMachine_IsFault()
        {
            RallyStateMachine m = AttackedRally();
            Assert.IsTrue(m.Fire(RallyEvent.Block(-1, 5, backRow: true)));
            Assert.AreEqual(FaultKind.BackRowBlock, m.LastResult.Fault);
            Assert.AreEqual(1, m.LastResult.WinnerSide);
        }
    }
}