using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Finds which nearby animal is visible to the camera by rendering the scene with the animal
// drawn in a key color and scanning the result. The scene's depth testing handles occlusion
// with the real meshes. Visible pixels are compared against a silhouette render of the animal
// to enforce a minimum visible fraction.
public class AnimalVisibilitySampler : MonoBehaviour
{
    [Header("Detection")]
    [Tooltip("Radius around the player in which animals are checked.")]
    [SerializeField] private float detectionDistance = 4f;
    [Tooltip("Minimum percentage of the animal's on-screen silhouette that must be unoccluded to count as visible.")]
    [Range(0f, 100f)]
    [SerializeField] private float minimumVisiblePercentage = 20f;
    [Tooltip("How often animal visibility is re-checked, in seconds.")]
    [SerializeField] private float checkInterval = 0.1f;
    [Tooltip("How long an animal stays visible after it was last seen. Prevents flickering between checks.")]
    [SerializeField] private float graceTime = 0.15f;

    [Header("Rendering")]
    [SerializeField] private Camera visibilityCamera;
    [Tooltip("Height in pixels of the internal visibility render. Width follows the game's aspect ratio.")]
    [SerializeField] private int textureHeight = 90;
    [Tooltip("Excludes the player's layer from the visibility render, so the player never blocks the view of an animal.")]
    [SerializeField] private bool ignorePlayer = true;
    [SerializeField] private bool debugVisibility;

    private const int MaxAnimalsDetected = 16;
    private const int UiLayer = 5;
    private const int PlayerLayer = 8;
    private const int SilhouetteLayer = 31;

    private Camera _camera;
    private RenderTexture _visibilityTexture;
    private RenderTexture _silhouetteTexture;
    private Material _keyMaterial;
    private Coroutine _checkLoop;
    private LayerMask _animalMask;
    private Comparison<Candidate> _bestFirst;
    private float _nextCheckTime;
    private float _lastSeenTime = float.NegativeInfinity;
    private Animal _seenAnimal;
    private Vector3 _seenCenter;
    private string _lastDebugMessage;

    private bool _readbackPending;
    private bool _readbackError;
    private bool _silhouetteRequired;
    private int _readbacksPending;
    private int _visiblePixelCount;
    private int _silhouettePixelCount;
    private Animal _pendingAnimal;
    private Vector3 _pendingCenter;

    private readonly Collider[] _animalsInRange = new Collider[MaxAnimalsDetected];
    private readonly List<Candidate> _candidates = new List<Candidate>();
    private readonly Plane[] _frustumPlanes = new Plane[6];
    private readonly List<Renderer> _targetRenderers = new List<Renderer>();
    private readonly List<Renderer> _keyedRenderers = new List<Renderer>();
    private readonly List<Material[]> _originalMaterials = new List<Material[]>();
    private readonly List<GameObject> _silhouetteObjects = new List<GameObject>();
    private readonly List<int> _silhouetteOriginalLayers = new List<int>();

    private bool _paused;

    // Set while the player holds a real item, when sampling would be pointless.
    public bool Paused
    {
        get => _paused;
        set
        {
            if (_paused == value)
                return;

            _paused = value;

            if (value)
                ResetVisibleAnimal();
            else
                RefreshVisibleAnimal();
        }
    }

    // Raised when the effective visibility state changes. Called with null when no animal
    // is visible anymore. The state already accounts for Paused, grace time and photography.
    public event Action<Animal> VisibleAnimalChanged;

    public Animal VisibleAnimal { get; private set; }
    public Vector3 VisibleAnimalCenter { get; private set; }

    public bool TryGetVisibleAnimal(out Animal animal, out Vector3 center)
    {
        animal = VisibleAnimal;
        center = animal != null ? VisibleAnimalCenter : Vector3.zero;
        return animal != null;
    }

    public bool IsInRange(Animal animal)
    {
        int count = OverlapAnimalsInRange();
        for (int i = 0; i < count; i++)
        {
            if (_animalsInRange[i].GetComponentInParent<Animal>() == animal)
                return true;
        }

        return false;
    }

    private int OverlapAnimalsInRange()
    {
        return Physics.OverlapSphereNonAlloc(transform.position, detectionDistance, _animalsInRange, _animalMask);
    }

    private void Start()
    {
        _camera = Camera.main;
        _animalMask = LayerMask.GetMask("Animal");
        _bestFirst = CompareByPreference;

        if (InitializeVisibilityCamera())
            _checkLoop = StartCoroutine(CheckForVisibleAnimals());
    }

    private void OnDestroy()
    {
        if (_checkLoop != null)
            StopCoroutine(_checkLoop);

        DisposeResources();
    }

