// 人物头部（脸/眼球/口腔）：贴图原色；_Lit = 1 时按衣服同一套全局光（_DSC_LD/_DSC_SUNC/_DSC_SKYC/_DSC_GNDC）受光，和身上皮肤一个光照模型
// 顶点色：R = 描边权重（只 Ink pass 用）  G = 烘焙遮蔽（帽檐压在额头上的影子）  B = 剃发头皮遮罩（贴图里头皮那圈灰白硬边换成头皮色、软过渡）
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_Closed); SAMPLER(sampler_Closed);
CBUFFER_START(UnityPerMaterial)
    float4 _Color, _InkColor, _Scalp; float _Blink, _UseTex, _OutlineW, _Lit, _Key, _Amb, _AOK;
CBUFFER_END
float3 _DSC_LD, _DSC_SUNC, _DSC_SKYC, _DSC_GNDC;
struct A { float4 pos:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; half4 col:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
// centroid：MSAA 下像素中心落在细长三角外面时属性会外插到很远（UV 跑到头发区）→ 远看成黑点线；centroid 把采样点夹回三角内
struct V { float4 cs:SV_POSITION; centroid float2 uv:TEXCOORD0; float3 ws:TEXCOORD1; centroid float3 wn:TEXCOORD2; centroid half4 col:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
V vertMain(A i)
{
    V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.ws = TransformObjectToWorld(i.pos.xyz); o.wn = TransformObjectToWorldNormal(i.n);
    o.cs = TransformWorldToHClip(o.ws); o.uv = i.uv; o.col = i.col; return o;
}
half4 fragMain(V i, bool ff : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    half3 a = _Color.rgb;
    if (_UseTex > 0.5)
    {
        // 限 mip：脸上缝合处有极细的三角，远看投影面积≈0 → UV 导数爆大 → 取到最低一级 mip（整张图平均成暗灰）→ 黑点线
        float2 dx = ddx(i.uv), dy = ddy(i.uv);
        float s = min(1, (8.0 / 2048) / max(max(length(dx), length(dy)), 1e-8));   // 最多到 mip 3
        dx *= s; dy *= s;
        a = SAMPLE_TEXTURE2D_GRAD(_MainTex, sampler_MainTex, i.uv, dx, dy).rgb;
        if (_Blink > 0.001) a = lerp(a, SAMPLE_TEXTURE2D_GRAD(_Closed, sampler_Closed, i.uv, dx, dy).rgb, _Blink);
        a = lerp(a, _Scalp.rgb, saturate(i.col.b) * _Scalp.a);
    }
    if (_Lit < 0.5) return half4(a, 1);
    // 皮肤：和 CharCloth 皮肤行同参数（包裹漫反射 .45、弱高光、轻绒光）
    float3 N = normalize(i.wn) * ((ff || _Scalp.a > .5) ? 1 : -1);   // 脸是闭合网格：远看时细长三角偶尔被判成背面 → 翻法线变黑点线，脸一律用外法线
    float3 Vd = normalize(GetWorldSpaceViewDir(i.ws));
    float3 L = float3(_DSC_LD.x, _DSC_LD.y, -_DSC_LD.z); L = dot(L, L) > .01 ? normalize(L) : normalize(float3(.3, .8, -.5));
    float3 sunC = dot(_DSC_SUNC, _DSC_SUNC) > .01 ? _DSC_SUNC : float3(1.05, 1.01, .94);
    float3 sky = dot(_DSC_SKYC, _DSC_SKYC) > .01 ? _DSC_SKYC : float3(.50, .53, .58);
    float3 gnd = dot(_DSC_GNDC, _DSC_GNDC) > .01 ? _DSC_GNDC : float3(.44, .42, .39);
    float ao = lerp(1, i.col.g, _AOK);
    float ndl = dot(N, L), wr = .45;
    float diff = saturate((ndl + wr) / (1 + wr));
    float3 hemi = lerp(gnd, sky, N.y * .5 + .5);
    float3 H = normalize(L + Vd); float nh = saturate(dot(N, H)), nv = saturate(dot(N, Vd));
    float spec = .03 * 14 * .125 * pow(nh, 12) * saturate(ndl * 3);
    float fuzz = .08 * pow(1 - nv, 2.5) * (.3 + .7 * saturate(ndl + .4));
    float3 col = a * (hemi * _Amb * ao + sunC * _Key * diff * sqrt(ao));
    col += sunC * spec * ao + lerp(a, sky, .35) * fuzz * ao * (1 + _Amb * .3);
    return half4(col, 1);
}
V vertInk(A i)
{
    V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 ws = TransformObjectToWorld(i.pos.xyz), wn = normalize(TransformObjectToWorldNormal(i.n));
    o.cs = TransformWorldToHClip(ws + wn * (_OutlineW * i.col.r)); o.uv = i.uv; o.ws = ws; o.wn = wn; o.col = i.col; return o;
}
half4 fragInk(V i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return half4(_InkColor.rgb, 1); }
