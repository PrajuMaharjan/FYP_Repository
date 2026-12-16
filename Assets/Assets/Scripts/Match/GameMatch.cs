using System;

namespace BenchToBanner.Match
{
    /// <summary>
    /// Ties the rally state machine, scoring and rotation together. Teams are 0 and 1; each is on a court side (-1 or +1)
    /// that swaps between sets (and once in the deciding set when a team reaches 8).
    ///
    /// Usage: Fire() events into the current rally. When the rally ends (Rally.State == PointOver) the point is scored
    /// automatically; call Advance() to set up the next rally (or it reports the match is over).
    /// A team rotates only when it wins a rally while the other team was serving (side-out).
    /// </summary>
    public sealed class GameMatch
    {
        public readonly MatchScore Score;
        public readonly TeamRotation[] Teams = new TeamRotation[2];
        private readonly int[][] _startLineups = new int[2][];
        private readonly int _decidingSetServer;

        public RallyStateMachine Rally { get; private set; }
        public int ServingTeam { get; private set; }
        public int RallyCount { get; private set; }
        public bool SetJustEnded { get; private set; }
        public bool SidesJustSwitched { get; private set; }
        /// <summary>The team (0 or 1) that won the last rally. Use this, not the side: the teams may have changed ends when that point was scored.</summary>
        public int LastPointWinner { get; private set; }
        private int _firstServerOfSet;
        private bool _decidingSwitchDone;
        private bool _scored;
        private readonly int[] _sideOfTeam = { -1, 1 };

        public GameMatch(int[] team0Lineup, int[] team1Lineup, int firstServingTeam = 0, int bestOf = 5, int decidingSetServer = -1)
        {
            if (firstServingTeam != 0 && firstServingTeam != 1) throw new ArgumentOutOfRangeException("firstServingTeam");
            _startLineups[0] = (int[])team0Lineup.Clone();
            _startLineups[1] = (int[])team1Lineup.Clone();
            Teams[0] = new TeamRotation(_startLineups[0]);
            Teams[1] = new TeamRotation(_startLineups[1]);
            for (int a = 0; a < 6; a++)
                for (int b = 0; b < 6; b++)
                    if (team0Lineup[a] == team1Lineup[b]) throw new ArgumentException("a player id appears on both teams");
            Score = new MatchScore(bestOf);
            ServingTeam = firstServingTeam;
            _firstServerOfSet = firstServingTeam;
            _decidingSetServer = decidingSetServer;
            Rally = new RallyStateMachine(_sideOfTeam[ServingTeam], Teams[ServingTeam].Server);
        }

        public int SideOfTeam(int team) { return _sideOfTeam[team]; }
        public int TeamOnSide(int side) { return _sideOfTeam[0] == side ? 0 : 1; }

        public bool IsOver { get { return Score.MatchOver; } }
        public int Winner { get { return Score.MatchWinner; } }

        public bool Fire(RallyEvent e)
        {
            bool accepted = Rally.Fire(e);
            if (accepted && Rally.State == RallyState.PointOver && !_scored) ScorePoint();
            return accepted;
        }

        private void ScorePoint()
        {
            _scored = true;
            RallyCount++;
            SetJustEnded = false;
            SidesJustSwitched = false;
            int winnerTeam = TeamOnSide(Rally.LastResult.WinnerSide);
            LastPointWinner = winnerTeam;
            bool sideOut = winnerTeam != ServingTeam;
            bool setOver = Score.AddPoint(winnerTeam);
            if (sideOut)
            {
                Teams[winnerTeam].Rotate();
                ServingTeam = winnerTeam;
            }
            if (setOver)
            {
                SetJustEnded = true;
                if (!Score.MatchOver) StartNewSet();
            }
            else if (Score.DecidingSetSwitchDue(winnerTeam) && !_decidingSwitchDone)
            {
                _decidingSwitchDone = true;
                SwitchSides();
            }
        }

        private void StartNewSet()
        {
            Teams[0] = new TeamRotation(_startLineups[0]);
            Teams[1] = new TeamRotation(_startLineups[1]);
            SwitchSides();
            _decidingSwitchDone = false;
            if (Score.IsDecidingSet && _decidingSetServer >= 0) _firstServerOfSet = _decidingSetServer;
            else _firstServerOfSet = 1 - _firstServerOfSet;
            ServingTeam = _firstServerOfSet;
        }

        private void SwitchSides()
        {
            _sideOfTeam[0] = -_sideOfTeam[0];
            _sideOfTeam[1] = -_sideOfTeam[1];
            SidesJustSwitched = true;
        }

        /// <summary>Start the next rally. Returns false if the match is over (the machine moves to MatchOver).</summary>
        public bool Advance()
        {
            if (Rally.State != RallyState.PointOver) return false;
            if (Score.MatchOver)
            {
                Rally.Fire(RallyEvent.EndMatch());
                return false;
            }
            _scored = false;
            return Rally.Fire(RallyEvent.NextRally(_sideOfTeam[ServingTeam], Teams[ServingTeam].Server));
        }

        public int ServerId { get { return Teams[ServingTeam].Server; } }

        /// <summary>True if this player is back-row for their team right now.</summary>
        public bool IsBackRow(int team, int player) { return Teams[team].IsBackRow(player); }
    }
}