using System;
using System.Collections.Generic;
using BenchToBanner.AI;
using BenchToBanner.Match;
using BenchToBanner.Physics;

namespace BenchToBanner.Sim
{
    /// <summary>
    /// The placeholder AI for the eleven players the human does not control. Each time the ball's path changes (a serve, a touch, a block,
    /// the net) every team makes a fresh plan: who runs to the ball, who sets, who hits, who blocks and when they jump, and everybody else
    /// holds their formation spot. A player then just follows their plan with the same <see cref="BodyInput"/> a human gives. Nothing here
    /// is hidden from the rules: AI contacts go through the same ContactResolver and rally machine as the human's.
    /// </summary>
    public sealed partial class MatchSim
    {
        private enum Mode { Hold, Chase, Setter, Approach, Block }

        private sealed class Plan
        {
            public Mode Mode;
            public Vec3d Target;
            public long ActiveFrom;
            public long JumpAt = -1;
        }

        private readonly Dictionary<int, Plan> _plans = new Dictionary<int, Plan>();
        private TrajectoryResult _forecast;
        private bool _hasForecast;
        private readonly int[] _hitter = { -1, -1 };
        private readonly Vec3d[] _setAim = new Vec3d[2];
        private readonly long[] _attackTick = { -1, -1 };
        private readonly double[] _attackZ = new double[2];

        private static readonly InterceptSettings ReceiveBand = new InterceptSettings { MinContactY = 0.4, MaxContactY = 1.6, PreferredContactY = 1.0 };
        private static readonly InterceptSettings SetBand = new InterceptSettings { MinContactY = 1.5, MaxContactY = 2.3, PreferredContactY = 2.0 };

        private void InitAi()
        {
            for (int i = 0; i < _allIds.Count; i++) _plans[_allIds[i]] = new Plan();
        }

        private void ResetAiPlans()
        {
            for (int i = 0; i < _allIds.Count; i++)
            {
                Plan p = _plans[_allIds[i]];
                p.Mode = Mode.Hold; p.ActiveFrom = 0; p.JumpAt = -1; p.Target = Vec3d.Zero;
            }
            _hitter[0] = _hitter[1] = -1;
            _attackTick[0] = _attackTick[1] = -1;
            _hasForecast = false;
        }

        private long ReactionTicks()
        {
            return (long)Math.Ceiling(_rng.Range(Config.Ai.ReactionMin, Config.Ai.ReactionMax) / _dt);
        }

        private int SetterOf(int team) { return team == 0 ? Config.SetterTeam0 : Config.SetterTeam1; }

        private Vec3d HoldSpot(int team, int id)
        {
            return Formation.Spot(Match.SideOfTeam(team), Match.Teams[team].PositionOf(id), FormationPhase.Defence);
        }

        // ------------------------------------------------------------------ per tick

        private BodyInput AiInput(int id, bool live)
        {
            PlayerBody body = _bodies[id];
            int team = _teamOf[id];
            if (Phase == SimPhase.Ready) return AiSteer.Toward(body, SpotFor(team, id));
            if (Phase != SimPhase.Live || body.IsDown) return BodyInput.None;

            Plan plan = _plans[id];
            if (Tick < plan.ActiveFrom) return BodyInput.None;
            BodyInput input = AiSteer.Toward(body, plan.Target);

            if (plan.JumpAt >= 0 && Tick >= plan.JumpAt)
            {
                input.Jump = true;
                plan.JumpAt = -1;
            }

            if (plan.Mode == Mode.Chase && !body.IsAirborne && _ball.Position.Y <= 0.9 && _ball.Velocity.Y <= 0.5
                && body.Side * _ball.Position.X > 0.0)
            {
                double dx = _ball.Position.X - body.Position.X, dz = _ball.Position.Z - body.Position.Z;
                double d = Math.Sqrt(dx * dx + dz * dz);
                if (d > body.Settings.Reach * 0.9 && d <= Config.Ai.DiveTrigger && MayContact(id))
                    return new BodyInput(dx / d, dz / d, false, true);
            }
            return input;
        }