    private IEnumerator CheckForVisibleAnimals()
    {
        var waitForEndOfFrame = new WaitForEndOfFrame();

        while (true)
        {
            yield return waitForEndOfFrame;

            RefreshVisibleAnimal();

            if (Paused)
            {
                if (debugVisibility)
                    LogVisibilityDebug();

                continue;
            }

            if (Time.unscaledTime < _nextCheckTime || _readbackPending)
                continue;

            _nextCheckTime = Time.unscaledTime + checkInterval;

            try
            {
                if (RenderAnimalForCheck(out _pendingAnimal, out _pendingCenter))
                {
                    _readbackPending = true;
                    StartReadbacks();
                }
                else
                {
                    if (debugVisibility)
                        LogVisibilityDebug();
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Debug.LogError("[AnimalVisibilitySampler] Visibility rendering failed. Animal visibility is disabled.");
                ResetVisibleAnimal();
                StopLoopAndDispose();
                yield break;
            }
        }
    }

    // Renders the animal that best matches the current view, with every renderer keyed, so no
    // part of it can occlude another and hide the whole animal.
    private bool RenderAnimalForCheck(out Animal animal, out Vector3 center)
    {
        animal = null;
        center = default;

        if (visibilityCamera == null)
            return false;

        GatherCandidates(OverlapAnimalsInRange());

        GeometryUtility.CalculateFrustumPlanes(_camera, _frustumPlanes);

        foreach (Candidate candidate in _candidates)
        {
            _targetRenderers.Clear();
            candidate.Animal.GetComponentsInChildren(_targetRenderers);

            if (!IsInsideFrustum(out Bounds bounds))
                continue;

            // The key materials and silhouette layers only live for this synchronous render request.
            try
            {
                if (!ApplyKeyMaterials())
                    continue;

                SubmitRender(_visibilityTexture);

                if (minimumVisiblePercentage > 0f)
                    SubmitSilhouetteRender();
            }
            finally
            {
                RestoreKeyMaterials();
            }

            animal = candidate.Animal;
            center = bounds.center;
            return true;
        }

        return false;
    }

    // One entry per animal, the one closest to the center of the view first. The overlap order
    // is unspecified and an animal has several colliders, so this keeps the result stable.
    private void GatherCandidates(int count)
    {
        _candidates.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider collider = _animalsInRange[i];
            if (collider == null)
                continue;

            Animal animal = collider.GetComponentInParent<Animal>();
            if (animal == null || animal.HasBeenPhotographed)
                continue;

            Vector3 center = collider.bounds.center;
            var candidate = new Candidate
            {
                Animal = animal,
                SqrDistance = (center - transform.position).sqrMagnitude,
                ViewAngle = Vector3.Angle(_camera.transform.forward, center - _camera.transform.position)
            };

            int index = IndexOf(animal);
            if (index < 0)
                _candidates.Add(candidate);
            else if (candidate.SqrDistance < _candidates[index].SqrDistance)
                _candidates[index] = candidate;
        }

        _candidates.Sort(_bestFirst);
    }

    private int IndexOf(Animal animal)
    {
        for (int i = 0; i < _candidates.Count; i++)
        {
            if (_candidates[i].Animal == animal)
                return i;
        }

        return -1;
    }

    private static int CompareByPreference(Candidate a, Candidate b)
    {
        int byAngle = a.ViewAngle.CompareTo(b.ViewAngle);
        return byAngle != 0 ? byAngle : a.SqrDistance.CompareTo(b.SqrDistance);
    }

    private bool IsInsideFrustum(out Bounds bounds)
    {
        bool hasBounds = false;
        bounds = default;

        foreach (Renderer renderer in _targetRenderers)
        {
            if (renderer == null || !renderer.enabled)
                continue;

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds && GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds);
    }

    private bool ApplyKeyMaterials()
    {
        _keyedRenderers.Clear();
        _originalMaterials.Clear();

        foreach (Renderer renderer in _targetRenderers)
        {
            if (renderer == null || !renderer.enabled || _keyedRenderers.Contains(renderer))
                continue;

            _keyedRenderers.Add(renderer);
            _originalMaterials.Add(renderer.sharedMaterials);
        }

        for (int i = 0; i < _keyedRenderers.Count; i++)
        {
            int materialCount = Mathf.Max(1, _originalMaterials[i].Length);
            var keyedMaterials = new Material[materialCount];

            for (int j = 0; j < materialCount; j++)
                keyedMaterials[j] = _keyMaterial;

            _keyedRenderers[i].sharedMaterials = keyedMaterials;
        }

        return _keyedRenderers.Count > 0;
    }

    private void RestoreKeyMaterials()
    {
        for (int i = 0; i < _keyedRenderers.Count; i++)
            _keyedRenderers[i].sharedMaterials = _originalMaterials[i];
    }

