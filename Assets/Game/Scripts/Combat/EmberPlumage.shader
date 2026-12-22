Shader "Journey/Ember Plumage"
{
    Properties { _Flash ("Glow", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Flash;
            struct V {float4 pos:SV_POSITION; float3 n:TEXCOORD0; float3 eye:TEXCOORD1; half4 col:COLOR;};
            V vert(appdata_full v) {
                V o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.n=dot(v.normal,v.normal)<.001 ? float3(0,0,0) : UnityObjectToWorldNormal(v.normal);
                o.eye=WorldSpaceViewDir(v.vertex);
                o.col=v.color;
                return o;
            }
            half4 frag(V i):SV_Target {
                if (dot(i.n,i.n)<.001) return half4(i.col.rgb,1);
                half3 n=normalize(i.n);
                half rim=1-saturate(dot(n,normalize(i.eye)));
                half l=smoothstep(-.45,.65,dot(n,half3(.4,.8,.44)));
                half3 c=i.col.rgb*lerp(half3(.48,.44,.68),half3(1.16,1.08,1),l);
                c+=half3(.35,.19,.09)*rim*rim;
                return half4(lerp(c,half3(1,.84,.42),_Flash),1);
            }
            ENDCG
        }
    }
}
