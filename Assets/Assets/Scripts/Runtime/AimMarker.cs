using UnityEngine;
using BenchToBanner.AI;
using BenchToBanner.Physics;
using BenchToBanner.Sim;

namespace BenchToBanner.Runtime
{
    /// <summary>
    /// A yellow ring on the floor showing where your next contact will go, for the arrow-key aim.
    ///   serving, or your 3rd touch: the zone you are holding on the other court (middle if no arrow)
    ///   your 1st touch: the setter
    ///   your 2nd touch: the hitter you are holding (nothing shown if no arrow: the AI picks)
    /// Put it on any GameObject and assign the Match object. The ring is built in code, no art needed.
    /// </summary>
    public sealed class AimMarker : MonoBehaviour
    {
        [SerializeField] private MatchController match;
        [SerializeField] private float outerRadius = 0.6f;
        [SerializeField] private float ringWidth = 0.12f;
        [SerializeField] private Color colour = new Color(1f, 0.9f, 0.1f, 0.95f);
        [SerializeField] private float lift = 0.03f;

        private GameObject _ring;

        private void Start()
        {
            _ring = new GameObject("Aim marker ring");
            _ring.transform.SetParent(transform, false);
            MeshFilter mf = _ring.AddComponent<MeshFilter>();
            MeshRenderer mr = _ring.AddComponent<MeshRenderer>();
            mf.sharedMesh = BuildRing(outerRadius, Mathf.Max(0.01f, outerRadius - ringWidth), 48);
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            Material m = new Material(sh);
            m.color = colour;
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _ring.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_ring == null) return;
            MatchSim sim = match != null ? match.Sim : null;
            if (sim == null || sim.HumanPlayer < 0 || sim.Phase == SimPhase.PointPause || sim.Phase == SimPhase.SetBreak || sim.Phase == SimPhase.MatchOver)
            { _ring.SetActive(false); return; }

            int side = sim.HumanSide;
            int zx = match.AimZoneX, zy = match.AimZoneY;
            Vec3d spot;
            if (sim.HumanIsServing) spot = AimZones.Opponent(side, zx, zy);
            else if (sim.Phase != SimPhase.Live || !sim.HumanBallOnOwnSide) { _ring.SetActive(false); return; }
            else
            {
                int touch = sim.HumanNextTouch;
                if (touch >= 3) spot = AimZones.Opponent(side, zx, zy);
                else if (touch == 1) spot = Formation.SetterSpot(side);
                else if (zx != 0 || zy != 0) spot = AimZones.SetTarget(side, zx);
                else { _ring.SetActive(false); return; }
            }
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