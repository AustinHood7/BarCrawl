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
        _SkinTone("Skin tone, alpha 1 on the skin itself",Vector)=(1,1,1,0)
        _HatTint("Hat",Color)=(0.6,0.2,0.2,1)
        _FaceMap("Face coordinates",2D)="black" {}
        _Groom("Facial hair, stubble, marks",Vector)=(0,0,0,0)
        _Whiskers("Beard paint",Color)=(1,1,1,1)
        _EyeTint("Eyes",Color)=(0,0,0,0)
        _Smoothness("Rough paint",Range(0,1))=0.13
        _Metallic("Metal",Range(0,1))=0
        [HideInInspector] _Gilded("Solid gold",Range(0,1))=0
        _Cull("Cull",Float)=2
        _Cutoff("Cutoff",Range(0,1))=0.5
        [Toggle(_TRIM)] _Trim("Faceted trim",Float)=0
        [Toggle(_WHOLE)] _Whole("One mesh in one outfit",Float)=0
        _RegionLuma("Usual brightness of hair, top, legwear",Vector)=(0.1,0.1,0.1,0)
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
            #pragma shader_feature_local_fragment _WHOLE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            TEXTURE2D(_Regions); SAMPLER(sampler_Regions);
            TEXTURE2D(_FaceMap); SAMPLER(sampler_FaceMap);
            half4 _Groom, _Whiskers;
            float _Dark;    // CityPower.Dark
            float Grain(float2 p)
            {
                float3 a=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
                a+=dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            float Spot(float2 p,float2 center,float2 radius)
            {
                return 1-smoothstep(.58,1,length((p-center)/radius));
            }
            half3 Groom(half3 paint,float4 map)
            {
                if(map.a<.95 || map.b<.02)return paint;
                float2 p=(map.rg-float2(.5,.22))*float2(4,3);
                float x=abs(p.x), y=p.y;
                float edge=map.b*(1-smoothstep(.86,1.01,x));
                float n=Grain(floor(p*39));
                float lip=1+.065*p.x;
                float jaw=smoothstep(.94,1.04,y+x*x*1.36+.049*n)
                    *(1-smoothstep(1.74,1.88,y))*(1-smoothstep(.81,.96,x));
                jaw*=1-Spot(p,float2(0,lip),float2(.54,.24));
                float arch=.808+.22*x+.054*sin(12*x+1.3);
                float tash=(1-smoothstep(.067,.119,abs(y-arch)+.032*n))*
                    (1-smoothstep(.41,.59,x))*smoothstep(.002,.052,x);
                half3 dye=_Whiskers.rgb*.39+half3(.014,.008,.008);
                if(_Groom.y>0)
                {
                    float dots=smoothstep(.66,.87,n);
                    paint=lerp(paint,dye,edge*max(jaw,tash)*(.13+.24*dots)*_Groom.y);
                }
                if(_Groom.x>0)
                {
                    float chin=_Groom.x==2 ? jaw*(1-smoothstep(.22,.36,x)) : _Groom.x==3 ? jaw : 0;
                    float mask=max(tash,chin);
                    paint=lerp(paint,dye*(.64+.58*n),mask*edge*.94);
                }
                if(_Groom.z==1)
                {
                    float2 g=p*15;
                    float seed=Grain(floor(g));
                    float fleck=1-smoothstep(.09,.29,length(frac(g)-.26-seed*.45));
                    paint*=1-.63*edge*fleck*step(.43,seed)*Spot(p,float2(0,.39),float2(.88,.28));
                }
                if(_Groom.z==2)
                {
                    float d=p.x-.58+.43*(y-.45)+.012*sin(y*27);
                    float cut=Spot(float2(d,y),float2(0,.48),float2(.044,.31));
                    paint=lerp(paint,d>0?half3(.93,.48,.32):half3(.18,.029,.023),cut*edge*.83);
                }
                if(_Groom.z==3)
                {
                    float bruise=Spot(p,float2(-.47,.12),float2(.41,.36))*(1-Spot(p,float2(-.47,0),float2(.23,.12)));
                    paint=lerp(paint,paint*half3(.31,.12,.43)+half3(.04,.006,.028),bruise*edge*.89);
                }
                if(_Groom.z==4)
                {
                    float z=Spot(p,float2(-.58,.57),float2(.076,.081))+Spot(p,float2(-.45,.65),float2(.048,.049))
                        +Spot(p,float2(.41,.39),float2(.054,.068))+Spot(p,float2(.27,1.31),float2(.069,.055));
                    paint=lerp(paint,half3(.52,.053,.033),edge*z*.77);
                }
                return paint;
            }
            half _ShirtStyle;
            half _Gilded;
            half4 _SkinBalance, _SkinTone, _HatTint;
            half4 _HairTint, _ShirtTint, _PantsTint, _EyeTint, _RegionLuma;
            void PaintedSurface(float2 uv, out SurfaceData s)
            {
                // Blender offsets exposed skin two UV tiles on transferred garments.
                bool exposed = uv.x > 1.5;
                if (exposed) uv.x -= 2;
                InitializeStandardLitSurfaceData(uv,s);
                #if defined(_TRIM)
                    // UV.x selects pigment, UV.y varies between hand-cut facets.
                    s.albedo = (uv.x < -1 ? _HatTint.rgb : uv.x < 0 ? _HairTint.rgb : s.albedo) * uv.y;
                #elif defined(_WHOLE)
                    // A body that comes in its own clothes: the map says what is hair, top and legwear, its alpha what is skin.
                    half4 mask = SAMPLE_TEXTURE2D(_Regions,sampler_Regions,uv);
                    half luma = dot(s.albedo,half3(0.27,0.60,0.13));
                    s.albedo *= lerp(half3(1,1,1),_SkinTone.rgb,mask.a*_SkinTone.a);
                    // A dye lands at the cloth's usual brightness and keeps its painted folds and highlights.
                    half3 weights = mask.rgb * half3(_HairTint.a,_ShirtTint.a,_PantsTint.a);
                    half3 shade = min(2.2h,luma/max(_RegionLuma.rgb,0.004h));
                    half3 dye = weights.r*shade.r*_HairTint.rgb + weights.g*shade.g*_ShirtTint.rgb + weights.b*shade.b*_PantsTint.rgb;
                    s.albedo = lerp(s.albedo,dye,saturate(weights.r+weights.g+weights.b));
                    half gold = _Gilded * saturate(mask.g+mask.b);
                    s.albedo = lerp(s.albedo,half3(0.98h,0.50h,0.07h)*(0.22h+luma*1.9h),gold*0.9h);
                    s.smoothness = lerp(s.smoothness,0.72h,gold);
                    s.metallic = lerp(s.metallic,0.45h,gold);
                    s.emission += gold*half3(0.16h,0.085h,0.012h)*(1-_Dark);
                #else
                    if (uv.x < -0.05)
                    {
                        s.albedo = _HairTint.rgb * uv.y;
                        return;
                    }
                    if (exposed)
                    {
                        s.albedo *= _SkinBalance.rgb * _SkinTone.rgb;
                        return;
                    }
                    half4 mask = SAMPLE_TEXTURE2D(_Regions,sampler_Regions,uv);
                    // The skin mesh carries hair and eyes too: tone only what is neither.
                    half flesh = _SkinTone.a * (1-mask.a) * (1-mask.r*(1-mask.g));
                    s.albedo *= lerp(half3(1,1,1),_SkinTone.rgb,flesh);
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
                    // Bought gold: every bit of cloth, polished, and a glint of its own because there's no sun to catch.
                    half gold = _Gilded * saturate(mask.g+mask.b);
                    s.albedo = lerp(s.albedo,half3(0.98h,0.50h,0.07h)*(0.22h+luma*1.9h),gold*0.9h);
                    s.smoothness = lerp(s.smoothness,0.72h,gold);
                    s.metallic = lerp(s.metallic,0.45h,gold);
                    s.emission += gold*half3(0.16h,0.085h,0.012h)*(1-_Dark);
                    // Restrict eye colour to the dark iris. Preserve the whites and the pupil.
                    half iris = smoothstep(0.002h,0.027h,luma) * (1-smoothstep(0.049h,0.19h,luma));
                    s.albedo = lerp(s.albedo,_EyeTint.rgb * (0.29h+luma*2),weights.a*iris);
                    if(any(_Groom.xyz>0))
                        s.albedo=Groom(s.albedo,SAMPLE_TEXTURE2D(_FaceMap,sampler_FaceMap,uv));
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
