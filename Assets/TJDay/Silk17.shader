Shader "TJDay/Silk17"
{
 Properties{
 _MainTex("Base",2D)="white"{}
 _Foot("Root colour",Color)=(.60,.08,.2,1)
 _Body("Main colour",Color)=(.97,.43,.55,1)
 _Tip("Silk tip",Color)=(1,.88,.84,1)
 _Thread("Gold width",Float)=1
 }
 SubShader{
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
 Pass{
 Cull Off ZWrite On
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 TEXTURE2D(_MainTex);SAMPLER(sampler_MainTex);
 CBUFFER_START(UnityPerMaterial)
 float4 _Foot,_Body,_Tip; float _Thread;
 CBUFFER_END
 struct A {float4 pos:POSITION;float3 norm:NORMAL;float2 uv:TEXCOORD0;float4 tag:TEXCOORD1;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V {float4 pos:SV_POSITION;float3 n:TEXCOORD0;float2 uv:TEXCOORD1;float4 tag:TEXCOORD2;float3 obj:TEXCOORD3;float3 view:TEXCOORD4;UNITY_VERTEX_OUTPUT_STEREO};
 V vert(A i){
  V o=(V)0;UNITY_SETUP_INSTANCE_ID(i);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
  o.obj=i.pos.xyz;float3 p=TransformObjectToWorld(i.pos.xyz);
  o.pos=TransformWorldToHClip(p);o.n=TransformObjectToWorldNormal(i.norm);o.view=GetWorldSpaceViewDir(p);
  o.uv=i.uv;o.tag=i.tag;return o;
 }
 float trace(float d,float w){
  float aa=max(0.00024,fwidth(d)*.56);
  return (1-smoothstep(w-aa,w+aa,d))*saturate((w*1.8)/aa);
 }
 half4 frag(V i):SV_Target{
  UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
  float3 n=normalize(i.n);float3 view=normalize(i.view);
  n*=dot(n,view)<0?-1:1;
  float3 sun=normalize(float3(-.55,.94,.34));
  float lit=.5+.5*dot(n,sun);
  float fres=pow(saturate(1-dot(view,n)),2.4);
  float2 uv=i.uv;
  float3 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv).rgb;
  float3 pigment;float edge=0;float glint=0;
  if(i.tag.w>1.5){
   float3 strand=(i.tag.w>2.5)?lerp(float3(.69,.222,.029),float3(1,.71,.21),i.uv.x):lerp(float3(.88,.35,.033),float3(1,.92,.55),lit);
   return half4(strand*(.75+.29*lit),1);
  }
  if(i.tag.w<.5){
   float lumi=pow(max(.0001,dot(tex,float3(.40,.49,.11))),.42);
   float f=saturate(.15+lumi*.90+.32*i.obj.z);
   pigment=lerp(_Foot.rgb,_Body.rgb,smoothstep(.13,.87,f));
   pigment=lerp(pigment,_Tip.rgb,smoothstep(.48,1.03,f)*.75+.055*fres);
   pigment=lerp(pigment,tex,.27)*(.76+lit*.34);
   float a=min(i.tag.x,min(i.tag.y,i.tag.z));
   edge=trace(a,.00235*_Thread)*.83;
   glint=.25*fres;
  }else{
   float layer=i.tag.x; float ph=i.tag.y;
   float side=abs(uv.x-.5)*2;
   float wave=uv.x+.012*sin(8*uv.x+ph+4*uv.y)+.014*sin(15*uv.x+ph)*uv.y;
   float th=wave*148+ph;
   float vein=pow(abs(sin(th*.5)),9)*saturate(1-fwidth(th)*.28);
   float t=saturate(.91*uv.y+.10*side+.039*sin(wave*26+ph)-.012*layer);
   pigment=lerp(_Foot.rgb,_Body.rgb,smoothstep(.04,.80,t));
   pigment=lerp(pigment,_Tip.rgb,.79*smoothstep(.55,1.05,t));
   pigment*=.96+.045*sin(wave*27+ph)+.057*vein+.049*sin(9*wave+ph);
   pigment*=.52+.51*smoothstep(.34,.92,t);
   float d=min((1-uv.y)*.36,min(uv.x,1-uv.x)*.40);
   edge=trace(d,.0051*_Thread)*.98;
   pigment*=1-.34*trace(d,.0078*_Thread);
   edge+=trace(abs(d-.0092),.00095)*.59*smoothstep(.32,.68,uv.y);
   glint=.25*fres+.07*vein;
  }
  pigment*=.49+.60*lit;
  pigment+=_Tip.rgb*fres*.068;
  float3 gold=lerp(float3(.34,.095,.012),float3(1.0,.72,.24),saturate(lit*.79+glint));
  float val=saturate(pigment.r*.82+pigment.g*.24);
  pigment=lerp(float3(.032,.001,.008),float3(.52,.011,.034),smoothstep(.08,.64,val));
  pigment=lerp(pigment,float3(1,.55,.31),smoothstep(.43,.94,val));
  return half4(lerp(pigment,gold,saturate(edge*1.07)),1);
 }
 ENDHLSL
 }
 }
}