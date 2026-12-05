using System.Collections.Generic;
using UnityEngine;
using BenchToBanner.Physics;

namespace BenchToBanner.Runtime
{
    /// <summary>
    /// Sprint 1 demo: serve the ball, and the characters run under it and return it to the other side.
    /// If nobody can get under the ball, every player stops.
    ///
    /// Setup: put this on an empty GameObject, drag the ball into Ball, your floor object into Floor, and
    /// every character (each with a PlayerRunner) into Players, then press Play. Disable BallPhysicsDriver
    /// while using this: both move the ball.
    ///
    /// What it does and does not do:
    ///  - Only ONE player per team runs: the one standing closest to where the ball will be played, as long
    ///    as they can get there in time. Everyone else stands still.
    ///  - Straight-line running, no avoiding other players, no state machine, no pass quality, no AI.
    ///    Those belong to later sprints.
    ///  - The ball is stepped at the fixed physics step (never Time.deltaTime), and every random choice
    ///    comes from the seed, so the same setup replays identically.
    ///  - The floor is read from the Floor object (the top of what you can see). The ball stops when its
    ///    centre is one ball-radius above that surface, and characters stand on it. The ball does not
    ///    collide with Unity colliders: the code decides where it lands.
    ///
    /// Units are metres. X = court length (net at X = 0), Y = up, Z = court width.
    /// </summary>
    public enum DemoServeKind { Float, Jump, Random, SkyBall } // SkyBall is last so scenes saved before it existed keep their setting

    public sealed class ChaseReturnDemo : MonoBehaviour
    {
        [Header("Scene objects")]
        [Tooltip("The ball. Its starting position is where the first serve is hit from. Its Scale should be 0.21 (a 0.21 m ball).")]
        [SerializeField] private Transform ball;
        [Tooltip("Your floor object (cube or plane). The ball lands on, and characters stand on, the TOP of what you can see.")]
        [SerializeField] private Transform floor;
        [Tooltip("Every character taking part, both teams. Each needs a PlayerRunner. Only needed if you do NOT assign the two Team objects below.")]
        [SerializeField] private PlayerRunner[] players;
        [Tooltip("Optional. Where the serve should land. Leave empty to use a seeded random spot.")]
        [SerializeField] private Transform serveTarget;

        [Header("Teams (optional: easier than filling the Players list)")]
        [Tooltip("The empty object that holds Team 1's characters. Every PlayerRunner under it joins Team 1. Team 1 must start on one side of the net, Team 2 on the other.")]
        [SerializeField] private Transform teamOne;
        [Tooltip("The empty object that holds Team 2's characters.")]
        [SerializeField] private Transform teamTwo;
        [Tooltip("Colour each team's characters. It tints their materials, so it can look odd on textured models; leave off if it does.")]
        [SerializeField] private bool tintTeams = false;
        [SerializeField] private Color teamOneColor = new Color(0.9f, 0.3f, 0.3f);
        [SerializeField] private Color teamTwoColor = new Color(0.3f, 0.5f, 0.95f);

        [Header("Serve")]
        [Tooltip("Tick: the serve follows real serve limits: hit from behind the end line, at a realistic height and speed, clearing the net and landing in the far court. Untick for the simple serve below (Serve Flight Time / Serve Target).")]
        [SerializeField] private bool useServeModel = true;
        [Tooltip("Float = standing serve, about 13-20 m/s. Jump = jump serve, about 20-28 m/s and hit higher. SkyBall = underhand, hit low and lofted 8-16 m above the contact point so it drops almost vertically. Random picks one of the three per rally from the seed.")]
        [SerializeField] private DemoServeKind serveKind = DemoServeKind.Random;

        [Header("Flight times (seconds)")]
        [Tooltip("Simple serve only (Use Serve Model off): how long the serve is in the air. 5 s is a very high, slow arc (about 30 m).")]
        [SerializeField] private float serveFlightTime = 5f;
        [Tooltip("Each return takes a random time between Min and Max, so the arcs differ. Short times are flat and fast and may hit the net. Set Max to 0 to use normal-looking arcs of random height instead.")]
        [SerializeField] private float returnFlightTimeMin = 1.5f;
        [SerializeField] private float returnFlightTimeMax = 5f;
        [SerializeField] private bool autoStart = true;

