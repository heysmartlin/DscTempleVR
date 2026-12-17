// ArchWC 片元里与视点无关的部分（烘焙用）。网页 GL 坐标：x 东、y 上、z 南
#ifndef DSC_ARCHBAKE_SHADE
#define DSC_ARCHBAKE_SHADE
TEXTURE2D(_DSC_Detail); SAMPLER(sampler_DSC_Detail);
TEXTURE2D(_DSC_Photo);  SAMPLER(sampler_DSC_Photo);
float3 _DSC_LD, _DSC_SUNC, _DSC_SKYC, _DSC_GNDC, _DSC_PAP;
float4 _DSC_SHD, _DSC_WC;
float _DSC_FLAT, _DSC_PTX, _DSC_SURF, _DSC_DETAILGAIN;
float _BK_DetRT;   // 1 = 贴图模式下砖/瓦细节不烘（运行时按真实像素足迹乘回，见 Baked.shader）

float mod_(float x, float y) { return x - y * floor(x / y); }
float2 mod_(float2 x, float y) { return x - y * floor(x / y); }
float hh(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float vn2(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(hh(i), hh(i + float2(1, 0)), f.x), lerp(hh(i + float2(0, 1)), hh(i + float2(1, 1)), f.x), f.y);
}
float seam(float x, float P) { float f = frac(x / P); return min(f, 1.0 - f) * P; }
float2 mirrorSurface(float2 p) { return 1.0 - abs(mod_(p, 2.0) - 1.0); }
float4 SD(float2 c, float2 gx, float2 gy) { return SAMPLE_TEXTURE2D_GRAD(_DSC_Detail, sampler_DSC_Detail, float2(c.x, 1.0 - c.y), gx, gy); }

// 太阳可见度：自渲的正交深度图，7×7 PCF（半径 _BK_Sun.z 米），法线外推 9 cm 同 ArchWC.lit
float SunVis(float3 wsU, float3 ngU)
{
    float3 l = mul(_BK_SunM, float4(wsU + ngU * 0.09, 1)).xyz;
    if (any(l.xy < 0.0) || any(l.xy > 1.0)) return 1.0;
    float r = _BK_Sun.z * _BK_Sun.w, s = 0.0;
    [loop] for (int y = -3; y <= 3; y++)
        [loop] for (int x = -3; x <= 3; x++)
        {
            int2 p = (int2)clamp((l.xy + float2(x, y) * (r / 3.0)) * _BK_Sun.xy, 0, _BK_Sun.xy - 1);
            s += l.z - 0.02 > LOAD_TEXTURE2D(_BK_SunTex, p).r ? 0.0 : 1.0;
        }
    return s / 49.0;
}

