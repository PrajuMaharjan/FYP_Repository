using System;
using System.Collections.Generic;
using BenchToBanner.AI;
using BenchToBanner.Match;
using BenchToBanner.Physics;

namespace BenchToBanner.Sim
{
    /// <summary>
    /// The whole match, one fixed step at a time: the ball, twelve players, the rally state machine, scoring and rotation, with one
    /// human-controlled player and the AI for the other eleven. No engine types: Unity only feeds it a <see cref="HumanInput"/> per tick
    /// and draws what it reports. Everything is deterministic: the same <see cref="SimConfig"/> and the same input log give a bit-identical match.
    ///
    /// Order inside one tick: bodies move, contacts happen (human first, then AI by player id; at most one contact per tick), then the ball
    /// moves and the block, net and floor are checked against its step. Every event that matters goes through <see cref="GameMatch"/>, which
    /// scores the point when a rally ends.
    /// </summary>
    public sealed partial class MatchSim
    {
        public readonly SimConfig Config;
        public readonly GameMatch Match;

        private readonly CourtSpec _court;
        private readonly BallPhysicsConfig _ballCfg;
        private readonly double _dt;
        private readonly DeterministicRng _rng;
        private readonly int[][] _ids = new int[2][];
        private readonly Dictionary<int, PlayerBody> _bodies = new Dictionary<int, PlayerBody>();
        private readonly Dictionary<int, int> _teamOf = new Dictionary<int, int>();
        private readonly List<int> _allIds = new List<int>();
        private readonly List<HumanInput> _inputLog = new List<HumanInput>();
        private readonly List<SimEvent> _events = new List<SimEvent>();

        private BallState _ball;
        private bool _ballDead;        // the point is over: the ball just finishes falling
        private long _lockoutUntil;
        private long _phaseTick;       // ticks since the phase began
        private double _serveJitter;   // extra seconds an AI server waits

        public SimPhase Phase { get; private set; }
        public long Tick { get; private set; }
        public int HumanPlayer { get { return Config.HumanPlayer; } }
        /// <summary>Contacts the rally machine refused (should stay 0: the sim only contacts a ball that is on the player's side).</summary>
        public int RejectedContacts { get; private set; }
        public double Time { get { return Tick * _dt; } }

        public MatchSim(SimConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            Config = config;
            _court = config.Court;
            _ballCfg = config.Ball;
            _dt = _ballCfg.TimeStep;
            _rng = new DeterministicRng(config.Seed);
            _ids[0] = (int[])config.Team0.Clone();
            _ids[1] = (int[])config.Team1.Clone();
            if (_ids[0].Length != 6 || _ids[1].Length != 6) throw new ArgumentException("each team needs six players");
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < 6; i++)
                {
                    _teamOf[_ids[t][i]] = t;
                    _allIds.Add(_ids[t][i]);
                }
            _allIds.Sort();
            if (config.HumanPlayer >= 0 && !(_teamOf.ContainsKey(config.HumanPlayer) && _teamOf[config.HumanPlayer] == 0))
                throw new ArgumentException("the human player must be on team 0", "config");

            Match = new GameMatch(_ids[0], _ids[1], config.FirstServer, config.BestOf);
            InitAi();
            PlaceAll();
            BeginReady();
        }

        // ------------------------------------------------------------------ what the outside can read

        public PlayerBody Body(int id) { return _bodies[id]; }
        public IList<int> PlayerIds { get { return _allIds; } }
        public int TeamOf(int id) { return _teamOf[id]; }
        public BallState Ball { get { return _ball; } }
        public int ServingTeam { get { return Match.ServingTeam; } }
        public int HumanSide { get { return Config.HumanPlayer < 0 ? 0 : _bodies[Config.HumanPlayer].Side; } }
        public bool BallDead { get { return _ballDead; } }
        /// <summary>It is the serve phase and the human is the server.</summary>
        public bool HumanIsServing { get { return Config.HumanPlayer >= 0 && Phase == SimPhase.Ready && Match.ServerId == Config.HumanPlayer; } }
        /// <summary>The number (1 to 3) of the human team's next touch; 1 if the other team has the ball.</summary>
        public int HumanNextTouch { get { return Config.HumanPlayer < 0 ? 1 : NextTouchNumber(HumanSide); } }
        /// <summary>The ball is on the human's side of the net.</summary>
        public bool HumanBallOnOwnSide { get { return Config.HumanPlayer >= 0 && HumanSide * _ball.Position.X > 0.0; } }
        public IList<HumanInput> InputLog { get { return _inputLog; } }

