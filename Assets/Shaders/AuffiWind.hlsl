#ifndef AUFFI_WIND_INCLUDED
#define AUFFI_WIND_INCLUDED

// Global wind state. WindManager.cs writes these with Shader.SetGlobal* so every
// wind-aware material reacts to the same direction and strength.
float4 _AuffiWindDirection;
float _AuffiWindStrength;
float _AuffiWindRange;
float _AuffiWindBend;
float _AuffiWindFrequency;
float _AuffiWindGustStrength;
float _AuffiWindGustFrequency;

float3 AuffiWindOffsetWS(float response, float3 originWS)
{
    float2 directionXZ = _AuffiWindDirection.xz;
    float directionLength = length(directionXZ);
    float2 windDirection = directionLength > 0.0001 ? directionXZ / directionLength : float2(1.0, 0.0);

    // Offset the phase by the instance position so nearby plants do not sway in lockstep.
    float phase = dot(GetAbsolutePositionWS(originWS).xz, float2(0.1731, 0.3179));
    float time = _Time.y * _AuffiWindFrequency;
    float sway = sin(time + phase) * 0.65 + sin(time * 2.27 + phase * 1.7) * 0.35;

    float gust = 1.0 - _AuffiWindGustStrength *
        (0.5 + 0.5 * sin(_Time.y * _AuffiWindGustFrequency + phase * 0.37));

    float amount = _AuffiWindStrength * _AuffiWindBend * response * gust * sway;

    // The configured wind range adds a sideways component so plants visibly
    // sweep left/right across the wind direction as well as along it.
    float rangeFactor = sin(radians(_AuffiWindRange * 0.5));
    float lateralSway = sin(time * 0.73 + phase * 1.3);
    float lateralAmount = amount * lateralSway * rangeFactor;
    float2 sideDirection = float2(-windDirection.y, windDirection.x);

    float3 offset = float3(windDirection.x, 0.0, windDirection.y) * amount;
    offset += float3(sideDirection.x, 0.0, sideDirection.y) * lateralAmount;
    return offset;
}

// Height runs from 0 at the plant's base to 1 at its top.
float AuffiGetWindResponse(float3 positionOS, float hasPlantOrigin)
{
    // Rigid meshes sample wind at their pivot so every vertex gets the same offset.
    float3 samplePositionOS = positionOS * (1.0 - _WindRigid);
    float height;
    if (hasPlantOrigin > 0.5)
    {
        float4 heightProjection = AUFFI_WIND_RENDERER_PROP(_WindHeightOS);
        height = dot(heightProjection, float4(samplePositionOS, 1.0));
    }
    else
    {
        // A standalone mesh uses its own renderer bounds.
        float y = GetAbsolutePositionWS(TransformObjectToWorld(samplePositionOS)).y;
        float bottom = unity_RendererBounds_Min.y;
        float top = unity_RendererBounds_Max.y;
        height = (y - bottom) / max(top - bottom, 0.00001);
    }

    float bend = smoothstep(0.0, 1.0, (saturate(height) - _WindStart) / max(_WindEnd - _WindStart, 0.00001));
    return bend * _WindAmount;
}

void AuffiApplyWindOS(inout float3 positionOS)
{
    float4 plantOrigin = AUFFI_WIND_RENDERER_PROP(_WindOriginOS);
    float3 originWS = TransformObjectToWorld(plantOrigin.xyz);
    float response = AUFFI_WIND_RENDERER_PROP(_WindAttachmentStrength);
    if (response < 0.0)
        response = AuffiGetWindResponse(positionOS, plantOrigin.w);

    float3 offsetWS = AuffiWindOffsetWS(response, originWS);
    positionOS += TransformWorldToObjectDir(offsetWS, false);
}

#endif
