using System.Collections.Generic;
using NUnit.Framework;

namespace BenchToBanner.Physics.Tests
{
    [TestFixture]
    public class ServeTests
    {
        private static readonly BallPhysicsConfig Cfg = BallPhysicsConfig.Default;
        private static readonly CourtSpec Court = CourtSpec.Men;

        private static ServeShot Plan(int side, ulong seed, ServeKind kind)
        {
            return ServePlanner.Plan(side, Court, Cfg, new DeterministicRng(seed), ServeRules.For(kind));
        }

        // ---------------------------------------------------------------- black box: what a serve must look like

        [Test]
        public void EveryServe_IsLegal_ForBothKinds_BothSides_ManySeeds()
        {
            int found = 0;
            foreach (ServeKind kind in new[] { ServeKind.Float, ServeKind.Jump, ServeKind.SkyBall })
            {
                ServeRules rules = ServeRules.For(kind);
                foreach (int side in new[] { -1, 1 })
                {
                    for (ulong seed = 1; seed <= 60; seed++)
                    {
                        ServeShot s = Plan(side, seed, kind);
                        Assert.IsTrue(s.Found, kind + " side " + side + " seed " + seed + " found no serve");
                        found++;

                        // Contact: behind the end line on the server's side, inside the serving zone, at the right height.
                        Assert.GreaterOrEqual(side * s.Contact.X, Court.HalfLength + rules.MinBehindEndLine - 1e-9);
                        Assert.LessOrEqual(side * s.Contact.X, Court.HalfLength + rules.MaxBehindEndLine + 1e-9);
                        Assert.LessOrEqual(System.Math.Abs(s.Contact.Z), rules.ServeZoneHalfWidth + 1e-9);
                        Assert.GreaterOrEqual(s.Contact.Y, rules.MinContactHeight - 1e-9);
                        Assert.LessOrEqual(s.Contact.Y, rules.MaxContactHeight + 1e-9);

                        // Speed band.
                        Assert.GreaterOrEqual(s.Solution.Speed, rules.MinSpeed - 1e-9);
                        Assert.LessOrEqual(s.Solution.Speed, rules.MaxSpeed + 1e-9);

                        // Legal crossing, lands in the far court.
                        Assert.IsTrue(s.Flight.CrossesNetLegally(Court, Cfg, rules.NetClearance - 1e-9), "serve must clear the net");
                        Assert.IsTrue(Court.IsInCourt(s.Flight.LandingPosition));
                        Assert.AreEqual(-side, Court.SideOf(s.Flight.LandingPosition));

                        // The ball's recorded start is the contact point, travelling towards the net.
                        Assert.IsTrue(s.Flight.Samples[0].Position.BitwiseEquals(s.Contact));
                        Assert.Less(side * s.Solution.Velocity.X, 0.0, "serve must travel towards the net");
                    }
                }
            }
            Assert.AreEqual(360, found);
        }

        [Test]
        public void JumpServes_AreHigherAndFasterThanFloatServes()
        {
            double floatSpeed = 0, jumpSpeed = 0, floatHeight = 0, jumpHeight = 0;
            int n = 40;
            for (ulong seed = 1; seed <= (ulong)n; seed++)
            {
                ServeShot f = Plan(-1, seed, ServeKind.Float);
                ServeShot j = Plan(-1, seed, ServeKind.Jump);
                floatSpeed += f.Solution.Speed; jumpSpeed += j.Solution.Speed;
                floatHeight += f.Contact.Y; jumpHeight += j.Contact.Y;
            }
            Assert.Greater(jumpSpeed / n, floatSpeed / n + 3.0, "jump serves should be clearly faster on average");
            Assert.Greater(jumpHeight / n, floatHeight / n + 0.5, "jump serves are hit from higher up");
        }

        [Test]
        public void SkyBall_IsHitLow_PeaksHigh_AndDropsAlmostVertically()
        {
            ServeRules rules = ServeRules.For(ServeKind.SkyBall);
            double flightSum = 0.0, floatFlightSum = 0.0;
            int n = 40;
            for (ulong seed = 1; seed <= (ulong)n; seed++)
            {
                ServeShot s = Plan(-1, seed, ServeKind.SkyBall);
                Assert.IsTrue(s.Found, "seed " + seed);
                double rise = s.Flight.ApexHeight - s.Contact.Y;
                Assert.GreaterOrEqual(rise, rules.MinApexRise - 0.1, "peaks at least the minimum rise above the contact");
                Assert.LessOrEqual(rise, rules.MaxApexRise + 0.1, "and no more than the maximum");
                Assert.LessOrEqual(s.Contact.Y, 1.4 + 1e-9, "underhand serves are hit low");

                // Steep descent: the last recorded velocity is far more vertical than horizontal.
                BallState last = s.Flight.Samples[s.Flight.Samples.Count - 2];
                double horizontal = System.Math.Sqrt(last.Velocity.X * last.Velocity.X + last.Velocity.Z * last.Velocity.Z);
                Assert.Less(last.Velocity.Y, 0.0);
                Assert.Greater(-last.Velocity.Y, 2.0 * horizontal, "sky ball should come down more than 60 degrees from the horizontal");

                flightSum += s.Flight.LandingTime;
                floatFlightSum += Plan(-1, seed, ServeKind.Float).Flight.LandingTime;
            }
            Assert.Greater(flightSum / n, 2.5, "sky balls hang in the air for several seconds");
            Assert.Greater(flightSum / n, floatFlightSum / n + 1.0, "and much longer than float serves");
        }

