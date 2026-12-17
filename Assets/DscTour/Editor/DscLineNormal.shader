// 12-13 线稿用：输出世界法线（nrm）或相机距离（dep，厘米编码进 RG）。只给 DscLineArt 截图用。
Shader "Hidden/DscLineNormal"
{
    Properties { _Mode ("Mode", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Mode;
            struct A { float4 pos : POSITION; float3 n : NORMAL; };
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 w : TEXCOORD1; };
            V vert(A a) { V o; o.w = TransformObjectToWorld(a.pos.xyz); o.pos = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(a.n); return o; }
            float4 frag(V i, bool ff : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.n); if (!ff) n = -n;
                if (_Mode < 0.5) return float4(n * 0.5 + 0.5, 1);
                if (_Mode > 1.5) { float hc = clamp((i.w.y + 10.0) * 100.0, 0, 65535.0); return float4(floor(hc / 256.0) / 255.0, fmod(hc, 256.0) / 255.0, 0.5, 1); }
                float dc = min(distance(i.w, _WorldSpaceCameraPos) * 100.0, 65535.0);
                return float4(floor(dc / 256.0) / 255.0, fmod(dc, 256.0) / 255.0, 0, 1);
            }
            ENDHLSL
        }
    }
}
