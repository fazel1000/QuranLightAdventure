Shader "Journey/ReefSkin" {
 Properties { [HideInInspector] _Motion ("Tail motion", Vector) = (0,0,0,0) }
 SubShader {
  Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
  Pass {
   Tags { "LightMode"="SRPDefaultUnlit" }
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float4 _Motion;
   CBUFFER_END
   struct V { float4 p:POSITION; float3 n:NORMAL; float4 color:COLOR; };
   struct F { float4 p:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 tint:COLOR; half fog:TEXCOORD2; };
   F vert(V v) {
    F f;
    float tail = saturate(.45-v.p.z);
    float theta = _Motion.x - 5.7*tail;
    float swing = sin(theta)*_Motion.y + _Motion.z;
    if (_Motion.w > .5) {
     float t = saturate((.17-v.p.z)*1.4);
     float phase = _Motion.x-3.4*t;
     v.p.y += sin(phase)*_Motion.y*t*t;
     v.n.z += v.n.y*1.4*_Motion.y*(2*t*sin(phase)-3.4*t*t*cos(phase));
    } else {
     v.p.x += swing*tail*tail;
     v.n.z += v.n.x*(2*tail*swing-5.7*tail*tail*cos(theta)*_Motion.y);
    }
    f.world = TransformObjectToWorld(v.p.xyz);
    f.p = TransformWorldToHClip(f.world);
    f.normal = TransformObjectToWorldNormal(v.n);
    f.tint = v.color;
    f.fog = ComputeFogFactor(f.p.z);
    return f;
   }
   half4 frag(F i, FRONT_FACE_TYPE side : FRONT_FACE_SEMANTIC):SV_Target {
    float3 n = normalize(i.normal)*IS_FRONT_VFACE(side,1,-1);
    Light sun=GetMainLight();
    half3 view=GetWorldSpaceNormalizeViewDir(i.world);
    float2 p=i.world.xz*3.6;
    half wave=pow(saturate(.5+.25*sin(p.x+sin(p.y+_Time.y))+.25*cos(p.y*1.3-_Time.y)),8);
    half edge=pow(1-saturate(dot(n,view)),3);
    half sunlit=saturate(dot(n,sun.direction));
    half3 lit=i.tint.rgb*(half3(.38,.52,.61)+sun.color*sunlit*.62+wave*saturate(n.y)*.42);
    lit+=half3(.08,.24,.31)*edge + .28*pow(saturate(dot(reflect(-sun.direction,n),view)),34);
    return half4(MixFog(lit,i.fog),1);
   }
   ENDHLSL
  }
 }
}
