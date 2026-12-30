// Fake volumetric light: a soft additive cone under a street lamp (CityLook adds one per lamp).
// Brightest at the lamp, fading toward the ground and at the cone's silhouette; soft where it meets
// geometry (depth fade) and faded out near the camera and past _FadeFar, so it costs nothing far away
// and never pops when the lamp's real light is culled (CityLightCuller works at ~70 m).
// UV.y runs 0 at the lamp to 1 at the ground. World-space only, so static batching is fine.
// Lives in Resources so it is always included in builds.
Shader "BarCrawl/LightCone"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.65, 0.35, 1)
        _Intensity ("Intensity", Float) = 0.3
        _FadeFar ("Fade out distance", Float) = 65
        _SoftDepth ("Soft edge depth (m)", Float) = 1.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "LightCone"
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Power.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _FadeFar;
                float _SoftDepth;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                float fog : TEXCOORD4;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 toCam = GetCameraPositionWS() - i.positionWS;
                float dist = length(toCam);
                float3 V = toCam / max(dist, 1e-4);
                float facing = abs(dot(normalize(i.normalWS), V));
                float edge = pow(facing, 1.6);                                   // silhouettes fade: reads as a volume
                float down = saturate(i.uv.y);
                float along = pow(1.0 - down, 1.4) * smoothstep(0.0, 0.06, down);  // bright at the lamp, gone at the ground

                float2 suv = i.screenPos.xy / i.screenPos.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float eye = i.screenPos.w;
                float soft = saturate((sceneEye - eye) / _SoftDepth);

                float fade = (1.0 - smoothstep(_FadeFar * 0.7, _FadeFar, dist)) * smoothstep(0.8, 3.0, dist);
                float3 col = _Color.rgb * (CityPower(i.positionWS) * _Intensity * edge * along * soft * fade);
                col = MixFogColor(col, half3(0, 0, 0), i.fog);                  // additive: fog fades it to nothing
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
