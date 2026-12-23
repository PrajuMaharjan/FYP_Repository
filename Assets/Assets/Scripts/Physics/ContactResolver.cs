using System;

namespace BenchToBanner.Physics
{
    public enum ContactFailure
    {
        None,
        /// <summary>The ball is out of the player's reach or height band, or the player is not in the right state (e.g. not in the air for a spike).</summary>
        NotPlayable,
        /// <summary>The player's contact point is not on their own side of the net.</summary>
        WrongSide,
        /// <summary>The launch solver found no way to send the ball there.</summary>
        NoSolution,
        /// <summary>Serve: the server's feet were not behind the end line inside the serving zone.</summary>
        FootFault
    }

    /// <summary>Tuning values for the player's contacts. First-pass numbers for playtests.</summary>
    public sealed class ContactSettings
    {
        /// <summary>Forearm pass: flight time grows from Min to Max as the aim point goes from 0 to FullDistance metres away.</summary>
        public double PassMinFlight = 1.2, PassMaxFlight = 2.2, PassFullDistance = 12.0;
        /// <summary>Dive save: a scrambled dig, so it is always a high, slow ball (long flight) that mostly goes where the aim says.</summary>
        public double DiveMinFlight = 1.6, DiveMaxFlight = 2.2;
        /// <summary>Overhead set: same idea.</summary>
        public double SetMinFlight = 1.2, SetMaxFlight = 1.9, SetFullDistance = 6.0;
        /// <summary>A pass or set may not need a launch faster than this (m/s); other flight times are tried until it does not.</summary>
        public double MaxLaunchSpeed = 25.0;
        /// <summary>Spike speed band (m/s) and the ball-bottom clearance over the tape (m).</summary>
        public double SpikeMinSpeed = 14.0, SpikeMaxSpeed = 30.0, SpikeNetClearance = 0.1;
        /// <summary>How many chord speeds are tried between the fastest and the slowest allowed.</summary>
        public int SpeedSteps = 8;
        /// <summary>The aim point is kept this close to the court (m beyond the lines) so a wild aim cannot send the solver nowhere.</summary>
        public double AimMargin = 2.0;
        /// <summary>The spike aim point is kept at least this far past the net (m).</summary>
        public double SpikeMinAimFromNet = 1.0;
        /// <summary>Contact height of a standing float serve. A jump serve is hit at the hand's height, which must be inside the jump-serve band.</summary>
        public double FloatServeContactY = 2.3;
        /// <summary>Sky ball (underhand): contact height, the flight time tried first (s), and the other flight times tried if that one is not legal.</summary>
        public double SkyBallContactY = 1.1, SkyBallFlight = 3.2;

        public static ContactSettings Default { get { return new ContactSettings(); } }
    }

    public struct ContactResult
    {
        public bool Success;
        public ContactFailure Failure;
        public Vec3d Contact;          // ball centre when struck
        public Vec3d Aim;              // the floor point the shot was aimed at (after clamping)
        public LaunchSolution Solution;
        /// <summary>The ball after the contact, time 0 = contact. The net is already applied: a net ball stops and drops.</summary>
        public TrajectoryResult Flight;
        public bool HitNet;
        /// <summary>The ball is sent over the net (before any net collision). This is the Match layer's SendsOver.</summary>
        public bool SendsOver;
        /// <summary>Sent over and struck above the net tape: the Match layer's IsAttackHit.</summary>
        public bool IsAttackHit;
        /// <summary>The player left the floor in front of the attack line (3 m from the net): the Match layer's TakeoffInFrontOfAttackLine.</summary>
        public bool TakeoffInFrontOfAttackLine;
        /// <summary>Spike or serve: crossed the net legally (over the tape with the clearance and inside the width). False means it was a net or antenna ball.</summary>
        public bool LegalCrossing;
        /// <summary>Sprint 3 hook for pass quality (1-3). Always 0 for now.</summary>
        public int Quality;
    }

