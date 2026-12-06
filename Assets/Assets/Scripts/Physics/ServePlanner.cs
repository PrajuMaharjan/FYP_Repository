using System;

namespace BenchToBanner.Physics
{
    public enum ServeKind
    {
        /// <summary>Standing float serve: lower contact, moderate speed.</summary>
        Float,
        /// <summary>Jump serve: higher contact, much faster.</summary>
        Jump,
        /// <summary>Sky ball: an underhand serve hit low and lofted very high, so it drops almost straight down.</summary>
        SkyBall
    }

    /// <summary>
    /// Limits that make a serve a serve. All values are placeholders to tune and check against literature before
    /// they are quoted in the report. Use <see cref="For"/> for the two standard kinds.
    /// </summary>
    public sealed class ServeRules
    {
        public ServeKind Kind = ServeKind.Float;

        /// <summary>Launch speed band (m/s) the serve must fall inside.</summary>
        public double MinSpeed = 12.0;
        public double MaxSpeed = 20.0;
        /// <summary>Height of the ball centre at the moment of contact (m above the floor).</summary>
        public double MinContactHeight = 2.0;
        public double MaxContactHeight = 2.6;
        /// <summary>The server stands this far behind the end line (m).</summary>
        public double MinBehindEndLine = 0.3;
        public double MaxBehindEndLine = 2.0;
        /// <summary>Half-width of the serving zone along the end line (m). The rules allow the full width.</summary>
        public double ServeZoneHalfWidth = 4.5;
        /// <summary>The serve lands at least this far past the net (m) and this far inside the lines.</summary>
        public double MinTargetDistanceFromNet = 2.0;
        public double TargetLineMargin = 0.5;
        /// <summary>Ball bottom must clear the net tape by at least this much (m).</summary>
        public double NetClearance = 0.15;
        public int Attempts = 150;
        /// <summary>
        /// If MaxApexRise is greater than zero the serve is aimed by how high it peaks above the contact point
        /// (drawn from MinApexRise..MaxApexRise, in m) instead of by chord speed. Used by the sky ball.
        /// </summary>
        public double MinApexRise = 0.0;
        public double MaxApexRise = 0.0;

        public static ServeRules For(ServeKind kind)
        {
            ServeRules r = new ServeRules();
            r.Kind = kind;
            if (kind == ServeKind.Jump)
            {
                r.MinSpeed = 20.0;
                r.MaxSpeed = 28.0;
                r.MinContactHeight = 2.9;
                r.MaxContactHeight = 3.4;
            }
            else if (kind == ServeKind.SkyBall)
            {
                // Underhand: hit low, peaks 8-16 m above the contact point, so the launch speed is dominated by the climb.
                r.MinSpeed = 12.0;
                r.MaxSpeed = 24.0;
                r.MinContactHeight = 0.8;
                r.MaxContactHeight = 1.4;
                r.MinApexRise = 8.0;
                r.MaxApexRise = 16.0;
            }
            return r;
        }
    }

    public struct ServeShot
    {
        public bool Found;
        public ServeKind Kind;
        /// <summary>Where the ball is hit from (ball centre), on the server's side, behind the end line.</summary>
        public Vec3d Contact;
        public Vec3d Target;
        public LaunchSolution Solution;
        public TrajectoryResult Flight;
    }

    /// <summary>
    /// Plans a legal serve with the launch solver: contact point behind the end line, target in the far court, a speed
    /// inside the serve's band, a legal net crossing and a landing inside the lines. Everything random comes from the
    /// seeded <see cref="DeterministicRng"/> in a fixed order, so the same seed gives the same serve.
    /// If no legal serve is found in <see cref="ServeRules.Attempts"/> tries, Found is false (it never throws).
    /// </summary>
    public static class ServePlanner
    {
        /// <param name="serverSide">-1 serves from X &lt; 0 towards X &gt; 0, +1 the other way.</param>
        public static ServeShot Plan(int serverSide, CourtSpec court, BallPhysicsConfig cfg, DeterministicRng rng, ServeRules rules)
        {
            if (serverSide != -1 && serverSide != 1) throw new ArgumentOutOfRangeException("serverSide", "must be -1 or +1");
            ServeShot shot = new ServeShot();
            shot.Kind = rules.Kind;

            double targetZMax = court.HalfWidth - rules.TargetLineMargin;
            double targetXMax = court.HalfLength - rules.TargetLineMargin;

            for (int attempt = 0; attempt < rules.Attempts; attempt++)
            {
                // Fixed draw order every attempt.
                double cx = serverSide * (court.HalfLength + rng.Range(rules.MinBehindEndLine, rules.MaxBehindEndLine));
                double cz = rng.Range(-rules.ServeZoneHalfWidth, rules.ServeZoneHalfWidth);
                double cy = rng.Range(rules.MinContactHeight, rules.MaxContactHeight);
                double tx = -serverSide * rng.Range(rules.MinTargetDistanceFromNet, targetXMax);
                double tz = rng.Range(-targetZMax, targetZMax);
                double chord = rng.Range(rules.MinSpeed * 0.7, rules.MaxSpeed);
                bool byApex = rules.MaxApexRise > 0.0;
                double rise = byApex ? rng.Range(rules.MinApexRise, rules.MaxApexRise) : 0.0; // drawn only for apex serves, so float/jump sequences are unchanged

                Vec3d contact = new Vec3d(cx, cy, cz);
                Vec3d target = new Vec3d(tx, cfg.Radius, tz);

                LaunchSolution sol = byApex
                    ? LaunchSolver.SolveByApexRise(contact, target, rise, cfg)
                    : LaunchSolver.SolveByChordSpeed(contact, target, chord, cfg);
                if (!sol.Converged) continue;
                if (sol.Speed < rules.MinSpeed || sol.Speed > rules.MaxSpeed) continue;

                TrajectoryResult flight = TrajectorySimulator.Simulate(contact, sol.Velocity, cfg);
                if (!flight.Landed) continue;
                if (!flight.CrossesNetLegally(court, cfg, rules.NetClearance)) continue;
                if (!court.IsInCourt(flight.LandingPosition)) continue;
                if (court.SideOf(flight.LandingPosition) != -serverSide) continue;

                shot.Found = true;
                shot.Contact = contact;
                shot.Target = target;
                shot.Solution = sol;
                shot.Flight = flight;
                return shot;
            }
            return shot;
        }
    }
}