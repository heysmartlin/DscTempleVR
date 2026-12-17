// 宗祠外景的立牌（竹丛）：白底画抠出来立着。贴图 rgb = 画的原色（gamma 色，按线性导入，透明处已用邻近颜色填满），a = 抠出的形。
// 不透明，按 a 镂空（边缘交给多重采样），写深度。
Shader "DSC/BackdropCut"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Cut-out (straight alpha, gamma, linear import)", 2D) = "white" {}
        _Wash ("Wash toward paper", Range(0, 1)) = 0.1
        _Cut ("Alpha cutoff", Range(0, 1)) = 0.4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="Geometry+50" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite On ZTest LEqual AlphaToMask On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Wash, _Cut;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float3 _DSC_SKYT, _DSC_SKYB, _DSC_PAP, _DSC_FD;
            float _DSC_EDGEFADE, _DSC_SKYMODE;

            struct A { float4 pos:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs:SV_POSITION; float3 ws:TEXCOORD0; float2 uv:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.pos.xyz); o.cs = TransformWorldToHClip(o.ws); o.uv = i.uv;
                return o;
            }
            float3 skyAt(float4 cs, float3 ws)
            {
                float t;
                if (_DSC_SKYMODE > 0.5) t = saturate(1.0 - normalize(ws - _WorldSpaceCameraPos).y / 0.35);
                else t = saturate((1.0 - GetNormalizedScreenSpaceUV(cs).y) / 0.62);
                return lerp(_DSC_SKYT, _DSC_SKYB, t);
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float a = saturate((c.a - _Cut) / max(fwidth(c.a), 0.0001) + 0.5);
                clip(a - 0.01);
                float3 col = lerp(c.rgb, _DSC_PAP, _Wash);
                float dist = length(i.ws - _WorldSpaceCameraPos);
                col = lerp(col, skyAt(i.cs, i.ws), smoothstep(_DSC_FD.x, _DSC_FD.y, dist) * _DSC_FD.z);
                if (_DSC_EDGEFADE > 0.001)
                {
                    float2 u = GetNormalizedScreenSpaceUV(i.cs) * 2.0 - 1.0; u.y *= u.y < 0.0 ? 1.12 : 0.92;
                    float r = length(u * float2(0.86, 1.0));
                    col = lerp(col, _DSC_PAP, smoothstep(0.95, 1.05, r) * _DSC_EDGEFADE);
                }
                return half4(SRGBToLinear(saturate(col)), a);
            }
            ENDHLSL
        }
    }
}
