using System;
using BenchToBanner.Physics;

namespace BenchToBanner.AI
{
    /// <summary>
    /// Drives a PlayerBody to a floor point and stops there, using only the same BodyInput a human would give. The wanted speed follows a
    /// braking curve (the fastest speed from which the body's own acceleration can still stop at the point), so the player runs flat
    /// out, slows smoothly and does not overshoot or jitter. Pure maths, deterministic.
    /// </summary>
    public static class AiSteer
    {
        /// <summary>Fraction of the body's acceleration that the braking curve may rely on (a safety margin against overshoot).</summary>
        public const double BrakeFraction = 0.8;
        /// <summary>Closer than this (m) the body counts as arrived and the stick is released.</summary>
        public const double ArriveRadius = 0.02;

        public static BodyInput Toward(PlayerBody body, Vec3d target)
        {
            if (body == null) throw new ArgumentNullException("body");
            double dx = target.X - body.Position.X;
            double dz = target.Z - body.Position.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            if (dist <= ArriveRadius) return BodyInput.None;

            double maxV = body.Settings.MaxSpeed;
            double brake = Math.Sqrt(2.0 * body.Settings.Acceleration * BrakeFraction * dist);
            double wanted = Math.Min(maxV, brake);
            double k = wanted / maxV / dist;
            return new BodyInput(dx * k, dz * k, false);
        }
    }
}