        private bool AiWantsContact(int id, out ContactAction action, out Vec3d aim)
        {
            action = ContactAction.Receive;
            aim = Vec3d.Zero;
            if (Phase != SimPhase.Live) return false;
            Plan plan = _plans[id];
            if (plan.Mode == Mode.Hold || plan.Mode == Mode.Block || Tick < plan.ActiveFrom) return false;

            PlayerBody body = _bodies[id];
            int team = _teamOf[id];
            int side = body.Side;
            int touchNo = NextTouchNumber(side);
            ContactAction? a = AutoAction(body, _ball.Position, touchNo);
            if (!a.HasValue) return false;
            action = a.Value;

            // a hitter waits for the ball to come up to the hands: no early "set" of a ball that is still high
            if (plan.Mode == Mode.Approach && touchNo >= 3 && action != ContactAction.Spike && action != ContactAction.Dive && _ball.Position.Y > 1.3)
                return false;

            AiSettings ai = Config.Ai;
            if (action == ContactAction.Spike || touchNo >= 3) aim = LegalAttackAim(body, action, side);
            else if (touchNo == 1) aim = Noisy(Formation.SetterSpot(side), ai.PassError);
            else aim = Noisy(_setAim[team], ai.SetError);
            return true;
        }

        // ------------------------------------------------------------------ the human's aim

        // A serve goes to the zone the human is holding (the middle of the court if no direction is held).
        private Vec3d ServeAim(HumanInput input, PlayerBody b)
        {
            if (!input.UseZone) return new Vec3d(input.AimX, 0.0, input.AimZ);
            return AimZones.Opponent(b.Side, input.ZoneX, input.ZoneY);
        }

        // Aim for one of the human's contacts. With a free-point aim it is just that point. With a zone:
        // an attack or a third touch goes to the zone on the other court; a first touch goes to the setter; a second touch goes to the hitter
        // on the held side (the AI's own choice of hitter if no direction is held).
        private Vec3d HumanAimFor(HumanInput input, ContactAction action, PlayerBody b)
        {
            if (!input.UseZone) return new Vec3d(input.AimX, 0.0, input.AimZ);
            int side = b.Side;
            int touchNo = NextTouchNumber(side);
            if (action == ContactAction.Spike || touchNo >= 3) return AimZones.Opponent(side, input.ZoneX, input.ZoneY);
            if (touchNo == 1) return Formation.SetterSpot(side);

            int team = _teamOf[Config.HumanPlayer];
            if (input.ZoneX != 0 || input.ZoneY != 0) ChooseHitterByHand(team, side, input.ZoneX);
            return _hitter[team] < 0 ? AimZones.SetTarget(side, input.ZoneX) : _setAim[team];
        }

        // The human asked for the left, middle or right hitter: that front-row player (if there is one who can take it) becomes the hitter.
        private void ChooseHitterByHand(int team, int side, int hand)
        {
            int position = AimZones.HitterPosition(hand);
            for (int i = 0; i < 6; i++)
            {
                int id = _ids[team][i];
                if (Match.Teams[team].PositionOf(id) != position) continue;
                if (id == Config.HumanPlayer || !Match.Teams[team].IsFrontRow(id)) return;   // (whoever touched first may legally hit the third ball)
                _hitter[team] = id;
                SetApproach(team, side, id);
                return;
            }
        }

        // Try a few random targets and keep the first the ball can reach legally over the net (a close hit needs a deep target).
        private Vec3d LegalAttackAim(PlayerBody body, ContactAction action, int side)
        {
            Vec3d aim = AttackTarget(side);
            for (int i = 0; i < 8; i++)
            {
                ContactResult r = ContactResolver.Touch(body, action, _ball.Position, aim, _court, _ballCfg, Config.Contact);
                if (r.Success && r.LegalCrossing) return aim;
                aim = AttackTarget(side);
            }
            return aim;
        }

