using UnityEngine;

// Sample the existing leaf simulation after Update, then publish the combined
// pressure of all trees and bushes after their LateUpdate callbacks.
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed class GrassInteraction : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float playerRadius = 0.9f;
    [SerializeField, Range(2, 32)] private int leavesPerPile = 4;
    [SerializeField, Min(0)] private float leafHeight = 0.35f;

    private const int Size = 128;
    private const float Cell = 0.5f;
    private const float Interval = 0.125f;
    private static readonly int PlayerId = Shader.PropertyToID("_GrassPlayer");
    private static readonly int MapId = Shader.PropertyToID("_GrassMap");
    private static readonly int PressureId = Shader.PropertyToID("_GrassPressure");

    private readonly byte[] _counts = new byte[Size * Size];
    private Texture2D _pressure;
    private Terrain _terrain;
    private float _terrainY;
    private Vector2 _origin;
    private float _nextSample;
    private bool _hasPile;

    // Only non-null on sampling frames. All emitters use the same grid.
    internal static GrassInteraction Collector { get; private set; }

    private void OnEnable()
    {
        _pressure = new Texture2D(Size, Size, TextureFormat.R8, false, true)
        {
            name = "Grass leaf pressure",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        _nextSample = 0;
    }

    private void Update()
    {
        if (Time.time < _nextSample)
            return;

        _nextSample = Time.time + Interval;
        _terrain = Terrain.activeTerrain;
        if (!_terrain)
        {
            Shader.SetGlobalVector(MapId, Vector4.zero);
            return;
        }

        _terrainY = _terrain.transform.position.y;
        // Snap to the world grid so walking doesn't move a stationary pile.
        Vector3 p = transform.position;
        _origin = new Vector2(Mathf.Floor(p.x / Cell) - Size / 2, Mathf.Floor(p.z / Cell) - Size / 2) * Cell;
        System.Array.Clear(_counts, 0, _counts.Length);
        _hasPile = false;
        Collector = this;
    }

    internal void AddLeaf(Vector3 position)
    {
        // Count at the four closest grid centres for overlapping neighbourhoods.
        int x = Mathf.FloorToInt((position.x - _origin.x) / Cell - 0.5f);
        int z = Mathf.FloorToInt((position.z - _origin.y) / Cell - 0.5f);
        if (x < 0 || z < 0 || x >= Size - 1 || z >= Size - 1)
            return;

        float aboveGround = position.y - (_terrain.SampleHeight(position) + _terrainY);
        if (aboveGround < -0.1f || aboveGround > leafHeight)
            return;

        int index = z * Size + x;
        Count(index);
        Count(index + 1);
        Count(index + Size);
        Count(index + Size + 1);
    }

    private void Count(int index)
    {
        if (_counts[index] < leavesPerPile && ++_counts[index] == leavesPerPile)
            _hasPile = true;
    }

    private void LateUpdate()
    {
        Vector3 p = transform.position;
        Shader.SetGlobalVector(PlayerId, new Vector4(p.x, p.y, p.z, playerRadius));
        if (Collector != this)
            return;

        Collector = null;
        if (!_hasPile)
        {
            Shader.SetGlobalVector(MapId, Vector4.zero);
            return;
        }

        for (int i = 0; i < _counts.Length; i++)
            _counts[i] = _counts[i] >= leavesPerPile ? (byte)255 : (byte)0;
        _pressure.SetPixelData(_counts, 0);
        _pressure.Apply(false, false);
        Shader.SetGlobalTexture(PressureId, _pressure);
        Shader.SetGlobalVector(MapId, new Vector4(_origin.x, _origin.y, 1f / (Size * Cell), 1f));
    }

    private void OnDisable()
    {
        if (Collector == this)
            Collector = null;
        Shader.SetGlobalVector(PlayerId, Vector4.zero);
        Shader.SetGlobalVector(MapId, Vector4.zero);
        Shader.SetGlobalTexture(PressureId, null);
        Destroy(_pressure);
    }
}
