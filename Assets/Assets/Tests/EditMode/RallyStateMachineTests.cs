using NUnit.Framework;
using BenchToBanner.Match;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class RallyStateMachineTests
    {
        // Side -1 serves. Players 1.. on side -1, 11.. on side +1.
        private static RallyStateMachine Served()
        {
            RallyStateMachine m = new RallyStateMachine(-1, 1);
            Assert.IsTrue(m.Fire(RallyEvent.ServeHit(-1, 1)));
            return m;
        }

        // ---------------------------------------------------------------- table (white box)
        [Test]
        public void Table_HasExactly31LegalPairs_AndPointOverOnlyAllowsNextOrEnd()
        {
            int n = 0;
            foreach (RallyState s in System.Enum.GetValues(typeof(RallyState)))
                foreach (RallyTrigger t in System.Enum.GetValues(typeof(RallyTrigger)))
                    if (RallyStateMachine.IsLegal(s, t)) n++;
            Assert.AreEqual(31, n);
            Assert.IsFalse(RallyStateMachine.IsLegal(RallyState.PointOver, RallyTrigger.Touch));
            Assert.IsTrue(RallyStateMachine.IsLegal(RallyState.PointOver, RallyTrigger.NextRally));
            Assert.IsFalse(RallyStateMachine.IsLegal(RallyState.MatchOver, RallyTrigger.NextRally));
        }

        [Test]
        public void Illegal_Pair_IsRefused_WithNoChange()
        {
            RallyStateMachine m = new RallyStateMachine(-1, 1);
            ulong fp = m.Fingerprint;
            Assert.IsFalse(m.Fire(RallyEvent.Touch(1, 11)));
            Assert.AreEqual(RallyState.Ready, m.State);
            Assert.AreEqual(fp, m.Fingerprint);
            Assert.AreEqual(0, m.Log.Count);
            Assert.AreEqual(1, m.RejectCount);
        }

        // ---------------------------------------------------------------- serve
        [Test]
        public void Serve_ThenReceive_Set_Attack_Flow()
        {
            RallyStateMachine m = Served();
            Assert.AreEqual(RallyState.Serve, m.State);
            Assert.IsTrue(m.Fire(RallyEvent.Touch(1, 11)));
            Assert.AreEqual(RallyState.Receive, m.State);
            Assert.IsTrue(m.Fire(RallyEvent.Touch(1, 12)));
            Assert.AreEqual(RallyState.Set, m.State);
            Assert.IsTrue(m.Fire(RallyEvent.Touch(1, 13, sendsOver: true)));
            Assert.AreEqual(RallyState.Attack, m.State);
            Assert.IsTrue(m.Fire(RallyEvent.Touch(-1, 2)));
            Assert.AreEqual(RallyState.Defend, m.State);
        }

        [Test]
        public void Serve_WrongSide_Refused_AndWrongServer_IsFault()
        {
            RallyStateMachine m = new RallyStateMachine(-1, 1);
            Assert.IsFalse(m.Fire(RallyEvent.ServeHit(1, 11)));
            Assert.AreEqual(RallyState.Ready, m.State);
            Assert.IsTrue(m.Fire(RallyEvent.ServeHit(-1, 5)));
            Assert.AreEqual(RallyState.PointOver, m.State);
            Assert.AreEqual(FaultKind.WrongServer, m.LastResult.Fault);
            Assert.AreEqual(1, m.LastResult.WinnerSide);
        }

        [Test]
        public void ServingSide_CannotTouchBallAfterServe_Refused()
        {
            RallyStateMachine m = Served();
            ulong fp = m.Fingerprint;
            Assert.IsFalse(m.Fire(RallyEvent.Touch(-1, 2)));
            Assert.AreEqual(RejectReason.WrongSide, m.LastReject);
            Assert.AreEqual(fp, m.Fingerprint);
            Assert.AreEqual(RallyState.Serve, m.State);
        }

        [Test]
        public void Serve_Ace_Out_Net()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Landed(1, true));
            Assert.AreEqual(RallyEndReason.ServeAce, m.LastResult.Reason);
            Assert.AreEqual(-1, m.LastResult.WinnerSide);

            m = Served();
            m.Fire(RallyEvent.Landed(1, false));
            Assert.AreEqual(RallyEndReason.ServeOut, m.LastResult.Reason);
            Assert.AreEqual(1, m.LastResult.WinnerSide);

            m = Served();
            m.Fire(RallyEvent.NetHit());
            Assert.AreEqual(RallyEndReason.ServeNet, m.LastResult.Reason);
            Assert.AreEqual(1, m.LastResult.WinnerSide);

            m = Served();
            m.Fire(RallyEvent.Landed(-1, true));   // never crossed
            Assert.AreEqual(RallyEndReason.ServeNet, m.LastResult.Reason);
        }

        // ---------------------------------------------------------------- touches
        [Test]
        public void FourthTouch_IsFault()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13));
            m.Fire(RallyEvent.Touch(1, 14));
            Assert.AreEqual(RallyState.PointOver, m.State);
            Assert.AreEqual(FaultKind.FourTouches, m.LastResult.Fault);
            Assert.AreEqual(-1, m.LastResult.WinnerSide);
        }

        [Test]
        public void ThirdTouch_Allowed()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13));
            Assert.AreEqual(RallyState.Set, m.State);
            Assert.AreEqual(0, m.TouchesRemaining);
        }

        [Test]
        public void SamePlayerTwice_IsDoubleContact()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 11));
            Assert.AreEqual(FaultKind.DoubleContact, m.LastResult.Fault);
            Assert.AreEqual(-1, m.LastResult.WinnerSide);
        }

        [Test]
        public void TouchOnWrongSide_Refused_NoChange()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            ulong fp = m.Fingerprint;
            Assert.IsFalse(m.Fire(RallyEvent.Touch(-1, 2)));   // ball has not crossed
            Assert.AreEqual(fp, m.Fingerprint);
            Assert.AreEqual(1, m.TouchCount);
            Assert.AreEqual(RallyReject(m), RejectReason.WrongSide);
        }

        private static RejectReason RallyReject(RallyStateMachine m) { return m.LastReject; }

        [Test]
        public void SameSideTouch_AfterAttack_Refused()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11, sendsOver: true));
            Assert.AreEqual(RallyState.Attack, m.State);
            Assert.IsFalse(m.Fire(RallyEvent.Touch(1, 12)));
        }

        [Test]
        public void NewSide_ResetsCounter_AndAllowsSamePlayerIdLater()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11, sendsOver: true));
            m.Fire(RallyEvent.Touch(-1, 2, sendsOver: true));
            Assert.AreEqual(RallyState.Attack, m.State);
            Assert.AreEqual(1, m.TouchCount);
            Assert.IsTrue(m.Fire(RallyEvent.Touch(1, 12)));
            Assert.AreEqual(RallyState.Defend, m.State);
        }

        [Test]
        public void BackRowAttack_FromInFrontOfLine_IsFault_ButBehindLineIsFine()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13, sendsOver: true, attackHit: true, backRow: true, takeoffInFront: true));
            Assert.AreEqual(FaultKind.BackRowAttack, m.LastResult.Fault);

            m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13, sendsOver: true, attackHit: true, backRow: true, takeoffInFront: false));
            Assert.AreEqual(RallyState.Attack, m.State);
        }

        // ---------------------------------------------------------------- blocks
        [Test]
        public void Block_DoesNotCountAsTouch_AndStartsFreshPossession()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13, sendsOver: true));
            Assert.IsTrue(m.Fire(RallyEvent.Block(-1, 2)));
            Assert.AreEqual(RallyState.Block, m.State);
            Assert.AreEqual(0, m.TouchCount);
            Assert.AreEqual(3, m.TouchesRemaining);
            // blocker's team may play the ball: first touch is not a double contact for the blocker
            Assert.IsTrue(m.Fire(RallyEvent.Touch(-1, 2)));
            Assert.AreEqual(RallyState.Defend, m.State);
            Assert.AreEqual(1, m.TouchCount);
        }

        [Test]
        public void Block_CanSendBallBackToAttackers()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11, sendsOver: true));
            m.Fire(RallyEvent.Block(-1, 2));
            Assert.IsTrue(m.Fire(RallyEvent.Touch(1, 12)));   // ball came back over to the attackers' side
            Assert.AreEqual(1, m.TouchCount);
        }

        [Test]
        public void BlockedServe_IsFault_BackRowBlock_IsFault()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Block(1, 11));
            Assert.AreEqual(FaultKind.BlockedServe, m.LastResult.Fault);
            Assert.AreEqual(-1, m.LastResult.WinnerSide);

            m = Served();
            m.Fire(RallyEvent.Touch(1, 11, sendsOver: true));
            m.Fire(RallyEvent.Block(-1, 2, backRow: true));
            Assert.AreEqual(FaultKind.BackRowBlock, m.LastResult.Fault);
            Assert.AreEqual(1, m.LastResult.WinnerSide);
        }

        [Test]
        public void SecondBlocker_SameTeam_Allowed_OtherTeamRefused()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11, sendsOver: true));
            m.Fire(RallyEvent.Block(-1, 2));
            Assert.IsTrue(m.Fire(RallyEvent.Block(-1, 3)));
            Assert.IsFalse(m.Fire(RallyEvent.Block(1, 12)));
        }

        // ---------------------------------------------------------------- landings and net
        [Test]
        public void Landing_InCourt_LosesForThatSide_OutLosesForLastToucher()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11, sendsOver: true));
            m.Fire(RallyEvent.Landed(-1, true));
            Assert.AreEqual(RallyEndReason.BallLandedIn, m.LastResult.Reason);
            Assert.AreEqual(1, m.LastResult.WinnerSide);

            m = Served();
            m.Fire(RallyEvent.Touch(1, 11, sendsOver: true));
            m.Fire(RallyEvent.Landed(-1, false));
            Assert.AreEqual(RallyEndReason.BallOut, m.LastResult.Reason);
            Assert.AreEqual(-1, m.LastResult.WinnerSide);   // side +1 hit it out
            Assert.AreEqual(11, m.LastResult.Player);
        }

        [Test]
        public void NetBall_LosesForLastToucher()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13, sendsOver: true));
            m.Fire(RallyEvent.NetHit());
            Assert.AreEqual(RallyEndReason.NetBall, m.LastResult.Reason);
            Assert.AreEqual(-1, m.LastResult.WinnerSide);
        }

        // ---------------------------------------------------------------- faults
        [Test]
        public void ServiceFault_OnlyInReady_RallyFault_NotInReady()
        {
            RallyStateMachine m = new RallyStateMachine(-1, 1);
            Assert.IsFalse(m.Fire(RallyEvent.FaultCalled(FaultKind.NetTouch, -1)));
            Assert.IsTrue(m.Fire(RallyEvent.FaultCalled(FaultKind.FootFault, -1, 1)));
            Assert.AreEqual(1, m.LastResult.WinnerSide);

            m = Served();
            Assert.IsFalse(m.Fire(RallyEvent.FaultCalled(FaultKind.Overlap, -1)));
            Assert.IsTrue(m.Fire(RallyEvent.FaultCalled(FaultKind.NetTouch, 1, 11)));
            Assert.AreEqual(-1, m.LastResult.WinnerSide);
            Assert.IsFalse(m.Fire(RallyEvent.FaultCalled(FaultKind.None, 1)));
        }

        // ---------------------------------------------------------------- after the point
        [Test]
        public void PointOver_RefusesEverythingButNextRally()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Landed(1, true));
            Assert.IsFalse(m.Fire(RallyEvent.Touch(1, 11)));
            Assert.IsFalse(m.Fire(RallyEvent.Landed(1, true)));
            Assert.IsTrue(m.Fire(RallyEvent.NextRally(-1, 1)));
            Assert.AreEqual(RallyState.Ready, m.State);
            Assert.AreEqual(0, m.Touches.Count);
            Assert.IsTrue(m.Fire(RallyEvent.ServeHit(-1, 1)));
        }

        [Test]
        public void Constructor_RejectsBadSide()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new RallyStateMachine(0));
        }

        [Test]
        public void TouchLog_RecordsKinds_AndQualityHookStaysZero()
        {
            RallyStateMachine m = Served();
            m.Fire(RallyEvent.Touch(1, 11));
            m.Fire(RallyEvent.Touch(1, 12));
            m.Fire(RallyEvent.Touch(1, 13, sendsOver: true));
            Assert.AreEqual(4, m.Touches.Count);
            Assert.AreEqual(TouchKind.Serve, m.Touches[0].Kind);
            Assert.AreEqual(TouchKind.Receive, m.Touches[1].Kind);
            Assert.AreEqual(TouchKind.Set, m.Touches[2].Kind);
            Assert.AreEqual(TouchKind.Attack, m.Touches[3].Kind);
            Assert.AreEqual(0, m.Touches[3].Quality);
        }

        [Test]
        public void SameEvents_SameFingerprint_DifferentEvents_DifferentFingerprint()
        {
            RallyStateMachine a = Served(), b = Served(), c = Served();
            a.Fire(RallyEvent.Touch(1, 11)); b.Fire(RallyEvent.Touch(1, 11)); c.Fire(RallyEvent.Touch(1, 12));
            Assert.AreEqual(a.Fingerprint, b.Fingerprint);
            Assert.IsTrue(a.Fingerprint != c.Fingerprint);
        }

        [Test]
        public void ManyRandomEvents_NeverBreakInvariants()
        {
            DeterministicRng rng = new DeterministicRng(7);
            for (int run = 0; run < 200; run++)
            {
                RallyStateMachine m = new RallyStateMachine(-1, -1);
                for (int i = 0; i < 40; i++)
                {
                    int side = rng.NextDouble() < 0.5 ? -1 : 1;
                    int k = (int)(rng.NextDouble() * 6);
                    RallyEvent e;
                    switch (k)
                    {
                        case 0: e = RallyEvent.ServeHit(side, side * 3); break;
                        case 1: e = RallyEvent.Touch(side, (int)(rng.NextDouble() * 6) + (side > 0 ? 10 : 0), rng.NextDouble() < 0.3); break;
                        case 2: e = RallyEvent.Block(side, 2); break;
                        case 3: e = RallyEvent.Landed(side, rng.NextDouble() < 0.7); break;
                        case 4: e = RallyEvent.NetHit(); break;
                        default: e = RallyEvent.NextRally(side); break;
                    }
                    ulong before = m.Fingerprint; int logBefore = m.Log.Count;
                    bool ok = m.Fire(e);
                    if (!ok) { Assert.AreEqual(before, m.Fingerprint); Assert.AreEqual(logBefore, m.Log.Count); }
                    Assert.IsTrue(m.TouchCount <= 4);
                    if (m.State == RallyState.PointOver) Assert.IsTrue(m.LastResult.WinnerSide == -m.LastResult.LoserSide);
                }
            }
        }
    }
}