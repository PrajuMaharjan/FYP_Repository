# Sprint 1: Kinematic Physics (16 Nov - 6 Dec 2026)

**Sprint goal (from the proposal):** a deterministic launch-vector formula gives identical, reproducible trajectories for serve, set and spike.
**Objective 1:** implement and unit-test a deterministic kinematic ball model for serve, set, spike and block contacts, verifying that identical inputs produce identical trajectories.

## What's here

```
Assets/Scripts/Physics/      engine-independent (asmdef: noEngineReferences = true)
  Vec3d.cs                   double-precision vector, bitwise equality
  BallPhysicsConfig.cs       gravity, mass, radius, drag, fixed step (1/120 s)
  CourtSpec.cs               18 x 9 m court, net 2.43 / 2.24 m, in/out + side checks
  KinematicBall.cs           RK4 integrator: gravity + quadratic drag, no spin
  FixedStepClock.cs          frame time -> whole fixed steps (frame-rate independent)
  TrajectorySimulator.cs     flies the ball to the floor; net crossing, landing, apex, fingerprint
  LaunchSolver.cs            the launch-vector formula (serve / set / spike)
  ContactModel.cs            block deflection
  NetCollision.cs            the net as a wall: a ball that crosses below the tape stops and drops
  DeterministicRng.cs        seeded random generator (same seed = same sequence)
  PlayerAgent.cs             a runner and jumper: reaction delay, straight line, constant speed, closed-form jump
  InterceptPlanner.cs        can anyone get under this ball, and when? (can exclude one player)
  ReturnPlanner.cs           picks a return shot over the net (random target, random flight time)
  TouchPlanner.cs            picks the pass and the set (shots that stay on the team's own side)
  ServePlanner.cs            picks a legal serve: Float, Jump or SkyBall (random contact, target and speed)
  AttackPlanner.cs           can a hitter jump and spike this ball, and which legal spike do they hit
  ChaseReturnSim.cs          ties it together: serve, touches, attacks, chase, net hits, unreachable balls, event log
Assets/Scripts/Runtime/      Unity-side
  BallPhysicsDriver.cs       single-shot demo (ball flies to a target; does not model the net)
  PlayerRunner.cs            on each character: places it, faces it, drives the Animator
  ChaseReturnDemo.cs         on an empty object: runs the rally demo, reads the Team objects
Assets/Scripts/Camera/
  FreeFlyCamera.cs           free-flying observation camera (new or old Input System)
Assets/Art/Net/NetTexture.png  tileable net texture
Assets/Tests/EditMode/       88 NUnit tests (22 physics + 44 rally + 10 serve + 12 attack), Unity Test Runner compatible
Tools/LocalTests/            run the same tests from a shell, no Unity needed
NET_AND_PLAYERS_GUIDE.md     how to build the net, set up the characters and teams, run the demo
```

Axes match Unity's world axes: **X** = court length (net at X = 0), **Y** = up, **Z** = court width. The physics tracks the ball **centre**, so floor contact is Y = 0.105.

## How to run the tests

- **Unity:** Window > General > Test Runner > EditMode > Run All.
- **Shell:** `Tools/LocalTests/run_tests.sh` (needs `mono-mcs` and `mono-runtime`).

## How the formula works

Serve, set and spike are all the same question: from contact point P, which velocity puts the ball at target T after t seconds?

- No drag: `v = (T - P) / t + (0, g t / 2, 0)` (closed form)
- With drag there is no closed form, so that answer is the first guess and a Broyden shooting loop corrects it from the simulated miss. Fixed iteration cap, plain arithmetic, so it is deterministic.
- Three ways to ask: `SolveByFlightTime` (the core), `SolveByChordSpeed` (spike / hard serve), `SolveByApexRise` (set / high serve).

## Results from the verification run (Mono, Linux x64)

- **88 / 88 tests pass** (22 physics + 44 rally + 10 serve + 12 attack).
- **Mutation checks.** Deliberately injected bugs, each caught by the suite:
  - Physics: doubled drag, wall-clock leaking into the step, wrong gravity.
  - Chase and return: reach ignored, team side ignored, reaction delay ignored, players still running when the ball is unreachable, wall-clock leaking into the return target, return aimed at own side, planner picking the lowest-numbered player instead of the closest, no fallback arc for a short fixed time, unreachable message removed.
  - Net and random times: the net never hitting, the random flight time ignored, players still playing a ball that hit the net.
  - Touches: the same player allowed to touch twice in a row, a team always limited to one touch, the touch count not resetting when the ball changes side.
  - Serve: impossible speed band not reported as found, serves not varying, illegal serves (net, out, wrong side).
  - Attack: minimum contact height ignored, net clearance ignored, attacker not in place at takeoff, player still running while airborne, attacks never chosen (the last two and the takeoff check were first missed by the tests, then covered).
