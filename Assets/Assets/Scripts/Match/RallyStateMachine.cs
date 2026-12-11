using System;
using System.Collections.Generic;

namespace BenchToBanner.Match
{
    /// <summary>
    /// The rally as an explicit finite-state machine: Ready, Serve, Receive/Defend, Set, Attack, Block, PointOver, MatchOver.
    ///
    /// Two different things can go wrong, and they are kept apart:
    ///  - A REFUSAL (Fire returns false): the event cannot happen in this state (a touch before the serve, a touch on the wrong
    ///    side of the net, an unknown side). Nothing changes: state, counters and log stay exactly as they were.
    ///  - A FAULT (Fire returns true, state becomes PointOver): the event happened and breaks a rule (fourth touch, double contact,
    ///    back-row attack, blocking a serve, wrong server...). The faulting team loses the rally.
    ///
    /// Which (state, trigger) pairs exist at all is the explicit table in <see cref="IsLegal"/>; the guards in each handler then
    /// decide between accept, fault and refuse.
    ///
    /// Pure logic: no physics, no engine types, no clock, no randomness. The same events give the same state and Fingerprint.
    /// A block is not one of the team's three touches; after a block both teams start a fresh possession.
    /// A ball that hits the net stops and drops (see <see cref="NetCollision"/>), so it ends the rally against the team that hit it.
    /// </summary>
    public sealed class RallyStateMachine
    {
        public const int MaxTouchesPerSide = 3;

        // ------------------------------------------------------------------ the transition table

        private static readonly bool[,] Table = BuildTable();

        private static bool[,] BuildTable()
        {
            bool[,] t = new bool[Enum.GetValues(typeof(RallyState)).Length, Enum.GetValues(typeof(RallyTrigger)).Length];
            Allow(t, RallyState.Ready, RallyTrigger.ServeHit, RallyTrigger.Fault);
            Allow(t, RallyState.Serve, RallyTrigger.Touch, RallyTrigger.BlockContact, RallyTrigger.BallLanded, RallyTrigger.NetHit, RallyTrigger.Fault);
            Allow(t, RallyState.Receive, RallyTrigger.Touch, RallyTrigger.BallLanded, RallyTrigger.NetHit, RallyTrigger.Fault);
            Allow(t, RallyState.Defend, RallyTrigger.Touch, RallyTrigger.BallLanded, RallyTrigger.NetHit, RallyTrigger.Fault);
            Allow(t, RallyState.Set, RallyTrigger.Touch, RallyTrigger.BallLanded, RallyTrigger.NetHit, RallyTrigger.Fault);
            Allow(t, RallyState.Attack, RallyTrigger.Touch, RallyTrigger.BlockContact, RallyTrigger.BallLanded, RallyTrigger.NetHit, RallyTrigger.Fault);
            Allow(t, RallyState.Block, RallyTrigger.Touch, RallyTrigger.BlockContact, RallyTrigger.BallLanded, RallyTrigger.NetHit, RallyTrigger.Fault);
            Allow(t, RallyState.PointOver, RallyTrigger.NextRally, RallyTrigger.EndMatch);
            return t;
        }

        private static void Allow(bool[,] t, RallyState from, params RallyTrigger[] triggers)
        {
            for (int i = 0; i < triggers.Length; i++) t[(int)from, (int)triggers[i]] = true;
        }

        /// <summary>True if the table has an arrow from <paramref name="state"/> for <paramref name="trigger"/>.</summary>
        public static bool IsLegal(RallyState state, RallyTrigger trigger)
        {
            return Table[(int)state, (int)trigger];
        }

        // ------------------------------------------------------------------ state

        public RallyState State { get; private set; }
        public int ServingSide { get; private set; }
        /// <summary>The player who must serve; -1 = not checked. A different server is a WrongServer fault.</summary>
        public int ExpectedServer { get; private set; }
        /// <summary>Side currently making its touches (0 = nobody: before the serve, or just after a block).</summary>
        public int PossessionSide { get; private set; }
        /// <summary>Touches the possession side has made so far (a block does not count).</summary>
        public int TouchCount { get; private set; }
        public int LastToucher { get; private set; }
        public int LastContactSide { get; private set; }
        public int LastContactPlayer { get; private set; }
        public int BlockingSide { get; private set; }
        public RallyResult LastResult { get; private set; }
        public RejectReason LastReject { get; private set; }
        public int RejectCount { get; private set; }

        public readonly List<TransitionRecord> Log = new List<TransitionRecord>();
        public readonly List<TouchRecord> Touches = new List<TouchRecord>();

        private int _step;
        private int _touchSeq;
        private ulong _hash = 14695981039346656037UL;

        public bool IsLive
        {
            get { return State != RallyState.Ready && State != RallyState.PointOver && State != RallyState.MatchOver; }
        }

        public int TouchesRemaining
        {
            get { return PossessionSide == 0 ? MaxTouchesPerSide : Math.Max(0, MaxTouchesPerSide - TouchCount); }
        }

