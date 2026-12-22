Shader "Journey/SkyPortalArt"
{
 Properties { _Color("Color",Color)=(1,1,1,1) _Glow("Glow",Range(0,2))=0 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
  Pass
  {
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
   struct Varyings { float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; float3 positionWS:TEXCOORD1; };
   CBUFFER_START(UnityPerMaterial) half4 _Color; half _Glow; CBUFFER_END
   Varyings vert(Attributes v) { Varyings o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); o.normalWS=TransformObjectToWorldNormal(v.normalOS); o.positionWS=TransformObjectToWorld(v.positionOS.xyz); return o; }
   half4 frag(Varyings i):SV_Target
   {
    float3 n=normalize(i.normalWS); float lambert=saturate(dot(n,normalize(float3(-.4,.8,-.4))));
    float rim=pow(1-saturate(dot(n,normalize(GetCameraPositionWS()-i.positionWS))),3);
    return half4(_Color.rgb*(.54+.46*lambert+_Glow)+rim*_Color.rgb*.22,1);
   }
   ENDHLSL
  }
 }
}
