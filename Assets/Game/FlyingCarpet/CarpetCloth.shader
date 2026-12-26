Shader "Journey/Flying Carpet Cloth"
{
    Properties
    {
        _BaseMap("Woven rug", 2D) = "white" {}
        _Tint("Color", Color) = (1,1,1,1)
        _Wave("Wind ripples", Range(0,0.25)) = .13
        _WindSpeed("Wind speed", Range(0,5)) = 1.7
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "CarpetForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Tint;
                float _Wave, _WindSpeed;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half3 normalWS:TEXCOORD1; half4 color:COLOR; };
            float Ripple(float x,float z,float t)
            {
                float edge=saturate(max(abs(x)/1.5,abs(z)/2.4));
                float envelope=edge*edge;
                return _Wave*envelope*(0.68*sin(z*2.5+t)+0.32*sin(x*4.1-z*1.2-t*.7)) +
                    .10*pow(saturate(abs(z)/2.4),4);
            }
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 p=input.positionOS.xyz;
                float t=_Time.y*_WindSpeed;
                float h=Ripple(p.x,p.z,t);
                float dx=(Ripple(p.x+.045,p.z,t)-h)/.045;
                float dz=(Ripple(p.x,p.z+.045,t)-h)/.045;
                p.y+=h;
                o.positionCS=TransformObjectToHClip(p);
                o.normalWS=TransformObjectToWorldNormal(normalize(float3(-dx,1,-dz)));
                o.uv=TRANSFORM_TEX(input.uv,_BaseMap);
                o.color=input.color;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                half3 n=normalize(i.normalWS);
                Light main=GetMainLight();
                half lambert=saturate(dot(n,main.direction));
                half3 light=half3(.51,.51,.51)+main.color*(.49*lambert);
                half3 col=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_Tint.rgb*i.color.rgb;
                return half4(col*light,1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
