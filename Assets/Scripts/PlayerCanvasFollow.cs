using UnityEngine;

[DefaultExecutionOrder(110)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public sealed class PlayerCanvasFollow : MonoBehaviour
{
    [Tooltip("How quickly the canvas catches up to the player's head.")]
    [SerializeField, Min(0.01f)] private float followSharpness = 14f;
    [Tooltip("World-space distance at which a teleport snaps the canvas to the player.")]
    [SerializeField, Min(0.01f)] private float snapDistance = 3f;

    private Vector3 _localAnchor;
    private Vector3 _followPosition;

    private void Awake()
    {
        _localAnchor = transform.localPosition;
    }

    private void OnEnable()
    {
        _followPosition = transform.position;
    }

    private void LateUpdate()
    {
        Transform player = transform.parent;
        if (player == null)
            return;

        Vector3 target = player.TransformPoint(_localAnchor);
        float blend = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);

        // Keep the previous world position independent of the inherited player motion.
        _followPosition = (target - _followPosition).sqrMagnitude > snapDistance * snapDistance
            ? target
            : Vector3.Lerp(_followPosition, target, blend);

        Camera camera = Camera.main;
        Quaternion rotation = camera != null ? camera.transform.rotation : transform.rotation;
        transform.SetPositionAndRotation(_followPosition, rotation);
    }
}
