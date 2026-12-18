using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class TroughFillAnimation : MonoBehaviour
{
    [SerializeField] private Transform troughMesh;

    public const float Duration = 2.2f;

    private const int PoseRate = 10;
    private const int FirstFrame = 4;
    private const int FirstPourFrame = 9;
    private const int LastPourFrame = 16;
    private const int PhysicsStepsPerPose = 6;
    private const float HalfWidth = 0.47f;
    private const float HalfLength = 1.75f;
    private const float RimHeight = 0.57f;
    // The imported trough mesh uses +Z up and +Y along the length.
    private static readonly Quaternion SimulationToMesh = Quaternion.Euler(90f, 0f, 0f);

    private sealed class Apple
    {
        public MeshFilter Mesh;
        public Vector3 RestPosition;
        public Quaternion RestRotation;
        public Quaternion SpinOffset;
        public Vector3 Launch;
        public Vector3 ArcControl;
        public Vector3 DropControl;
        public Vector3 Landing;
        public float FlightTime;
        public float FlightDuration;
        public float Radius;
        public Vector3 Position;
        public Quaternion Spin;
        public Rigidbody Body;
    }

    private PlayerInventory _inventory;
    private Transform _playerModel;
    private Quaternion _modelRestRotation;
    private Quaternion _pourFacing;
    private Transform _bucket;
    private Transform[] _bucketApples;
    private Vector3 _bucketRestPosition;
    private Quaternion _bucketRestRotation;
    private Vector3 _bucketCenter;
    private Vector3 _bucketMouth;
    private Vector3 _rim;
    private Vector3 _outward;
    private GameObject _placedVisual;
    private Apple[] _apples;
    private int _released;
    private int _frame;
    private Scene _simulation;
    private PhysicsScene _physics;
    private PhysicsMaterial _appleMaterial;

    public bool IsPlaying { get; private set; }

    public bool TryBegin(PlayerInventory inventory, Transform playerModel, GameObject placedVisual)
    {
        if (IsPlaying || !isActiveAndEnabled || troughMesh == null || playerModel == null || placedVisual == null)
            return false;

        MeshFilter[] meshes = placedVisual.GetComponentsInChildren<MeshFilter>(true);
        if (meshes.Length == 0)
            return false;

        Transform bucket = inventory.BeginApplePour();
        if (bucket == null)
            return false;

        MeshFilter bucketMesh = bucket.Find("BUCKET")?.GetComponent<MeshFilter>();
        if (bucketMesh == null || bucketMesh.sharedMesh == null)
        {
            inventory.EndApplePour();
            return false;
        }

        _inventory = inventory;
        _playerModel = playerModel;
        _modelRestRotation = playerModel.localRotation;
        _bucket = bucket;
        _bucketRestPosition = bucket.localPosition;
        _bucketRestRotation = bucket.localRotation;
        _bucketApples = bucket.Cast<Transform>().Where(child => child.gameObject.activeSelf &&
            child.name.StartsWith("apple", StringComparison.OrdinalIgnoreCase))
            .OrderBy(child => child.localPosition.y).ToArray();
        Bounds bounds = bucketMesh.sharedMesh.bounds;
        Matrix4x4 meshToBucket = bucket.worldToLocalMatrix * bucketMesh.transform.localToWorldMatrix;
        _bucketCenter = meshToBucket.MultiplyPoint3x4(bounds.center);
        float halfHeight = Mathf.Abs(meshToBucket.m10) * bounds.extents.x +
            Mathf.Abs(meshToBucket.m11) * bounds.extents.y + Mathf.Abs(meshToBucket.m12) * bounds.extents.z;
        _bucketMouth = _bucketCenter + Vector3.up * halfHeight;
        _placedVisual = placedVisual;
        _apples = Array.ConvertAll(meshes, mesh => new Apple
        {
            Mesh = mesh,
            RestPosition = mesh.transform.localPosition,
            RestRotation = mesh.transform.localRotation,
            SpinOffset = Quaternion.Inverse(troughMesh.rotation * SimulationToMesh) * mesh.transform.rotation
        });

        FaceTrough();
        _released = 0;
        _frame = FirstFrame;
        SampleBucket();
        IsPlaying = true;
        return true;
    }

    public void Sample(float elapsed)
    {
        int nextFrame = FirstFrame + Mathf.FloorToInt(Mathf.Min(elapsed, Duration) * PoseRate);
        while (_frame < nextFrame)
        {
            _frame++;
            SampleBucket();
            if (_frame >= FirstPourFrame)
                SampleApples();
        }
    }

    public void End(bool complete)
    {
        if (!IsPlaying)
            return;

        IsPlaying = false;
        if (!complete && _placedVisual != null)
        {
            _placedVisual.SetActive(false);
            foreach (Apple apple in _apples)
            {
                apple.Mesh.transform.SetLocalPositionAndRotation(apple.RestPosition, apple.RestRotation);
                apple.Mesh.gameObject.SetActive(true);
            }
        }

        if (_bucket != null)
        {
            _bucket.SetLocalPositionAndRotation(_bucketRestPosition, _bucketRestRotation);
            foreach (Transform apple in _bucketApples)
                apple.gameObject.SetActive(true);
            if (_inventory != null)
                _inventory.EndApplePour();
        }
        if (_playerModel != null)
            _playerModel.localRotation = _modelRestRotation;

        if (_simulation.isLoaded)
            SceneManager.UnloadSceneAsync(_simulation);
        if (_appleMaterial != null)
            Destroy(_appleMaterial);

        _inventory = null;
        _apples = null;
        _bucketApples = null;
        _simulation = default;
        _appleMaterial = null;
    }

    private void OnDisable()
    {
        End(false);
    }

    private void FaceTrough()
    {
        Transform player = _bucket.parent;
        Vector3 position = ToSimulation(player.position);

        if (Mathf.Abs(position.x) - HalfWidth >= Mathf.Abs(position.z) - HalfLength)
        {
            _outward = Vector3.right * Mathf.Sign(position.x);
            float along = Mathf.Sign(position.z) * Mathf.Clamp(Mathf.Abs(position.z), 0.43f, 1.28f);
            _rim = new Vector3(_outward.x * HalfWidth, RimHeight, along);
        }
        else
        {
            _outward = Vector3.forward * Mathf.Sign(position.z);
            _rim = new Vector3(Mathf.Clamp(position.x, -0.15f, 0.15f), RimHeight, _outward.z * HalfLength);
        }

        Vector3 direction = Vector3.ProjectOnPlane(FromSimulation(_rim) - player.position, Vector3.up);
        _pourFacing = direction.sqrMagnitude > 0.01f
            ? Quaternion.Inverse(player.rotation) * Quaternion.LookRotation(direction)
            : Quaternion.identity;
        // Turn the visible rig and the bucket around the planted player root.
        _playerModel.localRotation = _pourFacing * _modelRestRotation;
    }

    private void SampleBucket()
    {
        float tip = _frame switch
        {
            7 => 8f,
            8 => 38f,
            9 => 76f,
            10 => 85f,
            11 => 94f,
            >= 12 and <= 15 => 100f,
            16 => 93f,
            17 => 62f,
            18 => 40f,
            19 => 16f,
            _ => 0f
        };
        float lift = _frame switch
        {
            6 => 0.18f,
            7 => 0.36f,
            8 => 0.68f,
            >= FirstPourFrame and <= LastPourFrame => 1f,
            17 => 0.76f,
            18 => 0.48f,
            19 => 0.22f,
            _ => 0f
        };

        Vector3 restCenter = _bucketRestPosition + _bucketRestRotation * Vector3.Scale(_bucketCenter, _bucket.localScale);
        Quaternion rotation = Quaternion.AngleAxis(tip, Vector3.right) * _bucketRestRotation;
        Vector3 raisedMouth = FromSimulation(_rim - _outward * 0.24f + Vector3.up * 0.55f);
        Vector3 raisedCenter = Quaternion.Inverse(_pourFacing) * _bucket.parent.InverseTransformPoint(raisedMouth) -
            rotation * Vector3.Scale(_bucketMouth - _bucketCenter, _bucket.localScale);
        raisedCenter.x = Mathf.Clamp(raisedCenter.x, -0.16f, 0.16f);
        raisedCenter.y = Mathf.Clamp(raisedCenter.y, restCenter.y + 0.12f, restCenter.y + 0.31f);
        raisedCenter.z = Mathf.Clamp(raisedCenter.z, 0.35f, 0.58f);
        Vector3 center = Vector3.Lerp(restCenter, raisedCenter, lift);
        Vector3 origin = center - rotation * Vector3.Scale(_bucketCenter, _bucket.localScale);
        _bucket.SetLocalPositionAndRotation(_pourFacing * origin, _pourFacing * rotation);
    }

    private void SampleApples()
    {
        if (_frame == FirstPourFrame)
            StartSimulation();

        int pourFrames = LastPourFrame - FirstPourFrame + 1;
        int released = Mathf.Min(_apples.Length, (_frame - FirstPourFrame + 1) * _apples.Length / pourFrames);
        int start = _released;
        for (int step = 1; step <= PhysicsStepsPerPose; step++)
        {
            int target = start + step * (released - start) / PhysicsStepsPerPose;
            while (_released < target)
                ReleaseApple(_released++);
            const float stepDuration = 1f / (PoseRate * PhysicsStepsPerPose);
            for (int i = 0; i < _released; i++)
                AdvanceFlight(_apples[i], stepDuration);
            _physics.Simulate(stepDuration);
        }

        int remaining = Mathf.CeilToInt((1f - (float)_released / _apples.Length) * _bucketApples.Length);
        for (int i = 0; i < _bucketApples.Length; i++)
            _bucketApples[i].gameObject.SetActive(i < remaining);

        SetApplePoses();
    }

    private void StartSimulation()
    {
        // Keep the decorative physics independent of the player and other Level1 objects.
        _simulation = SceneManager.CreateScene($"Trough apple physics {GetInstanceID()}",
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        _physics = _simulation.GetPhysicsScene();
        _appleMaterial = new PhysicsMaterial("Trough apple contact")
        {
            dynamicFriction = 0.38f,
            staticFriction = 0.46f,
            bounciness = 0.12f
        };

        // Match the molded floor, inner walls, and center divider of the Level1 trough.
        AddBoundary(new Vector3(0f, 0.422f, 0f), new Vector3(0.82f, 0.09f, 3.28f));
        AddBoundary(new Vector3(0f, 0.518f, 0f), new Vector3(0.65f, 0.106f, 0.33f));
        for (int side = -1; side <= 1; side += 2)
        {
            AddBoundary(new Vector3(side * 0.37f, 0.98f, 0f), new Vector3(0.10f, 1.06f, 3.28f));
            AddBoundary(new Vector3(0f, 0.98f, side * 1.56f), new Vector3(0.84f, 1.06f, 0.12f));
        }

        foreach (Apple apple in _apples)
            apple.Mesh.gameObject.SetActive(false);
        _placedVisual.SetActive(true);
    }

    private void AddBoundary(Vector3 position, Vector3 size)
    {
        BoxCollider boundary = CreateSimulationObject("Tray surface", position).AddComponent<BoxCollider>();
        boundary.size = size;
        boundary.sharedMaterial = _appleMaterial;
    }

    private GameObject CreateSimulationObject(string objectName, Vector3 position)
    {
        GameObject instance = new GameObject(objectName);
        SceneManager.MoveGameObjectToScene(instance, _simulation);
        instance.transform.position = position;
        return instance;
    }

    private void ReleaseApple(int index)
    {
        Apple apple = _apples[index];
        float spread = Mathf.Repeat(index * 0.618034f, 1f) * 2f - 1f;
        Vector3 size = Vector3.Scale(apple.Mesh.sharedMesh.bounds.size, apple.Mesh.transform.lossyScale);
        apple.Radius = Mathf.Max(size.x, size.y, size.z) * 0.46f;
        float side = (index % 2 == 0 ? -0.15f : 0.15f) + spread * 0.02f;
        float lip = index % 4 < 2 ? 0.21f : 0.01f;
        Vector3 exit = _bucket.TransformPoint(_bucketMouth) + _bucket.up * (apple.Radius + 0.045f) +
            _bucket.right * side + _bucket.forward * lip;

        apple.Launch = ToSimulation(exit);
        // Cycle through the basin so consecutive apples do not land on the same spot.
        int cell = index * 7 % 18;
        float across = (cell % 3 - 1) * 0.19f + spread * 0.016f;
        float along = (0.34f + (cell / 3) * 0.20f + spread * 0.024f) * Mathf.Sign(_rim.z);
        apple.Landing = new Vector3(across, 0.92f, along);
        Vector3 exitDirection = ToSimulation(exit + _bucket.up) - apple.Launch;
        apple.ArcControl = apple.Launch + exitDirection * 0.24f + Vector3.up * 0.14f;
        apple.DropControl = apple.Landing + Vector3.up * 0.22f;
        apple.FlightDuration = Mathf.Clamp(0.13f + Vector3.Distance(apple.Launch, apple.Landing) * 0.13f, 0.2f, 0.44f);
        apple.Mesh.gameObject.SetActive(true);
    }

    private void AdvanceFlight(Apple apple, float step)
    {
        if (apple.Body != null)
            return;

        apple.FlightTime += step;
        float t = Mathf.Clamp01(apple.FlightTime / apple.FlightDuration);
        Vector3 start = Vector3.Lerp(apple.Launch, apple.ArcControl, t);
        Vector3 middle = Vector3.Lerp(apple.ArcControl, apple.DropControl, t);
        Vector3 end = Vector3.Lerp(apple.DropControl, apple.Landing, t);
        apple.Position = Vector3.Lerp(Vector3.Lerp(start, middle, t), Vector3.Lerp(middle, end, t), t);
        apple.Spin = Quaternion.Euler(180f * t, 80f * t, 55f * t);
        if (t < 1f)
            return;

        // The arc clears the bucket and rim. From here the apples can hit one another and settle in the basin.
        GameObject bodyObject = CreateSimulationObject("Falling apple", apple.Position);
        bodyObject.transform.rotation = apple.Spin;
        SphereCollider sphere = bodyObject.AddComponent<SphereCollider>();
        sphere.radius = apple.Radius;
        sphere.sharedMaterial = _appleMaterial;

        Rigidbody body = bodyObject.AddComponent<Rigidbody>();
        body.mass = 0.15f;
        body.linearDamping = 1.2f;
        body.angularDamping = 1.3f;
        body.maxDepenetrationVelocity = 0.65f;
        body.maxLinearVelocity = 3f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity = Vector3.down * Mathf.Min(2f, 0.66f / apple.FlightDuration);
        body.angularVelocity = new Vector3(4f, 2f, -2f);
        apple.Body = body;
    }

    private void SetApplePoses()
    {
        Quaternion rotation = troughMesh.rotation * SimulationToMesh;
        for (int i = 0; i < _released; i++)
        {
            Apple apple = _apples[i];
            Transform visual = apple.Mesh.transform;
            Quaternion spin = apple.Body != null ? apple.Body.rotation : apple.Spin;
            Vector3 position = apple.Body != null ? apple.Body.position : apple.Position;
            visual.rotation = rotation * spin * apple.SpinOffset;
            visual.position = FromSimulation(position) - visual.TransformVector(apple.Mesh.sharedMesh.bounds.center);
        }
    }

    private Vector3 FromSimulation(Vector3 point)
    {
        return troughMesh.position + troughMesh.rotation * (SimulationToMesh * point);
    }

    private Vector3 ToSimulation(Vector3 position)
    {
        return Quaternion.Inverse(troughMesh.rotation * SimulationToMesh) * (position - troughMesh.position);
    }
}
