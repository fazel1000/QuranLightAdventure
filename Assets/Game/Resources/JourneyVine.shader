Shader "Journey/Yaqtin" {
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass {
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   struct Input {float3 pos:POSITION; float3 normal:NORMAL; half4 color:COLOR;};
   struct Vary {float4 pos:SV_POSITION; half3 n:TEXCOORD0; half4 c:COLOR; half fog:TEXCOORD1;};
   Vary vert(Input i){
     Vary o;
     float h=saturate(i.pos.y*.38);
     i.pos.x+=.038*h*h*sin(_Time.y*1.5+i.pos.z*2.7+i.pos.y);
     o.pos=TransformObjectToHClip(i.pos);
     o.n=TransformObjectToWorldNormal(i.normal);
     o.c=i.color;
     o.fog=ComputeFogFactor(o.pos.z);
     return o;
   }
   half4 frag(Vary i):SV_Target {
     Light sun=GetMainLight();
     half3 n=normalize(i.n);
     half3 light=half3(.48,.55,.42)+.65*abs(dot(n,sun.direction))*sun.color;
     return half4(MixFog(i.c.rgb*light+i.c.rgb*i.c.a*1.7,i.fog),1);
   }
   ENDHLSL
  }
 }
}
