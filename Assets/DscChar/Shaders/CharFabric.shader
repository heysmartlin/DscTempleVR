// 世昌 31 岁（从白模重做版）身体 + 帽辫鞋袜扣：布料不贴原画，颜色和布纹按分区号现算。光向/光色和脸、建筑水彩同一套全局参数（_DSC_LD/_DSC_SUNC/_DSC_SKYC/_DSC_GNDC）
// 网格数据（Blender g_export.py 写的）：UV0 = 布面展开（单位米）  UV1 = (分区号, 鞋底纳线坐标)  UV2 = (静止位置 x, z)  UV3 = (静止位置 y, 0)  顶点色 G = 烘的遮蔽
// 分区号：0 皮肤 1 马褂 2 马褂里 3 立领 4 长袍 5 长袍袖(无暗花) 6 袍里 7 袍侧纽 8 白袜 9 鞋面 10 鞋底 11 帽 12 帽结 13 头发辫子 14 辫绳 15 扣襻 16 铜扣
// 布料感（不要橡胶感）：高光宽而弱、掠射角绒光提亮、轻微染色不均；马褂每 4.6 cm 一道绗缝线（线两边压下去、线间微鼓）；长袍暗花只在身上，花比地略深略亮
Shader "DSC/CharFabric"
{
    Properties
    {
        _Key ("太阳强度", Float) = 0.85
        _Amb ("天光强度", Float) = 1.15
        _AOK ("遮蔽强度", Range(0, 1)) = 0.85
        [NoScaleOffset] _Damask ("长袍暗花（黑地白花，平铺）", 2D) = "black" {}
        _DamaskSize ("暗花一个循环（米）", Float) = 0.40
        _DamaskK ("暗花强度", Range(0, 1)) = 1
        _Quilt ("绗缝起伏强度", Range(0, 2)) = 1
        _Mottle ("染色不均强度", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Main"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Damask); SAMPLER(sampler_Damask);
            CBUFFER_START(UnityPerMaterial)
                float _Key, _Amb, _AOK, _DamaskSize, _DamaskK, _Quilt, _Mottle;
            CBUFFER_END
            float3 _DSC_LD, _DSC_SUNC, _DSC_SKYC, _DSC_GNDC;
            struct A { float4 pos:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float2 mid:TEXCOORD1; float2 pxz:TEXCOORD2; float2 pys:TEXCOORD3; half4 col:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs:SV_POSITION; float3 ws:TEXCOORD0; float3 wn:TEXCOORD1; float2 uv:TEXCOORD2; float2 mid:TEXCOORD3; float3 rp:TEXCOORD4; half ao:TEXCOORD5; float rh:TEXCOORD6; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.pos.xyz); o.wn = TransformObjectToWorldNormal(i.n); o.cs = TransformWorldToHClip(o.ws);
                o.uv = i.uv; o.mid = i.mid; o.rp = float3(i.pxz.x, i.pys.x, i.pxz.y); o.ao = i.col.g; o.rh = i.pys.y; return o;
            }
            #define NID 17
            // 底色（线性空间，= Blender 版 e_look.py 里的 sRGB 色号换算）
            static const float3 COL[NID] = {
                float3(0.7011, 0.4179, 0.2502),  // 0 皮肤 #daad89（从脸颊上量的）
                float3(0.0561, 0.0284, 0.0513),  // 1 马褂 #432f40
                float3(0.0309, 0.0156, 0.0282),  // 2 马褂里
                float3(0.0561, 0.0284, 0.0513),  // 3 立领
                float3(0.2270, 0.1714, 0.1274),  // 4 长袍 #837364
                float3(0.2270, 0.1714, 0.1274),  // 5 长袍袖
                float3(0.1362, 0.1029, 0.0765),  // 6 袍里
                float3(0.0423, 0.0296, 0.0222),  // 7 袍侧纽 #3a3029
                float3(0.8228, 0.7913, 0.7758),  // 8 白袜 #eae6e4
                float3(0.0194, 0.0194, 0.0194),  // 9 鞋面 #262626
                float3(0.8632, 0.8388, 0.7913),  // 10 鞋底 #efece6
                float3(0.0123, 0.0116, 0.0137),  // 11 帽 #1d1c1f
                float3(0.3225, 0.0225, 0.0155),  // 12 帽结 #9c2a22
                float3(0.0230, 0.0205, 0.0185),  // 13 头发辫子（深浅两色的中间值，下面按发丝方向再分）
                float3(0.0144, 0.0116, 0.0116),  // 14 辫绳 #201c1c
                float3(0.0437, 0.0203, 0.0395),  // 15 扣襻 #3b2738
                float3(0.3916, 0.2307, 0.0561) };// 16 铜扣 #a88443
            // 每区：x 包裹漫反射  y 高光指数  z 高光强度  w 掠射绒光
            static const float4 MP[NID] = {
                float4(.45, 12, .030, .08),  // 皮肤（和脸同参数）
                float4(.32,  4, .015, .45),  // 马褂：绒面厚料，几乎没有镜面，绒光重
                float4(.30,  4, .010, .20),
                float4(.32,  4, .015, .45),
                float4(.35,  8, .030, .30),  // 长袍：纺绸，光泽散开
                float4(.35,  8, .030, .30),
                float4(.35,  4, .010, .15),
                float4(.30,  5, .015, .30),
                float4(.35,  3, .010, .30),  // 白布袜
                float4(.28,  4, .012, .30),  // 布鞋面
                float4(.35,  3, .010, .20),  // 千层底
                float4(.30,  6, .025, .35),  // 帽：哑光黑缎（绒光为主，不反亮）
                float4(.35,  4, .020, .30),  // 帽结：绒线
                float4(.20, 30, .120, .15),  // 头发辫子
                float4(.30,  5, .015, .30),
                float4(.30,  5, .015, .30),
                float4(.10, 60, 1.00, .00) };// 铜扣
            // 染色不均的幅度（0 = 这个区不做）
            static const float MOT[NID] = { 0, .05, .05, .05, .035, .035, .05, .05, .03, .05, 0, .04, .03, 0, .05, .05, .06 };
            float hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), f.x), lerp(hash21(i + float2(0, 1)), hash21(i + 1), f.x), f.y);
            }
            float hash31(float3 p) { p = frac(p * float3(.1031, .1030, .0973)); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
            float vnoise3(float3 p)
            {
                float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                float a = lerp(lerp(hash31(i), hash31(i + float3(1, 0, 0)), f.x), lerp(hash31(i + float3(0, 1, 0)), hash31(i + float3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(hash31(i + float3(0, 0, 1)), hash31(i + float3(1, 0, 1)), f.x), lerp(hash31(i + float3(0, 1, 1)), hash31(i + float3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }
            // 细线（半宽 w 米）到线心距离 d：近看软边，远看按覆盖率变淡，不闪。fw = d 的屏幕导数（在分支外面算好传进来）
            float lineAA(float d, float w, float soft, float fw)
            {
                float aa = max(fw, 1e-6), t = max(aa, soft);
                return (1 - smoothstep(w - t * .5, w + t * .5, d)) * min(1, 2 * w / aa);
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                int id = clamp((int)round(i.mid.x), 0, NID - 1);
                float3 alb = COL[id]; float4 mp = MP[id];
                float3 N = normalize(i.wn);
                // 屏幕导数一律在这里（所有分支外面）算：放在 if 里，分支边界上那一列像素拿到的导数是废值，会算出 NaN（一条 1 像素的黑线）
                float3 dpx = ddx(i.ws), dpy = ddy(i.ws); float2 uvx = ddx(i.uv), uvy = ddy(i.uv);
                float fwu = abs(uvx.x) + abs(uvy.x), fwv = abs(uvx.y) + abs(uvy.y), fws = fwidth(i.mid.y);
                // 染色不均：约 14 cm、2 cm 两层（跟着静止位置走，动作时不滑）
                float n1 = vnoise3(i.rp * 7 + 3.1), n2 = vnoise3(i.rp * 55 + 11.7);
                float m = MOT[id] * _Mottle;
                float val = 1 - 1.5 * m + n1 * 2 * m + n2 * m;
                if (id == 0) val = .97 + .06 * vnoise3(i.rp * 30);
                if (id == 1)
                {   // 马褂绗缝：竖线每 4.6 cm 一道；门襟边上（对襟中线两侧 2 cm、身前）不加线
                    const float sp = .046; float u = i.uv.x, k = u / sp, q = k - round(k), d = abs(q) * sp, sq = q < 0 ? -1.0 : 1.0;
                    float qm = (abs(u) < .02 && i.rp.y < -.03) ? 0.0 : 1.0;
                    // 线两边压下去、线间微鼓：按高度函数的斜率偏法线。h(d) = smoothstep(0, 4.5mm)·1.6mm + sin(πd/sp)·0.5mm
                    float t = saturate(d / .0045), dh = 6 * t * (1 - t) / .0045 * .0016 + .0005 * (PI / sp) * cos(d * PI / sp);
                    float ddxd = sq * uvx.x, ddyd = sq * uvy.x;
                    float3 r1 = cross(dpy, N), r2 = cross(N, dpx); float det = dot(dpx, r1);
                    float fade = saturate(.0045 / (1.5 * max(fwu, 1e-6)));        // 压痕窄于 1.5 像素就淡掉
                    float3 sg = (r1 * ddxd + r2 * ddyd) * (sign(det) * dh * _Quilt * fade * qm);
                    float3 Nq = abs(det) * N - sg; float l2 = dot(Nq, Nq);
                    if (l2 > 1e-30) N = Nq * rsqrt(l2);
                    alb = lerp(alb, float3(0.0361, 0.0177, 0.0327), .9 * qm * lineAA(d, .00095, .0009, fwu));
                }
                float pat = 0;
                if (id == 4)
                {   // 长袍暗花：花比地略深，光泽更聚一点
                    pat = SAMPLE_TEXTURE2D_GRAD(_Damask, sampler_Damask, i.uv / _DamaskSize, uvx / _DamaskSize, uvy / _DamaskSize).r * _DamaskK;
                    alb = lerp(alb, float3(0.1559, 0.1170, 0.0865), pat);
                    mp = lerp(mp, float4(.35, 16, .075, .30), pat);
                }
                if (id == 10)
                {   // 千层底：三道纳线
                    const float ssp = .006; float s = i.mid.y, d = abs(s - round(s)) * ssp;
                    alb = lerp(alb, float3(0.2542, 0.2270, 0.1878), .55 * lineAA(d, .0007, .0008, fws * ssp));
                }
                if (id == 11)
                {   // 瓜皮帽：六瓣缝线（方位 -π/2+kπ/3，线宽按离帽轴水平半径 rh 折成米）+ 帽箍上沿一道线。uv.x = (方位+π)·0.095，uv.y = 离帽沿弧长（米）
                    const float BH = .016, SEG = PI / 3; float a = i.uv.x / .095 - PI * .5, q = a / SEG;
                    float ds = abs(q - round(q)) * SEG * i.rh, fwd = fwu / .095 * i.rh;
                    float up = smoothstep(BH + .002, BH + .005, i.uv.y), db = abs(i.uv.y - (BH + .0012));
                    float ln = max(lineAA(ds, .00055, .0005, fwd) * up, lineAA(db, .00055, .0005, fwv));
                    alb = lerp(alb, float3(.0034, .0031, .0037), .55 * ln);
                }
                if (id == 13) alb = lerp(float3(.012, .011, .010), float3(.034, .030, .027), vnoise(float2(i.uv.x * 50, i.uv.y * 14)));
                alb *= val;

                float3 Vd = normalize(GetWorldSpaceViewDir(i.ws));
                float3 L = float3(_DSC_LD.x, _DSC_LD.y, -_DSC_LD.z); L = dot(L, L) > .01 ? normalize(L) : normalize(float3(.3, .8, -.5));
                float3 sunC = dot(_DSC_SUNC, _DSC_SUNC) > .01 ? _DSC_SUNC : float3(1.05, 1.01, .94);
                float3 sky = dot(_DSC_SKYC, _DSC_SKYC) > .01 ? _DSC_SKYC : float3(.50, .53, .58);
                float3 gnd = dot(_DSC_GNDC, _DSC_GNDC) > .01 ? _DSC_GNDC : float3(.44, .42, .39);
                float ao = lerp(1, i.ao, _AOK);
                float ndl = dot(N, L), wr = mp.x;
                float diff = saturate((ndl + wr) / (1 + wr));
                float3 hemi = lerp(gnd, sky, N.y * .5 + .5);
                float3 H = normalize(L + Vd); float nh = saturate(dot(N, H)), nv = saturate(dot(N, Vd));
                float spec = mp.z * (mp.y + 2) * .125 * pow(nh, mp.y) * saturate(ndl * 3);
                // 绒光（布面纤维在掠射角散射）：轮廓变亮而不是变暗，这是布和橡胶最大的区别
                float fuzz = mp.w * pow(1 - nv, 2.5) * (.3 + .7 * saturate(ndl + .4));
                float3 col = alb * (hemi * _Amb * ao + sunC * _Key * diff * sqrt(ao));
                float3 specC = id == 16 ? alb : (id == 0 ? float3(1, 1, 1) : lerp(float3(1, 1, 1), alb / max(max(alb.r, alb.g), max(alb.b, .05)), .35));
                col += specC * sunC * spec * ao + lerp(alb, sky, .35) * fuzz * ao * (1 + _Amb * .3);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
