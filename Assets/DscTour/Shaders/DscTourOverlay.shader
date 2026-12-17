// 导览叠加层：换站压暗 / 地面光点 / 到站光圈 / 过渡页（字、底纸）/ 水汽。不受光、无高光。
// _Shape：0 贴图 RGBA，1 圆形柔光点，2 光圈环带（uv.y 跨环宽），3 字（贴图只取 alpha），4 纯色
// _Pulse=1：沿路光点一串一串往前跑（uv2.x = 沿路距离 m）
Shader "DscTour/Overlay"
{
    Properties
    {
        _MainTex ("Tex", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Shape ("Shape", Float) = 0
        _Pulse ("Pulse", Float) = 0
        _Fade ("Fade", Range(0,1)) = 1
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; float4 _Color; float _Shape, _Pulse, _Fade;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; float4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.uv, _MainTex); o.uv2 = v.uv2; o.color = v.color;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float4 c = _Color * i.color;
                if (_Shape < 0.5) c *= tex2D(_MainTex, i.uv);
                else if (_Shape < 1.5) { float r = length(i.uv - 0.5) * 2.0; c.a *= saturate(1.0 - r * r) * saturate(1.0 - r); }
                else if (_Shape < 2.5) { c.a *= pow(sin(saturate(i.uv.y) * 3.14159), 2.0); }
                else if (_Shape < 3.5) { c.a *= tex2D(_MainTex, i.uv).a; }
                if (_Pulse > 0.5) { float w = sin(i.uv2.x * 1.3 - _Time.y * 3.2); c.a *= 0.35 + 0.65 * saturate(w * w * w * 0.5 + 0.5); }
                c.a *= _Fade;
                return c;
            }
            ENDCG
        }
    }
}
