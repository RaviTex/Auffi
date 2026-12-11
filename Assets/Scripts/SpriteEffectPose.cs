using UnityEngine;

internal static class SpriteEffectPose
{
    public static void Set(SpriteRenderer renderer, Vector3 center, Quaternion rotation, float scale)
    {
        Transform effect = renderer.transform;
        Vector3 offset = renderer.sprite.bounds.center * scale;
        effect.SetPositionAndRotation(center - rotation * offset, rotation);

        // The owning prefab may be scaled, but effect sizes are specified in world units.
        Transform parent = effect.parent;
        Quaternion localRotation = effect.localRotation;
        effect.localScale = new Vector3(
            ScaleAxis(parent, localRotation * Vector3.right, scale),
            ScaleAxis(parent, localRotation * Vector3.up, scale),
            ScaleAxis(parent, localRotation * Vector3.forward, scale));
    }

    private static float ScaleAxis(Transform parent, Vector3 axis, float scale)
    {
        float parentScale = parent.TransformVector(axis).magnitude;
        return parentScale > 0f ? scale / parentScale : 0f;
    }
}
