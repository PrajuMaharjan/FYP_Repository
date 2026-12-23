using System.Collections.Generic;
using NUnit.Framework;
using BenchToBanner.Match;
using BenchToBanner.Physics;
using BenchToBanner.Sim;

namespace BenchToBanner.Tests
{
    [TestFixture]
    public class HumanControlsTests
    {
        private static MatchSim ServingHuman(out int human)
        {
            for (int id = 1; id <= 6; id++)
            {
                SimConfig cfg = new SimConfig();
                cfg.Seed = 5; cfg.HumanPlayer = id; cfg.FirstServer = 0;
                MatchSim sim = new MatchSim(cfg);
                if (sim.HumanIsServing) { human = id; return sim; }
            }
            throw new System.Exception("no server on team 0");
        }

        private static MatchSim LiveHuman4()
        {
            SimConfig cfg = new SimConfig();
            cfg.Seed = 2; cfg.HumanPlayer = 4; cfg.FirstServer = 1;
            MatchSim sim = new MatchSim(cfg);
            for (int n = 0; n < 120 * 30 && sim.Phase != SimPhase.Live; n++) sim.Step(HumanInput.None);
            for (int n = 0; n < 60; n++) sim.Step(HumanInput.None);
            Assert.AreEqual(SimPhase.Live, sim.Phase);
            return sim;
        }

        private const double Dt = 1.0 / 120.0;

        [Test]
        public void Serving_Click_IsAFloatServe()
        {
            int h; MatchSim sim = ServingHuman(out h);
            RawControls r = new RawControls(); r.Click = true;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsTrue(i.Contact); Assert.IsFalse(i.SkyBall); Assert.IsFalse(i.Jump);
        }

        [Test]
        public void Serving_HoldSpaceThenRelease_IsASkyBall()
        {
            int h; MatchSim sim = ServingHuman(out h);
            HumanControls c = new HumanControls();
            RawControls held = new RawControls(); held.SpaceHeld = true;
            for (int n = 0; n < 40; n++)
            {
                HumanInput during = c.Map(sim, held, Dt);
                Assert.IsFalse(during.Contact); Assert.IsFalse(during.Jump);      // nothing happens while holding
            }
            RawControls rel = new RawControls(); rel.SpaceReleased = true;
            HumanInput i = c.Map(sim, rel, Dt);
            Assert.IsTrue(i.Contact); Assert.IsTrue(i.SkyBall); Assert.IsFalse(i.Jump);
        }

        [Test]
        public void Serving_TapSpace_Jumps_AndAHoldTimerDoesNotLeakIntoTheNextTap()
        {
            int h; MatchSim sim = ServingHuman(out h);
            HumanControls c = new HumanControls();
            RawControls held = new RawControls(); held.SpaceHeld = true;
            RawControls rel = new RawControls(); rel.SpaceReleased = true;
            for (int n = 0; n < 5; n++) c.Map(sim, held, Dt);
            HumanInput tap = c.Map(sim, rel, Dt);
            Assert.IsTrue(tap.Jump); Assert.IsFalse(tap.Contact);
            for (int n = 0; n < 60; n++) c.Map(sim, held, Dt);
            c.Map(sim, rel, Dt);                                             // a long hold ends...
            for (int n = 0; n < 5; n++) c.Map(sim, held, Dt);
            HumanInput again = c.Map(sim, rel, Dt);                          // ...and the next short one is a jump again
            Assert.IsTrue(again.Jump); Assert.IsFalse(again.SkyBall);
        }

        [Test]
        public void Serving_MouseAimAndMoveAreCarriedThrough()
        {
            int h; MatchSim sim = ServingHuman(out h);
            RawControls r = new RawControls(); r.MoveX = 0.5; r.MoveZ = -1; r.AimX = 4; r.AimZ = 2; r.Dive = true;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.AreEqual(0.5, i.MoveX); Assert.AreEqual(-1.0, i.MoveZ); Assert.AreEqual(4.0, i.AimX); Assert.AreEqual(2.0, i.AimZ); Assert.IsTrue(i.Dive);
        }

        [Test]
        public void Live_ClickDoesNothing_OnlySpaceActs()
        {
            MatchSim sim = LiveHuman4();
            sim.ForceBall(new Vec3d(sim.HumanSide * 5.0, 1.0, 0.0), Vec3d.Zero);
            RawControls r = new RawControls(); r.Click = true;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsFalse(i.Contact); Assert.IsFalse(i.Jump);
        }

        [Test]
        public void Live_BallOnTheOtherSide_SpaceJumps()
        {
            MatchSim sim = LiveHuman4();
            sim.ForceBall(new Vec3d(-sim.HumanSide * 5.0, 3.0, 0.0), Vec3d.Zero);
            RawControls r = new RawControls(); r.SpacePressed = true;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsTrue(i.Jump); Assert.IsFalse(i.Contact);
        }

