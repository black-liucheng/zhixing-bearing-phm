Shader "Zhixing/PracticeArt"
{
    Properties { _MainTex ("Panel",2D)="white" {} }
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
            float _Kind,_Turn;
            float rod(float2 p,float2 a,float2 b) {
                float2 d=b-a;return length(p-a-d*saturate(dot(p-a,d)/dot(d,d)));
            }
            float4 frag(v2f_img i):SV_Target
            {
                float2 p=(i.uv-.5)*2;
                float4 result=0;
                float3 ink=float3(.035,.063,.082),silver=float3(.51,.64,.68);
                if(_Kind>1.5)
                {
                    float r=length(p);
                    float a=atan2(p.y,p.x+.00001);
                    float3 steel=silver*(.64+.32*cos(2*a+1.3)+.15*sin(r*90));
                    if(_Kind>2.5)
                    {
                        if(r<.89)result=float4(steel,1);
                        if(r<.78)result=float4(ink,1);
                        if(r<.72)result=float4(steel*.68,1);
                        if(r<.26)result=float4(ink,1);
                        if(r<.18)result=float4(steel,1);
                        if(abs(r-.55)<.083 && cos(3*a)>.91)result=float4(ink,1);
                    }
                    else
                    {
                        float h=max(abs(p.x),dot(abs(p),float2(.5,.8660254)));
                        if(r<.90)result=float4(steel,1);
                        if(r<.79)result=float4(ink,1);
                        if(h<.63)result=float4(silver,1);
                        if(h<.49)result=float4(steel,1);
                        if(h<.27)result=float4(ink,1);
                    }
                    return result;
                }
                float angle=_Kind<.5?lerp(.91,-.77,_Turn):-.38;
                float2 q=mul(float2x2(cos(angle),sin(angle),-sin(angle),cos(angle)),p);
                if(_Kind<.5)
                {
                    float shaft=rod(q,float2(0,0),float2(.73,0));
                    if(shaft<.075)result=float4(silver*(1-.51*shaft/.075),1);
                    if(rod(q,float2(.35,0),float2(.8,0))<.101)
                        result=float4(.033,.20,.21,1);
                    float r=length(q);
                    if(r<.213)result=float4(silver*(1-.42*smoothstep(.13,.21,r)),1);
                    if(r<.154)result=float4(ink,1);
                    if(r<.094)result=float4(silver,1);
                    if(abs(q.x)<.025 && r<.08)result=float4(1,.57,.05,1);
                }
                float2 v=_Kind<.5?(q-float2(.49,0))*1.86:q*1.07;
                float flex=_Kind<.5?1:_Turn;
                if(rod(v,float2(.00,-.47),float2(.02,-.75))<.26)
                    result=float4(abs(v.y+.59)<.04?float3(.98,.51,.042):ink,1);
                float palm=rod(v,float2(0,-.27),float2(0,.05));
                if(palm<.38)result=float4(float3(.36,.56,.58)*(.98-.52*palm),1);
                for(int k=0;k<4;k++)
                {
                    float x=(k-1.5)*.18;
                    float len=.72-.088*abs(k-1.25)-.37*flex;
                    float d=rod(v,float2(x,.066+.054*flex),float2(x*(1.21-.19*flex),len));
                    if(d<.095)result=float4(silver*(1-.39*d/.095),1);
                    if(d<.082 && v.y>len-.108)result=float4(.04,.21,.23,1);
                }
                float thumb=rod(v,float2(-.22,-.22),float2(-.55+.35*flex,.15));
                if(thumb<.134)result=float4(silver*(1-.37*thumb/.134),1);
                if(abs(v.x)<.145 && abs(v.y+.133)<.069)result=float4(.016,.13,.15,1);
                if(abs(v.x)<.085 && abs(v.y+.133)<.018)result=float4(1,.62,.08,1);
                return result;
            }
            ENDCG
        }
    }
}
