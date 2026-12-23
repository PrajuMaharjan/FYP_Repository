using System.Collections.Generic;
using NUnit.Framework;
using BenchToBanner.AI;
using BenchToBanner.Match;
using BenchToBanner.Physics;
using BenchToBanner.Sim;

namespace BenchToBanner.Tests
{
    [TestFixture]
    public class AimZoneTests
    {
        private const double Dt = 1.0 / 120.0;

        // ---------------------------------------------------------------- the zone map itself
        [Test]
        public void Opponent_Zones_AreOnTheFarSide_FrontIsShortBackIsDeep()
        {
            Vec3d back = AimZones.Opponent(-1, 0, 1), mid = AimZones.Opponent(-1, 0, 0), front = AimZones.Opponent(-1, 0, -1);
            Assert.AreEqual(7.5, back.X, 1e-9); Assert.AreEqual(5.5, mid.X, 1e-9); Assert.AreEqual(3.0, front.X, 1e-9);
            Vec3d other = AimZones.Opponent(+1, 0, 1);
            Assert.AreEqual(-7.5, other.X, 1e-9);
        }

        [Test]
        public void Opponent_LeftAndRight_AreAsThePlayerSeesThem_OnBothSides()
        {
            // right of a team on side +1 is +z, right of a team on side -1 is -z (the world is left-handed)
            Assert.AreEqual(2.7, AimZones.Opponent(+1, +1, 0).Z, 1e-9);
            Assert.AreEqual(-2.7, AimZones.Opponent(+1, -1, 0).Z, 1e-9);
            Assert.AreEqual(-2.7, AimZones.Opponent(-1, +1, 0).Z, 1e-9);
            Assert.AreEqual(2.7, AimZones.Opponent(-1, -1, 0).Z, 1e-9);
            Assert.AreEqual(0.0, AimZones.Opponent(-1, 0, 1).Z, 1e-9);
        }

        [Test]
        public void AllNineZones_AreInsideTheCourt()
        {
            CourtSpec court = new SimConfig().Court;
            for (int side = -1; side <= 1; side += 2)
                for (int lx = -1; lx <= 1; lx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        Vec3d p = AimZones.Opponent(side, lx, dy);
                        Assert.IsTrue(court.IsBallIn(new Vec3d(p.X, 0.105, p.Z)), side + "," + lx + "," + dy);
                        Assert.Less(side * p.X, 0.0);
                    }
        }

        [Test]
        public void SetTarget_IsOverTheHittersApproachSide_AndHitterPositionsMatch()
        {
            Assert.AreEqual(Formation.ApproachSpot(-1, 1).Z, AimZones.SetTarget(-1, 1).Z, 1e-9);
            Assert.AreEqual(-1.3, AimZones.SetTarget(-1, 0).X, 1e-9);
            Assert.AreEqual(1.3, AimZones.SetTarget(+1, 0).X, 1e-9);
            Assert.AreEqual(4, AimZones.HitterPosition(-1));
            Assert.AreEqual(3, AimZones.HitterPosition(0));
            Assert.AreEqual(2, AimZones.HitterPosition(+1));
        }

        [Test]
        public void BadDirections_Throw()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => AimZones.Opponent(0, 0, 0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => AimZones.Opponent(1, 2, 0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => AimZones.SetTarget(1, 0 - 2));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => AimZones.HitterPosition(5));
        }

        // ---------------------------------------------------------------- the controls carry the zone through
        [Test]
        public void HumanControls_CarriesTheZone_AndClampsIt()
        {
            SimConfig cfg = new SimConfig(); cfg.HumanPlayer = 4; cfg.FirstServer = 1;
            MatchSim sim = new MatchSim(cfg);
            RawControls r = new RawControls(); r.UseZone = true; r.ZoneX = 5; r.ZoneY = -7;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsTrue(i.UseZone); Assert.AreEqual(1, i.ZoneX); Assert.AreEqual(-1, i.ZoneY);
        }