    /// <summary>
    /// Turns "the player pressed the button and aimed here" into a ball flight. The aim is a point on the floor chosen by the
    /// player (stick or mouse); the player decides where the ball goes, and the physics tells the truth about whether that works:
    /// an aim that is out stays out, an aim that cannot clear the net becomes a net ball. Nothing here is random.
    ///
    /// Receive and set are arced and aimed by flight time; spike and serve are aimed by speed, taking the fastest shot in the
    /// allowed band that crosses the net legally. No timing grading yet (pass quality is Sprint 3, see ContactResult.Quality).
    /// </summary>
    public static class ContactResolver
    {
        public static ContactResult Touch(PlayerBody body, ContactAction action, Vec3d ball, Vec3d aim, CourtSpec court,
                                          BallPhysicsConfig cfg, ContactSettings s = null)
        {
            if (body == null) throw new ArgumentNullException("body");
            if (s == null) s = ContactSettings.Default;

            ContactResult r = new ContactResult();
            r.Contact = ball;
            if (!body.CanPlay(action, ball)) { r.Failure = ContactFailure.NotPlayable; return r; }
            if (body.Side * ball.X <= 0.0) { r.Failure = ContactFailure.WrongSide; return r; }

            if (action == ContactAction.Spike)
            {
                Vec3d target = ClampAim(aim, -body.Side, s.SpikeMinAimFromNet, court, cfg, s);
                return Fast(body, ball, target, s.SpikeMinSpeed, s.SpikeMaxSpeed, s.SpikeNetClearance, court, cfg, s);
            }

            Vec3d tgt = ClampAim(aim, 0, 0.0, court, cfg, s);
            double dist = PlayerAgent.Distance2D(ball, tgt);
            double minT, maxT, full;
            if (action == ContactAction.Set) { minT = s.SetMinFlight; maxT = s.SetMaxFlight; full = s.SetFullDistance; }
            else if (action == ContactAction.Dive) { minT = s.DiveMinFlight; maxT = s.DiveMaxFlight; full = s.PassFullDistance; }
            else { minT = s.PassMinFlight; maxT = s.PassMaxFlight; full = s.PassFullDistance; }
            double f = full > 0.0 ? Math.Min(1.0, dist / full) : 1.0;
            double t = minT + (maxT - minT) * f;

            LaunchSolution sol = default(LaunchSolution);
            bool ok = false;
            // If the launch would be too fast, try other flight times (a flatter or a higher arc can need less speed).
            double[] tries = { 1.0, 0.85, 1.15, 0.7, 1.3 };
            for (int attempt = 0; attempt < tries.Length && !ok; attempt++)
            {
                sol = LaunchSolver.SolveByFlightTime(ball, tgt, t * tries[attempt], cfg);
                ok = sol.Converged && sol.Speed <= s.MaxLaunchSpeed;
            }
            if (!ok) { r.Failure = ContactFailure.NoSolution; r.Aim = tgt; return r; }
            return Finish(body, r, ball, tgt, sol, court, cfg, 0.0);
        }

        /// <summary>
        /// The serve. <paramref name="kind"/> is Float (standing, on the floor) or Jump (the server must be in the air).
        /// A server whose feet are not behind the end line inside the serving zone (at takeoff for a jump serve) has committed a foot fault.
        /// </summary>
        public static ContactResult Serve(PlayerBody body, ServeKind kind, Vec3d aim, CourtSpec court, BallPhysicsConfig cfg,
                                          ContactSettings s = null)
        {
            if (body == null) throw new ArgumentNullException("body");
            if (s == null) s = ContactSettings.Default;
            ServeRules rules = ServeRules.For(kind);

            ContactResult r = new ContactResult();
            if (kind == ServeKind.Jump ? !body.IsAirborne : body.IsAirborne) { r.Failure = ContactFailure.NotPlayable; return r; }

            Vec3d feet = body.IsAirborne ? body.TakeoffPosition : body.Position;
            if (body.Side * feet.X < court.HalfLength || Math.Abs(feet.Z) > rules.ServeZoneHalfWidth)
            {
                r.Failure = ContactFailure.FootFault;
                return r;
            }

            if (kind == ServeKind.SkyBall) return SkyBallServe(body, aim, rules, court, cfg, s);

            double y = kind == ServeKind.Jump ? body.HandHeight : s.FloatServeContactY;
            if (y < rules.MinContactHeight || y > rules.MaxContactHeight) { r.Failure = ContactFailure.NotPlayable; return r; }   // too early or late in the jump
            Vec3d contact = new Vec3d(body.Position.X, y, body.Position.Z);
            r.Contact = contact;
            Vec3d target = ClampAim(aim, -body.Side, rules.MinTargetDistanceFromNet, court, cfg, s);
            return Fast(body, contact, target, rules.MinSpeed, rules.MaxSpeed, rules.NetClearance, court, cfg, s);
        }

