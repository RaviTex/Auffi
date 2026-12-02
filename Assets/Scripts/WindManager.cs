using UnityEngine;

// Owns the global wind state used by the Auffi/Wind Unlit shader and the leaf
// particles. Every tree and bush shares the same wind, so the whole level reacts
// to one consistent direction.
[DefaultExecutionOrder(-50)]
public class WindManager : MonoBehaviour
{
    [Header("Wind")]
    [Tooltip("Base horizontal wind direction in degrees. 0 = world +Z, 90 = world +X.")]
    [SerializeField, Range(0f, 360f)] private float windDirection = 70f;

    [Tooltip("Overall wind strength. Also drives the wind shader and the leaves.")]
    [SerializeField, Range(0f, 2f)] private float windStrength = 1f;

    [Tooltip("Total left/right sweep of the wind direction in degrees. 45 means the wind swings 45 degrees in total.")]
    [SerializeField, Range(0f, 180f)] private float windRange = 45f;

    [Tooltip("How quickly the wind direction sweeps from one side to the other.")]
    [SerializeField, Min(0f)] private float windSwaySpeed = 1.2f;

    [Header("Sway")]
    [Tooltip("Horizontal displacement in metres for the fully bent upper part of a plant.")]
    [SerializeField, Range(0f, 2f)] private float bendAmount = 0.45f;
    [Tooltip("How fast the plants sway back and forth.")]
    [SerializeField, Min(0f)] private float swayFrequency = 1.1f;
    [Tooltip("How much the wind strength rises and falls over time.")]
    [SerializeField, Range(0f, 1f)] private float gustStrength = 0.5f;
    [Tooltip("How fast the gusts roll through the level.")]
    [SerializeField, Min(0f)] private float gustFrequency = 0.15f;

    private static readonly int DirectionId = Shader.PropertyToID("_AuffiWindDirection");
    private static readonly int StrengthId = Shader.PropertyToID("_AuffiWindStrength");
    private static readonly int RangeId = Shader.PropertyToID("_AuffiWindRange");
    private static readonly int BendId = Shader.PropertyToID("_AuffiWindBend");
    private static readonly int FrequencyId = Shader.PropertyToID("_AuffiWindFrequency");
    private static readonly int GustStrengthId = Shader.PropertyToID("_AuffiWindGustStrength");
    private static readonly int GustFrequencyId = Shader.PropertyToID("_AuffiWindGustFrequency");

    public static WindManager Instance { get; private set; }

    public float WindDirectionDegrees
    {
        get => windDirection;
        set => windDirection = Mathf.Repeat(value, 360f);
    }

    public float WindStrength
    {
        get => windStrength;
        set => windStrength = Mathf.Max(0f, value);
    }

    public float WindRange
    {
        get => windRange;
        set => windRange = Mathf.Max(0f, value);
    }

    public float WindSwaySpeed
    {
        get => windSwaySpeed;
        set => windSwaySpeed = Mathf.Max(0f, value);
    }

    // The base direction comes from the inspector angle. The range sweeps that
    // direction left and right over time so particles and the wind shader share
    // the same visible side-to-side motion.
    public Vector3 GetCurrentWindDirection()
    {
        float baseRadians = windDirection * Mathf.Deg2Rad;
        Vector3 baseDirection = new Vector3(Mathf.Sin(baseRadians), 0f, Mathf.Cos(baseRadians));

        float sweep = Mathf.Sin(Time.time * windSwaySpeed) * (windRange * 0.5f);
        return Quaternion.Euler(0f, sweep, 0f) * baseDirection;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[WindManager] Another WindManager already exists. Using the first instance.");
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnEnable()
    {
        Apply();
    }

    private void OnValidate()
    {
        Apply();
    }

    private void Update()
    {
        Apply();
    }

    private void Apply()
    {
        Vector3 direction = GetCurrentWindDirection();
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector3.forward;
        else
            direction.Normalize();

        Shader.SetGlobalVector(DirectionId, new Vector4(direction.x, 0f, direction.z, 0f));
        Shader.SetGlobalFloat(StrengthId, windStrength);
        Shader.SetGlobalFloat(RangeId, windRange);
        Shader.SetGlobalFloat(BendId, bendAmount);
        Shader.SetGlobalFloat(FrequencyId, swayFrequency);
        Shader.SetGlobalFloat(GustStrengthId, gustStrength);
        Shader.SetGlobalFloat(GustFrequencyId, gustFrequency);
    }
}