        // ---------------------------------------------------------------- through the sim
        private static MatchSim LiveHuman4()
        {
            SimConfig cfg = new SimConfig(); cfg.Seed = 2; cfg.HumanPlayer = 4; cfg.FirstServer = 1;
            MatchSim sim = new MatchSim(cfg);
            for (int n = 0; n < 120 * 30 && sim.Phase != SimPhase.Live; n++) sim.Step(HumanInput.None);
            for (int n = 0; n < 60; n++) sim.Step(HumanInput.None);
            Assert.AreEqual(SimPhase.Live, sim.Phase);
            return sim;
        }

        private static HumanInput Press(int zx, int zy)
        {
            HumanInput h = new HumanInput(); h.Contact = true; h.UseZone = true; h.ZoneX = zx; h.ZoneY = zy; return h;
        }

        private static Vec3d Landing(MatchSim sim)
        {
            TrajectoryResult t = TrajectorySimulator.Simulate(sim.Ball.Position, sim.Ball.Velocity, sim.Config.Ball);
            Assert.IsTrue(t.Landed);
            return t.LandingPosition;
        }

        [Test]
        public void FirstTouch_GoesToTheSetter_WhateverIsHeld()
        {
            MatchSim sim = LiveHuman4();
            int side = sim.HumanSide;
            sim.Body(4).Reset(new Vec3d(side * 5.0, 0, 0));
            sim.ForceBall(new Vec3d(side * 5.0, 1.0, 0.0), Vec3d.Zero);
            sim.Step(Press(1, 1));                                           // holding up-right must not send a pass over the net
            Assert.AreEqual(1, sim.DrainEvents().FindAll(e => e.Kind == SimEventKind.Touch).Count);
            Vec3d land = Landing(sim);
            Vec3d setter = Formation.SetterSpot(side);
            Assert.Less(PlayerAgent.Distance2D(land, setter), 0.6);
        }

