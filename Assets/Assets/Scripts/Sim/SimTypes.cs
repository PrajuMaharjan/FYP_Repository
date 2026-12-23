using System.Collections.Generic;
using BenchToBanner.Physics;

namespace BenchToBanner.Sim
{
    /// <summary>
    /// What the human gives the match on one tick. Move is a direction in world axes (X along the court, Z across); the Unity side turns the
    /// stick or keys into it (flipping it for the side the human is on, so "up" is always away from the camera). Jump, Dive and Contact are
    /// true only on the tick the button goes down. Aim is the floor point the shot is aimed at (from the stick or the mouse).
    /// </summary>
    public struct HumanInput
    {
        public double MoveX, MoveZ;
        public bool Jump, Dive, Contact;
        /// <summary>With Contact on a serve: hit a sky ball (underhand, very high) instead of a float serve.</summary>
        public bool SkyBall;
        public double AimX, AimZ;
        /// <summary>
        /// Aim by direction instead of by floor point: ZoneX is left (-1) / right (+1) as the player sees it, ZoneY is front (-1) / back (+1).
        /// When UseZone is true the sim works out the target from the zone and the kind of contact, and AimX/AimZ are ignored.
        /// </summary>
        public bool UseZone;
        public int ZoneX, ZoneY;

        public static readonly HumanInput None = new HumanInput();
    }

    /// <summary>What the player physically pressed this tick, before the game decides what it means. Move is in world axes.</summary>
    public struct RawControls
    {
        public double MoveX, MoveZ;
        public double AimX, AimZ;
        public bool UseZone;
        public int ZoneX, ZoneY;
        public bool Dive;
        public bool SpacePressed, SpaceHeld, SpaceReleased;
        public bool Click;
    }

    public enum SimPhase
    {
        /// <summary>Between rallies: players walk to their spots and the server serves.</summary>
        Ready,
        /// <summary>The ball is in play.</summary>
        Live,
        /// <summary>The point is over; the ball finishes its fall and everyone waits a moment.</summary>
        PointPause,
        /// <summary>Between sets: sides have switched and everyone is back at their starting spots.</summary>
        SetBreak,
        MatchOver
    }

    public enum SimEventKind
    {
        ServeHit, Touch, Block, NetHit, Landed, Fault, Point, SetEnd, MatchEnd, ServeTimeout, Rejected
    }

    /// <summary>Something that happened, for sound, animation, replays and the scoreboard. Detail depends on Kind (ContactAction, FaultKind, RallyEndReason...).</summary>
    public struct SimEvent
    {
        public long Tick;
        public SimEventKind Kind;
        public int Team;       // 0 or 1; -1 if none
        public int Player;     // player id; -1 if none
        public int Detail;
        public Vec3d Position;
    }

    /// <summary>Placeholder AI tuning. All first-pass numbers for Playtest 1.</summary>
    public sealed class AiSettings
    {
        /// <summary>Seconds an AI player takes to react to a change of plan.</summary>
        public double ReactionMin = 0.10, ReactionMax = 0.28;
        /// <summary>Largest miss (m, each way) of an aimed pass, set and serve.</summary>
        public double PassError = 0.6, SetError = 0.35, ServeError = 1.2;
        /// <summary>How far off (m) the blockers' read of the hitter can be, and how early or late (s) they jump.</summary>
        public double BlockReadError = 2.5, BlockTimeError = 0.35;
        /// <summary>The AI dives for a low ball closer than this (m) but out of normal reach.</summary>
        public double DiveTrigger = 2.0;
        /// <summary>Spikes and free balls are aimed this deep (m from the net) and this wide (m from the centre line).</summary>
        public double AttackDepthMin = 2.5, AttackDepthMax = 8.0, AttackWidth = 3.8;
        /// <summary>Ball-centre height (m) the hitter wants to meet the set at.</summary>
        public double AttackContactY = 3.15;
        /// <summary>Largest distance (m) a blocker stands from the net.</summary>
        public double BlockStand = 0.45;
    }

    /// <summary>Everything that defines a match, so the same config, seed and human input log always replay the same match.</summary>
    public sealed class SimConfig
    {
        public ulong Seed = 1;
        /// <summary>The one player the human controls (an id from Team0). -1 = nobody: the AI plays both teams (tests, demos).</summary>
        public int HumanPlayer = 4;
        /// <summary>Players in starting position order: index 0 is position 1 (right back), index 1 is position 2 ... index 5 is position 6.</summary>
        public int[] Team0 = { 1, 2, 3, 4, 5, 6 };
        public int[] Team1 = { 11, 12, 13, 14, 15, 16 };
        public int SetterTeam0 = 3, SetterTeam1 = 13;
        public int FirstServer = 0;
        public int BestOf = 5;
        public CourtSpec Court = CourtSpec.Men;
        public BallPhysicsConfig Ball = BallPhysicsConfig.Default;
        public BodySettings Body = BodySettings.Default;
        public ContactSettings Contact = ContactSettings.Default;
        public BlockSettings Block = BlockSettings.Default;
        public AiSettings Ai = new AiSettings();
        /// <summary>Seconds between rallies before the serve may happen, and after which a human who has not served is served for.</summary>
        public double ReadySeconds = 4.0, ServeTimeLimit = 8.0;
        public double PointPauseSeconds = 2.0, SetBreakSeconds = 4.0;
        /// <summary>Off (default): the human is not called for overlap, so he can roam between rallies. On: strict rules for him too.</summary>
        public bool HumanOverlapFaults = false;
        /// <summary>After a contact, nobody can touch the ball again for this long (it is leaving the hands).</summary>
        public double ContactLockout = 0.3;
        /// <summary>Only players this close to the net (m) can block.</summary>
        public double BlockMaxNetDistance = 1.2;
    }
}