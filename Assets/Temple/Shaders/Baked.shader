// 烘焙后的建筑水彩（头显运行）：一次贴图（大面）或顶点色（密网格，正反面两色）+ 屏幕颗粒 + 雾 + 近处树叶镂空
// 贴图/顶点色里存的是网页 ArchWC 雾前的 gamma 色；a = 0.02 + 0.98 × 颗粒幅度（×16）
Shader "DSC/Baked"
{
    Properties
    {
        [NoScaleOffset] _BakeTex ("Baked (gamma, linear import)", 2D) = "white" {}
        [NoScaleOffset] _DSC_Noise ("hh lattice 256", 2D) = "gray" {}
        [NoScaleOffset] _DSC_Detail ("Detail atlas (linear)", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            Offset 1.5, 2      // 同网页 gl.polygonOffset(1.5,2)：面略往后，贴在面上的墨线才不会被面吃掉
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ _BK_VTX
            #pragma shader_feature_local_fragment _ _DSC_LEAF
            #pragma shader_feature_local _ _BK_DET
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Cull;
            CBUFFER_END
            TEXTURE2D(_BakeTex); SAMPLER(sampler_BakeTex);
            TEXTURE2D(_DSC_Noise); SAMPLER(sampler_DSC_Noise);
            float3 _DSC_SKYT, _DSC_SKYB, _DSC_PAP, _DSC_FD;
            float _DSC_SOLID, _DSC_EDGEFADE, _DSC_SKYMODE, _DSC_PXA;
            // 11-18 外销界画·清晨（Kimi K3 推荐，用户定）：不重烘，运行时在旧烘焙（建筑水彩 10:30）上校色
            //   _DSC_WX 开关；_DSC_WXL 清晨东南低光方向（Unity 世界）；_WX_O/_WX_N 材质底色 旧→新（同网页 PAL.waixiao.mat）
            float _DSC_WX; float3 _DSC_WXL; float4 _WX_O[16], _WX_N[16];
            // 头显上这三个开关恒定（TempleStyle.vr）：SKYMODE = 1、EDGEFADE = 0、SOLID = 1 → 直接写死，不留分支；编辑器截图仍走开关
            #if defined(SHADER_API_GLES3)
            #define DSC_HMD 1
            #endif

            // 贴图模式：cf = 材质底色 _C（gamma），cb.x = 细节码（0 无、1 瓦 RAX0、2 砖、3 瓦 RAX1）
            struct A { float4 pos:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD1; half4 cf:COLOR; float4 cb:TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 cs:SV_POSITION; float3 ws:TEXCOORD0; half4 wx:TEXCOORD5;
                #if defined(_BK_VTX)
                half4 cf:TEXCOORD1; half4 cb:TEXCOORD2;
                #else
                float2 uv:TEXCOORD1;
                #if defined(_BK_DET)
                float3 n:TEXCOORD2; nointerpolation half4 det:TEXCOORD3;
                #endif
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.pos.xyz); o.cs = TransformWorldToHClip(o.ws);
                #if defined(_BK_VTX)
                o.cf = i.cf; o.cb = i.cb; o.wx = half4(1, 1, 1, 0);
                #else
                o.uv = i.uv;
                // 顶点色 = 材质底色 _C：按表换成新底色的比值；a = 旧底色明度（判断烘进去的影子用）
                //（底色表里没有的材质，如实拍匾联、周边街区：不换色、不判影子）
                float3 rk = 1.0, c0 = i.cf.rgb; float hit = 0.0;
                if (_DSC_WX > 0.5)
                {
                    for (int q = 0; q < 16; q++) { float3 d = abs(c0 - _WX_O[q].rgb); if (max(d.x, max(d.y, d.z)) < 0.004) { rk = _WX_N[q].rgb / _WX_O[q].rgb; hit = 1.0; } }
                }
                o.wx = half4(rk, hit * dot(c0, float3(0.299, 0.587, 0.114)));
                #if defined(_BK_DET)
                o.n = TransformObjectToWorldNormal(i.n); o.det = half4(i.cf.rgb, i.cb.x);
                #endif
                #endif
                return o;
            }
            float hh(float2 p) { return SAMPLE_TEXTURE2D_LOD(_DSC_Noise, sampler_DSC_Noise, (floor(p) + 0.5) / 256.0, 0).r; }
            float vn2(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f); return SAMPLE_TEXTURE2D_LOD(_DSC_Noise, sampler_DSC_Noise, (i + f + 0.5) / 256.0, 0).r; }
            float3 skyAt(float4 cs, float3 ws)
            {
                float t;
                #if defined(DSC_HMD)
                t = saturate(1.0 - normalize(ws - _WorldSpaceCameraPos).y / 0.35);
                #else
                if (_DSC_SKYMODE > 0.5) t = saturate(1.0 - normalize(ws - _WorldSpaceCameraPos).y / 0.35);
                else t = saturate((1.0 - GetNormalizedScreenSpaceUV(cs).y) / 0.62);
                #endif
                return lerp(_DSC_SKYT, _DSC_SKYB, t);
            }
            #if defined(_BK_DET)
            // 砖/瓦细节：照抄 ArchWC 的 SURF 段（不含视差、凹凸对光照的影响），烘焙时这段跳过，这里按真实像素足迹乘回
            TEXTURE2D(_DSC_Detail); SAMPLER(sampler_DSC_Detail);
            float hS(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float modS(float x, float y) { return x - y * floor(x / y); }
            float2 modS2(float2 x, float y) { return x - y * floor(x / y); }
            float seamS(float x, float P) { float f = frac(x / P); return min(f, 1.0 - f) * P; }
            float2 mirS(float2 p) { return 1.0 - abs(modS2(p, 2.0) - 1.0); }
            float4 SDS(float2 c, float2 gx, float2 gy) { return SAMPLE_TEXTURE2D_GRAD(_DSC_Detail, sampler_DSC_Detail, float2(c.x, 1.0 - c.y), gx, gy); }
            float3 DetailMul(float3 wsU, float3 nU, half4 det, float dist, float3 dX, float3 dY)
            {
                float3 wp = float3(wsU.x, wsU.y, -wsU.z), ng = normalize(float3(nU.x, nU.y, -nU.z));
                float3 Vv = normalize(float3(_WorldSpaceCameraPos.x - wsU.x, _WorldSpaceCameraPos.y - wsU.y, -(_WorldSpaceCameraPos.z - wsU.z)));
                float fpw = dist * _DSC_PXA / max(abs(dot(ng, Vv)), 0.25);
                float lod = 1.0 - smoothstep(0.035, 0.13, fpw);
                // uv 是世界坐标的线性函数：导数由分支外传进来的 ddx/ddy(ws) 线性换算（分支内不调 ddx）
                dX.z = -dX.z; dY.z = -dY.z;
                bool side = abs(ng.x) > abs(ng.z); float u = side ? -wp.z : wp.x, v = abs(ng.y) > 0.65 ? -wp.z : wp.y;
                float2 uvB = float2(u / 1.08, v / 0.544);
                float2 dBx = float2(side ? -dX.z : dX.x, abs(ng.y) > 0.65 ? -dX.z : dX.y) / float2(1.08, 0.544);
                float2 dBy = float2(side ? -dY.z : dY.x, abs(ng.y) > 0.65 ? -dY.z : dY.y) / float2(1.08, 0.544);
                bool rax = det.a > 2.5; float across = rax ? -wp.z : wp.x, along = rax ? wp.x : -wp.z;
                float2 uvR = float2(across / (0.28 * 12.0), along / (0.30 * 8.0));
                float2 dRx = float2(rax ? -dX.z : dX.x, rax ? dX.x : -dX.z) / float2(0.28 * 12.0, 0.30 * 8.0);
                float2 dRy = float2(rax ? -dY.z : dY.x, rax ? dY.x : -dY.z) / float2(0.28 * 12.0, 0.30 * 8.0);
                float2 gxB = dBx * 0.467, gyB = dBy * 0.467, gxR = dRx * 0.467, gyR = dRy * 0.467;
                float3 albedo; float jnt = 0.0, bv = 0.0; bool brick = det.a > 1.5 && det.a < 2.5;
                if (brick)
                {
                    float2 uv = lerp(0.033, 0.967, mirS(uvB));
                    albedo = SDS(float2(0.5, 0) + uv * 0.5, gxB, gyB).rgb;
                    float4 nr = SDS(float2(0, 0.5) + uv * 0.5, gxB, gyB);
                    albedo *= lerp(0.76, 1.0, smoothstep(0.05, 0.65, nr.a));
                    albedo *= 1.0 - 0.10 * (1.0 - max(0.0, nr.b * 2.0 - 1.0)) * lod;
                    if (abs(ng.y) < 0.3)
                    {
                        float rw = floor(v / 0.068), sx = u / 0.27 + 0.5 * modS(rw, 2.0), jw = 0.011, fw = max(fpw, 1e-4);
                        float dj = min(seamS(v, 0.068), seamS(sx, 1.0) * 0.27);
                        jnt = clamp((0.5 * (jw + fw) - dj) / fw, 0.0, min(jw, fw) / fw);
                        jnt = lerp(jnt, jw / 0.068, smoothstep(0.015, 0.04, fpw));
                        bv = (hS(float2(floor(sx), rw)) - 0.5) * (1.0 - smoothstep(0.02, 0.05, fpw));
                    }
                }
                else
                {
                    float2 uv = lerp(0.033, 0.967, mirS(uvR));
                    albedo = SDS(float2(0.5, 0.5) + uv * 0.5, gxR, gyR).rgb;
                    albedo *= 1.0 - (1.0 - smoothstep(0.003, 0.014, seamS(along, 0.30))) * 0.19 * lod;
                }
                float3 C = max(det.rgb, 0.02);
                float bk = _DSC_WX > 0.5 ? 0.55 * (1.0 - 0.8 * smoothstep(10.0, 30.0, dist)) : 1.0;   // 外销界画：砖纹减淡、远处更平
                bv *= bk;
                float3 ref = brick ? float3(0.454, 0.439, 0.404) : float3(0.310, 0.306, 0.285);
                float3 k = lerp(clamp(lerp(1.0, albedo / ref, (brick ? 0.45 : 1.0) * bk), 0.45, 1.8) * (1.0 + 0.16 * bv), float3(0.90, 0.90, 0.87) / C, jnt * 0.90);
                return lerp(1.0, k, 0.91);   // 水彩罩染（×0.96 混纸色、×0.95 提亮）把反差压到约 0.91
            }
            #endif
            // 外销界画·清晨校色：换底色 → 烘进去的影子压花青灰 → 假东南低光（受光暖、背光冷）→ 亮处旧纸色换新纸色
            float3 WxGrade(float3 col, half4 wx, float3 n, float3 ws, bool leaf)
            {
                float sd = 0.0;
                if (wx.a > 0.0) sd = 1.0 - smoothstep(0.66, 0.95, dot(col, float3(0.299, 0.587, 0.114)) / max(wx.a, 0.03));
                col *= wx.rgb;
                if (leaf)
                {
                    // 树叶：石绿 / 藤黄绿两档团叶（同网页 WC.x>4.25 那段）
                    float s = min(dot(col, float3(0.299, 0.587, 0.114)) / 0.32, 1.20);
                    float g = smoothstep(0.47, 0.53, 0.70 * vn2(float2(ws.x, -ws.z) * 0.55 + ws.y * 0.70 + 5.0) + 0.30 * saturate(n.y * 0.5 + 0.5));
                    col = lerp(float3(0.40, 0.50, 0.40) * s, float3(0.54, 0.60, 0.40) * s, g);
                }
                float ls = dot(col, float3(0.299, 0.587, 0.114));
                col = lerp(col, ls * 1.06 * float3(0.93, 0.98, 1.02), sd * 0.45);   // 阴影：去烘焙天光的蓝紫、提亮一点，偏青灰
                float ndl = dot(n, _DSC_WXL);
                col *= 1.0 + float3(0.16, 0.10, 0.02) * saturate(ndl) * (1.0 - sd);
                col = lerp(col, col * float3(0.95, 0.97, 1.0), 0.4 * saturate(-ndl));
                float hi = smoothstep(0.80, 0.95, dot(col, float3(0.299, 0.587, 0.114)));
                return col * lerp(1.0, float3(0.954, 0.930, 0.884), hi);
            }
            half4 frag(V i, bool ff : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 FC = i.cs.xy; float dist = length(i.ws - _WorldSpaceCameraPos);
                #if defined(_DSC_LEAF)
                #if defined(DSC_HMD)
                if (hh(floor(FC)) > saturate((dist - 0.6) / 1.4)) discard;
                #else
                if (_DSC_SOLID > 0.5) { if (hh(floor(FC)) > saturate((dist - 0.6) / 1.4)) discard; }
                #endif
                #endif
                #if defined(_BK_VTX)
                float4 c = ff ? i.cf : i.cb;
                #else
                float4 c = SAMPLE_TEXTURE2D(_BakeTex, sampler_BakeTex, i.uv);
                #endif
                float3 col = c.rgb;
                #if defined(_BK_DET) && !defined(_BK_VTX)
                float3 dX = ddx(i.ws), dY = ddy(i.ws);
                if (i.det.a > 0.5) col *= DetailMul(i.ws, i.n, i.det, dist, dX, dY);
                #endif
                if (_DSC_WX > 0.5)
                {
                    bool leaf = false;
                    #if defined(_DSC_LEAF)
                    leaf = true;
                    #endif
                    // 法线用屏幕导数（烘焙块大多没存法线），朝向相机那一侧
                    float3 nd = normalize(cross(ddx(i.ws), ddy(i.ws))); nd *= dot(nd, _WorldSpaceCameraPos - i.ws) < 0.0 ? -1.0 : 1.0;
                    col = WxGrade(col, i.wx, nd, i.ws, leaf);
                }
                // 网页 gr（屏幕颗粒）按烘焙时记下的斜率线性补回
                float gr = vn2(FC * 0.40) - 0.5 + 0.7 * (hh(floor(FC * 0.5)) - 0.5);
                col -= gr * saturate((c.a - 0.02) / 0.98) / 16.0;
                col = lerp(col, skyAt(i.cs, i.ws), smoothstep(_DSC_FD.x, _DSC_FD.y, dist) * _DSC_FD.z);
                #if !defined(DSC_HMD)
                if (_DSC_EDGEFADE > 0.001)
                {
                    float2 u = GetNormalizedScreenSpaceUV(i.cs) * 2.0 - 1.0; u.y *= u.y < 0.0 ? 1.12 : 0.92;
                    float r = length(u * float2(0.86, 1.0)) + 0.22 * (vn2(FC * 0.005 + 2.0) - 0.5) + 0.04 * (vn2(FC * 0.012 + 7.0) - 0.5);
                    col = lerp(col, _DSC_PAP, smoothstep(0.95, 1.05, r) * _DSC_EDGEFADE);
                }
                #endif
                return half4(SRGBToLinear(saturate(col)), 1);
            }
            ENDHLSL
        }
    }
}
