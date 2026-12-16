using System;
using BenchToBanner.Physics;

namespace BenchToBanner.AI
{
    /// <summary>Which layout a team stands in.</summary>
    public enum FormationPhase
    {
        /// <summary>The team is about to receive the serve: five spread out to pass, front row close to the net.</summary>
        ServeReceive,
        /// <summary>The team is serving (all but the server) or defending: front row up at the net to block, back row deep to dig.</summary>
        Defence
    }

    /// <summary>
    /// Where each of the six positions stands. Positions are the FIVB numbers (1 right back ... 6 centre back, see TeamRotation).
    /// A spot is a floor point (Y = 0) for a team on <c>side</c>; "right" is the team's own right hand (rightness = side * z).
    /// Every layout here is overlap-legal at the moment of service (back players deeper than the front player in their column,
    /// left/centre/right order kept in each row), which the tests check for all six rotations.
    /// Placeholder tactics: one fixed layout per phase, to be tuned in playtests.
    /// </summary>
    public static class Formation
    {
        // distance from the net (m) and rightness (m, positive = team's right) for positions 1..6
        private static readonly double[] ReceiveDepth = { 6.5, 2.5, 2.0, 3.0, 6.5, 7.0 };
        private static readonly double[] ReceiveRight = { 3.0, 3.0, 0.0, -3.0, -3.0, 0.0 };
        private static readonly double[] DefenceDepth = { 6.0, 1.0, 1.0, 1.0, 6.0, 6.5 };
        private static readonly double[] DefenceRight = { 3.0, 3.0, 0.0, -3.0, -3.0, 0.0 };

        /// <summary>The spot for a FIVB position (1-6) in a phase.</summary>
        public static Vec3d Spot(int side, int position, FormationPhase phase)
        {
            CheckSide(side);
            if (position < 1 || position > 6) throw new ArgumentOutOfRangeException("position");
            double[] depth = phase == FormationPhase.ServeReceive ? ReceiveDepth : DefenceDepth;
            double[] right = phase == FormationPhase.ServeReceive ? ReceiveRight : DefenceRight;
            return Make(side, depth[position - 1], right[position - 1]);
        }

        /// <summary>Where the server stands to serve: behind the end line, towards the right of the serving zone.</summary>
        public static Vec3d ServerSpot(int side)
        {
            CheckSide(side);
            return Make(side, 10.0, 2.5);
        }

        /// <summary>Where the setter waits to set: close to the net, between the middle and the right (position 2/3 area).</summary>
        public static Vec3d SetterSpot(int side)
        {
            CheckSide(side);
            return Make(side, 1.5, 1.5);
        }

        /// <summary>Where an attacker waits behind the attack line to start the approach. hand: -1 = left side, 0 = middle, +1 = right side.</summary>
        public static Vec3d ApproachSpot(int side, int hand)
        {
            CheckSide(side);
            if (hand < -1 || hand > 1) throw new ArgumentOutOfRangeException("hand");
            return Make(side, 4.0, hand * 3.5);
        }

        private static Vec3d Make(int side, double depth, double right)
        {
            return new Vec3d(side * depth, 0.0, side * right);
        }

        private static void CheckSide(int side)
        {
            if (side != -1 && side != 1) throw new ArgumentOutOfRangeException("side", "must be -1 or +1");
        }
    }
}