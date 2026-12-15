Shader "Zhixing/MotionMetal"
{
    Properties { _Part ("Part", Float)=0 _Worn ("Demo damage", Float)=0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Part,_Worn;
            struct Data {float4 pos:SV_POSITION;float3 p:TEXCOORD0;float3 n:TEXCOORD1;};
            Data vert(appdata_base v)
            {
                Data o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.p=v.vertex.xyz;
                o.n=UnityObjectToWorldNormal(v.normal);
                return o;
            }
            float hash(float3 v)
            {
                v=frac(v*float3(.113,.119,.103));v+=dot(v,v.zxy+31.21);
                return frac(v.x*(v.y+v.z));
            }
            float4 frag(Data i):SV_Target
            {
                float3 p=i.p;
                float3 n=normalize(i.n);
                float3 eye=UNITY_MATRIX_V[2].xyz;
                float3 light=normalize(float3(.38,.69,.55)+eye*.64);
                float3 r=reflect(-eye,n);
                float ring=length(p.yz);
                float rough=hash(floor(p*1210))-.5;
                float3 albedo=float3(.29,.41,.49);
                float polish=.84;
                float stamp=0;
                float flaw=0;
                if(_Part<1.5)
                {
                    bool outer=_Part<.5;
                    albedo=outer?float3(.085,.236,.32):float3(.13,.375,.36);
                    albedo*=1+.038*sin(2100*ring);
                    stamp=step(0,p.y)*(1-smoothstep(.002,.004,abs(p.z)));
                    float groove=abs(ring-(outer?.17:.085));
                    albedo*=1-.42*(1-smoothstep(.0006,.0016,groove));
                    flaw=length(float2((ring-(outer?.157:.099))*1.6,p.z+.003))/.013;
                    if(p.y<0)flaw=3;
                    if(outer && abs(p.z)<.00002 && abs(n.z)>.9)
                    {
                        stamp=0;
                        albedo*=.65+.24*smoothstep(-.3,.25,sin(1450*(p.x+p.y)));
                    }
                }
                else if(_Part<3.5)
                {
                    float edge=smoothstep(.017,.0199,ring)*step(.037,p.x);
                    albedo=float3(.48,.57,.61);
                    if(_Part>2.5)
                    {
                        albedo=float3(.026,.48,.52);
                        stamp=step(.001,p.z)*(1-smoothstep(.002,.003,abs(p.y)));
                    }
                    float turned=.87+.075*sin(2300*ring)+.13*cos(2*atan2(p.y,p.z+.00001));
                    albedo*=lerp(1,turned,step(.037,p.x))*(1-.47*edge);
                    flaw=length(float2(p.y,p.z-.011))/.006;
                    if(p.x<.037) flaw=length(float2(p.x*.45,p.y))/.005+step(p.z,0)*3;
                }
                else {albedo=float3(.52,.268,.085);polish=.54;}
                float ndv=saturate(dot(n,eye));
                float band=1-smoothstep(.02,.19,abs(r.y-.32*r.z-.57));
                float strip=1-smoothstep(.02,.18,abs(r.x+.41));
                float gloss=.51*band+.23*strip+.38*pow(saturate(dot(light,r)),17)+.18*pow(1-ndv,3);
                float3 result=albedo*(.29+.68*saturate(dot(n,light))+.14*ndv)*(1+.075*rough)
                    +gloss*polish*float3(.81,.93,1);
                result=lerp(result,float3(1,.62,.082),stamp);
                if(_Worn>.5)
                {
                    float d=flaw+.29*rough;
                    result=lerp(result,float3(.93,.19,.044),1-smoothstep(1.12,1.26,d));
                    result=lerp(result,float3(.058,.023,.016)*(1+rough),1-smoothstep(.48,.92,d));
                }
                return float4(result,1);
            }
            ENDCG
        }
    }
}
