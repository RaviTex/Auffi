using System;
using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CanopyWindAttachments : MonoBehaviour
{
    [Serializable]
    private struct Attachment
    {
        public MeshRenderer apple;
        public Vector3 vertexA;
        public Vector3 vertexB;
        public Vector3 vertexC;
        public Vector3 barycentricWeights;
    }

    private static readonly int WindHeightId = Shader.PropertyToID("_WindHeightOS");
    private static readonly int WindStartId = Shader.PropertyToID("_WindStart");
    private static readonly int WindEndId = Shader.PropertyToID("_WindEnd");
    private static readonly int WindAmountId = Shader.PropertyToID("_WindAmount");
    private static readonly int AttachmentStrengthId = Shader.PropertyToID("_WindAttachmentStrength");

    [SerializeField] private Attachment[] attachments = Array.Empty<Attachment>();

    private void OnEnable() => RefreshPreview();

    private void Update() => RefreshPreview();

    private void RefreshPreview()
    {
        // The shader animates continuously. The editor only needs to refresh the
        // attachment data when the scene changes.
        if (!Application.IsPlaying(gameObject) && GetComponentInParent<WindSway>() is { isActiveAndEnabled: true } wind)
            wind.ApplyWind(padBounds: false);
    }

    internal void ApplyWind(MaterialPropertyBlock properties)
    {
        Transform parent = transform.parent;
        if (parent == null || !parent.TryGetComponent(out MeshRenderer canopy))
            return;

        Material material = canopy.sharedMaterial;
        if (material == null || !material.HasProperty(WindAmountId))
            return;

        canopy.GetPropertyBlock(properties);
        Vector4 height = properties.GetVector(WindHeightId);
        float start = material.GetFloat(WindStartId);
        float range = Mathf.Max(material.GetFloat(WindEndId) - start, 0.00001f);
        float amount = material.GetFloat(WindAmountId);

        float BendAtVertex(Vector3 vertex)
        {
            float normalizedHeight = Mathf.Clamp01(Vector3.Dot(height, vertex) + height.w);
            return Mathf.SmoothStep(0f, 1f, (normalizedHeight - start) / range);
        }

        foreach (Attachment attachment in attachments)
        {
            if (attachment.apple == null)
                continue;

            // The GPU moves each corner of the leaf triangle. Interpolate those
            // three bend weights to match the surface point between them.
            Vector3 weights = attachment.barycentricWeights;
            float bend = weights.x * BendAtVertex(attachment.vertexA)
                       + weights.y * BendAtVertex(attachment.vertexB)
                       + weights.z * BendAtVertex(attachment.vertexC);
            attachment.apple.GetPropertyBlock(properties);
            properties.SetFloat(AttachmentStrengthId, bend * amount);
            attachment.apple.SetPropertyBlock(properties);
        }
    }
}
