// Rain, snow, splashes and blown leaves (WeatherSystem). One mesh of quads per kind; every quad is placed here from its
// seed and wraps around the camera, so nothing is simulated. _SkyHeight is what a drop would land on, seen from above
// (metres, repeating every _SkySize): no rain under a roof, a canopy or the railway.
Shader "BarCrawl/Weather"
{
    Properties { _Kind("0 rain 1 splash 2 snow 3 leaves", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" "IgnoreProjector"="True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Kind;
            CBUFFER_END
            TEXTURE2D(_SkyHeight); SAMPLER(sampler_point_repeat);
            float4 _SkyArea;            // xy = centre (world xz), z = size, w = 1 when valid
            float4 _WeatherWind;        // xz = m/s, w = weather clock (s, wrapped)
            float4 _WeatherDrift;       // xz = how far the wind has carried things so far
            float4 _WeatherAmount;      // rain, snow, leaves, flash
            float _Dark;                // see Power.hlsl

            struct A { float3 corner : POSITION; float4 seed : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; half4 tint : COLOR; half fog : TEXCOORD2; };

            float Ground(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_SkyHeight, sampler_point_repeat, xz / _SkyArea.z, 0).r; }
            float3 Wrap(float3 p, float3 size, float3 c) { return c + (frac((p - c) / size + 0.5) - 0.5) * size; }

            V vert(A i)
            {
                V o = (V)0;
                float t = _WeatherWind.w;
                float3 cam = _WorldSpaceCameraPos, wind = float3(_WeatherWind.x, 0, _WeatherWind.z);
                float amount = _Kind < 1.5 ? _WeatherAmount.x : _Kind < 2.5 ? _WeatherAmount.y : _WeatherAmount.z;
                float show = step(i.seed.w, amount);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz, p, q;
                half4 tint = 1;
                float2 c = i.corner.xy;                                       // x -1..1, y 0..1
                if (_Kind < 0.5)
                {
                    float3 fall = float3(wind.x * 0.55, -(17 + 6 * i.seed.y), wind.z * 0.55), box = float3(26, 15, 26);
                    p = Wrap(i.seed.xyz * box * 7.3 + float3(_WeatherDrift.x * 0.55, fall.y * t, _WeatherDrift.z * 0.55), box, cam + float3(0, 3, 0));
                    float3 dir = normalize(fall), side = normalize(cross(dir, p - cam));
                    float far = saturate(distance(p, cam) / 13);
                    show *= step(Ground(p.xz), p.y) * step(0.7, distance(p, cam));
                    q = p + dir * (c.y - 0.5) * lerp(0.34, 0.75, i.seed.x) + side * c.x * lerp(0.0036, 0.015, far);
                    tint = half4(0.70, 0.80, 0.95, 0.55 * (1 - far * far));
                }
                else if (_Kind < 1.5)
                {
                    float life = 0.28, k = t / life + i.seed.w * 13, n = floor(k), a = frac(k);
                    float2 r = frac(sin(float2(dot(float2(n, i.seed.x * 91), float2(12.99, 78.2)), dot(float2(n, i.seed.y * 57), float2(39.3, 11.1)))) * 43758.5);
                    p = Wrap(float3(r.x, 0, r.y) * 20 * 5.1, 20, float3(cam.x, 0, cam.z));
                    p.y = Ground(p.xz) + 0.012;
                    show *= step(abs(p.y - cam.y + 1.5), 3.2);
                    float s = 0.018 + 0.055 * a;
                    q = p + float3(c.x * s, 0, (c.y - 0.5) * 2 * s);           // a ring on the ground
                    tint = half4(0.75, 0.85, 1, 0.5 * (1 - a) * saturate(1.4 - distance(p, cam) / 8));
                }
                else if (_Kind < 2.5)
                {
                    float3 box = float3(24, 13, 24);
                    float ph = i.seed.x * 40, w = 0.6 + i.seed.y;
                    p = i.seed.xyz * box * 7.3 + float3(_WeatherDrift.x * 0.7, -(0.95 + 0.6 * i.seed.y) * t, _WeatherDrift.z * 0.7);
                    p += float3(sin(t * w + ph), 0, cos(t * w * 0.8 + ph * 1.7)) * 0.35;
                    p = Wrap(p, box, cam + float3(0, 3, 0));
                    float d = distance(p, cam);
                    show *= step(Ground(p.xz), p.y) * step(0.6, d);
                    float s = lerp(0.012, 0.028, i.seed.z) * (1 + d * 0.09);
                    q = p + (right * c.x + up * (c.y - 0.5) * 2) * s;
                    tint = half4(0.92, 0.95, 1, 0.9 * saturate(1.6 - d / 8));
                }
                else
                {
                    float3 box = float3(26, 3.2, 26);
                    float gust = 0.6 + 0.4 * sin(t * 0.7 + i.seed.x * 6.3), ph = i.seed.y * 40;
                    p = Wrap(i.seed.xyz * box * 7.3 + _WeatherDrift.xyz * 0.8, box, cam);
                    float g = Ground(p.xz);
                    p.y = g + 0.05 + (0.15 + 1.6 * i.seed.z * i.seed.z) * gust * abs(sin(t * (1 + i.seed.x) + ph));
                    show *= step(abs(g - cam.y + 1.5), 2.6) * step(0.8, distance(p, cam));
                    float2 e = float2(c.x, (c.y - 0.5) * 2) * lerp(0.04, 0.085, i.seed.x);
                    float a = t * 3 * (i.seed.z - 0.5) + ph, b = t * 2.3 + ph;
                    float3 u = float3(cos(a), sin(b) * 0.7, sin(a)), v = normalize(cross(u, float3(0.2, 1, 0.1)));
                    q = p + normalize(u) * e.x + v * e.y;
                    tint = half4(lerp(half3(0.42, 0.16, 0.05), half3(0.60, 0.40, 0.10), i.seed.x), saturate(2 - distance(p, cam) / 6));
                }
                o.ws = q; o.uv = c; o.tint = tint;
                o.cs = show > 0.5 ? TransformWorldToHClip(q) : float4(0, 0, -10, 1);
                o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                half a = i.tint.a;
                float2 c = float2(i.uv.x, i.uv.y * 2 - 1);
                if (_Kind < 0.5) a *= (1 - c.x * c.x) * (1 - c.y * c.y);
                else if (_Kind < 1.5) { float r = length(c); a *= smoothstep(0.55, 0.8, r) * smoothstep(1.0, 0.85, r); }
                else if (_Kind < 2.5) a *= smoothstep(1.0, 0.35, length(c));
                else clip(1 - abs(c.x) - abs(c.y) * 0.8);
                half3 light = max(SampleSH(half3(0, 1, 0)), 0) * 1.2 + (_Kind < 2.5 ? half3(0.13, 0.15, 0.19) : 0.22) * (1 - 0.97 * _Dark) + _WeatherAmount.w * 0.6;
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.ws;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs);
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light l = GetAdditionalLight(lightIndex, i.ws);
                        light += min(l.color * l.distanceAttenuation, 2.5) * (_Kind < 0.5 ? 0.9 : 0.5);
                    LIGHT_LOOP_END
                #endif
                half3 col = MixFog(i.tint.rgb * light, i.fog);
                return half4(col * a, a * (_Kind < 0.5 ? 0.35 : 1));
            }
            ENDHLSL
        }
    }
}
