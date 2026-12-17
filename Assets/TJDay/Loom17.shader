Shader "TJDay/Loom17"{
 SubShader{Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass{Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct A{float4 p:POSITION;float2 uv:TEXCOORD0;float4 c:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;float4 c:COLOR;float3 w:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
 V vert(A a){V o=(V)0;UNITY_SETUP_INSTANCE_ID(a);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.uv=a.uv;o.c=a.c;return o;}
 float ln(float x,float d){float a=max(.0001,fwidth(x)*.55);return (1-smoothstep(d-a,d+a,abs(x)))*saturate(d*2/a);}
 half4 frag(V i):SV_Target{
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 float3 n=normalize(cross(ddy(i.w),ddx(i.w)));
 float light=.49+.5*abs(dot(n,float3(.38,.79,.47)));
 float3 c=i.c.rgb*light;
 if(i.c.a>.73&&i.c.a<.82){
 float rib=cos(i.uv.x*100.53);
 return half4(c*(.77+.19*sin(i.uv.y*3.14)+.08*rib)+float3(.093,.015,.004)*sin(i.uv.y*3.14),1);}
 if(i.c.a>.9)return half4(c,1);
 float u=i.uv.x,v=i.uv.y,d=min(v,1-v);
 float3 gold=lerp(float3(.57,.21,.021),float3(1,.83,.41),.53+.45*sin(i.w.x*4+i.w.y*1.5));
 float f=abs(frac(u*8)-.5);
 float m=abs(v-.5)+f*.62;
 c*=.61+.32*v+.27*sin(3.14159*v);
 float braid=max(ln(d,.042),ln(d-.087,.009));
 if(i.c.a<.3){
 braid=max(braid,ln(m-.288,.014)+ln(m-.206,.007)+ln(m,.065));
 c+=gold*.17*ln(abs(v-.5)-.24-.09*cos(u*50.265),.047);
 }else braid=max(braid,ln(d-.17,.008)*.44);
 return half4(lerp(c,gold,saturate(braid)),1);}
 ENDHLSL
 }
 }
}