using UnityEngine;

[DefaultExecutionOrder(110)]
[DisallowMultipleComponent]
public sealed class PlayerThoughtBubble : MonoBehaviour
{
    public enum Hint
    {
        None,
        Photo,
        Peek,
        Apples
    }

    [SerializeField] private RectTransform motion;
    [SerializeField] private CanvasGroup photoBubble;
    [SerializeField] private CanvasGroup peekBubble;
    [SerializeField] private CanvasGroup applesBubble;
    [SerializeField] private CanvasGroup unlockBubble;
    [SerializeField] private PhotoProgressRing photoRing;

    private const float EnterDuration = 0.26f;
    private const float ExitDuration = 0.18f;
    private const float UnlockDuration = 2.8f;
    private const float RingClearance = 38f;

    private Vector2 _restPosition;
    private CanvasGroup _visibleBubble;
    private Hint _hint;
    private float _unlockUntil;
    private float _shownSince;
    private float _ringOffset;

    private void Awake()
    {
        if (motion != null)
            _restPosition = motion.anchoredPosition;
    }

    public void SetHint(Hint hint)
    {
        _hint = hint;
    }

    public void ShowUnlockHint()
    {
        _unlockUntil = Time.time + UnlockDuration;
    }

    private void LateUpdate()
    {
        if (motion == null)
            return;

        UIManager ui = UIManager.Instance;
        if (ui != null && ui.IsPlayerMovementBlocked)
        {
            HideBubble();
            return;
        }

        float now = Time.time;
        CanvasGroup target = GetBubble(now);
        float clearance = photoRing != null && photoRing.isActiveAndEnabled ? RingClearance : 0f;
        if (target != null && _visibleBubble != target)
        {
            HideBubble();
            _visibleBubble = target;
            _shownSince = now;
            _ringOffset = clearance;
            target.alpha = 0f;
            target.gameObject.SetActive(true);
        }

        if (_visibleBubble == null)
            return;

        float age = now - _shownSince;
        float enter = Mathf.Clamp01(age / EnterDuration);
        _visibleBubble.alpha = target != null
            ? Mathf.SmoothStep(0f, 1f, enter)
            : Mathf.MoveTowards(_visibleBubble.alpha, 0f, Time.deltaTime / ExitDuration);

        if (target == null && _visibleBubble.alpha <= 0f)
        {
            HideBubble();
            return;
        }

        float rise = Mathf.SmoothStep(-13f, 0f, enter) + Mathf.Sin(age * 3f) * 3f;
        float blend = 1f - Mathf.Exp(-18f * Time.deltaTime);
        _ringOffset = Mathf.Lerp(_ringOffset, clearance, blend);
        motion.anchoredPosition = _restPosition + Vector2.up * (rise + _ringOffset);

        // The small overshoot settles into the hover.
        float t = enter - 1f;
        float pop = 1f + 2.7f * t * t * t + 1.7f * t * t;
        motion.localScale = Vector3.one * Mathf.LerpUnclamped(0.4f, 1f, pop);
    }

    private CanvasGroup GetBubble(float now)
    {
        if (now < _unlockUntil && unlockBubble != null)
            return unlockBubble;

        return _hint switch
        {
            Hint.Photo => photoBubble,
            Hint.Peek => peekBubble,
            Hint.Apples => applesBubble,
            _ => null
        };
    }

    private void HideBubble()
    {
        if (_visibleBubble != null)
            _visibleBubble.gameObject.SetActive(false);
        _visibleBubble = null;
    }

    private void OnDisable()
    {
        _hint = Hint.None;
        _unlockUntil = 0f;
        HideBubble();
    }
}
