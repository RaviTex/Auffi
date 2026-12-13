using UnityEngine;

[DisallowMultipleComponent]
public sealed class CowGrounding : MonoBehaviour
{
    [SerializeField] private Renderer[] hooves;
    [SerializeField] private LayerMask groundMask = 1 << 7;
    [SerializeField, Min(0f)] private float rotationSpeed = 8f;

    private const float RayStartHeight = 5f;
    private const float GroundCheckDistance = 15f;

    private AnimalTravel _travel;

    private void Awake()
    {
        _travel = GetComponent<AnimalTravel>();
    }

    private void LateUpdate()
    {
        if (hooves == null || hooves.Length == 0)
            return;

        Vector3 normal = Vector3.zero;
        float rayStartY = transform.position.y + RayStartHeight;
        foreach (Renderer hoof in hooves)
        {
            if (TrySampleGround(hoof, rayStartY, out RaycastHit hit))
                normal += hit.normal;
        }

        if (normal.sqrMagnitude < 0.0001f)
            return;

        normal.Normalize();
        Vector3 heading = _travel != null ? _travel.DesiredForward : transform.forward;
        Vector3 forward = Vector3.ProjectOnPlane(heading, normal);
        if (forward.sqrMagnitude > 0.0001f)
        {
            Quaternion target = Quaternion.LookRotation(forward, normal);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, rotationSpeed * Time.deltaTime);
        }

        // Sample the post-animation pose after aligning it to the slope.
        // The largest correction keeps the lowest planted hoof above the terrain.
        float correction = float.NegativeInfinity;
        foreach (Renderer hoof in hooves)
        {
            if (TrySampleGround(hoof, rayStartY, out RaycastHit hit))
                correction = Mathf.Max(correction, hit.point.y - hoof.bounds.min.y);
        }

        if (!float.IsNegativeInfinity(correction))
            transform.position += Vector3.up * correction;
    }

    private bool TrySampleGround(Renderer hoof, float rayStartY, out RaycastHit hit)
    {
        hit = default;
        if (hoof == null)
            return false;

        Vector3 origin = hoof.bounds.center;
        origin.y = rayStartY;
        return Physics.Raycast(origin, Vector3.down, out hit, GroundCheckDistance, groundMask,
            QueryTriggerInteraction.Ignore);
    }
}
