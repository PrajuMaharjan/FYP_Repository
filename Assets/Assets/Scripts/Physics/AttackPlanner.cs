using System;
using System.Collections.Generic;

namespace BenchToBanner.Physics
{
    /// <summary>Tunable rules for attacking (spiking). All values are placeholders to tune and to check against literature before they are quoted.</summary>
    public sealed class AttackRules
    {
        /// <summary>
        /// The ball centre must be at least this high to be attacked. Below it the ball is "not high enough" and the
        /// team plays a normal arced return instead. (The net tape is 2.43 m; a spike is hit above it.)
        /// </summary>
        public double MinContactHeight = 2.7;
        /// <summary>Among the moments a ball can be attacked, the one closest to this height is chosen.</summary>
        public double PreferredContactHeight = 3.0;
        /// <summary>Attackers hit between these distances from the net plane (m): front-row attackers only.</summary>
        public double MinNetDistance = 0.5;
        public double MaxNetDistance = 3.0;
        /// <summary>Launch speed band of the spike (m/s).</summary>
        public double MinSpeed = 14.0;
        public double MaxSpeed = 30.0;
        /// <summary>The spike lands at least this far past the net (m) and this far inside the lines.</summary>
        public double MinTargetDistanceFromNet = 1.5;
        public double TargetLineMargin = 0.5;
        /// <summary>Ball bottom must clear the net tape by at least this much (m).</summary>
        public double NetClearance = 0.1;
        public int Attempts = 100;
    }

    /// <summary>
    /// Attacking: (1) can somebody run to the ball, jump and hit it above the net, and when; (2) which legal spike do they hit.
    ///
    /// (1) <see cref="PlanIntercept"/> walks the recorded flight of the set. A moment is attackable if the ball is on the
    /// hitters' side, near the net, high enough, and not higher than the hitter can reach with a full jump. The hitter has to
    /// be within Reach of the ball's floor point at the instant they leave the floor, and that instant comes
    /// <see cref="PlayerAgent.JumpTimeToRise"/> seconds before contact. If nobody can, the plan is infeasible and the caller
    /// falls back to an ordinary return.
    ///
    /// (2) <see cref="PlanShot"/> uses the launch solver, like the serve: a random in-court target, a chord speed, a launch
    /// speed inside the band, a legal net crossing and a landing inside the lines. From a low contact point or close to the net a
    /// legal spike may not exist (it would hit the net); then Found is false.
    /// </summary>
    public static class AttackPlanner
    {
        public static InterceptPlan PlanIntercept(TrajectoryResult flight, IList<PlayerAgent> players, CourtSpec court,
                                                  InterceptSettings area, AttackRules rules, int excludePlayer)
        {
            InterceptPlan best = new InterceptPlan();
            if (!flight.Landed) return best;

            int side = court.SideOf(flight.LandingPosition);
            double dt = flight.TimeStep;
            int last = flight.Samples.Count - 1; // last sample is the below-floor landing step

            double bestScore = double.MaxValue;
            double bestDistance = double.MaxValue;

            for (int k = 1; k < last; k++)
            {
                Vec3d b = flight.Samples[k].Position;
                if (b.Y < rules.MinContactHeight) continue;
                if (court.SideOf(b) != side) continue;
                double ax = Math.Abs(b.X);
                if (ax < rules.MinNetDistance || ax > rules.MaxNetDistance) continue;
                if (Math.Abs(b.Z) > court.HalfWidth + area.CourtMargin) continue;

                double t = k * dt;
                double score = Math.Abs(b.Y - rules.PreferredContactHeight);

                for (int i = 0; i < players.Count; i++)
                {
                    if (i == excludePlayer) continue;
                    PlayerAgent p = players[i];
                    if (p.Side != side) continue;
                    if (!(p.JumpHeight > 0.0)) continue;
                    if (b.Y > p.StandingReach + p.JumpHeight) continue;         // higher than they can reach

                    double tau = p.JumpTimeToRise(b.Y - p.StandingReach);
                    if (double.IsNaN(tau)) continue;
                    double takeoff = t - tau;
                    if (takeoff < p.ReactionTime) continue;                     // would have to jump before reacting
                    if (p.RemainingDistance(b, takeoff) > p.Reach) continue;    // not in place when they leave the floor

                    double distance = PlayerAgent.Distance2D(p.Position, b);
                    bool better = score < bestScore - 1e-12
                               || (Math.Abs(score - bestScore) <= 1e-12 && distance < bestDistance - 1e-12);
                    if (!better) continue;

                    bestScore = score;
                    bestDistance = distance;
                    best.Feasible = true;
                    best.IsAttack = true;
                    best.PlayerIndex = i;
                    best.SampleIndex = k;
                    best.Time = t;
                    best.TakeoffTime = takeoff;
                    best.RunTarget = new Vec3d(b.X, 0.0, b.Z);
                    best.ContactPoint = b;
                }
            }
            return best;
        }

        /// <summary>A legal spike from <paramref name="contact"/> by a player on <paramref name="hitterSide"/>. Found is false if none exists.</summary>
        public static ReturnShot PlanShot(Vec3d contact, int hitterSide, CourtSpec court, BallPhysicsConfig cfg,
                                          DeterministicRng rng, AttackRules rules)
        {
            ReturnShot shot = new ReturnShot();
            int targetSide = -hitterSide;
            double xMax = court.HalfLength - rules.TargetLineMargin;
            double zMax = court.HalfWidth - rules.TargetLineMargin;

            for (int attempt = 0; attempt < rules.Attempts; attempt++)
            {
                // Fixed draw order every attempt.
                double tx = targetSide * rng.Range(rules.MinTargetDistanceFromNet, xMax);
                double tz = rng.Range(-zMax, zMax);
                double chord = rng.Range(rules.MinSpeed * 0.85, rules.MaxSpeed * 0.9);

                Vec3d target = new Vec3d(tx, cfg.Radius, tz);
                LaunchSolution sol = LaunchSolver.SolveByChordSpeed(contact, target, chord, cfg);
                if (!sol.Converged) continue;
                if (sol.Speed < rules.MinSpeed || sol.Speed > rules.MaxSpeed) continue;

                TrajectoryResult flight = TrajectorySimulator.Simulate(contact, sol.Velocity, cfg);
                if (!flight.Landed) continue;
                if (!flight.CrossesNetLegally(court, cfg, rules.NetClearance)) continue;
                if (!court.IsInCourt(flight.LandingPosition)) continue;
                if (court.SideOf(flight.LandingPosition) != targetSide) continue;

                shot.Found = true;
                shot.Target = target;
                shot.Solution = sol;
                shot.Flight = flight;
                return shot;
            }
            return shot;
        }
    }
}