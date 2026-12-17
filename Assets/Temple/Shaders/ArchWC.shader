// 建筑水彩（网页 互动立体图.html 主着色器 PAL.archwc 路径的逐行移植）
// 网页在 GL 坐标（x 东、y 上、z 南）里算；Unity 世界 z 朝北 → 片元里先换回 GL 坐标 (x, y, -z)，后面公式照抄
Shader "DSC/ArchWC"
{
    Properties
    {
        _C ("Color (raw sRGB)", Vector) = (0.7,0.7,0.7,1)
        _MID ("Material id", Float) = 0
        _TEX ("Foliage tex", Float) = 0
        _RAX ("Roof axis", Float) = 0
        _PhotoMap ("Photo map", Vector) = (0,0,0,0)
        _PhotoBox ("Photo box", Vector) = (0,0,1,1)
        _PhotoRect ("Photo rect", Vector) = (0,0,1,1)
        [NoScaleOffset] _DSC_Detail ("Detail atlas (linear)", 2D) = "white" {}
        [NoScaleOffset] _DSC_Photo ("Site photo atlas (linear)", 2D) = "white" {}
        [NoScaleOffset] _DSC_Noise ("hh lattice 256 (linear, repeat, bilinear)", 2D) = "gray" {}
        [Enum(UnityEngine.Rendering.CullMode)] _DSC_Cull ("Cull", Float) = 0
        _DSC_OffF ("Offset factor", Float) = 1.5
        _DSC_OffU ("Offset units", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _C; float _MID; float _TEX; float _RAX; float4 _PhotoMap; float4 _PhotoBox; float4 _PhotoRect;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_DSC_Cull]
            Offset [_DSC_OffF], [_DSC_OffU]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _ _DSC_LEAF     // 只有树叶近处镂空要 discard；其余材质不带 discard → 保住 early-Z
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DSC_Detail); SAMPLER(sampler_DSC_Detail);
            TEXTURE2D(_DSC_Photo);  SAMPLER(sampler_DSC_Photo);
            TEXTURE2D(_DSC_Noise);  SAMPLER(sampler_DSC_Noise);
            float _DSC_NOISETEX, _DSC_DIAGFLAT;
            float3 _DSC_LD, _DSC_SUNC, _DSC_SKYC, _DSC_GNDC, _DSC_SKYT, _DSC_SKYB, _DSC_PAP, _DSC_FD;
            float4 _DSC_SHD, _DSC_WC;
            float _DSC_FLAT, _DSC_PTX, _DSC_PXA, _DSC_SOLID, _DSC_EDGEFADE, _DSC_SURF, _DSC_DETAILGAIN, _DSC_SKYMODE;

            struct A { float4 pos:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs:SV_POSITION; float3 ws:TEXCOORD0; float3 nw:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.pos.xyz); o.nw = TransformObjectToWorldNormal(i.n); o.cs = TransformWorldToHClip(o.ws); return o;
            }
            float mod_(float x, float y) { return x - y * floor(x / y); }
            float2 mod_(float2 x, float y) { return x - y * floor(x / y); }
            // 网页 hash（每次 1 个 sin）；VR 里改查 256² 格点表：表里存的就是 hh(格点)，双线性 + smoothstep 偏移 = 原 vn2 插值
            float hhS(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float hh(float2 p)
            {
                if (_DSC_NOISETEX > 0.5) return SAMPLE_TEXTURE2D_LOD(_DSC_Noise, sampler_DSC_Noise, (floor(p) + 0.5) / 256.0, 0).r;
                return hhS(p);
            }
            float vn2(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                if (_DSC_NOISETEX > 0.5) return SAMPLE_TEXTURE2D_LOD(_DSC_Noise, sampler_DSC_Noise, (i + f + 0.5) / 256.0, 0).r;
                return lerp(lerp(hhS(i), hhS(i + float2(1, 0)), f.x), lerp(hhS(i + float2(0, 1)), hhS(i + float2(1, 1)), f.x), f.y);
            }
            float seam(float x, float P) { float f = frac(x / P); return min(f, 1.0 - f) * P; }
            float2 mirrorSurface(float2 p) { return 1.0 - abs(mod_(p, 2.0) - 1.0); }
            // 网页贴图按图像坐标（y 向下）上传 → Unity 里 v 翻转
            float4 SD(float2 c, float2 gx, float2 gy) { return SAMPLE_TEXTURE2D_GRAD(_DSC_Detail, sampler_DSC_Detail, float2(c.x, 1.0 - c.y), gx, gy); }
            float3 skyAt(float4 cs, float3 ws)
            {
                float t;
                if (_DSC_SKYMODE > 0.5) t = saturate(1.0 - normalize(ws - _WorldSpaceCameraPos).y / 0.35);
                else t = saturate((1.0 - GetNormalizedScreenSpaceUV(cs).y) / 0.62);
                return lerp(_DSC_SKYT, _DSC_SKYB, t);
            }
            float lit(float3 wsU, float3 ngU)
            {
                float4 sc = TransformWorldToShadowCoord(wsU + ngU * 0.09);
                return MainLightRealtimeShadow(sc);
            }

            half4 frag(V i, bool ff : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_DSC_DIAGFLAT > 0.5) return half4(SRGBToLinear(saturate(_C.rgb)), 1);   // 诊断：只量几何
                float2 FC = i.cs.xy;
                float3 wp = float3(i.ws.x, i.ws.y, -i.ws.z);
                float3 vn = float3(i.nw.x, i.nw.y, -i.nw.z);
                float3 E = float3(_WorldSpaceCameraPos.x, _WorldSpaceCameraPos.y, -_WorldSpaceCameraPos.z);
                float3 LD = _DSC_LD; float4 C = _C; float4 SHD = _DSC_SHD; float4 WC = _DSC_WC;
                float MID = _MID, TEX = _TEX, PTX = _DSC_PTX, SURF = _DSC_SURF;
                float3 Vv = normalize(E - wp); float dist = length(wp - E);
                float3 nn = normalize(vn); if (dot(nn, Vv) < 0.0) nn = -nn; float3 ng = nn;
                float3 col = C.rgb; float al = C.a; bool lf = TEX > 0.5 && TEX < 1.5;
                #if defined(_DSC_LEAF)
                if (lf && _DSC_SOLID > 0.5) { if (hh(floor(FC)) > saturate((dist - 0.6) / 1.4)) discard; }
                #endif
                if (TEX > 0.5)
                {
                    float a = vn2(wp.xz * (lf ? 1.3 : 2.0) + wp.y * 0.9), b = vn2(wp.xz * (lf ? 4.2 : 9.0) - wp.y * 1.7 + 3.0);
                    col *= lf ? 0.86 + 0.24 * a + 0.10 * b : 0.88 + 0.16 * a + 0.10 * b;
                    if (lf) col *= 0.90 + 0.18 * saturate(nn.y * 0.5 + 0.5);
                    if (lf && WC.x > 3.5)
                    {
                        float k = smoothstep(0.38, 0.66, 0.70 * vn2(wp.xz * 0.35 + wp.y * 0.45 + 5.0) + 0.30 * saturate(nn.y * 0.5 + 0.5));
                        col = C.rgb * lerp(float3(0.42, 0.44, 0.42), float3(1.40, 1.30, 1.35), k) * (0.92 + 0.16 * b);
                    }
                }
                float fpw = dist * _DSC_PXA / max(abs(dot(nn, Vv)), 0.25);
                if (PTX > 0.0 && !(SURF > 0.5 && MID > 0.5 && MID < 2.5))
                {
                    if (MID > 2.5 && MID < 3.5 && nn.y > 0.9)
                    {   // 麻石地面：约 1.1×0.55 m 条石，错缝
                        float rw = floor(wp.z / 0.55), sx = wp.x / 1.1 + 0.37 * rw;
                        col *= 1.0 + PTX * 0.13 * (hh(float2(floor(sx), rw)) - 0.5) * (1.0 - smoothstep(0.05, 0.14, fpw));
                        col *= 1.0 - 0.28 * PTX * (1.0 - smoothstep(0.015, 0.04, fpw)) * (1.0 - smoothstep(0.006, 0.014, min(seam(wp.z, 0.55), seam(sx, 1.0) * 1.1)));
                        col *= 1.0 + PTX * 0.08 * (vn2(wp.xz * 0.45) - 0.5);
                    }
                    else if (MID > 3.5 && MID < 4.5) { col *= 1.0 + PTX * 0.10 * (vn2(wp.xz * 1.7 + wp.y * 2.3) - 0.5); }
                    else if (MID > 4.5 && MID < 5.5)
                    {
                        float2 bt = float2(dot(wp.xz, float2(0.73, 0.68)) * 19.0, wp.y * 0.85);
                        float bark = vn2(bt) + 0.45 * vn2(bt * float2(2.8, 1.7) + 3.0);
                        float mott = vn2(wp.xz * 3.8 + wp.y * 1.9);
                        col *= 1.0 + PTX * (0.46 * (bark - 0.72) + 0.16 * (mott - 0.5));
                        col = lerp(col, col * 1.16 + 0.025, smoothstep(0.66, 0.83, mott) * PTX * 0.25);
                    }
                }
                if (SURF > 0.5 && _DSC_DETAILGAIN > 0.5 && MID > 0.5 && MID < 2.5)
                {
                    float lod = 1.0 - smoothstep(0.035, 0.13, fpw); float3 albedo; nn = ng; float jnt = 0.0, bv = 0.0;
                    if (MID > 1.5)
                    {
                        bool side = abs(ng.x) > abs(ng.z); float u = side ? -wp.z : wp.x;
                        float v = abs(ng.y) > 0.65 ? -wp.z : wp.y;
                        float3 tangent = side ? float3(0, 0, -1) : float3(1, 0, 0);
                        float2 uv = float2(u / 1.08, v / 0.544);
                        float2 gx = ddx(uv) * 0.467, gy = ddy(uv) * 0.467;
                        float2 ray = float2(dot(Vv, tangent), Vv.y) / max(dot(Vv, ng), 0.20) * 0.003 / float2(1.08, 0.544) * lod;
                        float layer = 1.0;
                        [unroll] for (int k = 0; k < 8; k++)
                        {
                            float h = SD(float2(0, 0.5) + lerp(0.033, 0.967, mirrorSurface(uv)) * 0.5, gx, gy).a;
                            if (h >= layer) break; uv -= ray * 0.125; layer -= 0.125;
                        }
                        float2 reflectNormal = 1.0 - 2.0 * mod_(floor(uv), 2.0);
                        uv = lerp(0.033, 0.967, mirrorSurface(uv));
                        albedo = SD(float2(0.5, 0) + uv * 0.5, gx, gy).rgb;
                        float4 nr = SD(float2(0, 0.5) + uv * 0.5, gx, gy); float3 bump = nr.rgb * 2.0 - 1.0;
                        bump.xy *= reflectNormal;
                        nn = normalize(lerp(ng, ng * max(0.2, bump.z) + tangent * bump.x + float3(0, 1, 0) * bump.y, lod * 0.78));
                        albedo *= lerp(0.76, 1.0, smoothstep(0.05, 0.65, nr.a));
                        albedo *= 1.0 - 0.10 * (1.0 - max(0.0, bump.z)) * lod;
                        if (abs(ng.y) < 0.3)
                        {   // 白灰缝：一皮约 6.8 cm、砖长约 27 cm、错缝
                            float rw = floor(v / 0.068), sx = u / 0.27 + 0.5 * mod_(rw, 2.0), jw = 0.011, fw = max(fpw, 1e-4);
                            float dj = min(seam(v, 0.068), seam(sx, 1.0) * 0.27);
                            jnt = clamp((0.5 * (jw + fw) - dj) / fw, 0.0, min(jw, fw) / fw);
                            jnt = lerp(jnt, jw / 0.068, smoothstep(0.015, 0.04, fpw));
                            bv = (hh(float2(floor(sx), rw)) - 0.5) * (1.0 - smoothstep(0.02, 0.05, fpw));
                        }
                    }
                    else
                    {
                        float across = _RAX > 0.5 ? -wp.z : wp.x, along = _RAX > 0.5 ? wp.x : -wp.z;
                        float2 uv0 = float2(across / (0.28 * 12.0), along / (0.30 * 8.0));
                        float2 gx = ddx(uv0) * 0.467, gy = ddy(uv0) * 0.467;
                        float2 uv = lerp(0.033, 0.967, mirrorSurface(uv0));
                        albedo = SD(float2(0.5, 0.5) + uv * 0.5, gx, gy).rgb;
                        float joint = 1.0 - smoothstep(0.003, 0.014, seam(along, 0.30));
                        albedo *= 1.0 - joint * 0.19 * lod;
                    }
                    float3 ref = MID > 1.5 ? float3(0.454, 0.439, 0.404) : float3(0.310, 0.306, 0.285);
                    col = lerp(col * clamp(lerp(1.0, albedo / ref, MID > 1.5 ? 0.45 : 1.0), 0.45, 1.8) * (1.0 + 0.16 * bv), float3(0.90, 0.90, 0.87), jnt * 0.90);
                }
                bool photo = _PhotoMap.x > 0.5;
                if (photo)
                {
                    float2 plane = _PhotoMap.x > 1.5 ? float2(-wp.z, wp.y) : wp.xy;
                    float2 q = saturate((plane - _PhotoBox.xy) / _PhotoBox.zw); q.y = 1.0 - q.y;
                    if (_PhotoMap.z > 0.5) q.x = 1.0 - q.x;
                    float2 pc = _PhotoRect.xy + q * _PhotoRect.zw;
                    col = SAMPLE_TEXTURE2D(_DSC_Photo, sampler_DSC_Photo, float2(pc.x, 1.0 - pc.y)).rgb;
                }
                float3 lin = pow(max(col, 1e-6), 2.2);
                float sunT = max(dot(nn, LD), 0.0), sh = 1.0;
                if (SHD.x > 0.0 && dot(ng, LD) > 0.0) sh = lit(i.ws, float3(ng.x, ng.y, -ng.z));
                float vis = SHD.y > 0.5 && SHD.y < 1.5 ? 1.0 : lerp(1.0, sh, SHD.x);
                float3 L = _DSC_SUNC * sunT * vis + lerp(_DSC_GNDC, _DSC_SKYC, nn.y * 0.5 + 0.5);
                L = lerp(L, 1.0, _DSC_FLAT);
                if (SHD.z > 0.0 && abs(nn.y) < 0.5) L *= 1.0 - SHD.z * (1.0 - smoothstep(-0.35, 1.3, wp.y));
                float lv = dot(L, 0.3333);
                if (photo && _PhotoMap.y < 0.5) L = lerp(0.82, L, 0.25);
                col = pow(max(lin * L, 1e-6), 1.0 / 2.2);
                if (WC.x > 0.5 && C.a > 0.5)
                {
                    col = lerp(col, col * float3(0.78, 0.86, 1.06) + float3(0.0, 0.01, 0.03), saturate((1.0 - lv) * 1.6) * WC.z);
                    if (WC.x > 3.5)
                    {   // 建筑水彩：透明罩染 + 颗粒 + 蓝紫投影 + 受光留白、留白边缘积色
                        float pd = vn2(wp.xz * 0.26 + wp.y * 0.38) + 0.5 * vn2(wp.xz * 0.90 - wp.y * 0.7 + 9.0) - 0.75;
                        float gr = vn2(FC * 0.40) - 0.5 + 0.7 * (hh(floor(FC * 0.5)) - 0.5);
                        float3 w = lerp(_DSC_PAP, col, (MID > 0.5 && MID < 2.5) ? 0.96 : 0.90);
                        float d = 1.0 + WC.y * (0.55 * pd + 0.50 * gr);
                        w = saturate(w * (1.0 - (1.0 - w) * (d - 1.0)));
                        float lt = sunT * vis * step(0.0, dot(ng, LD));
                        float sd = 1.0 - vis * smoothstep(0.0, 0.18, sunT);
                        w = lerp(w, w * float3(0.84, 0.85, 0.95) + float3(0, 0, 0.015), sd * 0.45);
                        float m = vn2(wp.xz * 0.16 + wp.y * 0.22 + 3.0) + 0.45 * vn2(wp.xz * 0.65 + wp.y * 0.4 + 1.0);
                        float wr = smoothstep(0.35, 0.75, lt) * (MID > 0.5 && MID < 1.5 ? 0.45 : (nn.y > 0.5 ? 1.0 : 0.55)) * (lf ? 0.30 : 1.0);
                        float th = 0.78 - 0.30 * wr;
                        float wm = smoothstep(th - 0.06, th + 0.10, m) * wr;
                        float rim = wr * (1.0 - smoothstep(0.0, 0.06, abs(m - th + 0.02)));
                        w *= 1.0 - 0.08 * rim * (1.0 - wm);
                        w = 1.0 - (1.0 - w) * 0.95;
                        col = lerp(w, _DSC_PAP, wm * WC.w);
                    }
                }
                col = lerp(col, skyAt(i.cs, i.ws), smoothstep(_DSC_FD.x, _DSC_FD.y, dist) * _DSC_FD.z);
                if (WC.x > 3.5 && _DSC_EDGEFADE > 0.001)
                {
                    float2 u = GetNormalizedScreenSpaceUV(i.cs) * 2.0 - 1.0; u.y *= u.y < 0.0 ? 1.12 : 0.92;
                    float r = length(u * float2(0.86, 1.0)) + 0.22 * (vn2(FC * 0.005 + 2.0) - 0.5) + 0.04 * (vn2(FC * 0.012 + 7.0) - 0.5);
                    col = lerp(col, _DSC_PAP, smoothstep(0.95, 1.05, r) * _DSC_EDGEFADE);
                }
                return half4(SRGBToLinear(saturate(col)), al);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma vertex sv
            #pragma fragment sf
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 pos:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 sv(A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 ws = TransformObjectToWorld(i.pos.xyz), nw = TransformObjectToWorldNormal(i.n);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nw, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 sf() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
