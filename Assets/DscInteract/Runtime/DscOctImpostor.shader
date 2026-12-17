// 12-16 头显预览：半球八面体替身（hemi-octahedral impostor）。参考 Ryan Brucks 2018 Octahedral Impostors 的做法自写：
//   烘焙时从上半球 G×G 个方向拍物体（DscImpostorBake），运行时按视线方向取最近 4 格双线性混合，贴在朝向相机的方片上。
//   光照烘进颜色（就地拍，带房间灯光）；alpha 剪裁；支持单通道实例化立体（PICO）。
Shader "Dsc/OctImpostor"
{
    Properties
    {
        _Atlas ("Atlas", 2D) = "white" {}
        _Grid ("Grid", Float) = 8
        _Cutoff ("Cutoff", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" "IgnoreProjector"="True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Atlas); SAMPLER(sampler_Atlas);
            CBUFFER_START(UnityPerMaterial)
                float4 _Atlas_ST; float _Grid; float _Cutoff;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 oct : TEXCOORD1; float fog : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            float2 HemiOctEncode(float3 d)
            {
                d.y = max(d.y, 0.0005);
                d /= (abs(d.x) + abs(d.y) + abs(d.z));
                return float2(d.x + d.z, d.x - d.z) * 0.5 + 0.5;
            }
            Varyings vert(Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); ZERO_INITIALIZE(Varyings, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 camOS = TransformWorldToObject(GetCameraPositionWS());
                float3 vd = normalize(camOS);
                float3 up = abs(vd.y) > 0.999 ? float3(0, 0, 1) : float3(0, 1, 0);
                float3 f = -vd; float3 r = normalize(cross(up, f)); float3 u = cross(f, r);
                float3 p = r * v.positionOS.x + u * v.positionOS.y;
                o.positionCS = TransformObjectToHClip(p);
                o.uv = v.uv; o.oct = HemiOctEncode(vd); o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Tile(float2 c, float2 uv) { return SAMPLE_TEXTURE2D(_Atlas, sampler_Atlas, (c + uv) / _Grid); }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float G = _Grid;
                float2 g = i.oct * G - 0.5; float2 b = floor(g); float2 f = g - b;
                float2 uv = saturate(i.uv) * 0.98 + 0.01;
                half4 s00 = Tile(clamp(b, 0, G - 1), uv);
                half4 s10 = Tile(clamp(b + float2(1, 0), 0, G - 1), uv);
                half4 s01 = Tile(clamp(b + float2(0, 1), 0, G - 1), uv);
                half4 s11 = Tile(clamp(b + float2(1, 1), 0, G - 1), uv);
                half4 c = lerp(lerp(s00, s10, f.x), lerp(s01, s11, f.x), f.y);
                clip(c.a - _Cutoff);
                c.rgb = MixFog(c.rgb, i.fog);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }
    }
}