// 返回 (水彩色（gamma，雾前）, 0.02 + 0.98 × 颗粒幅度)
float4 Shade(float3 wsU, float3 nU, float fpw, bool uvMode)
{
    float3 wp = float3(wsU.x, wsU.y, -wsU.z);
    float3 nn = float3(nU.x, nU.y, -nU.z); float3 ng = nn;
    float3 LD = _DSC_LD; float4 C = _C; float4 SHD = _DSC_SHD; float4 WC = _DSC_WC;
    float MID = _MID, TEX = _TEX, PTX = _DSC_PTX, SURF = _DSC_SURF;
    float3 col = C.rgb; bool lf = TEX > 0.5 && TEX < 1.5;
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
    if (PTX > 0.0 && !(SURF > 0.5 && MID > 0.5 && MID < 2.5))
    {
        if (MID > 2.5 && MID < 3.5 && nn.y > 0.9)
        {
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
    if (SURF > 0.5 && _DSC_DETAILGAIN > 0.5 && MID > 0.5 && MID < 2.5 && !(uvMode && _BK_DetRT > 0.5))
    {
        float lod = 1.0 - smoothstep(0.035, 0.13, fpw); float3 albedo; nn = ng; float jnt = 0.0, bv = 0.0;
        if (MID > 1.5)
        {
            bool side = abs(ng.x) > abs(ng.z); float u = side ? -wp.z : wp.x;
            float v = abs(ng.y) > 0.65 ? -wp.z : wp.y;
            float3 tangent = side ? float3(0, 0, -1) : float3(1, 0, 0);
            float2 uv = float2(u / 1.08, v / 0.544);
            float2 gx = uvMode ? ddx(uv) * 0.467 : 0, gy = uvMode ? ddy(uv) * 0.467 : 0;
            float2 reflectNormal = 1.0 - 2.0 * mod_(floor(uv), 2.0);
            uv = lerp(0.033, 0.967, mirrorSurface(uv));
            albedo = SD(float2(0.5, 0) + uv * 0.5, gx, gy).rgb;
            float4 nr = SD(float2(0, 0.5) + uv * 0.5, gx, gy); float3 bump = nr.rgb * 2.0 - 1.0;
            bump.xy *= reflectNormal;
            nn = normalize(lerp(ng, ng * max(0.2, bump.z) + tangent * bump.x + float3(0, 1, 0) * bump.y, lod * 0.78));
            albedo *= lerp(0.76, 1.0, smoothstep(0.05, 0.65, nr.a));
            albedo *= 1.0 - 0.10 * (1.0 - max(0.0, bump.z)) * lod;
            if (abs(ng.y) < 0.3)
            {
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
            float2 gx = uvMode ? ddx(uv0) * 0.467 : 0, gy = uvMode ? ddy(uv0) * 0.467 : 0;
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
        col = uvMode ? SAMPLE_TEXTURE2D(_DSC_Photo, sampler_DSC_Photo, float2(pc.x, 1.0 - pc.y)).rgb
                     : SAMPLE_TEXTURE2D_LOD(_DSC_Photo, sampler_DSC_Photo, float2(pc.x, 1.0 - pc.y), 0).rgb;
    }
    float3 lin = pow(max(col, 1e-6), 2.2);
    float sunT = max(dot(nn, LD), 0.0), sh = 1.0;
    if (SHD.x > 0.0 && dot(ng, LD) > 0.0) sh = SunVis(wsU, float3(ng.x, ng.y, -ng.z));
    float vis = SHD.y > 0.5 && SHD.y < 1.5 ? 1.0 : lerp(1.0, sh, SHD.x);
    float3 L = _DSC_SUNC * sunT * vis + lerp(_DSC_GNDC, _DSC_SKYC, nn.y * 0.5 + 0.5);
    L = lerp(L, 1.0, _DSC_FLAT);
    if (SHD.z > 0.0 && abs(nn.y) < 0.5) L *= 1.0 - SHD.z * (1.0 - smoothstep(-0.35, 1.3, wp.y));
    float lv = dot(L, 0.3333);
    if (photo && _PhotoMap.y < 0.5) L = lerp(0.82, L, 0.25);
    col = pow(max(lin * L, 1e-6), 1.0 / 2.2);
    float gA = 0.0;
    if (WC.x > 0.5 && C.a > 0.5)
    {
        col = lerp(col, col * float3(0.78, 0.86, 1.06) + float3(0.0, 0.01, 0.03), saturate((1.0 - lv) * 1.6) * WC.z);
        if (WC.x > 3.5)
        {   // 屏幕颗粒 gr 在运行时按 dcol/dgr ≈ −gA/16 线性补回（这里取 gr = 0）
            float pd = vn2(wp.xz * 0.26 + wp.y * 0.38) + 0.5 * vn2(wp.xz * 0.90 - wp.y * 0.7 + 9.0) - 0.75;
            float3 w = lerp(_DSC_PAP, col, (MID > 0.5 && MID < 2.5) ? 0.96 : 0.90);
            float3 w0 = w;
            float d = 1.0 + WC.y * (0.55 * pd);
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
            // 颗粒斜率：dw/dgr = −0.5·WC.y·w0(1−w0)，再乘后面两步的 0.95 和 (1 − wm·WC.w)
            gA = saturate(16.0 * 0.5 * WC.y * dot(w0 * (1.0 - w0), 0.3333) * 0.95 * (1.0 - wm * WC.w));
        }
    }
    return float4(saturate(col), 0.02 + 0.98 * gA);
}
#endif