        private Vec3d AttackTarget(int side)
        {
            double x = -side * _rng.Range(Config.Ai.AttackDepthMin, Config.Ai.AttackDepthMax);
            double z = _rng.Range(-Config.Ai.AttackWidth, Config.Ai.AttackWidth);
            return new Vec3d(x, 0.0, z);
        }

        private Vec3d Noisy(Vec3d p, double err)
        {
            double dx = _rng.Range(-err, err);
            double dz = _rng.Range(-err, err);
            return new Vec3d(p.X + dx, 0.0, p.Z + dz);
        }

        // A target the serve can reach legally from where the server stands (several tries), then the server's own error on top.
        private Vec3d AiServeAim(int team, int server)
        {
            int side = Match.SideOfTeam(team);
            PlayerBody body = _bodies[server];
            Vec3d aim = Vec3d.Zero;
            for (int i = 0; i < 6; i++)
            {
                aim = new Vec3d(-side * _rng.Range(3.0, 8.0), 0.0, _rng.Range(-3.8, 3.8));
                ContactResult r = ContactResolver.Serve(body, ServeKind.Float, aim, _court, _ballCfg, Config.Contact);
                if (r.Success && r.LegalCrossing) break;
            }
            return Noisy(aim, Config.Ai.ServeError);
        }

        // ------------------------------------------------------------------ planning

        private void OnBallChanged()
        {
            _attackTick[0] = _attackTick[1] = -1;
            _hasForecast = false;
            if (!_ballDead && _ball.Position.Y > _ballCfg.Radius)
            {
                bool hit;
                TrajectoryResult raw = TrajectorySimulator.Simulate(_ball.Position, _ball.Velocity, _ballCfg);
                _forecast = NetCollision.Apply(raw, _court, _ballCfg, out hit);
                _hasForecast = true;
            }
            if (Match.Rally.State == RallyState.PointOver) return;
            int offence = Match.Rally.LastContactSide != 0 ? Match.TeamOnSide(Match.Rally.LastContactSide) : Match.ServingTeam;
            PlanTeam(offence);
            PlanTeam(1 - offence);
        }

        private void HoldAll(int team)
        {
            for (int i = 0; i < 6; i++)
            {
                int id = _ids[team][i];
                Plan p = _plans[id];
                p.Mode = Mode.Hold; p.Target = HoldSpot(team, id); p.ActiveFrom = Tick; p.JumpAt = -1;
            }
        }

        private void PlanTeam(int team)
        {
            HoldAll(team);
            if (!_hasForecast) return;
            int side = Match.SideOfTeam(team);
            RallyStateMachine m = Match.Rally;
            bool landsHere = _forecast.Landed && _court.SideOf(_forecast.LandingPosition) == side;
            bool building = m.PossessionSide == side && m.TouchCount < RallyStateMachine.MaxTouchesPerSide
                && (m.State == RallyState.Receive || m.State == RallyState.Defend || m.State == RallyState.Set);

            if (building) PlanBuild(team, side);
            else if (landsHere && m.PossessionSide != side) PlanReceive(team, side);
            else PlanDefence(team, side);
        }

        private List<PlayerAgent> Agents(int team)
        {
            List<PlayerAgent> list = new List<PlayerAgent>();
            for (int i = 0; i < 6; i++) list.Add(_bodies[_ids[team][i]].ToAgent());
            return list;
        }

        private int IndexOf(int team, int id)
        {
            for (int i = 0; i < 6; i++) if (_ids[team][i] == id) return i;
            return -1;
        }

