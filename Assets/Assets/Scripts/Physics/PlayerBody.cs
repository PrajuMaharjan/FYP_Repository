using System;

namespace BenchToBanner.Physics
{
    /// <summary>What the controlled player is asking for on one tick. Move is a direction in world axes (X along the court, Z across);
    /// its length is capped at 1. Jump is true only on the tick the button is pressed (the controller sends the edge, not the hold).</summary>
    public struct BodyInput
    {
        public double MoveX;
        public double MoveZ;
        public bool Jump;
        /// <summary>True only on the tick the dive button is pressed. Dives along the movement direction (or the facing, if the stick is idle).</summary>
        public bool Dive;

        public BodyInput(double moveX, double moveZ, bool jump = false, bool dive = false)
        {
            MoveX = moveX; MoveZ = moveZ; Jump = jump; Dive = dive;
        }

        public static readonly BodyInput None = new BodyInput(0.0, 0.0, false);
    }

    /// <summary>The kinds of ball contact the controlled player can ask for.</summary>
    public enum ContactAction { Receive, Set, Spike, Dive }

    /// <summary>Tuning values for the controlled player's body. All first-pass numbers for playtests.</summary>
    public sealed class BodySettings
    {
        public double MaxSpeed = 4.5;          // m/s
        public double Acceleration = 18.0;     // m/s^2, used for speeding up, slowing down and turning
        public double Reach = 0.6;             // m, horizontal reach to the ball
        public double StandingReach = 2.45;    // m, hand height when standing and reaching overhead
        public double JumpHeight = 0.75;       // m, how far a full jump lifts the feet
        public double Gravity = 9.81;
        public double CourtMargin = 3.0;       // m, how far outside the court lines the player may run
        public double NetGap = 0.3;            // m, closest the body may get to the net plane
        public double ReceiveMinY = 0.4;       // ball-centre height range for a forearm pass
        public double ReceiveMaxY = 1.6;
        public double SetMinY = 1.4;           // lowest ball-centre height an overhead set can be played at
        public double SpikeMinY = 2.7;         // lowest ball-centre height a spike can be hit at (player must be in the air)
        public double DiveSpeed = 5.5;         // m/s along the dive direction during the lunge
        public double DiveLungeTime = 0.3;     // s at full dive speed
        public double DiveFriction = 10.0;     // m/s^2, how fast the slide on the floor slows down
        public double DiveGetUpTime = 0.5;     // s lying still before the player can move again
        public double DiveReach = 1.0;         // m, horizontal reach to the ball while diving or sliding
        public double DiveMinY = 0.1;          // ball-centre height band for a dive save
        public double DiveMaxY = 0.7;
        public double DiveHandHeight = 0.3;    // hands are this high while down

        public static BodySettings Default { get { return new BodySettings(); } }
    }

    /// <summary>
    /// The one player the human controls: a body that is moved a fixed step at a time by live input. Unlike PlayerAgent (a closed-form
    /// straight-line runner for the AI), this takes a new input every tick, so movement has acceleration and a jump keeps its momentum.
    ///
    /// Floor position is (X, Z); Position.Y is how high the feet are above the floor. Pure maths, double precision, fixed step:
    /// the same inputs always give bit-identical results, so a match can be replayed from its input log.
    /// Time comes from the tick count, not from adding up the step, so it cannot drift.
    /// </summary>
    public sealed class PlayerBody
    {
        public readonly int Side;
        public readonly BodySettings Settings;
        public readonly double TimeStep;

        public Vec3d Position { get; private set; }     // X, feet height Y, Z
        public Vec3d Velocity { get; private set; }     // X, vertical speed Y, Z
        /// <summary>Unit direction the player last moved or tried to move in (zero until they do). For turning the character.</summary>
        public Vec3d Facing { get; private set; }
        /// <summary>Where the feet left the floor on the last jump (Y = 0). Needed for the attack-line and serve-line rules.</summary>
        public Vec3d TakeoffPosition { get; private set; }
        public long Tick { get; private set; }
        public double Time { get { return Tick * TimeStep; } }

        private const double Epsilon = 1e-12;

        private enum DivePhase { None, Lunge, Slide, GetUp }
        private DivePhase _dive;
        private double _diveTimer;

