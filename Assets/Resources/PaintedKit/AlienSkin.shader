Shader "BarCrawl/AlienSkin"
{
    // What the aliens are made of: URP Lit with the sculpt's own normal and roughness maps, so the skin is wet and
    // catches every street lamp while the rags of the skin suit stay matte. Nothing else in town shines like this.
    Properties
    {
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("White", Color) = (1,1,1,1)
        [Normal] _BumpMap("Sculpted detail", 2D) = "bump" {}
        _BumpScale("Detail strength", Range(0,2)) = 1
        _RoughMap("Roughness (white = matte cloth)", 2D) = "gray" {}
        _Wet("How wet the skin is", Range(0,1.5)) = 1
        _Sheen("Cold light of its own on the skin", Color) = (0.02,0.05,0.05,0)
        _Smoothness("Unused", Range(0,1)) = 0.5
        _Metallic("Metal", Range(0,1)) = 0
        _Cutoff("Cutoff", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            TEXTURE2D(_RoughMap);
            half _Wet;
            half4 _Sheen;
            void AlienSurface(float2 uv, out SurfaceData s)
            {
                InitializeStandardLitSurfaceData(uv, s);
                half rough = SAMPLE_TEXTURE2D(_RoughMap, sampler_BaseMap, uv).r;
                // Skin bakes out near 0.3, cloth near 0.7: push them apart.
                half wet = 1 - smoothstep(0.34h, 0.58h, rough);
                s.smoothness = saturate(lerp(0.10h, 0.50h + 0.38h * (1 - rough), wet) * lerp(1, _Wet, wet));
                s.metallic = 0;
                s.emission = _Sheen.rgb * wet;
                s.occlusion = 1;
            }
            #define InitializeStandardLitSurfaceData AlienSurface
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
}
