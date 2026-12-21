Shader "Journey/StarBall"
{
    Properties { _Fx ("Trail mode", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Fx;
            struct V { float4 p : POSITION; float3 n : NORMAL; fixed4 c : COLOR; };
            struct F { float4 p : SV_POSITION; float3 n : TEXCOORD0; float3 local : TEXCOORD1; fixed4 c : COLOR; };
            F vert(V v)
            {
                F o;
                o.p = UnityObjectToClipPos(v.p);
                o.local = v.n;
                o.n = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.n));
                o.c = v.c;
                return o;
            }
            fixed4 frag(F i, fixed facing : VFACE) : SV_Target
            {
                if (_Fx > .5) return i.c;
                clip(facing);
                float3 n = normalize(i.n);
                float3 p = normalize(i.local);
                float2 q = p.xy;
                float sector = abs(frac(atan2(q.x,q.y) * .7957747 + .5) - .5) * 1.256637;
                float edge = dot(float2(cos(sector),sin(sector)),float2(.426, .905)) * length(q);
                float d = min(edge - .254,abs(p.y + .34)*1.5 - .055);
                float aa = max(fwidth(d),.004);
                float3 blue = lerp(float3(.003,.12,.58),float3(.01,.94,1),saturate(.6 - n.y*.6));
                float3 gold = lerp(float3(1,.34,.005),float3(1,.93,.14),saturate(.5+p.y+cos(sector*5)*.23));
                float3 col = lerp(blue,float3(.01,.035,.16),1-smoothstep(.01,.01+aa,d));
                col = lerp(col,gold,1-smoothstep(-aa,0,d));
                col *= .44 + .65*saturate(dot(n,normalize(float3(-.4,.65,.8)))*.65+.35);
                col += pow(saturate(dot(n,normalize(float3(-.38,.54,.8)))),44)*.85;
                col += float3(.08,.38,.48)*pow(1-saturate(n.z),3);
                return fixed4(col,1);
            }
            ENDCG
        }
    }
}
