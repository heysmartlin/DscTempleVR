// 天色：网页是屏幕上下渐变（顶 SKYT → 下 62% 处 SKYB）。_DSC_SKYMODE=1 时改按视线高度角（VR 用，两眼一致）
Shader "DSC/SkyGrad"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float3 _DSC_SKYT, _DSC_SKYB; float _DSC_SKYMODE;
            struct A { float4 pos:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs:SV_POSITION; float3 dir:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.cs = TransformObjectToHClip(i.pos.xyz); o.dir = i.pos.xyz; return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t;
                if (_DSC_SKYMODE > 0.5) t = saturate(1.0 - normalize(i.dir).y / 0.35);
                else t = saturate((1.0 - GetNormalizedScreenSpaceUV(i.cs).y) / 0.62);
                return half4(SRGBToLinear(lerp(_DSC_SKYT, _DSC_SKYB, t)), 1);
            }
            ENDHLSL
        }
    }
}