        [Header("Rally")]
        [Tooltip("Tick: a new random seed every time the rally starts, so every rally is different. The seed used is printed in the Console. Untick to use the Seed below.")]
        [SerializeField] private bool randomizeSeed = true;
        [Tooltip("Same seed = same rally every time (only used when Randomize Seed is off). To replay a rally you liked, copy the seed from the Console.")]
        [SerializeField] private int seed = 12345;
        [Tooltip("Touches a team takes before the ball goes back over the net. 3 = pass, set, attack. 1 = return it straight away. Nobody touches twice in a row.")]
        [Range(1, 3)]
        [SerializeField] private int touchesPerSide = 3;
        [Tooltip("The last touch of a possession is an attack: a hitter runs under the set, jumps and spikes it if it is high enough. Otherwise a normal arced return is played.")]
        [SerializeField] private bool attacksEnabled = true;
        [Tooltip("The net is an obstacle: a return that does not clear the net tape hits it and drops on the hitter's side, and the rally ends.")]
        [SerializeField] private bool netStopsBall = true;
        [Tooltip("The rally stops after this many returns.")]
        [SerializeField] private int maxContacts = 200;
        [Tooltip("Use the women's net height (2.24 m) instead of the men's (2.43 m).")]
        [SerializeField] private bool womenNet = false;
        [Tooltip("When nobody can reach the ball in time, the closest player keeps running at it until it hits the floor. Untick to make everyone stop instead.")]
        [SerializeField] private bool chaseUntilItLands = true;

        private BallPhysicsConfig _config;
        private CourtSpec _court;
        private FixedStepClock _clock;
        private ChaseReturnSim _sim;

        private float _floorY;            // world height of the floor surface; simulation Y = world Y - _floorY
        private Vector3 _ballStart;
        private Vector3 _ballPivotOffset;     // ball's pivot minus the centre of what you can see (non-zero for models whose pivot is not in the middle)
        private float _ballLift;              // raises an oversized ball so its bottom rests on the floor
        private float _ballVisualRadius;
        private Vector3 _lastShown;           // where this script last put the ball
        private bool _haveShown;
        private bool _warnedMoved;
        private bool _ballMeasured;
        private Vector3[] _playerStart;
        private Vec3d _prevBall;
        private Vec3d _currBall;
        private int _logIndex;
        private bool _running;
        private PlayerRunner[] _all;     // every character taking part (from the Team objects, or the Players list)
        private string[] _teamLabel;     // per character: the name of its Team object, or null
        private int[] _teamIndex;        // per character: 0 = teamOne, 1 = teamTwo, -1 = from the Players list
        private int _activeSeed;
        private string _status = "";

        private void Awake()
        {
            _config = BallPhysicsConfig.Default;
            _court = womenNet ? CourtSpec.Women : CourtSpec.Men;
            _clock = new FixedStepClock(_config.TimeStep);
            ResolvePlayers();

            if (ball != null) _ballStart = ball.position;
            if (_all != null)
            {
                _playerStart = new Vector3[_all.Length];
                for (int i = 0; i < _all.Length; i++)
                {
                    if (_all[i] != null) _playerStart[i] = _all[i].transform.position;
                }
            }
        }

        private void Start()
        {
            if (autoStart) StartRally();
        }

