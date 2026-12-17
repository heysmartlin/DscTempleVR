// 墨线（网页 LP 程序的移植）：每条线段展开成屏幕上的带子；出头 + 端点抖动 + 两遍 + 毛笔粗细 + 断笔
// 顶点：position = 端点 a（世界），uv0.xyz = 端点 b（世界），uv1.xyz = (side, t, r)
Shader "DSC/InkLine"
{
    Properties
    {
        _IC ("Ink", Vector) = (0.30,0.30,0.33,0.62)
        _Seed ("Seed", Float) = 0
        _TA ("Tile alpha (-1 = normal line)", Float) = -1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Geometry+100" }
        Pass
        {
            Name "Ink"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _IC; float _Seed; float _TA;
            CBUFFER_END
            float3 _DSC_FD;
            float _DSC_LW, _DSC_MINW, _DSC_REF, _DSC_JIT, _DSC_OVR, _DSC_BR, _DSC_BRK;
            float _DSC_WX;   // 11-18 外销界画：墨色由冷灰改暖褐淡墨（网页 ink [.30,.30,.33,.62] → [.27,.24,.22,.58]）

            struct A { float4 pos:POSITION; float3 b:TEXCOORD0; float3 q:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs:SV_POSITION; float al:TEXCOORD0; float sd:TEXCOORD1; float hw0:TEXCOORD2; float lu:TEXCOORD3; float rr:TEXCOORD4; UNITY_VERTEX_OUTPUT_STEREO };
            float3 h3(float s) { return frac(sin(float3(s * 12.9898, s * 78.233, s * 37.719)) * 43758.5453) * 2.0 - 1.0; }

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float2 Vp = _ScreenParams.xy;
                float K = Vp.y * 0.5 * abs(UNITY_MATRIX_P._m11);     // = H/2 / tan(fov/2)（渲到 RT 时投影 y 会翻）
                float r = i.q.z; float3 a = i.pos.xyz, b = i.b;
                float4 ca = TransformWorldToHClip(a), cb = TransformWorldToHClip(b); float3 Aw = a, Bw = b;
                if (_DSC_OVR > 0.0 || _DSC_JIT > 0.0)
                {
                    float pa = K / max(ca.w, 0.05), pb = K / max(cb.w, 0.05); float3 d = b - a; float L = length(d); float3 u = d / max(L, 1e-5);
                    Aw = a - u * min(_DSC_OVR / pa * (0.3 + 0.7 * frac(r * 17.0 + _Seed)), 0.3 * L) + h3(r * 91.7 + _Seed) * _DSC_JIT / pa;
                    Bw = b + u * min(_DSC_OVR / pb * (0.3 + 0.7 * frac(r * 29.0 + _Seed)), 0.3 * L) + h3(r * 53.3 + _Seed + 3.1) * _DSC_JIT / pb;
                    ca = TransformWorldToHClip(Aw); cb = TransformWorldToHClip(Bw);
                }
                o.al = 0; o.sd = 0; o.hw0 = 0; o.lu = 0; o.rr = r;
                float nw = 0.05;
                if (ca.w < nw && cb.w < nw) { o.cs = float4(2, 2, 2, 1); return o; }
                if (ca.w < nw) ca = lerp(ca, cb, (nw - ca.w) / (cb.w - ca.w));
                if (cb.w < nw) cb = lerp(cb, ca, (nw - cb.w) / (ca.w - cb.w));
                float4 c = lerp(ca, cb, i.q.y);
                float2 dd = (cb.xy / cb.w - ca.xy / ca.w) * Vp; float dl = length(dd);
                float2 dir = dl > 1e-4 ? dd / dl : float2(1, 0); float2 nr = float2(-dir.y, dir.x);
                float pp = K / max(c.w, 0.05); float w = _DSC_LW * clamp(pp / _DSC_REF, _DSC_MINW, 1.0);
                if (_DSC_BR > 0.0) w *= lerp(1.0, (0.3 + 0.7 * pow(sin(3.14159 * i.q.y), 0.7)) * (0.7 + 0.6 * frac(r * 7.13)), _DSC_BR);
                float aa = 1.0; if (w < 1.0) { aa = w; w = 1.0; }
                float hw = 0.5 * w + 0.75; c.xy += nr * i.q.x * hw * 2.0 / Vp * c.w;
                o.sd = i.q.x * hw; o.hw0 = 0.5 * w; o.cs = c;
                float3 wp = lerp(Aw, Bw, i.q.y); o.lu = i.q.y * length(Bw - Aw);
                float fog = smoothstep(_DSC_FD.x, _DSC_FD.y, length(wp - _WorldSpaceCameraPos)) * _DSC_FD.z;
                float tf = _TA < 0.0 ? 1.0 : _TA * saturate((pp * 0.5 - 2.5) / 6.0);
                o.al = aa * (1.0 - fog) * tf * (_DSC_BR > 0.0 ? 0.8 + 0.2 * frac(r * 3.7) : 1.0);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float cov = saturate(i.hw0 + 0.5 - abs(i.sd)), k = 1.0;
                if (_DSC_BRK > 0.0)
                {
                    float u = i.lu * 0.9;
                    float h0 = frac(sin(floor(u) * 127.1 + i.rr * 311.7) * 43758.5453), h1 = frac(sin((floor(u) + 1.0) * 127.1 + i.rr * 311.7) * 43758.5453);
                    float n = lerp(h0, h1, smoothstep(0.0, 1.0, frac(u)));
                    if (n < _DSC_BRK) discard;
                    k = 0.55 + 0.45 * smoothstep(_DSC_BRK, _DSC_BRK + 0.35, n);
                }
                float4 ic = _DSC_WX > 0.5 ? _IC * float4(0.90, 0.80, 0.667, 0.935) : _IC;
                return half4(SRGBToLinear(ic.rgb), ic.a * i.al * cov * k);
            }
            ENDHLSL
        }
    }
}
