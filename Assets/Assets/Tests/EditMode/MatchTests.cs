using NUnit.Framework;
using BenchToBanner.Match;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class MatchScoreTests
    {
        private static void Give(MatchScore s, int team, int n) { for (int i = 0; i < n; i++) s.AddPoint(team); }

        [Test]
        public void Set_Ends_At25_WithLeadOf2()
        {
            MatchScore s = new MatchScore();
            Give(s, 0, 24);
            Assert.AreEqual(0, s.Sets(0));
            Assert.IsTrue(s.AddPoint(0));
            Assert.AreEqual(1, s.Sets(0));
            Assert.AreEqual(2, s.CurrentSet);
            Assert.AreEqual(0, s.Points(0));
        }

        [Test]
        public void At24All_NeedsTwoClear()
        {
            MatchScore s = new MatchScore();
            for (int i = 0; i < 24; i++) { s.AddPoint(0); s.AddPoint(1); }
            Assert.IsFalse(s.AddPoint(0));          // 25-24
            Assert.IsFalse(s.AddPoint(1));          // 25-25
            Assert.IsFalse(s.AddPoint(1));          // 25-26
            Assert.IsTrue(s.AddPoint(1));           // 25-27
            Assert.AreEqual(1, s.Sets(1));
        }

        [Test]
        public void At24_23_Leader_DoesNotWinYet_ButAt25_23_Does()
        {
            MatchScore s = new MatchScore();
            Give(s, 1, 23); Give(s, 0, 24);
            Assert.AreEqual(0, s.Sets(0));
            Assert.IsTrue(s.AddPoint(0));           // 25-23
        }

        [Test]
        public void DecidingSet_GoesTo15_WinBy2()
        {
            MatchScore s = new MatchScore();
            for (int i = 0; i < 2; i++) { Give(s, 0, 25); Give(s, 1, 25); }
            Assert.IsTrue(s.IsDecidingSet);
            Assert.AreEqual(15, s.TargetPoints);
            Give(s, 0, 14);
            Assert.IsFalse(s.MatchOver);
            Assert.IsTrue(s.AddPoint(0));
            Assert.IsTrue(s.MatchOver);
            Assert.AreEqual(0, s.MatchWinner);
            Assert.AreEqual(3, s.Sets(0));
        }

        [Test]
        public void DecidingSet_14All_NeedsLead2()
        {
            MatchScore s = new MatchScore();
            for (int i = 0; i < 2; i++) { Give(s, 0, 25); Give(s, 1, 25); }
            for (int i = 0; i < 14; i++) { s.AddPoint(0); s.AddPoint(1); }
            Assert.IsFalse(s.AddPoint(0));
            Assert.IsFalse(s.AddPoint(1));
            Assert.IsFalse(s.AddPoint(1));
            Assert.IsTrue(s.AddPoint(1));
            Assert.AreEqual(1, s.MatchWinner);
        }

        [Test]
        public void MatchEnds_At3Sets_NotBefore()
        {
            MatchScore s = new MatchScore();
            Give(s, 0, 25); Give(s, 0, 25);
            Assert.IsFalse(s.MatchOver);
            Give(s, 0, 25);
            Assert.IsTrue(s.MatchOver);
            Assert.AreEqual(3, s.Sets(0));
            Assert.Throws<System.InvalidOperationException>(() => s.AddPoint(0));
        }

        [Test]
        public void BadTeam_And_EvenBestOf_Throw()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new MatchScore().AddPoint(2));
            Assert.Throws<System.ArgumentException>(() => new MatchScore(4));
        }

        [Test]
        public void DecidingSetSwitch_FiresAt8_OnlyForFirstToReach()
        {
            MatchScore s = new MatchScore();
            for (int i = 0; i < 2; i++) { Give(s, 0, 25); Give(s, 1, 25); }
            Give(s, 0, 7);
            Assert.IsFalse(s.DecidingSetSwitchDue(0));
            s.AddPoint(0);
            Assert.IsTrue(s.DecidingSetSwitchDue(0));
        }
    }

    [TestFixture]
    public class RotationTests
    {
        private static TeamRotation T() { return new TeamRotation(new[] { 1, 2, 3, 4, 5, 6 }); }   // player n starts in position n

        [Test]
        public void Rotate_IsClockwise()
        {
            TeamRotation t = T();
            t.Rotate();
            Assert.AreEqual(2, t.PlayerAt(1));   // 2 -> 1 and serves
            Assert.AreEqual(3, t.PlayerAt(2));
            Assert.AreEqual(4, t.PlayerAt(3));
            Assert.AreEqual(5, t.PlayerAt(4));
            Assert.AreEqual(6, t.PlayerAt(5));
            Assert.AreEqual(1, t.PlayerAt(6));
            Assert.AreEqual(2, t.Server);
        }

        [Test]
        public void SixRotations_ReturnToStart_EveryoneServesOnce()
        {
            TeamRotation t = T();
            bool[] served = new bool[7];
            for (int i = 0; i < 6; i++) { served[t.Server] = true; t.Rotate(); }
            for (int p = 1; p <= 6; p++) Assert.IsTrue(served[p]);
            for (int p = 1; p <= 6; p++) Assert.AreEqual(p, t.PlayerAt(p));
            Assert.AreEqual(0, t.Rotations);
        }

        [Test]
        public void FrontAndBackRow_FollowPosition()
        {
            TeamRotation t = T();
            Assert.IsTrue(t.IsFrontRow(2)); Assert.IsTrue(t.IsFrontRow(3)); Assert.IsTrue(t.IsFrontRow(4));
            Assert.IsTrue(t.IsBackRow(1)); Assert.IsTrue(t.IsBackRow(5)); Assert.IsTrue(t.IsBackRow(6));
            t.Rotate();   // player 5 moves to position 4 (front), player 2 to position 1 (back)
            Assert.IsTrue(t.IsFrontRow(5));
            Assert.IsTrue(t.IsBackRow(2));
            Assert.AreEqual(-1, t.PositionOf(99));
        }

        [Test]
        public void Constructor_Validates()
        {
            Assert.Throws<System.ArgumentException>(() => new TeamRotation(new[] { 1, 2, 3 }));
            Assert.Throws<System.ArgumentException>(() => new TeamRotation(new[] { 1, 2, 3, 4, 5, 5 }));
        }

        // Side +1 team: net at x=0, so depth = |x|. Rightness = side * z.
        private static bool Overlap(TeamRotation t, int side, double[] x, double[] z)
        {
            return t.IsLegalAtService(p => x[p - 1], p => z[p - 1], side);
        }

        // A proper formation for side +1 (players 1..6 in positions 1..6). Right of a +1 team is +z (Unity left-handed).
        private static double[] BaseX() { return new double[] { 8, 2, 2, 2, 8, 8 }; }
        private static double[] BaseZ() { return new double[] { 3, 3, 0, -3, -3, 0 }; }   // pos1 right-back, 2 right-front, 3 centre, 4 left, 5 left-back, 6 centre-back

        [Test]
        public void Overlap_ProperFormation_IsLegal()
        {
            Assert.IsTrue(Overlap(T(), 1, BaseX(), BaseZ()));
        }

        [Test]
        public void Overlap_BackPlayerInFrontOfFrontPlayer_IsIllegal()
        {
            double[] x = BaseX(); x[5] = 1;   // centre back (6) nearer the net than centre front (3)
            Assert.IsFalse(Overlap(T(), 1, x, BaseZ()));
        }

        [Test]
        public void Overlap_LateralOrderBroken_IsIllegal()
        {
            double[] z = BaseZ(); z[3] = 5;   // left front (4) stands right of right front (2)
            Assert.IsFalse(Overlap(T(), 1, BaseX(), z));
        }

        [Test]
        public void Overlap_ServerIsExempt()
        {
            double[] x = BaseX(); x[0] = 1; // server (pos 1) stands in front of player 2, fine
            double[] z = BaseZ(); z[0] = -4;
            Assert.IsTrue(Overlap(T(), 1, x, z));
        }

        [Test]
        public void Overlap_MirrorsForTheOtherSide()
        {
            double[] x = new double[6]; double[] z = new double[6];
            double[] bx = BaseX(), bz = BaseZ();
            for (int i = 0; i < 6; i++) { x[i] = -bx[i]; z[i] = -bz[i]; }   // same formation mirrored onto side -1
            Assert.IsTrue(Overlap(T(), -1, x, z));
            z[3] = -5;   // left front now right of right front when seen from side -1
            Assert.IsFalse(Overlap(T(), -1, x, z));
        }
    }

    [TestFixture]
    public class GameMatchTests
    {
        private static GameMatch M(int first = 0, int bestOf = 5)
        {
            return new GameMatch(new[] { 1, 2, 3, 4, 5, 6 }, new[] { 11, 12, 13, 14, 15, 16 }, first, bestOf);
        }

        private static void ServeAce(GameMatch m)   // serving team wins the rally
        {
            int s = m.SideOfTeam(m.ServingTeam);
            m.Fire(RallyEvent.ServeHit(s, m.ServerId));
            m.Fire(RallyEvent.Landed(-s, true));
            m.Advance();
        }

        private static void ServeOut(GameMatch m)   // receiving team wins the rally
        {
            int s = m.SideOfTeam(m.ServingTeam);
            m.Fire(RallyEvent.ServeHit(s, m.ServerId));
            m.Fire(RallyEvent.Landed(-s, false));
            m.Advance();
        }

        [Test]
        public void Ace_ScoresForServer_NoRotation_ServerKeepsServing()
        {
            GameMatch m = M();
            ServeAce(m);
            Assert.AreEqual(1, m.Score.Points(0));
            Assert.AreEqual(0, m.ServingTeam);
            Assert.AreEqual(0, m.Teams[0].Rotations);
            Assert.AreEqual(1, m.ServerId);
        }

        [Test]
        public void SideOut_ScoresForReceiver_RotatesReceiver_AndTheyServe()
        {
            GameMatch m = M();
            ServeOut(m);
            Assert.AreEqual(1, m.Score.Points(1));
            Assert.AreEqual(1, m.ServingTeam);
            Assert.AreEqual(1, m.Teams[1].Rotations);
            Assert.AreEqual(0, m.Teams[0].Rotations);
            Assert.AreEqual(12, m.ServerId);   // player in position 2 moved to 1
        }

        [Test]
        public void AllRotations_AreOnlyOnSideOut()
        {
            GameMatch m = M();
            ServeAce(m); ServeAce(m); ServeAce(m);
            Assert.AreEqual(0, m.Teams[0].Rotations);
            Assert.AreEqual(0, m.Teams[1].Rotations);
        }

        [Test]
        public void WrongServer_IsFault_PointToOpponent()
        {
            GameMatch m = M();
            int s = m.SideOfTeam(0);
            m.Fire(RallyEvent.ServeHit(s, 2));
            Assert.AreEqual(FaultKind.WrongServer, m.Rally.LastResult.Fault);
            Assert.AreEqual(1, m.Score.Points(1));
        }

        [Test]
        public void SetEnd_SwitchesSides_ResetsRotation_AlternatesFirstServer()
        {
            GameMatch m = M();
            ServeOut(m);   // team 1 rotated once
            for (int i = 0; i < 24; i++) ServeAce(m);   // team 1 serving, gets to 25
            Assert.AreEqual(1, m.Score.Sets(1));
            Assert.AreEqual(2, m.Score.CurrentSet);
            Assert.AreEqual(1, m.SideOfTeam(0));
            Assert.AreEqual(-1, m.SideOfTeam(1));
            Assert.AreEqual(0, m.Teams[1].Rotations);
            Assert.AreEqual(1, m.ServingTeam);       // set 2 starts with the team that did not serve first in set 1
            Assert.AreEqual(Rally(m).ServingSide, m.SideOfTeam(1));
            Assert.AreEqual(RallyState.Ready, Rally(m).State);
        }

        private static RallyStateMachine Rally(GameMatch m) { return m.Rally; }

        [Test]
        public void Match_FullFiveSets_EndsAndStopsAdvancing()
        {
            GameMatch m = M();
            int guard = 0;
            while (!m.IsOver && guard++ < 2000)
            {
                // team 0 always wins the rally, whoever serves
                if (m.ServingTeam == 0) ServeAce(m);
                else { int s = m.SideOfTeam(1); m.Fire(RallyEvent.ServeHit(s, m.ServerId)); m.Fire(RallyEvent.Landed(s, true)); m.Advance(); }
            }
            Assert.IsTrue(m.IsOver);
            Assert.AreEqual(0, m.Winner);
            Assert.AreEqual(3, m.Score.Sets(0));
            Assert.IsFalse(m.Advance());
            Assert.AreEqual(RallyState.MatchOver, m.Rally.State);
        }

        [Test]
        public void DecidingSet_SwitchesSidesAt8_Once()
        {
            GameMatch m = M();
            // win two sets each: alternate set winners by letting the serving team ace
            for (int set = 0; set < 4; set++)
            {
                int winner = set % 2;
                while (m.Score.CurrentSet == set + 1)
                {
                    if (m.ServingTeam == winner) ServeAce(m); else ServeOut(m);
                }
            }
            Assert.IsTrue(m.Score.IsDecidingSet);
            int sideBefore = m.SideOfTeam(0);
            int guard = 0;
            while (m.Score.Points(0) < 8 && m.Score.Points(1) < 8 && guard++ < 100)
            {
                if (m.ServingTeam == 0) ServeAce(m); else ServeOut(m);
            }
            Assert.AreEqual(-sideBefore, m.SideOfTeam(0));
            int after = m.SideOfTeam(0);
            if (m.ServingTeam == 0) ServeAce(m); else ServeOut(m);
            Assert.AreEqual(after, m.SideOfTeam(0));
        }

        [Test]
        public void LastPointWinner_IsTheTeam_EvenWhenSidesJustSwitched()
        {
            GameMatch m = M();
            for (int set = 0; set < 4; set++)
            {
                int winner = set % 2;
                while (m.Score.CurrentSet == set + 1) { if (m.ServingTeam == winner) ServeAce(m); else ServeOut(m); }
            }
            int guard = 0;
            while (m.Score.Points(0) < 8 && m.Score.Points(1) < 8 && guard++ < 100) { if (m.ServingTeam == 0) ServeAce(m); else ServeOut(m); }
            Assert.IsTrue(m.SidesJustSwitched);
            Assert.AreEqual(m.Score.Points(0) == 8 ? 0 : 1, m.LastPointWinner);
        }

        [Test]
        public void SameSeed_Script_GivesIdenticalMatchFingerprint()
        {
            ulong a = RunScript(5), b = RunScript(5), c = RunScript(6);
            Assert.AreEqual(a, b);
            Assert.IsTrue(a != c);
        }

        private static ulong RunScript(ulong seed)
        {
            GameMatch m = M();
            DeterministicRng rng = new DeterministicRng(seed);
            ulong h = 1469598103934665603UL;
            int guard = 0;
            while (!m.IsOver && guard++ < 3000)
            {
                if (rng.NextDouble() < 0.5) ServeAce(m); else ServeOut(m);
                unchecked { h = (h ^ (ulong)(m.Score.Points(0) * 31 + m.Score.Points(1) * 7 + m.Score.Sets(0) * 3 + m.ServingTeam)) * 1099511628211UL; }
            }
            return h;
        }

        [Test]
        public void SharedPlayerIds_Rejected()
        {
            Assert.Throws<System.ArgumentException>(() => new GameMatch(new[] { 1, 2, 3, 4, 5, 6 }, new[] { 6, 7, 8, 9, 10, 11 }));
        }
    }
}