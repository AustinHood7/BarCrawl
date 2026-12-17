// Night sky for the generated city (CityLook sets it as the skybox): a dark zenith, a light-pollution
// glow rising from the horizon (the city lighting its own haze), and sparse stars that fade into the glow.
// The horizon colour matches the theme's fog, so distant buildings melt into the sky.
// Lives in Resources so it is always included in builds.
Shader "BarCrawl/NightSky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.01, 0.012, 0.03, 1)
        _Horizon ("Horizon (= fog)", Color) = (0.15, 0.13, 0.2, 1)
        _Glow ("City glow", Color) = (0.35, 0.18, 0.25, 1)
        _GlowHeight ("Glow height", Range(0.03, 1)) = 0.18
        _Ground ("Below horizon", Color) = (0.03, 0.03, 0.04, 1)
        _Stars ("Stars", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Zenith, _Horizon, _Glow, _Ground;
                float _GlowHeight, _Stars;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float y = d.y;
                float up = saturate(y);
                float3 col = lerp(_Horizon.rgb, _Zenith.rgb, sqrt(up));
                col += _Glow.rgb * exp(-up / _GlowHeight);

                // Stars: one candidate per cell of a direction grid; only a few cells light up.
                float3 p = d * 260.0;
                float3 cell = floor(p);
                float h = hash13(cell);
                if (h > 0.9965)
                {
                    float3 centre = cell + 0.5 + (float3(hash13(cell + 7.1), hash13(cell + 3.7), hash13(cell + 1.3)) - 0.5) * 0.6;
                    float r = length(p - centre);
                    float twinkle = 0.6 + 0.4 * sin(_Time.y * (1.5 + h * 40.0) + h * 100.0);
                    float s = saturate(1.0 - r / 0.32) * (h - 0.9965) / 0.0035 * twinkle;
                    col += s * _Stars * smoothstep(0.08, 0.45, y) * 1.2;
                }

                // Below the horizon: fade from the glow into the dark ground colour.
                float below = saturate(-y * 6.0);
                col = lerp(col, _Ground.rgb, below);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
