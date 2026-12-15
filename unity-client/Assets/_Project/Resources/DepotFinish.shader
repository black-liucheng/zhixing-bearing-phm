Shader "Zhixing/DepotFinish"
{
    Properties
    {
        _Color ("Paint", Color) = (1,1,1,1)
        _Steel ("Steel", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            float4 _Color;
            float _Steel;
            struct Varying
            {
                float4 pos : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 n : TEXCOORD1;
                float4 tint : COLOR;
                SHADOW_COORDS(2)
            };
            Varying vert(appdata_full v)
            {
                Varying o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.p=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.n=UnityObjectToWorldNormal(v.normal);
                o.tint=v.color;
                TRANSFER_SHADOW(o);
                return o;
            }
            float dust(float2 p)
            {
                float3 q=frac(p.xyx*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z)-.5;
            }
            float4 frag(Varying i):SV_Target
            {
                float3 n=normalize(i.n), p=i.p;
                float shade=SHADOW_ATTENUATION(i);
                float3 eye=normalize(_WorldSpaceCameraPos.xyz-p);
                float3 refl=reflect(-eye,n);
                float3 key=normalize(float3(.5,1,-.46));
                float grit=dust(floor((p.xz+p.y*float2(1,.3))*520));
                float strip=smoothstep(.75,.99,cos(refl.x*12+refl.z*2))*smoothstep(.1,.9,refl.y);
                float rim=pow(1-saturate(dot(n,eye)),3);
                float diffuse=.58+.39*saturate(dot(n,key))+.16*saturate(dot(n,normalize(float3(-1,.4,1))));
                if (_Steel>0)
                {
                    float sheen=pow(saturate(dot(refl,key)),26);
                    float under=lerp(.58,1,smoothstep(.02,.48,p.y));
                    float3 base=_Color.rgb*diffuse*(.94+.09*grit);
                    float fixture=1-smoothstep(.01,.13,abs(refl.y-.46));
                    float3 coat=base;
                    if(p.y>=0)
                    {
                        float ax=abs(p.x);
                        float radius=length(float2(abs(p.z)-1.1,p.y-.50));
                        float flange=smoothstep(.29,.32,radius)*(1-smoothstep(.41,.46,radius));
                        float wheel=step(.55,ax)*step(ax,.86)*step(radius,.46);
                        float turn=sin(radius*1330)*.035;
                        coat*=lerp(1,.49+.43*flange+turn,wheel);
                        if(p.y>1.01)
                        {
                            float band=step(abs(abs(p.z)-1.50),.046)*step(.83,ax);
                            coat*=lerp(float3(.38,.56,.58),float3(2.25,1.42,.14),band);
                        }
                        if(ax>1.08 && radius<.145) coat*=1.15;
                    }
                    float3 gloss=(.34*strip+.15*rim+.36*sheen+.22*fixture)*_Steel*float3(.79,.9,1);
                    return float4((coat+gloss)*under*lerp(.42,1,shade),1);
                }
                float3 paint=GammaToLinearSpace(i.tint.rgb);
                if(i.tint.a<.1) return float4(paint*1.24,1);
                float3 col=paint*(diffuse+.025*grit);
                float2 a=abs(p.xz);
                if (p.y<.03 && n.y>.9)
                {
                    float2 joint=abs(frac((p.xz+.75)/1.5)-.5)*1.5;
                    float seam=1-smoothstep(.001,.004+fwidth(p.x)*.6,min(joint.x,joint.y));
                    float occlusion=saturate(1.95-a.x)*saturate(2.7-a.y);
                    float contact=length(float2((a.x-.72)*1.2,a.y-1.1));
                    float lightPool=.5+.5*cos(1.8*p.z);
                    col=col*(1-.29*seam+.08*grit+.13*lightPool);
                    col+=float3(.038,.052,.062)*pow(saturate(refl.y),2)*lightPool;
                    col*=1-.62*occlusion-.29*(1-smoothstep(.05,.72,contact));
                    col*=1-.36*smoothstep(5.1,5.95,a.x);
                }
                else
                {
                    col*=.76+.24*smoothstep(0,1.4,p.y);
                    col+=.04*strip;
                }
                return float4(col*lerp(.28,1,shade),1);
            }
            ENDCG
        }
    }
    FallBack "Standard"
}
