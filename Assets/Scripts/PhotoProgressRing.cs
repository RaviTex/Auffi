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

    private Transform _billboard;
    private float _progress;
    private float _drainEndsAt;
    private bool _captured;

    public bool IsEmpty => _progress == 0f;

    public static PhotoProgressRing Create(Transform player, float headHeight)
    {
        var root = new GameObject("Photo Progress", typeof(RectTransform), typeof(Canvas));
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(player, false);
        root.transform.localPosition = Vector3.up * (headHeight + 0.6f);
        root.transform.localScale = Vector3.one * 0.018f;

        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        ((RectTransform)root.transform).sizeDelta = Vector2.one * 48f;

        var graphic = new GameObject("Ring", typeof(RectTransform));
        graphic.layer = root.layer;
        graphic.transform.SetParent(root.transform, false);
        var ring = graphic.AddComponent<PhotoProgressRing>();
        ring.rectTransform.anchorMin = Vector2.zero;
        ring.rectTransform.anchorMax = Vector2.one;
        ring.rectTransform.sizeDelta = Vector2.zero;
        ring.raycastTarget = false;
        ring._billboard = root.transform;
        return ring;
    }

    public void Show(float progress, bool captured)
    {
        _billboard.gameObject.SetActive(true);
        _progress = Mathf.Clamp01(progress);
        _drainEndsAt = 0f;
        _captured = captured;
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
        _progress = 0f;
        _drainEndsAt = 0f;
        _billboard.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (_drainEndsAt > 0f)
        {
            _progress = Mathf.Max(0f, (_drainEndsAt - Time.unscaledTime) / FullDrainDuration);
            if (IsEmpty)
            {
                Hide();
                return;
            }

            SetVerticesDirty();
        }

        Camera camera = Camera.main;
        if (camera != null)
            _billboard.rotation = camera.transform.rotation;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f;
        AddArc(mesh, 1f, radius, radius * 0.64f, TrackColor);
        AddArc(mesh, _progress, radius * 0.94f, radius * 0.70f, _captured ? CapturedColor : HoldColor);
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