    private void SubmitRender(RenderTexture destination)
    {
        visibilityCamera.transform.SetPositionAndRotation(_camera.transform.position, _camera.transform.rotation);
        visibilityCamera.aspect = _camera.aspect;
        visibilityCamera.orthographic = _camera.orthographic;
        visibilityCamera.orthographicSize = _camera.orthographicSize;
        visibilityCamera.fieldOfView = _camera.fieldOfView;
        visibilityCamera.targetTexture = destination;

        RenderPipeline.SubmitRenderRequest(visibilityCamera,
            new UniversalRenderPipeline.SingleCameraRequest { destination = destination });
    }

    private void SubmitSilhouetteRender()
    {
        _silhouetteObjects.Clear();
        _silhouetteOriginalLayers.Clear();

        foreach (Renderer renderer in _keyedRenderers)
        {
            GameObject target = renderer.gameObject;
            if (_silhouetteObjects.Contains(target))
                continue;

            _silhouetteObjects.Add(target);
            _silhouetteOriginalLayers.Add(target.layer);
            target.layer = SilhouetteLayer;
        }

        int cullingMask = visibilityCamera.cullingMask;

        try
        {
            visibilityCamera.cullingMask = 1 << SilhouetteLayer;
            SubmitRender(_silhouetteTexture);
        }
        finally
        {
            visibilityCamera.cullingMask = cullingMask;

            for (int i = 0; i < _silhouetteObjects.Count; i++)
                _silhouetteObjects[i].layer = _silhouetteOriginalLayers[i];
        }
    }

    private void StartReadbacks()
    {
        _visiblePixelCount = 0;
        _silhouettePixelCount = 0;
        _readbackError = false;
        _silhouetteRequired = minimumVisiblePercentage > 0f;
        _readbacksPending = _silhouetteRequired ? 2 : 1;

        AsyncGPUReadback.Request(_visibilityTexture, 0, OnVisibleReadback);

        if (_silhouetteRequired)
            AsyncGPUReadback.Request(_silhouetteTexture, 0, OnSilhouetteReadback);
    }

    private void OnVisibleReadback(AsyncGPUReadbackRequest request)
    {
        if (request.hasError)
            _readbackError = true;
        else
            _visiblePixelCount = CountKeyPixels(request.GetData<Color32>());

        OnReadbacksFinished();
    }

    private void OnSilhouetteReadback(AsyncGPUReadbackRequest request)
    {
        if (request.hasError)
            _readbackError = true;
        else
            _silhouettePixelCount = CountKeyPixels(request.GetData<Color32>());

        OnReadbacksFinished();
    }

    private void OnReadbacksFinished()
    {
        _readbacksPending--;
        if (_readbacksPending > 0)
            return;

        _readbackPending = false;

        if (_visibilityTexture == null || _silhouetteRequired && _silhouetteTexture == null)
            return;

        if (_readbackError)
        {
            Debug.LogError("[AnimalVisibilitySampler] GPU readback failed. Animal visibility is disabled.");
            ResetVisibleAnimal();
            StopLoopAndDispose();
            return;
        }

        Animal animal = null;
        Vector3 center = default;

        if (!Paused && _visiblePixelCount > 0)
        {
            float visibleFraction = 1f;

            if (_silhouetteRequired)
            {
                visibleFraction = _silhouettePixelCount > 0
                    ? (float)_visiblePixelCount / _silhouettePixelCount
                    : 0f;
            }

            if (visibleFraction * 100f >= minimumVisiblePercentage)
            {
                animal = _pendingAnimal;
                center = _pendingCenter;
            }
        }

        SetSeenAnimal(animal, center);

        if (debugVisibility && animal == null)
            LogVisibilityDebug();
    }

    private static int CountKeyPixels(NativeArray<Color32> pixels)
    {
        int count = 0;

        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 pixel = pixels[i];
            if (pixel.r > 128 && pixel.b > 128 && pixel.g < 64)
                count++;
        }

