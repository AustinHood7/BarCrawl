// Fake rooms behind windows ("interior mapping"): each pane casts the view ray into an imaginary box room
// behind the wall and shades whatever it hits procedurally (walls, floor, ceiling, furniture, a lamp),
// so flat glass reads as a lit apartment with depth and parallax. No textures.
//
// Per-window data comes from the vertex colour (written by CityGenerator.FlushBatches):
//   r = random seed (0..1), g = mode (0 dark, 0.5 lit, 1 TV).
// UV0 spans the window's glass 0..1 (set in Blender, ArtSource/CityProps.blend). The room's horizontal axis
// is cross(normal, up) in world space, which matches +u for the kit windows.
// Lives in Resources so it is always included in builds (CityGenerator loads it by name).
Shader "BarCrawl/InteriorWindow"
{
    Properties
    {
        _LitColor ("Lit room colour", Color) = (1, 0.78, 0.5, 1)
        _TVColor ("TV colour", Color) = (0.35, 0.55, 1.3, 1)
        _Depth ("Room depth (room widths)", Float) = 1.1
        _Intensity ("Intensity", Float) = 0.9
        _Reflection ("Glass reflection", Float) = 0.1
        _WinScale ("Window size in the room (xy)", Vector) = (0.42, 0.55, 0, 0)
        _Override ("Override: x=use, y=seed, z=mode", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _LitColor;
            float4 _TVColor;
            float _Depth;
            float _Intensity;
            float _Reflection;
            float4 _WinScale;
            float4 _Override;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 data : TEXCOORD1;   // per-window constants: never interpolate (hash amplifies tiny differences)
                float3 positionWS : TEXCOORD2;
                float3 normalWS : TEXCOORD3;
                float fog : TEXCOORD4;
            };

            Varyings vert(Attributes i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv;
                o.data = i.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // sin-free hash (Dave Hoskins' hash11): stable across GPUs and precision.
            float H(float n) { n = frac(n * 0.1031); n *= n + 33.33; n *= n + n; return frac(n); }
            float Box2(float2 p, float2 c, float2 hs) { float2 d = abs(p - c) - hs; return step(max(d.x, d.y), 0); }

            float3 Palette(float h, float3 a, float3 b, float3 c, float3 d)
            {
                float k = h * 4;
                return k < 1 ? a : k < 2 ? b : k < 3 ? c : d;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Modes: 0 dark room, 1 lit room, 2 TV glow, 3 lit shop, 4 dark shop.
                float seed = _Override.x > 0.5 ? _Override.y : floor(i.data.r * 255 + 0.5) / 255;
                int mode = _Override.x > 0.5 ? (int)_Override.z : (int)round(i.data.g * 2);
                bool shop = mode >= 3;
                int lightMode = mode == 3 ? 1 : mode == 4 ? 0 : mode;
                float h1 = H(seed * 91.7 + 1), h2 = H(seed * 53.3 + 2), h3 = H(seed * 17.9 + 3);
                float h4 = H(seed * 7.13 + 4), h5 = H(seed * 3.37 + 5), h6 = H(seed * 29.1 + 6);

                // Tangent frame from the world normal: x along the facade, y up, z out of the wall.
                float3 N = normalize(i.normalWS);
                float3 up = abs(N.y) > 0.9 ? float3(0, 0, 1) : float3(0, 1, 0);
                float3 T = normalize(cross(N, up));
                float3 B = cross(T, N);
                float3 V = normalize(GetCameraPositionWS() - i.positionWS);
                float3 r = -float3(dot(V, T), dot(V, B), dot(V, N));
                r.z = min(r.z, -0.02);
                r.x = abs(r.x) < 1e-4 ? 1e-4 : r.x;
                r.y = abs(r.y) < 1e-4 ? 1e-4 : r.y;

                // Room coordinates: x, y in [-1, 1] across the room, z from 0 (window) to -D (back wall).
                // The window shows the middle of a room somewhat wider and taller than itself.
                float2 win = _WinScale.xy;
                float2 off = float2((h1 - 0.5) * 0.5, 0.12);
                float3 p = float3((i.uv * 2 - 1) * win + off, 0);
                float D = 2 * _Depth * (0.75 + h2 * 0.6);

                float tx = ((r.x > 0 ? 1 : -1) - p.x) / r.x;
                float ty = ((r.y > 0 ? 1 : -1) - p.y) / r.y;
                float tz = (-D - p.z) / r.z;
                float t = min(tx, min(ty, tz));
                float3 hit = p + r * t;

                float3 wall = Palette(h3, float3(0.62, 0.55, 0.42), float3(0.45, 0.55, 0.5), float3(0.5, 0.5, 0.6), float3(0.68, 0.46, 0.4));
                float3 floorC = h4 < 0.6 ? float3(0.36, 0.22, 0.12) * (0.9 + 0.1 * sin(hit.x * 18)) : float3(0.3, 0.26, 0.32);
                float3 col;
                if (t == tz)
                {
                    col = wall;
                    float2 q = hit.xy;
                    // furniture against the back wall: a sofa or dresser, a picture, maybe a shelf
                    float fx = (h5 - 0.5) * 0.9;
                    if (shop)
                    {
                        // shelves of goods across the back wall
                        float shelfY = frac((q.y + 1) * 2.5);
                        col = lerp(wall * 0.9, float3(0.3, 0.2, 0.12), step(shelfY, 0.08));
                        float cell = floor((q.x + 2) * 6) + floor((q.y + 1) * 2.5) * 13;
                        float goods = step(0.12, shelfY) * step(shelfY, 0.7) * step(0.25, H(cell + seed * 7));
                        col = lerp(col, Palette(H(cell * 1.7 + seed), float3(0.75, 0.2, 0.15), float3(0.2, 0.45, 0.7), float3(0.85, 0.75, 0.25), float3(0.3, 0.6, 0.3)), goods * step(q.y, 0.6));
                    }
                    else
                    {
                    float sofa = Box2(q, float2(fx, -0.78), float2(0.55, 0.22));
                    col = lerp(col, Palette(h6, float3(0.3, 0.12, 0.1), float3(0.14, 0.2, 0.3), float3(0.25, 0.25, 0.22), float3(0.32, 0.26, 0.14)), sofa);
                    float pic = Box2(q, float2(fx + (h1 - 0.5) * 0.4, 0.15), float2(0.26, 0.18));
                    float picIn = Box2(q, float2(fx + (h1 - 0.5) * 0.4, 0.15), float2(0.22, 0.14));
                    col = lerp(col, float3(0.08, 0.06, 0.05), pic);
                    col = lerp(col, Palette(h2, float3(0.6, 0.4, 0.2), float3(0.2, 0.4, 0.5), float3(0.5, 0.2, 0.3), float3(0.3, 0.5, 0.3)), picIn);
                    if (h6 > 0.5) col = lerp(col, float3(0.2, 0.13, 0.08), Box2(q, float2(-fx, 0.45), float2(0.35, 0.025)));
                    }
                }
                else if (t == tx)
                {
                    col = wall * 0.82;
                    // a door or wardrobe on one side wall
                    float door = Box2(float2(hit.z, hit.y), float2(-D * (0.35 + h4 * 0.4), -0.35), float2(0.28, 0.65));
                    col = lerp(col, wall * 0.5 + float3(0.08, 0.05, 0.02), door * step(0, r.x * (h5 - 0.5)));
                }
                else col = r.y < 0 ? floorC : float3(0.78, 0.76, 0.72);

                // Lighting: depth falloff, a ceiling lamp near the middle, TV flicker from the back.
                float depthK = saturate(-hit.z / D);
                float3 lamp = float3(0, 0.95, -D * (0.35 + h5 * 0.3));
                float lampK = 1.0 / (1.0 + dot(hit - lamp, hit - lamp) * 0.9);
                float3 light;
                if (lightMode == 1) light = _LitColor.rgb * (0.25 + 0.95 * lampK) * lerp(1.0, 0.6, depthK);
                else if (lightMode == 2)
                {
                    float flick = 0.55 + 0.45 * sin(_Time.y * (6 + h1 * 7) + seed * 40) * sin(_Time.y * (1.7 + h2) + seed * 13);
                    light = _TVColor.rgb * flick * (0.06 + 0.55 * depthK * depthK) + float3(0.02, 0.02, 0.03);
                }
                else light = float3(0.03, 0.035, 0.05) * (1 - depthK * 0.6);
                col *= light;

                // Someone in the room (lit rooms only), drifting slowly side to side.
                if (lightMode != 0 && h6 > (shop ? 0.35 : 0.55))
                {
                    float zo = -D * (0.35 + h4 * 0.3);
                    float to = (zo - p.z) / r.z;
                    if (to < t)
                    {
                        float3 q = p + r * to;
                        float px = (h2 - 0.5) * 1.1 + sin(_Time.y * (0.15 + h3 * 0.2) + seed * 31) * 0.45;
                        float2 b = float2(q.x - px, q.y);
                        float body = step(abs(b.x), 0.17 - max(0, b.y + 0.05) * 0.25) * step(b.y, 0.12) * step(-1.0, b.y);
                        float head = step(length(b - float2(0, 0.25)), 0.12);
                        col = lerp(col, light * 0.08, saturate(body + head));
                    }
                }

                // Curtains or blinds on the window itself (lit from behind when the room is lit).
                float3 glow = lightMode == 0 ? float3(0.02, 0.02, 0.025) : (lightMode == 1 ? _LitColor.rgb * 0.55 : _TVColor.rgb * 0.25);
                float u = i.uv.x, v = i.uv.y;
                if (shop) { }
                else if (h4 < 0.38)
                {
                    float cw = 0.16 + h1 * 0.14;
                    float side = step(u, cw) + step(1 - cw, u);
                    float fold = 0.8 + 0.2 * sin(u * 40 + h2 * 6);
                    float3 cc = Palette(h5, float3(0.7, 0.25, 0.2), float3(0.85, 0.8, 0.65), float3(0.25, 0.4, 0.3), float3(0.5, 0.35, 0.55));
                    col = lerp(col, cc * glow * fold * 1.4, side);
                }
                else if (h4 < 0.56)
                {
                    float bh = 0.25 + h2 * 0.55;
                    float slat = 0.85 + 0.15 * sin(v * 90);
                    col = lerp(col, float3(0.9, 0.86, 0.78) * glow * slat * 1.3, step(1 - bh, v));
                }

                // Glass: a little sky reflection at grazing angles.
                float fres = pow(1 - saturate(dot(V, N)), 4);
                col = col * _Intensity + fres * _Reflection * float3(0.35, 0.4, 0.55);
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
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Vr { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Vr vert(A i) { Vr o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 frag(Vr i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
                #else
                    return half4(n, 0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
