using System;
using System.Collections.Generic;

namespace BenchToBanner.Physics
{
    /// <summary>One blocker at the net: where he stands along the net and when/how high his hands are up.</summary>
    public struct Blocker
    {
        public int Id;
        /// <summary>Position along the net (world Z).</summary>
        public double Z;
        /// <summary>Height of the top of the hands (m), e.g. standing reach plus the jump.</summary>
        public double ReachY;
        /// <summary>Time window (flight time, s) in which the hands are up; before and after it there is no block.</summary>
        public double WindowStart;
        public double WindowEnd;
        public bool BackRow;

        public Blocker(int id, double z, double reachY, double windowStart, double windowEnd, bool backRow = false)
        {
            Id = id; Z = z; ReachY = reachY; WindowStart = windowStart; WindowEnd = windowEnd; BackRow = backRow;
        }
    }

    /// <summary>Tuning values for the block. First pass: all of these are playtest numbers.</summary>
    public sealed class BlockSettings
    {
        /// <summary>How far the hands reach over the net towards the attacker (m).</summary>
        public double HandsOverNet = 0.2;
        /// <summary>Half the width of one blocker's hands and arms (m).</summary>
        public double HalfWidth = 0.35;
        /// <summary>Height of the hand pad below ReachY (m).</summary>
        public double PadHeight = 0.4;
        /// <summary>Fraction of the speed into the hands that the ball keeps (0 = dead, 1 = perfect bounce).</summary>
        public double Restitution = 0.5;
        /// <summary>Fraction of the sideways/vertical speed kept along the hands.</summary>
        public double TangentialRetention = 0.9;

        public static readonly BlockSettings Default = new BlockSettings();
    }

    public struct BlockResult
    {
        public bool Blocked;
        public int BlockerIndex;
        public int BlockerId;
        public bool BackRow;
        /// <summary>Flight time (since the attack) of the hand contact.</summary>
        public double ContactTime;
        public Vec3d ContactPosition;
        public Vec3d IncomingVelocity;
        public Vec3d OutgoingVelocity;
        /// <summary>The ball after the block, from the contact (time 0 = contact).</summary>
        public TrajectoryResult After;
    }

    /// <summary>
    /// Decides whether an attack is blocked and what the ball does afterwards. The hands are a flat vertical surface a little
    /// over the net on the attacker's side. The ball is blocked if, at the moment its surface reaches that surface, a blocker's
    /// hands are up (time window), cover its height and cover its position along the net. The deflection is
    /// <see cref="ContactModel.BlockDeflect"/>. Pure maths, deterministic. Whether the blocker was front-row, or whether
    /// blocking a serve is allowed, is the Match layer's job (BackRow is passed through).
    /// </summary>
    public static class BlockPlanner
    {
        public static BlockResult Resolve(TrajectoryResult flight, int attackerSide, IList<Blocker> blockers, CourtSpec court,
                                          BallPhysicsConfig cfg, BlockSettings settings = null)
        {
            if (flight == null) throw new ArgumentNullException("flight");
            if (attackerSide != -1 && attackerSide != 1) throw new ArgumentOutOfRangeException("attackerSide");
            if (settings == null) settings = BlockSettings.Default;

            BlockResult none = new BlockResult();
            none.BlockerIndex = -1;
            none.BlockerId = -1;
            if (blockers == null || blockers.Count == 0 || flight.Samples.Count < 2) return none;

            double radius = cfg.Radius;
            double dt = flight.TimeStep;
            double planeX = settings.HandsOverNet + radius;          // ball centre distance from the net when its surface meets the hands

            if (attackerSide * flight.Samples[0].Position.X <= planeX) return none;   // already at or past the hands

            int j = -1;
            for (int i = 1; i < flight.Samples.Count; i++)
            {
                if (attackerSide * flight.Samples[i].Position.X <= planeX) { j = i; break; }
            }
            if (j < 0) return none;

            BallState a = flight.Samples[j - 1];
            BallState b = flight.Samples[j];
            double lo = 0.0, hi = 1.0;
            for (int n = 0; n < 50; n++)
            {
                double mid = 0.5 * (lo + hi);
                double x = TrajectorySimulator.Hermite(a, b, dt, mid).X;
                if (attackerSide * x > planeX) lo = mid; else hi = mid;
            }
            double s = 0.5 * (lo + hi);
            Vec3d at = TrajectorySimulator.Hermite(a, b, dt, s);
            Vec3d contact = new Vec3d(attackerSide * planeX, at.Y, at.Z);
            Vec3d incoming = new Vec3d(
                a.Velocity.X + (b.Velocity.X - a.Velocity.X) * s,
                a.Velocity.Y + (b.Velocity.Y - a.Velocity.Y) * s,
                a.Velocity.Z + (b.Velocity.Z - a.Velocity.Z) * s);
            double time = a.Time + s * dt;

            int best = -1;
            double bestDz = double.MaxValue;
            for (int i = 0; i < blockers.Count; i++)
            {
                Blocker k = blockers[i];
                if (time < k.WindowStart || time > k.WindowEnd) continue;
                double dz = Math.Abs(contact.Z - k.Z);
                if (dz > settings.HalfWidth + radius) continue;
                if (contact.Y > k.ReachY + radius) continue;
                if (contact.Y < k.ReachY - settings.PadHeight - radius) continue;
                if (dz < bestDz) { bestDz = dz; best = i; }
            }
            if (best < 0) return none;

            Vec3d normal = new Vec3d(attackerSide, 0.0, 0.0);   // towards the attacker's side
            Vec3d outgoing = ContactModel.BlockDeflect(incoming, normal, settings.Restitution, settings.TangentialRetention);

            BlockResult r = new BlockResult();
            r.Blocked = true;
            r.BlockerIndex = best;
            r.BlockerId = blockers[best].Id;
            r.BackRow = blockers[best].BackRow;
            r.ContactTime = time;
            r.ContactPosition = contact;
            r.IncomingVelocity = incoming;
            r.OutgoingVelocity = outgoing;
            // The hands face the attacker's side, so the ball never leaves them towards the net: no net check is needed here.
            r.After = TrajectorySimulator.Simulate(contact, outgoing, cfg);
            return r;
        }
    }
}