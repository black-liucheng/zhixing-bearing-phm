Shader "Zhixing/CRH380 Bogie frame"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            struct Output
            {
                float4 pos:SV_POSITION;
                float3 local:TEXCOORD0;
                float3 world:TEXCOORD1;
                float3 normal:TEXCOORD2;
                float2 surface:TEXCOORD3;
                SHADOW_COORDS(4)
            };
            Output vert(appdata_base v)
            {
                Output o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.local=v.vertex.xyz;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.surface=v.texcoord.xy;
                TRANSFER_SHADOW(o);
                return o;
            }
            float hash(float3 p)
            {
                p=frac(p*float3(.1031,.1030,.0973));
                p+=dot(p,p.yxz+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float ring(float x,float r,float width)
            {
                float delta=max(fwidth(x),.00012);
                return 1-smoothstep(width,width+delta,abs(x-r));
            }
            float4 frag(Output i):SV_Target
            {
                float3 n=normalize(i.normal);
                float3 eye=normalize(_WorldSpaceCameraPos.xyz-i.world);
                float3 p=i.local;
                float part=floor(.5+i.surface.x);
                float ao=saturate(i.surface.y);
                float3 r=reflect(-eye,n);
                float fine=hash(floor(p*880))-.5;
                float cast=hash(floor(p*265))-.5;
                float3 tint=float3(.094,.159,.188);
                float3 steel=float3(.314,.364,.395);
                float3 amber=float3(.98,.49,.043);
                float polish=.29;
                float x=abs(p.x), z=abs(p.z);
                if(part==1)
                {
                    // Painted side members, wear strip along the edge, end markings.
                    float edge=ring(p.y,1.074,.004);
                    float mark=ring(z,1.354,.030)+ring(z,1.297,.009);
                    float seam=ring(p.y,.928,.002)*smoothstep(.84,.88,z);
                    float weld=ring(p.y,.932,.0016)*smoothstep(.84,.88,z);
                    tint*=1+.14*edge+.07*cast-.21*seam+.17*weld;
                    tint=lerp(tint,amber,mark*step(.827,x));
                    tint=lerp(tint,steel,.29*step(1.078,p.y));
                }
                else if(part==2)
                {
                    tint=float3(.123,.185,.203);
                    float rail=ring(x,1.286,.019)*smoothstep(1.06,1.10,p.y);
                    tint=lerp(tint,amber,rail);
                    tint*=1+.064*cast-.15*ring(p.y,1.114,.0025);
                    polish=.34;
                }
                else if(part==3)
                {
                    float cord=.04*sin(760*p.y);
                    tint=float3(.027,.033,.039)*(1+cord);
                    float lip=smoothstep(.69,.77,x)*ring(p.y,.76,.010);
                    tint=lerp(tint,float3(.10,.125,.131),lip);
                    polish=.115;
                }
                else if(part==4)
                {
                    tint=float3(.55,.262,.061);
                    if(p.y>.9 || z>.39) { tint=steel; polish=.64; }
                    else if(p.z>.16) { tint=steel*.84; polish=.66; }
                    else tint*=1-.6*ring(p.z,.154,.005);
                }
                else if(part==5)
                {
                    tint=float3(.156,.193,.201)*(1+.085*cast);
                    polish=.23;
                }
                else if(part==6)
                {
                    tint=float3(.073,.096,.115);
                    polish=.32;
                }
                else if(part==7)
                {
                    tint=float3(.164,.215,.234);
                    polish=.44;
                }
                else { tint=steel; polish=.75; }
                float shadow=lerp(1,SHADOW_ATTENUATION(i),.64);
                float3 key=normalize(float3(.42,.93,-.42)+eye*.48);
                float direct=saturate(dot(key,n));
                float sky=saturate(.42+.58*n.y);
                float side=saturate(dot(n,normalize(eye+float3(-.5,.1,.95))));
                float rim=pow(1-saturate(dot(n,eye)),3);
                float strip=1-smoothstep(.028,.16,abs(r.y+.31*r.z-.63));
                float fill=1-smoothstep(.02,.23,abs(r.z+.6));
                float spec=pow(saturate(dot(r,key)),26);
                float3 reflected=float3(.79,.921,1)*(.50*strip+.16*fill+.44*spec+.16*rim);
                float3 color=tint*(.22+.72*direct+.29*sky+.18*side)*(1+fine*.078);
                color+=polish*reflected;
                return float4(color*(ao*.86+.14)*shadow,1);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
    FallBack "Standard"
}
