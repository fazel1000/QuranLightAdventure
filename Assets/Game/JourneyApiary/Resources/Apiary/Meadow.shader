Shader "Journey/Meadow" {
 Properties { _Bee ("Motion", Vector)=(0,0,0,0) }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
   float4 _Bee;
   CBUFFER_END
   struct App {float3 pos:POSITION; float3 normal:NORMAL; float4 c:COLOR;};
   struct Vary {float4 p:SV_POSITION; half3 n:TEXCOORD0; half4 c:COLOR; half fog:TEXCOORD1; float3 world:TEXCOORD2;};
   Vary vert(App v){
     Vary o;
     int tag=(int)round(v.c.a*255);
     if(tag==1){
       float angle=sign(v.pos.x)*(_Bee.x*(.38+.83*sin(71*_Time.y+_Bee.y))-.24);
       float2x2 rot=float2x2(cos(angle),-sin(angle),sin(angle),cos(angle));
       float2 pivot=float2(sign(v.pos.x)*.096,.17);
       v.pos.xy=pivot+mul(rot,v.pos.xy-pivot);
       v.normal.xy=mul(rot,v.normal.xy);
     }
     if(tag==2 && _Bee.z<.5) v.pos=float3(0,0,0);
     if(tag>=4){
       float t=1-_Bee.w*.625;
       v.pos.y+=t*(1.3+.043*tag);
       v.pos.xz*=1+.27*t;
       v.pos.x+=t*.16*sin(tag*3+t*6);
     }
     o.world=TransformObjectToWorld(v.pos);
     o.p=TransformWorldToHClip(o.world);
     o.n=TransformObjectToWorldNormal(v.normal);
     o.c=half4(v.c.rgb,tag>=4 ? _Bee.w*2 : (tag==3 ? .32+.12*sin(_Time.y*3)+_Bee.w : 0));
     o.fog=ComputeFogFactor(o.p.z);return o;
   }
   half4 frag(Vary i):SV_Target {
     half3 n=normalize(i.n);
     half3 view=GetWorldSpaceNormalizeViewDir(i.world);
     n=dot(view,n)<0?-n:n;
     Light sun=GetMainLight();
     half3 c=i.c.rgb*(.48+.16*n.y+sun.color*saturate(dot(n,sun.direction))*.67+i.c.a);
     c+=half3(.17,.115,.046)*pow(1-saturate(dot(n,view)),3);
     c+=.22*pow(saturate(dot(reflect(-sun.direction,n),view)),38);
     return half4(MixFog(c,i.fog),1);
   }
   ENDHLSL
  }
 }
}
