// 世昌 31 岁衣服：受光布料。光向/光色跟建筑水彩同一套全局参数（_DSC_LD/_DSC_SUNC/_DSC_SKYC/_DSC_GNDC）
// 分区权重在 UV1..UV4（每层两个区：0 马褂 1 长衫 2 皮肤 3 帽/鞋面 4 白袜/鞋底 5 辫子 6 帽结 7 铜扣），边界按权重平滑过渡，不走三角形锯齿
// 顶点色 G = 烘焙遮蔽。UV0 = 布面展开（1 UV = _MPU 米），暗花贴图按 _PatSize 米一个循环平铺
// 布料感：高光宽而弱（不是橡胶那种亮点）、掠射角绒感提亮、轻微染色不均、暗花只改明暗和光泽
Shader "DSC/CharCloth"
{
    Properties
    {
        _C0 ("马褂", Color) = (0.30, 0.21, 0.33, 1)
        _C1 ("长衫", Color) = (0.63, 0.58, 0.51, 1)
        _C2 ("皮肤", Color) = (0.88, 0.67, 0.53, 1)
        _C3 ("帽/鞋面", Color) = (0.12, 0.12, 0.13, 1)
        _C4 ("白袜/鞋底", Color) = (0.86, 0.85, 0.81, 1)
        _C5 ("辫子", Color) = (0.10, 0.09, 0.09, 1)
        _C6 ("帽结", Color) = (0.62, 0.16, 0.15, 1)
        _C7 ("铜扣", Color) = (0.67, 0.51, 0.24, 1)
        _Key ("太阳强度", Float) = 0.85
        _Amb ("天光强度", Float) = 1.15
        _AOK ("遮蔽强度", Range(0, 1)) = 0.85
        _MPU ("UV0 每单位米数", Float) = 4.5687
        _Dye ("染色不均", Range(0, 0.2)) = 0
        [NoScaleOffset] _PatJ ("马褂暗花（MJ）", 2D) = "gray" {}
        [NoScaleOffset] _PatG ("长衫暗花（MJ）", 2D) = "gray" {}
        _PatSizeJ ("马褂暗花循环（米）", Float) = 0.10
        _PatSizeG ("长衫暗花循环（米）", Float) = 0.12
        _PatMeanJ ("马褂暗花平均亮度", Float) = 0.5
        _PatMeanG ("长衫暗花平均亮度", Float) = 0.5
        _PatK ("暗花强度", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Main"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_PatJ); SAMPLER(sampler_PatJ);
            TEXTURE2D(_PatG); SAMPLER(sampler_PatG);
            CBUFFER_START(UnityPerMaterial)
                float4 _C0, _C1, _C2, _C3, _C4, _C5, _C6, _C7;
                float _Key, _Amb, _AOK, _MPU, _Dye, _PatSizeJ, _PatSizeG, _PatMeanJ, _PatMeanG, _PatK;
            CBUFFER_END
            float3 _DSC_LD, _DSC_SUNC, _DSC_SKYC, _DSC_GNDC;
            struct A { float4 pos:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float2 r0:TEXCOORD1; float2 r1:TEXCOORD2; float2 r2:TEXCOORD3; float2 r3:TEXCOORD4; half4 col:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs:SV_POSITION; float3 ws:TEXCOORD0; float3 wn:TEXCOORD1; float2 uv:TEXCOORD2; float4 ra:TEXCOORD3; float4 rb:TEXCOORD4; half ao:TEXCOORD5; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.pos.xyz); o.wn = TransformObjectToWorldNormal(i.n); o.cs = TransformWorldToHClip(o.ws);
                o.uv = i.uv; o.ra = float4(i.r0, i.r1); o.rb = float4(i.r2, i.r3); o.ao = i.col.g; return o;
            }
            // 每区：x 包裹漫反射  y 高光指数  z 高光强度  w 掠射绒光
            static const float4 MP[8] = {
                float4(.30,  6, .035, .45),  // 马褂：缎，光泽散开，不聚成亮点
                float4(.35,  4, .015, .35),  // 长衫：纺绸，几乎没有镜面
                float4(.45, 12, .030, .08),  // 皮肤
                float4(.25, 10, .060, .22),  // 帽/鞋面：黑缎
                float4(.35,  3, .010, .30),  // 白布袜/鞋底
                float4(.20, 30, .120, .15),  // 辫子
                float4(.35,  4, .020, .30),  // 帽结：绒线
                float4(.10, 60, 1.00, .00) }; // 铜扣
            float hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x), lerp(hash21(i + float2(0, 1)), hash21(i + 1), f.x), f.y);
            }
            half4 frag(V i, bool ff : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // 分区：权重 8 次方归一，边界窄而平滑
                float w8[8] = { i.ra.x, i.ra.y, i.ra.z, i.ra.w, i.rb.x, i.rb.y, i.rb.z, i.rb.w };
                float3 c[8] = { _C0.rgb, _C1.rgb, _C2.rgb, _C3.rgb, _C4.rgb, _C5.rgb, _C6.rgb, _C7.rgb };
                float3 alb = 0; float4 mp = 0; float ws = 0, wm = 0; int idm = 0;
                [unroll] for (int k = 0; k < 8; k++)
                {
                    float w = pow(saturate(w8[k]), 8); alb += c[k] * w; mp += MP[k] * w; ws += w;
                    if (w8[k] > wm) { wm = w8[k]; idm = k; }
                }
                ws = max(ws, 1e-5); alb /= ws; mp /= ws;
                float wJ = pow(saturate(i.ra.x), 8) / ws, wG = pow(saturate(i.ra.y), 8) / ws, wB = pow(saturate(i.rb.w), 8) / ws;
                // 布面：染色不均（约 6 cm / 1.5 cm 两层）+ 暗花（MJ 贴图，只改明暗）
                float2 m = i.uv * _MPU;
                float dye = (vnoise(m / 0.06) - .5) * .7 + (vnoise(m / 0.015 + 17.3) - .5) * .3;
                float cloth = wJ + wG;
                alb *= 1 + _Dye * 2 * dye * cloth;
                float pj = dot(SAMPLE_TEXTURE2D(_PatJ, sampler_PatJ, m / _PatSizeJ).rgb, float3(.3, .59, .11)) / max(_PatMeanJ, .01);
                float pg = dot(SAMPLE_TEXTURE2D(_PatG, sampler_PatG, m / _PatSizeG).rgb, float3(.3, .59, .11)) / max(_PatMeanG, .01);
                float pat = lerp(1, pj, wJ * _PatK) * lerp(1, pg, wG * _PatK);
                alb *= lerp(1, pat, .5);               // 暗花一半进底色、一半进光泽（缎面花纹靠反光差显出来）
                float3 N = normalize(i.wn) * (ff ? 1 : -1);
                float3 Vd = normalize(GetWorldSpaceViewDir(i.ws));
                float3 L = float3(_DSC_LD.x, _DSC_LD.y, -_DSC_LD.z); L = dot(L, L) > .01 ? normalize(L) : normalize(float3(.3, .8, -.5));
                float3 sunC = dot(_DSC_SUNC, _DSC_SUNC) > .01 ? _DSC_SUNC : float3(1.05, 1.01, .94);
                float3 sky = dot(_DSC_SKYC, _DSC_SKYC) > .01 ? _DSC_SKYC : float3(.50, .53, .58);
                float3 gnd = dot(_DSC_GNDC, _DSC_GNDC) > .01 ? _DSC_GNDC : float3(.44, .42, .39);
                float ao = lerp(1, ff ? i.ao : max(i.ao, .9), _AOK);   // 背面 = 体素壳内壁弯肘时穿出外壁，它烘的遮蔽很暗，不用
                float ndl = dot(N, L), wr = mp.x;
                float diff = saturate((ndl + wr) / (1 + wr));
                float3 hemi = lerp(gnd, sky, N.y * .5 + .5);
                float3 H = normalize(L + Vd); float nh = saturate(dot(N, H)), nv = saturate(dot(N, Vd));
                float spec = mp.z * (mp.y + 2) * .125 * pow(nh, mp.y) * saturate(ndl * 3) * lerp(1, pat * pat, cloth);
                // 绒光（布面纤维在掠射角散射）：轮廓变亮而不是变暗，这是布和橡胶最大的区别
                float fuzz = mp.w * pow(1 - nv, 2.5) * (.3 + .7 * saturate(ndl + .4)) * lerp(1, pat, cloth);
                float3 col = alb * (hemi * _Amb * ao + sunC * _Key * diff * sqrt(ao));
                float3 specC = idm == 7 ? alb : lerp(float3(1, 1, 1), alb / max(max(alb.r, alb.g), max(alb.b, .05)), .35);
                col += specC * sunC * spec * ao + lerp(alb, sky, .35) * fuzz * ao * (1 + _Amb * .3);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