- Solver: converges in 4-7 simulations over a 3,000-shot grid (cap 40), residual under 0.01 mm.
- Integrator: matches the analytic vacuum projectile to 1e-9 m; falling ball reaches analytic terminal speed within 1%.
- Step size: landing at 1/120 s vs 1/2400 s differs by far less than 0.1 mm. The step is not the accuracy bottleneck; it is kept at 1/120 s to catch the net, floor and block contacts cleanly.
- Spike example: 24 m/s chord speed needs a 27.3 m/s launch.
- Frame-rate independence of the rally, checked headlessly at 30 / 60 / 144 fps.

## Rally demo (built after the first Sprint 1 delivery)

A physics demo, **not** the Sprint 2 rally state machine or the AI. It shows the deterministic physics doing a job.

**What happens in a rally**
- **Serve model (optional):** the serve is planned by `ServePlanner` from behind the end line, with a random contact point, target and speed, and must clear the net and land in. Three kinds: **Float** (12-20 m/s, contact 2.0-2.6 m), **Jump** (20-28 m/s, contact 2.9-3.4 m) and **SkyBall** (12-24 m/s, contact 0.8-1.4 m, apex 8-16 m above contact, so a flight of about 3 s against about 1.6 s for a float). Chosen in the demo; the seed fixes every random draw.
- The ball is served. The player standing closest to where it will be played, among those who can get there in time, runs in a straight line (after a reaction delay, at constant speed) and plays it near a preferred height. Everyone else stands still.
- **Touches per side (1 to 3, default 3):** pass, set, attack. The pass and the set keep the ball on the team's own side, aimed at spots that someone *other than the hitter* can reach. The attack goes over the net. Nobody touches twice in a row. With 1 touch the receiver returns it straight away.
- **Attacks (new):** on the last touch of a possession (touch 3, or touch 2 when a team has 2 touches) a hitter runs under the set, jumps and spikes it. The ball must be at least 2.7 m up, 0.5-3 m from the net and within a full jump's reach (standing reach 2.45 m + jump 0.75 m). The jump is closed-form (the player stops running at takeoff and goes straight up and down, so the hand meets the ball on the way up). The spike is solved with the launch solver to a random in-court target at 14-30 m/s and must clear the net and land in. **If the set is too low, nobody can get there in time, or no legal spike exists, that touch is an ordinary arced return.** The set flight time was raised to 1.2-1.9 s so sets are high enough. Toggle: *Attacks Enabled*.
- **Random seed per rally:** a new seed each Play by default; the seed used is printed so a rally can be replayed. The same seed always gives the same rally, at any frame rate.
- **Random return time:** each return draws its own flight time from a Min..Max range, so arcs differ (5 s gives a very high, slow arc of about 30 m; short times are flat and fast).
- **The net is an obstacle:** a ball that crosses X = 0 with any part below the top tape stops there and drops on the hitter's side. Nobody plays it and the rally ends when it lands. This replaced an earlier fallback that quietly used a normal arc when a short flight time could not clear the net.
- **Unreachable ball:** by default the closest player keeps running at the landing spot until the ball hits the floor (arriving too late). Optionally everyone stops instead (the first version of the rule).
- **Teams** are read from two parent objects in the Hierarchy (Team 1, Team 2). A team is one side of the net, decided by the starting X of its characters; the demo checks this at start and names the character that is on the wrong side.
- **The Console explains why a rally ended**: where the ball came down (inside or outside the lines), how far the best-placed player was and how far they could cover.

**Lessons worth citing in the report**
- A first version chose among players who could all arrive in time by "remaining distance", which is 0 for all of them, so it silently picked the lowest-numbered player (6 m away when one was 0.76 m away). Found while testing 12 players with 5 s flights; fixed to choose by standing distance, with tests and a mutation check that reintroduce the old behaviour.
- The ball "slipping through the floor" was not a physics bug: the floor's top surface was above world Y = 0 and the Floor object was not assigned (and the ball was scaled 1 instead of 0.21). The demo now reads the floor surface and warns about both.
- Unity colliders have no effect on the ball because the script positions it every step. This is deliberate: it is what keeps the ball deterministic. The net and floor are modelled in the physics code instead.
- "The rally always ends after the same number of returns" was seeded determinism working correctly (fixed seed). A random-seed option was added; the deterministic default is what makes replays and tests possible.
- A short fixed return flight time (about 1.2 s or less) cannot clear the net from close in. It first froze the ball mid-air ("no legal return"), then was handled with a fallback arc, and is now handled by the net itself (the ball hits it).

**Why rallies end where they do.** Players are never sent back to their starting spots, so after a few touches the team has drifted, and a return aimed at a corner can land beyond everyone's reach. Returns are always aimed inside the lines (tested), so a ball that lands "out" by eye is a floor or net that is not lined up with the code (court 18 x 9 m centred on the origin, net at X = 0, tape 2.43 m above the floor surface).

