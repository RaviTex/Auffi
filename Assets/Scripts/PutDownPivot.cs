using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

[System.Serializable]
public class ItemPutDownEvent : UnityEvent<ItemType>
{
}

public class PutDownPivot : Interactable
{
    [Tooltip("Items this pivot accepts. Only placeable items (apples) can be put down.")]
    [SerializeField] private List<ItemType> acceptedItems = new List<ItemType>();
    [Tooltip("Item already sitting on this pivot when the scene starts. Use None for an empty pivot.")]
    [SerializeField] private ItemType startingItem = ItemType.None;
    [Tooltip("Activated while an item sits on the pivot.")]
    [SerializeField] private GameObject placedVisual;
    [Tooltip("Fired when a matching item is put down on this pivot.")]
    [SerializeField] private ItemPutDownEvent onItemPutDown = new ItemPutDownEvent();
    [Tooltip("When enabled, only the first successful pick-up or put-down uses this pivot. " +
             "Failed attempts (empty-handed, wrong item, full hands) do not count.")]
    [SerializeField] private bool allowSingleInteraction;
    [SerializeField] private TroughFillAnimation troughFill;

    [Header("Accepted Feedback")]
    [Tooltip("Show feedback when an interaction succeeds.")]
    [SerializeField] private bool enableAcceptedFeedback = true;
    [Tooltip("Sprite that pops out of this pivot when an interaction succeeds.")]
    [SerializeField] private Sprite acceptedFeedbackSprite;

    [Header("Failed Feedback")]
    [Tooltip("Show feedback when an interaction fails.")]
    [SerializeField] private bool enableFailedFeedback = true;
    [Tooltip("Sprite that pops out of this pivot when an interaction fails.")]
    [SerializeField] private Sprite failedFeedbackSprite;

    [Header("Highlight Hint")]
    [Tooltip("Show a hint above the pivot while it is highlighted.")]
    [SerializeField] private bool enableHighlightHint = true;
    [Tooltip("Sprite shown above the pivot while it is highlighted.")]
    [SerializeField] private Sprite highlightHintSprite;

    [Header("Feedback Motion")]
    [Tooltip("World-space height the feedback pops up to and where the focus hint sits.")]
    [SerializeField] private float feedbackSpawnHeight = 2f;
    [SerializeField] private float feedbackRiseDistance = 1f;
    [SerializeField] private float feedbackDuration = 1.2f;
    [SerializeField] private float feedbackScale = 1f;
    [SerializeField] private SpriteRenderer highlightRenderer;
    [SerializeField] private SpriteRenderer feedbackRenderer;

    private ItemType _placedItem = ItemType.None;
    private bool _interactionUsed;
    private Coroutine _feedbackAnimation;

    public event Action<ItemType> ItemPutDown;

    public void ConfigureAcceptedItems(ItemType[] items, GameObject visual, bool singleInteraction)
    {
        acceptedItems.Clear();

        if (items != null)
            acceptedItems.AddRange(items);

        placedVisual = visual;
        allowSingleInteraction = singleInteraction;
        SetPlacedItem(_placedItem);
    }

    private void Awake()
    {
        if (startingItem != ItemType.None && !startingItem.CanPickUp())
        {
            Debug.LogWarning($"[PutDownPivot] Starting item {startingItem} cannot be picked up. " +
                             "The pivot starts empty.", this);
            startingItem = ItemType.None;
        }

        SetPlacedItem(startingItem);
    }

    private void OnDisable()
    {
        HideHint();
        HideFeedback();
    }

    public override bool IsInteractionAvailable =>
        (troughFill == null || !troughFill.IsPlaying) && (!allowSingleInteraction || !_interactionUsed);

    public override void Interact(PlayerController player)
    {
        if (!IsInteractionAvailable)
            return;

        if (troughFill != null && _placedItem == ItemType.None && CanPutDown(player.CurrentItem) &&
            player.TryBeginTroughFill(this, troughFill, placedVisual))
            return;

        bool succeeded = _placedItem != ItemType.None ? TryPickUp(player) : TryPutDown(player);

        if (succeeded)
        {
            if (allowSingleInteraction)
                _interactionUsed = true;

            ShowFeedback(enableAcceptedFeedback, acceptedFeedbackSprite);
        }
        else
        {
            ShowFeedback(enableFailedFeedback, failedFeedbackSprite);
        }
    }

