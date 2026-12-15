Shader "Zhixing/CRH380 Axle finishes"
{
    Properties
    {
        _Separator ("Cage", Float) = 0
        _Color ("Selection",Color) = (1,1,1,1)
    }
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
            float _Separator;
            float4 _Color;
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
                float ao=_Separator>.5 ? 1 : saturate(i.surface.y);
                float3 tint=float3(.167,.225,.25);
                float polish=.36;
                float fine=hash(floor(p*950))-.5;
                float cast=hash(floor(p*377))-.5;
                float radius=length(p.yz);
                float3 r=reflect(-eye,n);
                if (_Separator>.5)
                {
                    tint=lerp(float3(.50,.285,.118),float3(.30,.30,.18),saturate(1-_Color.r));
                    polish=.76;
                }
                else if (part==1)
                {
                    tint*=1+.088*cast;
                    tint*=.78+.22*smoothstep(-.13,.08,p.y);
                }
                else if (part==2)
                {
                    // The front disc has a turned finish, with a narrow machined rim.
                    tint=float3(.16,.222,.25);
                    float face=smoothstep(.207,.225,p.x);
                    float border=ring(radius,.144,.003)+ring(radius,.118,.0011);
                    tint=lerp(tint,float3(.32,.377,.387),face*saturate(border));
                    tint*=1-.33*face*ring(radius,.125,.0013);
                    tint*=1+.04*sin(780*radius)*face;
                    // Small, uniform paint witness mark. Independent of case or diagnosis.
                    float stripe=smoothstep(.105,.112,radius)*(1-smoothstep(.146,.15,radius));
                    stripe*=step(.0,p.y)*(1-smoothstep(.003,.005,abs(p.z+.268*p.y)));
                    tint=lerp(tint,float3(.92,.52,.10),stripe*face);
                    polish=.55;
                }
                else if(part==3) { tint=float3(.034,.045,.053); polish=.36; }
                else if(part==4)
                {
                    tint=p.y>.31 ? float3(.32,.36,.39) : float3(.41,.245,.074);
                    polish=p.y>.31 ? .92 : .35;
                }
                else if(part==5) { tint=float3(.091,.126,.149); polish=.45; }
                else if(part==7) { tint=float3(.024,.033,.037); polish=.22; }
                else if(part==8) { tint=float3(.34,.395,.399); polish=.32; }
                else if(part==9) { tint=float3(.80,.386,.056); polish=.15; }
                else if(part==10)
                {
                    tint=float3(.116,.16,.189)*(1+.04*sin(650*radius));
                    tint*=1-.34*ring(radius,.054,.0012);
                    polish=.42;
                }
                else if(part==11) { tint=float3(.066,.116,.124); polish=.3; }
                else { tint=float3(.39,.423,.426); polish=.87; }
                float workshop=step(-2,i.world.y);
                float shadow=lerp(1,SHADOW_ATTENUATION(i),workshop*.72);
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