        /// <summary>Put the ball somewhere with a velocity (for tests and debug tools; the match carries on from there as usual).</summary>
        public void ForceBall(Vec3d position, Vec3d velocity)
        {
            _ball = new BallState(position, velocity, Time);
            OnBallChanged();
        }

        /// <summary>Events since the last call (and forgets them).</summary>
        public List<SimEvent> DrainEvents()
        {
            List<SimEvent> copy = new List<SimEvent>(_events);
            _events.Clear();
            return copy;
        }

        public ulong StateHash()
        {
            ulong h = 14695981039346656037UL;
            h = Mix(h, Tick);
            h = Mix(h, (long)Phase);
            h = Mix(h, BitConverter.DoubleToInt64Bits(_ball.Position.X));
            h = Mix(h, BitConverter.DoubleToInt64Bits(_ball.Position.Y));
            h = Mix(h, BitConverter.DoubleToInt64Bits(_ball.Position.Z));
            h = Mix(h, BitConverter.DoubleToInt64Bits(_ball.Velocity.X));
            h = Mix(h, BitConverter.DoubleToInt64Bits(_ball.Velocity.Y));
            h = Mix(h, BitConverter.DoubleToInt64Bits(_ball.Velocity.Z));
            for (int i = 0; i < _allIds.Count; i++) h = Mix(h, (long)_bodies[_allIds[i]].StateHash());
            h = Mix(h, Match.Score.Points(0)); h = Mix(h, Match.Score.Points(1));
            h = Mix(h, Match.Score.Sets(0)); h = Mix(h, Match.Score.Sets(1));
            h = Mix(h, (long)Match.Rally.Fingerprint);
            return h;
        }

        private static ulong Mix(ulong h, long v)
        {
            unchecked
            {
                ulong u = (ulong)v;
                for (int b = 0; b < 8; b++) { h ^= (u >> (8 * b)) & 0xFFUL; h *= 1099511628211UL; }
                return h;
            }
        }

        // ------------------------------------------------------------------ setup

        private Vec3d SpotFor(int team, int id)
        {
            int side = Match.SideOfTeam(team);
            int pos = Match.Teams[team].PositionOf(id);
            bool receiving = team != Match.ServingTeam;
            if (!receiving && id == Match.ServerId) return Formation.ServerSpot(side);
            return Formation.Spot(side, pos, receiving ? FormationPhase.ServeReceive : FormationPhase.Defence);
        }