        /// <summary>Hash of every accepted transition. Equal hashes mean the same events happened in the same order.</summary>
        public ulong Fingerprint { get { return _hash; } }

        public RallyStateMachine(int servingSide, int expectedServer = -1)
        {
            if (servingSide != -1 && servingSide != 1) throw new ArgumentOutOfRangeException("servingSide", "must be -1 or +1");
            State = RallyState.Ready;
            ResetRally(servingSide, expectedServer);
        }

        private void ResetRally(int servingSide, int expectedServer)
        {
            ServingSide = servingSide;
            ExpectedServer = expectedServer;
            PossessionSide = 0;
            TouchCount = 0;
            LastToucher = -1;
            LastContactSide = 0;
            LastContactPlayer = -1;
            BlockingSide = 0;
            Touches.Clear();
            _touchSeq = 0;
        }

        // ------------------------------------------------------------------ Fire

        /// <summary>
        /// Report an event. Returns false (and changes nothing) if it cannot happen now. Returns true if it was accepted,
        /// including when it turns out to be a fault that ends the rally.
        /// </summary>
        public bool Fire(RallyEvent e)
        {
            if (!IsLegal(State, e.Trigger)) return Reject(RejectReason.NotAllowedInState);
            switch (e.Trigger)
            {
                case RallyTrigger.ServeHit: return OnServe(e);
                case RallyTrigger.Touch: return OnTouch(e);
                case RallyTrigger.BlockContact: return OnBlock(e);
                case RallyTrigger.BallLanded: return OnLanded(e);
                case RallyTrigger.NetHit: return OnNetHit(e);
                case RallyTrigger.Fault: return OnFault(e);
                case RallyTrigger.NextRally: return OnNextRally(e);
                case RallyTrigger.EndMatch: Go(RallyState.MatchOver, e); return true;
            }
            return Reject(RejectReason.NotAllowedInState);
        }

        private static bool ValidSide(int side) { return side == -1 || side == 1; }

        private bool Reject(RejectReason reason)
        {
            LastReject = reason;
            RejectCount++;
            return false;
        }

        private void Go(RallyState to, RallyEvent e)
        {
            TransitionRecord r = new TransitionRecord();
            r.Step = _step++;
            r.From = State;
            r.Trigger = e.Trigger;
            r.To = to;
            r.Side = e.Side;
            r.Player = e.Player;
            Log.Add(r);
            MixInt((int)r.From); MixInt((int)r.Trigger); MixInt((int)r.To); MixInt(r.Side); MixInt(r.Player);
            State = to;
            LastReject = RejectReason.None;
        }

        private void AddTouch(RallyEvent e, int number, TouchKind kind)
        {
            TouchRecord t = new TouchRecord();
            t.Seq = _touchSeq++;
            t.Side = e.Side;
            t.Player = e.Player;
            t.Number = number;
            t.Kind = kind;
            t.Quality = e.Quality;
            t.Time = e.Time;
            Touches.Add(t);
        }

        private void EndWith(RallyEvent e, int loserSide, RallyEndReason reason, FaultKind fault, int player)
        {
            RallyResult r = new RallyResult();
            r.LoserSide = loserSide;
            r.WinnerSide = -loserSide;
            r.Reason = reason;
            r.Fault = fault;
            r.Player = player;
            r.LastContactSide = LastContactSide;
            LastResult = r;
            Go(RallyState.PointOver, e);
        }

        // ------------------------------------------------------------------ handlers

        private bool OnServe(RallyEvent e)
        {
            if (!ValidSide(e.Side)) return Reject(RejectReason.InvalidSide);
            if (e.Side != ServingSide) return Reject(RejectReason.WrongSide);

            LastContactSide = e.Side;
            LastContactPlayer = e.Player;
            if (ExpectedServer >= 0 && e.Player != ExpectedServer)
            {
                EndWith(e, e.Side, RallyEndReason.Fault, FaultKind.WrongServer, e.Player);
                return true;
            }
            PossessionSide = e.Side;
            TouchCount = 0;
            LastToucher = e.Player;
            AddTouch(e, 0, TouchKind.Serve);
            Go(RallyState.Serve, e);
            return true;
        }