        return count;
    }

    private void SetSeenAnimal(Animal animal, Vector3 center)
    {
        if (animal != null)
        {
            _seenAnimal = animal;
            _seenCenter = center;
            _lastSeenTime = Time.time;
        }

        RefreshVisibleAnimal();
    }

    // Resolves the animal the player can currently photograph. A failed check keeps the last
    // sighting alive for graceTime so noise between samples does not flicker the camera.
    private void RefreshVisibleAnimal()
    {
        Animal visible = null;
        Vector3 center = default;

        if (!Paused && _seenAnimal != null && !_seenAnimal.HasBeenPhotographed &&
            Time.time - _lastSeenTime <= graceTime)
        {
            visible = _seenAnimal;
            center = _seenCenter;
        }

        if (visible == VisibleAnimal)
        {
            VisibleAnimalCenter = center;
            return;
        }

        VisibleAnimal = visible;
        VisibleAnimalCenter = center;
        VisibleAnimalChanged?.Invoke(visible);
    }

    private void ResetVisibleAnimal()
    {
        _seenAnimal = null;
        _lastSeenTime = float.NegativeInfinity;
        RefreshVisibleAnimal();
    }

    private bool InitializeVisibilityCamera()
    {
        if (_camera == null)
        {
            Debug.LogError("[AnimalVisibilitySampler] No main camera found. Animal visibility is disabled.");
            return false;
        }

        if (visibilityCamera == null ||
            !visibilityCamera.TryGetComponent(out UniversalAdditionalCameraData cameraData))
        {
            Debug.LogError("[AnimalVisibilitySampler] Assign a visibility camera with URP camera data.", this);
            return false;
        }

        Shader keyShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (keyShader == null)
        {
            Debug.LogError("[AnimalVisibilitySampler] URP unlit shader not found. Animal visibility is disabled.");
            return false;
        }

        int height = Mathf.Max(16, textureHeight);
        int width = Mathf.Max(16, Mathf.RoundToInt(height * _camera.aspect));

        _visibilityTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
        {
            name = "AnimalVisibility",
            filterMode = FilterMode.Point,
            antiAliasing = 1,
            useMipMap = false
        };
        _visibilityTexture.Create();

        _silhouetteTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
        {
            name = "AnimalVisibilitySilhouette",
            filterMode = FilterMode.Point,
            antiAliasing = 1,
            useMipMap = false
        };
        _silhouetteTexture.Create();

        _keyMaterial = new Material(keyShader)
        {
            name = "AnimalVisibilityKey",
            renderQueue = 2450
        };
        if (_keyMaterial.HasProperty("_BaseColor"))
            _keyMaterial.SetColor("_BaseColor", Color.magenta);
        else if (_keyMaterial.HasProperty("_Color"))
            _keyMaterial.SetColor("_Color", Color.magenta);
        if (_keyMaterial.HasProperty("_Surface"))
            _keyMaterial.SetFloat("_Surface", 0f);

        visibilityCamera.CopyFrom(_camera);
        visibilityCamera.enabled = false;
        visibilityCamera.targetTexture = _visibilityTexture;
        visibilityCamera.clearFlags = CameraClearFlags.SolidColor;
        visibilityCamera.backgroundColor = Color.black;
        // Skip the UI layer, and the player's own layer so the player never blocks an animal.
        int excludedLayers = (1 << UiLayer) | (ignorePlayer ? 1 << PlayerLayer : 0);
        visibilityCamera.cullingMask = ~excludedLayers;
        visibilityCamera.allowHDR = false;
        visibilityCamera.allowMSAA = false;
        visibilityCamera.useOcclusionCulling = false;
        visibilityCamera.depthTextureMode = DepthTextureMode.None;

        cameraData.renderPostProcessing = false;
        cameraData.renderShadows = false;
        cameraData.requiresColorOption = CameraOverrideOption.Off;
        cameraData.requiresDepthOption = CameraOverrideOption.Off;

        if (!RenderPipeline.SupportsRenderRequest(visibilityCamera, new UniversalRenderPipeline.SingleCameraRequest()))
        {
            Debug.LogError("[AnimalVisibilitySampler] URP render requests are not supported. Animal visibility is disabled.");
            DisposeResources();
            return false;
        }

        return true;
    }

    private void StopLoopAndDispose()
    {
        DisposeResources();

        if (_checkLoop != null)
        {
            StopCoroutine(_checkLoop);
            _checkLoop = null;
        }
    }

    private void DisposeResources()
    {
        if (visibilityCamera != null)
            visibilityCamera.targetTexture = null;

        if (_visibilityTexture != null)
        {
            _visibilityTexture.Release();
            Destroy(_visibilityTexture);
            _visibilityTexture = null;
        }

        if (_silhouetteTexture != null)
        {
            _silhouetteTexture.Release();
            Destroy(_silhouetteTexture);
            _silhouetteTexture = null;
        }

        if (_keyMaterial != null)
        {
            Destroy(_keyMaterial);
            _keyMaterial = null;
        }
    }

    private void LogVisibilityDebug()
    {
        string message = visibilityCamera == null
            ? "Animal visibility rendering is unavailable"
            : Paused
                ? "Holding an item: camera stays away"
                : _candidates.Count == 0
                    ? $"No animals within detectionDistance ({detectionDistance})"
                    : $"{_candidates.Count} animal(s) in range but none reached the " +
                      $"{minimumVisiblePercentage:0.#}% visibility threshold";

        if (message == _lastDebugMessage)
            return;

        _lastDebugMessage = message;
        Debug.Log($"[AnimalVisibilitySampler] {message}");
    }

    private struct Candidate
    {
        public Animal Animal;
        public float SqrDistance;
        public float ViewAngle;
    }
}
