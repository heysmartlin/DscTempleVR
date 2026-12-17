// 周边街区的烘焙（只在编辑器里跑）：同 Hidden/DSC/ArchBake，另加"离中心越远越淡进纸色"
// （头显里雾只有 8%，街区边缘要在烘焙时就淡掉；地平线处天色 = 纸色，淡到头正好接上天）
Shader "Hidden/DSC/ArchBakeNb"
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
    }
    SubShader
    {
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _C; float _MID; float _TEX; float _RAX; float4 _PhotoMap; float4 _PhotoBox; float4 _PhotoRect;
        CBUFFER_END
        float4x4 _BK_SunM;          // 世界 → (u, v, 沿光线米数)
        float4 _BK_Sun;             // xy 阴影图像素数、z PCF 半径（米）、w 每米多少 uv
        float4 _BK_Pts;             // 点烘焙：x 宽 y 高 z 法线符号 w 顶点模式的 fpw
        float _BK_Flip;             // 1 = 光栅 y 朝下（D3D）
        float4 _BK_Fade;            // xy 中心（Unity 世界 x、z），z 开始淡、w 淡完（米）
        TEXTURE2D_FLOAT(_BK_SunTex);
        float2 BakeClip(float2 uv) { return float2(uv.x * 2.0 - 1.0, _BK_Flip > 0.5 ? 1.0 - uv.y * 2.0 : uv.y * 2.0 - 1.0); }
        ENDHLSL

        // 0：太阳深度（沿光线米数，取最小）
        Pass
        {
            Name "SunDepth"
            ZWrite Off ZTest Always Cull Off BlendOp Min Blend One One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex v
            #pragma fragment f
            struct V { float4 cs:SV_POSITION; float d:TEXCOORD0; };
            V v(float4 pos:POSITION) { V o; float3 l = mul(_BK_SunM, float4(pos.xyz, 1)).xyz; o.cs = float4(BakeClip(l.xy), 0.5, 1); o.d = l.z; return o; }
            float4 f(V i) : SV_Target { return i.d; }
            ENDHLSL
        }

        // 1：贴图模式（UV2 光栅），2：顶点模式（每顶点一个像素）
        Pass
        {
            Name "BakeUV"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vUV
            #pragma fragment fUV
            #include "ArchBakeShade.hlsl"
            struct A { float4 pos:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD1; };
            struct V { float4 cs:SV_POSITION; float3 ws:TEXCOORD0; float3 nw:TEXCOORD1; };
            V vUV(A i) { V o; o.ws = i.pos.xyz; o.nw = i.n; o.cs = float4(BakeClip(i.uv), 0.5, 1); return o; }
            float4 fUV(V i) : SV_Target
            {
                float fpw = max(max(length(ddx(i.ws)), length(ddy(i.ws))), 1e-4);
                float4 c = Shade(i.ws, normalize(i.nw), fpw, true);
                float fd = smoothstep(_BK_Fade.z, _BK_Fade.w, length(i.ws.xz - _BK_Fade.xy));
                return float4(lerp(c.rgb, _DSC_PAP, fd), lerp(c.a, 0.02, fd));
            }
            ENDHLSL
        }
        Pass
        {
            Name "BakeVtx"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vP
            #pragma fragment fP
            #include "ArchBakeShade.hlsl"
            struct A { float4 pos:POSITION; float3 n:NORMAL; uint id:SV_VertexID; };
            struct V { float4 cs:SV_POSITION; float3 ws:TEXCOORD0; float3 nw:TEXCOORD1; float psize:PSIZE; };
            V vP(A i)
            {
                V o; o.ws = i.pos.xyz; o.nw = i.n * _BK_Pts.z; o.psize = 1;
                float2 px = float2(i.id % (uint)_BK_Pts.x, i.id / (uint)_BK_Pts.x) + 0.5;
                o.cs = float4(BakeClip(px / _BK_Pts.xy), 0.5, 1); return o;
            }
            float4 fP(V i) : SV_Target { return Shade(i.ws, normalize(i.nw), _BK_Pts.w, false); }
            ENDHLSL
        }
    }
}