        public PlayerBody(int side, Vec3d position, BodySettings settings = null, double timeStep = 1.0 / 120.0)
        {
            if (side != -1 && side != 1) throw new ArgumentOutOfRangeException("side", "must be -1 or +1");
            if (!(timeStep > 0.0)) throw new ArgumentOutOfRangeException("timeStep");
            Settings = settings ?? BodySettings.Default;
            if (!(Settings.MaxSpeed > 0.0)) throw new ArgumentOutOfRangeException("settings", "MaxSpeed must be positive");
            if (!(Settings.Acceleration > 0.0)) throw new ArgumentOutOfRangeException("settings", "Acceleration must be positive");
            Side = side;
            TimeStep = timeStep;
            Position = new Vec3d(position.X, 0.0, position.Z);
            Velocity = Vec3d.Zero;
            Facing = Vec3d.Zero;
            Position = Clamp(Position);
            TakeoffPosition = Position;
        }

        public bool IsAirborne { get { return Position.Y > 0.0; } }

        /// <summary>In a dive that can still reach a ball: the lunge and the slide.</summary>
        public bool IsDiving { get { return _dive == DivePhase.Lunge || _dive == DivePhase.Slide; } }

        /// <summary>Anywhere in a dive: lunging, sliding or getting up. The player cannot steer, jump or dive again.</summary>
        public bool IsDown { get { return _dive != DivePhase.None; } }

        /// <summary>Height of the hands (and so of the ball centre they can play) right now.</summary>
        public double HandHeight { get { return IsDown ? Settings.DiveHandHeight : Settings.StandingReach + Position.Y; } }

        public double HorizontalSpeed { get { return Math.Sqrt(Velocity.X * Velocity.X + Velocity.Z * Velocity.Z); } }

        /// <summary>Put the body somewhere new and stop it (between rallies). It lands on the floor.</summary>
        public void Reset(Vec3d position)
        {
            Position = Clamp(new Vec3d(position.X, 0.0, position.Z));
            Velocity = Vec3d.Zero;
            TakeoffPosition = Position;
            _dive = DivePhase.None;
            _diveTimer = 0.0;
        }

        public void Step(BodyInput input)
        {
            double dt = TimeStep;
            double vx = Velocity.X, vy = Velocity.Y, vz = Velocity.Z;
            double y = Position.Y;

            double mx = Finite(input.MoveX), mz = Finite(input.MoveZ);
            double len = Math.Sqrt(mx * mx + mz * mz);
            if (len > 1.0) { mx /= len; mz /= len; len = 1.0; }
            if (len > Epsilon) Facing = new Vec3d(mx / len, 0.0, mz / len);

            bool grounded = y <= 0.0;
            if (_dive != DivePhase.None)
            {
                // Down on the floor: no steering, no jumping. The dive is a lunge, then a slide that friction slows, then getting up.
                _diveTimer -= dt;
                double sp = Math.Sqrt(vx * vx + vz * vz);
                if (_dive == DivePhase.Lunge)
                {
                    if (_diveTimer <= 0.0) { _dive = DivePhase.Slide; }
                }
                else if (_dive == DivePhase.Slide)
                {
                    double drop = Settings.DiveFriction * dt;
                    if (sp <= drop) { vx = 0.0; vz = 0.0; _dive = DivePhase.GetUp; _diveTimer = Settings.DiveGetUpTime; }
                    else { vx -= vx / sp * drop; vz -= vz / sp * drop; }
                }
                else if (_diveTimer <= 0.0) { _dive = DivePhase.None; }
                grounded = false;   // skip the walking and jumping rules below
                y = 0.0; vy = 0.0;
            }
            else if (grounded && input.Dive)
            {
                Vec3d dir = Facing;   // already turned to the stick above, or the way they last faced
                if (dir.SqrMagnitude < Epsilon) dir = new Vec3d(-Side, 0.0, 0.0);   // nothing to go by: dive towards the net
                Facing = dir;
                vx = dir.X * Settings.DiveSpeed; vz = dir.Z * Settings.DiveSpeed;
                _dive = DivePhase.Lunge;
                _diveTimer = Settings.DiveLungeTime;
                grounded = false;
            }
            if (_dive == DivePhase.None && grounded)
            {
                // steer towards the wanted velocity, changing it by at most Acceleration * dt
                double wx = mx * Settings.MaxSpeed, wz = mz * Settings.MaxSpeed;
                double dx = wx - vx, dz = wz - vz;
                double dl = Math.Sqrt(dx * dx + dz * dz);
                double maxDv = Settings.Acceleration * dt;
                if (dl <= maxDv) { vx = wx; vz = wz; }
                else { vx += dx / dl * maxDv; vz += dz / dl * maxDv; }

                if (input.Jump && Settings.JumpHeight > 0.0)
                {
                    vy = Math.Sqrt(2.0 * Settings.Gravity * Settings.JumpHeight);
                    grounded = false;
                    TakeoffPosition = Position;
                }
            }

            double px = Position.X + vx * dt;
            double pz = Position.Z + vz * dt;
            if (!grounded)
            {
                y = y + vy * dt - 0.5 * Settings.Gravity * dt * dt;
                vy -= Settings.Gravity * dt;
                if (y <= 0.0) { y = 0.0; vy = 0.0; }
            }

            Vec3d p = Clamp(new Vec3d(px, y, pz));
            // walking into a boundary stops that part of the motion
            if (p.X != px) vx = 0.0;
            if (p.Z != pz) vz = 0.0;
            Position = p;
            Velocity = new Vec3d(vx, vy, vz);
            Tick++;
        }

