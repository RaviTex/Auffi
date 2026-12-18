using UnityEngine;

// Applies the global WindManager wind to leaf particles and lets the player kick
// grounded leaves back into the air. Attach this to a leaf particle system.
[DisallowMultipleComponent]
[RequireComponent(typeof(ParticleSystem))]
public class LeafWindController : MonoBehaviour
{
    [Header("Wind")]
    [Tooltip("How quickly airborne leaves are pushed towards the wind target.")]
    [SerializeField, Min(0f)] private float windAcceleration = 6f;

    [Tooltip("Forward horizontal wind speed at one unit of WindManager wind strength.")]
    [SerializeField, Min(0f)] private float maxWindSpeed = 1.6f;

    [Tooltip("Peak side-to-side wind speed at one unit of strength and a 45 degree wind range.")]
    [SerializeField, Min(0f)] private float lateralWindSpeed = 1.8f;

    [Tooltip("How fast each leaf swings left and right.")]
    [SerializeField, Min(0f)] private float lateralWindFrequency = 2.4f;

    [Tooltip("Particles slower than this are treated as resting on the ground.")]
    [SerializeField, Min(0f)] private float movingSpeedThreshold = 0.15f;

    [Header("Player Kick")]
    [Tooltip("Horizontal radius around the player in which resting leaves are kicked up.")]
    [SerializeField, Min(0f)] private float kickRadius = 0.9f;

    [Tooltip("Maximum height above the player's feet at which leaves can be kicked.")]
    [SerializeField, Min(0f)] private float kickHeight = 0.7f;

    [Tooltip("Leaves moving faster than this are already airborne and are not kicked again.")]
    [SerializeField, Min(0f)] private float kickSpeedThreshold = 0.75f;

    [SerializeField, Min(0f)] private float kickUpSpeedMin = 1.4f;
    [SerializeField, Min(0f)] private float kickUpSpeedMax = 2.8f;
    [SerializeField, Min(0f)] private float kickForwardSpeedMin = 0.3f;
    [SerializeField, Min(0f)] private float kickForwardSpeedMax = 1.8f;
    [SerializeField, Min(0f)] private float kickSideSpeed = 1.2f;
    [SerializeField, Min(0f)] private float kickSpread = 0.35f;

    [Tooltip("Maximum number of leaves launched in one frame. Staggers the pile so it does not leave as one block.")]
    [SerializeField, Min(1)] private int maxKicksPerFrame = 4;

    private ParticleSystem _particles;
    private ParticleSystem.Particle[] _buffer;
    private WindManager _windManager;
    private Transform _player;
    private Rigidbody _playerBody;

    private void Awake()
    {
        _particles = GetComponent<ParticleSystem>();
        _windManager = WindManager.Instance;

        if (_windManager == null)
            _windManager = FindFirstObjectByType<WindManager>();

        _buffer = new ParticleSystem.Particle[Mathf.Max(1, _particles.main.maxParticles)];
    }

    private void Start()
    {
        PlayerController player = FindFirstObjectByType<PlayerController>();
        if (player == null)
            return;

        _player = player.transform;
        _playerBody = player.GetComponent<Rigidbody>();
    }

