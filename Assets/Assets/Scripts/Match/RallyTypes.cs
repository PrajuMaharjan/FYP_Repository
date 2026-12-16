using System;

namespace BenchToBanner.Match
{
    /// <summary>
    /// What has just happened to the ball in the current rally.
    /// Receive = first touch after a serve, Defend = first touch after an attack or block,
    /// Set = second (or third, if it stays on the side) touch, Attack = a touch that sends the ball over the net.
    /// </summary>
    public enum RallyState { Ready, Serve, Receive, Set, Attack, Block, Defend, PointOver, MatchOver }

    public enum RallyTrigger { ServeHit, Touch, BlockContact, BallLanded, NetHit, Fault, NextRally, EndMatch }

    public enum FaultKind
    {
        None,
        FourTouches,
        DoubleContact,
        NetTouch,
        CenterLine,
        OutsideAntenna,
        BackRowAttack,
        BackRowBlock,
        BlockedServe,
        // Service faults: only valid before the serve is hit (state Ready).
        FootFault,
        WrongServer,
        Overlap
    }

    public static class FaultKinds
    {
        public static bool IsServiceFault(FaultKind k)
        {
            return k == FaultKind.FootFault || k == FaultKind.WrongServer || k == FaultKind.Overlap;
        }
    }

    public enum RallyEndReason { None, ServeAce, ServeOut, ServeNet, BallLandedIn, BallOut, NetBall, Fault }

    public enum TouchKind { Serve, Receive, Dig, Set, Attack, Block }

    /// <summary>Why Fire() refused an event. A refusal changes nothing; a fault ends the rally and is NOT a refusal.</summary>
    public enum RejectReason { None, NotAllowedInState, WrongSide, InvalidSide, NoFault, NotAServiceFault, FaultNotValidNow }

    /// <summary>
    /// One thing that happened, as the physics/player layer reports it to the rally state machine.
    /// Use the static factories. Side is -1 or +1 (the sign of X); Player is any id the caller likes (-1 = unknown).
    /// </summary>
    public struct RallyEvent
    {
        public RallyTrigger Trigger;
        public int Side;
        public int Player;
        public double Time;
        /// <summary>Touch: this contact sends the ball over the net.</summary>
        public bool SendsOver;
        /// <summary>Touch: the player hit the ball above the net top (an attack hit).</summary>
        public bool IsAttackHit;
        /// <summary>Touch or block: the player is a back-row player.</summary>
        public bool BackRow;
        /// <summary>Touch: the player left the floor in front of the attack line (3 m).</summary>
        public bool TakeoffInFrontOfAttackLine;
        public FaultKind Fault;
        /// <summary>BallLanded: it landed inside the court (lines count as in).</summary>
        public bool InCourt;
        /// <summary>Placeholder for Sprint 3 (pass quality 1-3). Recorded on the touch, never used in Sprint 2.</summary>
        public int Quality;

        public static RallyEvent ServeHit(int side, int player, double time = 0.0)
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.ServeHit; e.Side = side; e.Player = player; e.Time = time;
            return e;
        }

        public static RallyEvent Touch(int side, int player, bool sendsOver = false, bool attackHit = false,
                                       bool backRow = false, bool takeoffInFront = false, double time = 0.0)
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.Touch; e.Side = side; e.Player = player; e.Time = time;
            e.SendsOver = sendsOver; e.IsAttackHit = attackHit; e.BackRow = backRow; e.TakeoffInFrontOfAttackLine = takeoffInFront;
            return e;
        }

        public static RallyEvent Block(int side, int player, bool backRow = false, double time = 0.0)
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.BlockContact; e.Side = side; e.Player = player; e.BackRow = backRow; e.Time = time;
            return e;
        }

        /// <summary>The ball reached the floor on <paramref name="landingSide"/> (sign of X).</summary>
        public static RallyEvent Landed(int landingSide, bool inCourt, double time = 0.0)
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.BallLanded; e.Side = landingSide; e.InCourt = inCourt; e.Time = time;
            return e;
        }

        public static RallyEvent NetHit(double time = 0.0)
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.NetHit; e.Time = time;
            return e;
        }

        /// <summary>A rule violation by team <paramref name="side"/>: that team loses the rally.</summary>
        public static RallyEvent FaultCalled(FaultKind kind, int side, int player = -1, double time = 0.0)
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.Fault; e.Fault = kind; e.Side = side; e.Player = player; e.Time = time;
            return e;
        }

        /// <summary>Start the next rally: which side serves and which player is meant to (-1 = do not check).</summary>
        public static RallyEvent NextRally(int servingSide, int expectedServer = -1)
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.NextRally; e.Side = servingSide; e.Player = expectedServer;
            return e;
        }

        public static RallyEvent EndMatch()
        {
            RallyEvent e = new RallyEvent();
            e.Trigger = RallyTrigger.EndMatch;
            return e;
        }
    }

    /// <summary>
    /// How a rally ended. Player is the last player to contact the ball (or the faulting player), for the
    /// later Manager Trust system; LastContactSide says which team that was.
    /// </summary>
    public struct RallyResult
    {
        public int WinnerSide;
        public int LoserSide;
        public RallyEndReason Reason;
        public FaultKind Fault;
        public int Player;
        public int LastContactSide;
    }

    public struct TransitionRecord
    {
        public int Step;
        public RallyState From;
        public RallyTrigger Trigger;
        public RallyState To;
        public int Side;
        public int Player;
    }

    /// <summary>One contact, kept for the Manager Trust and attribute systems. Number is 1-3 for team touches, 0 for serve and block.</summary>
    public struct TouchRecord
    {
        public int Seq;
        public int Side;
        public int Player;
        public int Number;
        public TouchKind Kind;
        public int Quality;   // Sprint 3 hook: stays 0 for now
        public double Time;
    }
}