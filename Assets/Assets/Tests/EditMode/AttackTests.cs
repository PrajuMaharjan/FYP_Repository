using System;
using System.Collections.Generic;
using NUnit.Framework;
using BenchToBanner.Physics;

namespace BenchToBanner.Tests
{
    [TestFixture]
    public class AttackTests
    {
        private static readonly BallPhysicsConfig Cfg = new BallPhysicsConfig();
        private static readonly CourtSpec Court = CourtSpec.Men;

        private static List<PlayerAgent> Six()
        {
            List<PlayerAgent> l = new List<PlayerAgent>();
            foreach (int side in new[] { -1, 1 })
                foreach (double x in new[] { 3.0, 6.0 })
                    foreach (double z in new[] { -3.0, 0.0, 3.0 })
                        l.Add(new PlayerAgent(side, new Vec3d(side * x, 0.0, z)));
            return l;
        }

        private static ChaseReturnSim Rally(ulong seed, bool attacks)
        {
            ReturnRules r = new ReturnRules(); r.MinFlightTime = 1.5; r.MaxFlightTime = 3.0; r.NetCollides = true;
            ChaseReturnSim sim = new ChaseReturnSim(Cfg, Court, Six(), null, r, seed);
            sim.TouchesPerSide = 3;
            sim.AttacksEnabled = attacks;
            sim.MaxContacts = 40;
            Assert.IsTrue(sim.Serve(new Vec3d(-10, 2.0, 0), new Vec3d(5.0, 0.105, 0.0), 1.6));
            int g = 0; while (sim.Step()) { if (++g > 2000000) throw new Exception("runaway"); }
            return sim;
        }

        // A set that is high enough to attack: contact ~3.2 m up, 1.5 m from the net on side +1, falling.
        private static TrajectoryResult HighSet()
        {
            Vec3d start = new Vec3d(4.5, 1.2, 0.0);
            LaunchSolution s = LaunchSolver.SolveByApexRise(start, new Vec3d(1.5, 3.2, 0.0), 3.4, Cfg);
            return TrajectorySimulator.Simulate(start, s.Velocity, Cfg);
        }

        [Test]
        public void Jump_HeightIsClosedForm_AndReturnsToFloor()
        {
            PlayerAgent p = new PlayerAgent(1, new Vec3d(3, 0, 0));
            p.StartJump(1.0);
            Assert.AreEqual(0.0, p.HeightAt(0.9), 1e-12);
            Assert.AreEqual(0.0, p.HeightAt(1.0), 1e-12);
            double apexT = 1.0 + Math.Sqrt(2.0 * 9.81 * 0.75) / 9.81;
            Assert.AreEqual(0.75, p.HeightAt(apexT), 1e-9);
            Assert.AreEqual(0.0, p.HeightAt(apexT * 3), 1e-12);
            double tauRise = p.JumpTimeToRise(0.5);
            Assert.AreEqual(0.5, p.HeightAt(1.0 + tauRise), 1e-9);
            Assert.IsTrue(double.IsNaN(p.JumpTimeToRise(0.8)));
        }

        [Test]
        public void Jump_PlayerStaysPutWhileAirborne()
        {
            PlayerAgent p = new PlayerAgent(1, new Vec3d(5, 0, 0));
            p.StartRun(new Vec3d(3, 0, 0));
            p.StartJump(0.6);   // takes off while still running (run needs about 0.75 s)
            Vec3d a = p.PositionAt(0.6), b = p.PositionAt(3.0);
            Assert.Greater(a.X, 3.0 + 1e-6, "setup: still short of the run target at takeoff");
            Assert.AreEqual(a.X, b.X, 1e-12);
            Assert.AreEqual(a.Z, b.Z, 1e-12);
        }

        [Test]
        public void Intercept_HighSet_IsAttackedAboveTheNet_ByAJumpingPlayer()
        {
            TrajectoryResult set = HighSet();
            InterceptPlan plan = AttackPlanner.PlanIntercept(set, Six(), Court, new InterceptSettings(), new AttackRules(), -1);
            Assert.IsTrue(plan.Feasible);
            Assert.IsTrue(plan.IsAttack);
            Assert.GreaterOrEqual(plan.ContactPoint.Y, 2.7);
            Assert.Greater(plan.Time, plan.TakeoffTime);
            Assert.GreaterOrEqual(plan.TakeoffTime, 0.3);
            // the hitter must be in place (within reach of the contact point's floor spot) when leaving the floor
            List<PlayerAgent> ps = Six();
            Assert.AreEqual(0.0, ps[plan.PlayerIndex].RemainingDistance(plan.ContactPoint, plan.TakeoffTime), 1e-9);
        }