    public override void OnFocus(PlayerController player)
    {
        ShowHint();
    }

    public override void OnUnfocus(PlayerController player)
    {
        HideHint();
    }

    private void LateUpdate()
    {
        if (highlightRenderer == null || !highlightRenderer.gameObject.activeSelf)
            return;

        Camera cam = Camera.main;
        Quaternion rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
        Vector3 anchor = transform.position + Vector3.up * feedbackSpawnHeight;
        SpriteEffectPose.Set(highlightRenderer, anchor, rotation, feedbackScale);
    }

    private void ShowFeedback(bool enabled, Sprite sprite)
    {
        if (!enabled || sprite == null || feedbackRenderer == null || !isActiveAndEnabled || feedbackDuration <= 0f)
            return;

        HideFeedback();
        feedbackRenderer.sprite = sprite;
        feedbackRenderer.gameObject.SetActive(true);
        _feedbackAnimation = StartCoroutine(PlayRiseAndFade(feedbackRenderer));
    }

    private IEnumerator PlayRiseAndFade(SpriteRenderer renderer)
    {
        Camera cam = Camera.main;
        Quaternion rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
        float duration = feedbackDuration;
        float popDuration = Mathf.Min(0.24f, duration * 0.4f);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            float t = elapsed / duration;
            float enter = Mathf.Clamp01(elapsed / popDuration);
            float remaining = 1f - enter;
            float pop = 1f - 2.7f * remaining * remaining * remaining + 1.7f * remaining * remaining;
            float scale = feedbackScale * Mathf.LerpUnclamped(0.25f, 1f, pop);
            float height = feedbackSpawnHeight * (1f - remaining * remaining) + feedbackRiseDistance * t;

            if (cam != null)
                rotation = cam.transform.rotation;

            Vector3 visualCenter = transform.position + Vector3.up * height;
            SpriteEffectPose.Set(renderer, visualCenter, rotation, scale);

            Color color = renderer.color;
            color.a = Mathf.SmoothStep(0f, 1f, enter) * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.45f, 1f, t));
            renderer.color = color;

            yield return null;
            elapsed += Time.deltaTime;
        }

        _feedbackAnimation = null;
        HideFeedback();
    }

    private void HideFeedback()
    {
        if (_feedbackAnimation != null)
            StopCoroutine(_feedbackAnimation);
        if (feedbackRenderer != null)
            feedbackRenderer.gameObject.SetActive(false);

        _feedbackAnimation = null;
    }

    private void ShowHint()
    {
        if (!enableHighlightHint || highlightHintSprite == null || highlightRenderer == null ||
            highlightRenderer.gameObject.activeSelf)
            return;

        highlightRenderer.sprite = highlightHintSprite;
        highlightRenderer.gameObject.SetActive(true);
    }

    private void HideHint()
    {
        if (highlightRenderer != null)
            highlightRenderer.gameObject.SetActive(false);
    }

    private bool TryPutDown(PlayerController player)
    {
        ItemType item = player.CurrentItem;
        if (troughFill != null || !CanPutDown(item))
            return false;

        PutDown(player, item);
        return true;
    }

    private bool CanPutDown(ItemType item) => item.CanPutDown() && acceptedItems.Contains(item);

    public void FinishTroughFill(PlayerController player)
    {
        if (allowSingleInteraction)
            _interactionUsed = true;

        PutDown(player, ItemType.Apples);
        ShowFeedback(enableAcceptedFeedback, acceptedFeedbackSprite);
    }

    private void PutDown(PlayerController player, ItemType item)
    {
        player.SetItem(ItemType.None);
        SetPlacedItem(item);

        onItemPutDown.Invoke(item);
        ItemPutDown?.Invoke(item);
    }

    private bool TryPickUp(PlayerController player)
    {
        if (player.IsHoldingItem || !_placedItem.CanPickUp())
            return false;

        ItemType pickedUpItem = _placedItem;

        player.SetItem(pickedUpItem);
        SetPlacedItem(ItemType.None);
        player.PlayItemPickupSound(pickedUpItem);
        return true;
    }

    private void SetPlacedItem(ItemType item)
    {
        _placedItem = item;

        if (placedVisual != null)
            placedVisual.SetActive(item != ItemType.None);
    }
}
