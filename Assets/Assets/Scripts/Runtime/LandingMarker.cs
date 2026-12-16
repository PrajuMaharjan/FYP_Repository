using UnityEngine;
using BenchToBanner.Physics;
using BenchToBanner.Sim;

namespace BenchToBanner.Runtime
{
    /// <summary>
    /// Draws a ring on the floor where the ball is going to land, so you can see where to run.
    /// Green = the ball would land in, red = it would land out. It uses the same ball physics as the match, so it is exact
    /// (until a player touches the ball and changes its flight, when the ring jumps to the new spot).
    ///
    /// No art needed: the ring is built in code. Put this on any GameObject, assign the Match object.
    /// </summary>
    public sealed class LandingMarker : MonoBehaviour
    {
        [SerializeField] private MatchController match;
        [SerializeField] private float outerRadius = 0.5f;
        [SerializeField] private float ringWidth = 0.1f;
        [SerializeField] private Color inColour = new Color(0.2f, 1f, 0.3f, 0.9f);
        [SerializeField] private Color outColour = new Color(1f, 0.25f, 0.2f, 0.9f);
        [Tooltip("Lift above the floor so the ring does not flicker against it (m).")]
        [SerializeField] private float lift = 0.02f;
        [Tooltip("Show the ring only after the ball has been served.")]
        [SerializeField] private bool onlyWhenLive = true;

        private GameObject _ring;
        private Material _material;

        private void Start()
        {
            _ring = new GameObject("Landing marker ring");
            _ring.transform.SetParent(transform, false);
            MeshFilter mf = _ring.AddComponent<MeshFilter>();
            MeshRenderer mr = _ring.AddComponent<MeshRenderer>();
            mf.sharedMesh = BuildRing(outerRadius, Mathf.Max(0.01f, outerRadius - ringWidth), 48);

            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            _material = new Material(sh);
            mr.sharedMaterial = _material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _ring.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_ring == null) return;
            MatchSim sim = match != null ? match.Sim : null;
            bool show = sim != null && !sim.BallDead && sim.Ball.Position.Y > 0.3
                        && (!onlyWhenLive || sim.Phase == SimPhase.Live);
            if (!show) { _ring.SetActive(false); return; }

            TrajectoryResult r = TrajectorySimulator.Simulate(sim.Ball.Position, sim.Ball.Velocity, sim.Config.Ball);
            Vec3d spot;
            if (r.HitNet) spot = r.NetHitPosition;             // the net stops it here and it drops
            else if (r.Landed) spot = r.LandingPosition;
            else { _ring.SetActive(false); return; }

            bool inside = r.HitNet ? false : sim.Config.Court.IsBallIn(spot);
            _material.color = inside ? inColour : outColour;
            _ring.transform.position = new Vector3((float)spot.X, match.FloorY + lift, (float)spot.Z);
            _ring.SetActive(true);
        }

        private static Mesh BuildRing(float outer, float inner, int segments)
        {
            Vector3[] v = new Vector3[segments * 2];
            int[] t = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                v[i * 2] = new Vector3(c * outer, 0f, s * outer);
                v[i * 2 + 1] = new Vector3(c * inner, 0f, s * inner);
                int n = (i + 1) % segments;
                int o0 = i * 2, i0 = i * 2 + 1, o1 = n * 2, i1 = n * 2 + 1;
                t[i * 6 + 0] = o0; t[i * 6 + 1] = o1; t[i * 6 + 2] = i0;
                t[i * 6 + 3] = i0; t[i * 6 + 4] = o1; t[i * 6 + 5] = i1;
            }
            Mesh m = new Mesh();
            m.vertices = v;
            m.triangles = t;
            m.RecalculateNormals();
            return m;
        }
    }
}