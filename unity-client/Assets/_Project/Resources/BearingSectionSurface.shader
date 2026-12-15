Shader "Zhixing/Bearing Section"
{
    Properties
    {
        _Tint ("Part color", Color) = (0.6, 0.7, 0.8, 1)
        _Cap ("Cut surface", Float) = 0
        _Opacity ("Opacity", Float) = 1
        _DepthWrite ("Write depth", Float) = 1
        _Cull ("Cull mode", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_DepthWrite]
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _Tint;
            float _Cap, _Opacity;

            struct Input
            {
                float4 position : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Input vert(appdata_base vertex)
            {
                Input output;
                output.position = UnityObjectToClipPos(vertex.vertex);
                output.world = mul(unity_ObjectToWorld, vertex.vertex).xyz;
                output.normal = UnityObjectToWorldNormal(vertex.normal);
                output.uv = vertex.texcoord.xy;
                return output;
            }

            float4 frag(Input input) : SV_Target
            {
                float3 normal = normalize(input.normal);
                float3 eye = normalize(_WorldSpaceCameraPos - input.world);
                float3 key = normalize(eye + float3(0.20, 0.64, -0.46));
                float light = 0.46 + 0.52 * saturate(dot(normal, key));
                float stripe = (input.uv.x + input.uv.y) * 144;
                float stripeDistance = abs(frac(stripe) - 0.5);
                float smoothWidth = max(0.001, fwidth(stripe) * 0.7);
                float ink = 1 - smoothstep(0.065, 0.065 + smoothWidth, stripeDistance);
                float3 color = lerp(_Tint.rgb * light, _Tint.rgb * (1.07 - ink * 0.28), _Cap);
                float3 ray = reflect(-eye, normal);
                float satin = 1 - smoothstep(.035,.21,abs(ray.y-.24*ray.z-.51));
                color += float3(.11,.14,.16)*satin*(1-_Cap);
                float alpha = _Opacity < 1 ? _Opacity + _Cap * ink * 0.14 : 1;
                return float4(color, alpha);
            }
            ENDCG
        }
    }
}