        /// <summary>Reset everyone and serve again. Also available from the component's right-click menu.</summary>
        [ContextMenu("Start Rally")]
        public void StartRally()
        {
            if (ball == null)
            {
                Debug.LogWarning("ChaseReturnDemo: assign the Ball.");
                return;
            }
            if (_all == null || _all.Length == 0)
            {
                Debug.LogWarning("ChaseReturnDemo: assign the Team 1 and Team 2 objects (or add your characters to the Players list). No characters found.");
                return;
            }
            for (int i = 0; i < _all.Length; i++)
            {
                if (_all[i] == null)
                {
                    Debug.LogWarning("ChaseReturnDemo: Players element " + i + " is empty.");
                    return;
                }
            }

            if (!ValidateTeams()) return;

            _floorY = ResolveFloorHeight();
            if (tintTeams) TintTeams();

            // Back to the starting layout, standing on the floor.
            ball.position = _ballStart;
            PrepareBall();
            MeasureBall();
            Debug.Log("ChaseReturnDemo: the code's net is the plane X = 0, and its top tape is at world Y = " +
                      (_floorY + (float)_court.NetHeight).ToString("F3") + " (floor surface + " + _court.NetHeight.ToString("F2") +
                      " m). Your visible net's top tape should be at that height.");
            _haveShown = false;
            _warnedMoved = false;
            List<PlayerAgent> agents = new List<PlayerAgent>();
            for (int i = 0; i < _all.Length; i++)
            {
                Vector3 start = _playerStart[i];
                _all[i].transform.position = new Vector3(start.x, _floorY + _all[i].FootOffset, start.z);
                if (Mathf.Abs(start.x) < 0.5f)
                {
                    Debug.LogWarning("ChaseReturnDemo: '" + _all[i].name + "' starts within 0.5 m of the net; move it onto one side.");
                }
                agents.Add(new PlayerAgent(_all[i].Side, new Vec3d(start.x, 0.0, start.z),
                                           _all[i].MaxSpeed, _all[i].ReactionTime, _all[i].ReachRadius,
                                           _all[i].StandingReach, _all[i].JumpHeight));
            }

            _activeSeed = randomizeSeed ? (System.Environment.TickCount ^ System.Guid.NewGuid().GetHashCode()) & 0x7FFFFFFF : seed;

            ReturnRules rules = new ReturnRules();
            rules.NetCollides = netStopsBall;
            bool randomTimes = returnFlightTimeMax > 0f;
            if (randomTimes)
            {
                rules.MinFlightTime = System.Math.Min(returnFlightTimeMin, returnFlightTimeMax);
                rules.MaxFlightTime = returnFlightTimeMax;
                rules.MaxLaunchSpeed = 80.0; // a 5 s flight needs about 45 m/s; the default cap is for normal arcs
            }

            _sim = new ChaseReturnSim(_config, _court, agents, new InterceptSettings(), rules,
                                      unchecked((ulong)(uint)_activeSeed));
            _sim.MaxContacts = maxContacts;
            _sim.ChaseWhenUnreachable = chaseUntilItLands;
            _sim.TouchesPerSide = touchesPerSide;
            _sim.AttacksEnabled = attacksEnabled;

            // Serve. The ball's start position only says which side serves.
            int servingSide = _ballStart.x < 0f ? -1 : 1;
            Vec3d serveFrom = ToSim(_ballStart - _ballPivotOffset - new Vector3(0f, _ballLift, 0f));
            string serveText = null;

            if (useServeModel)
            {
                DeterministicRng serveRng = new DeterministicRng(unchecked((ulong)(uint)_activeSeed) ^ 0x5E4E5EUL);
                ServeKind kind;
                if (serveKind == DemoServeKind.Float) kind = ServeKind.Float;
                else if (serveKind == DemoServeKind.Jump) kind = ServeKind.Jump;
                else if (serveKind == DemoServeKind.SkyBall) kind = ServeKind.SkyBall;
                else
                {
                    double pick = serveRng.NextDouble();
                    kind = pick < 1.0 / 3.0 ? ServeKind.Float : (pick < 2.0 / 3.0 ? ServeKind.Jump : ServeKind.SkyBall);
                }
                ServeShot shot = ServePlanner.Plan(servingSide, _court, _config, serveRng, ServeRules.For(kind));
                if (shot.Found)
                {
                    serveFrom = shot.Contact;
                    _sim.StartFlight(shot.Contact, shot.Solution.Velocity);
                    serveText = kind + " serve from world " + ToWorld(shot.Contact) + " at " + shot.Solution.Speed.ToString("F1") +
                                " m/s, landing at " + ToWorld(shot.Flight.LandingPosition) + " after " + shot.Flight.LandingTime.ToString("F2") + " s";
                }
                else
                {
                    Debug.LogWarning("ChaseReturnDemo: no legal serve was found, so the simple serve is used for this rally.");
                }
            }

            if (serveText == null)
            {
                Vec3d serveTo;
                if (serveTarget != null)
                {
                    Vec3d t = ToSim(serveTarget.position);
                    serveTo = new Vec3d(t.X, System.Math.Max(t.Y, _config.Radius), t.Z);
                }
                else
                {
                    DeterministicRng rng = new DeterministicRng(unchecked((ulong)(uint)_activeSeed) ^ 0xC0FFEEUL);
                    serveTo = new Vec3d(-servingSide * rng.Range(2.0, _court.HalfLength - 1.0), _config.Radius,
                                        rng.Range(-3.5, 3.5));
                }

                if (!_sim.Serve(serveFrom, serveTo, serveFlightTime))
                {
                    Debug.LogWarning("ChaseReturnDemo: the serve could not be solved. Try a different Serve Flight Time.");
                    return;
                }
                serveText = "simple serve aimed at world " + ToWorld(serveTo) + ", flight time " + serveFlightTime + " s";
            }

            _clock.Reset();
            _logIndex = 0;
            _prevBall = serveFrom;
            _currBall = serveFrom;
            _running = true;
            _status = "Rally running";
            ball.position = ToWorld(serveFrom) + _ballPivotOffset + new Vector3(0f, _ballLift, 0f);
            ProcessEvents();
            Debug.Log("ChaseReturnDemo: " + serveText + ", returns " + (randomTimes ? "random " + rules.MinFlightTime + "-" + rules.MaxFlightTime + " s each" : "normal arcs") +
                      " (seed " + _activeSeed + (randomizeSeed ? ": put this in Seed and untick Randomize Seed to replay this rally" : "") + ").");
        }

