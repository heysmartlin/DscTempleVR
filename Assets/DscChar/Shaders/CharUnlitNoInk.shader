// 人物（世昌 31 岁）头部材质，无描边：脸、眼球、口腔；_Lit=1 受光，和衣服同一套全局光（见 CharCommon.hlsl）
Shader "DSC/CharUnlitNoInk"
{
    Properties
    {
        _MainTex ("Texture (sRGB)", 2D) = "white" {}
        [NoScaleOffset] _Closed ("Closed-eye texture", 2D) = "white" {}
        _Blink ("Blink", Range(0, 1)) = 0
        _UseTex ("Use texture", Float) = 1
        _Color ("Flat color", Color) = (1, 1, 1, 1)
        _InkColor ("Ink", Color) = (0.149, 0.118, 0.133, 1)
        _OutlineW ("Outline width (m)", Float) = 0.0025
        _Lit ("Lit", Float) = 0
        _Key ("太阳强度", Float) = 0.85
        _Amb ("天光强度", Float) = 1.15
        _AOK ("遮蔽强度", Range(0, 1)) = 0.85
        _Scalp ("剃发头皮色（a=强度）", Color) = (0.80, 0.67, 0.57, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Main"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vertMain
            #pragma fragment fragMain
            #pragma multi_compile_instancing
            #include "CharCommon.hlsl"
            ENDHLSL
        }
    }
}
