using System.Collections;
using UnityEngine;
using UnityEngine.Events;

[DisallowMultipleComponent]
public sealed class BarnDoors : MonoBehaviour
{
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;
    [SerializeField] private UnityEvent onOpened = new UnityEvent();

    private const float OpenDuration = 0.8f;
    private const float OpenAngle = 100f;

    private bool _opening;
    private bool _opened;
    private Quaternion _leftClosed;
    private Quaternion _rightClosed;

    private void Awake()
    {
        if (leftDoor != null)
            _leftClosed = leftDoor.localRotation;
        if (rightDoor != null)
            _rightClosed = rightDoor.localRotation;
    }

    public void Open()
    {
        if (_opening || _opened || !isActiveAndEnabled || leftDoor == null || rightDoor == null)
            return;

        _opening = true;
        StartCoroutine(OpenDoors());
    }

    private IEnumerator OpenDoors()
    {
        for (float elapsed = 0f; elapsed < OpenDuration; elapsed += Time.deltaTime)
        {
            SetDoorAngles(Mathf.SmoothStep(0f, OpenAngle, elapsed / OpenDuration));
            yield return null;
        }

        SetDoorAngles(OpenAngle);
        _opening = false;
        _opened = true;
        onOpened.Invoke();
    }

    private void OnDisable()
    {
        if (!_opening)
            return;

        StopAllCoroutines();
        _opening = false;
        SetDoorAngles(0f);
    }

    private void SetDoorAngles(float angle)
    {
        leftDoor.localRotation = _leftClosed * Quaternion.Euler(0f, angle, 0f);
        rightDoor.localRotation = _rightClosed * Quaternion.Euler(0f, -angle, 0f);
    }
}
