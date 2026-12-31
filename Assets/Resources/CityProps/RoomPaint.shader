// Shop and bar interiors behind the street windows (CityGenerator.Rooms.cs): the painted look, but lit by the room's own lamp
// instead of scene lights. A street has dozens of shops; this gives each its light for free, and none leaks through the walls.
// _LampA to _LampB is a line of light under the ceiling. _Glow = 1 for lamps, screens and signs.
Shader "BarCrawl/RoomPaint"
{
    Properties
    {
        _PatchTex("Brushwork", 2D) = "gray" {}
        _LampA("Lamp from (world), w = strength", Vector) = (0,2.7,0,1)
        _LampB("Lamp to (world), w = reach", Vector) = (0,2.7,0,2.6)
        _Lamp("Lamp colour", Color) = (1,.75,.45,1)
        _Fill("Fill", Color) = (.05,.045,.05,1)
        _Accent("Neon by the window (rgb), a = strength", Color) = (0,0,0,0)
        _Front("Middle of the window (world)", Vector) = (0,1.5,0,0)
        _Glow("Glow", Float) = 0
        _FloorY("Floor height", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Power.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _LampA, _LampB, _Front;
            half4 _Lamp, _Fill, _Accent;
            half _Glow; float _FloorY;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_PatchTex); SAMPLER(sampler_PatchTex);
            struct A { float4 p : POSITION; float3 n : NORMAL; half4 c : COLOR; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; half fog : TEXCOORD2; half4 c : COLOR; };
            V vert(A i)
            {
                V o; o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n);
                o.fog = ComputeFogFactor(o.cs.z); o.c = i.c; return o;
            }
            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.n), a = abs(n);
                float2 p = a.y > a.x && a.y > a.z ? i.ws.xz : a.x > a.z ? i.ws.zy : i.ws.xy;
                half3 broad = SAMPLE_TEXTURE2D(_PatchTex, sampler_PatchTex, p * 0.4).rgb, close = SAMPLE_TEXTURE2D(_PatchTex, sampler_PatchTex, p.yx * 1.68 + 0.37).rgb;
                half tone = (broad.r - 0.5) * 1.15 + (close.r - 0.5) * 0.55;
                half3 paint = SRGBToLinear(i.c.rgb) * max(0.2, 1 + tone * 0.45);
                half chip = smoothstep(0, 0.05, i.c.a * i.c.a * 0.4 - (close.b * 0.6 + broad.b * 0.4));
                paint = lerp(paint, half3(0.72, 0.44, 0.19) * (0.65 + 0.7 * close.r), chip);

                // Nearest point on the line of light.
                float3 ab = _LampB.xyz - _LampA.xyz;
                float3 l = _LampA.xyz + ab * saturate(dot(i.ws - _LampA.xyz, ab) / max(dot(ab, ab), 1e-4)) - i.ws;
                float d2 = dot(l, l);
                half wrap = saturate((dot(n, l) / sqrt(max(d2, 1e-4)) + 0.35) / 1.35);
                half fall = 1 / (1 + d2 / (_LampB.w * _LampB.w));
                half3 light = _Lamp.rgb * _LampA.w * wrap * fall;
                // Bounce: warm from the floor, less in the low corners.
                half up = saturate((i.ws.y - _FloorY) / 2.6);
                light += _Fill.rgb * (0.75 + 0.45 * up) + _Lamp.rgb * _LampA.w * 0.13 * (0.7 - 0.3 * n.y);
                float3 f = _Front.xyz - i.ws;
                light += _Accent.rgb * _Accent.a * saturate(dot(n, normalize(f)) * 0.7 + 0.3) / (1 + dot(f, f) * 0.35);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    light *= SampleAmbientOcclusion(GetNormalizedScreenSpaceUV(i.cs));
                #endif
                half power = CityPower(i.ws);
                light = light * power + (1 - power) * half3(0.028, 0.036, 0.055) * (1 - 0.97 * _Dark);      // what the moon sends through the windows
                half3 col = lerp(paint * light, paint * (0.25 + 1.5 * saturate(_LampA.w)) * power, _Glow * step(0.01, power));
                return half4(MixFog(col, i.fog), 1);
            }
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
            float4 vert(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            struct V { float4 p : SV_POSITION; float3 n : TEXCOORD0; };
            V vert(A i) { V o; o.p = TransformObjectToHClip(i.p.xyz); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
