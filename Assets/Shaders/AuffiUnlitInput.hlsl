#ifndef AUFFI_UNLIT_INPUT_INCLUDED
#define AUFFI_UNLIT_INPUT_INCLUDED

#define UNITY_INSTANCED_RENDERER_BOUNDS
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    float4 _BaseMap_TexelSize;
    half4 _BaseColor;
    half _Cutoff;
    half _Surface;
    float _WindStart;
    float _WindEnd;
    float _WindAmount;
    float _WindRigid;
    float4 _WindHeightOS;
    float4 _WindOriginOS;
    float _WindAttachmentStrength;
    UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

#ifdef UNITY_INSTANCING_ENABLED
UNITY_INSTANCING_BUFFER_START(AuffiWindPerRenderer)
    UNITY_DEFINE_INSTANCED_PROP(float4, _WindHeightOS)
    UNITY_DEFINE_INSTANCED_PROP(float4, _WindOriginOS)
    UNITY_DEFINE_INSTANCED_PROP(float, _WindAttachmentStrength)
UNITY_INSTANCING_BUFFER_END(AuffiWindPerRenderer)
#define AUFFI_WIND_RENDERER_PROP(name) UNITY_ACCESS_INSTANCED_PROP(AuffiWindPerRenderer, name)
#else
#define AUFFI_WIND_RENDERER_PROP(name) name
#endif

#ifdef UNITY_DOTS_INSTANCING_ENABLED
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
    UNITY_DOTS_INSTANCED_PROP(float , _Cutoff)
    UNITY_DOTS_INSTANCED_PROP(float , _Surface)
    UNITY_DOTS_INSTANCED_PROP(float , _WindStart)
    UNITY_DOTS_INSTANCED_PROP(float , _WindEnd)
    UNITY_DOTS_INSTANCED_PROP(float , _WindAmount)
    UNITY_DOTS_INSTANCED_PROP(float , _WindRigid)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

static float4 unity_DOTS_Sampled_BaseColor;
static float  unity_DOTS_Sampled_Cutoff;
static float  unity_DOTS_Sampled_Surface;
static float  unity_DOTS_Sampled_WindStart;
static float  unity_DOTS_Sampled_WindEnd;
static float  unity_DOTS_Sampled_WindAmount;
static float  unity_DOTS_Sampled_WindRigid;

void SetupDOTSUnlitMaterialPropertyCaches()
{
    unity_DOTS_Sampled_BaseColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
    unity_DOTS_Sampled_Cutoff    = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Cutoff);
    unity_DOTS_Sampled_Surface   = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Surface);
    unity_DOTS_Sampled_WindStart = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _WindStart);
    unity_DOTS_Sampled_WindEnd   = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _WindEnd);
    unity_DOTS_Sampled_WindAmount = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _WindAmount);
    unity_DOTS_Sampled_WindRigid = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _WindRigid);
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSUnlitMaterialPropertyCaches()

#define _BaseColor  unity_DOTS_Sampled_BaseColor
#define _Cutoff     unity_DOTS_Sampled_Cutoff
#define _Surface    unity_DOTS_Sampled_Surface
#define _WindStart  unity_DOTS_Sampled_WindStart
#define _WindEnd    unity_DOTS_Sampled_WindEnd
#define _WindAmount unity_DOTS_Sampled_WindAmount
#define _WindRigid  unity_DOTS_Sampled_WindRigid

#endif

#endif
