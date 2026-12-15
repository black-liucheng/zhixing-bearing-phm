Shader "Zhixing/MotionOverlay"
{
    Properties { _MainTex ("Camera", 2D)="black" {} }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Center, _Normal, _Actual;
            float _Axes, _Spin, _Damage;
            float segment(float2 p,float2 axisSeg)
            {
                return length(p-axisSeg*clamp(dot(p,axisSeg)/max(.0001,dot(axisSeg,axisSeg)),-1,1));
            }
            float4 frag(v2f_img i):SV_Target
            {
                float3 col=tex2D(_MainTex,i.uv).rgb;
                float2 uv=i.uv;
                float2 wh=float2(532,337);
                float2 pos=wh*uv;
                float3 gold=float3(1,.61,.081), mint=float3(.16,1,.84), dark=float3(.005,.018,.026);
                if(_Axes>.5)
                {
                    float2 p=pos-_Center.xy*wh;
                    float2 a=_Actual.xy*wh,b=_Normal.xy*wh;
                    float axisSeg=segment(p,a),normal=segment(p,b);
                    float dash=1-smoothstep(.22,.30,abs(frac(dot(p,b)/max(.0001,dot(b,b))*6+.5)-.5));
                    col=lerp(col,dark,.83*(1-smoothstep(2,3,min(axisSeg,normal+4*(1-dash)))));
                    col=lerp(col,mint,1-smoothstep(1.05,1.73,axisSeg));
                    col=lerp(col,gold,dash*(1-smoothstep(.72,1.45,normal)));
                    col=lerp(col,1,1-smoothstep(1.8,2.6,length(p)));
                }
                float2 dial=pos-float2(483,54);
                float d=length(dial);
                float2 needle=20*float2(cos(_Spin),-sin(_Spin));
                col=lerp(col,dark,.92*(1-smoothstep(26,27,d)));
                col=lerp(col,float3(.09,.27,.30),1-smoothstep(.4,1.25,abs(d-25)));
                float angle=atan2(dial.y,dial.x+.0001)*1.9098593;
                float ticks=abs(frac(angle+.5)-.5)*d*.5236;
                col=lerp(col,float3(.6,.84,.85),(1-smoothstep(.25,.95,ticks))*(1-smoothstep(1.8,2.8,abs(d-23))));
                float dist=length(dial-needle*saturate(dot(dial,needle)/400));
                col=lerp(col,gold,1-smoothstep(.9,1.8,dist));
                col=lerp(col,lerp(gold,float3(1,.135,.026),_Damage),1-smoothstep(2.3,3.3,length(dial-needle)));
                col=lerp(col,1,1-smoothstep(1.7,2.6,d));
                return float4(col,1);
            }
            ENDCG
        }
    }
}