        [Test]
        public void SecondTouch_SetGoesOverTheHeldHitterSide()
        {
            int[][] holds = { new[] { 1, 0 }, new[] { 0, 1 } };          // right; and up/down alone = the middle hitter (the human is the left hitter himself)
            foreach (int[] hold in holds)
            {
                int lateral = hold[0];
                MatchSim sim = LiveHuman4();
                int side = sim.HumanSide;
                Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 1, false, false, false, false, sim.Time)));
                Assert.AreEqual(2, sim.HumanNextTouch);
                sim.Body(4).Reset(new Vec3d(side * 4.0, 0, 0));
                sim.ForceBall(new Vec3d(side * 4.0, 1.9, 0.0), Vec3d.Zero);
                sim.Step(Press(hold[0], hold[1]));
                Assert.AreEqual(1, sim.DrainEvents().FindAll(e => e.Kind == SimEventKind.Touch).Count, "lateral " + lateral);
                Vec3d land = Landing(sim);
                Assert.Less(PlayerAgent.Distance2D(land, AimZones.SetTarget(side, lateral)), 0.7, "lateral " + lateral);
            }
        }

        [Test]
        public void SecondTouch_HeldRight_MakesTheRightFrontPlayerTheHitter()
        {
            MatchSim sim = LiveHuman4();
            int side = sim.HumanSide;
            int team = sim.TeamOf(4);
            int rightFront = -1;
            for (int k = 0; k < sim.PlayerIds.Count; k++)
            {
                int id = sim.PlayerIds[k];
                if (sim.TeamOf(id) == team && sim.Match.Teams[team].PositionOf(id) == 2) rightFront = id;
            }
            Assert.GreaterOrEqual(rightFront, 0);
            Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 1, false, false, false, false, sim.Time)));
            sim.Body(4).Reset(new Vec3d(side * 4.0, 0, 0));
            sim.ForceBall(new Vec3d(side * 4.0, 1.9, 0.0), Vec3d.Zero);
            sim.Step(Press(+1, 0));
            List<SimEvent> ev = sim.DrainEvents();
            bool spikedByHim = false;
            for (int n = 0; n < 120 * 6 && !spikedByHim; n++)
            {
                sim.Step(HumanInput.None);
                ev.AddRange(sim.DrainEvents());
                spikedByHim = ev.Exists(e => e.Kind == SimEventKind.Touch && e.Player == rightFront && e.Detail == (int)ContactAction.Spike);
            }
            Assert.IsTrue(spikedByHim);
        }

        [Test]
        public void Spike_GoesToTheHeldZone_AndNoDirectionMeansTheMiddle()
        {
            int[][] cases = { new[] { 1, 1 }, new[] { -1, 1 }, new[] { 0, 0 } };
            foreach (int[] z in cases)
            {
                MatchSim sim = LiveHuman4();
                int side = sim.HumanSide;
                Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 1, false, false, false, false, sim.Time)));
                Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 2, false, false, false, false, sim.Time)));
                PlayerBody b = sim.Body(4);
                b.Reset(new Vec3d(side * 3.5, 0, 0));
                for (int n = 0; n < 30 && !(b.IsAirborne && b.HandHeight > 3.0); n++)
                {
                    HumanInput j = new HumanInput(); j.Jump = n == 0;
                    sim.Step(j);
                    sim.ForceBall(new Vec3d(b.Position.X, b.HandHeight - 0.1, b.Position.Z), Vec3d.Zero);
                }
                sim.ForceBall(new Vec3d(b.Position.X, b.HandHeight - 0.1, b.Position.Z), Vec3d.Zero);
                sim.Step(Press(z[0], z[1]));
                Assert.AreEqual(1, sim.DrainEvents().FindAll(e => e.Kind == SimEventKind.Touch).Count, z[0] + "," + z[1]);
                Vec3d want = AimZones.Opponent(side, z[0], z[1]);
                TrajectoryResult t = TrajectorySimulator.Simulate(sim.Ball.Position, sim.Ball.Velocity, sim.Config.Ball);
                Assert.Less(PlayerAgent.Distance2D(t.LandingPosition, want), 0.8, z[0] + "," + z[1]);
            }
        }

        [Test]
        public void ThirdTouch_EvenALowBall_GoesOverTheNetToTheHeldZone()
        {
            MatchSim sim = LiveHuman4();
            int side = sim.HumanSide;
            Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 1, false, false, false, false, sim.Time)));
            Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 2, false, false, false, false, sim.Time)));
            sim.Body(4).Reset(new Vec3d(side * 2.5, 0, 0));
            sim.ForceBall(new Vec3d(side * 2.5, 1.2, 0.0), Vec3d.Zero);
            sim.Step(Press(1, 1));
            Assert.AreEqual(1, sim.DrainEvents().FindAll(e => e.Kind == SimEventKind.Touch).Count);
            TrajectoryResult t = TrajectorySimulator.Simulate(sim.Ball.Position, sim.Ball.Velocity, sim.Config.Ball);
            Assert.Less(side * t.LandingPosition.X, 0.0);                    // it goes over, not to the setter
            Assert.Less(PlayerAgent.Distance2D(t.LandingPosition, AimZones.Opponent(side, 1, 1)), 2.0);
        }

        [Test]
        public void FloatServe_GoesToTheHeldZone()
        {
            for (int id = 1; id <= 6; id++)
            {
                SimConfig cfg = new SimConfig(); cfg.Seed = 5; cfg.HumanPlayer = id; cfg.FirstServer = 0;
                MatchSim sim = new MatchSim(cfg);
                if (!sim.HumanIsServing) continue;
                int side = sim.HumanSide;
                for (int n = 0; n < 150; n++) sim.Step(HumanInput.None);
                sim.Step(Press(1, 1));
                SimEvent serve = sim.DrainEvents().Find(e => e.Kind == SimEventKind.ServeHit);
                Assert.AreEqual((int)ServeKind.Float, serve.Detail);
                TrajectoryResult t = TrajectorySimulator.Simulate(sim.Ball.Position, sim.Ball.Velocity, sim.Config.Ball);
                Assert.Less(PlayerAgent.Distance2D(t.LandingPosition, AimZones.Opponent(side, 1, 1)), 0.8);
                return;
            }
            throw new System.Exception("no server");
        }
    }
}