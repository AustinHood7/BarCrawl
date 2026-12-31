// The glow a bar throws into the haze over its roof (World/CityLeads.cs): one additive quad that always faces you.
// Buildings in front hide it, so what you see is a tint over the rooftops. Fog thins it but doesn't swallow it.
// Dies with the block's electricity (Power.hlsl).
Shader "BarCrawl/Halo"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.3, 0.2, 1)
        _Intensity ("Intensity", Float) = 0.5
        _Size ("Half width, half height", Vector) = (11, 9, 0, 0)
        _FadeFar ("Fade out distance", Float) = 170
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Pass
        {
            Name "Halo"
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Power.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Size;
                float _Intensity;
                float _FadeFar;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 at : TEXCOORD0; float power : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 mid = TransformObjectToWorld(float3(0, 0, 0));
                float3 to = GetCameraPositionWS() - mid;
                float dist = length(to);
                float3 right = normalize(cross(float3(0, 1, 0), to));
                o.at = v.positionOS.xy * 2;
                float3 ws = mid + right * (o.at.x * _Size.x) + float3(0, 1, 0) * (o.at.y * _Size.y);
                o.positionCS = TransformWorldToHClip(ws);
                o.power = CityPower(mid) * (1 - smoothstep(_FadeFar * 0.75, _FadeFar, dist)) * smoothstep(6, 16, dist);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float r = saturate(1 - length(i.at));
                return half4(_Color.rgb * (_Intensity * i.power * r * r * (3 - 2 * r)), 1);
            }
            ENDHLSL
        }
    }
}
