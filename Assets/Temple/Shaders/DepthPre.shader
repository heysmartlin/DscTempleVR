// 深度预渲染：先只写深度（不出颜色），正式着色每个像素只算一次（去重复绘制）
// 偏移比正式着色（Offset 1.5, 2）略深一点，正式着色的 LEqual 一定过、不会被自己挡掉
Shader "DSC/DepthPre"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "DepthPre"
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            Offset 1.6, 3
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs:SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.cs = TransformWorldToHClip(TransformObjectToWorld(i.pos.xyz)); return o;
            }
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
