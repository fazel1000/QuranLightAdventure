Shader "Journey/SkyPortalSurface"
{
 Properties { _Open("Open",Range(0,1))=0 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass
  {
   Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
   struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
   CBUFFER_START(UnityPerMaterial) float _Open; CBUFFER_END
   Varyings vert(Attributes v) { Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); o.uv=v.uv; return o; }
   half4 frag(Varyings i):SV_Target
   {
    float2 p=i.uv*2-1; float r=length(p); float a=atan2(p.y,p.x); float t=_Time.y;
    float edge=1-smoothstep(.90,1.0,r);
    float wisps=pow(saturate(.5+.5*sin(a*5-r*14+t*.9+sin(r*9-t*.7))),3);
    float veil=.5+.5*sin(a*8+r*20-t*.8);
    float halo=exp(-pow((r-.9)*12,2));
    float center=exp(-r*r*5);
    float3 closed=float3(.035,.075,.15)+halo*float3(.12,.22,.35)+wisps*.045;
    float3 open=lerp(float3(.025,.19,.28),float3(.15,.83,.88),saturate(wisps*.65+veil*.16+center*.38));
    open+=halo*float3(1.2,.82,.22)+center*float3(.75,.88,.55);
    return half4(lerp(closed,open,_Open),edge*lerp(.83,.96,_Open));
   }
   ENDHLSL
  }
 }
}