        [Test]
        public void Serves_AreNotAllTheSame()
        {
            HashSet<long> landings = new HashSet<long>();
            for (ulong seed = 1; seed <= 30; seed++)
            {
                ServeShot s = Plan(-1, seed, ServeKind.Float);
                landings.Add((long)(s.Flight.LandingPosition.X * 100) * 1000 + (long)(s.Flight.LandingPosition.Z * 100));
            }
            Assert.Greater(landings.Count, 20, "serves should land in many different spots");
        }

        [Test]
        public void ImpossibleBand_FindsNoServe_InsteadOfThrowingOrCheating()
        {
            ServeRules rules = ServeRules.For(ServeKind.Float);
            rules.MinSpeed = 3.0;   // far too slow to get over the net from the end line
            rules.MaxSpeed = 5.0;
            ServeShot s = ServePlanner.Plan(-1, Court, Cfg, new DeterministicRng(1), rules);
            Assert.IsFalse(s.Found);
        }

        // ---------------------------------------------------------------- white box: determinism

        [Test]
        public void SameSeed_GivesTheSameServe_BitForBit()
        {
            ServeShot a = Plan(1, 99, ServeKind.Jump);
            ServeShot b = Plan(1, 99, ServeKind.Jump);
            Assert.IsTrue(a.Found && b.Found);
            Assert.AreEqual(a.Flight.Fingerprint(), b.Flight.Fingerprint());
            Assert.IsTrue(a.Contact.BitwiseEquals(b.Contact));
            ServeShot c = Plan(1, 100, ServeKind.Jump);
            Assert.AreNotEqual(a.Flight.Fingerprint(), c.Flight.Fingerprint());
        }

        [Test]
        public void MirroredSides_AreMirrorImages()
        {
            // Same seed, opposite server: the same draws, mirrored in X.
            ServeShot l = Plan(-1, 7, ServeKind.Float);
            ServeShot r = Plan(1, 7, ServeKind.Float);
            Assert.AreEqual(-l.Contact.X, r.Contact.X, 1e-12);
            Assert.AreEqual(l.Contact.Y, r.Contact.Y, 1e-12);
            Assert.AreEqual(l.Contact.Z, r.Contact.Z, 1e-12);
            Assert.AreEqual(l.Solution.Speed, r.Solution.Speed, 1e-9);
        }

        [Test]
        public void ServeSide_MustBeMinusOneOrPlusOne()
        {
            bool threw = false;
            try { ServePlanner.Plan(0, Court, Cfg, new DeterministicRng(1), new ServeRules()); }
            catch (System.ArgumentOutOfRangeException) { threw = true; }
            Assert.IsTrue(threw);
        }

        // ---------------------------------------------------------------- in a rally

        [Test]
        public void PlannedServe_StartsARally_TheReceivingTeamPlays_AndItIsDeterministic()
        {
            ulong fp = 0;
            for (int run = 0; run < 2; run++)
            {
                List<PlayerAgent> team = new List<PlayerAgent>();
                foreach (int side in new[] { -1, 1 })
                    foreach (double x in new[] { 3.0, 6.0 })
                        foreach (double z in new[] { -3.0, 0.0, 3.0 })
                            team.Add(new PlayerAgent(side, new Vec3d(side * x, 0.0, z), 4.5, 0.3, 0.6));

                ReturnRules rules = new ReturnRules();
                rules.MinFlightTime = 1.5; rules.MaxFlightTime = 4.0; rules.MaxLaunchSpeed = 80.0; rules.NetCollides = true;
                ChaseReturnSim sim = new ChaseReturnSim(Cfg, Court, team, null, rules, 5);
                sim.TouchesPerSide = 3;
                sim.MaxContacts = 12;

                ServeShot s = ServePlanner.Plan(-1, Court, Cfg, new DeterministicRng(5), ServeRules.For(ServeKind.Jump));
                Assert.IsTrue(s.Found);
                sim.StartFlight(s.Contact, s.Solution.Velocity);
                int guard = 0;
                while (sim.Step()) { guard++; Assert.Less(guard, 2000000); }

                Assert.IsFalse(sim.NetFault, "a planned serve never hits the net");
                List<SimEventInfo> contacts = sim.Log.FindAll(e => e.Type == SimEventType.Contact);
                Assert.GreaterOrEqual(contacts.Count, 1);
                Assert.AreEqual(1, sim.Players[contacts[0].Player].Side, "the far team receives a serve from the left");
                Assert.AreEqual(1, contacts[0].Touch);

                if (run == 0) fp = sim.Fingerprint; else Assert.AreEqual(fp, sim.Fingerprint);
            }
        }
    }
}