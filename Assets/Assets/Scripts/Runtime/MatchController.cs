using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using BenchToBanner.Match;
using BenchToBanner.Physics;
using BenchToBanner.Sim;

namespace BenchToBanner.Runtime
{
    /// <summary>
    /// Plays a full 6v6 match: you control ONE player, the AI plays the other eleven.
    /// This script only (1) reads your input, (2) steps MatchSim at the fixed rate, (3) places the 12 characters and the ball,
    /// (4) draws a scoreboard. All rules and decisions live in MatchSim (no Unity code), so the same seed and the same
    /// inputs always give the same match.
    ///
    /// Setup (see SPRINT2_SETUP.md): put this on an empty GameObject, assign the ball, the 12 characters (each with a
    /// PlayerRunner) and the camera. Team A = ids 1..6 (you are one of them), Team B = ids 11..16.
    /// Controls (new Input System or old Input Manager, whichever the project uses): WASD moves, Left Shift dives, Space is the action button (see
    /// HumanControls: play the ball, jump, attack). The ARROW KEYS aim (see AimZones): up = back of the court, down = front,
    /// left/right as you see them, none = the middle. Serve: Enter (or click) = float, hold Space and release = sky ball.
    /// Tick Aim With Mouse for the old scheme: the ball goes to the floor point under the cursor.
    /// "Up" always means towards the net, whichever side you are on.
    /// </summary>
    public sealed class MatchController : MonoBehaviour
    {
        [Header("Scene objects")]
        [SerializeField] private Transform ball;
        [Tooltip("Team A, six characters in order: they become player ids 1..6.")]
        [SerializeField] private PlayerRunner[] teamA = new PlayerRunner[6];
        [Tooltip("Team B, six characters in order: they become player ids 11..16.")]
        [SerializeField] private PlayerRunner[] teamB = new PlayerRunner[6];
        [SerializeField] private Camera viewCamera;
        [Tooltip("Your floor object (cube or plane). The ball lands on, and characters stand on, the TOP of what you can see. Empty = looks for an object called Floor.")]
        [SerializeField] private Transform floor;

        [Header("Match")]
        [SerializeField] private int seed = 12345;
        [Tooltip("Which Team A player you control: 1..6. Use 0 for an AI-only demo.")]
        [SerializeField] private int yourPlayer = 4;
        [Tooltip("Which team serves first: 0 = Team A, 1 = Team B.")]
        [SerializeField] private int firstServer = 0;
        [SerializeField] private int bestOf = 5;
        [SerializeField] private bool showDebug = false;

        [Header("Aiming")]
        [Tooltip("Off (default): aim with the arrow keys (up = back of the court, down = front, left/right as you see them) and move with WASD only. " +
                 "On: the old scheme, aim with the mouse and move with WASD or the arrows.")]
        [SerializeField] private bool aimWithMouse = false;

        private MatchSim _sim;
        private FixedStepClock _clock;
        private readonly Dictionary<int, PlayerRunner> _runner = new Dictionary<int, PlayerRunner>();
        private string _lastEvent = "";
        private bool _spacePressed, _spaceReleased, _clickQueued, _diveQueued;   // presses seen between two simulation steps
        private readonly HumanControls _controls = new HumanControls();
        private bool _spaceHeld;
        private int _zoneX, _zoneY;   // the arrow keys held right now: x = left -1 / right +1, y = down (front) -1 / up (back) +1
        private Vec3d _aim = Vec3d.Zero;

        private float _floorY;      // world height of the floor surface; simulation Y = world Y - _floorY
        private float _ballLift;    // raises an oversized ball so its bottom rests on the floor

        public MatchSim Sim { get { return _sim; } }
        /// <summary>The aim direction held right now (left -1, right +1 / front -1, back +1). Both 0 = the middle.</summary>
        public int AimZoneX { get { return _zoneX; } }
        public int AimZoneY { get { return _zoneY; } }
        /// <summary>World height of the floor surface (the sim's Y = 0).</summary>
        public float FloorY { get { return _floorY; } }