        [Test]
        public void Intercept_LowBall_IsNotAttackable()
        {
            Vec3d start = new Vec3d(4.5, 1.0, 0.0);
            LaunchSolution s = LaunchSolver.SolveByApexRise(start, new Vec3d(1.5, 1.2, 0.0), 1.2, Cfg);
            TrajectoryResult low = TrajectorySimulator.Simulate(start, s.Velocity, Cfg);
            Assert.IsFalse(AttackPlanner.PlanIntercept(low, Six(), Court, new InterceptSettings(), new AttackRules(), -1).Feasible);
        }

        [Test]
        public void Intercept_PlayersTooFarToArriveBeforeTakeoff_CannotAttack()
        {
            // Everyone is 7+ m from the contact spot; a quick high ball gives them well under the 1.6 s the run needs.
            List<PlayerAgent> far = new List<PlayerAgent>();
            far.Add(new PlayerAgent(1, new Vec3d(8.5, 0, 4.0)));
            Vec3d start = new Vec3d(4.5, 1.2, 0.0);
            LaunchSolution s = LaunchSolver.SolveByApexRise(start, new Vec3d(1.5, 3.2, 0.0), 3.4, Cfg);
            TrajectoryResult set = TrajectorySimulator.Simulate(start, s.Velocity, Cfg);
            Assert.IsFalse(AttackPlanner.PlanIntercept(set, far, Court, new InterceptSettings(), new AttackRules(), -1).Feasible);
        }

        [Test]
        public void Intercept_PlayerWhoCannotJump_NeverAttacks()
        {
            List<PlayerAgent> l = new List<PlayerAgent>();
            foreach (PlayerAgent p in Six()) l.Add(new PlayerAgent(p.Side, p.Position, 4.5, 0.3, 0.6, 2.45, 0.0));
            Assert.IsFalse(AttackPlanner.PlanIntercept(HighSet(), l, Court, new InterceptSettings(), new AttackRules(), -1).Feasible);
        }

        [Test]
        public void Shot_FromAttackHeight_IsLegalAndFast()
        {
            int found = 0;
            for (ulong seed = 1; seed <= 40; seed++)
            {
                DeterministicRng rng = new DeterministicRng(seed);
                Vec3d contact = new Vec3d(1.5, 3.1, 0.5);
                ReturnShot shot = AttackPlanner.PlanShot(contact, 1, Court, Cfg, rng, new AttackRules());
                if (!shot.Found) continue;
                found++;
                Assert.IsTrue(shot.Flight.CrossesNetLegally(Court, Cfg, 0.1));
                Assert.IsTrue(Court.IsInCourt(shot.Flight.LandingPosition));
                Assert.Less(shot.Flight.LandingPosition.X, 0.0);
                Assert.GreaterOrEqual(shot.Solution.Speed, 14.0);
            }
            Assert.GreaterOrEqual(found, 30, "most seeds should find a legal spike from 3.1 m");
        }

        [Test]
        public void Shot_FromLowContact_FindsNothing()
        {
            DeterministicRng rng = new DeterministicRng(1);
            ReturnShot shot = AttackPlanner.PlanShot(new Vec3d(1.0, 1.0, 0.0), 1, Court, Cfg, rng, new AttackRules());
            Assert.IsFalse(shot.Found);
        }

        [Test]
        public void Rally_WithAttacksOn_SomeContactsAreAttacks_AndTheyAreOnTheThirdTouch()
        {
            int attacks = 0;
            for (ulong seed = 1; seed <= 12; seed++)
            {
                ChaseReturnSim sim = Rally(seed, true);
                foreach (SimEventInfo e in sim.Log)
                    if (e.Type == SimEventType.Contact && e.Attack) { attacks++; Assert.GreaterOrEqual(e.Touch, 2); }
            }
            Assert.Greater(attacks, 0);
        }

        [Test]
        public void Rally_WithAttacksOff_NeverAttacks()
        {
            for (ulong seed = 1; seed <= 6; seed++)
                foreach (SimEventInfo e in Rally(seed, false).Log) Assert.IsFalse(e.Attack);
        }

        [Test]
        public void Rally_Attack_IsPlayedByAJumpingPlayer_AboveStandingReachRange()
        {
            for (ulong seed = 1; seed <= 12; seed++)
            {
                ChaseReturnSim sim = Rally(seed, true);
                foreach (SimEventInfo e in sim.Log)
                    if (e.Type == SimEventType.Contact && e.Attack)
                        Assert.GreaterOrEqual(e.BallPosition.Y, 2.7);
            }
        }

        [Test]
        public void Rally_WithAttacks_IsDeterministic()
        {
            Assert.AreEqual(Rally(7, true).Fingerprint, Rally(7, true).Fingerprint);
        }
    }
}