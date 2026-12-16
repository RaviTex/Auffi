using System;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
[RequireComponent(typeof(CanvasRenderer))]
public sealed class PhotoProgressRing : MaskableGraphic
{
    private const int Segments = 48;
    private const float FullDrainDuration = 0.3f;
    private static readonly Color32 TrackColor = new Color32(38, 29, 22, 225);
    private static readonly Color32 HoldColor = new Color32(255, 246, 220, 255);
    private static readonly Color32 CapturedColor = new Color32(255, 193, 95, 255);

    [SerializeField, Range(0.05f, 0.95f)]
    [Tooltip("Radial thickness as a fraction of the ring radius.")]
    private float ringWidth = 0.36f;

    private float _progress;
    private float _drainEndsAt;
    private bool _captured;

    public event Action<float> ProgressChanged;
    public bool IsEmpty => _progress == 0f;

    public void Show(float progress, bool captured)
    {
        gameObject.SetActive(true);
        _drainEndsAt = 0f;
        _captured = captured;
        SetProgress(Mathf.Clamp01(progress));
        SetVerticesDirty();
    }

    public void Drain()
    {
        if (IsEmpty)
            Hide();
        else
            _drainEndsAt = Time.unscaledTime + _progress * FullDrainDuration;
    }

    public void Hide()
    {
        _drainEndsAt = 0f;
        SetProgress(0f);
        gameObject.SetActive(false);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        _drainEndsAt = 0f;
        SetProgress(0f);
    }

    private void LateUpdate()
    {
        if (_drainEndsAt <= 0f)
            return;

        SetProgress(Mathf.Max(0f, (_drainEndsAt - Time.unscaledTime) / FullDrainDuration));
        if (IsEmpty)
            Hide();
        else
            SetVerticesDirty();
    }

    private void SetProgress(float progress)
    {
        if (_progress == progress)
            return;

        _progress = progress;
        ProgressChanged?.Invoke(progress);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f;
        float width = radius * Mathf.Clamp(ringWidth, 0.05f, 0.95f);
        float inner = radius - width;
        float inset = width / 6f;
        AddArc(mesh, 1f, radius, inner, TrackColor);
        AddArc(mesh, _progress, radius - inset, inner + inset, _captured ? CapturedColor : HoldColor);
    }

    private static void AddArc(VertexHelper mesh, float fraction, float outer, float inner, Color32 color)
    {
        int steps = Mathf.CeilToInt(Segments * fraction);
        if (steps == 0)
            return;

        int start = mesh.currentVertCount;
        for (int i = 0; i <= steps; i++)
        {
            float angle = 2f * Mathf.PI * fraction * i / steps;
            Vector2 direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            mesh.AddVert(direction * outer, color, Vector2.zero);
            mesh.AddVert(direction * inner, color, Vector2.zero);

            if (i == 0)
                continue;

            int previous = start + (i - 1) * 2;
            mesh.AddTriangle(previous, previous + 2, previous + 1);
            mesh.AddTriangle(previous + 1, previous + 2, previous + 3);
        }
    }
}
