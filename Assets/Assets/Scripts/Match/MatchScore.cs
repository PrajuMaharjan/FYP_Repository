using System;

namespace BenchToBanner.Match
{
    /// <summary>
    /// Rally-point scoring: every rally gives a point to the winner. A set goes to 25 (15 in the deciding set) and must be won by 2.
    /// Best of five sets. Teams are identified by id 0 and 1 (not by court side, which changes between sets).
    /// </summary>
    public sealed class MatchScore
    {
        public const int SetPoints = 25;
        public const int DecidingSetPoints = 15;
        public const int WinBy = 2;

        public readonly int BestOf;
        private readonly int[] _points = new int[2];
        private readonly int[] _sets = new int[2];

        public int CurrentSet { get; private set; }      // 1-based
        public bool MatchOver { get; private set; }
        public int MatchWinner { get; private set; }     // -1 until the match ends
        /// <summary>Set the last call to AddPoint finished (0 if it did not finish one).</summary>
        public int LastSetWinner { get; private set; }
        public bool LastPointEndedSet { get; private set; }

        public MatchScore(int bestOf = 5)
        {
            if (bestOf < 1 || bestOf % 2 == 0) throw new ArgumentException("bestOf must be odd", "bestOf");
            BestOf = bestOf;
            CurrentSet = 1;
            MatchWinner = -1;
            LastSetWinner = -1;
        }

        public int Points(int team) { return _points[Check(team)]; }
        public int Sets(int team) { return _sets[Check(team)]; }

        public int SetsToWin { get { return BestOf / 2 + 1; } }

        public bool IsDecidingSet { get { return CurrentSet == BestOf; } }

        public int TargetPoints { get { return IsDecidingSet ? DecidingSetPoints : SetPoints; } }

        private static int Check(int team)
        {
            if (team != 0 && team != 1) throw new ArgumentOutOfRangeException("team");
            return team;
        }

        /// <summary>Award a rally to a team. Returns true if this point finished the set.</summary>
        public bool AddPoint(int team)
        {
            Check(team);
            if (MatchOver) throw new InvalidOperationException("match is over");
            LastPointEndedSet = false;
            LastSetWinner = -1;
            _points[team]++;
            int mine = _points[team], theirs = _points[1 - team];
            if (mine >= TargetPoints && mine - theirs >= WinBy)
            {
                _sets[team]++;
                LastPointEndedSet = true;
                LastSetWinner = team;
                if (_sets[team] >= SetsToWin)
                {
                    MatchOver = true;
                    MatchWinner = team;
                }
                else
                {
                    CurrentSet++;
                    _points[0] = 0;
                    _points[1] = 0;
                }
                return true;
            }
            return false;
        }

        /// <summary>In the deciding set the teams change ends once the leader reaches 8 points.</summary>
        public bool DecidingSetSwitchDue(int team)
        {
            return IsDecidingSet && _points[Check(team)] == 8 && _points[1 - team] < 8;
        }
    }
}