        // Underhand sky ball: hit low and lofted very high, aimed by flight time so it drops almost straight down. Standing only.
        private static ContactResult SkyBallServe(PlayerBody body, Vec3d aim, ServeRules rules, CourtSpec court, BallPhysicsConfig cfg, ContactSettings s)
        {
            ContactResult r = new ContactResult();
            double y = s.SkyBallContactY;
            if (y < rules.MinContactHeight || y > rules.MaxContactHeight) { r.Failure = ContactFailure.NotPlayable; return r; }
            Vec3d contact = new Vec3d(body.Position.X, y, body.Position.Z);
            r.Contact = contact;
            Vec3d target = ClampAim(aim, -body.Side, rules.MinTargetDistanceFromNet, court, cfg, s);
            r.Aim = target;
            double[] tries = { 1.0, 0.9, 1.1, 0.8, 1.2 };
            for (int i = 0; i < tries.Length; i++)
            {
                LaunchSolution sol = LaunchSolver.SolveByFlightTime(contact, target, s.SkyBallFlight * tries[i], cfg);
                if (!sol.Converged || sol.Speed < rules.MinSpeed * 0.5 || sol.Speed > rules.MaxSpeed) continue;
                TrajectoryResult raw = TrajectorySimulator.Simulate(contact, sol.Velocity, cfg);
                if (!raw.Landed || !raw.CrossesNetLegally(court, cfg, rules.NetClearance)) continue;
                return Finish(body, r, contact, target, sol, court, cfg, rules.NetClearance);
            }
            // nothing legal: play the first solved flight and let the net tell the truth
            LaunchSolution last = LaunchSolver.SolveByFlightTime(contact, target, s.SkyBallFlight, cfg);
            if (!last.Converged) { r.Failure = ContactFailure.NoSolution; return r; }
            return Finish(body, r, contact, target, last, court, cfg, rules.NetClearance);
        }

        // The aim point: on the floor, kept near the court. If side is not 0 it is forced onto that side, at least minFromNet from the net.
        private static Vec3d ClampAim(Vec3d aim, int side, double minFromNet, CourtSpec court, BallPhysicsConfig cfg, ContactSettings s)
        {
            double xMax = court.HalfLength + s.AimMargin;
            double zMax = court.HalfWidth + s.AimMargin;
            double x = Math.Max(-xMax, Math.Min(xMax, aim.X));
            double z = Math.Max(-zMax, Math.Min(zMax, aim.Z));
            if (side != 0)
            {
                double d = side * x;
                if (d < minFromNet) d = minFromNet;
                x = side * d;
            }
            return new Vec3d(x, cfg.Radius, z);
        }

        // Fastest legal shot: try chord speeds from the fast end of the band down; take the first that converges, stays in the
        // speed band and crosses the net legally (the aim is already forced onto the far side). If none is legal, play the fastest solved shot
        // anyway, and let the net tell the truth.
        private static ContactResult Fast(PlayerBody body, Vec3d contact, Vec3d target, double minSpeed, double maxSpeed, double clearance,
                                          CourtSpec court, BallPhysicsConfig cfg, ContactSettings s)
        {
            ContactResult r = new ContactResult();
            r.Contact = contact;
            r.Aim = target;

            double hi = maxSpeed * 0.9, lo = minSpeed * 0.85;
            int steps = Math.Max(2, s.SpeedSteps);
            bool haveFallback = false;
            LaunchSolution fallback = default(LaunchSolution);
            for (int i = 0; i < steps; i++)
            {
                double chord = hi + (lo - hi) * i / (steps - 1);
                LaunchSolution sol = LaunchSolver.SolveByChordSpeed(contact, target, chord, cfg);
                if (!sol.Converged) continue;
                if (sol.Speed < minSpeed || sol.Speed > maxSpeed) continue;
                if (!haveFallback) { fallback = sol; haveFallback = true; }
                TrajectoryResult raw = TrajectorySimulator.Simulate(contact, sol.Velocity, cfg);
                if (!raw.Landed) continue;
                if (!raw.CrossesNetLegally(court, cfg, clearance)) continue;
                return Finish(body, r, contact, target, sol, court, cfg, clearance);
            }
            if (!haveFallback) { r.Failure = ContactFailure.NoSolution; return r; }
            return Finish(body, r, contact, target, fallback, court, cfg, clearance);
        }

        private static ContactResult Finish(PlayerBody body, ContactResult r, Vec3d contact, Vec3d target, LaunchSolution sol,
                                            CourtSpec court, BallPhysicsConfig cfg, double clearance)
        {
            TrajectoryResult raw = TrajectorySimulator.Simulate(contact, sol.Velocity, cfg);
            bool hit;
            r.Success = true;
            r.Failure = ContactFailure.None;
            r.Contact = contact;
            r.Aim = target;
            r.Solution = sol;
            r.Flight = NetCollision.Apply(raw, court, cfg, out hit);
            r.HitNet = hit;
            r.SendsOver = raw.CrossedNet;
            r.IsAttackHit = r.SendsOver && contact.Y > court.NetHeight;
            r.LegalCrossing = raw.CrossesNetLegally(court, cfg, clearance);
            r.TakeoffInFrontOfAttackLine = body.IsAirborne && Math.Abs(body.TakeoffPosition.X) < CourtSpec.AttackLine;
            r.Quality = 0;
            return r;
        }
    }
}