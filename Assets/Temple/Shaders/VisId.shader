// 站位可见面预计算（只在编辑器里用）
// pass 0 三角形编号（验证 / 标定用，逐像素取最近的一个面）
// pass 1 深度：r = 按正式着色器的 Offset 往后推过的深度（clip.w），g = 没推的
//        正式画面里所有面都带 Offset 1.5, 2（同网页 polygonOffset）：斜着看的面被往后推得多，紧贴在它后面的面会露出来，这里照样算进去。
//        _OffF = 1.5 × 本幅每弧度像素数 ÷ 头显每弧度像素数（斜率按像素算，分辨率不同要换算）
// pass 2 / 3 轮廓内缩（横 / 竖）：眼睛挪 _VisEps 米，遮挡物的轮廓在画面上最多移动 _VisEps × 每弧度像素 ÷ 距离 个像素，
//        这个范围里只要有更远的东西，就按更远的算（眼睛稍微挪一点就露出来的面也算看得见）
// pass 4 登记面：保守光栅化，面只要碰到像素、且不比该处（内缩后的）最前面的面深，就在 _VisMark 里记 1（一个像素可以登记很多个面）
// pass 5 登记墨线：每段撑成屏幕上的一条带子（线宽 + 出头），同样登记
// _Near > 0：离眼 _Near 米内的像素不画（近处树叶是镂空的，不算遮挡）
Shader "Hidden/DSC/VisId"
{
    Properties { _Cull ("Cull", Float) = 0  _Near ("Near", Float) = 0  _OffF ("OffF", Float) = 0 }
    SubShader
    {
        Pass
        {
            Cull [_Cull] ZWrite On ZTest LEqual Offset [_OffF], 2
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4x4 _StatVP; float3 _StatEye; float _Near;
            struct A { float4 v : POSITION; float4 c : COLOR; };
            struct V { float4 pos : SV_POSITION; nointerpolation float4 c : COLOR0; float3 ws : TEXCOORD0; };
            V vert(A a) { V o; o.pos = mul(_StatVP, float4(a.v.xyz, 1)); o.c = a.c; o.ws = a.v.xyz; return o; }
            float4 frag(V i) : SV_Target { if (_Near > 0.0 && distance(i.ws, _StatEye) < _Near) discard; return i.c; }
            ENDHLSL
        }
        Pass
        {
            Cull [_Cull] ZWrite On ZTest LEqual Offset [_OffF], 2
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4x4 _StatVP; float3 _StatEye; float _Near; float _OffF;
            struct A { float4 v : POSITION; };
            struct V { float4 pos : SV_POSITION; float d : TEXCOORD0; float3 ws : TEXCOORD1; };
            V vert(A a) { V o; o.pos = mul(_StatVP, float4(a.v.xyz, 1)); o.d = o.pos.w; o.ws = a.v.xyz; return o; }
            float4 frag(V i) : SV_Target
            {
                if (_Near > 0.0 && distance(i.ws, _StatEye) < _Near) discard;
                float g = length(float2(ddx(i.d), ddy(i.d)));
                float wp = i.d / (1.0 - min(0.9, _OffF * g / max(i.d, 1e-4)));
                return float4(wp, i.d, 0, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vfs
            #pragma fragment frag
            Texture2D<float4> _VisSrc; Texture2D<float4> _VisD0; float _VisEps, _VisF, _VisHalf;
            float4 vfs(uint id : SV_VertexID) : SV_POSITION { return float4(float((id << 1) & 2) * 2.0 - 1.0, float(id & 2) * 2.0 - 1.0, 0.5, 1.0); }
            float4 frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 q = int2(pos.xy); float2 c = float2(q) + 0.5 - _VisHalf;
                int r = (int)clamp(ceil(_VisEps * sqrt(_VisF * _VisF + dot(c, c)) / max(_VisD0.Load(int3(q, 0)).g, 0.01)) + 2.0, 2.0, 128.0);
                float m = _VisSrc.Load(int3(q, 0)).r;
                [loop] for (int d = 1; d <= r; d++) m = max(m, max(_VisSrc.Load(int3(q.x + d, q.y, 0)).r, _VisSrc.Load(int3(q.x - d, q.y, 0)).r));
                return float4(m, 0, 0, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vfs
            #pragma fragment frag
            Texture2D<float4> _VisSrc; Texture2D<float4> _VisD0; float _VisEps, _VisF, _VisHalf;
            float4 vfs(uint id : SV_VertexID) : SV_POSITION { return float4(float((id << 1) & 2) * 2.0 - 1.0, float(id & 2) * 2.0 - 1.0, 0.5, 1.0); }
            float4 frag(float4 pos : SV_POSITION) : SV_Target
            {
                int2 q = int2(pos.xy); float2 c = float2(q) + 0.5 - _VisHalf;
                int r = (int)clamp(ceil(_VisEps * sqrt(_VisF * _VisF + dot(c, c)) / max(_VisD0.Load(int3(q, 0)).g, 0.01)) + 2.0, 2.0, 128.0);
                float m = _VisSrc.Load(int3(q, 0)).r;
                [loop] for (int d = 1; d <= r; d++) m = max(m, max(_VisSrc.Load(int3(q.x, q.y + d, 0)).r, _VisSrc.Load(int3(q.x, q.y - d, 0)).r));
                return float4(m, 0, 0, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always ColorMask 0 Conservative True
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            float4x4 _StatVP;
            Texture2D<float4> _VisDMax;
            RWStructuredBuffer<uint> _VisMark : register(u1);
            struct A { float4 v : POSITION; float4 c : COLOR; };
            struct V { float4 pos : SV_POSITION; nointerpolation float4 c : COLOR0; float d : TEXCOORD0; };
            V vert(A a) { V o; o.pos = mul(_StatVP, float4(a.v.xyz, 1)); o.c = a.c; o.d = o.pos.w; return o; }
            float4 frag(V i) : SV_Target
            {
                float D = _VisDMax.Load(int3(int2(i.pos.xy), 0)).r;
                // 保守光栅化时像素中心可能在面外：取这个面在本像素范围内最近的深度；算不出来（NaN）也登记
                float g = 0.5 * (abs(ddx(i.d)) + abs(ddy(i.d)));
                if (!(i.d - g > D * 1.004 + 0.02))
                {
                    uint3 b = (uint3)round(saturate(i.c.rgb) * 255.0);
                    _VisMark[b.r | (b.g << 8) | (b.b << 16)] = 1;
                }
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always ColorMask 0 Conservative True
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            float4x4 _StatVP; float _VisHalf;
            Texture2D<float4> _VisDMax;
            RWStructuredBuffer<uint> _VisMark : register(u1);
            struct A { float4 v : POSITION; float3 b : TEXCOORD0; float2 q : TEXCOORD1; float4 c : COLOR; };
            struct V { float4 pos : SV_POSITION; nointerpolation float4 c : COLOR0; float d : TEXCOORD0; };
            V vert(A a)
            {
                V o; o.c = a.c; o.d = 1.0;
                float4 ca = mul(_StatVP, float4(a.v.xyz, 1)), cb = mul(_StatVP, float4(a.b, 1));
                const float nw = 0.06;
                if (ca.w < nw && cb.w < nw) { o.pos = float4(2, 2, 2, 1); return o; }
                if (ca.w < nw) ca = lerp(cb, ca, (cb.w - nw) / (cb.w - ca.w));
                else if (cb.w < nw) cb = lerp(ca, cb, (ca.w - nw) / (ca.w - cb.w));
                float2 sa = ca.xy / ca.w * _VisHalf, sb = cb.xy / cb.w * _VisHalf;
                float2 dir = sb - sa; float len = length(dir); dir = len > 1e-4 ? dir / len : float2(1, 0);
                float2 nrm = float2(-dir.y, dir.x);
                float4 c = a.q.y < 0.5 ? ca : cb;
                // 带子：两侧各 5 像素（线宽 + 抖动），两头各出 10 像素（出头）
                float2 off = nrm * a.q.x * 5.0 + dir * (a.q.y < 0.5 ? -10.0 : 10.0);
                c.xy += off / _VisHalf * c.w;
                o.pos = c; o.d = c.w; return o;
            }
            float4 frag(V i) : SV_Target
            {
                float D = _VisDMax.Load(int3(int2(i.pos.xy), 0)).r;
                float g = 0.5 * (abs(ddx(i.d)) + abs(ddy(i.d)));
                if (!(i.d - g > D * 1.01 + 0.05))
                {
                    uint3 b = (uint3)round(saturate(i.c.rgb) * 255.0);
                    _VisMark[b.r | (b.g << 8) | (b.b << 16)] = 1;
                }
                return 0;
            }
            ENDHLSL
        }
    }
}
