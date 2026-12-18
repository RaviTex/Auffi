Shader "Auffi/Orchard Grass"
{
    Properties
    {
        [MainTexture] _BaseMap("Grass silhouette", 2D) = "white" {}
        _RootColor("Roots", Color) = (0.18, 0.39, 0.08, 1)
        _TipColor("Tips", Color) = (0.65, 0.90, 0.24, 1)
        _Cutoff("Cutoff", Range(0, 1)) = 0.42
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        ZWrite On
        Pass
        {
            Name "Grass"
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_GrassPressure);
            SAMPLER(sampler_GrassPressure);
            float4 _GrassPlayer; // World feet position and radius
            float4 _GrassMap;    // Lower XZ corner, inverse span, enabled
            float4 _AuffiWindDirection;
            float _AuffiWindStrength, _AuffiWindFrequency;

            CBUFFER_START(UnityPerMaterial)
                half4 _RootColor, _TipColor;
                half _Cutoff;
            CBUFFER_END

            struct Attributes
            {
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 color : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 root = TransformObjectToWorld(float3(0,0,0));
                float width = length(UNITY_MATRIX_M._m00_m10_m20);
                float height = length(UNITY_MATRIX_M._m01_m11_m21);
                float3 right = UNITY_MATRIX_V[0].xyz;
                float seed = frac(dot(root.xz, float2(13.71, 7.13)));
                float t = input.uv.y;
                float3 pos = root + right * ((input.uv.x - 0.5) * width);
                pos.y -= 0.065;

                float3 delta = root - _GrassPlayer.xyz;
                float dist = length(delta.xz);
                float push = saturate((_GrassPlayer.w - dist) * 2.0) * saturate(1.5 - abs(delta.y) * 2);
                float2 mapUV = (root.xz - _GrassMap.xy) * _GrassMap.z;
                float leaves = 0;
                if (_GrassMap.w > 0 && all(mapUV > 0) && all(mapUV < 1))
                    leaves = SAMPLE_TEXTURE2D_LOD(_GrassPressure, sampler_GrassPressure, mapUV, 0).r;

                float wave = sin(dot(root.xz, float2(0.83,0.46)) + _Time.y * _AuffiWindFrequency + seed);
                float2 lean = _AuffiWindDirection.xz * (wave * _AuffiWindStrength * 0.12);
                lean += delta.xz / max(dist, 0.04) * push * 0.85;
                lean += float2(0.57, 0.28) * leaves * (1 - push);
                pos.xz += lean * height * t * t;
                pos.y += height * t * (1 - 0.68 * max(push, leaves));

                Varyings o;
                o.positionCS = TransformWorldToHClip(pos);
                o.uv = float2(seed < 0.5 ? input.uv.x : 1 - input.uv.x, t);
                o.color = lerp(_RootColor.rgb, _TipColor.rgb, t) * (0.70 + seed * 0.39);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a - _Cutoff);
                return half4(MixFog(input.color, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