        private void Update()
        {
            if (!_running) return;

            if (_haveShown && !_warnedMoved)
            {
                float moved = (ball.position - _lastShown).magnitude;
                if (moved > 0.05f)
                {
                    _warnedMoved = true;
                    Debug.LogWarning("ChaseReturnDemo: something else moved the ball by " + moved.ToString("F2") +
                                     " m since this script last placed it. That is why it can pass through the net or the floor. " +
                                     "Components on the ball: " + ComponentList(ball) + ". Remove any Rigidbody and any other script that moves it.");
                }
            }

            int steps = _clock.Advance(Time.deltaTime);
            for (int i = 0; i < steps; i++)
            {
                _prevBall = _sim.BallPosition;
                if (!_sim.Step()) break;
                ProcessEvents();
            }
            _currBall = _sim.BallPosition;

            Vec3d shown = _sim.RallyOver ? _currBall : Vec3d.Lerp(_prevBall, _currBall, _clock.Alpha);
            ball.position = ToWorld(shown) + _ballPivotOffset + new Vector3(0f, _ballLift, 0f);
            _lastShown = ball.position;
            _haveShown = true;
            ApplyPlayers();

            if (_sim.RallyOver)
            {
                _running = false;
                ReportBallRest();
            }
        }

        private void ApplyPlayers()
        {
            for (int i = 0; i < _all.Length; i++)
            {
                Vec3d p = _sim.PlayerPosition(i);
                Vec3d d = _sim.PlayerDirection(i);
                _all[i].Apply(new Vector3((float)p.X, _floorY + _all[i].FootOffset + (float)p.Y, (float)p.Z),
                                 (float)_sim.PlayerSpeed(i),
                                 new Vector3((float)d.X, 0f, (float)d.Z), p.Y > 0.02);
            }
        }

