using BenchToBanner.Physics;

namespace BenchToBanner.Sim
{
    /// <summary>
    /// Turns what the player pressed into what the game does. Space is the action button:
    ///   serving:  click = float serve; hold Space and let go = sky ball; tap Space = jump, then click in the air = jump serve.
    ///   ball on your side, your 1st or 2nd touch: Space plays it (pass or set, or a dive save while diving). The mouse only aims.
    ///   ball on your side, your 3rd touch, ball high: Space jumps, Space again in the air attacks. A low ball is just played.
    ///   ball on the other side: Space jumps (to block, or to start an approach).
    /// No engine types, and the only state is the hold timer, so it can be tested and replayed.
    /// </summary>
    public sealed class HumanControls
    {
        /// <summary>Seconds Space must be held before letting go serves a sky ball instead of jumping.</summary>
        public double SkyBallHoldSeconds = 0.25;
        /// <summary>On a third touch the ball must be at least this high (ball centre, m) for Space to mean jump and attack.</summary>
        public double AttackBallMinY = 1.8;

        private double _held;

        private static int Clamp(int v) { return v < -1 ? -1 : (v > 1 ? 1 : v); }

        public HumanInput Map(MatchSim sim, RawControls raw, double dt)
        {
            if (sim.HumanPlayer < 0) return new HumanInput();
            HumanInput h = new HumanInput();
            h.MoveX = raw.MoveX; h.MoveZ = raw.MoveZ;
            h.AimX = raw.AimX; h.AimZ = raw.AimZ;
            h.UseZone = raw.UseZone; h.ZoneX = Clamp(raw.ZoneX); h.ZoneY = Clamp(raw.ZoneY);
            h.Dive = raw.Dive;

            if (sim.HumanIsServing)
            {
                if (raw.SpaceHeld) _held += dt;
                if (raw.Click) h.Contact = true;
                if (raw.SpaceReleased)
                {
                    if (_held >= SkyBallHoldSeconds) { h.Contact = true; h.SkyBall = true; }
                    else h.Jump = true;
                }
                if (!raw.SpaceHeld) _held = 0.0;
                return h;
            }
            _held = 0.0;

            if (!raw.SpacePressed) return h;
            if (sim.Phase != SimPhase.Live) { h.Jump = true; return h; }

            PlayerBody body = sim.Body(sim.HumanPlayer);
            if (!sim.HumanBallOnOwnSide) { h.Jump = true; return h; }
            if (sim.HumanNextTouch >= 3 && sim.Ball.Position.Y >= AttackBallMinY)
            {
                if (body.IsAirborne) h.Contact = true; else h.Jump = true;
            }
            else h.Contact = true;
            return h;
        }
    }
}