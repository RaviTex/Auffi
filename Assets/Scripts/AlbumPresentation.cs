using UnityEngine;

[DisallowMultipleComponent]
public sealed class AlbumPresentation : MonoBehaviour
{
    [SerializeField] private CanvasGroup panel;
    [SerializeField] private RectTransform dock;
    [SerializeField] private RectTransform bookIcon;
    [SerializeField] private GameObject iconGlow;

    private RectTransform _panelRect;
    private Vector2 _openPosition;
    private Vector3 _openScale;
    private Quaternion _openRotation;
    private float _travel;

    public bool IsOpen { get; private set; }

    private void Awake()
    {
        _panelRect = (RectTransform)panel.transform;
        _openPosition = _panelRect.anchoredPosition;
        _openScale = _panelRect.localScale;
        _openRotation = _panelRect.localRotation;
        ApplyPose();
    }

    public void SetOpen(bool open)
    {
        IsOpen = open;
        panel.interactable = open && _travel >= 1f;
        panel.blocksRaycasts = panel.interactable;
    }

    public void SetUnseen(bool unseen)
    {
        iconGlow.SetActive(unseen);
    }

    private void Update()
    {
        UIManager ui = UIManager.Instance;
        bool showDock = ui == null || !ui.IsBlockingGameplay || ui.IsBookOpen || ui.IsAlbumPromptActive ||
                        !ui.IsGameOver && _travel > 0f;
        if (dock.gameObject.activeSelf != showDock)
            dock.gameObject.SetActive(showDock);

        float target = IsOpen ? 1f : 0f;
        if (_travel == target)
            return;

        float duration = IsOpen ? 0.34f : 0.28f;
        _travel = showDock ? Mathf.MoveTowards(_travel, target, Time.unscaledDeltaTime / duration) : target;
        ApplyPose();
    }

    private void ApplyPose()
    {
        if (_travel <= 0f)
        {
            panel.gameObject.SetActive(false);
            bookIcon.localScale = Vector3.one;
            return;
        }

        // The album lifts quickly, then settles open. Running the curve in reverse
        // lets it accelerate toward the icon as it closes.
        float remaining = 1f - _travel;
        float open = 1f - remaining * remaining * remaining;
        Vector3 dockCenter = _panelRect.parent.InverseTransformPoint(bookIcon.position);
        Vector2 anchorOrigin = (Vector2)_panelRect.localPosition - _panelRect.anchoredPosition;
        Vector2 closedPosition = (Vector2)dockCenter - anchorOrigin;
        _panelRect.anchoredPosition = Vector2.Lerp(closedPosition, _openPosition, open);
        _panelRect.localScale = _openScale * Mathf.Lerp(0.055f, 1f, open);
        _panelRect.localRotation = _openRotation * Quaternion.Euler(0f, 0f, -12f * (1f - open));
        panel.alpha = Mathf.Clamp01(_travel * 3f);
        panel.interactable = IsOpen && _travel >= 1f;
        panel.blocksRaycasts = panel.interactable;
        panel.gameObject.SetActive(true);
        bookIcon.localScale = Vector3.one * Mathf.Lerp(1f, 0.87f, open);
    }
}
