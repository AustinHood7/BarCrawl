Shader "BarCrawl/PaintedCloth"
{
    Properties
    {
        [MainTexture] _BaseMap("Paint", 2D) = "white" {}
        [MainColor] _BaseColor("White", Color) = (1,1,1,1)
        _ShirtStyle("Fabric",Float)=0
        _Regions("Hair, shirt, trousers, eyes", 2D) = "black" {}
        _HairTint("Hair",Color)=(0,0,0,0)
        _ShirtTint("Top",Color)=(0,0,0,0)
        _PantsTint("Pants",Color)=(0,0,0,0)
        _SkinBalance("Skin balance",Vector)=(1,1,1,0)
        _EyeTint("Eyes",Color)=(0,0,0,0)
        _Smoothness("Rough paint",Range(0,1))=0.13
        _Metallic("Metal",Range(0,1))=0
        _Cull("Cull",Float)=2
        _Cutoff("Cutoff",Range(0,1))=0.5
        [Toggle(_TRIM)] _Trim("Faceted trim",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma shader_feature_local_fragment _TRIM
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            TEXTURE2D(_Regions); SAMPLER(sampler_Regions);
            half _ShirtStyle;
            half4 _SkinBalance;
            half4 _HairTint, _ShirtTint, _PantsTint, _EyeTint;
            void PaintedSurface(float2 uv, out SurfaceData s)
            {
                // Blender offsets exposed skin two UV tiles on transferred garments.
                bool exposed = uv.x > 1.5;
                if (exposed) uv.x -= 2;
                InitializeStandardLitSurfaceData(uv,s);
                #if defined(_TRIM)
                    // UV.x selects pigment, UV.y varies between hand-cut facets.
                    s.albedo = (uv.x < 0 ? _HairTint.rgb : s.albedo) * uv.y;
                #else
                    if (uv.x < -0.05)
                    {
                        s.albedo = _HairTint.rgb * uv.y;
                        return;
                    }
                    if (exposed)
                    {
                        s.albedo *= _SkinBalance.rgb;
                        return;
                    }
                    half4 mask = SAMPLE_TEXTURE2D(_Regions,sampler_Regions,uv);
                    half2 printMasks = mask.rb;
                    mask.rb *= 1-mask.g;
                    half4 weights = mask * half4(_HairTint.a,_ShirtTint.a,_PantsTint.a,_EyeTint.a);
                    half3 palette = weights.r * _HairTint.rgb + weights.g * _ShirtTint.rgb + weights.b * _PantsTint.rgb;
                    half luma = dot(s.albedo,half3(0.27,0.60,0.13));
                    half shade = min(1.7h,0.07h + 2.7h*pow(max(0.0001h,luma),0.68h));
                    // Retain painted highlights, wear and the cream stripes on jerseys.
                    half cloth = 1 - smoothstep(0.26h,0.52h,luma);
                    half3 painted = s.albedo * saturate(1-weights.r-weights.g-weights.b) + shade * palette;
                    s.albedo = lerp(s.albedo,painted,lerp(0.37h+0.56h*cloth,0.95h,weights.r));
                    half stripe = mask.g * printMasks.y * step(0.5h,_ShirtStyle) * (1-step(1.5h,_ShirtStyle));
                    half plaid = mask.g * printMasks.x * step(1.5h,_ShirtStyle);
                    s.albedo = lerp(s.albedo,half3(0.83h,0.65h,0.43h)*shade,0.79h*stripe);
                    s.albedo *= 1-plaid;
                    // Restrict eye colour to the dark iris. Preserve the whites and the pupil.
                    half iris = smoothstep(0.002h,0.027h,luma) * (1-smoothstep(0.049h,0.19h,luma));
                    s.albedo = lerp(s.albedo,_EyeTint.rgb * (0.29h+luma*2),weights.a*iris);
                #endif
            }
            #define InitializeStandardLitSurfaceData PaintedSurface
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

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
}
