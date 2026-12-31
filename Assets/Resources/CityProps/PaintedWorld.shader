// The hand-painted look of the cast, for everything around them: angular brush patches, ochre where edges are worn,
// grime near the ground. PaintedLook.cs makes the materials. Models from ArtSource/PaintedWorld carry their colour in
// the vertices and how worn an edge is in the alpha (_VERTEX_PAINT); older meshes only get the brushwork.
Shader "BarCrawl/PaintedWorld"
{
    Properties
    {
        [MainTexture] _BaseMap("Base", 2D) = "white" {}
        [MainColor] _BaseColor("Colour", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Relief", Float) = 1
        _Smoothness("Smoothness", Range(0,1)) = 0.2
        _Metallic("Metallic", Range(0,1)) = 0
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,1)
        _PatchTex("Brushwork (R tone, G fine, B chips)", 2D) = "gray" {}
        _PatchScale("Patches per metre", Float) = 0.8
        _Patch("Brush strength", Range(0,1)) = 0.5
        _Wear("Edge wear", Range(0,1)) = 0.8
        _WearColor("Worn colour", Color) = (0.72,0.44,0.19,1)
        _Grime("Grime near the ground", Range(0,1)) = 0
        _MapGain("Map gain", Float) = 1
        [NoScaleOffset] _GlossMap("Road: smoothness in alpha", 2D) = "white" {}
        _Road("Road surface", Float) = 0
        _Local("Paint sticks to the object (moving things)", Float) = 0
        _Battery("Glows without the town's electricity", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Power.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _EmissionColor, _WearColor;
            half _BumpScale, _Smoothness, _Metallic, _Patch, _Wear, _Grime, _MapGain;
            float _PatchScale, _Local, _Road, _Battery;
        CBUFFER_END
        // Tonight's weather (WeatherSystem). All zero without one.
        float4 _Weather;        // x wet 0..1, y snow lying 0..1, z rain falling 0..1, w clock
        float4 _SkyArea;        // xy centre, z size, w valid
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            // Materials are made at runtime, so no shader_feature: a build would strip it.
            #pragma multi_compile_local _ _VERTEX_PAINT
            #pragma multi_compile_local_fragment _ _EMISSION
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_PatchTex); SAMPLER(sampler_PatchTex);
            TEXTURE2D(_GlossMap); TEXTURE2D(_SkyHeight); SAMPLER(sampler_linear_repeat);

            // Is this spot open to the sky? Known around the camera; further out everything is.
            half Open(float3 p)
            {
                if (_SkyArea.w < 0.5) return 1;
                float2 d = abs(p.xz - _SkyArea.xy);
                if (max(d.x, d.y) > _SkyArea.z * 0.48) return 1;
                return smoothstep(-1.1, -0.35, p.y - SAMPLE_TEXTURE2D_LOD(_SkyHeight, sampler_linear_repeat, p.xz / _SkyArea.z, 0).r);
            }

            // Drops landing in standing water: rings from a random spot of every cell, over and over.
            float2 Ripple(float2 p, float t)
            {
                float2 c = floor(p), f = frac(p) - 0.5, sum = 0;
                float h = frac(sin(dot(c, float2(127.1, 311.7))) * 43758.5), k = frac(t * 1.3 + h);
                float2 o = f - (frac(float2(h * 17.3, h * 91.7)) - 0.5) * 0.5;
                float r = length(o), ring = (r - k * 0.45) * 26;
                return abs(ring) < 3.14 ? o / max(r, 1e-3) * sin(ring) * (1 - k) : sum;
            }

            struct Attributes
            {
                float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 paintPos : TEXCOORD3;
                float3 paintNormal : TEXCOORD4;
                half4 color : COLOR;
                half fog : TEXCOORD5;
                #if defined(_NORMALMAP)
                    float4 tangentWS : TEXCOORD6;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.paintPos = _Local > 0.5 ? i.positionOS.xyz : o.positionWS;
                o.paintNormal = _Local > 0.5 ? i.normalOS : o.normalWS;
                #if defined(_NORMALMAP)
                    o.tangentWS = float4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w * GetOddNegativeScale());
                #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 n = normalize(i.normalWS), a = abs(i.paintNormal);
                // Flat projection along the strongest axis. The patches are angular, so its seams read as another stroke.
                float2 p = a.y > a.x && a.y > a.z ? i.paintPos.xz : a.x > a.z ? i.paintPos.zy : i.paintPos.xy;
                half3 broad = SAMPLE_TEXTURE2D(_PatchTex, sampler_PatchTex, p * _PatchScale * 0.5).rgb;
                half3 close = SAMPLE_TEXTURE2D(_PatchTex, sampler_PatchTex, p.yx * _PatchScale * 2.1 + 0.37).rgb;

                half3 albedo = _BaseColor.rgb;
                half worn = 0;
                #if defined(_VERTEX_PAINT)
                    albedo *= SRGBToLinear(i.color.rgb);
                    worn = i.color.a;
                #endif
                albedo *= SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _MapGain;

                // Tone, with the light strokes a touch warm and the dark ones a touch cool.
                half tone = (broad.r - 0.5) * 1.15 + (close.r - 0.5) * 0.55 + (close.g - 0.5) * 0.25;
                albedo *= max(0.2, 1 + tone * _Patch);
                albedo *= lerp(half3(1,1,1), tone > 0 ? half3(1.07,1.0,0.90) : half3(0.93,0.98,1.09), saturate(abs(tone) * 1.6) * _Patch);

                half smooth = _Smoothness * (0.8 + 0.4 * close.g);
                #if defined(_VERTEX_PAINT)
                    half chips = close.b * 0.6 + broad.b * 0.4;
                    // A worn edge is first a lighter, warmer stroke of the paint under it; bare ochre only shows in the
                    // deepest chips. Flat ochre on every edge made a sandwich look as rusty as a car.
                    half edge = worn * worn * (0.10 + 0.30 * _Wear) - chips, on = step(0.004, _Wear);
                    half chip = smoothstep(0.0, 0.05, edge);
                    half3 rub = albedo * 1.4 + half3(0.05, 0.04, 0.02);
                    albedo = lerp(albedo, rub, 0.28 * worn * worn * on);
                    albedo = lerp(albedo, lerp(rub, _WearColor.rgb * (0.65 + 0.7 * close.r), 0.2 + 0.7 * smoothstep(0.02, 0.14, edge)), chip * on);
                    smooth *= 1 - 0.6 * chip;
                #endif
                if (_Grime > 0)
                {
                    half low = saturate(1 - i.positionWS.y / 1.5);
                    albedo *= 1 - _Grime * smoothstep(0.35, 0.75, low * 0.8 + broad.b * 0.45) * 0.6;
                }

                half puddle = 0;
                if (_Road > 0.5)
                {
                    smooth = SAMPLE_TEXTURE2D(_GlossMap, sampler_BaseMap, i.uv).a;
                    puddle = smoothstep(0.72, 0.95, smooth);
                }

                #if defined(_NORMALMAP)
                    half3 t = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    float3 b = cross(n, i.tangentWS.xyz) * i.tangentWS.w;
                    n = normalize(mul(t, float3x3(i.tangentWS.xyz, b, n)));
                #endif

                // Weather, only where the sky reaches.
                if (_Local < 0.5 && _Weather.x + _Weather.y > 0.001)
                {
                    half up = saturate(n.y), open = up > 0.3 ? Open(i.positionWS) : 0.6, wet = _Weather.x * open;
                    puddle = max(puddle, up * wet * smoothstep(0.62 - 0.22 * _Weather.x, 0.75, broad.r * 0.6 + close.g * 0.4) * (_Road > 0.5 ? 1 : 0.7));
                    albedo *= 1 - wet * (0.18 + 0.22 * up);
                    smooth = lerp(smooth, max(smooth, 0.55 + 0.35 * puddle), wet * (0.35 + 0.65 * up));
                    float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                    if (_Weather.z > 0.01 && up > 0.9 && dist < 16)
                    {
                        float2 r = Ripple(i.positionWS.xz * 2.7, _Weather.w) + Ripple(i.positionWS.xz * 3.9 + 7.3, _Weather.w * 1.13);
                        n = normalize(n + float3(r.x, 0, r.y) * 0.13 * _Weather.z * open * saturate(puddle + 0.25) * saturate(1.6 - dist / 10));
                    }
                    half lying = smoothstep(0.35, 0.6, _Weather.y * open * (0.55 + 0.6 * smoothstep(0.55, 0.95, up)) * step(0.5, up) + (broad.r - 0.5) * 0.35 - (_Road > 0.5 ? 0.16 : 0));
                    albedo = lerp(albedo, half3(0.62, 0.68, 0.80) * (0.92 + 0.16 * close.r), lying);
                    smooth = lerp(smooth, 0.28, lying);
                }

                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.positionCS = i.positionCS;
                d.normalWS = n;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = i.fog;
                d.bakedGI = SampleSH(n);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1,1,1,1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = saturate(albedo);
                s.metallic = _Metallic;
                s.smoothness = saturate(smooth);
                s.occlusion = 1;
                s.alpha = 1;
                #if defined(_EMISSION)
                    s.emission = _EmissionColor.rgb * (1 + tone * _Patch * 0.6);
                    #if defined(_VERTEX_PAINT)
                        s.emission *= SRGBToLinear(i.color.rgb);
                    #endif
                    s.emission *= _Battery > 1.5 ? 1 : _Battery > 0.5 ? 1 - _Dark : CityPower(i.positionWS);   // cars run on their own battery
                #endif
                half4 c = UniversalFragmentPBR(d, s);
                c.rgb = MixFog(c.rgb, i.fog);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            struct A { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 w = TransformObjectToWorld(i.p.xyz), n = TransformObjectToWorldNormal(i.n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 l = normalize(_LightPosition - w);
                #else
                    float3 l = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(w, n, l)));
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 p : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return TransformObjectToHClip(i.p.xyz); }
            half4 frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p : SV_POSITION; float3 n : TEXCOORD0; };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i);
                o.p = TransformObjectToHClip(i.p.xyz); o.n = TransformObjectToWorldNormal(i.n);
                return o;
            }
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
