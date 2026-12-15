using System.Collections.Generic;
using NUnit.Framework;
using BenchToBanner.Match;
using BenchToBanner.Sim;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class SimTests
    {
        private sealed class Played
        {
            public MatchSim Sim;
            public List<SimEvent> Events = new List<SimEvent>();
            public int BodyViolations;
            public int BallViolations;
        }

        private static SimConfig AiOnly(ulong seed)
        {
            SimConfig c = new SimConfig();
            c.HumanPlayer = -1;
            c.Seed = seed;
            return c;
        }

        private static Played PlayMatch(SimConfig cfg, long maxTicks = 120L * 3600 * 2)
        {
            Played p = new Played();
            p.Sim = new MatchSim(cfg);
            double r = cfg.Ball.Radius;
            while (p.Sim.Phase != SimPhase.MatchOver && p.Sim.Tick < maxTicks)
            {
                p.Sim.Step(HumanInput.None);
                p.Events.AddRange(p.Sim.DrainEvents());
                if (p.Sim.Ball.Position.Y < r - 1e-6) p.BallViolations++;
                for (int i = 0; i < p.Sim.PlayerIds.Count; i++)
                {
                    PlayerBody b = p.Sim.Body(p.Sim.PlayerIds[i]);
                    if (b.Side * b.Position.X < 0.3 - 1e-9 || System.Math.Abs(b.Position.X) > 12.0 + 1e-9 || System.Math.Abs(b.Position.Z) > 7.5 + 1e-9 || b.Position.Y < 0.0)
                        p.BodyViolations++;
                }
            }
            return p;
        }

        private static Played _cached;
        private static Played Match1 { get { if (_cached == null) _cached = PlayMatch(AiOnly(1)); return _cached; } }

        private static int Count(Played p, SimEventKind k)
        {
            int n = 0;
            for (int i = 0; i < p.Events.Count; i++) if (p.Events[i].Kind == k) n++;
            return n;
        }

        // ---------------------------------------------------------------- a whole match, AI against AI
        [Test]
        public void AiMatch_RunsToTheEnd_WithAWinnerOfThreeSets()
        {
            Played p = Match1;
            Assert.AreEqual(SimPhase.MatchOver, p.Sim.Phase);
            Assert.IsTrue(p.Sim.Match.IsOver);
            Assert.AreEqual(3, p.Sim.Match.Score.Sets(p.Sim.Match.Winner));
            Assert.Less(p.Sim.Match.Score.Sets(1 - p.Sim.Match.Winner), 3);
            Assert.AreEqual(1, Count(p, SimEventKind.MatchEnd));
            Assert.Greater(Count(p, SimEventKind.SetEnd), 2);
        }

        [Test]
        public void AiMatch_NeverBreaksTheRules_OrTheCourt()
        {
            Played p = Match1;
            Assert.AreEqual(0, p.Sim.RejectedContacts);
            Assert.AreEqual(0, Count(p, SimEventKind.Rejected));
            Assert.AreEqual(0, p.BodyViolations);
            Assert.AreEqual(0, p.BallViolations);
            Assert.AreEqual(0, Count(p, SimEventKind.Fault));          // the AI never serves from inside the court, stands in an overlap or blocks a serve
        }

        [Test]
        public void AiMatch_AttacksMostlyClearTheNet()
        {
            Played p = Match1;
            int netBalls = 0, points = 0;
            for (int i = 0; i < p.Events.Count; i++)
            {
                if (p.Events[i].Kind != SimEventKind.Point) continue;
                points++;
                if ((RallyEndReason)p.Events[i].Detail == RallyEndReason.NetBall) netBalls++;
            }
            Assert.Less(netBalls, points * 0.05);
        }

        [Test]
        public void AiMatch_EveryPointHasOneReason_AndScoresAddUp()
        {
            Played p = Match1;
            MatchScore replay = new MatchScore();
            int points = 0;
            for (int i = 0; i < p.Events.Count; i++)
            {
                if (p.Events[i].Kind != SimEventKind.Point) continue;
                points++;
                if (!replay.MatchOver) replay.AddPoint(p.Events[i].Team);
            }
            Assert.IsTrue(replay.MatchOver);
            Assert.AreEqual(p.Sim.Match.Winner, replay.MatchWinner);
            Assert.AreEqual(p.Sim.Match.Score.Sets(0), replay.Sets(0));
            Assert.AreEqual(p.Sim.Match.Score.Sets(1), replay.Sets(1));
            Assert.AreEqual(points, Count(p, SimEventKind.Point));
        }

        [Test]
        public void AiMatch_TheNextServe_IsAlwaysByTheTeamThatWonThePoint()
        {
            Played p = Match1;
            int winner = -1, checkedServes = 0;
            for (int i = 0; i < p.Events.Count; i++)
            {
                SimEvent e = p.Events[i];
                if (e.Kind == SimEventKind.Point) winner = e.Team;
                else if (e.Kind == SimEventKind.SetEnd) winner = -1;       // a new set decides the first server again
                else if (e.Kind == SimEventKind.ServeHit)
                {
                    if (winner >= 0) { Assert.AreEqual(winner, e.Team); checkedServes++; }
                }
            }
            Assert.Greater(checkedServes, 50);
        }

        [Test]
        public void AiMatch_EveryNetHit_EndsTheRally_AsANetBallOrServeNet()
        {
            Played p = Match1;
            int nets = 0;
            for (int i = 0; i < p.Events.Count; i++)
            {
                if (p.Events[i].Kind != SimEventKind.NetHit) continue;
                nets++;
                int j = i + 1;
                while (j < p.Events.Count && p.Events[j].Kind != SimEventKind.Point) j++;
                RallyEndReason why = (RallyEndReason)p.Events[j].Detail;
                Assert.IsTrue(why == RallyEndReason.NetBall || why == RallyEndReason.ServeNet);
            }
            Assert.Greater(nets, 0);
        }

        [Test]
        public void AiMatch_HasBlocksDivesSetsAndSpikes_AndSensibleRallyLength()
        {
            Played p = Match1;
            int dives = 0, spikes = 0, sets = 0, receives = 0, contacts = 0;
            for (int i = 0; i < p.Events.Count; i++)
            {
                SimEvent e = p.Events[i];
                if (e.Kind == SimEventKind.Touch || e.Kind == SimEventKind.Block) contacts++;
                if (e.Kind != SimEventKind.Touch) continue;
                ContactAction a = (ContactAction)e.Detail;
                if (a == ContactAction.Dive) dives++;
                if (a == ContactAction.Spike) spikes++;
                if (a == ContactAction.Set) sets++;
                if (a == ContactAction.Receive) receives++;
            }
            Assert.Greater(Count(p, SimEventKind.Block), 10);
            Assert.Greater(dives, 5);
            Assert.Greater(spikes, 50);
            Assert.Greater(sets, 50);
            Assert.Greater(receives, 50);
            double perRally = contacts / (double)Count(p, SimEventKind.Point);
            Assert.Greater(perRally, 2.0);
            Assert.Less(perRally, 9.0);
        }

        [Test]
        public void AiMatch_Teams_SwitchEnds_BetweenSets()
        {
            SimConfig cfg = AiOnly(1);
            MatchSim sim = new MatchSim(cfg);
            int sideAtStart = sim.Body(1).Side;
            bool seenBreak = false;
            for (long n = 0; n < 120L * 3600 && !seenBreak; n++)
            {
                sim.Step(HumanInput.None);
                if (sim.Phase == SimPhase.SetBreak) seenBreak = true;
            }
            Assert.IsTrue(seenBreak);
            Assert.AreEqual(-sideAtStart, sim.Body(1).Side);
            Assert.AreEqual(2, sim.Match.Score.CurrentSet);
            Assert.AreEqual(0, sim.Match.Score.Points(0));
        }

        // ---------------------------------------------------------------- determinism and replay
        [Test]
        public void SameSeed_SameMatch_DifferentSeed_DifferentMatch()
        {
            MatchSim a = new MatchSim(AiOnly(5)), b = new MatchSim(AiOnly(5)), c = new MatchSim(AiOnly(6));
            for (int n = 0; n < 120 * 400; n++) { a.Step(HumanInput.None); b.Step(HumanInput.None); c.Step(HumanInput.None); }
            Assert.AreEqual(a.StateHash(), b.StateHash());
            Assert.IsTrue(a.StateHash() != c.StateHash());
        }

        private static HumanInput RandomInput(DeterministicRng rng)
        {
            HumanInput h = new HumanInput();
            h.MoveX = rng.Range(-1, 1); h.MoveZ = rng.Range(-1, 1);
            h.Jump = rng.NextDouble() < 0.01; h.Dive = rng.NextDouble() < 0.005; h.Contact = rng.NextDouble() < 0.05;
            h.AimX = rng.Range(-9, 9); h.AimZ = rng.Range(-4.5, 4.5);
            return h;
        }

        [Test]
        public void HumanMatch_ReplaysExactly_FromSeedAndInputLog()
        {
            SimConfig cfg = new SimConfig();
            cfg.Seed = 11;
            MatchSim live = new MatchSim(cfg);
            DeterministicRng inputs = new DeterministicRng(99);
            for (int n = 0; n < 120 * 300; n++) live.Step(RandomInput(inputs));

            MatchSim replay = new MatchSim(cfg);
            IList<HumanInput> log = live.InputLog;
            for (int n = 0; n < log.Count; n++) replay.Step(log[n]);
            Assert.AreEqual(live.StateHash(), replay.StateHash());
            Assert.AreEqual(live.Tick, replay.Tick);
            Assert.AreEqual(0, live.RejectedContacts);
        }

        [Test]
        public void DifferentHumanInput_ChangesTheMatch()
        {
            SimConfig cfg = new SimConfig(); cfg.Seed = 11;
            MatchSim a = new MatchSim(cfg), b = new MatchSim(cfg);
            DeterministicRng r1 = new DeterministicRng(1), r2 = new DeterministicRng(2);
            for (int n = 0; n < 120 * 20; n++) { a.Step(RandomInput(r1)); b.Step(RandomInput(r2)); }
            Assert.IsTrue(a.StateHash() != b.StateHash());
        }

        // ---------------------------------------------------------------- the human's serve and the rules around it
        private static SimConfig HumanServes()
        {
            SimConfig c = new SimConfig();
            c.Seed = 3;
            c.HumanPlayer = 1;       // starts in position 1: the server of team 0
            c.FirstServer = 0;
            return c;
        }

        private static void Run(MatchSim sim, HumanInput i, int ticks, List<SimEvent> into = null)
        {
            for (int n = 0; n < ticks; n++) { sim.Step(i); if (into != null) into.AddRange(sim.DrainEvents()); }
        }

        [Test]
        public void HumanServer_WaitsForTheButton_AndServesFromBehindTheLine()
        {
            MatchSim sim = new MatchSim(HumanServes());
            List<SimEvent> ev = new List<SimEvent>();
            // walk to the serving spot behind the end line
            HumanInput walk = new HumanInput(); walk.MoveX = -1;
            Run(sim, walk, 120 * 2, ev);
            Run(sim, HumanInput.None, 120 * 2, ev);
            Assert.AreEqual(SimPhase.Ready, sim.Phase);
            Assert.AreEqual(0, ev.FindAll(e => e.Kind == SimEventKind.ServeHit).Count);
            HumanInput press = new HumanInput(); press.Contact = true; press.AimX = 5.0; press.AimZ = 0.0;
            sim.Step(press);
            ev.AddRange(sim.DrainEvents());
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.ServeHit && e.Player == 1).Count);
            Assert.AreEqual(SimPhase.Live, sim.Phase);
            Assert.AreEqual(RallyState.Serve, sim.Match.Rally.State);
            Assert.Greater(sim.Ball.Velocity.X, 5.0);
        }

        [Test]
        public void HumanServe_TooEarly_IsIgnored()
        {
            MatchSim sim = new MatchSim(HumanServes());
            HumanInput press = new HumanInput(); press.Contact = true; press.AimX = 5.0;
            Run(sim, press, 60);   // half a second in
            Assert.AreEqual(SimPhase.Ready, sim.Phase);
        }

        [Test]
        public void HumanServe_FromInsideTheCourt_IsAFootFault_PointToTheOtherTeam()
        {
            MatchSim sim = new MatchSim(HumanServes());
            List<SimEvent> ev = new List<SimEvent>();
            HumanInput walk = new HumanInput(); walk.MoveX = 1;   // towards the net: into the court
            Run(sim, walk, 120 * 2, ev);
            HumanInput press = new HumanInput(); press.Contact = true; press.AimX = 5.0;
            sim.Step(press);
            ev.AddRange(sim.DrainEvents());
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.Fault && e.Detail == (int)FaultKind.FootFault).Count);
            Assert.AreEqual(1, sim.Match.Score.Points(1));
            Assert.AreEqual(SimPhase.PointPause, sim.Phase);
        }

        [Test]
        public void HumanWhoNeverServes_IsServedFor_AfterTheTimeLimit()
        {
            SimConfig cfg = HumanServes();
            MatchSim sim = new MatchSim(cfg);
            List<SimEvent> ev = new List<SimEvent>();
            Run(sim, HumanInput.None, (int)(120 * (cfg.ReadySeconds + cfg.ServeTimeLimit)) - 5, ev);
            Assert.AreEqual(0, ev.FindAll(e => e.Kind == SimEventKind.ServeTimeout).Count);
            Run(sim, HumanInput.None, 20, ev);
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.ServeTimeout).Count);
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.ServeHit).Count);
        }

        [Test]
        public void HumanOnTheReceivingTeam_StandingOutOfOrder_CausesAnOverlapFault_WhenStrict()
        {
            SimConfig cfg = new SimConfig();
            cfg.Seed = 3; cfg.HumanPlayer = 4; cfg.FirstServer = 1;   // player 4 is left front; team 1 serves
            cfg.HumanOverlapFaults = true;
            MatchSim sim = new MatchSim(cfg);
            List<SimEvent> ev = new List<SimEvent>();
            HumanInput walk = new HumanInput(); walk.MoveZ = -1;       // the wrong way across the court
            for (int n = 0; n < 120 * 12 && ev.FindAll(e => e.Kind == SimEventKind.Fault).Count == 0; n++) { sim.Step(walk); ev.AddRange(sim.DrainEvents()); }
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.Fault && e.Detail == (int)FaultKind.Overlap).Count);
            Assert.AreEqual(0, ev.FindAll(e => e.Kind == SimEventKind.ServeHit).Count);
            Assert.AreEqual(1, sim.Match.Score.Points(1));
        }

        [Test]
        public void HumanStandingOutOfOrder_IsNotCalledForOverlap_ByDefault_SoTheRallyIsPlayed()
        {
            SimConfig cfg = new SimConfig();
            cfg.Seed = 3; cfg.HumanPlayer = 4; cfg.FirstServer = 1;
            MatchSim sim = new MatchSim(cfg);
            List<SimEvent> ev = new List<SimEvent>();
            HumanInput walk = new HumanInput(); walk.MoveZ = -1;
            for (int n = 0; n < 120 * 12 && ev.FindAll(e => e.Kind == SimEventKind.ServeHit).Count == 0; n++) { sim.Step(walk); ev.AddRange(sim.DrainEvents()); }
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.ServeHit).Count);
            Assert.AreEqual(0, ev.FindAll(e => e.Kind == SimEventKind.Fault).Count);
        }

        [Test]
        public void HumanBlockingTheServe_IsAFault()
        {
            // the human (team 0, front row) jumps at the net as team 1 serves: any block of a serve is a fault
            SimConfig cfg = new SimConfig();
            cfg.Seed = 4; cfg.HumanPlayer = 3; cfg.FirstServer = 1;
            MatchSim sim = new MatchSim(cfg);
            List<SimEvent> ev = new List<SimEvent>();
            bool faulted = false;
            for (int n = 0; n < 120 * 40 && !faulted; n++)
            {
                HumanInput h = new HumanInput();
                h.MoveX = 1; h.Jump = (n % 20) == 0;
                sim.Step(h);
                ev.AddRange(sim.DrainEvents());
                faulted = ev.FindAll(e => e.Kind == SimEventKind.Fault && e.Detail == (int)FaultKind.BlockedServe).Count > 0;
                if (sim.Phase == SimPhase.Ready && sim.Match.Score.Points(0) + sim.Match.Score.Points(1) > 3) break;
            }
            // the jumping human may or may not meet a serve in this window; if a block happened it must have been a fault
            int blocks = ev.FindAll(e => e.Kind == SimEventKind.Block).Count;
            if (blocks > 0) Assert.IsTrue(faulted);
        }

        // ---------------------------------------------------------------- ball and net, with the ball put where the test wants it
        private static MatchSim LiveAfterAiServe(int seed, out List<SimEvent> ev)
        {
            SimConfig cfg = AiOnly((ulong)seed);
            MatchSim sim = new MatchSim(cfg);
            ev = new List<SimEvent>();
            for (int n = 0; n < 120 * 30 && sim.Phase != SimPhase.Live; n++) { sim.Step(HumanInput.None); ev.AddRange(sim.DrainEvents()); }
            Assert.AreEqual(SimPhase.Live, sim.Phase);
            return sim;
        }

        private static void RunUntilBallStops(MatchSim sim, List<SimEvent> ev, int maxTicks = 240)
        {
            for (int n = 0; n < maxTicks; n++) { sim.Step(HumanInput.None); ev.AddRange(sim.DrainEvents()); }
        }

        private static int Of(List<SimEvent> ev, SimEventKind k) { return ev.FindAll(e => e.Kind == k).Count; }

        [Test]
        public void Ball_BelowTheTape_HitsTheNet_AndDropsOnItsOwnSide()
        {
            List<SimEvent> ev;
            MatchSim sim = LiveAfterAiServe(1, out ev);
            ev.Clear();
            sim.ForceBall(new Vec3d(-1.0, 2.3, 0.0), new Vec3d(10.0, 0.0, 0.0));
            RunUntilBallStops(sim, ev);
            Assert.AreEqual(1, Of(ev, SimEventKind.NetHit));
            Assert.AreEqual(-0.105, sim.Ball.Position.X, 1e-6);
        }

        [Test]
        public void Ball_JustAboveTheTape_PassesOver_ButAHairLowerHitsIt()
        {
            List<SimEvent> ev;
            MatchSim sim = LiveAfterAiServe(1, out ev);
            ev.Clear();
            sim.ForceBall(new Vec3d(-1.0, 2.8, 0.0), new Vec3d(10.0, 0.0, 0.0));   // bottom of the ball is above the tape
            RunUntilBallStops(sim, ev, 60);
            Assert.AreEqual(0, Of(ev, SimEventKind.NetHit));
            Assert.Greater(sim.Ball.Position.X, 0.0);

            sim = LiveAfterAiServe(1, out ev);
            ev.Clear();
            sim.ForceBall(new Vec3d(-1.0, 2.5, 0.0), new Vec3d(10.0, 0.0, 0.0));   // the centre is above the tape but the bottom is not
            RunUntilBallStops(sim, ev, 60);
            Assert.AreEqual(1, Of(ev, SimEventKind.NetHit));
        }

        [Test]
        public void Ball_PastThePost_MissesTheNet()
        {
            List<SimEvent> ev;
            MatchSim sim = LiveAfterAiServe(1, out ev);
            ev.Clear();
            sim.ForceBall(new Vec3d(-1.0, 2.0, 5.3), new Vec3d(10.0, 0.0, 0.0));
            RunUntilBallStops(sim, ev, 60);
            Assert.AreEqual(0, Of(ev, SimEventKind.NetHit));
            Assert.Greater(sim.Ball.Position.X, 0.0);
        }

        [Test]
        public void ServeBlockedAtTheNet_IsAFaultForTheBlockers()
        {
            List<SimEvent> ev;
            MatchSim sim = LiveAfterAiServe(1, out ev);
            int receiverTeam = 1 - sim.ServingTeam;
            int blocker = -1;
            for (int i = 0; i < sim.PlayerIds.Count; i++) if (sim.TeamOf(sim.PlayerIds[i]) == receiverTeam && blocker < 0) blocker = sim.PlayerIds[i];
            int side = sim.Match.SideOfTeam(receiverTeam);
            sim.Body(blocker).Reset(new Vec3d(side * 0.4, 0, 0));
            ev.Clear();
            sim.ForceBall(new Vec3d(-side * 1.0, 2.4, 0.0), new Vec3d(side * 10.0, 0.0, 0.0));
            RunUntilBallStops(sim, ev, 30);
            Assert.AreEqual(1, Of(ev, SimEventKind.Block));
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.Fault && e.Detail == (int)FaultKind.BlockedServe).Count);
        }

        [Test]
        public void PlayerFarFromTheNet_CannotBlock()
        {
            List<SimEvent> ev;
            MatchSim sim = LiveAfterAiServe(1, out ev);
            int receiverTeam = 1 - sim.ServingTeam;
            int side = sim.Match.SideOfTeam(receiverTeam);
            for (int i = 0; i < sim.PlayerIds.Count; i++)
                if (sim.TeamOf(sim.PlayerIds[i]) == receiverTeam) sim.Body(sim.PlayerIds[i]).Reset(new Vec3d(side * 2.0, 0, 0));
            ev.Clear();
            sim.ForceBall(new Vec3d(-side * 1.0, 2.4, 0.0), new Vec3d(side * 10.0, 0.0, 0.0));
            RunUntilBallStops(sim, ev, 30);
            Assert.AreEqual(0, Of(ev, SimEventKind.Block));
        }

        // ---------------------------------------------------------------- the human's contacts are held to the rules, and locked out briefly
        private static MatchSim HumanReceiving(out List<SimEvent> ev)
        {
            SimConfig cfg = new SimConfig();
            cfg.Seed = 2; cfg.HumanPlayer = 4; cfg.FirstServer = 1;
            MatchSim sim = new MatchSim(cfg);
            ev = new List<SimEvent>();
            for (int n = 0; n < 120 * 30 && sim.Phase != SimPhase.Live; n++) { sim.Step(HumanInput.None); ev.AddRange(sim.DrainEvents()); }
            Assert.AreEqual(SimPhase.Live, sim.Phase);
            for (int n = 0; n < 60; n++) { sim.Step(HumanInput.None); ev.AddRange(sim.DrainEvents()); }   // let the serve's contact lockout pass
            Assert.AreEqual(SimPhase.Live, sim.Phase);
            return sim;
        }

        [Test]
        public void HumanContact_ThenAnotherTooSoon_IsIgnored_ButLaterOnIsADoubleContact()
        {
            List<SimEvent> ev;
            MatchSim sim = HumanReceiving(out ev);
            PlayerBody h = sim.Body(4);
            int sd = sim.HumanSide;
            h.Reset(new Vec3d(sd * 5.0, 0, 0));
            ev.Clear();
            HumanInput press = new HumanInput(); press.Contact = true; press.AimX = sd * 2.0; press.AimZ = 0.0;
            sim.ForceBall(new Vec3d(sd * 5.0, 1.0, 0.0), new Vec3d(0.0, 0.0, 0.0));
            sim.Step(press);
            ev.AddRange(sim.DrainEvents());
            Assert.AreEqual(1, Of(ev, SimEventKind.Touch));
            sim.Step(press);                                   // the next tick: still within the lockout
            ev.AddRange(sim.DrainEvents());
            Assert.AreEqual(1, Of(ev, SimEventKind.Touch));
            Assert.AreEqual(0, Of(ev, SimEventKind.Fault));
            // after the lockout the same player touching the ball again is a double contact
            for (int n = 0; n < 60; n++) { sim.Step(HumanInput.None); ev.AddRange(sim.DrainEvents()); }
            sim.ForceBall(new Vec3d(h.Position.X, 1.0, h.Position.Z), new Vec3d(0.0, 0.0, 0.0));
            sim.Step(press);
            ev.AddRange(sim.DrainEvents());
            Assert.AreEqual(1, ev.FindAll(e => e.Kind == SimEventKind.Fault && e.Detail == (int)FaultKind.DoubleContact).Count);
        }

        // ---------------------------------------------------------------- the human's contact choice
        private static PlayerBody Standing(int side, double x) { return new PlayerBody(side, new Vec3d(x, 0, 0)); }

        [Test]
        public void AutoAction_ChoosesByHeightAndTouchNumber()
        {
            PlayerBody b = Standing(-1, -5.0);
            Assert.AreEqual(ContactAction.Receive, MatchSim.AutoAction(b, new Vec3d(-5, 1.0, 0), 1));
            Assert.AreEqual(ContactAction.Receive, MatchSim.AutoAction(b, new Vec3d(-5, 1.5, 0), 1));
            Assert.AreEqual(ContactAction.Set, MatchSim.AutoAction(b, new Vec3d(-5, 1.5, 0), 2));
            Assert.AreEqual(ContactAction.Set, MatchSim.AutoAction(b, new Vec3d(-5, 2.0, 0), 1));
            Assert.IsFalse(MatchSim.AutoAction(b, new Vec3d(-5, 2.6, 0), 2).HasValue);
            Assert.IsFalse(MatchSim.AutoAction(b, new Vec3d(-5, 0.2, 0), 1).HasValue);
            Assert.IsFalse(MatchSim.AutoAction(b, new Vec3d(-3, 1.0, 0), 1).HasValue);
        }

        [Test]
        public void AutoAction_SpikeWhenAirborne_DiveWhenDiving()
        {
            PlayerBody a = Standing(-1, -2.0);
            a.Step(new BodyInput(0, 0, true));
            for (int i = 1; i < 45; i++) a.Step(BodyInput.None);
            Assert.AreEqual(ContactAction.Spike, MatchSim.AutoAction(a, new Vec3d(a.Position.X, 3.0, a.Position.Z), 3));
            PlayerBody d = Standing(-1, -5.0);
            d.Step(new BodyInput(0, 1, false, true));
            Assert.AreEqual(ContactAction.Dive, MatchSim.AutoAction(d, new Vec3d(d.Position.X, 0.3, d.Position.Z), 1));
        }

        // ---------------------------------------------------------------- set-up
        [Test]
        public void BadConfigs_Throw()
        {
            Assert.Throws<System.ArgumentNullException>(() => new MatchSim(null));
            SimConfig c = new SimConfig(); c.HumanPlayer = 11;                       // human must be on team 0
            Assert.Throws<System.ArgumentException>(() => new MatchSim(c));
            c = new SimConfig(); c.Team0 = new[] { 1, 2, 3 };
            Assert.Throws<System.ArgumentException>(() => new MatchSim(c));
            c = new SimConfig(); c.Team1 = new[] { 1, 12, 13, 14, 15, 16 };          // a player on both teams
            Assert.Throws<System.ArgumentException>(() => new MatchSim(c));
        }

        [Test]
        public void StartsInReady_WithTheBallInTheServersHands_AndEveryoneOnTheirOwnSide()
        {
            MatchSim sim = new MatchSim(AiOnly(1));
            Assert.AreEqual(SimPhase.Ready, sim.Phase);
            Assert.AreEqual(12, sim.PlayerIds.Count);
            for (int i = 0; i < sim.PlayerIds.Count; i++)
            {
                int id = sim.PlayerIds[i];
                int team = sim.TeamOf(id);
                Assert.AreEqual(sim.Match.SideOfTeam(team), sim.Body(id).Side);
            }
            PlayerBody s = sim.Body(sim.Match.ServerId);
            Assert.AreEqual(s.Position.X, sim.Ball.Position.X, 1e-9);
            Assert.AreEqual(2.3, sim.Ball.Position.Y, 1e-9);
        }
    }
}