        private void Start()
        {
            if (ball == null || teamA == null || teamB == null || teamA.Length != 6 || teamB.Length != 6)
            {
                Debug.LogError("MatchController: assign the ball and exactly 6 characters in each team.");
                enabled = false;
                return;
            }
            for (int i = 0; i < 6; i++)
            {
                if (teamA[i] == null || teamB[i] == null)
                {
                    Debug.LogError("MatchController: a team slot is empty (every character needs a PlayerRunner).");
                    enabled = false;
                    return;
                }
            }
            if (viewCamera == null) viewCamera = Camera.main;

            _floorY = ResolveFloorHeight();
            PrepareBall();
            StartMatch(seed);
        }

        /// <summary>Start a fresh match with the given seed.</summary>
        public void StartMatch(int newSeed)
        {
            SimConfig cfg = new SimConfig();
            cfg.Seed = (ulong)newSeed;
            cfg.HumanPlayer = yourPlayer >= 1 && yourPlayer <= 6 ? yourPlayer : -1;
            cfg.FirstServer = firstServer == 1 ? 1 : 0;
            cfg.BestOf = bestOf;
            _sim = new MatchSim(cfg);
            _clock = new FixedStepClock(_sim.Config.Ball.TimeStep);

            _runner.Clear();
            for (int i = 0; i < 6; i++)
            {
                _runner[cfg.Team0[i]] = teamA[i];
                _runner[cfg.Team1[i]] = teamB[i];
            }
            Render();
        }

        private void Update()
        {
            if (_sim == null) return;

            ReadPressedKeys();
            if (aimWithMouse) ReadAim();

            int steps = _clock.Advance(Time.deltaTime);
            for (int i = 0; i < steps; i++)
            {
                _sim.Step(BuildInput((float)_clock.StepSeconds));
                _spacePressed = _spaceReleased = _clickQueued = _diveQueued = false;   // a press counts for one step only
                DrainEvents();
            }
            Render();
        }

        // ------------------------------------------------------------------ input

