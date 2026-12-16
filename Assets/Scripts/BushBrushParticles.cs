using UnityEngine;

[RequireComponent(typeof(SphereCollider), typeof(ParticleSystem))]
public class BushBrushParticles : MonoBehaviour
{
    [SerializeField, Min(1)] private int leavesPerBrush = 8;

    private SphereCollider _foliage;
    private ParticleSystem _leaves;

    private void Awake()
    {
        _foliage = GetComponent<SphereCollider>();
        _leaves = GetComponent<ParticleSystem>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isActiveAndEnabled || other.isTrigger || other.GetComponentInParent<PlayerController>() == null)
            return;

        var burst = new ParticleSystem.EmitParams
        {
            position = _foliage.ClosestPoint(other.bounds.center),
            applyShapeToPosition = true
        };

        if (!_leaves.isPlaying)
            _leaves.Play(false);

        _leaves.Emit(burst, leavesPerBrush);
    }
}