        private void PlaceAll()
        {
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < 6; i++)
                {
                    int id = _ids[t][i];
                    _bodies[id] = new PlayerBody(Match.SideOfTeam(t), SpotFor(t, id), Config.Body, _dt);
                }
            ResetAiPlans();
        }

        private void BeginReady()
        {
            Phase = SimPhase.Ready;
            _phaseTick = 0;
            _ballDead = false;
            _serveJitter = _rng.Range(0.0, 1.0);
            HoldBallAtServer();
            ResetAiPlans();
        }

        private void HoldBallAtServer()
        {
            PlayerBody s = _bodies[Match.ServerId];
            _ball = new BallState(new Vec3d(s.Position.X, Config.Contact.FloatServeContactY, s.Position.Z), Vec3d.Zero, Time);
        }

        // ------------------------------------------------------------------ the tick

        public void Step(HumanInput input)
        {
            _inputLog.Add(input);
            Tick++;
            _phaseTick++;
            switch (Phase)
            {
                case SimPhase.Ready: StepReady(input); break;
                case SimPhase.Live: StepLive(input); break;
                case SimPhase.PointPause: StepPause(input); break;
                case SimPhase.SetBreak: StepSetBreak(input); break;
                default: StepBodies(input, false); break;
            }
        }

        private void StepBodies(HumanInput input, bool live)
        {
            for (int i = 0; i < _allIds.Count; i++)
            {
                int id = _allIds[i];
                PlayerBody b = _bodies[id];
                if (id == Config.HumanPlayer)
                    b.Step(new BodyInput(input.MoveX, input.MoveZ, input.Jump, input.Dive));
                else
                    b.Step(AiInput(id, live));
            }
        }

        private void StepReady(HumanInput input)
        {
            StepBodies(input, false);
            HoldBallAtServer();

            double seconds = _phaseTick * _dt;
            int team = Match.ServingTeam;
            int server = Match.ServerId;
            if (server == Config.HumanPlayer)
            {
                if (seconds >= Config.ReadySeconds + Config.ServeTimeLimit)
                {
                    Emit(SimEventKind.ServeTimeout, team, server, 0);
                    _bodies[server].Reset(Formation.ServerSpot(Match.SideOfTeam(team)));
                    TryServe(server, ServeKind.Float, AiServeAim(team, server));
                }
                else if (input.Contact && seconds >= 1.0)
                {
                    PlayerBody b = _bodies[server];
                    TryServe(server, b.IsAirborne ? ServeKind.Jump : (input.SkyBall ? ServeKind.SkyBall : ServeKind.Float), ServeAim(input, b));
                }
            }
            else if (seconds >= Config.ReadySeconds + _serveJitter && (AllSettled() || seconds >= Config.ReadySeconds + 6.0))
            {
                TryServe(server, ServeKind.Float, AiServeAim(team, server));
            }
        }

        // every AI player is at their spot (the human is not waited for)
        private bool AllSettled()
        {
            for (int t = 0; t < 2; t++)
                for (int i = 0; i < 6; i++)
                {
                    int id = _ids[t][i];
                    if (id == Config.HumanPlayer) continue;
                    PlayerBody b = _bodies[id];
                    if (PlayerAgent.Distance2D(b.Position, SpotFor(t, id)) > 0.35 || b.HorizontalSpeed > 0.5) return false;
                }
            return true;
        }

        private void TryServe(int id, ServeKind kind, Vec3d aim)
        {
            int team = _teamOf[id];
            PlayerBody body = _bodies[id];
            ContactResult r = ContactResolver.Serve(body, kind, aim, _court, _ballCfg, Config.Contact);
            if (r.Failure == ContactFailure.NotPlayable) return;   // e.g. a jump serve pressed before the hands are high enough: nothing happens

            // overlap: both teams must stand legally the moment the ball is hit (the server is exempt)
            for (int k = 0; k < 2; k++)
            {
                int t = k == 0 ? team : 1 - team;
                int side = Match.SideOfTeam(t);
                // The human is judged at his rotation spot unless HumanOverlapFaults is on: he moves freely between rallies and a fault for
                // standing in the wrong place would hand the AI a free point every rally.
                int tt = t;
                bool judgeHuman = Config.HumanOverlapFaults;
                bool legal = Match.Teams[t].IsLegalAtService(
                    p => (p == Config.HumanPlayer && !judgeHuman) ? SpotFor(tt, p).X : _bodies[p].Position.X,
                    p => (p == Config.HumanPlayer && !judgeHuman) ? SpotFor(tt, p).Z : _bodies[p].Position.Z, side);
                if (!legal)
                {
                    Fire(RallyEvent.FaultCalled(FaultKind.Overlap, side));
                    return;
                }
            }

            if (r.Failure == ContactFailure.FootFault)
            {
                Fire(RallyEvent.FaultCalled(FaultKind.FootFault, Match.SideOfTeam(team), id));
                return;
            }
            if (!r.Success) return;

            if (!Fire(RallyEvent.ServeHit(Match.SideOfTeam(team), id, Time))) { RejectedContacts++; return; }
            _ball = new BallState(r.Contact, r.Solution.Velocity, Time);
            _lockoutUntil = Tick + LockoutTicks();
            Phase = SimPhase.Live;
            _phaseTick = 0;
            Emit(SimEventKind.ServeHit, team, id, (int)kind, r.Contact);
            OnBallChanged();
        }

        private long LockoutTicks() { return (long)Math.Ceiling(Config.ContactLockout / _dt); }

        private void StepLive(HumanInput input)
        {
            StepBodies(input, true);

            if (!_ballDead && Tick >= _lockoutUntil) ProcessContacts(input);

            BallState prev = _ball;
            BallState next = KinematicBall.Step(prev, _ballCfg);

            if (!_ballDead)
            {
                RallyState st = Match.Rally.State;
                if ((st == RallyState.Serve || st == RallyState.Attack || st == RallyState.Block) && CheckBlock(prev, next)) return;
                if (CheckNet(prev, ref next)) { _ball = next; return; }
            }
            if (next.Position.Y <= _ballCfg.Radius)
            {
                double s = (prev.Position.Y - _ballCfg.Radius) / Math.Max(1e-12, prev.Position.Y - next.Position.Y);
                if (s < 0.0) s = 0.0; if (s > 1.0) s = 1.0;
                Vec3d at = new Vec3d(prev.Position.X + (next.Position.X - prev.Position.X) * s, _ballCfg.Radius,
                                     prev.Position.Z + (next.Position.Z - prev.Position.Z) * s);
                _ball = new BallState(at, Vec3d.Zero, Time);
                if (!_ballDead)
                {
                    Emit(SimEventKind.Landed, -1, -1, 0, at);
                    Fire(RallyEvent.Landed(_court.SideOf(at), _court.IsBallIn(at), Time));
                }
                return;
            }
            _ball = next;
        }

        // The ball's surface reaches the net plane below the tape: it stops dead against the net and drops (same behaviour as NetCollision).
        private bool CheckNet(BallState prev, ref BallState next)
        {
            double r = _ballCfg.Radius;
            int sgn = prev.Position.X < 0.0 ? -1 : 1;
            double a = sgn * prev.Position.X, b = sgn * next.Position.X;
            if (!(a >= r && b < r)) return false;
            double s = (a - r) / (a - b);
            double y = prev.Position.Y + (next.Position.Y - prev.Position.Y) * s;
            double z = prev.Position.Z + (next.Position.Z - prev.Position.Z) * s;
            if (y - r >= _court.NetHeight) return false;
            if (Math.Abs(z) > _court.HalfWidth + NetCollision.NetOverhang) return false;
            Vec3d at = new Vec3d(sgn * r, y, z);
            next = new BallState(at, Vec3d.Zero, Time);
            Emit(SimEventKind.NetHit, -1, -1, 0, at);
            Fire(RallyEvent.NetHit(Time));
            OnBallChanged();
            return true;
        }

        private bool CheckBlock(BallState prev, BallState next)
        {
            int attackerSide = prev.Position.X < 0.0 ? -1 : 1;
            if (attackerSide * next.Velocity.X >= 0.0) return false;   // not heading for the net
            int defenders = -attackerSide;
            List<Blocker> list = null;
            for (int i = 0; i < _allIds.Count; i++)
            {
                int id = _allIds[i];
                PlayerBody b = _bodies[id];
                if (b.Side != defenders || b.IsDown) continue;
                if (Math.Abs(b.Position.X) > Config.BlockMaxNetDistance) continue;
                if (list == null) list = new List<Blocker>();
                list.Add(new Blocker(id, b.Position.Z, b.HandHeight, 0.0, double.MaxValue, Match.IsBackRow(_teamOf[id], id)));
            }
            if (list == null) return false;
            BlockResult r = BlockPlanner.CheckStep(prev, next, Time, attackerSide, list, _ballCfg, Config.Block);
            if (!r.Blocked) return false;
            if (!Fire(RallyEvent.Block(defenders, r.BlockerId, r.BackRow, Time))) { RejectedContacts++; return false; }
            _ball = new BallState(r.ContactPosition, r.OutgoingVelocity, Time);
            _lockoutUntil = Tick + LockoutTicks();
            Emit(SimEventKind.Block, _teamOf[r.BlockerId], r.BlockerId, 0, r.ContactPosition);
            OnBallChanged();
            return true;
        }

        // ------------------------------------------------------------------ contacts

        // the touch number the next contact by this side would be
        private int NextTouchNumber(int side)
        {
            RallyStateMachine m = Match.Rally;
            return m.PossessionSide == side ? m.TouchCount + 1 : 1;
        }

        public static ContactAction? AutoAction(PlayerBody b, Vec3d ball, int touchNumber)
        {
            if (b.CanPlay(ContactAction.Dive, ball)) return ContactAction.Dive;
            if (b.CanPlay(ContactAction.Spike, ball)) return ContactAction.Spike;
            if (touchNumber >= 2 && b.CanPlay(ContactAction.Set, ball)) return ContactAction.Set;
            if (b.CanPlay(ContactAction.Receive, ball)) return ContactAction.Receive;
            if (b.CanPlay(ContactAction.Set, ball)) return ContactAction.Set;
            return null;
        }

        // The ball is live and on the player's side. The AI also never commits a double contact or a fourth touch; a human may (it is a fault).
        private bool MayContact(int id)
        {
            RallyStateMachine m = Match.Rally;
            if (!m.IsLive) return false;
            PlayerBody b = _bodies[id];
            if (b.Side * _ball.Position.X <= 0.0) return false;
            if (id == Config.HumanPlayer) return true;
            if (m.PossessionSide == b.Side && (m.TouchCount >= RallyStateMachine.MaxTouchesPerSide || m.LastToucher == id)) return false;
            return true;
        }

        private void ProcessContacts(HumanInput input)
        {
            if (Config.HumanPlayer >= 0 && input.Contact && MayContact(Config.HumanPlayer))
            {
                PlayerBody b = _bodies[Config.HumanPlayer];
                ContactAction? a = AutoAction(b, _ball.Position, NextTouchNumber(b.Side));
                if (a.HasValue && DoContact(Config.HumanPlayer, a.Value, HumanAimFor(input, a.Value, b))) return;
            }
            for (int i = 0; i < _allIds.Count; i++)
            {
                int id = _allIds[i];
                if (id == Config.HumanPlayer || !MayContact(id)) continue;
                ContactAction action; Vec3d aim;
                if (AiWantsContact(id, out action, out aim) && DoContact(id, action, aim)) return;
            }
        }

        private bool DoContact(int id, ContactAction action, Vec3d aim)
        {
            PlayerBody b = _bodies[id];
            int team = _teamOf[id];
            ContactResult r = ContactResolver.Touch(b, action, _ball.Position, aim, _court, _ballCfg, Config.Contact);
            if (!r.Success) return false;
            bool back = Match.IsBackRow(team, id);
            RallyEvent e = RallyEvent.Touch(b.Side, id, r.SendsOver, r.IsAttackHit, back, r.TakeoffInFrontOfAttackLine, Time);
            if (!Fire(e)) { RejectedContacts++; Emit(SimEventKind.Rejected, team, id, (int)action); return false; }
            _ball = new BallState(_ball.Position, r.Solution.Velocity, Time);
            _lockoutUntil = Tick + LockoutTicks();
            Emit(SimEventKind.Touch, team, id, (int)action, _ball.Position);
            OnBallChanged();
            return true;
        }

        // ------------------------------------------------------------------ rally end, pauses and sets

        private bool Fire(RallyEvent e)
        {
            bool ok = Match.Fire(e);
            if (ok && Match.Rally.State == RallyState.PointOver && (Phase == SimPhase.Live || Phase == SimPhase.Ready)) OnPointOver();
            return ok;
        }

        private void OnPointOver()
        {
            RallyResult res = Match.Rally.LastResult;
            int winner = Match.LastPointWinner;   // not TeamOnSide: the teams may have changed ends when the point was scored
            if (res.Reason == RallyEndReason.Fault) Emit(SimEventKind.Fault, 1 - winner, res.Player, (int)res.Fault);
            Emit(SimEventKind.Point, winner, res.Player, (int)res.Reason);
            if (Match.SetJustEnded) Emit(SimEventKind.SetEnd, winner, -1, Match.Score.Sets(winner));
            if (Match.IsOver) Emit(SimEventKind.MatchEnd, Match.Winner, -1, 0);
            _ballDead = true;
            Phase = SimPhase.PointPause;
            _phaseTick = 0;
            ResetAiPlans();
        }

        private void StepPause(HumanInput input)
        {
            StepBodies(input, false);
            StepDeadBall();
            if (_phaseTick * _dt < Config.PointPauseSeconds) return;
            if (Match.IsOver)
            {
                Match.Advance();
                Phase = SimPhase.MatchOver;
                return;
            }
            if (Match.SetJustEnded)
            {
                PlaceAll();
                Phase = SimPhase.SetBreak;
                _phaseTick = 0;
                HoldBallAtServer();
                return;
            }
            if (Match.SidesJustSwitched) PlaceAll();   // the teams changed ends in the deciding set: everyone is on the other side now
            Match.Advance();
            BeginReady();
        }

        private void StepSetBreak(HumanInput input)
        {
            StepBodies(input, false);
            if (_phaseTick * _dt < Config.SetBreakSeconds) return;
            Match.Advance();
            BeginReady();
        }

        // after the point the ball keeps falling and then lies on the floor
        private void StepDeadBall()
        {
            if (_ball.Position.Y <= _ballCfg.Radius) return;
            BallState next = KinematicBall.Step(_ball, _ballCfg);
            if (next.Position.Y <= _ballCfg.Radius) next = new BallState(new Vec3d(next.Position.X, _ballCfg.Radius, next.Position.Z), Vec3d.Zero, Time);
            _ball = next;
        }

        private void Emit(SimEventKind kind, int team, int player, int detail)
        {
            Emit(kind, team, player, detail, _ball.Position);
        }

        private void Emit(SimEventKind kind, int team, int player, int detail, Vec3d at)
        {
            SimEvent e = new SimEvent();
            e.Tick = Tick; e.Kind = kind; e.Team = team; e.Player = player; e.Detail = detail; e.Position = at;
            _events.Add(e);
        }
    }
}