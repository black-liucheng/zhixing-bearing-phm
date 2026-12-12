Shader "Zhixing/Review Bearing Surface"
{
    Properties
    {
        _Color ("Metal color", Color) = (0.73,0.76,0.8,1)
        _Axis ("Local axle direction", Vector) = (1,0,0,0)
        _RadialU ("Local radial direction", Vector) = (0,1,0,0)
        _RadialV ("Local radial perpendicular", Vector) = (0,0,1,0)
        _Center ("Local mesh center", Vector) = (0,0,0,0)
        _Radii ("Half dimensions along the three axes", Vector) = (1,1,1,0)
        _Mode ("Surface cue type", Float) = 1
        _Selection ("Selected part", Float) = 0
        _Confirmed ("Revealed cue", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 220
        Pass
        {
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma target 3.0
        #include "UnityCG.cginc"

        float4 _Color, _Axis, _RadialU, _RadialV, _Center, _Radii;
        float _Mode, _Selection, _Confirmed;

        struct Input
        {
            float4 screenPosition : SV_POSITION;
            float3 meshLocal : TEXCOORD0;
            float3 worldNormal : TEXCOORD1;
            float3 worldPosition : TEXCOORD2;
        };

        Input vert(appdata_base vertex)
        {
            Input output;
            output.screenPosition = UnityObjectToClipPos(vertex.vertex);
            output.meshLocal = vertex.vertex.xyz;
            output.worldNormal = UnityObjectToWorldNormal(vertex.normal);
            output.worldPosition = mul(unity_ObjectToWorld, vertex.vertex).xyz;
            return output;
        }

        float spot(float2 coord, float2 center, float2 stretch)
        {
            float2 delta = (coord - center) / stretch;
            return length(delta);
        }

        float4 frag(Input input) : SV_Target
        {
            float3 local = input.meshLocal - _Center.xyz;
            float axial = dot(local, _Axis.xyz) / _Radii.x;
            float u = dot(local, _RadialU.xyz) / _Radii.y;
            float v = dot(local, _RadialV.xyz) / _Radii.z;
            float angle = atan2(v, u);
            float radius = length(float2(u, v));
            float surfaceGrain = sin(angle * 71 + axial * 177) * sin(radius * 169 - axial * 109);
            float pit = 0;
            float edge = 0;

            if (_Mode < 1.5)
            {
                // Local irregular loss on one sector of the outer raceway.
                float2 raceway = float2(angle, lerp(radius, axial, 1 - smoothstep(0.68, 0.94, axial)));
                float outline = min(spot(raceway, float2(0.17, 0.83), float2(0.23, 0.105)),
                    spot(raceway, float2(-0.03, 0.93), float2(0.11, 0.058)));
                outline = min(outline, spot(raceway, float2(0.42, 0.89), float2(0.085, 0.045)));
                outline += surfaceGrain * 0.13;
                pit = 1 - smoothstep(0.83, 1.05, outline);
                edge = (1 - smoothstep(1.04, 1.23, outline)) - pit;
            }
            else if (_Mode < 2.5)
            {
                // Fine branching surface line on the inner ring lip.
                float crackOffset = angle - 0.28 - sin(radius * 27) * 0.035 - (radius - 0.82) * 1.05;
                float forkLine = angle - 0.28 + (radius - 0.84) * 3.0;
                float face = smoothstep(0.60, 0.91, axial);
                float reach = smoothstep(0.58, 0.70, radius) * (1 - smoothstep(0.97, 1.05, radius));
                float fork = smoothstep(0.80, 0.88, radius) * (1 - smoothstep(0.93, 0.99, radius));
                pit = face * max(reach * (1 - smoothstep(0.011, 0.030, abs(crackOffset))),
                    fork * (1 - smoothstep(0.009, 0.024, abs(forkLine))));
                edge = face * reach * (1 - smoothstep(0.030, 0.051, abs(crackOffset))) * (1 - pit);
            }
            else
            {
                // Scoring along a limited strip of the reference rolling element.
                float2 lane = float2(angle - axial * 0.12, axial);
                float width = spot(lane, float2(0.35, -0.08), float2(0.44, 0.70));
                float fine = 0.5 + 0.5 * sin(87 * lane.x + 5 * lane.y);
                pit = (1 - smoothstep(0.70, 1.09, width)) * (0.34 + 0.66 * smoothstep(0.49, 0.91, fine));
                edge = (1 - smoothstep(0.86, 1.19, width)) * (1 - pit);
            }

            float3 clean = lerp(saturate(_Color.rgb), float3(0.35, 0.72, 0.81), 0.25 * _Selection);
            float3 recessed = lerp(float3(0.037, 0.052, 0.061), float3(0.70, 0.14, 0.044), _Confirmed);
            float3 albedo = lerp(clean, recessed * (0.90 + 0.23 * surfaceGrain), saturate(pit));
            albedo = lerp(albedo, float3(0.76, 0.56, 0.39), saturate(edge * 0.53));
            float3 normal = normalize(input.worldNormal);
            float3 eye = normalize(_WorldSpaceCameraPos - input.worldPosition);
            float3 lamp = normalize(eye + float3(0.10, 0.90, -0.33));
            float diffuse = saturate(dot(normal, lamp));
            float specular = pow(saturate(dot(normal, normalize(lamp + eye))), 29) * (1 - pit);
            return float4(albedo * (0.39 + 0.54 * diffuse) + 0.13 * specular, 1);
        }
        ENDCG
        }
    }
    FallBack "Standard"
}
