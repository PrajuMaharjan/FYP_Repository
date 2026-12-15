using UnityEngine;

namespace BenchToBanner.Runtime
{
    /// <summary>
    /// Third-person camera that sits behind the player you control and looks towards the net.
    /// Put it on the Main Camera (and untick FreeFlyCamera, which fights over the camera and the same keys).
    ///
    /// "Behind" means away from the net: if you are on the X &lt; 0 side the camera sits at lower X, looking towards +X, and the
    /// other way round on the other side. After a side switch it swings round smoothly.
    /// The mouse aim still works because the camera is an ordinary perspective camera looking at the floor.
    /// </summary>
    public sealed class PlayerFollowCamera : MonoBehaviour
    {
        [SerializeField] private MatchController match;
        [Tooltip("How far behind the player (m).")]
        [SerializeField] private float distance = 7f;
        [Tooltip("How high above the floor (m).")]
        [SerializeField] private float height = 5f;
        [Tooltip("How far ahead of the player, towards the net, the camera looks (m).")]
        [SerializeField] private float lookAhead = 4f;
        [Tooltip("Higher = the camera follows more tightly.")]
        [SerializeField] private float followSharpness = 6f;
        [Tooltip("Follow the player sideways too (0 = stay centred on the court, 1 = fully follow).")]
        [Range(0f, 1f)] [SerializeField] private float sidewaysFollow = 0.8f;

        private Vector3 _focus;
        private bool _haveFocus;

        private void LateUpdate()
        {
            if (match == null || match.Sim == null || match.Sim.HumanPlayer < 0) return;

            BenchToBanner.Physics.PlayerBody body = match.Sim.Body(match.Sim.HumanPlayer);
            int side = match.Sim.HumanSide;                       // -1: X < 0, +1: X > 0. The net is at X = 0.

            Vector3 target = new Vector3((float)body.Position.X, match.FloorY, (float)body.Position.Z * sidewaysFollow);
            if (!_haveFocus) { _focus = target; _haveFocus = true; }
            _focus = Vector3.Lerp(_focus, target, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));

            Vector3 towardsNet = new Vector3(-side, 0f, 0f);
            Vector3 wanted = _focus - towardsNet * distance + new Vector3(0f, height, 0f);
            transform.position = Vector3.Lerp(transform.position, wanted, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));

            Vector3 lookAt = _focus + towardsNet * lookAhead;
            Quaternion rot = Quaternion.LookRotation(lookAt - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));
        }
    }
}