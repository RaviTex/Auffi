using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    private enum MovementMode
    {
        Instant,
        RampUp,
        Accelerate
    }

    private enum PhotoPhase
    {
        None,
        Aiming,
        Stowing
    }

    [Header("General")] [SerializeField] private GameManager gameManager;
    [SerializeField] private AnimalBook book;
    [SerializeField] private CameraController cameraController;

    [Header("Input")] [SerializeField] private InputActionReference moveAction;
    [SerializeField] private InputActionReference interactionAction;
    [SerializeField] private InputActionReference escAction;
    [SerializeField] private InputActionReference openAlbumAction;

    [Header("Movement")]
    [Tooltip("Instant: move at max speed right away. RampUp: speed builds up while a direction is held. " +
             "Accelerate: velocity accelerates and decelerates smoothly.")]
    [SerializeField]
    private MovementMode movementMode = MovementMode.Accelerate;

    [SerializeField] private float maxSpeed;
    [SerializeField] private float acceleration;
    [SerializeField] private float deceleration;

    [Tooltip("How quickly the player turns towards its travel direction or focus target.")] 
    [SerializeField]
    private float rotationLerpSpeed = 8f;

    [Header("Gravity")] [SerializeField] private float gravity = 20f;
    [SerializeField] private float maxFallSpeed = 30f;

    [Tooltip("Small downward push that keeps the player glued to the ground.")] [SerializeField]
    private float groundStickSpeed = 2f;

    [SerializeField] private float groundCheckDistance = 0.2f;

    [Tooltip("Steepest ground the player can walk on.")] [SerializeField]
    private float slopeLimit = 50f;

    [SerializeField] private LayerMask groundMask = ~0;

    [Header("Animation")] 
    [SerializeField] private Animator animator;
    [Tooltip("Animator state played while the camera is taken out and held.")]
    [SerializeField] private string cameraOutStateName = "TakePicture";
    [Tooltip("Animator state played while the camera is put back.")]
    [SerializeField] private string cameraPutBackStateName = "PutCameraBack";
    [Tooltip("Animator state played while the camera is out and the player stands still.")]
    [SerializeField] private string cameraOutIdleStateName = "CameraOutIdle";

    [Header("Photo Feedback")]
    [SerializeField] private GameObject cameraFlash;
    [SerializeField] private Transform cameraFlashOrigin;

    [Header("Player UI")]
    [SerializeField] private PhotoProgressRing photoRing;

    [Header("Audio")] [SerializeField] private AK.Wwise.Event playPlayerCanTakePhoto;
    [SerializeField] private AK.Wwise.Event playPlayerHasTakenPhoto;
    [SerializeField] private AK.Wwise.Event playPlayerWalking;
    [SerializeField] private AK.Wwise.Event stopPlayerWalking;
    [SerializeField] private AK.Wwise.Event playOpenBook;
    [SerializeField] private AK.Wwise.Event playCloseBook;
    [SerializeField] private AK.Wwise.Event pickupSound;
    [Tooltip("Switch set before the pickup sound when the item is special, like the key.")]
    [SerializeField] private AK.Wwise.Switch specialItemSwitch;
    [Tooltip("Switch set before the pickup sound when the item is a regular item.")]
    [SerializeField] private AK.Wwise.Switch regularItemSwitch;

    [HideInInspector] public PlayerInventory inventory;
    
    private const float CameraFlashDuration = 0.15f;
    private const float CameraFlashViewOffset = 1.75f;
    private const int MaxInteractablesDetected = 8;
    private const string CameraOutTimeParameter = "CameraOutTime";
    private const string CameraStowWalkParameter = "CameraStowWalk";
    private const float CameraStowWalkBlendSpeed = 12f;
    private static readonly int TroughFillState = Animator.StringToHash("Base Layer.FillTrough");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int HoldState = Animator.StringToHash("Base Layer.Hold");

    private Rigidbody _rb;
    private CapsuleCollider _capsule;
    private AnimalVisibilitySampler _visibility;
    private InteractableOutline _outline;
    private PlayerThoughtBubble _thoughtBubble;

    private readonly Collider[] _interactableHits = new Collider[MaxInteractablesDetected];
    private readonly List<Interactable> _nearbyInteractables = new List<Interactable>();
    private readonly RaycastHit[] _groundHits = new RaycastHit[4];

    private Interactable _focusedInteractable;
    private Animal _highlightedAnimal;
    private Animal _photoTarget;
    private PhotoPhase _photoPhase;
    private bool _ringShowsPhoto;
    private RigidbodyConstraints _constraintsBeforePhoto;
    private PutDownPivot _troughPivot;
    private TroughFillAnimation _troughFill;
    private float _troughFillElapsed;
    private RigidbodyConstraints _constraintsBeforeTroughFill;
    private Vector2 _input;
    private Vector3 _forward;
    private Vector3 _right;

    private bool _isWalking;
    private Coroutine _cameraFlashPulse;

    public ItemType CurrentItem => inventory.CurrentItem;
    public bool HasApples => inventory.HasApples;
    public bool IsHoldingItem => inventory.IsHoldingItem;
    private bool IsFillingTrough => !ReferenceEquals(_troughFill, null);

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _capsule = GetComponent<CapsuleCollider>();
        _visibility = GetComponent<AnimalVisibilitySampler>();
        inventory = GetComponent<PlayerInventory>();
        _outline = GetComponent<InteractableOutline>();
        _thoughtBubble = GetComponent<PlayerThoughtBubble>();

        if (cameraController == null)
            cameraController = FindFirstObjectByType<CameraController>();

        // The camera-out idle state uses this parameter as its normalized motion time,
        // which keeps the final take-picture pose instead of replaying the animation.
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.SetFloat(CameraOutTimeParameter, 1f);

        float baseYaw = cameraController != null ? cameraController.BaseYaw : -45f;
        Quaternion yawRotation = Quaternion.Euler(0f, baseYaw, 0f);
        _forward = yawRotation * Vector3.forward;
        _right = yawRotation * Vector3.right;
    }

    private void OnEnable()
    {
        if (photoRing != null)
            photoRing.ProgressChanged += UpdatePhotoZoom;
    }

    private void OnDisable()
    {
        HideCameraFlash();

        if (IsFillingTrough)
            EndTroughFill(false);

        if (_photoPhase != PhotoPhase.None)
            EndPhotoSequence();
        else if (photoRing != null)
            photoRing.Hide();

        if (photoRing != null)
            photoRing.ProgressChanged -= UpdatePhotoZoom;

        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            animator.SetFloat(CameraStowWalkParameter, 0f);
    }

    private void Update()
    {
        if (IsMovementBlocked())
        {
            FreezeMovement();
            return;
        }

        _input = moveAction.action.ReadValue<Vector2>();

        // Dialogue can leave movement enabled, but the player must not focus or
        // interact with anything in the world until the dialogue is closed.
        if (UIManager.Instance != null && UIManager.Instance.IsBlockingGameplay)
            SetFocusedInteractable(null);
        else
            UpdateFocusedInteractable();
    }

    private void LateUpdate()
    {
        if (IsFillingTrough)
        {
            if (UIManager.Instance != null && UIManager.Instance.IsBlockingGameplay)
                HandleUiInput();
            UpdateTroughFill();
            return;
        }

        bool uiHandled = HandleUiInput();
        Animal candidate = uiHandled ? null : GetPhotoTarget();
        InputAction interact = interactionAction.action;

        if (_photoPhase != PhotoPhase.None)
        {
            UpdatePhotoSequence(interact, candidate);
        }
        else if (!uiHandled && interact.WasPressedThisFrame())
        {
            if (candidate != null && interact.IsPressed())
                BeginPhotoSequence(candidate);
            else if (candidate == null && _focusedInteractable != null && _focusedInteractable.IsInteractionAvailable)
                _focusedInteractable.Interact(this);
        }

        _highlightedAnimal = _photoPhase == PhotoPhase.Stowing || IsFillingTrough ? null : candidate;
        if (_highlightedAnimal != null)
            _outline?.SetTarget(_highlightedAnimal);
        else
            _outline?.SetTarget(uiHandled || _photoPhase != PhotoPhase.None || IsFillingTrough
                ? null : _focusedInteractable);

        if (!IsFillingTrough)
            UpdateAnimator();
    }

    private bool IsMovementBlocked()
    {
        return _photoPhase == PhotoPhase.Aiming || IsFillingTrough ||
               UIManager.Instance != null && UIManager.Instance.IsPlayerMovementBlocked;
    }

    public bool TryBeginTroughFill(PutDownPivot pivot, TroughFillAnimation fill, GameObject apples)
    {
        if (IsFillingTrough || _photoPhase != PhotoPhase.None || IsMovementBlocked() ||
            animator == null || !animator.isActiveAndEnabled || !animator.HasState(0, TroughFillState) ||
            !fill.TryBegin(inventory, animator.transform.parent, apples))
            return false;

        _troughPivot = pivot;
        _troughFill = fill;
        _troughFillElapsed = 0f;
        _constraintsBeforeTroughFill = _rb.constraints;
        FreezeMovement();
        _rb.constraints = RigidbodyConstraints.FreezeAll;
        SetFocusedInteractable(null);
        _thoughtBubble?.SetHint(PlayerThoughtBubble.Hint.None);
        _ringShowsPhoto = false;
        if (cameraController != null)
            cameraController.SetPhotoZoomProgress(0f);
        photoRing?.Show(0f, false);
        animator.SetBool("IsHolding", true);
        animator.SetBool("IsWalking", false);
        animator.Play(TroughFillState, 0, 0f);
        return true;
    }

    private void UpdateTroughFill()
    {
        if (_troughFill == null || !_troughFill.IsPlaying || _troughPivot == null ||
            !_troughPivot.isActiveAndEnabled || !HasApples || animator == null || !animator.isActiveAndEnabled ||
            UIManager.Instance != null && UIManager.Instance.IsGameOver)
        {
            EndTroughFill(false);
            return;
        }

        _troughFillElapsed += Time.deltaTime;
        _troughFill.Sample(_troughFillElapsed);

        bool complete = _troughFillElapsed >= TroughFillAnimation.Duration;
        photoRing?.Show(_troughFillElapsed / TroughFillAnimation.Duration, complete);
        if (complete)
            EndTroughFill(true);
    }

    private void EndTroughFill(bool complete)
    {
        PutDownPivot pivot = _troughPivot;
        if (_troughFill != null)
            _troughFill.End(complete);
        _troughFill = null;
        _troughPivot = null;
        _rb.constraints = _constraintsBeforeTroughFill;

        if (complete)
        {
            photoRing?.Drain();
            pivot.FinishTroughFill(this);
        }
        else
        {
            photoRing?.Hide();
        }

        if (animator != null && animator.isActiveAndEnabled)
        {
            UpdateAnimator();
            animator.Play(HasApples ? HoldState : IdleState);
        }
    }

    private Animal GetPhotoTarget()
    {
        if (inventory.IsHoldingItem || _visibility == null || !_visibility.isActiveAndEnabled)
            return null;

        Animal animal = _visibility.VisibleAnimal;
        return animal != null && animal.isActiveAndEnabled && !animal.HasBeenPhotographed &&
               _visibility.IsInRange(animal) ? animal : null;
    }

    private void BeginPhotoSequence(Animal animal)
    {
        if (photoRing == null || !photoRing.IsEmpty)
            return;

        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            return;

        _photoTarget = animal;
        _photoPhase = PhotoPhase.Aiming;
        _ringShowsPhoto = true;
        SetFocusedInteractable(null);
        FreezeMovement();

        Vector3 direction = _visibility.VisibleAnimalCenter - _rb.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.0001f)
            _rb.rotation = Quaternion.LookRotation(direction, Vector3.up);

        _constraintsBeforePhoto = _rb.constraints;
        _rb.constraints = RigidbodyConstraints.FreezeAll;

        inventory.SetItem(ItemType.Camera);
        playPlayerCanTakePhoto?.Post(gameObject);
        photoRing.Show(0f, false);
    }

    private void UpdatePhotoSequence(InputAction interact, Animal candidate)
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
        {
            EndPhotoSequence();
            return;
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        bool raisingCamera = state.IsName(cameraOutStateName);
        bool cameraRaised = state.IsName(cameraOutIdleStateName);

        if (_photoPhase == PhotoPhase.Aiming)
        {
            bool released = !interact.IsPressed() || interact.WasReleasedThisFrame();
            if (_photoTarget == null || candidate != _photoTarget || released)
            {
                StowCamera();
                return;
            }

            if (cameraRaised || raisingCamera && state.normalizedTime >= 1f)
            {
                Animal animal = _photoTarget;
                photoRing.Show(1f, true);
                StowCamera();
                TakePhoto(animal);
            }
            else if (raisingCamera)
            {
                photoRing.Show(state.normalizedTime, false);
            }

            return;
        }

        if (!raisingCamera && !cameraRaised && !state.IsName(cameraPutBackStateName))
            EndPhotoSequence(hideRing: false);
    }

    private void StowCamera()
    {
        _rb.constraints = _constraintsBeforePhoto;
        _photoPhase = PhotoPhase.Stowing;
        _photoTarget = null;
        photoRing.Drain();
        if (inventory.CurrentItem == ItemType.Camera)
            inventory.SetItem(ItemType.None);
    }

    private void UpdatePhotoZoom(float progress)
    {
        if (_ringShowsPhoto && cameraController != null)
            cameraController.SetPhotoZoomProgress(progress);
    }

    private void EndPhotoSequence(bool hideRing = true)
    {
        if (_photoPhase == PhotoPhase.Aiming)
            _rb.constraints = _constraintsBeforePhoto;
        _photoPhase = PhotoPhase.None;
        _photoTarget = null;
        if (hideRing && photoRing != null)
            photoRing.Hide();
        if (inventory.CurrentItem == ItemType.Camera)
            inventory.SetItem(ItemType.None);
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            animator.SetBool("IsCameraOut", false);
    }

    private void FreezeMovement()
    {
        _input = Vector2.zero;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;

        SetWalking(false);
    }

    private bool HandleUiInput()
    {
        UIManager ui = UIManager.Instance;
        if (!ui)
            return false;

        if (ui.IsDialogueOpen)
        {
            if (ui.IsAlbumPromptActive)
            {
                if (openAlbumAction.action.WasPressedThisFrame())
                {
                    ui.OpenBookFromDialogue();
                    playOpenBook?.Post(gameObject);
                }

                return true;
            }

            if (interactionAction.action.WasPressedThisFrame())
                ui.AdvanceDialogue();

            return true;
        }

        if (ui.IsSignOpen)
        {
            if (interactionAction.action.WasPressedThisFrame())
                ui.CloseSign();

            return true;
        }

        if (ui.IsBookOpen)
        {
            if (openAlbumAction.action.WasPressedThisFrame() || escAction.action.WasPressedThisFrame())
            {
                ui.CloseBook();
                playCloseBook?.Post(gameObject);
            }

            return true;
        }

        if (ui.IsGameOver)
            return true;

        if (openAlbumAction.action.WasPressedThisFrame())
        {
            ui.OpenBook();
            playOpenBook?.Post(gameObject);
            return true;
        }

        return false;
    }

    private void FixedUpdate()
    {
        if (IsMovementBlocked())
        {
            FreezeMovement();
            return;
        }

        Vector3 velocity = GetDesiredHorizontalVelocity();
        SetWalking(velocity != Vector3.zero);

        if (CheckGrounded(out Vector3 groundNormal))
        {
            float normalSpeed = Vector3.Dot(velocity, groundNormal);
            velocity.y -= normalSpeed / Mathf.Max(groundNormal.y, 0.0001f);
            velocity -= groundNormal * groundStickSpeed;
        }
        else
        {
            velocity.y = Mathf.Max(_rb.linearVelocity.y - gravity * Time.fixedDeltaTime, -maxFallSpeed);
        }

        _rb.linearVelocity = velocity;
        UpdateFacing();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Game Over"))
            gameManager.GameOver();
    }

    private Vector3 GetDesiredHorizontalVelocity()
    {
        Vector3 velocity = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        Vector3 inputDirection = (_forward * _input.y + _right * _input.x).normalized;

        if (movementMode == MovementMode.Instant)
            return inputDirection * maxSpeed;

        if (movementMode == MovementMode.RampUp)
        {
            float speed = Mathf.Clamp(velocity.magnitude + acceleration * Time.fixedDeltaTime, 0f, maxSpeed);
            return inputDirection * speed;
        }

        velocity += inputDirection * (acceleration * Time.fixedDeltaTime);
        velocity = Vector3.ClampMagnitude(velocity, maxSpeed);

        if (inputDirection.magnitude < 0.1f)
        {
            velocity = Vector3.MoveTowards(velocity, Vector3.zero, deceleration * Time.fixedDeltaTime);
            if (velocity.magnitude < 0.01f)
                velocity = Vector3.zero;
        }

        return velocity;
    }

    private void SetWalking(bool walking)
    {
        if (_isWalking == walking)
            return;

        _isWalking = walking;
        if (walking)
            playPlayerWalking?.Post(gameObject);
        else
            stopPlayerWalking?.Post(gameObject);
    }

    private bool CheckGrounded(out Vector3 groundNormal)
    {
        groundNormal = Vector3.up;

        float radius = _capsule.radius * 0.9f;
        float bottomOffset = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        Vector3 origin = transform.position + _capsule.center - Vector3.up * bottomOffset + Vector3.up * 0.05f;
        int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, _groundHits,
            0.05f + groundCheckDistance, groundMask, QueryTriggerInteraction.Ignore);

        bool grounded = false;
        float nearest = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _groundHits[i];
            if (hit.collider.transform.root == transform.root)
                continue;
            if (Vector3.Angle(hit.normal, Vector3.up) > slopeLimit)
                continue;
            if (hit.distance >= nearest)
                continue;

            nearest = hit.distance;
            groundNormal = hit.normal;
            grounded = true;
        }

        return grounded;
    }

    private void UpdateFacing()
    {
        if (_input.sqrMagnitude < 0.01f)
        {
            _rb.angularVelocity = Vector3.zero;
            return;
        }

        Vector3 direction;

        if (_highlightedAnimal != null)
            direction = _visibility.VisibleAnimalCenter - transform.position;
        else if (_focusedInteractable != null)
            direction = _focusedInteractable.FocusPosition - transform.position;
        else
            direction = _rb.linearVelocity;

        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            _rb.angularVelocity = Vector3.zero;
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        _rb.MoveRotation(Quaternion.Slerp(_rb.rotation, targetRotation, rotationLerpSpeed * Time.fixedDeltaTime));
    }

    private void UpdateFocusedInteractable()
    {
        int count = OverlapPlayerCapsule(_interactableHits);
        _nearbyInteractables.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider hit = _interactableHits[i];
            if (hit == null || !hit.isTrigger)
                continue;

            Interactable interactable = hit.GetComponentInParent<Interactable>();
            if (interactable == null || !interactable.isActiveAndEnabled ||
                !interactable.IsInteractionAvailable || _nearbyInteractables.Contains(interactable))
                continue;

            _nearbyInteractables.Add(interactable);
        }

        Interactable nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (Interactable interactable in _nearbyInteractables)
        {
            float distance = (interactable.FocusPosition - transform.position).sqrMagnitude;
            if (distance >= nearestDistance)
                continue;

            nearest = interactable;
            nearestDistance = distance;
        }

        SetFocusedInteractable(nearest);
    }

    private int OverlapPlayerCapsule(Collider[] results)
    {
        Vector3 center = transform.position + _capsule.center;
        float halfHeight = Mathf.Max(_capsule.height * 0.5f - _capsule.radius, 0f);
        Vector3 top = center + Vector3.up * halfHeight;
        Vector3 bottom = center - Vector3.up * halfHeight;

        return Physics.OverlapCapsuleNonAlloc(top, bottom, _capsule.radius, results, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Collide);
    }

    private void SetFocusedInteractable(Interactable interactable)
    {
        if (_focusedInteractable == interactable)
            return;

        if (_focusedInteractable != null)
            _focusedInteractable.OnUnfocus(this);

        _focusedInteractable = interactable;

        if (_focusedInteractable != null)
            _focusedInteractable.OnFocus(this);
    }

    private void UpdateAnimator()
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            return;

        animator.SetBool("IsWalking", _isWalking);
        animator.SetBool("IsHolding", inventory.IsHoldingItem);
        animator.SetBool("IsCameraOut", _photoPhase == PhotoPhase.Aiming);

        float targetBlend = _photoPhase == PhotoPhase.Stowing && _isWalking ? 1f : 0f;
        float blend = animator.GetFloat(CameraStowWalkParameter);
        animator.SetFloat(CameraStowWalkParameter,
            Mathf.MoveTowards(blend, targetBlend, Time.deltaTime * CameraStowWalkBlendSpeed));
    }

    public void SetItem(ItemType item)
    {
        bool receivedKey = item == ItemType.Key && inventory.CurrentItem != ItemType.Key;
        inventory.SetItem(item);
        if (_visibility != null)
            _visibility.Paused = inventory.IsHoldingItem;

        if (receivedKey && _thoughtBubble != null)
            _thoughtBubble.ShowUnlockHint();
    }

    public void PlayItemPickupSound(ItemType item)
    {
        AK.Wwise.Switch itemSwitch = item.IsSpecial() ? specialItemSwitch : regularItemSwitch;
        itemSwitch?.SetValue(gameObject);
        pickupSound?.Post(gameObject);
    }

    private void TakePhoto(Animal animal)
    {
        if (animal == null)
            return;

        if (cameraFlash != null && cameraFlashOrigin != null)
        {
            Vector3 aimPoint = animal.transform.position;
            if (_visibility != null && _visibility.TryGetVisibleAnimal(out Animal visible, out Vector3 center) &&
                visible == animal)
                aimPoint = center;

            HideCameraFlash();
            _cameraFlashPulse = StartCoroutine(FlashCamera(aimPoint));
        }

        animal.MarkPhotographed();

        if (animal.Definition != null && book != null)
            book.Unlock(animal.Definition);
        playPlayerHasTakenPhoto?.Post(gameObject);
    }

    private IEnumerator FlashCamera(Vector3 aimPoint)
    {
        Vector3 shutterPosition = cameraFlashOrigin.position;
        Vector3 lensForward = cameraFlashOrigin.up;
        Vector3 toTarget = aimPoint - shutterPosition;
        Vector3 direction = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : lensForward;

        // The prefab's pointed base sits at its pivot and the flare opens along local -Z.
        Quaternion lensRotation = Quaternion.LookRotation(-lensForward, cameraFlashOrigin.forward);
        Quaternion flashRotation = Quaternion.FromToRotation(lensForward, direction) * lensRotation;

        Camera view = Camera.main;
        float endTime = Time.realtimeSinceStartup + CameraFlashDuration;
        cameraFlash.SetActive(true);

        while (Time.realtimeSinceStartup < endTime)
        {
            Vector3 position = shutterPosition;
            if (view != null)
            {
                Transform viewTransform = view.transform;
                Vector3 towardView = view.orthographic
                    ? -viewTransform.forward
                    : (viewTransform.position - shutterPosition).normalized;

                // Offset along the view ray so the player doesn't cover the flash in the game view.
                position += towardView * CameraFlashViewOffset;
            }

            cameraFlash.transform.SetPositionAndRotation(position, flashRotation);
            yield return null;
        }

        cameraFlash.SetActive(false);
        _cameraFlashPulse = null;
    }

    private void HideCameraFlash()
    {
        if (_cameraFlashPulse != null)
        {
            StopCoroutine(_cameraFlashPulse);
            _cameraFlashPulse = null;
        }

        if (cameraFlash != null)
            cameraFlash.SetActive(false);
    }
}
