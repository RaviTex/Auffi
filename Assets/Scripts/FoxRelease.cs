using System.Collections;
using UnityEngine;

public class FoxRelease : MonoBehaviour
{
    [SerializeField] private Vector3 localOffset = new Vector3(0f, 0f, 1.25f);
    [SerializeField, Min(0.01f)] private float duration = 0.8f;

    public void Release()
    {
        StartCoroutine(MoveOut());
    }

    private IEnumerator MoveOut()
    {
        Vector3 start = transform.localPosition;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            transform.localPosition = start + localOffset * Mathf.SmoothStep(0f, 1f, elapsed / duration);
            yield return null;
        }

        transform.localPosition = start + localOffset;
    }
}