    private void LateUpdate()
    {
        if (_particles == null || _particles.particleCount == 0)
            return;

        int capacity = Mathf.Max(1, _particles.main.maxParticles);
        if (_buffer == null || _buffer.Length < capacity)
            _buffer = new ParticleSystem.Particle[capacity];

        int count = _particles.GetParticles(_buffer);
        if (count <= 0)
            return;

        bool worldSpace = _particles.main.simulationSpace == ParticleSystemSimulationSpace.World;
        float strength = _windManager != null ? _windManager.WindStrength : 0f;
        float windAccel = windAcceleration * strength;
        Vector3 windDirectionWS = windAccel > 0f ? _windManager.GetCurrentWindDirection() : Vector3.forward;
        Vector3 windDirection = worldSpace
            ? windDirectionWS
            : _particles.transform.InverseTransformDirection(windDirectionWS);

        float dt = Time.deltaTime;
        float now = Time.time;
        float rangeFactor = windAccel > 0f ? Mathf.Clamp(_windManager.WindRange / 45f, 0f, 1.5f) : 0f;

        Vector3 playerPositionWS = _player != null ? _player.position : Vector3.zero;
        Vector3 playerPosition = worldSpace
            ? playerPositionWS
            : _particles.transform.InverseTransformPoint(playerPositionWS);

        Vector3 playerVelocityWS = _playerBody != null ? _playerBody.linearVelocity : Vector3.zero;
        playerVelocityWS.y = 0f;
        Vector3 playerVelocity = worldSpace
            ? playerVelocityWS
            : _particles.transform.InverseTransformDirection(playerVelocityWS);

        bool canKick = _player != null && playerVelocityWS.sqrMagnitude > 0.25f;
        Vector3 up = worldSpace ? Vector3.up : _particles.transform.InverseTransformDirection(Vector3.up);
        Vector3 sideDirection = Vector3.Cross(up, windDirection);
        if (sideDirection.sqrMagnitude < 0.0001f)
            sideDirection = Vector3.right;
        else
            sideDirection.Normalize();

        float sideSpeed = lateralWindSpeed * strength * rangeFactor;
        float kickRadiusSqr = kickRadius * kickRadius;
        float kickThresholdSqr = kickSpeedThreshold * kickSpeedThreshold;
        float movingThresholdSqr = movingSpeedThreshold * movingSpeedThreshold;
        int kicksThisFrame = 0;
        GrassInteraction grass = GrassInteraction.Collector;
        bool collectLeaves = grass != null;
        Matrix4x4 toWorld = Matrix4x4.identity;
        if (collectLeaves && !worldSpace)
        {
            var main = _particles.main;
            Transform space = main.simulationSpace == ParticleSystemSimulationSpace.Custom
                ? main.customSimulationSpace : transform;
            if (space != null)
                toWorld = space.localToWorldMatrix;
        }

        for (int i = 0; i < count; i++)
        {
            ParticleSystem.Particle particle = _buffer[i];
            Vector3 velocity = particle.velocity;
            float speedSqr = velocity.sqrMagnitude;

            // Collisions remove a leaf's velocity when it lands. Only steer moving
            // particles, otherwise the wind would slowly drag the whole pile away.
            if (windAccel > 0f && speedSqr > movingThresholdSqr)
            {
                // Give every leaf its own lateral phase and amplitude so they do
                // not all sweep left/right in lockstep.
                uint seed = particle.randomSeed;
                float phase = (seed & 1023u) * (Mathf.PI * 2f / 1024f);
                float amplitude = Mathf.Lerp(0.65f, 1.35f, ((seed >> 10) & 1023u) / 1023f);
                float forwardScale = Mathf.Lerp(0.7f, 1.3f, ((seed >> 20) & 1023u) / 1023f);
                float sideWave = Mathf.Sin(now * lateralWindFrequency + phase);
                float alongWave = Mathf.Sin(now * lateralWindFrequency * 0.73f + phase * 1.7f);

                // Oscillate along the wind as well as across it. The along-wind
                // term is what makes the leaves visibly travel left and right
                // instead of only being nudged off a straight fall line.
                float alongSpeed = strength * maxWindSpeed * forwardScale * (0.6f + 0.9f * rangeFactor * amplitude * alongWave);

                Vector3 targetVelocity =
                    windDirection * alongSpeed +
                    sideDirection * (sideWave * sideSpeed * amplitude);
                Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
                horizontal = Vector3.MoveTowards(horizontal, targetVelocity, windAccel * dt);
                velocity.x = horizontal.x;
                velocity.z = horizontal.z;
                particle.velocity = velocity;
            }

            if (canKick && kicksThisFrame < maxKicksPerFrame && speedSqr < kickThresholdSqr)
            {
                Vector3 offset = particle.position - playerPosition;
                offset.y = 0f;

                if (offset.sqrMagnitude <= kickRadiusSqr &&
                    particle.position.y <= playerPosition.y + kickHeight &&
                    particle.position.y >= playerPosition.y - 0.75f)
                {
                    Vector3 kickDirection = playerVelocity.sqrMagnitude > 0.0001f
                        ? playerVelocity.normalized
                        : Vector3.forward;

                    // Randomise height, forward travel and sideways travel per leaf.
                    // This breaks up the previous batch launch and makes the leaves
                    // land at noticeably different distances.
                    float upSpeed = Random.Range(kickUpSpeedMin, Mathf.Max(kickUpSpeedMin, kickUpSpeedMax));
                    float forwardSpeed = Random.Range(kickForwardSpeedMin, Mathf.Max(kickForwardSpeedMin, kickForwardSpeedMax));
                    float sideKick = Random.Range(-kickSideSpeed, kickSideSpeed);

                    Vector3 spread = Random.insideUnitSphere * kickSpread;
                    spread.y = Mathf.Abs(spread.y) * 0.35f;

                    particle.velocity =
                        kickDirection * forwardSpeed +
                        sideDirection * sideKick +
                        up * upSpeed +
                        spread;
                    kicksThisFrame++;
                }
            }

            if (collectLeaves)
                grass.AddLeaf(worldSpace ? particle.position : toWorld.MultiplyPoint3x4(particle.position));

            _buffer[i] = particle;
        }

        _particles.SetParticles(_buffer, count);
    }
}
