Shader "Journey/Quran Shrine Glow"
{
    Properties
    {
        [HDR] _Color("Tint", Color) = (1.0, 0.58, 0.12, 1.0)
        _Intensity("Intensity", Range(0, 5)) = 1
        _Opacity("Opacity", Range(0, 1)) = 1
        _Mode("0: glow disc; 1: band; 2: rising light", Float) = 0
        _Flow("Flow (0 = solid)", Range(0, 1)) = 0
        _Speed("Flow speed", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" "RenderType" = "Transparent" }
        Pass
        {
            Name "ShrineGlow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                half _Opacity;
                half _Mode;
                half _Flow;
                half _Speed;
            CBUFFER_END

            struct AppData
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(AppData input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.color = input.color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half glow;
                half pulse = 0.91h + 0.09h * sin(_Time.y * 1.8h);
                if (_Mode < 0.5h)
                {
                    // Soft radial glow, used both on the floor and the tiny motes.
                    half r = length(i.uv * 2.0h - 1.0h);
                    half soft = saturate(1.0h - r);
                    half core = saturate(1.0h - r * 3.5h);
                    glow = soft * soft * (0.42h + core * 0.58h);
                }
                else if (_Mode < 1.5h)
                {
                    // A bright narrow line with broad, antialiased feathered edges.
                    half edge = saturate(1.0h - abs(i.uv.y * 2.0h - 1.0h));
                    half core = edge * edge * edge * edge;
                    half wave = 0.5h + 0.5h * sin(i.uv.x * 50.2655h - _Time.y * _Speed);
                    glow = (edge * edge * 0.28h + core * 0.72h) * lerp(1.0h, 0.38h + 0.62h * wave, _Flow);
                }
                else
                {
                    // Light veil is most visible at the source and dissolves upward.
                    half rise = saturate(i.uv.y);
                    half vertical = smoothstep(0.0h, 0.13h, rise) * (1.0h - smoothstep(0.15h, 1.0h, rise));
                    half strands = 0.45h + 0.55h * pow(saturate(0.5h + 0.5h *
                        sin(i.uv.x * 37.6991h + rise * 3.0h - _Time.y * _Speed)), 4.0h);
                    glow = vertical * strands;
                }
                half weight = glow * _Intensity * _Opacity * _Color.a * i.color.a * pulse;
                // Additive soft halo works even with Bloom disabled (mobile quality).
                return half4(_Color.rgb * i.color.rgb * weight, 0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
