Shader "Journey/NoorCrystal"
{
    Properties
    {
        _Color ("Crystal tone", Color) = (0.12,0.87,0.76,1)
        _Glow ("Magical radiance", Range(0,2)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Noor"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Glow;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 world : TEXCOORD1; };
            Varyings vert(Attributes a)
            {
                Varyings o;
                o.world = TransformObjectToWorld(a.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normalWS = TransformObjectToWorldNormal(a.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 v = normalize(GetCameraPositionWS() - i.world);
                half diffuse = saturate(dot(n,normalize(half3(-0.4,0.85,0.5))));
                half rim = pow(1.0h-saturate(dot(n,v)),2.0h);
                half spec = pow(saturate(dot(n,normalize(half3(-0.4,0.85,0.5)+v))),20.0h);
                half3 color = _Color.rgb*(0.39h+0.65h*diffuse+_Glow*.68h) + spec*.44h + rim*_Color.rgb*.24h;
                return half4(color,1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
