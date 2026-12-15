Shader "Zhixing/PracticeLight"
{
    Properties { _MainTex ("View",2D)="black" {} }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Spot;
            float4 frag(v2f_img i):SV_Target
            {
                float3 c=tex2D(_MainTex,i.uv).rgb;
                float2 p=i.uv*float2(1.3333,1);
                float d=length(p-_Spot.xy*float2(1.3333,1));
                float l=dot(c,float3(.25,.65,.1));
                float metal=smoothstep(.025,.085,l);
                float smear=sin(p.y*48+sin(p.x*27)+.51*sin(p.x*47))+cos(14*p.x+7*p.y);
                float amber=smoothstep(.59,1.47,smear)*metal*_Spot.w;
                c=lerp(c,c*float3(1.16,.84,.51)+float3(.063,.024,.004),.69*amber);
                c+=float3(.105,.068,.01)*(1-smoothstep(.02,.18,abs(smear-1.26)))*metal*_Spot.w;
                float focus=1-smoothstep(.06,.225,d);
                c*=1+_Spot.z*(focus*.92-.16);
                c+=float3(.046,.051,.054)*focus*_Spot.z;
                return float4(c,1);
            }
            ENDCG
        }
    }
}
