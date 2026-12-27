Shader "BarCrawl/DrunkVision"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "DrunkVision"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _Split;   // xy offset, z how solid the second image is
            float4 _Shape;   // x edge smear, y eyelids, z colour
            float4 _High;    // x jellybeans, y spark dust, z swim distance, w seconds

            half3 Look(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv)).rgb;
            }

            // Pulled toward the middle, further the closer to the edge you look.
            half3 Smeared(float2 uv, float2 centre, float grain)
            {
                float2 away = uv - centre;
                float reach = _Shape.x * .085 * smoothstep(.17, .78, length(away * float2(1.25, 1)));
                half3 sum = 0;
                for (int i = 0; i < 5; i++) sum += Look(uv - away * reach * (i + grain));
                return sum / 5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float grain = InterleavedGradientNoise(input.positionCS.xy, 0);
                // Jellybeans: waves that wander through the picture. Steady height, so nothing pulses.
                float2 wave = float2(sin(uv.y * 9 + _High.w * .9) + .6 * sin(uv.y * 17 - _High.w * .6 + uv.x * 5),
                                     sin(uv.x * 8 - _High.w * .7) + .6 * sin(uv.x * 15 + _High.w * .5 + uv.y * 6));
                uv += wave * _High.z;
                half3 a = Smeared(uv + _Split.xy * .5, .5, grain);
                half3 b = Smeared(uv - _Split.xy * .5, .5, grain);
                // Both images stay readable; lights in either one show through (that's what sells it).
                half3 mixed = lerp(a, b, .5 * _Split.z);
                mixed = lerp(mixed, max(a, b), .3 * _Split.z);

                half grey = dot(mixed, half3(.3, .59, .11));
                mixed = max(0, lerp(grey.xxx, mixed, 1 + .35 * _Shape.z)) * lerp(half3(1, 1, 1), half3(1.07, 1, .9), _Shape.z);

                if (_High.x > 0)
                {
                    // Hue turned by a different amount across the screen, drifting.
                    float turn = (sin(uv.x * 3.1 + _High.w * .33) + sin(uv.y * 4.3 - _High.w * .27)) * 1.1 * _High.x;
                    half3 k = .57735;
                    float c = cos(turn), s = sin(turn);
                    mixed = max(0, mixed * c + cross(k, mixed) * s + k * dot(k, mixed) * (1 - c));
                    half g = dot(mixed, half3(.3, .59, .11));
                    mixed = max(0, lerp(g.xxx, mixed, 1 + .7 * _High.x));
                }
                if (_High.y > 0)
                {
                    // Everything too sharp and too bright, and not much colour left in it.
                    float2 px = 1.6 * _BlitTexture_TexelSize.xy;
                    half3 near = (Look(uv + float2(px.x, 0)) + Look(uv - float2(px.x, 0)) + Look(uv + float2(0, px.y)) + Look(uv - float2(0, px.y))) * .25;
                    mixed = max(0, mixed + clamp((Look(uv) - near) * 1.4, -.4, .4) * _High.y);
                    half g = dot(mixed, half3(.3, .59, .11));
                    mixed = lerp(mixed, g * half3(.95, 1.02, 1.12), .45 * _High.y) * (1 + .18 * _High.y);
                }

                // Eyelids: two soft curves closing on the middle of the screen.
                float bow = (uv.x - .5) * (uv.x - .5) * .5;
                float open = .62 * (1 - _Shape.y);
                float lid = smoothstep(open + .02, open - .16, abs(input.texcoord.y - .5) + bow * _Shape.y);
                mixed *= lerp(1, lid, saturate(_Shape.y * 6));
                return half4(mixed, 1);
            }
            ENDHLSL
        }
    }
}
