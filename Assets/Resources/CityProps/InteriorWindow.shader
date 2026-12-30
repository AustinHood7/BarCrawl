// Rooms behind the upper windows. The view ray goes through the pane into a real box room, 4.4 x 2.95 x 4.4 m, whose floor is the
// building's own floor, so the perspective is right from any distance. The room itself is a picture rendered in Blender from in
// front of the window (ArtSource/PaintedWorld/flats.py): where the ray meets a wall, that point is looked up in the picture.
// Two more layers slide against it: furniture and people in the middle of the room, then the sill, the blinds or the curtains.
//
// Per window (CityGenerator.FlushGlass): colour r = seed, g = mode (0 dark, .5 lit, 1 TV), b = office, a = 0 on the ground floor.
//   uv1 = metres in the window's frame (x along the wall, y above the floor, z out of the wall), uv2 = the wall's outward direction,
//   uv3 = the pane: half width, bottom, top.
// Lives in Resources so it is always in builds (CityGenerator loads it by name).
Shader "BarCrawl/InteriorWindow"
{
    Properties
    {
        [NoScaleOffset] _Rooms ("Rooms", 2DArray) = "" {}
        [NoScaleOffset] _Mids ("Middle of the room", 2DArray) = "" {}
        [NoScaleOffset] _Sill ("On the sill", 2D) = "black" {}
        _LitColor ("Lit room tint", Color) = (1, 0.78, 0.5, 1)
        _TVColor ("TV colour", Color) = (0.35, 0.55, 1.3, 1)
        _Intensity ("Intensity", Float) = 1.25
        _Reflection ("Glass reflection", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Power.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _LitColor, _TVColor;
            float _Intensity, _Reflection;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            TEXTURE2D_ARRAY(_Rooms); SAMPLER(sampler_Rooms);
            TEXTURE2D_ARRAY(_Mids); SAMPLER(sampler_Mids);
            TEXTURE2D(_Sill); SAMPLER(sampler_Sill);

            static const float3 Size = float3(4.4, 2.95, 4.4);
            static const float MidZ = -2.1;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float3 at : TEXCOORD1; float3 face : TEXCOORD2; float3 pane : TEXCOORD3; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 at : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fog : TEXCOORD3;
                nointerpolation float4 data : TEXCOORD4;   // per window: never interpolate, the hash amplifies tiny differences
                nointerpolation float3 face : TEXCOORD5;
                nointerpolation float3 pane : TEXCOORD6;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.at = i.at; o.face = i.face; o.pane = i.pane; o.data = i.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // sin-free hash (Dave Hoskins' hash11): the same on every GPU.
            float H(float n) { n = frac(n * 0.1031); n *= n + 33.33; n *= n + n; return frac(n); }

            // Where the picture shows a point of the room. It was taken from one room depth in front of the window.
            float2 Seen(float3 p) { float s = Size.z / (Size.z - p.z); return float2(p.x * s / Size.x + 0.5, (p.y - Size.y * 0.5) * s / Size.y + 0.5); }

            half4 frag(Varyings i) : SV_Target
            {
                float seed = floor(i.data.r * 255 + 0.5);
                half power = CityPower(i.positionWS);
                int mode = power < 0.01 ? 0 : (int)round(i.data.g * 2);
                bool office = i.data.b > 0.5, ground = i.data.a < 0.5;
                float h1 = H(seed + 1.7), h2 = H(seed * 3.1 + 11), h3 = H(seed * 7.7 + 23), h4 = H(seed * 13.3 + 37), h5 = H(seed * 19.9 + 41), h6 = H(seed * 29.1 + 59);

                // The window's own frame: x to the viewer's right, y up, z out of the wall.
                float3 F = normalize(i.face), R = float3(-F.z, 0, F.x);
                float3 ray = i.positionWS - GetCameraPositionWS();
                float dist = length(ray);
                float3 r = float3(dot(ray, R), ray.y, dot(ray, F)) / dist;
                r.z = min(r.z, -0.04);
                r.xy = abs(r.xy) < 1e-4 ? 1e-4 : r.xy;
                float3 p = float3(-i.at.x, i.at.y, i.at.z);

                // The window sits somewhere along the room's front wall. Some rooms are mirrored.
                float room = max(0, Size.x * 0.5 - i.pane.x - 0.25);
                float3 q = float3(p.x + (h1 * 2 - 1) * min(room, 0.9), clamp(p.y, 0.02, Size.y - 0.02), p.z);
                float flip = h2 < 0.5 ? -1 : 1;

                float tx = ((r.x > 0 ? 0.5 : -0.5) * Size.x - q.x) / r.x;
                float ty = ((r.y > 0 ? Size.y : 0) - q.y) / r.y;
                float tz = (-Size.z - q.z) / r.z;
                float t = max(0, min(tx, min(ty, tz)));
                float3 hit = q + r * t;
                hit.x *= flip;

                float slice = office ? 12 + floor(h3 * 3.999) : floor(h3 * 11.999);
                if (mode == 2) slice = h3 < 0.5 ? 0 : 7;                       // the two rooms with a television
                float2 uv = Seen(hit);
                // One mip for the whole pane: the picture's edges and the room's corners would otherwise seam.
                float px = max(length(ddx(i.positionWS)), length(ddy(i.positionWS))) * (1 + max(0, -hit.z) / max(dist, 0.5));
                float lod = max(0, log2(px * 1024 / Size.x) - 0.3);
                half3 col = SAMPLE_TEXTURE2D_ARRAY_LOD(_Rooms, sampler_Rooms, uv, slice, lod).rgb;

                float tm = (MidZ - q.z) / r.z;
                if (tm < t)
                {
                    float3 m = q + r * tm; m.x *= flip;
                    half4 c = SAMPLE_TEXTURE2D_ARRAY_LOD(_Mids, sampler_Mids, Seen(m), slice, lod);
                    float away = mode == 0 ? 0 : 1;                          // nobody stands about in the dark
                    col = lerp(col, c.rgb, saturate((c.a - 0.5) * lerp(4, 1, saturate(lod * 0.5)) + 0.5) * away);
                }

                half grey = dot(col, half3(0.3, 0.6, 0.1));
                half3 behind;                                                 // light falling on curtains from inside
                half3 tint = _LitColor.rgb / max(0.01, max(_LitColor.r, max(_LitColor.g, _LitColor.b)));
                if (mode == 1)
                {
                    half level = 0.8 + 0.45 * h4;
                    col *= level * (office ? half3(0.86, 0.96, 1.1) : lerp(half3(1,1,1), tint, 0.35));
                    behind = (office ? half3(0.62, 0.72, 0.8) : lerp(tint, half3(1, 0.62, 0.32), h5 * 0.6)) * 0.5 * level;
                }
                else if (mode == 2)
                {
                    half flick = 0.62 + 0.38 * sin(_Time.y * (5 + h1 * 6) + seed) * sin(_Time.y * (1.7 + h2) + seed * 2.3);
                    col = lerp(col, grey.xxx, 0.7) * _TVColor.rgb * flick * 0.8;
                    behind = _TVColor.rgb * flick * 0.13;
                }
                else
                {
                    col = lerp(col, grey.xxx, 0.6) * half3(0.032, 0.043, 0.072);   // street light finding its way in
                    behind = half3(0.012, 0.015, 0.024);
                }

                // On the sill, 12 cm behind the glass.
                float2 w = float2(i.pane.x * 2, i.pane.z - i.pane.y);
                float3 s = p + r * ((-0.12 - p.z) / r.z);
                float2 on = float2(s.x / 1.2 + 0.5, (s.y - i.pane.y) / 0.6);
                if (!office && h5 < 0.55 && all(on > 0.01) && all(on < 0.99))
                {
                    float cell = floor(H(seed * 5.3 + 7) * 7.999);
                    half4 c = SAMPLE_TEXTURE2D_LOD(_Sill, sampler_Sill, float2((fmod(cell, 4) + on.x) / 4, (on.y + (cell < 4 ? 1 : 0)) / 2), max(0, log2(px * 512 / 1.2)));
                    c.rgb *= mode == 1 ? 1 : mode == 2 ? half3(0.12, 0.17, 0.3) : half3(0.04, 0.05, 0.08);
                    col = lerp(col, c.rgb, saturate((c.a - 0.5) * 3 + 0.5));
                }

                // Curtains, a net or a blind, 6 cm behind the glass. People at street level like their privacy.
                float3 k = p + r * ((-0.06 - p.z) / r.z);
                float u = k.x / w.x + 0.5, v = (k.y - i.pane.y) / w.y;
                float dress = h6;
                if (office)
                {
                    if (dress < 0.45)
                    {
                        float drop = 0.12 + 0.5 * h5, y = v * w.y / 0.045, slat = frac(y);
                        float seen = smoothstep(0, 0.12, slat) * smoothstep(1, 0.62, slat);
                        col = lerp(col, behind * (0.55 + 0.6 * slat), step(1 - drop, v) * lerp(1, seen, saturate(1.4 - px * 60)));
                    }
                }
                else
                {
                    bool blind = dress > (ground ? 0.72 : 0.84), curtains = dress < (ground ? 0.72 : 0.62);
                    if (blind)
                    {
                        float drop = ground ? 0.55 + 0.4 * h5 : 0.2 + 0.55 * h5;
                        half3 paper = lerp(half3(1, 0.93, 0.78), half3(0.85, 0.62, 0.42), h4);
                        half3 c = paper * behind * (0.95 + 0.25 * v);
                        c *= 1 - 0.45 * smoothstep(0.035, 0, abs(v - (1 - drop) - 0.03));   // the bar along its hem
                        col = lerp(col, c, step(1 - drop, v));
                    }
                    else if (curtains)
                    {
                        // Gathered cloth: folds that widen towards the hem, drawn back a little at the bottom.
                        half3 dye = h4 < 0.25 ? half3(0.85, 0.30, 0.20) : h4 < 0.5 ? half3(0.95, 0.80, 0.55) : h4 < 0.75 ? half3(0.35, 0.60, 0.50) : half3(0.62, 0.42, 0.66);
                        float wide = ground ? 0.30 + 0.16 * h5 : 0.13 + 0.17 * h5;
                        float tie = wide * (1 - 0.45 * smoothstep(0.75, 0.3, v) * step(0.4, h1));
                        float x = min(u, 1 - u) * w.x, edge = tie * w.x + 0.012 * sin(v * 9 + h2 * 6);
                        float fold = x / max(0.05, edge) * (4 + 3 * h3);
                        half shade = 0.55 + 0.45 * abs(sin(fold * 3.14159)) + 0.12 * sin(fold * 7.7 + v * 3);
                        half cloth = smoothstep(0.012, 0, x - edge);
                        half3 c = dye * behind * shade * (1.15 - 0.3 * (1 - v));
                        // A thin net across the rest, on the ground floor nearly always.
                        if (h5 > (ground ? 0.15 : 0.75))
                        {
                            half net = ground ? 0.62 : 0.4;
                            half gather = 0.8 + 0.2 * sin(u * w.x * 42 + sin(v * 3) * 1.5) * saturate(1.2 - px * 90);
                            col = lerp(col, behind * half3(1.05, 1, 0.92) * gather, net);
                        }
                        col = lerp(col, c, cloth);
                    }
                }
                // The wall is 15 cm thick: its reveal shades the rim of the room.
                float2 rim = min(float2(u, v), 1 - float2(u, v)) * w;
                col *= 0.72 + 0.28 * smoothstep(0, 0.10, min(rim.x, rim.y));
                half night = 1 - 0.97 * _Dark;                                // in a blackout there is no street light to find its way in
                col *= _Intensity * (mode == 0 ? night : power);

                // The pane: the night sky and the lit street in it, a little uneven like old glass.
                float3 N = normalize(i.normalWS), V = -ray / dist;
                N = normalize(N + 0.012 * float3(sin(i.positionWS.y * 3 + seed), sin(i.positionWS.x * 2.3 + i.positionWS.z * 2.7), 0));
                float3 m = reflect(-V, N);
                half fres = 0.05 + 0.95 * pow(1 - saturate(dot(V, N)), 5);
                half3 sky = lerp(unity_FogColor.rgb * 1.3 + half3(0.05, 0.045, 0.05) * night, half3(0.02, 0.025, 0.05) * night, saturate(m.y * 1.6));
                sky += half3(0.9, 0.55, 0.25) * 0.10 * (1 - _Dark) * smoothstep(0.10, 0, abs(m.y + 0.04));   // lamps and shopfronts across the street
                col = lerp(col, sky, fres * _Reflection);
                half sheen = smoothstep(0.03, 0, abs(frac((u * w.x + v * w.y * 0.7) * 0.55 + h2) - 0.5) - 0.07);
                col += sheen * half3(0.0025, 0.003, 0.005) * night;

                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Vr { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Vr vert(A i) { Vr o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 frag(Vr i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
