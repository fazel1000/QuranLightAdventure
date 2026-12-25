Shader "Journey/Honey Glass" {
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   Cull Off
   ZWrite Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct App {float3 pos:POSITION; float3 normal:NORMAL;};
   struct Vary {float4 p:SV_POSITION; float3 n:TEXCOORD0; float3 world:TEXCOORD1; half fog:TEXCOORD2;};
   Vary vert(App v){
     Vary o;
     o.world=TransformObjectToWorld(v.pos);
     o.p=TransformWorldToHClip(o.world);
     o.n=TransformObjectToWorldNormal(v.normal);
     o.fog=ComputeFogFactor(o.p.z);return o;
   }
   half4 frag(Vary i):SV_Target {
     float3 v=GetWorldSpaceNormalizeViewDir(i.world);
     float3 n=normalize(i.n);
     float rim=pow(1-saturate(abs(dot(n,v))),3);
     float3 r=reflect(-v,n);
     float band=pow(saturate(1-abs(r.x+.54)*4),7)*smoothstep(-.65,.5,r.y);
     float sparkle=pow(saturate(dot(r,normalize(float3(.53,.65,.57)))),36);
     float a=saturate(.036+.44*rim+.64*band+.88*sparkle);
     half3 c=lerp(half3(.5,.85,.96),half3(1,1,.95),saturate(band+sparkle+.8*rim));
     return half4(MixFog(c,i.fog),a);
   }
   ENDHLSL
  }
 }
}