        private void ProcessEvents()
        {
            for (; _logIndex < _sim.Log.Count; _logIndex++)
            {
                SimEventInfo e = _sim.Log[_logIndex];
                switch (e.Type)
                {
                    case SimEventType.Contact:
                        _all[e.Player].FaceNet();
                        string team = TeamName(e.Player);
                        _status = e.TouchesAllowed > 1
                            ? team + ": touch " + e.Touch + "/" + e.TouchesAllowed + " by " + _all[e.Player].name
                            : team + ": return #" + _sim.ContactCount + " by " + _all[e.Player].name;
                        if (e.Attack) _status += " (ATTACK)";
                        Debug.Log("ChaseReturnDemo: " + team + ", contact #" + _sim.ContactCount + " by '" + _all[e.Player].name + "'. " + e.Text);
                        if (e.Fallback) Debug.LogWarning("ChaseReturnDemo: " + e.Text);
                        break;
                    case SimEventType.BallUnreachable:
                        _status = chaseUntilItLands ? "Ball out of reach: closest player chases it anyway" : "Ball unreachable: all players stopped";
                        Debug.Log("ChaseReturnDemo: " + e.Text);
                        break;
                    case SimEventType.NetHit:
                        _status = "Net! The ball hit the net";
                        Debug.Log("ChaseReturnDemo: " + e.Text);
                        break;
                    case SimEventType.RallyOver:
                        _status = "Rally over: " + e.Text + " (" + _sim.ContactCount + " returns)";
                        Debug.Log("ChaseReturnDemo: rally over. " + e.Text + " Returns made: " + _sim.ContactCount + ".");
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ teams

        /// <summary>Builds the list of characters: from the Team objects if given, otherwise from the Players list.</summary>
        private void ResolvePlayers()
        {
            List<PlayerRunner> list = new List<PlayerRunner>();
            List<string> labels = new List<string>();
            List<int> teams = new List<int>();

            if (teamOne != null || teamTwo != null)
            {
                AddTeam(teamOne, 0, list, labels, teams);
                AddTeam(teamTwo, 1, list, labels, teams);
                if (players != null && players.Length > 0)
                {
                    Debug.LogWarning("ChaseReturnDemo: the Team objects are assigned, so the Players list is ignored.");
                }
            }
            else if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    list.Add(players[i]);
                    labels.Add(null);
                    teams.Add(-1);
                }
            }

            _all = list.ToArray();
            _teamLabel = labels.ToArray();
            _teamIndex = teams.ToArray();
        }

        private static void AddTeam(Transform root, int teamIndex, List<PlayerRunner> list, List<string> labels, List<int> teams)
        {
            if (root == null) return;
            PlayerRunner[] found = root.GetComponentsInChildren<PlayerRunner>();
            for (int i = 0; i < found.Length; i++)
            {
                if (list.Contains(found[i])) continue; // already in the other team
                list.Add(found[i]);
                labels.Add(root.name);
                teams.Add(teamIndex);
            }
        }

        private string TeamName(int i)
        {
            if (_teamLabel != null && i >= 0 && i < _teamLabel.Length && !string.IsNullOrEmpty(_teamLabel[i])) return _teamLabel[i];
            return _all[i].Side < 0 ? "Left team" : "Right team";
        }

        /// <summary>
        /// A team is one side of the net. Every member of a Team object must start on the same side, and the two
        /// teams on opposite sides. Prints exactly which character is wrong if not.
        /// </summary>
        private bool ValidateTeams()
        {
            if (teamOne == null && teamTwo == null) return true;

            if (teamOne == null || teamTwo == null)
            {
                Debug.LogWarning("ChaseReturnDemo: only one Team object is assigned. Assign both Team 1 and Team 2.");
                return false;
            }

            int[] side = new int[2];
            int[] count = new int[2];
            for (int i = 0; i < _all.Length; i++)
            {
                int t = _teamIndex[i];
                if (t < 0) continue;
                count[t]++;
                if (side[t] == 0) side[t] = _all[i].Side;
                else if (_all[i].Side != side[t])
                {
                    Debug.LogWarning("ChaseReturnDemo: '" + _all[i].name + "' is in '" + _teamLabel[i] + "' but starts on the other side of the net " +
                                     "(world X = " + _all[i].transform.position.x.ToString("F1") + ") from its teammates. " +
                                     "Move it so the whole team has the same sign of X. The net is at X = 0.");
                    return false;
                }
            }
            if (count[0] == 0 || count[1] == 0)
            {
                Debug.LogWarning("ChaseReturnDemo: " + (count[0] == 0 ? "'" + teamOne.name + "'" : "'" + teamTwo.name + "'") +
                                 " has no characters with a PlayerRunner under it.");
                return false;
            }
            if (side[0] == side[1])
            {
                Debug.LogWarning("ChaseReturnDemo: '" + teamOne.name + "' and '" + teamTwo.name + "' start on the same side of the net. " +
                                 "One team must have X < 0 and the other X > 0.");
                return false;
            }
            if (count[0] != count[1])
            {
                Debug.LogWarning("ChaseReturnDemo: the teams have different sizes (" + count[0] + " and " + count[1] + "). Playing anyway.");
            }
            Debug.Log("ChaseReturnDemo: '" + teamOne.name + "' (" + count[0] + " players) plays on the " + (side[0] < 0 ? "X < 0" : "X > 0") +
                      " side, '" + teamTwo.name + "' (" + count[1] + " players) on the " + (side[1] < 0 ? "X < 0" : "X > 0") + " side.");
            return true;
        }

        private void TintTeams()
        {
            if (teamOne == null && teamTwo == null) return;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            for (int i = 0; i < _all.Length; i++)
            {
                if (_teamIndex[i] < 0) continue;
                Color c = _teamIndex[i] == 0 ? teamOneColor : teamTwoColor;
                Renderer[] renderers = _all[i].GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    renderers[r].GetPropertyBlock(block);
                    block.SetColor("_BaseColor", c); // URP / HDRP shaders
                    block.SetColor("_Color", c);     // built-in shaders
                    renderers[r].SetPropertyBlock(block);
                }
            }
        }