        [Test]
        public void Live_FirstTouch_SpacePlaysTheBall_EvenWhenHigh()
        {
            MatchSim sim = LiveHuman4();
            sim.ForceBall(new Vec3d(sim.HumanSide * 5.0, 3.0, 0.0), Vec3d.Zero);
            Assert.AreEqual(1, sim.HumanNextTouch);
            RawControls r = new RawControls(); r.SpacePressed = true;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsTrue(i.Contact); Assert.IsFalse(i.Jump);
        }

        private static MatchSim LiveHumanOnThirdTouch()
        {
            MatchSim sim = LiveHuman4();
            int side = sim.HumanSide;
            Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 1, false, false, false, false, sim.Time)));
            Assert.IsTrue(sim.Match.Fire(RallyEvent.Touch(side, 2, false, false, false, false, sim.Time)));
            Assert.AreEqual(3, sim.HumanNextTouch);
            return sim;
        }

        [Test]
        public void Live_ThirdTouch_HighBall_SpaceJumps_ThenSpaceAttacks()
        {
            MatchSim sim = LiveHumanOnThirdTouch();
            sim.ForceBall(new Vec3d(sim.HumanSide * 3.0, 3.0, 0.0), Vec3d.Zero);
            RawControls r = new RawControls(); r.SpacePressed = true;
            HumanControls c = new HumanControls();
            HumanInput first = c.Map(sim, r, Dt);
            Assert.IsTrue(first.Jump); Assert.IsFalse(first.Contact);
            // in the air the same button attacks
            PlayerBody b = sim.Body(4);
            b.Reset(new Vec3d(sim.HumanSide * 3.0, 0, 0));
            for (int n = 0; n < 30 && !b.IsAirborne; n++) b.Step(new BodyInput(0, 0, true, false));
            Assert.IsTrue(b.IsAirborne);
            HumanInput second = c.Map(sim, r, Dt);
            Assert.IsTrue(second.Contact); Assert.IsFalse(second.Jump);
        }

        [Test]
        public void Live_ThirdTouch_LowBall_SpacePlaysIt_NoJump()
        {
            MatchSim sim = LiveHumanOnThirdTouch();
            sim.ForceBall(new Vec3d(sim.HumanSide * 4.0, 1.0, 0.0), Vec3d.Zero);
            RawControls r = new RawControls(); r.SpacePressed = true;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsTrue(i.Contact); Assert.IsFalse(i.Jump);
        }

        [Test]
        public void BetweenRallies_WhenNotServing_SpaceJustJumps()
        {
            SimConfig cfg = new SimConfig(); cfg.Seed = 2; cfg.HumanPlayer = 4; cfg.FirstServer = 1;
            MatchSim sim = new MatchSim(cfg);
            Assert.AreEqual(SimPhase.Ready, sim.Phase);
            Assert.IsFalse(sim.HumanIsServing);
            RawControls r = new RawControls(); r.SpacePressed = true;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsTrue(i.Jump); Assert.IsFalse(i.Contact);
        }

        [Test]
        public void NoHuman_ReturnsAnEmptyInput()
        {
            SimConfig cfg = new SimConfig(); cfg.HumanPlayer = -1;
            MatchSim sim = new MatchSim(cfg);
            RawControls r = new RawControls(); r.SpacePressed = true; r.Click = true; r.MoveX = 1;
            HumanInput i = new HumanControls().Map(sim, r, Dt);
            Assert.IsFalse(i.Contact); Assert.IsFalse(i.Jump); Assert.AreEqual(0.0, i.MoveX);
        }

        [Test]
        public void SkyBallServe_ThroughTheSim_PutsAHighBallInPlay_AndItIsPlayed()
        {
            int h; MatchSim sim = ServingHuman(out h);
            HumanControls c = new HumanControls();
            RawControls held = new RawControls(); held.SpaceHeld = true; held.AimX = -sim.HumanSide * 5.0; held.AimZ = 0.0;
            // the server must be standing behind the line: walk until the sim has served via timeout is not wanted, so wait for 1.5 s
            for (int n = 0; n < 180; n++) sim.Step(c.Map(sim, held, Dt));
            RawControls rel = new RawControls(); rel.SpaceReleased = true; rel.AimX = held.AimX; rel.AimZ = held.AimZ;
            sim.Step(c.Map(sim, rel, Dt));
            List<SimEvent> ev = sim.DrainEvents();
            SimEvent serve = ev.Find(e => e.Kind == SimEventKind.ServeHit);
            Assert.AreEqual((int)ServeKind.SkyBall, serve.Detail);
            double apex = 0;
            for (int n = 0; n < 120 * 5; n++) { sim.Step(HumanInput.None); if (sim.Ball.Position.Y > apex) apex = sim.Ball.Position.Y; }
            Assert.Greater(apex, 8.0);
        }
    }
}