        // The player who will play the ball: the planner's choice, or failing that the nearest AI player to where it lands (who may dive).
        private int ChooseChaser(int team, InterceptSettings band, int excludeId, int preferId, out Vec3d target)
        {
            List<PlayerAgent> agents = Agents(team);
            int exclude = excludeId >= 0 ? IndexOf(team, excludeId) : -1;

            if (preferId >= 0 && preferId != excludeId)
            {
                int pi = IndexOf(team, preferId);
                List<PlayerAgent> only = new List<PlayerAgent> { agents[pi] };
                InterceptPlan pp = InterceptPlanner.Plan(_forecast, only, _court, band);
                if (pp.Feasible) { target = pp.RunTarget; return preferId; }
            }

            InterceptPlan plan = InterceptPlanner.Plan(_forecast, agents, _court, band, exclude);
            if (plan.Feasible) { target = plan.RunTarget; return _ids[team][plan.PlayerIndex]; }

            Vec3d land = new Vec3d(_forecast.LandingPosition.X, 0.0, _forecast.LandingPosition.Z);
            int best = -1; double bd = double.MaxValue;
            for (int i = 0; i < 6; i++)
            {
                int id = _ids[team][i];
                if (id == excludeId || id == Config.HumanPlayer) continue;
                double d = PlayerAgent.Distance2D(_bodies[id].Position, land);
                if (d < bd - 1e-9) { bd = d; best = id; }
            }
            target = land;
            return best;
        }

        private void SetChase(int id, Vec3d target)
        {
            if (id < 0 || id == Config.HumanPlayer) return;
            Plan p = _plans[id];
            p.Mode = Mode.Chase; p.Target = new Vec3d(target.X, 0.0, target.Z); p.ActiveFrom = Tick + ReactionTicks(); p.JumpAt = -1;
        }

        private void PlanReceive(int team, int side)
        {
            Vec3d target;
            int chaser = ChooseChaser(team, ReceiveBand, -1, -1, out target);
            SetChase(chaser, target);

            // the setter gets ready; someone is picked to hit the set
            int setter = PickSetter(team, chaser);
            if (setter >= 0 && setter != Config.HumanPlayer)
            {
                Plan p = _plans[setter];
                p.Mode = Mode.Setter; p.Target = Formation.SetterSpot(side); p.ActiveFrom = Tick + ReactionTicks();
            }
            PickHitter(team, side, chaser, setter);
        }

        private int PickSetter(int team, int chaser)
        {
            int s = SetterOf(team);
            if (s != chaser) return s;
            // the setter made the first touch: the nearest other player (never the human) steps in
            Vec3d spot = Formation.SetterSpot(Match.SideOfTeam(team));
            int best = -1; double bd = double.MaxValue;
            for (int i = 0; i < 6; i++)
            {
                int id = _ids[team][i];
                if (id == chaser || id == Config.HumanPlayer) continue;
                double d = PlayerAgent.Distance2D(_bodies[id].Position, spot);
                if (d < bd - 1e-9) { bd = d; best = id; }
            }
            return best;
        }

        // a front-row player other than the setter and the chaser; chosen once and kept until the ball changes sides
        private void PickHitter(int team, int side, int chaser, int setter)
        {
            int h = _hitter[team];
            if (h >= 0 && h != chaser && h != setter && Match.Teams[team].IsFrontRow(h)) { SetApproach(team, side, h); return; }
            List<int> cands = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                int id = _ids[team][i];
                if (id == chaser || id == setter || !Match.Teams[team].IsFrontRow(id)) continue;
                cands.Add(id);
            }
            if (cands.Count == 0) { _hitter[team] = -1; return; }
            h = cands[(int)(_rng.NextDouble() * cands.Count) % cands.Count];
            _hitter[team] = h;
            SetApproach(team, side, h);
        }

        private void SetApproach(int team, int side, int id)
        {
            int pos = Match.Teams[team].PositionOf(id);
            int hand = pos == 4 ? -1 : (pos == 2 ? 1 : 0);
            Vec3d spot = Formation.ApproachSpot(side, hand);
            _setAim[team] = new Vec3d(side * 1.3, 0.0, spot.Z);
            if (id == Config.HumanPlayer) return;
            Plan p = _plans[id];
            p.Mode = Mode.Approach; p.Target = spot; p.ActiveFrom = Tick + ReactionTicks(); p.JumpAt = -1;
        }

