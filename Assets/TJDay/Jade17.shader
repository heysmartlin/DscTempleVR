Shader "TJDay/Jade17"{
 Properties{_Mode("Colour",Float)=0}
 SubShader{
 Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass{Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #pragma multi_compile_instancing
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 CBUFFER_START(UnityPerMaterial)
 float _Mode;
 CBUFFER_END
 
 struct A{float4 p:POSITION;float2 uv:TEXCOORD0;float4 c:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;float4 c:COLOR;float3 w:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
 V vert(A a){V o=(V)0;UNITY_SETUP_INSTANCE_ID(a);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.w=TransformObjectToWorld(a.p.xyz);o.p=TransformWorldToHClip(o.w);o.uv=a.uv;o.c=a.c;return o;}
 float line16(float x,float w){float a=max(.00012,fwidth(x)*.56);return (1-smoothstep(w-a,w+a,abs(x)))*saturate(1.7*w/a);}
 half4 frag(V i):SV_Target{
 UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
 float3 ink=float3(.003,.008,.029);
 float t=i.uv.y;float u=i.uv.x;
 float3 gold=lerp(float3(.36,.118,.019),float3(1,.713,.24),.60+.32*sin(u*19+5*t+i.w.y*1.7));
 if(i.c.g>.5)return half4(lerp(ink,gold,i.c.r),1);
 if(i.c.g>.2){
 if(i.c.r>.5)return half4(lerp(float3(.37,.083,.007),float3(1,.68,.16),.6+.39*sin(u*33+t*7)),1);
 float p=u*24, f=frac(p)-.5;
 float3 col=lerp(float3(.001,.022,.048),float3(.006,.13,.128),saturate(t+.4*sin(3.14159*p)));
 float z=length(float2(f*2.3,(t-.74)*6));
 float g=max(line16(abs(f)-.5,.024),max(line16(t-.99,.013),line16(t-.92,.012)));
 g=max(g,max(line16(z-.84,.057),line16(z,.24)));
 g=max(g,line16(t-.54-.036*cos(p*6.28),.008));
 return half4(lerp(col,gold,g),1);}
 float lo=i.c.r;
 float q=u*lerp(10,8,lo)+.115*sin(t*7+u*5);
 float v=frac(q)-.5;
 float w=t+.035*v*v*4+.025*sin(u*12+lo);
 float r=length(float2(v*1.8,(w-.561)*3.85));
 float x=saturate(.96-.75*abs(v)+.08*sin(q*3)+.11*sin(u*32));
 float3 sky=lerp(float3(.004,.024,.071),float3(.015,.51,.445),x);
 float3 flame=lerp(float3(.21,.002,.022),float3(1,.127,.025),x);
 float3 dye=_Mode<.5?sky:flame;
 float3 core=_Mode<.5?float3(.008,.125,.19):float3(.36,.006,.04);
 float3 c=lerp(ink,dye,smoothstep(.08,.61,w)*.93);
 c=lerp(c,ink,smoothstep(.58,.79,w));
 c=lerp(c,dye,.6*line16(w-.863,.049));
 c=lerp(c,core,smoothstep(.91,.99,t));
 float s=length(float2(v*2.4,(w-.808)*19));
 float speck=length(float2(v*4,(w-.914)*44));
 float leaf=length(float2(v*2.7,(w-.36)*5.1));
 float l=abs(v);
 c*=.86+.14*sin(35*v+22*w)+.10*sin(v*113+31*w)*saturate(1-fwidth(q)*15);
 c=lerp(c,float3(.86,.94,.68),.44*line16(r-.40,.18)*smoothstep(.36,.61,w));
 c=lerp(c,ink,.85*line16(.5-l,.061));
 float g=max(line16(.5-l,.018),line16(r-.82,.024));
 g=max(g,max(line16(leaf-.86,.026),line16(v,.012)*step(w,.57)));
 g=max(g,max(line16(t-.988,.013),line16(t-.953,.004)));
 g=max(g,max(line16(w-.746,.007),line16(w-.884,.004)));
 g=max(g,max(line16(s-.65,.112),line16(speck,.60)));
 g=max(g,line16(min(u,1-u),.006));
 c=lerp(c,float3(.77,.068,.012),line16(s,.42));
 float arc=length(float2((u-.57)*4.1,(t-.57)*5.8));
 if(lo<.5){g=max(g,line16(arc-.77,.019)*.72); c+=float3(.12,.095,.042)*line16(arc-.60,.045);}
 float eye=length(float2((u-.37)*7,(t-.56)*6));
 if(lo>.5&&eye<1){
 c=lerp(ink,float3(.014,.48,.48),smoothstep(.3,.82,eye));
 g=max(line16(eye-.88,.06),max(line16(eye-.70,.02),line16(eye-.41,.035)));
 c=lerp(c,float3(.77,.027,.02),line16(eye,.32));}
 return half4(lerp(c,gold,saturate(g)),1);}
 ENDHLSL
 }
 }
}