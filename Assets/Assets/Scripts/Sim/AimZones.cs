using System;
using BenchToBanner.AI;
using BenchToBanner.Physics;

namespace BenchToBanner.Sim
{
    /// <summary>
    /// Aiming with a direction (arrow keys or a stick) instead of a free point. Seen from behind your player:
    /// up = the back of the court, down = the front (short), left and right as you see them; no direction = the middle.
    ///   up-left  = back left   up = back middle   up-right  = back right
    ///   left     = mid left    (none) = middle    right     = mid right
    ///   down-left= front left  down = front middle down-right = front right
    /// lateral and depth are -1, 0 or +1. No engine types.
    /// </summary>
    public static class AimZones
    {
        /// <summary>Distance past the net (m) of the front, middle and back zones on the opponent's court.</summary>
        public const double FrontDepth = 3.0, MiddleDepth = 5.5, BackDepth = 7.5;
        /// <summary>Sideways distance (m) from the court's centre line of the left and right zones.</summary>
        public const double SideOffset = 2.7;
        /// <summary>How far from the net (m) a set is aimed so that the hitter meets it at the net.</summary>
        public const double SetDepth = 1.3;

        /// <summary>Where a serve or an attack lands. side is the side of the player who hits (-1 or +1).</summary>
        public static Vec3d Opponent(int side, int lateral, int depth)
        {
            CheckSide(side); CheckDir(lateral); CheckDir(depth);
            double d = depth > 0 ? BackDepth : (depth < 0 ? FrontDepth : MiddleDepth);
            // "right" as the player sees it is side * z (the world is left-handed)
            return new Vec3d(-side * d, 0.0, side * lateral * SideOffset);
        }

        /// <summary>Where a set is aimed: over the left, middle or right hitter's approach spot, just off the net.</summary>
        public static Vec3d SetTarget(int side, int lateral)
        {
            CheckSide(side); CheckDir(lateral);
            Vec3d spot = Formation.ApproachSpot(side, lateral);
            return new Vec3d(side * SetDepth, 0.0, spot.Z);
        }

        /// <summary>The rotation position (2, 3 or 4) of the front-row hitter on a given hand.</summary>
        public static int HitterPosition(int lateral)
        {
            CheckDir(lateral);
            return lateral < 0 ? 4 : (lateral > 0 ? 2 : 3);
        }

        private static void CheckSide(int side) { if (side != -1 && side != 1) throw new ArgumentOutOfRangeException("side"); }
        private static void CheckDir(int d) { if (d < -1 || d > 1) throw new ArgumentOutOfRangeException("direction", "must be -1, 0 or +1"); }
    }
}