        private void PlanBuild(int team, int side)
        {
            RallyStateMachine m = Match.Rally;
            int touchNo = m.TouchCount + 1;
            int last = m.LastToucher;
            if (touchNo == 2)
            {
                Vec3d target;
                int setter = SetterOf(team);
                int chaser = ChooseChaser(team, SetBand, last, setter, out target);
                SetChase(chaser, target);
                PickHitter(team, side, chaser, chaser);
            }
            else
            {
                int hitter = _hitter[team];
                if (hitter < 0 || hitter == last) { Vec3d t2; int c = ChooseChaser(team, ReceiveBand, last, -1, out t2); SetChase(c, t2); return; }
                PlanAttack(team, side, hitter);
            }
        }

        private void PlanAttack(int team, int side, int hitter)
        {
            PlayerBody hb = _bodies[hitter];
            double dt = _dt;
            int k = -1; Vec3d meet = Vec3d.Zero; double rise = 0.0;
            for (int i = 1; i < _forecast.Samples.Count - 1; i++)
            {
                Vec3d b = _forecast.Samples[i].Position;
                if (side * b.X < 0.5 || side * b.X > 4.5) continue;
                if (b.Y > Config.Ai.AttackContactY || b.Y < Config.Body.SpikeMinY) continue;
                if (_forecast.Samples[i].Velocity.Y > 0.0) continue;                       // on the way down only
                double need = b.Y - Config.Body.StandingReach;
                double tr = need <= 0.0 ? 0.0 : hb.ToAgent().JumpTimeToRise(need);
                if (double.IsNaN(tr)) continue;
                k = i; meet = b; rise = tr; break;
            }
            if (k < 0)
            {
                Vec3d t2;
                int c = ChooseChaser(team, ReceiveBand, -1, hitter, out t2);
                SetChase(c, t2);
                return;
            }
            long meetTick = Tick + k;
            _attackTick[team] = meetTick;
            _attackZ[team] = meet.Z;
            if (hitter == Config.HumanPlayer) return;
            Plan p = _plans[hitter];
            p.Mode = Mode.Approach;
            p.Target = new Vec3d(meet.X, 0.0, meet.Z);
            p.ActiveFrom = Tick;
            p.JumpAt = meetTick - (long)Math.Ceiling(rise / dt);
        }

        private void PlanDefence(int team, int side)
        {
            int opp = 1 - team;
            if (_attackTick[opp] < 0 || _attackTick[opp] <= Tick) return;

            AiSettings ai = Config.Ai;
            double z0 = _attackZ[opp] + _rng.Range(-ai.BlockReadError, ai.BlockReadError);
            double zMax = _court.HalfWidth - 0.3;
            // the two front-row AI players nearest to where the hitter will be
            List<int> front = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                int id = _ids[team][i];
                if (id != Config.HumanPlayer && Match.Teams[team].IsFrontRow(id)) front.Add(id);
            }
            front.Sort((a, b) =>
            {
                int c = Math.Abs(_bodies[a].Position.Z - z0).CompareTo(Math.Abs(_bodies[b].Position.Z - z0));
                return c != 0 ? c : a.CompareTo(b);
            });
            int n = Math.Min(2, front.Count);
            for (int j = 0; j < n; j++)
            {
                int id = front[j];
                double z = j == 0 ? z0 : z0 + (_bodies[id].Position.Z < z0 ? -0.9 : 0.9);
                z = Math.Max(-zMax, Math.Min(zMax, z));
                Plan p = _plans[id];
                p.Mode = Mode.Block;
                p.Target = new Vec3d(side * ai.BlockStand, 0.0, z);
                p.ActiveFrom = Tick + ReactionTicks();
                double jitter = _rng.Range(-ai.BlockTimeError, ai.BlockTimeError);
                double jumpSeconds = 0.08 - Math.Sqrt(2.0 * Config.Body.JumpHeight / Config.Body.Gravity) + jitter;
                p.JumpAt = _attackTick[opp] + (long)Math.Round(jumpSeconds / _dt);
            }
        }
    }
}