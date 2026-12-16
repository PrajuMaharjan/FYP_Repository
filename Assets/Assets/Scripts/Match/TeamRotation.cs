using System;

namespace BenchToBanner.Match
{
    /// <summary>
    /// One team's six players in rotation order. Positions are the FIVB numbers:
    /// 1 = right back (server), 2 = right front, 3 = centre front, 4 = left front, 5 = left back, 6 = centre back.
    /// Rotation is clockwise: 2 -> 1, 3 -> 2, 4 -> 3, 5 -> 4, 6 -> 5, 1 -> 6. Slot index = position - 1.
    /// A team rotates only when it wins the serve back (side-out).
    /// </summary>
    public sealed class TeamRotation
    {
        private readonly int[] _slots = new int[6];

        public int Rotations { get; private set; }

        public TeamRotation(int[] playersInPositionOrder)
        {
            if (playersInPositionOrder == null || playersInPositionOrder.Length != 6)
                throw new ArgumentException("need exactly six players", "playersInPositionOrder");
            for (int i = 0; i < 6; i++)
                for (int j = i + 1; j < 6; j++)
                    if (playersInPositionOrder[i] == playersInPositionOrder[j])
                        throw new ArgumentException("players must be distinct", "playersInPositionOrder");
            Array.Copy(playersInPositionOrder, _slots, 6);
        }

        /// <summary>Player id standing in FIVB position 1-6.</summary>
        public int PlayerAt(int position)
        {
            if (position < 1 || position > 6) throw new ArgumentOutOfRangeException("position");
            return _slots[position - 1];
        }

        public int Server { get { return _slots[0]; } }

        /// <summary>FIVB position (1-6) of a player, or -1 if not on court.</summary>
        public int PositionOf(int player)
        {
            for (int i = 0; i < 6; i++) if (_slots[i] == player) return i + 1;
            return -1;
        }

        public bool IsFrontRow(int player)
        {
            int p = PositionOf(player);
            return p >= 2 && p <= 4;
        }

        public bool IsBackRow(int player)
        {
            int p = PositionOf(player);
            return p == 1 || p == 5 || p == 6;
        }

        /// <summary>Clockwise rotation: the player in 2 moves to 1, and the old server goes to 6.</summary>
        public void Rotate()
        {
            int first = _slots[0];
            _slots[0] = _slots[1];   // 2 -> 1
            _slots[1] = _slots[2];   // 3 -> 2
            _slots[2] = _slots[3];   // 4 -> 3
            _slots[3] = _slots[4];   // 5 -> 4
            _slots[4] = _slots[5];   // 6 -> 5
            _slots[5] = first;       // 1 -> 6
            Rotations = (Rotations + 1) % 6;
        }

        public int[] Snapshot()
        {
            return (int[])_slots.Clone();
        }

        /// <summary>
        /// Overlap check at the moment of service. Each back player must be behind (further from the net than) the front player
        /// in the same column, and within each row the left/centre/right order must hold. The server is exempt.
        /// Coordinates: X is length with the net at 0, Z is width. Rightness = side * z, depth = |x|.
        /// </summary>
        public bool IsLegalAtService(Func<int, double> xOfPlayer, Func<int, double> zOfPlayer, int side)
        {
            int server = Server;
            // front vs back in the same column: back must be strictly deeper
            int[,] pairs = { { 2, 1 }, { 3, 6 }, { 4, 5 } };
            for (int i = 0; i < 3; i++)
            {
                int front = _slots[pairs[i, 0] - 1];
                int back = _slots[pairs[i, 1] - 1];
                if (front == server || back == server) continue;
                if (Math.Abs(xOfPlayer(back)) < Math.Abs(xOfPlayer(front))) return false;
            }
            // lateral order inside each row: right > centre > left
            if (!OrderOk(new[] { 4, 3, 2 }, zOfPlayer, side, server)) return false;
            if (!OrderOk(new[] { 5, 6, 1 }, zOfPlayer, side, server)) return false;
            return true;
        }

        private bool OrderOk(int[] leftToRight, Func<int, double> z, int side, int server)
        {
            for (int i = 0; i < leftToRight.Length - 1; i++)
                for (int j = i + 1; j < leftToRight.Length; j++)
                {
                    int a = _slots[leftToRight[i] - 1];
                    int b = _slots[leftToRight[j] - 1];
                    if (a == server || b == server) continue;
                    if (side * z(a) > side * z(b)) return false;
                }
            return true;
        }
    }
}