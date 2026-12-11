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
    [Tooltip("Normalized time in the camera out state at which the take out animation has finished.")]
    [Range(0f, 1f)]
    [SerializeField] private float cameraOutNormalizedTime = 0.64f;
    [Tooltip("Animator state played while the camera is out and the player stands still.")]
    [SerializeField] private string cameraOutIdleStateName = "CameraOutIdle";
    [Tooltip("Animator state played while the camera is out and the player walks.")]
    [SerializeField] private string cameraWalkStateName = "WalkWithCamera_Strafing";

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
    
    private const int MaxInteractablesDetected = 8;
    private const string CameraOutTimeParameter = "CameraOutTime";

    private Rigidbody _rb;
    private CapsuleCollider _capsule;
    private AnimalVisibilitySampler _visibility;
    private InteractableOutline _outline;

    private readonly Collider[] _interactableHits = new Collider[MaxInteractablesDetected];
    private readonly List<Interactable> _nearbyInteractables = new List<Interactable>();
    private readonly RaycastHit[] _groundHits = new RaycastHit[4];

    private Interactable _focusedInteractable;
    private Animal _visibleAnimal;
    private Vector2 _input;
    private Vector3 _forward;
    private Vector3 _right;

    private bool _isWalking;

    public ItemType CurrentItem => inventory.CurrentItem;
    public bool HasApples => inventory.HasApples;
    public bool IsHoldingItem => inventory.IsHoldingItem;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _capsule = GetComponent<CapsuleCollider>();
        _visibility = GetComponent<AnimalVisibilitySampler>();
        inventory = GetComponent<PlayerInventory>();
        _outline = GetComponent<InteractableOutline>();

        if (_visibility != null)
            _visibility.VisibleAnimalChanged += OnVisibleAnimalChanged;

        if (cameraController == null)
            cameraController = FindFirstObjectByType<CameraController>();

        // The camera-out idle state uses this parameter as its normalized motion time,
        // which keeps the final take-picture pose instead of replaying the animation.
        if (animator != null)
            animator.SetFloat(CameraOutTimeParameter, 1f);

        float baseYaw = cameraController != null ? cameraController.BaseYaw : -45f;
        Quaternion yawRotation = Quaternion.Euler(0f, baseYaw, 0f);
        _forward = yawRotation * Vector3.forward;
        _right = yawRotation * Vector3.right;
    }

    private void OnDestroy()
    {
        if (_visibility != null)
            _visibility.VisibleAnimalChanged -= OnVisibleAnimalChanged;
    }

    private void Update()
    {
        if (IsMovementBlocked())
        {
            FreezeMovement();
            UpdateAnimator();
            return;
        }

        _input = moveAction.action.ReadValue<Vector2>();

        // Dialogue can leave movement enabled, but the player must not focus or
        // interact with anything in the world until the dialogue is closed.
        if (UIManager.Instance != null && UIManager.Instance.IsBlockingGameplay)
        {
            SetFocusedInteractable(null);
            UpdateOutlineTarget(false, null);
        }
        else
        {
            UpdateFocusedInteractable();
        }
    }

    private void LateUpdate()
    {
        if (HandleUiInput())
        {
            UpdateAnimator();
            return;
        }

        Animal animal = _visibleAnimal;
        bool isPhotoTarget = IsPhotoTarget(animal);
        bool canTakePhoto = isPhotoTarget && IsCameraOut();

        UpdateOutlineTarget(isPhotoTarget, animal);

        if (interactionAction.action.WasPressedThisFrame())
        {
            if (canTakePhoto)
                TakePhoto(animal);
            else if (_focusedInteractable != null && _focusedInteractable.IsInteractionAvailable)
            {
                _focusedInteractable.Interact(this);
            }
        }
        
        UpdateAnimator();
    }

    // The camera animation owns the player: movement is frozen until the take out pose is reached
    // and while the camera is being put back after a photo. Dialogues only block movement when
    // the UI manager says so, which leaves normal walking enabled during tutorial calls.
    private bool IsMovementBlocked()
    {
        return UIManager.Instance != null && UIManager.Instance.IsPlayerMovementBlocked ||
               IsCameraAnimationPlaying();
    }

    private bool IsCameraAnimationPlaying()
    {
        if (animator == null)
            return false;

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);

        if (state.IsName(cameraOutStateName))
            return inventory.CurrentItem != ItemType.Camera ||
                   state.normalizedTime < cameraOutNormalizedTime;

        if (state.IsName(cameraPutBackStateName))
            return true;

        if (animator.IsInTransition(0))
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            return next.IsName(cameraOutStateName) || next.IsName(cameraPutBackStateName);
        }

        return false;
    }

    // True once the take out animation has fully raised the camera. Photos are only allowed after that.
    private bool IsCameraOut()
    {
        if (inventory.CurrentItem != ItemType.Camera)
            return false;

        if (animator == null)
            return true;

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);

        if (state.IsName(cameraOutStateName))
            return state.normalizedTime >= cameraOutNormalizedTime;

        // Walking and idling with the camera out both use states that already hold the
        // raised camera pose, so photos stay available there too.
        if (state.IsName(cameraOutIdleStateName) || state.IsName(cameraWalkStateName))
            return true;

        if (animator.IsInTransition(0))
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            return next.IsName(cameraOutIdleStateName) || next.IsName(cameraWalkStateName);
        }

        return false;
    }

    private void FreezeMovement()
    {
        _input = Vector2.zero;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;

        if (_isWalking)
        {
            stopPlayerWalking?.Post(gameObject);
            _isWalking = false;
        }
    }

    private void OnVisibleAnimalChanged(Animal animal)
    {
        _visibleAnimal = animal;
        RefreshCameraItem();
    }

    private bool IsPhotoTarget(Animal animal)
    {
        return animal != null && !animal.HasBeenPhotographed && !inventory.IsHoldingItem;
    }

    // Keeps the camera indicator in sync with the sampler instead of polling it every frame.
    private void RefreshCameraItem()
    {
        if (IsPhotoTarget(_visibleAnimal))
        {
            if (inventory.CurrentItem == ItemType.None)
            {
                playPlayerCanTakePhoto?.Post(gameObject);
                inventory.SetItem(ItemType.Camera);
            }
        }
        else if (inventory.CurrentItem == ItemType.Camera)
        {
            inventory.SetItem(ItemType.None);
        }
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

        if (velocity != Vector3.zero && !_isWalking)
        {
            _isWalking = true;
            playPlayerWalking?.Post(gameObject);
        }
        else if (velocity == Vector3.zero && _isWalking)
        {
            _isWalking = false;
            stopPlayerWalking?.Post(gameObject);
        }

        return velocity;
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

        if (IsPhotoTarget(_visibleAnimal))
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

        return Physics.OverlapCapsuleNonAlloc(top, bottom, _capsule.radius, results, ~0,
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

    private void UpdateOutlineTarget(bool canTakePhoto, Animal animal)
    {
        if (_outline == null)
            return;

        if (canTakePhoto)
            _outline.SetTarget(animal);
        else
            _outline.SetTarget(_focusedInteractable);
    }

    private void UpdateAnimator()
    {
        animator.SetBool("IsWalking", _isWalking);
        animator.SetBool("IsHolding", inventory.IsHoldingItem);
        animator.SetBool("IsCameraOut", inventory.CurrentItem == ItemType.Camera);
    }

    public void SetItem(ItemType item)
    {
        inventory.SetItem(item);
        _visibility.Paused = inventory.IsHoldingItem;
        RefreshCameraItem();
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

        animal.MarkPhotographed();

        if (animal.Definition != null && book != null)
            book.Unlock(animal.Definition);
        playPlayerHasTakenPhoto?.Post(gameObject);
        RefreshCameraItem();
    }
}