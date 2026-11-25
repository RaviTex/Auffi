using UnityEngine;

public class TutorialDirector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerController player;
    [SerializeField] private AnimalVisibilitySampler visibility;
    [SerializeField] private PhotoProgression progression;
    [SerializeField] private Animal startingCow;
    [SerializeField] private Animal hiddenCow;
    [SerializeField] private Animal bull;
    [SerializeField] private Transform trough;
    [SerializeField] private PutDownPivot troughPivot;
    [SerializeField] private AnimalTravel brownTravel;
    [SerializeField] private AnimalTravel hornedTravel;

    [Header("Dialogues")]
    [SerializeField] private DialogueSequence introDialogue;
    [SerializeField] private DialogueSequence introAlbumPromptDialogue;
    [SerializeField] private DialogueSequence introAfterBookDialogue;
    [SerializeField] private DialogueSequence firstCowIntroDialogue;
    [SerializeField] private DialogueSequence firstCowPhotoDialogue;
    [SerializeField] private DialogueSequence troughDialogue;
    [SerializeField] private DialogueSequence hiddenCowDialogue;
    [SerializeField] private DialogueSequence bullDialogue;

    [Header("Tuning")]
    [SerializeField] private float introDelay = 0.75f;
    [SerializeField] private float firstCowRadius = 11f;
    [SerializeField] private float troughRadius = 7f;
    [SerializeField] private float hiddenCowRadius = 9f;
    [SerializeField] private float bullRadius = 9f;
    [SerializeField, Range(0.1f, 1f)] private float triggerRadiusScale = 0.85f;

    private UIManager _ui;
    private float _startTime;
    private string _activeDialogue;
    private Transform _activeDialogueAnchor;
    private float _activeDialogueRadius;
    private bool _introComplete;
    private bool _firstCowIntroComplete;
    private bool _firstCowPhotoComplete;
    private bool _troughHintComplete;
    private bool _troughSolved;
    private bool _hiddenCowComplete;
    private bool _bullComplete;
    private bool _waitingForBook;
    private bool _bookWasOpened;

    private void Start()
    {
        GameManager gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager != null && !gameManager.TutorialEnabled)
        {
            enabled = false;
            return;
        }

        if (player == null)
            player = FindFirstObjectByType<PlayerController>();

        if (visibility == null && player != null)
            visibility = player.GetComponent<AnimalVisibilitySampler>();

        if (progression == null)
            progression = FindFirstObjectByType<PhotoProgression>();

        _ui = UIManager.Instance;
        _startTime = Time.unscaledTime;

        if (troughPivot != null)
        {
            Transform applesVisual = troughPivot.transform.Find("Apples");
            troughPivot.ConfigureAcceptedItems(
                new[] {ItemType.Apples},
                applesVisual != null ? applesVisual.gameObject : null,
                true);

            troughPivot.ItemPutDown += OnItemPutDown;
        }
    }

    private void OnDestroy()
    {
        if (troughPivot != null)
            troughPivot.ItemPutDown -= OnItemPutDown;
    }

    private void Update()
    {
        if (_ui == null)
            _ui = UIManager.Instance;

        if (_ui == null)
            return;

        if (_activeDialogue != null)
        {
            if (_ui.IsDialogueOpen)
            {
                // Movable conversations are tied to their trigger area. Walking away
                // closes the dialogue without completing it, so it can restart later.
                if (HasActiveDialogueArea() &&
                    !IsWithinRadius(_activeDialogueAnchor, _activeDialogueRadius))
                    CancelActiveDialogue();
            }
            else
            {
                CompleteActiveDialogue();
            }

            return;
        }

        if (_waitingForBook)
        {
            if (_ui.IsBookOpen)
            {
                _bookWasOpened = true;
            }
            else if (_bookWasOpened)
            {
                if (introAfterBookDialogue == null)
                {
                    _waitingForBook = false;
                    _introComplete = true;
                }
                else
                {
                    Begin("intro_after_book", introAfterBookDialogue, allowMovement: false);

                    if (_activeDialogue != null)
                        _waitingForBook = false;
                }
            }

            return;
        }

        if (_ui.IsBlockingGameplay)
            return;

        if (!_introComplete)
        {
            if (Time.unscaledTime - _startTime >= introDelay)
                BeginIntro();

            return;
        }

        // Each tutorial is checked independently so the player can meet the cows,
        // trough and bull in any order. Finishing one dialogue never gates another.
        if (!_firstCowIntroComplete)
        {
            if (startingCow == null || startingCow.HasBeenPhotographed)
            {
                _firstCowIntroComplete = true;
                _firstCowPhotoComplete = true;
            }
            else if (IsNear(startingCow.transform, firstCowRadius))
            {
                Begin("first_cow_intro", firstCowIntroDialogue,
                    conversationAnchor: startingCow.transform, conversationRadius: firstCowRadius);
                return;
            }
        }

        if (!_firstCowPhotoComplete)
        {
            if (startingCow == null || startingCow.HasBeenPhotographed)
            {
                _firstCowPhotoComplete = true;
            }
            else if (visibility != null && visibility.VisibleAnimal == startingCow)
            {
                Begin("first_cow_photo", firstCowPhotoDialogue,
                    conversationAnchor: startingCow.transform, conversationRadius: firstCowRadius);
                return;
            }
        }

        if (!_troughHintComplete && !_troughSolved &&
            player != null && !player.HasApples && trough != null && IsNear(trough, troughRadius))
        {
            Begin("trough", troughDialogue,
                conversationAnchor: trough, conversationRadius: troughRadius);
            return;
        }

        if (!_hiddenCowComplete && hiddenCow != null && !hiddenCow.HasBeenPhotographed)
        {
            bool isHidden = visibility == null || visibility.VisibleAnimal != hiddenCow;

            if (isHidden && IsNear(hiddenCow.transform, hiddenCowRadius))
            {
                Begin("hidden_cow", hiddenCowDialogue,
                    conversationAnchor: hiddenCow.transform, conversationRadius: hiddenCowRadius);
                return;
            }
        }

        if (!_bullComplete && progression != null && progression.HasRevealed &&
            bull != null && !bull.HasBeenPhotographed && IsNear(bull.transform, bullRadius))
            Begin("bull", bullDialogue,
                conversationAnchor: bull.transform, conversationRadius: bullRadius);
    }

    private void BeginIntro()
    {
        if (introDialogue == null)
        {
            BeginAlbumPrompt();
            return;
        }

        Begin("intro", introDialogue, allowMovement: false);
    }

    private void BeginAlbumPrompt()
    {
        if (introAlbumPromptDialogue == null)
        {
            _waitingForBook = true;
            return;
        }

        Begin("intro_album_prompt", introAlbumPromptDialogue, allowMovement: false);

        if (_activeDialogue != null)
            _ui.SetAlbumPrompt(true);
    }

    private void Begin(string id, DialogueSequence sequence, bool allowMovement = true,
        Transform conversationAnchor = null, float conversationRadius = 0f)
    {
        if (sequence == null || _ui == null || _ui.IsBlockingGameplay)
            return;

        _ui.ShowDialogue(sequence, allowMovement);

        if (!_ui.IsDialogueOpen)
            return;

        _activeDialogue = id;

        // Only conversations that leave movement enabled are cancelled when the
        // player walks out of their area.
        _activeDialogueAnchor = allowMovement ? conversationAnchor : null;
        _activeDialogueRadius = allowMovement ? conversationRadius : 0f;
    }

    private bool HasActiveDialogueArea()
    {
        return _activeDialogueAnchor != null && _activeDialogueRadius > 0f;
    }

    private void CancelActiveDialogue()
    {
        ClearActiveDialogue();
        _ui.CloseDialogue();
    }

    private void ClearActiveDialogue()
    {
        _activeDialogue = null;
        _activeDialogueAnchor = null;
        _activeDialogueRadius = 0f;
    }

    private void CompleteActiveDialogue()
    {
        string completed = _activeDialogue;
        ClearActiveDialogue();

        switch (completed)
        {
            case "intro":
                BeginAlbumPrompt();
                break;
            case "intro_album_prompt":
                _waitingForBook = true;
                _bookWasOpened = false;
                break;
            case "intro_after_book":
                _introComplete = true;
                break;
            case "first_cow_intro":
                _firstCowIntroComplete = true;
                break;
            case "first_cow_photo":
                _firstCowPhotoComplete = true;
                break;
            case "trough":
                _troughHintComplete = true;
                break;
            case "hidden_cow":
                _hiddenCowComplete = true;
                break;
            case "bull":
                _bullComplete = true;
                break;
        }
    }

    private void OnItemPutDown(ItemType item)
    {
        if (item != ItemType.Apples)
            return;

        _troughSolved = true;
        _troughHintComplete = true;

        if (brownTravel != null)
            brownTravel.TravelToDestination();

        if (hornedTravel != null)
            hornedTravel.TravelToDestination();
    }

    private bool IsNear(Transform target, float radius)
    {
        return IsWithinRadius(target, radius * triggerRadiusScale);
    }

    // Uses the full configured radius so an open conversation does not flicker on and
    // off while the player walks along the edge of its trigger area.
    private bool IsWithinRadius(Transform target, float radius)
    {
        if (target == null || player == null)
            return false;

        return Vector3.SqrMagnitude(target.position - player.transform.position) <= radius * radius;
    }
}
