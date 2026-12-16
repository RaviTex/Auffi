using UnityEngine;

// Gives the plant a shared wind height range and pads its bounds for culling.
[DisallowMultipleComponent]
public class WindSway : MonoBehaviour
{
    private const string WindShaderName = "Auffi/Wind Unlit";
    private static readonly int WindHeightId = Shader.PropertyToID("_WindHeightOS");
    private static readonly int WindOriginId = Shader.PropertyToID("_WindOriginOS");

    [Tooltip("Extra world-space margin added to the renderer bounds.")]
    [SerializeField, Min(0f)] private float boundsMargin = 1f;

    private void Awake() => ApplyWind(padBounds: true);

    internal void ApplyWind(bool padBounds)
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        Vector3 plantOrigin = transform.position;

        // Measure the rest geometry along world up before expanding the culling bounds.
        float bottom = float.PositiveInfinity;
        float top = float.NegativeInfinity;
        foreach (Renderer target in renderers)
        {
            if (target is not MeshRenderer && target is not SkinnedMeshRenderer)
                continue;

            Bounds bounds = target.localBounds;
            Vector4 height = GetHeightProjection(target, plantOrigin.y);
            Vector3 axis = height;
            float center = Vector3.Dot(axis, bounds.center) + height.w;
            float extent = Vector3.Dot(
                new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)), bounds.extents);
            bottom = Mathf.Min(bottom, center - extent);
            top = Mathf.Max(top, center + extent);
        }

        float inverseHeight = top > bottom ? 1f / (top - bottom) : 0f;
        var properties = new MaterialPropertyBlock();
        foreach (Renderer target in renderers)
        {
            if (top >= bottom && UsesWindShader(target))
            {
                Vector4 height = GetHeightProjection(target, plantOrigin.y);
                height.w -= bottom;
                Vector3 originOS = target.worldToLocalMatrix.MultiplyPoint3x4(plantOrigin);
                target.GetPropertyBlock(properties);
                properties.SetVector(WindHeightId, height * inverseHeight);
                properties.SetVector(WindOriginId, new Vector4(originOS.x, originOS.y, originOS.z, 1f));
                target.SetPropertyBlock(properties);
            }

            if (!padBounds)
                continue;

            Vector3 scale = target.transform.lossyScale;
            Vector3 margin = new Vector3(
                boundsMargin / Mathf.Max(Mathf.Abs(scale.x), 0.0001f),
                boundsMargin / Mathf.Max(Mathf.Abs(scale.y), 0.0001f),
                boundsMargin / Mathf.Max(Mathf.Abs(scale.z), 0.0001f));

            Bounds bounds = target.localBounds;
            bounds.extents += margin;
            target.localBounds = bounds;
        }

        foreach (CanopyWindAttachments canopy in GetComponentsInChildren<CanopyWindAttachments>(true))
        {
            if (canopy.enabled)
                canopy.ApplyWind(properties);
        }
    }

    private static Vector4 GetHeightProjection(Renderer target, float originY)
    {
        Vector4 height = target.localToWorldMatrix.GetRow(1);
        height.w -= originY;
        return height;
    }

    private static bool UsesWindShader(Renderer target)
    {
        foreach (Material material in target.sharedMaterials)
        {
            if (material != null && material.shader != null && material.shader.name == WindShaderName)
                return true;
        }

        return false;
    }
}