**Placeholders to tune by feel (all also unverified against real volleyball data):** reach 0.6 m, reaction 0.3 s, top speed 4.5 m/s, contact window 0.4 to 1.6 m, preferred height 1.0 m, pass/set target zones and flight times (`TouchRules`), return target margins (`ReturnRules`).

**Simplifications (on purpose):** no hit or jump animation (the Animator only gets Grounded = false in the air), no pass quality (a bad pass does not make a worse set), no blocking, a jump is always full height, no player-to-player avoidance, no return to position, no scoring, no out-of-bounds or touch-count faults, no net-cord roll or let serves.

## Not verified yet (do these first)

- **Unity itself.** There is no Unity in my environment. The physics and tests compile and pass under Mono; the `.asmdef` files and the Unity scripts were only compiled and run against stand-ins for the Unity types. `BallPhysicsDriver` and the rally demo have been run in Unity by you. Before the report, note which behaviours you have actually watched yourself (touches, net hits, team validation, the free camera).
- **Starter Assets and Low Poly Bros.** `PlayerRunner` assumes the Starter Assets animator controller has float parameters `Speed` and `MotionSpeed` and a bool `Grounded`, and that the Low Poly Bros rig can be set to Humanoid. It warns in the Console if the controller or `Speed` is missing. The Low Poly Bros materials were Built-in pipeline and turned pink under URP until converted (Edit > Rendering > Materials > Convert Selected Built-in Materials to URP).
- **Attacks and serves in Unity.** Both are tested under Mono and only compiled against Unity stand-ins. Watch an attack in Play mode: the hitter should stop, rise and fall in place, and the Console should say "jumped and attacked". The character has no jump animation, so it rises in whatever pose it was running in. I did not measure how often a rally attacks versus falls back to a normal return; count them in the Console and tune the set flight time if attacks are rare.
- **Team tint.** The optional team colours multiply the materials' existing colour and were not checked on the Low Poly Bros materials.
- **Cross-platform bit-exactness.** `Golden_BitExactFingerprint_ThisPlatform` pins exact bits from my machine. If it fails on yours but `Golden_FlightMatchesPinnedValues` passes, the difference is last-bit floating point (compiler/CPU), which is worth knowing for the report, not a logic bug.

## Design decisions to cite in the report

- Fixed 1/120 s step with an accumulator: state depends on step count only, never on frame rate (tested at 30 / 60 / 144 / 61.3 / 23.7 fps).
- Double precision and `Math.Sqrt` only (no Pow/Exp/Sin), so results do not depend on library implementations.
- All randomness comes from one seeded generator with a fixed draw order; the Unity demo only chooses the seed (random or typed), and prints it.
- Solver guarantees arrival at the target, **not** net clearance. `TrajectoryResult.CrossesNetLegally` reports it; `NetCollision` and the planners decide what to do with that.
- The ball is positioned by script, not by Unity physics, so Unity colliders are not used for the ball, the floor or the net.

## Tunables (set by playtest feel, not measurement)

| Value | Default | Where |
|---|---|---|
| Drag coefficient | 0.45 | `BallPhysicsConfig` |
| Block restitution / tangential retention | 0.6 / 0.8 (test values) | `ContactModel.BlockDeflect` args |
| Set apex tolerance | 10 cm (observed 4-5 cm high) | `Set_Arrives...` test |
| Return flight time range | 1.5 to 5 s | `ChaseReturnDemo` inspector |
| Pass / set flight times | 1.2-2.2 s / 1.2-1.9 s | `TouchRules` |
| Net hit tolerance | ball bottom below the tape (0 margin) | `NetCollision` |
| Standing reach / jump height | 2.45 m / 0.75 m | `PlayerRunner` |
| Attack contact height, speed band | 2.7 m minimum, 14-30 m/s | `AttackRules` |
| Serve speed / contact height per kind | see serve model above | `ServeRules.For(kind)` |
| Max contacts | 200 touches | `ChaseReturnDemo` inspector |

Drag coefficient is a placeholder: real volleyballs sit near the drag crisis and it varies with speed. Say so in the write-up rather than presenting 0.45 as measured.

## Out of scope (kept out on purpose)

Spin, blocks in the rally, floor bounce, antennae / crossing-space rule, net-cord roll and let, player-hand contact geometry. Natural Sprint 2 hand-off: the rally FSM replaces the simple touch counter in `ChaseReturnSim` and consumes `TrajectoryResult` (landing, net crossing, apex), `NetCollision` and the launch solver.

## Suggested remaining plan for this sprint

1. Run the Edit Mode tests in Unity (88 expected) and commit (`git lfs install` first). Check `git diff` on `SampleScene.unity`, `EditorBuildSettings.asset` and `ProjectSettings.asset` before committing them; commit them only for deliberate changes.
2. Tune drag, return times and touch zones by feel; note the values you settle on.
3. **Final week (per proposal 4.8):** testing and refinement. Keep the test output and the trajectory plot as evidence for Objective 1, and write up the black-box test table and the mutation results above.