        // ------------------------------------------------------------------ floor and ball size

        /// <summary>World height of the top of the floor: what you can see (renderer), else its collider, else its position.</summary>
        private float ResolveFloorHeight()
        {
            if (floor == null)
            {
                // Not assigned: try the obvious names before giving up.
                GameObject found = GameObject.Find("Floor");
                if (found == null) found = GameObject.Find("Ground");
                if (found != null)
                {
                    floor = found.transform;
                    Debug.LogWarning("ChaseReturnDemo: no Floor assigned, so I used the object named '" + found.name +
                                     "'. Drag your floor into the Floor field to be sure.");
                }
            }
            if (floor == null)
            {
                Debug.LogWarning("ChaseReturnDemo: no Floor assigned, so the floor is assumed to be at world Y = 0. " +
                                 "Drag your floor object into the Floor field so the ball lands on its surface.");
                return 0f;
            }

            float y;
            string source;
            Renderer r = floor.GetComponentInChildren<Renderer>();
            Collider c = floor.GetComponentInChildren<Collider>();
            if (r != null) { y = r.bounds.max.y; source = "its renderer"; }
            else if (c != null) { y = c.bounds.max.y; source = "its collider"; }
            else { y = floor.position.y; source = "its position"; }

            Debug.Log("ChaseReturnDemo: floor surface is at world Y = " + y.ToString("F3") + " (from " + source + " of '" + floor.name + "').");
            return y;
        }

        /// <summary>
        /// This script moves the ball by setting its position every step. Anything else that moves it breaks that:
        ///  - a Rigidbody with gravity keeps adding downward speed while the script teleports the ball, and when the
        ///    rally ends that stored speed carries it straight through a thin floor, and the net has no collider to stop it;
        ///  - BallPhysicsDriver (the single-shot demo) does not know about the net or this floor.
        /// So a Rigidbody is made kinematic (no gravity, not moved by physics) and BallPhysicsDriver is switched off.
        /// </summary>
        private void PrepareBall()
        {
            Rigidbody body = ball.GetComponentInChildren<Rigidbody>();
            if (body != null && (!body.isKinematic || body.useGravity))
            {
                body.isKinematic = true;
                body.useGravity = false;
                Debug.LogWarning("ChaseReturnDemo: the ball had a Rigidbody that Unity's physics was moving (gravity). " +
                                 "I made it Kinematic with Use Gravity off. It is cleaner to remove the Rigidbody from the ball.");
            }

#if UNITY_2022_2_OR_NEWER
            BallPhysicsDriver[] drivers = FindObjectsByType<BallPhysicsDriver>(FindObjectsSortMode.None);
#else
            BallPhysicsDriver[] drivers = FindObjectsOfType<BallPhysicsDriver>();
#endif
            for (int i = 0; i < drivers.Length; i++)
            {
                if (drivers[i].enabled)
                {
                    drivers[i].enabled = false;
                    Debug.LogWarning("ChaseReturnDemo: BallPhysicsDriver on '" + drivers[i].name + "' was also moving the ball. I switched it off. " +
                                     "Untick it yourself so it is clear which script is in charge.");
                }
            }

            Debug.Log("ChaseReturnDemo: components on the ball: " + ComponentList(ball) + ".");
        }