        private void ReadPressedKeys()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.spaceKey.wasPressedThisFrame) _spacePressed = true;
                if (kb.spaceKey.wasReleasedThisFrame) _spaceReleased = true;
                _spaceHeld = kb.spaceKey.isPressed;
                if (kb.leftShiftKey.wasPressedThisFrame) _diveQueued = true;
                if (kb.enterKey.wasPressedThisFrame) _clickQueued = true;           // float serve without the mouse
                if (kb.f1Key.wasPressedThisFrame) showDebug = !showDebug;
                _zoneX = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0);
                _zoneY = (kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? 1 : 0);
            }
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) _clickQueued = true;
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Space)) _spacePressed = true;
            if (Input.GetKeyUp(KeyCode.Space)) _spaceReleased = true;
            _spaceHeld = Input.GetKey(KeyCode.Space);
            if (Input.GetKeyDown(KeyCode.LeftShift)) _diveQueued = true;
            if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return)) _clickQueued = true;
            if (Input.GetKeyDown(KeyCode.F1)) showDebug = !showDebug;
            _zoneX = (Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            _zoneY = (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
#endif
        }

        private void ReadAim()
        {
            if (viewCamera == null) return;
#if ENABLE_INPUT_SYSTEM || ENABLE_LEGACY_INPUT_MANAGER
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current == null) return;
            Vector2 mp = Mouse.current.position.ReadValue();
            Ray ray = viewCamera.ScreenPointToRay(new Vector3(mp.x, mp.y, 0f));
#else
            Ray ray = viewCamera.ScreenPointToRay(Input.mousePosition);
#endif
            if (Mathf.Abs(ray.direction.y) > 1e-4f)
            {
                float t = (_floorY - ray.origin.y) / ray.direction.y;
                if (t > 0f)
                {
                    Vector3 p = ray.origin + ray.direction * t;
                    _aim = new Vec3d(p.x, 0.0, p.z);
                }
            }
#endif
        }

        private HumanInput BuildInput(float dt)
        {
            RawControls raw = new RawControls();
            if (_sim.HumanPlayer < 0) return new HumanInput();
#if ENABLE_INPUT_SYSTEM || ENABLE_LEGACY_INPUT_MANAGER
#if ENABLE_INPUT_SYSTEM
            float right = 0f, up = 0f;
            Keyboard k = Keyboard.current;
            if (k != null)
            {
                bool arrows = aimWithMouse;   // the arrows aim in the default scheme, so they must not also move you
                right = (k.dKey.isPressed || (arrows && k.rightArrowKey.isPressed) ? 1f : 0f) - (k.aKey.isPressed || (arrows && k.leftArrowKey.isPressed) ? 1f : 0f);
                up = (k.wKey.isPressed || (arrows && k.upArrowKey.isPressed) ? 1f : 0f) - (k.sKey.isPressed || (arrows && k.downArrowKey.isPressed) ? 1f : 0f);
            }
#else
            bool arrows = aimWithMouse;
            float right = (Input.GetKey(KeyCode.D) || (arrows && Input.GetKey(KeyCode.RightArrow)) ? 1f : 0f) - (Input.GetKey(KeyCode.A) || (arrows && Input.GetKey(KeyCode.LeftArrow)) ? 1f : 0f);
            float up = (Input.GetKey(KeyCode.W) || (arrows && Input.GetKey(KeyCode.UpArrow)) ? 1f : 0f) - (Input.GetKey(KeyCode.S) || (arrows && Input.GetKey(KeyCode.DownArrow)) ? 1f : 0f);
#endif
            int side = _sim.HumanSide;
            // Net is at X = 0, so "towards the net" is -side in X. Rightness is side * z (the world is left-handed).
            raw.MoveX = -side * up;
            raw.MoveZ = side * right;
            double len = System.Math.Sqrt(raw.MoveX * raw.MoveX + raw.MoveZ * raw.MoveZ);
            if (len > 1.0) { raw.MoveX /= len; raw.MoveZ /= len; }
#endif
            raw.SpacePressed = _spacePressed;
            raw.SpaceReleased = _spaceReleased;
            raw.SpaceHeld = _spaceHeld;
            raw.Click = _clickQueued;
            raw.Dive = _diveQueued;
            raw.AimX = _aim.X;
            raw.AimZ = _aim.Z;
            raw.UseZone = !aimWithMouse;
            raw.ZoneX = _zoneX;
            raw.ZoneY = _zoneY;
            return _controls.Map(_sim, raw, dt);
        }

        // ------------------------------------------------------------------ output

        private void Render()
        {
            foreach (KeyValuePair<int, PlayerRunner> kv in _runner)
            {
                PlayerBody b = _sim.Body(kv.Key);
                Vector3 pos = new Vector3((float)b.Position.X, _floorY + (float)b.Position.Y + kv.Value.FootOffset, (float)b.Position.Z);
                Vector3 heading = new Vector3((float)b.Velocity.X, 0f, (float)b.Velocity.Z);
                if (b.IsDown && b.Facing.X * b.Facing.X + b.Facing.Z * b.Facing.Z > 0.0)
                    heading = new Vector3((float)b.Facing.X, 0f, (float)b.Facing.Z);
                kv.Value.Apply(pos, (float)b.HorizontalSpeed, heading, b.IsAirborne);
            }
            BallState s = _sim.Ball;
            ball.position = new Vector3((float)s.Position.X, _floorY + (float)s.Position.Y + _ballLift, (float)s.Position.Z);
        }

        private void DrainEvents()
        {
            List<SimEvent> events = _sim.DrainEvents();
            for (int i = 0; i < events.Count; i++)
            {
                SimEvent e = events[i];
                if (e.Kind == SimEventKind.Fault) _lastEvent = "Fault: " + (FaultKind)e.Detail;
                else if (e.Kind == SimEventKind.Point) _lastEvent = "Point: " + (e.Team == 0 ? "Team A" : "Team B");
                else if (e.Kind == SimEventKind.SetEnd) _lastEvent = "Set won by " + (e.Team == 0 ? "Team A" : "Team B");
                else if (e.Kind == SimEventKind.MatchEnd) _lastEvent = "Match won by " + (e.Team == 0 ? "Team A" : "Team B");
                else if (e.Kind == SimEventKind.NetHit) _lastEvent = "Net";
                else if (e.Kind == SimEventKind.Block) _lastEvent = "Block";
                else if (e.Kind == SimEventKind.ServeTimeout) _lastEvent = "Serve timed out";
                if (showDebug) Debug.Log("[sim " + _sim.Tick + "] " + e.Kind + " team " + e.Team + " player " + e.Player + " detail " + e.Detail);
            }
        }

        private void OnGUI()
        {
            if (_sim == null) return;
            MatchScore sc = _sim.Match.Score;
            GUIStyle big = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            GUIStyle small = new GUIStyle(GUI.skin.label) { fontSize = 14 };

            GUI.Box(new Rect(10, 10, 300, 120), GUIContent.none);
            GUI.Label(new Rect(20, 14, 280, 30), "A " + sc.Points(0) + "  -  " + sc.Points(1) + " B", big);
            GUI.Label(new Rect(20, 46, 280, 24), "Set " + sc.CurrentSet + "   (sets " + sc.Sets(0) + " - " + sc.Sets(1) + ")   to " + sc.TargetPoints, small);
            GUI.Label(new Rect(20, 68, 280, 24), "Serving: " + (_sim.ServingTeam == 0 ? "Team A" : "Team B"), small);
            GUI.Label(new Rect(20, 90, 280, 24), _lastEvent, small);

            if (_sim.Phase == SimPhase.SetBreak)
                Banner("Set over  -  sides switched", big);
            else if (_sim.Phase == SimPhase.MatchOver)
                Banner((sc.MatchWinner == 0 ? "Team A" : "Team B") + " wins the match " + sc.Sets(0) + " - " + sc.Sets(1), big);
            else if (_sim.Phase == SimPhase.Ready && _sim.HumanPlayer >= 0 && _sim.Match.SideOfTeam(_sim.ServingTeam) == _sim.HumanSide
                     && _sim.TeamOf(_sim.HumanPlayer) == _sim.ServingTeam)
                Banner("Your serve: arrows aim. Enter or click = float, hold Space and release = sky ball, tap Space then Enter in the air = jump serve", small);

            if (showDebug)
                GUI.Label(new Rect(10, 140, 600, 24), "tick " + _sim.Tick + "  phase " + _sim.Phase + "  hash " + _sim.StateHash(), small);
        }

        // ------------------------------------------------------------------ floor and ball setup

        private float ResolveFloorHeight()
        {
            if (floor == null)
            {
                GameObject found = GameObject.Find("Floor");
                if (found == null) found = GameObject.Find("Ground");
                if (found != null) floor = found.transform;
            }
            if (floor == null)
            {
                Debug.LogWarning("MatchController: no Floor assigned, so the floor is assumed to be at world Y = 0. Drag your floor into the Floor field.");
                return 0f;
            }
            Renderer r = floor.GetComponentInChildren<Renderer>();
            Collider c = floor.GetComponentInChildren<Collider>();
            float y = r != null ? r.bounds.max.y : (c != null ? c.bounds.max.y : floor.position.y);
            Debug.Log("MatchController: floor surface at world Y = " + y.ToString("F3") + ". The code's net top is at world Y = " + (y + _netTop()).ToString("F3") + ": your visible net should match it.");
            return y;
        }

        private float _netTop() { return (float)new SimConfig().Court.NetHeight; }

        // Unity's physics must not move the ball (the sim does), and an oversized ball must not sink into the floor.
        private void PrepareBall()
        {
            Rigidbody body = ball.GetComponentInChildren<Rigidbody>();
            if (body != null) { body.isKinematic = true; body.useGravity = false; }

            BallPhysicsDriver[] drivers = ball.GetComponentsInChildren<BallPhysicsDriver>();
            for (int i = 0; i < drivers.Length; i++) drivers[i].enabled = false;
            ChaseReturnDemo[] demos = Object.FindObjectsOfType<ChaseReturnDemo>();
            for (int i = 0; i < demos.Length; i++) if (demos[i].enabled) { demos[i].enabled = false; Debug.LogWarning("MatchController: switched off ChaseReturnDemo on '" + demos[i].name + "'."); }

            _ballLift = 0f;
            Renderer r = ball.GetComponentInChildren<Renderer>();
            if (r != null)
            {
                float visualRadius = r.bounds.extents.y;
                double physicsRadius = new SimConfig().Ball.Radius;
                if (visualRadius > physicsRadius) _ballLift = visualRadius - (float)physicsRadius;
            }
        }

        private static void Banner(string text, GUIStyle style)
        {
            GUI.Label(new Rect(0, Screen.height * 0.12f, Screen.width, 40), text,
                      new GUIStyle(style) { alignment = TextAnchor.MiddleCenter });
        }
    }
}