        private bool OnTouch(RallyEvent e)
        {
            if (!ValidSide(e.Side)) return Reject(RejectReason.InvalidSide);
            switch (State)
            {
                case RallyState.Serve:
                    if (e.Side != -ServingSide) return Reject(RejectReason.WrongSide);
                    break;
                case RallyState.Receive:
                case RallyState.Defend:
                case RallyState.Set:
                    if (e.Side != PossessionSide) return Reject(RejectReason.WrongSide);   // the ball has not gone over
                    break;
                case RallyState.Attack:
                    if (e.Side != -PossessionSide) return Reject(RejectReason.WrongSide);  // the ball is on its way over
                    break;
            }

            RallyState previous = State;
            if (e.Side != PossessionSide)
            {
                PossessionSide = e.Side;
                TouchCount = 0;
                LastToucher = -1;
            }
            TouchCount++;
            LastContactSide = e.Side;
            LastContactPlayer = e.Player;

            if (e.Player >= 0 && e.Player == LastToucher)
            {
                EndWith(e, e.Side, RallyEndReason.Fault, FaultKind.DoubleContact, e.Player);
                return true;
            }
            if (TouchCount > MaxTouchesPerSide)
            {
                EndWith(e, e.Side, RallyEndReason.Fault, FaultKind.FourTouches, e.Player);
                return true;
            }
            if (e.IsAttackHit && e.BackRow && e.TakeoffInFrontOfAttackLine)
            {
                EndWith(e, e.Side, RallyEndReason.Fault, FaultKind.BackRowAttack, e.Player);
                return true;
            }

            LastToucher = e.Player;
            RallyState next;
            TouchKind kind;
            if (e.SendsOver) { next = RallyState.Attack; kind = TouchKind.Attack; }
            else if (TouchCount == 1)
            {
                bool afterServe = previous == RallyState.Serve;
                next = afterServe ? RallyState.Receive : RallyState.Defend;
                kind = afterServe ? TouchKind.Receive : TouchKind.Dig;
            }
            else { next = RallyState.Set; kind = TouchKind.Set; }

            AddTouch(e, TouchCount, kind);
            Go(next, e);
            return true;
        }

        private bool OnBlock(RallyEvent e)
        {
            if (!ValidSide(e.Side)) return Reject(RejectReason.InvalidSide);
            switch (State)
            {
                case RallyState.Serve:
                    if (e.Side != -ServingSide) return Reject(RejectReason.WrongSide);
                    LastContactSide = e.Side; LastContactPlayer = e.Player;
                    EndWith(e, e.Side, RallyEndReason.Fault, FaultKind.BlockedServe, e.Player);
                    return true;
                case RallyState.Attack:
                    if (e.Side != -PossessionSide) return Reject(RejectReason.WrongSide);
                    break;
                case RallyState.Block:
                    if (e.Side != BlockingSide) return Reject(RejectReason.WrongSide);   // simultaneous blockers are one team
                    break;
            }

            LastContactSide = e.Side;
            LastContactPlayer = e.Player;
            if (e.BackRow)
            {
                EndWith(e, e.Side, RallyEndReason.Fault, FaultKind.BackRowBlock, e.Player);
                return true;
            }
            // A block is not one of the three touches: both teams start fresh, and the blocker may play the ball next.
            PossessionSide = 0;
            TouchCount = 0;
            LastToucher = -1;
            BlockingSide = e.Side;
            AddTouch(e, 0, TouchKind.Block);
            Go(RallyState.Block, e);
            return true;
        }

        private bool OnLanded(RallyEvent e)
        {
            if (!ValidSide(e.Side)) return Reject(RejectReason.InvalidSide);
            if (State == RallyState.Serve)
            {
                if (e.Side == ServingSide) EndWith(e, ServingSide, RallyEndReason.ServeNet, FaultKind.None, LastContactPlayer);     // never got over
                else if (e.InCourt) EndWith(e, -ServingSide, RallyEndReason.ServeAce, FaultKind.None, LastContactPlayer);
                else EndWith(e, ServingSide, RallyEndReason.ServeOut, FaultKind.None, LastContactPlayer);
                return true;
            }
            if (e.InCourt) EndWith(e, e.Side, RallyEndReason.BallLandedIn, FaultKind.None, LastContactPlayer);   // the court it lands in loses
            else EndWith(e, LastContactSide, RallyEndReason.BallOut, FaultKind.None, LastContactPlayer);         // out: the last team to touch it loses
            return true;
        }

        private bool OnNetHit(RallyEvent e)
        {
            if (State == RallyState.Serve) EndWith(e, ServingSide, RallyEndReason.ServeNet, FaultKind.None, LastContactPlayer);
            else EndWith(e, LastContactSide, RallyEndReason.NetBall, FaultKind.None, LastContactPlayer);
            return true;
        }

        private bool OnFault(RallyEvent e)
        {
            if (e.Fault == FaultKind.None) return Reject(RejectReason.NoFault);
            if (!ValidSide(e.Side)) return Reject(RejectReason.InvalidSide);
            bool service = FaultKinds.IsServiceFault(e.Fault);
            if (State == RallyState.Ready && !service) return Reject(RejectReason.NotAServiceFault);
            if (State != RallyState.Ready && service) return Reject(RejectReason.FaultNotValidNow);
            EndWith(e, e.Side, RallyEndReason.Fault, e.Fault, e.Player);
            return true;
        }

        private bool OnNextRally(RallyEvent e)
        {
            if (!ValidSide(e.Side)) return Reject(RejectReason.InvalidSide);
            ResetRally(e.Side, e.Player);
            Go(RallyState.Ready, e);
            return true;
        }

        // ------------------------------------------------------------------ hash

        private void MixInt(int value)
        {
            unchecked
            {
                uint v = (uint)value;
                for (int b = 0; b < 4; b++)
                {
                    _hash ^= (v >> (8 * b)) & 0xFFUL;
                    _hash *= 1099511628211UL;
                }
            }
        }
    }
}