        private static string ComponentList(Transform t)
        {
            Component[] all = t.GetComponents<Component>();
            string list = "";
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue; // a missing script
                list += (list.Length > 0 ? ", " : "") + all[i].GetType().Name;
            }
            return list;
        }

        /// <summary>
        /// The physics tracks the ball's CENTRE and uses a 0.105 m radius. Two things can make the ball on screen
        /// sink into the floor even though the physics is right, and both are corrected here:
        ///  - the model's pivot is not at its centre (common for imported ball models): the offset is removed;
        ///  - the ball is bigger than 0.21 m (a default Unity sphere is 1 m): it is lifted so its bottom rests on the floor.
        /// Setting the ball's Scale to 0.21 is still the proper fix (the warning says so).
        /// </summary>
        private void MeasureBall()
        {
            _ballPivotOffset = Vector3.zero;
            _ballLift = 0f;
            _ballMeasured = false;
            MeshRenderer mr = ball.GetComponentInChildren<MeshRenderer>();
            if (mr == null) return;

            Bounds bounds = mr.bounds;
            _ballPivotOffset = ball.position - bounds.center;
            float visualRadius = bounds.extents.y;
            _ballVisualRadius = visualRadius;
            _ballMeasured = true;
            float physicsRadius = (float)_config.Radius;

            if (_ballPivotOffset.magnitude > 0.02f)
            {
                Debug.LogWarning("ChaseReturnDemo: the ball's pivot is " + _ballPivotOffset.magnitude.ToString("F2") +
                                 " m away from the middle of the ball you can see. The demo compensates, but it is cleaner to centre the pivot.");
            }
            if (Mathf.Abs(visualRadius - physicsRadius) > 0.02f)
            {
                float scale = ball.lossyScale.y * physicsRadius / visualRadius;
                if (visualRadius > physicsRadius) _ballLift = visualRadius - physicsRadius;
                Debug.LogWarning("ChaseReturnDemo: the ball on screen has a radius of " + visualRadius.ToString("F3") +
                                 " m but the physics uses " + physicsRadius.ToString("F3") + " m. " +
                                 (visualRadius > physicsRadius ? "The demo lifts it so it rests on the floor, but it will look too big and the arcs will look off. " : "It will look like it floats above the floor. ") +
                                 "For a default Unity sphere set the ball's Scale to " + scale.ToString("F2") + " on every axis.");
            }
        }

        /// <summary>Prints where the ball actually ended up, so a ball that looks sunk can be checked against the floor.</summary>
        private void ReportBallRest()
        {
            if (!_ballMeasured) return;
            float bottom = (ball.position.y - _ballPivotOffset.y) - _ballVisualRadius;
            Debug.Log("ChaseReturnDemo: the ball came to rest with its lowest point at world Y = " + bottom.ToString("F3") +
                      "; the floor surface is at world Y = " + _floorY.ToString("F3") + ".");
        }

        // ------------------------------------------------------------------ coordinates

        // Simulation Y = 0 is the floor surface; world Y = simulation Y + floor height.
        private Vec3d ToSim(Vector3 v) { return new Vec3d(v.x, v.y - _floorY, v.z); }
        private Vector3 ToWorld(Vec3d v) { return new Vector3((float)v.X, (float)v.Y + _floorY, (float)v.Z); }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(_status)) return;
            GUI.Label(new Rect(12f, 10f, 600f, 24f), _status);
        }
    }
}