        private static double Finite(double v)
        {
            return (double.IsNaN(v) || double.IsInfinity(v)) ? 0.0 : v;
        }

        private Vec3d Clamp(Vec3d p)
        {
            double far = CourtSpec.Men.HalfLength + Settings.CourtMargin;
            double wide = CourtSpec.Men.HalfWidth + Settings.CourtMargin;
            double x = Side * p.X;                       // distance from the net on this player's side (positive = own side)
            if (x < Settings.NetGap) x = Settings.NetGap;
            if (x > far) x = far;
            double z = p.Z;
            if (z > wide) z = wide;
            if (z < -wide) z = -wide;
            return new Vec3d(Side * x, p.Y, z);
        }

        /// <summary>
        /// Could this player play a ball at <paramref name="ball"/> (ball centre) with this action right now?
        /// Needs the ball within Reach on the floor and inside the action's height band; a spike also needs the player to be in the air.
        /// </summary>
        public bool CanPlay(ContactAction action, Vec3d ball)
        {
            if (action == ContactAction.Dive)
                return IsDiving && PlayerAgent.Distance2D(Position, ball) <= Settings.DiveReach
                    && ball.Y >= Settings.DiveMinY && ball.Y <= Settings.DiveMaxY;
            if (IsDown) return false;   // lying on the floor: only a dive save is possible
            if (PlayerAgent.Distance2D(Position, ball) > Settings.Reach) return false;
            switch (action)
            {
                case ContactAction.Receive:
                    return ball.Y >= Settings.ReceiveMinY && ball.Y <= Settings.ReceiveMaxY;
                case ContactAction.Set:
                    return ball.Y >= Settings.SetMinY && ball.Y <= HandHeight;
                case ContactAction.Spike:
                    return IsAirborne && ball.Y >= Settings.SpikeMinY && ball.Y <= HandHeight;
            }
            return false;
        }

        /// <summary>The player as the AI planners see them: standing where this body is, ready to play the ball (no reaction delay).</summary>
        public PlayerAgent ToAgent()
        {
            return new PlayerAgent(Side, new Vec3d(Position.X, 0.0, Position.Z), Settings.MaxSpeed, 0.0, Settings.Reach,
                                   Settings.StandingReach, Settings.JumpHeight);
        }

        /// <summary>Hash of the exact state, for replay checks: equal hashes mean bit-identical bodies.</summary>
        public ulong StateHash()
        {
            ulong h = 14695981039346656037UL;
            h = Mix(h, BitConverter.DoubleToInt64Bits(Position.X));
            h = Mix(h, BitConverter.DoubleToInt64Bits(Position.Y));
            h = Mix(h, BitConverter.DoubleToInt64Bits(Position.Z));
            h = Mix(h, BitConverter.DoubleToInt64Bits(Velocity.X));
            h = Mix(h, BitConverter.DoubleToInt64Bits(Velocity.Y));
            h = Mix(h, BitConverter.DoubleToInt64Bits(Velocity.Z));
            h = Mix(h, (long)_dive);
            h = Mix(h, BitConverter.DoubleToInt64Bits(_diveTimer));
            h = Mix(h, Tick);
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
    }
}